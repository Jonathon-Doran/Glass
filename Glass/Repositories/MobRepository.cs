using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Signals;
using Glass.World;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Glass.Data.Repositories;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// MobRepository
//
// In-memory repository of MobType records and the live Spawn instances of each zone.  Types are held in a
// dictionary keyed by MobId with a secondary index keyed by base name, and are read from the database one
// at a time as names are first encountered.  Spawns are held per zone in a dictionary keyed by EntityId.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class MobRepository
{
    private static MobRepository? _instance = null;
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private readonly Dictionary<MobId, MobType> _typesById;
    private readonly Dictionary<(ZoneId, string), MobType> _typesByName;
    private readonly Dictionary<ZoneId, Dictionary<string, MobType>> _typesByZone;
    private readonly Dictionary<ZoneId, Dictionary<SpawnId, Spawn>> _spawnsByZone;
    private readonly Dictionary<EntityId, Spawn> _spawnsByEntityId;

    // Next MobId issued to a type created while world data writes are disabled.  Counts down from the top of the
    // range so it cannot collide with ids assigned by the database.
    private uint _nextTemporaryMobId = uint.MaxValue;


    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Instance
    //
    // Lazy singleton accessor. The instance is created on first access with empty caches.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static MobRepository Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new MobRepository();
            }
            return _instance;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MobRepository
    //
    // Private constructor. Initializes empty caches and subscribes to deaths.  The spawn table is a nested dictionary
    // keyed by zone id in the outer dictionary and spawn id in the inner dictionary.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private MobRepository()
    {
        _typesById = new Dictionary<MobId, MobType>();
        _typesByName = new Dictionary<(ZoneId, string), MobType>();
        _typesByZone = new Dictionary<ZoneId, Dictionary<string, MobType>>();
        _spawnsByZone = new Dictionary<ZoneId, Dictionary<SpawnId, Spawn>>();
        _spawnsByEntityId = new Dictionary<EntityId, Spawn>();
        GlassContext.SignalBus.Subscribe<SignalEntityDied>(OnEntityDied);
        DebugLog.Write(LogChannel.Database, "MobRepository: singleton instance created with empty caches, subscribed "
            + "to deaths.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Create
    //
    // Stores a MobType record for a zone and base name not seen before.  The record is inserted into the
    // database, which assigns its Id, and is then indexed by id and under its zone by base name.  A record
    // whose zone and base name are already cached is rejected, nothing is written, and the cached record's
    // id is returned.  A record the database refuses is rejected and MobId.None is returned.
    // A mount is never written: nothing is inserted or cached and MobId.None is returned.  When world data writes
    // are disabled, nothing is inserted; the record is given a temporary id from the top of the id range and is
    // cached as usual.
    //
    // mobType:  The record to create.  Id must be None; ZoneId, BaseName and every other field are set by
    //           the caller.
    //
    // Returns the assigned MobId, the cached record's id on a duplicate, or MobId.None on failure.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public MobId Create(MobType mobType)
    {
        if (IsMountName(mobType.BaseName) == true)
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.Create: zoneId=" + mobType.ZoneId + " base name '"
                + mobType.BaseName + "' is a mount, nothing written.", defaultLoglevel);
            return MobId.None;
        }

        if (!_typesByZone.TryGetValue(mobType.ZoneId, out Dictionary<string, MobType>? zoneTypes))
        {
            zoneTypes = new Dictionary<string, MobType>();
            _typesByZone[mobType.ZoneId] = zoneTypes;
            DebugLog.Write(LogChannel.Database, "MobRepository.Create: created type table for zoneId=" + mobType.ZoneId
                + ".", defaultLoglevel);
        }

        if (zoneTypes.TryGetValue(mobType.BaseName, out MobType? existing))
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.Create: zoneId=" + mobType.ZoneId + " base name '"
                + mobType.BaseName + "' already cached as id=" + existing.Id + ", nothing written.", LogLevel.Error);
            return existing.Id;
        }

        MobId mobId;
        if (Database.WorldWritesEnabled)
        {
            mobId = MobTypeGateway.Instance.Insert(mobType);
        }
        else
        {
            mobId = new MobId(_nextTemporaryMobId);
            _nextTemporaryMobId--;
            mobType.Id = mobId;
            DebugLog.Write(LogChannel.Database, "MobRepository.Create: world writes disabled, zoneId=" + mobType.ZoneId
                + " base name '" + mobType.BaseName + "' given temporary id=" + mobId + ".", LogLevel.Trace);
        }

        if (mobId.Exists == false)
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.Create: insert refused for zoneId=" + mobType.ZoneId
                + " base name '" + mobType.BaseName + "'.", LogLevel.Error);
            return MobId.None;
        }

        _typesById[mobId] = mobType;
        zoneTypes[mobType.BaseName] = mobType;

        DebugLog.Write(LogChannel.Database, "MobRepository.Create: created id=" + mobId + " zoneId=" + mobType.ZoneId
            + " base name '" + mobType.BaseName + "'.", defaultLoglevel);
        return mobId;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // AddSpawn
    //
    // Stores the given Spawn record in the EntityId store.  A record with no EntityId is issued a new Mob EntityId for
    // this run.  A record whose EntityId is already stored is rejected and the stored record is left unchanged.
    //
    // spawn:  The record to add.  ZoneId, SpawnId, MobId, and any known field values are set by the caller.
    //
    // Returns true if the record was stored, false if its EntityId was already stored.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool AddSpawn(Spawn spawn)
    {
        if (spawn.EntityId.Exists == false)
        {
            spawn.EntityId = EntityRepository.Instance.IssueId(EntityType.Mob);
        }
        else if (_spawnsByEntityId.ContainsKey(spawn.EntityId))
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.AddSpawn: entityId=" + spawn.EntityId
                + " already stored, zoneId=" + spawn.ZoneId + " spawnId=" + spawn.SpawnId + " not added.",
                LogLevel.Error);
            return false;
        }

        _spawnsByEntityId[spawn.EntityId] = spawn;

        DebugLog.Write(LogChannel.Database, "MobRepository.AddSpawn: added zoneId=" + spawn.ZoneId + " spawnId="
            + spawn.SpawnId + " entityId=" + spawn.EntityId + " mobId=" + spawn.MobId + " name=" + spawn.Name,
            LogLevel.Trace);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetSpawnsInZone
    //
    // Returns the Spawn records held under the given zone id, in ascending spawn id order.  The returned
    // list is a new copy on every call; the records themselves are the live objects.  A zone id that is None
    // or has no table yields an empty list.
    //
    // zoneId:  Zone whose records are returned.
    //
    // Returns a List<Spawn> of the zone's records; empty when none exist.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    ///
    public List<Spawn> GetSpawnsInZone(ZoneId zoneId)
    {
        List<Spawn> spawns = new List<Spawn>();

        if (!zoneId.Exists)
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.GetSpawnsInZone: zoneId is None.", defaultLoglevel);
            return spawns;
        }

        if (!_spawnsByZone.TryGetValue(zoneId, out Dictionary<SpawnId, Spawn>? zoneSpawns))
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.GetSpawnsInZone: zoneId=" + zoneId
                + " has no table.", defaultLoglevel);
            return spawns;
        }

        spawns.AddRange(zoneSpawns.Values);
        spawns.Sort((Spawn left, Spawn right) => left.SpawnId.Value.CompareTo(right.SpawnId.Value));

        DebugLog.Write(LogChannel.Database, "MobRepository.GetSpawnsInZone: zoneId=" + zoneId
            + " returning " + spawns.Count + " records.", defaultLoglevel);

        return spawns;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetByEntityId
    //
    // Finds the Spawn record with the given EntityId.
    //
    // entityId:  The EntityId of the spawn.
    //
    // Returns the record, or null when no spawn has that EntityId.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public Spawn? GetByEntityId(EntityId entityId)
    {
        if (_spawnsByEntityId.TryGetValue(entityId, out Spawn? spawn))
        {
            return spawn;
        }

        DebugLog.Write(LogChannel.Database, "MobRepository.GetByEntityId: no spawn with entityId=" + entityId + ".",
            defaultLoglevel);
        return null;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetTypeByName
    //
    // Looks up the MobType record with the given zone and base name.  The cache is checked first; on a
    // miss the database is read, and a row found there is cached under both indexes before being
    // returned.  A zone and name in neither place is a miss, and the caller decides whether to create it.
    //
    // zoneId:    The zone the type belongs to.
    // baseName:  The base name to look up, matched exactly.
    // mobType:   Receives the record if found, null otherwise.
    //
    // Returns true if the record was found, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool TryGetTypeByName(ZoneId zoneId, string baseName, [NotNullWhen(true)] out MobType? mobType)
    {
        if (!_typesByZone.TryGetValue(zoneId, out Dictionary<string, MobType>? zoneTypes))
        {
            zoneTypes = new Dictionary<string, MobType>();
            _typesByZone[zoneId] = zoneTypes;
            DebugLog.Write(LogChannel.Database, "MobRepository.TryGetTypeByName: created type table for zoneId="
                + zoneId + ".", defaultLoglevel);
        }

        if (zoneTypes.TryGetValue(baseName, out mobType))
        {
            return true;
        }

        if (MobTypeGateway.Instance.TryLoadByName(zoneId, baseName, out mobType) == false)
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.TryGetTypeByName: zoneId=" + zoneId + " base name '"
                + baseName + "' not cached and not in database.", defaultLoglevel);
            return false;
        }

        _typesById[mobType.Id] = mobType;
        zoneTypes[baseName] = mobType;

        DebugLog.Write(LogChannel.Database, "MobRepository.TryGetTypeByName: loaded id=" + mobType.Id + " zoneId="
            + zoneId + " base name '" + baseName + "' into cache.", defaultLoglevel);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetTypeByMobId
    //
    // Looks up the cached MobType record with the given MobId.  Only the cache is searched; the database is not read.
    //
    // mobId:    The MobId of the type.
    // mobType:  Receives the record if found, null otherwise.
    //
    // Returns true if the record is cached, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool TryGetTypeByMobId(MobId mobId, [NotNullWhen(true)] out MobType? mobType)
    {
        if (_typesById.TryGetValue(mobId, out mobType))
        {
            return true;
        }

        DebugLog.Write(LogChannel.Database, "MobRepository.TryGetTypeByMobId: mobId=" + mobId + " not cached.",
            defaultLoglevel);
        return false;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RecordMeleeOnOurs
    //
    // Records one melee swing by a spawn at one of our characters or companions.  Spell damage is not recorded here;
    // it has its own recording path.  The spawn's first swing, hit or miss, sets its FirstEngaged time.  A hit (damage
    // above 0) is added to the spawn's FightDamageHp and to its MobType's HitSize.  A miss (damage 0) adds nothing
    // further.  A negative damage value is not recorded at all.  An attacker that is not a stored spawn is ignored, as
    // is a spawn whose MobType is not cached.
    //
    // attacker:  The EntityId of the attacker.
    // damageHp:  The damage of the swing in HP, as read from the damage message.
    // time:      The time of the packet that carried the swing.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void RecordMeleeOnOurs(EntityId attacker, int damageHp, DateTime time)
    {
        if (!_spawnsByEntityId.TryGetValue(attacker, out Spawn? spawn))
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.RecordMeleeOnOurs: attacker " + attacker
                + " is not a stored spawn, not recorded.", defaultLoglevel);
            return;
        }

        if (damageHp < 0)
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.RecordMeleeOnOurs: '" + spawn.Name + "' " + attacker
                + " damage " + damageHp + " HP is negative, not recorded.", defaultLoglevel);
            return;
        }

        if (spawn.FirstEngaged == null)
        {
            spawn.FirstEngaged = time;
            DebugLog.Write(LogChannel.Database, "MobRepository.RecordMeleeOnOurs: '" + spawn.Name + "' " + attacker
                + " engaged at " + time.ToString("yyyy-MM-dd HH:mm:ss.fff") + ".", defaultLoglevel);
        }

        if (damageHp == 0)
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.RecordMeleeOnOurs: '" + spawn.Name + "' " + attacker
                + " missed.", defaultLoglevel);
            return;
        }

        spawn.FightDamageHp += (ulong)damageHp;

        if (!_typesById.TryGetValue(spawn.MobId, out MobType? mobType))
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.RecordMeleeOnOurs: '" + spawn.Name + "' " + attacker
                + " mobId=" + spawn.MobId + " is not cached, hit of " + damageHp + " HP not added to its type.",
                LogLevel.Warn);
            return;
        }

        mobType.HitSize.Add(damageHp);
        DebugLog.Write(LogChannel.Database, "MobRepository.RecordMeleeOnOurs: '" + spawn.Name + "' " + attacker
            + " hit for " + damageHp + " HP, fight total " + spawn.FightDamageHp + " HP.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnEntityDied
    //
    // Receives the death of an entity and records it when the entity is a stored mob spawn.  A death of any other kind
    // of entity is ignored.  A kill by a character, pet, warder or mercenary counts as a win for the spawn's MobType.
    // When the spawn has a FirstEngaged time, the time from FirstEngaged to the death is added to the type's
    // FightTimeSeconds, and the spawn's FightDamageHp divided by that time is added to its DamageRate.  The type's row is
    // then written, except when world data writes are disabled or the type has a temporary id.  A death by any other
    // killer adds nothing.
    //
    // signal:  The EntityId of the entity that died, its killer, and the time of the death.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnEntityDied(SignalEntityDied signal)
    {
        EntityId mob = signal.EntityId;
        EntityId killer = signal.Killer;

        if (mob.Type != EntityType.Mob)
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.OnEntityDied: " + mob + " is not a mob, not recorded.",
                defaultLoglevel);
            return;
        }

        if (!_spawnsByEntityId.TryGetValue(mob, out Spawn? spawn))
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.OnEntityDied: " + mob
                + " is not a stored spawn, not recorded.", LogLevel.Warn);
            return;
        }

        if (!_typesById.TryGetValue(spawn.MobId, out MobType? mobType))
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.OnEntityDied: '" + spawn.Name + "' " + mob
                + " mobId=" + spawn.MobId + " is not cached, death not recorded.", LogLevel.Warn);
            return;
        }

        bool killedByOurs = (killer.Type == EntityType.Character) || (killer.Type == EntityType.Pet)
            || (killer.Type == EntityType.Warder) || (killer.Type == EntityType.Mercenary);
        if (killedByOurs == false)
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.OnEntityDied: '" + spawn.Name + "' " + mob
                + " killed by " + killer + " of type " + killer.Type + ", not a win, nothing added.", defaultLoglevel);
            return;
        }

        mobType.Wins++;
        DebugLog.Write(LogChannel.Database, "MobRepository.OnEntityDied: '" + spawn.Name + "' " + mob + " killed by "
            + killer + ", type '" + mobType.BaseName + "' now " + mobType.Wins + " wins.", defaultLoglevel);

        if (spawn.FirstEngaged == null)
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.OnEntityDied: '" + spawn.Name + "' " + mob
                + " never swung at our characters, no fight time or damage rate.", defaultLoglevel);
        }
        else
        {
            double fightSeconds = (signal.Time - spawn.FirstEngaged.Value).TotalSeconds;
            if (fightSeconds <= 0.0)
            {
                DebugLog.Write(LogChannel.Database, "MobRepository.OnEntityDied: '" + spawn.Name + "' " + mob
                    + " fight time " + fightSeconds + " s is not positive, no fight time or damage rate.", LogLevel.Warn);
            }
            else
            {
                double damageRate = spawn.FightDamageHp / fightSeconds;
                mobType.FightTimeSeconds.Add(fightSeconds);
                mobType.DamageRate.Add(damageRate);
                DebugLog.Write(LogChannel.Database, "MobRepository.OnEntityDied: '" + spawn.Name + "' " + mob
                    + " fight " + fightSeconds.ToString("F3") + " s, " + spawn.FightDamageHp + " HP dealt to our "
                    + "characters, " + damageRate.ToString("F2") + " HP per second.", defaultLoglevel);
            }
        }

        if (Database.WorldWritesEnabled == false)
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.OnEntityDied: world writes disabled, type '"
                + mobType.BaseName + "' not written.", defaultLoglevel);
            return;
        }

        if ((uint)mobType.Id > _nextTemporaryMobId)
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.OnEntityDied: type '" + mobType.BaseName + "' has "
                + "temporary id=" + mobType.Id + ", not written.", defaultLoglevel);
            return;
        }

        bool written = MobTypeGateway.Instance.Update(mobType);
        DebugLog.Write(LogChannel.Database, "MobRepository.OnEntityDied: type '" + mobType.BaseName + "' id="
            + mobType.Id + (written ? " written." : " not written."), defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // IsMountName
    //
    // Reports whether a spawn or mob type name is a mount's.  Mounts carry no owner field, so the name is the only
    // marker: a mount's name contains the `s_Mount suffix that follows the rider's name.  A null name is not a
    // mount.
    //
    // name:  The spawn name or base name to test.
    //
    // Returns true when the name is a mount's, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static bool IsMountName(string? name)
    {
        if (name == null)
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.IsMountName: null name, not a mount.", defaultLoglevel);
            return false;
        }

        bool mount = name.Contains("`s_Mount", StringComparison.Ordinal);
        if (mount == true)
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.IsMountName: '" + name + "' is a mount.", defaultLoglevel);
        }

        return mount;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SaveMobs
    //
    // Persists the given mobs.  Every Spawn found for the given EntityIds is written as a sighting, and every cached
    // MobType referenced by those spawns is written back.  An EntityId with no stored Spawn is skipped.  Mounts are not
    // written: a mount spawn contributes no sighting and its type is not written back.  A spawn whose type has a
    // temporary id is not written either, and neither is its type.  When world data writes are disabled, nothing is
    // written.
    //
    // entityIds:  The EntityIds of the mobs to persist.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void SaveMobs(List<EntityId> entityIds)
    {
        if (Database.WorldWritesEnabled == false)
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.SaveMobs: world writes disabled, "
                + entityIds.Count + " mobs not saved.", LogLevel.Trace);
            return;
        }

        List<Spawn> spawns = new List<Spawn>(entityIds.Count);
        uint mountsSkipped = 0;
        uint temporarySkipped = 0;
        uint missing = 0;

        // Write out each entity in the cache
        for (int idIndex = 0; idIndex < entityIds.Count; idIndex++)
        {
            if (!_spawnsByEntityId.TryGetValue(entityIds[idIndex], out Spawn? candidate))
            {
                missing++;
                DebugLog.Write(LogChannel.Database, "MobRepository.SaveMobs: entityId=" + entityIds[idIndex]
                    + " has no stored spawn, skipped.", LogLevel.Warn);
                continue;
            }

            if (IsMountName(candidate.Name) == true)
            {
                mountsSkipped++;
                continue;
            }

            if (candidate.MobId.Exists && ((uint)candidate.MobId > _nextTemporaryMobId))
            {
                temporarySkipped++;
                continue;
            }

            spawns.Add(candidate);
        }

        DebugLog.Write(LogChannel.Database, "MobRepository.SaveMobs: " + entityIds.Count + " entityIds, skipped "
            + mountsSkipped + " mount(s), " + temporarySkipped + " with temporary types and " + missing
            + " missing, " + spawns.Count + " spawn(s) to write.",
            LogLevel.Trace);

        if (spawns.Count == 0)
        {
            return;
        }

        uint sightings = MobSightingGateway.Instance.InsertAll(spawns);

        HashSet<MobId> touched = new HashSet<MobId>();
        foreach (Spawn spawn in spawns)
        {
            if (spawn.MobId.Exists)
            {
                touched.Add(spawn.MobId);
            }
        }

        uint updated = 0;
        foreach (MobId mobId in touched)
        {
            if (!_typesById.TryGetValue(mobId, out MobType? mobType))
            {
                DebugLog.Write(LogChannel.Database, "MobRepository.SaveMobs: mobId=" + mobId + " is not cached.",
                    LogLevel.Error);
                continue;
            }

            if (MobTypeGateway.Instance.Update(mobType))
            {
                updated++;
            }
        }

        DebugLog.Write(LogChannel.Database, "MobRepository.SaveMobs: wrote " + sightings + " sightings, updated "
            + updated + " of " + touched.Count + " types.", LogLevel.Trace);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Remove
    //
    // Discards the Spawn stored under the given EntityId.  Nothing is written.
    //
    // entityId:  The EntityId of the mob to discard.
    //
    // Returns true if a Spawn was discarded, false if none was stored under the EntityId.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool Remove(EntityId entityId)
    {
        if (!_spawnsByEntityId.Remove(entityId))
        {
            DebugLog.Write(LogChannel.Database, "MobRepository.Remove: entityId=" + entityId + " not stored.",
                LogLevel.Warn);
            return false;
        }

        DebugLog.Write(LogChannel.Database, "MobRepository.Remove: entityId=" + entityId + " discarded.",
            LogLevel.Trace);
        return true;
    }
}

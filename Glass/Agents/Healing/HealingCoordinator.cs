using Glass.Agents.Loadout;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Signals;
using Glass.Data.Models;
using Glass.Data.Repositories;
using Glass.World;
using System.Collections.Generic;

namespace Glass.Agents.Healing;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// HealingCoordinator
//
// Holds the wards the healing agent watches, each with its WardWatch, keyed by the ward's EntityId.  The ward table is
// guarded by one lock.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class HealingCoordinator
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private static HealingCoordinator? _instance = null;

    private readonly object _lock = new object();
    private readonly Dictionary<EntityId, WardWatch> _watchesByWard = new Dictionary<EntityId, WardWatch>();
    private readonly List<long> _crossed = new List<long>();
    private readonly FightLog _fightLog = new FightLog();

    // How long after its last damage an attacker still counts as attacking a ward.
    private static readonly TimeSpan AttackerIdleLimit = TimeSpan.FromSeconds(6);
    private readonly List<WardWatch> _summaryWatches = new List<WardWatch>();      // wards copied out for summaries
    private readonly List<EntityId> _summaryAttackers = new List<EntityId>();      // one ward's active attackers

    // Each ward's assigned healer, replaced as a whole on each reassignment.  Guarded by _lock.
    private Dictionary<EntityId, EntityId> _healerByWard = new Dictionary<EntityId, EntityId>();

    // Why each screened-out healer cannot heal, replaced as a whole on each reassignment.  Guarded by _lock.
    private Dictionary<EntityId, string> _healerWarnings = new Dictionary<EntityId, string>();
    // Characters the agent ignores: never a ward, never a healer, not shown.  Guarded by _lock.
    private readonly HashSet<EntityId> _ignored = new HashSet<EntityId>();

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Instance
    //
    // Lazy singleton accessor.  The instance is created on first access with no wards.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static HealingCoordinator Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new HealingCoordinator();
            }
            return _instance;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // HealingCoordinator
    //
    // Private constructor.  Initializes an empty ward table and subscribes to position changes and deaths.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private HealingCoordinator()
    {
        GlassContext.SignalBus.Subscribe<SignalPositionChanged>(OnPositionChanged);
        GlassContext.SignalBus.Subscribe<SignalEntityDied>(OnEntityDied);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RegisterWard
    //
    // Makes an entity a ward, creating its WardWatch and recording it in the fight log.  An entity already registered
    // keeps its existing WardWatch.  Healers are reassigned in either case, since a ward registered again may have
    // changed zones.  An EntityId of None is rejected, and so is an ignored entity.
    //
    // ward:  The EntityId of the entity to watch.
    // time:  The time of the packet that made the entity a ward.
    //
    // Returns the ward's WardWatch, or null when the EntityId is None or the entity is ignored.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public WardWatch? RegisterWard(EntityId ward, DateTime time)
    {
        if (ward.Exists == false)
        {
            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.RegisterWard: entityId is None, not registered.",
                LogLevel.Warn);
            return null;
        }

        bool ignored;
        lock (_lock)
        {
            ignored = _ignored.Contains(ward);
        }

        if (ignored)
        {
            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.RegisterWard: ward " + ward
                + " is ignored, not registered.", defaultLoglevel);
            return null;
        }

        WardWatch? existing;
        lock (_lock)
        {
            _watchesByWard.TryGetValue(ward, out existing);
        }

        if (existing != null)
        {
            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.RegisterWard: ward " + ward
                + " already registered, existing watch kept.", defaultLoglevel);
            Reassign();
            return existing;
        }

        WardWatch created = new WardWatch(ward);
        bool added;
        lock (_lock)
        {
            added = _watchesByWard.TryAdd(ward, created);
            if (!added)
            {
                existing = _watchesByWard[ward];
            }
        }

        if (!added)
        {
            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.RegisterWard: ward " + ward
                + " was registered by another thread, existing watch kept.", defaultLoglevel);
            Reassign();
            return existing;
        }

        DebugLog.Write(LogChannel.Healing, "HealingCoordinator.RegisterWard: ward " + ward + " registered.",
            defaultLoglevel);
        _fightLog.RecordWard(ward, time);
        Reassign();
        return created;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // UnregisterWard
    //
    // Stops watching an entity, discarding its WardWatch, and reassigns healers.
    //
    // ward:  The EntityId of the ward.
    //
    // Returns true if the ward was registered, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool UnregisterWard(EntityId ward)
    {
        bool removed;
        lock (_lock)
        {
            removed = _watchesByWard.Remove(ward);
        }

        if (removed == false)
        {
            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.UnregisterWard: ward " + ward
                + " was not registered.", LogLevel.Warn);
            return false;
        }

        DebugLog.Write(LogChannel.Healing, "HealingCoordinator.UnregisterWard: ward " + ward + " unregistered.",
            defaultLoglevel);
        Reassign();
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Ignore
    //
    // Makes the healing agent ignore a character: it is never a ward, never a healer, and not shown.  When the character
    // is a ward, its WardWatch is discarded and healers are reassigned.  The character stays ignored for this run.
    //
    // name:  The character's name, compared without regard to letter case.
    //
    // Returns true if a character with that name is known, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool Ignore(string name)
    {
        Character? character = CharacterRepository.Instance.GetByName(name);
        if (character == null)
        {
            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.Ignore: no character named '" + name
                + "'; nothing ignored.", LogLevel.Warn);
            return false;
        }

        bool removed;
        lock (_lock)
        {
            _ignored.Add(character.EntityId);
            removed = _watchesByWard.Remove(character.EntityId);
        }

        if (!removed)
        {
            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.Ignore: '" + character.Name + "' ignored; was not a "
                + "ward.", defaultLoglevel);
            return true;
        }

        DebugLog.Write(LogChannel.Healing, "HealingCoordinator.Ignore: '" + character.Name + "' ignored; ward "
            + character.EntityId + " unregistered, reassigning.", defaultLoglevel);
        Reassign();
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Unignore
    //
    // Ends the ignoring of a character.  When the character is placed in a zone, it is registered as a ward at once,
    // with the current time, which reassigns healers.  A character that is not placed waits for its next zone entry.
    //
    // name:  The character's name, compared without regard to letter case.
    //
    // Returns true if a character with that name is known, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool Unignore(string name)
    {
        Character? character = CharacterRepository.Instance.GetByName(name);
        if (character == null)
        {
            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.Unignore: no character named '" + name
                + "'; nothing changed.", LogLevel.Warn);
            return false;
        }

        lock (_lock)
        {
            _ignored.Remove(character.EntityId);
        }

        if (!character.ZoneId.Exists || !character.SpawnId.Exists)
        {
            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.Unignore: '" + character.Name + "' no longer "
                + "ignored; not placed in a zone, not registered.", defaultLoglevel);
            return true;
        }

        DebugLog.Write(LogChannel.Healing, "HealingCoordinator.Unignore: '" + character.Name + "' no longer ignored; "
            + "registering as a ward.", defaultLoglevel);
        RegisterWard(character.EntityId, DateTime.UtcNow);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetWardSummaries
    //
    // Copies the state of every ward into a summary: its name and HP from its entity, its net loss rate and number of
    // active attackers from its watch, and the name of its assigned healer.  A ward whose entity is not known gets an
    // empty name and zero HP; a ward with no healer, or whose healer is not known, gets an empty healer name.
    // Attackers whose last damage is older than the idle limit are dropped from the ward's watch.  The summaries are
    // built with lists held by the coordinator, so this method must not be called from more than one thread at a time.
    //
    // now:        The current time, in UTC like the packet times.
    // summaries:  Receives one summary per ward; cleared first.
    //
    // Returns the number of summaries.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public uint GetWardSummaries(DateTime now, List<WardSummary> summaries)
    {
        summaries.Clear();
        _summaryWatches.Clear();
        Dictionary<EntityId, EntityId> healerByWard;
        lock (_lock)
        {
            _summaryWatches.AddRange(_watchesByWard.Values);
            healerByWard = _healerByWard;
        }

        uint unknown = 0;
        uint unassigned = 0;
        foreach (WardWatch watch in _summaryWatches)
        {
            string name = string.Empty;
            long currentHp = 0;
            ulong maxHp = 0;

            Entity? entity = EntityRepository.Instance.Lookup(watch.Ward);
            if (entity != null)
            {
                name = entity.Name;
                currentHp = entity.CurrentHP;
                maxHp = entity.MaxHP;
            }
            else
            {
                unknown++;
            }

            string healerName = string.Empty;
            if (healerByWard.TryGetValue(watch.Ward, out EntityId healerId))
            {
                Entity? healer = EntityRepository.Instance.Lookup(healerId);
                if (healer != null)
                {
                    healerName = healer.Name;
                }
                else
                {
                    unassigned++;
                }
            }
            else
            {
                unassigned++;
            }

            uint attackers = watch.ActiveAttackers(now, AttackerIdleLimit, _summaryAttackers);
            summaries.Add(new WardSummary(watch.Ward, name, currentHp, maxHp, watch.NetLossRate, attackers,
                healerName, watch.DamageTaken));
        }

        _summaryWatches.Clear();
        _summaryAttackers.Clear();
        DebugLog.Write(LogChannel.Healing, "HealingCoordinator.GetWardSummaries: " + summaries.Count + " ward(s), "
            + unknown + " with no known entity, " + unassigned + " with no known healer.", defaultLoglevel);
        return (uint)summaries.Count;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetHealerWarnings
    //
    // Lists the healers that cannot heal and the reason for each.  A healer whose entity is no longer known is listed
    // by its EntityId.
    //
    // warnings:  Receives one name and reason per healer; cleared first.
    //
    // Returns the number of warnings.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public uint GetHealerWarnings(List<(string Name, string Reason)> warnings)
    {
        warnings.Clear();
        Dictionary<EntityId, string> healerWarnings;
        lock (_lock)
        {
            healerWarnings = _healerWarnings;
        }

        foreach (KeyValuePair<EntityId, string> entry in healerWarnings)
        {
            Entity? healer = EntityRepository.Instance.Lookup(entry.Key);
            string name = entry.Key.ToString();
            if (healer != null)
            {
                name = healer.Name;
            }

            warnings.Add((name, entry.Value));
        }

        DebugLog.Write(LogChannel.Healing, "HealingCoordinator.GetHealerWarnings: " + warnings.Count
            + " healer warning(s).", defaultLoglevel);
        return (uint)warnings.Count;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SelectHealer
    //
    // Chooses a healer for a ward from a list of capable healers.  Only healers in the ward's zone are considered; the
    // zone stands in for healing range, which is not yet calculated.  Among those, the healer with the fewest wards
    // already assigned is chosen.
    //
    // candidates:  The capable healers to choose from.
    // zone:        The zone the ward is in.
    // wardCounts:  The number of wards already assigned to each healer; a healer not present has none.
    //
    // Returns the chosen healer, or null when no candidate is in the zone.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static Character? SelectHealer(List<Character> candidates, ZoneId zone,
        Dictionary<EntityId, uint> wardCounts)
    {
        Character? chosen = null;
        uint chosenCount = 0;

        foreach (Character candidate in candidates)
        {
            if (candidate.ZoneId != zone)
            {
                continue;
            }

            uint count = 0;
            wardCounts.TryGetValue(candidate.EntityId, out count);
            if (chosen == null || count < chosenCount)
            {
                chosen = candidate;
                chosenCount = count;
            }
        }

        if (chosen == null)
        {
            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.SelectHealer: no candidate in zone " + zone + ".",
                defaultLoglevel);
            return null;
        }

        DebugLog.Write(LogChannel.Healing, "HealingCoordinator.SelectHealer: '" + chosen.Name + "' chosen in zone "
            + zone + " with " + chosenCount + " ward(s) already assigned.", defaultLoglevel);
        return chosen;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Reassign
    //
    // Screens the healers among the wards and assigns every ward a healer.  Clerics are primary healers; Druids and
    // Shamans are alternatives.  A healer must have a heal in its spellbook castable at its level, and a castable heal
    // memorized in a gem; otherwise it is given a warning and no wards.  Each ward gets a primary healer in its zone
    // when one is present, otherwise an alternative healer in its zone, otherwise none.  The zone stands in for healing
    // range, which is not yet calculated.  The new assignments and warnings replace the old ones under the lock.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void Reassign()
    {
        List<EntityId> wards;
        lock (_lock)
        {
            wards = new List<EntityId>(_watchesByWard.Keys);
        }

        List<Entity> wardEntities = new List<Entity>();
        List<Character> primaries = new List<Character>();
        List<Character> alternatives = new List<Character>();
        Dictionary<EntityId, string> warnings = new Dictionary<EntityId, string>();

        foreach (EntityId ward in wards)
        {
            Entity? entity = EntityRepository.Instance.Lookup(ward);
            if (entity == null)
            {
                DebugLog.Write(LogChannel.Healing, "HealingCoordinator.Reassign: ward " + ward
                    + " has no known entity; not assigned.", LogLevel.Warn);
                continue;
            }

            wardEntities.Add(entity);

            if (entity is not Character character)
            {
                continue;
            }

            bool primary = character.Class == EQClass.Cleric;
            bool alternative = character.Class == EQClass.Druid || character.Class == EQClass.Shaman;
            if (!primary && !alternative)
            {
                continue;
            }

            bool evaluated = LoadoutAdvisor.TryCountHeals(character, character.SpellBook, out uint bookHeals);
            if (!evaluated)
            {
                warnings[ward] = "heals cannot be evaluated";
                DebugLog.Write(LogChannel.Healing, "HealingCoordinator.Reassign: '" + character.Name
                    + "' heals cannot be evaluated; no wards.", LogLevel.Warn);
                continue;
            }

            if (bookHeals == 0)
            {
                warnings[ward] = "no heals castable";
                DebugLog.Write(LogChannel.Healing, "HealingCoordinator.Reassign: '" + character.Name
                    + "' has no castable heal in its spellbook; no wards.", LogLevel.Warn);
                continue;
            }

            LoadoutAdvisor.TryCountHeals(character, character.SpellGems, out uint gemHeals);
            if (gemHeals == 0)
            {
                warnings[ward] = "no heal memorized";
                DebugLog.Write(LogChannel.Healing, "HealingCoordinator.Reassign: '" + character.Name
                    + "' has no castable heal memorized; no wards.", LogLevel.Warn);
                continue;
            }

            if (primary)
            {
                primaries.Add(character);
            }
            else
            {
                alternatives.Add(character);
            }

            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.Reassign: '" + character.Name + "' is a "
                + (primary ? "primary" : "alternative") + " healer with " + gemHeals + " heal(s) memorized.",
                defaultLoglevel);
        }

        Dictionary<EntityId, EntityId> assignments = new Dictionary<EntityId, EntityId>();
        Dictionary<EntityId, uint> wardCounts = new Dictionary<EntityId, uint>();

        foreach (Entity entity in wardEntities)
        {
            Character? healer = SelectHealer(primaries, entity.ZoneId, wardCounts);
            if (healer == null)
            {
                healer = SelectHealer(alternatives, entity.ZoneId, wardCounts);
            }

            if (healer == null)
            {
                DebugLog.Write(LogChannel.Healing, "HealingCoordinator.Reassign: ward '" + entity.Name
                    + "' has no capable healer in zone " + entity.ZoneId + ".", LogLevel.Warn);
                continue;
            }

            assignments[entity.EntityId] = healer.EntityId;
            uint count = 0;
            wardCounts.TryGetValue(healer.EntityId, out count);
            wardCounts[healer.EntityId] = count + 1;
            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.Reassign: ward '" + entity.Name + "' assigned to '"
                + healer.Name + "'.", defaultLoglevel);
        }

        lock (_lock)
        {
            _healerByWard = assignments;
            _healerWarnings = warnings;
        }

        DebugLog.Write(LogChannel.Healing, "HealingCoordinator.Reassign: " + assignments.Count + " of "
            + wardEntities.Count + " ward(s) assigned, " + primaries.Count + " primary and " + alternatives.Count
            + " alternative healer(s), " + warnings.Count + " healer warning(s).", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnHpUpdate
    //
    // Receives an entity's current HP.  An entity that is not a ward is ignored.  For a ward, the HP is sampled into its
    // WardWatch, and any thresholds crossed are handled.  The crossed thresholds are collected in a list held by the
    // coordinator, so this method must not be called from more than one thread at a time.
    //
    // entityId:   The EntityId of the entity the HP belongs to.
    // currentHp:  The entity's current HP.
    // time:       The time of the packet that carried the HP.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void OnHpUpdate(EntityId entityId, long currentHp, long maxHp, DateTime time)
    {
        WardWatch? watch;
        lock (_lock)
        {
            if (!_watchesByWard.TryGetValue(entityId, out watch))
            {
                return;
            }
        }

        _fightLog.RecordHp(entityId, currentHp, maxHp, time);
        uint crossedCount = watch.Sample(currentHp, time, _crossed);
        if (crossedCount > 0)
        {
            OnThresholdsCrossed(watch, currentHp, _crossed);
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnThresholdsCrossed
    //
    // Receives the thresholds a ward's HP crossed in one sample, and logs each one.
    //
    // watch:      The ward's WardWatch.
    // currentHp:  The ward's HP in the sample.
    // crossed:    The thresholds crossed, highest first.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnThresholdsCrossed(WardWatch watch, long currentHp, List<long> crossed)
    {
        for (int crossedIndex = 0; crossedIndex < crossed.Count; crossedIndex++)
        {
            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.OnThresholdsCrossed: ward " + watch.Ward + " hp="
                + currentHp + " crossed " + crossed[crossedIndex] + ".", defaultLoglevel);
        }
    }
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnDamage
    //
    // Receives damage, or an attempt at damage, done to an entity.  An entity that is not a ward is ignored, and an
    // attacker with no EntityId is not recorded.  For a ward, the attacker and time are recorded in its WardWatch.
    //
    // target:    The EntityId of the entity damaged.
    // attacker:  The EntityId of the attacker.
    // time:      The time of the packet that carried the damage.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void OnDamage(EntityId target, EntityId attacker, DateTime time)
    {
        WardWatch? watch;
        lock (_lock)
        {
            if (!_watchesByWard.TryGetValue(target, out watch))
            {
                return;
            }
        }

        watch.RecordDamage(attacker, time);
        _fightLog.RecordDamage(target, attacker, time);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnEntityDied
    //
    // Receives the death of an entity and records it in the fight log.
    //
    // signal:  The EntityId of the entity that died, its killer, and the time of the death.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnEntityDied(SignalEntityDied signal)
    {
        DebugLog.Write(LogChannel.Healing, "HealingCoordinator.OnEntityDied: " + signal.EntityId + " died, killer "
            + signal.Killer + ".", defaultLoglevel);
        _fightLog.RecordDeath(signal.EntityId, signal.Time);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnHeal
    //
    // Receives one heal landing and records it in the fight log.
    //
    // target:    The EntityId of the entity healed.
    // caster:    The EntityId of the caster.
    // spellId:   The spell that healed.
    // applied:   The hit points actually restored, capped at the target's maximum.
    // amount:    The spell's full heal amount before the cap.
    // unknown2:  The heal message's second unknown field.
    // time:      The time of the packet that carried the heal.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void OnHeal(EntityId target, EntityId caster, SpellId spellId, uint applied, uint amount, uint unknown2,
        DateTime time)
    {
        DebugLog.Write(LogChannel.Healing, "HealingCoordinator.OnHeal: " + target + " healed by " + caster + " for "
            + applied + " (" + amount + ").", defaultLoglevel);
        _fightLog.RecordHeal(target, caster, spellId, applied, amount, unknown2, time);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnSpellGemsChanged
    //
    // Receives notice that a character's memorized spells changed.  When the character is a ward, healers are
    // reassigned, since the change may make it able or unable to heal.  A character that is not a ward is ignored.
    //
    // character:  The EntityId of the character whose gems changed.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void OnSpellGemsChanged(EntityId character)
    {
        bool isWard;
        lock (_lock)
        {
            isWard = _watchesByWard.ContainsKey(character);
        }

        if (!isWard)
        {
            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.OnSpellGemsChanged: " + character
                + " is not a ward; ignored.", defaultLoglevel);
            return;
        }

        DebugLog.Write(LogChannel.Healing, "HealingCoordinator.OnSpellGemsChanged: ward " + character
            + " gems changed; reassigning.", defaultLoglevel);
        Reassign();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnPositionChanged
    //
    // Receives an entity's new position.  An entity that is not a ward is ignored.  For a ward, the position is
    // recorded in its WardWatch.
    //
    // signal:  The entity's EntityId and its new position.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnPositionChanged(SignalPositionChanged signal)
    {
        WardWatch? watch;

        lock (_lock)
        {
            _watchesByWard.TryGetValue(signal.EntityId, out watch);
        }

        if (watch == null)
        {
            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.OnPositionChanged: entityId=" + signal.EntityId
                + " is not a ward, position ignored.", defaultLoglevel);
            return;
        }

        watch.SetPosition(signal.Position);
    }
}
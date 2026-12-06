using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Data.Repositories;
using Glass.World;

namespace Glass.Agents.Healing;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// FightLog
//
// Writes the fight data log to the DataLogging channel as comma separated lines, one per event, each starting with its
// record type.  A fight opens at the first damage to a ward and closes when every opponent in it has died.  The
// opponents of a fight are the entities that damaged a ward while it was open.  Each fight is numbered, starting at 1.
// A ward's WARD line is written once, at its first HP sample.  All members are called from the network thread.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class FightLog
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private uint _fightNumber = 0;
    private bool _fightOpen = false;
    private uint _opponentsAlive = 0;
    private readonly Dictionary<EntityId, bool> _opponentDead = new Dictionary<EntityId, bool>();
    private readonly HashSet<EntityId> _wardsWritten = new HashSet<EntityId>();
    private readonly Dictionary<EntityId, long> _lastHp = new Dictionary<EntityId, long>();
    private const string TimeFormat = "HH:mm:ss.fff";      // time format of every line written
    private bool DataLogFights = true;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // FightLog (constructor)
    //
    // Creates a fight log with no fight open, no opponents and no wards written.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public FightLog()
    {
        WriteLegend();
        DebugLog.Write(LogChannel.Healing, "FightLog: created with no fight open.", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // WriteLegend
    //
    // Writes one COLUMNS line per fight log tag to the data log, naming the columns of that tag
    // in the order they are written.  Times are local, HH:mm:ss.fff.  Entities are EntityIds.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void WriteLegend()
    {
        if (DataLogFights == false)
        {
            return;
        }

        DebugLog.Write(LogChannel.DataLogging, "COLUMNS, WARD, time, wardEntityId, name, class, level, maxHp", LogLevel.Info);
        DebugLog.Write(LogChannel.DataLogging, "COLUMNS, FIGHT_START, fight, time, wardEntityId", LogLevel.Info);
        DebugLog.Write(LogChannel.DataLogging, "COLUMNS, OPPONENT, fight, time, attackerEntityId, name, baseName, level", LogLevel.Info);
        DebugLog.Write(LogChannel.DataLogging, "COLUMNS, HP, fight, time, wardEntityId, currentHp, maxHp", LogLevel.Info);
        DebugLog.Write(LogChannel.DataLogging, "COLUMNS, HEAL, fight, time, targetEntityId, casterEntityId, spellId, amount, unknown2", LogLevel.Info);
        DebugLog.Write(LogChannel.DataLogging, "COLUMNS, FIGHT_END, fight, time", LogLevel.Info);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RecordDamage
    //
    // Records damage to a ward.  When no fight is open, a new fight is opened and its FIGHT_START line written.  An
    // attacker not yet an opponent of the open fight becomes one, and its OPPONENT line is written with its name, the
    // base name of its mob type and its level; the base name and level are left empty when the attacker is not a spawn,
    // and the base name is left empty when the spawn's type is not cached.  An attacker with no EntityId is not
    // recorded and opens no fight.
    //
    // ward:      The EntityId of the ward damaged.
    // attacker:  The EntityId of the attacker.
    // time:      The time of the packet that carried the damage.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void RecordDamage(EntityId ward, EntityId attacker, DateTime time)
    {
        if (DataLogFights == false)
        {
            return;
        }

        if (attacker.Exists == false)
        {
            DebugLog.Write(LogChannel.Healing, "FightLog.RecordDamage: ward " + ward + " damaged at "
                + time.ToString(TimeFormat) + " by an attacker with no entity, not recorded.", LogLevel.Warn);
            return;
        }

        if (_fightOpen == false)
        {
            _fightNumber++;
            _fightOpen = true;
            _opponentDead.Clear();
            _opponentsAlive = 0;

            DebugLog.Write(LogChannel.DataLogging, "FIGHT_START, " + _fightNumber + ", " + time.ToString(TimeFormat)
                + ", " + ward, LogLevel.Info);
            DebugLog.Write(LogChannel.Healing, "FightLog.RecordDamage: fight " + _fightNumber + " opened by damage to ward "
                + ward + ".", defaultLoglevel);
        }

        if (_opponentDead.ContainsKey(attacker))
        {
            return;
        }

        _opponentDead[attacker] = false;
        _opponentsAlive++;

        string name = string.Empty;
        string baseName = string.Empty;
        string level = string.Empty;

        Entity? entity = EntityRepository.Instance.Lookup(attacker);
        if (entity == null)
        {
            DebugLog.Write(LogChannel.Healing, "FightLog.RecordDamage: fight " + _fightNumber + " opponent " + attacker
                + " not found, written without name, base name or level.", LogLevel.Warn);
        }
        else
        {
            name = entity.Name;
            if (entity is Spawn spawn)
            {
                level = spawn.Level.ToString();
                if (MobRepository.Instance.TryGetTypeByMobId(spawn.MobId, out MobType? mobType))
                {
                    baseName = mobType.BaseName;
                }
                else
                {
                    DebugLog.Write(LogChannel.Healing, "FightLog.RecordDamage: fight " + _fightNumber + " opponent '"
                        + name + "' " + attacker + " mobId=" + spawn.MobId + " has no cached type, written without base"
                        + " name.", LogLevel.Warn);
                }
            }
            else
            {
                DebugLog.Write(LogChannel.Healing, "FightLog.RecordDamage: fight " + _fightNumber + " opponent '" + name
                    + "' " + attacker + " is not a spawn, written without base name or level.", defaultLoglevel);
            }
        }

        DebugLog.Write(LogChannel.DataLogging, "OPPONENT, " + _fightNumber + ", " + time.ToString(TimeFormat) + ", "
            + attacker + ", " + name + ", " + baseName + ", " + level, LogLevel.Info);

        DebugLog.Write(LogChannel.Healing, "FightLog.RecordDamage: fight " + _fightNumber + " opponent '" + name + "' "
            + attacker + " added, " + _opponentsAlive + " alive.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RecordHp
    //
    // Records one HP sample of a ward.  The first sample of a ward writes its WARD line, with its name, class, level and
    // max HP; class and level are left empty when the ward is neither a character nor a companion, and level is left
    // empty when a character's level is not known.  Every sample taken while a fight is open writes an HP line.
    //
    // ward:       The EntityId of the ward.
    // currentHp:  The ward's current HP.
    // maxHp:      The ward's max HP, including worn bonuses.
    // time:       The time of the packet that carried the HP.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void RecordHp(EntityId ward, long currentHp, long maxHp, DateTime time)
    {
        if (DataLogFights == false)
        {
            return;
        }

        if (_wardsWritten.Contains(ward) == false)
        {
            _wardsWritten.Add(ward);

            string name = string.Empty;
            string wardClass = string.Empty;
            string level = string.Empty;

            Entity? entity = EntityRepository.Instance.Lookup(ward);
            if (entity == null)
            {
                DebugLog.Write(LogChannel.Healing, "FightLog.RecordHp: ward " + ward
                    + " not found, WARD line written without name, class or level.", LogLevel.Warn);
            }
            else
            {
                name = entity.Name;
                if (entity is Character character)
                {
                    wardClass = character.Class.ToString();
                    level = character.Level.HasValue ? character.Level.Value.ToString() : string.Empty;
                }
                else if (entity is Companion companion)
                {
                    wardClass = ((EQClass)companion.Class).ToString();
                    level = companion.Level.ToString();
                }
                else
                {
                    DebugLog.Write(LogChannel.Healing, "FightLog.RecordHp: ward '" + name + "' " + ward
                        + " is neither a character nor a companion, WARD line written without class or level.",
                        LogLevel.Warn);
                }
            }

            DebugLog.Write(LogChannel.DataLogging, "WARD, " + time.ToString(TimeFormat) + ", " + ward + ", " + name + ", "
                + wardClass + ", " + level + ", " + maxHp, LogLevel.Info);
            DebugLog.Write(LogChannel.Healing, "FightLog.RecordHp: WARD line written for '" + name + "' " + ward + ".",
                defaultLoglevel);
        }

        long lastHp;
        if (_lastHp.TryGetValue(ward, out lastHp) && lastHp == currentHp)
        {
            return;
        }
        _lastHp[ward] = currentHp;

        if (_fightOpen == false)
        {
            return;
        }

        DebugLog.Write(LogChannel.DataLogging, "HP, " + _fightNumber + ", " + time.ToString(TimeFormat) + ", " + ward + ", "
            + currentHp + ", " + maxHp, LogLevel.Info);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RecordDeath
    //
    // Records the death of an entity.  Nothing is recorded when no fight is open, when the entity is not an opponent of
    // the open fight, or when its death was already recorded.  Otherwise the opponent is marked dead, and when every
    // opponent of the fight is dead, the FIGHT_END line is written and the fight is closed.
    //
    // entity:  The EntityId of the entity that died.
    // time:    The time of the packet that carried the death.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void RecordDeath(EntityId entity, DateTime time)
    {
        if (DataLogFights == false)
        {
            return;
        }

        if (_fightOpen == false)
        {
            DebugLog.Write(LogChannel.Healing, "FightLog.RecordDeath: " + entity + " died with no fight open", defaultLoglevel);
            return;
        }

        bool alreadyDead;
        if (_opponentDead.TryGetValue(entity, out alreadyDead) == false)
        {
            DebugLog.Write(LogChannel.Healing, "FightLog.RecordDeath: " + entity + " is not an opponent of fight " + _fightNumber, defaultLoglevel);
            return;
        }

        if (alreadyDead == true)
        {
            DebugLog.Write(LogChannel.Healing, "FightLog.RecordDeath: " + entity + " death already recorded; duplicate ignored", defaultLoglevel);
            return;
        }

        _opponentDead[entity] = true;
        _opponentsAlive--;
        DebugLog.Write(LogChannel.Healing, "FightLog.RecordDeath: opponent " + entity + " dead, " + _opponentsAlive
            + " remaining in fight " + _fightNumber, defaultLoglevel);

        if (_opponentsAlive > 0)
        {
            return;
        }

        DebugLog.Write(LogChannel.DataLogging, "FIGHT_END, " + _fightNumber + ", " + time.ToString(TimeFormat), LogLevel.Info);
        _fightOpen = false;
        _opponentDead.Clear();
        DebugLog.Write(LogChannel.Healing, "FightLog.RecordDeath: fight " + _fightNumber + " closed", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RecordHeal
    //
    // Records one heal landing.  While a fight is open, a HEAL line is written with the target, caster, spell, amount
    // healed and the two unknown fields of the heal message.  When no fight is open, nothing is written.
    //
    // target:    The EntityId of the entity healed.
    // caster:    The EntityId of the caster.
    // spellId:   The spell that healed.
    // amount:    The amount healed.
    // unknown2:  The heal message's second unknown field.
    // time:      The time of the packet that carried the heal.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void RecordHeal(EntityId target, EntityId caster, SpellId spellId, uint amount, uint unknown2,
        DateTime time)
    {
        if (DataLogFights == false)
        {
            return;
        }

        if (_fightOpen == false)
        {
            DebugLog.Write(LogChannel.Healing, "FightLog.RecordHeal: " + target + " healed for " + amount
                + " with no fight open, not written.", defaultLoglevel);
            return;
        }

        DebugLog.Write(LogChannel.DataLogging, "HEAL, " + _fightNumber + ", " + time.ToString(TimeFormat) + ", " + target
            + ", " + caster + ", " + spellId + ", " + amount + ", " + unknown2, LogLevel.Info);
    }
}
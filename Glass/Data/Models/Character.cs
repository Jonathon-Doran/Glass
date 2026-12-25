using Glass.Core.Logging;
using Glass.Data.Reference;
using Glass.Data.Repositories;
using Glass.World;

namespace Glass.Data.Models;

///////////////////////////////////////////////////////////////////////////////////////////////
// ZonePlacement
//
// One placement of a character in a zone: the zone, the character's own zone session, and
// the spawn id the character held in that zone during that session.
///////////////////////////////////////////////////////////////////////////////////////////////
public class ZonePlacement
{
    public ZoneId ZoneId { get; }
    public SessionId SessionId { get; }
    public SpawnId SpawnId { get; }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ZonePlacement (constructor)
    //
    // zoneId:     The zone the character was placed in.
    // sessionId:  The character's own zone session.
    // spawnId:    The spawn id the character held in the zone.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public ZonePlacement(ZoneId zoneId, SessionId sessionId, SpawnId spawnId)
    {
        ZoneId = zoneId;
        SessionId = sessionId;
        SpawnId = spawnId;
    }
}

public class Character : Entity
{
    ///////////////////////////////////////////////////////////////////////////////////////////////
    // _activeSpells
    //
    // Every spell currently affecting this character, keyed by spell position.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private readonly Dictionary<uint, ActiveSpell> _activeSpells = new Dictionary<uint, ActiveSpell>();

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ActiveSpells
    //
    // Every spell currently affecting this character, in no particular order.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public IEnumerable<ActiveSpell> ActiveSpells => _activeSpells.Values;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // _items
    //
    // Every item instance held by this character, keyed by position.  Contents of
    // containers and augments are entries of their own, and are also reachable
    // through their parent's Children.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private readonly Dictionary<ItemLocation, ItemInstance> _items = new Dictionary<ItemLocation, ItemInstance>();

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Items
    //
    // Every item instance held by this character, in no particular order: worn
    // items, carried items, bag contents, and socketed augments alike.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public IEnumerable<ItemInstance> Items => _items.Values;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // _zonePlacements
    //
    // The zones this character has been placed in during this run, one per own zone session,
    // in the order the sessions placed it.  Not stored in the database.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private readonly List<ZonePlacement> _zonePlacements = new List<ZonePlacement>();

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ZonePlacements
    //
    // The zones this character has been placed in during this run, in order.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public IReadOnlyList<ZonePlacement> ZonePlacements => _zonePlacements;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // _ownedAAs
    //
    // The id of each AA record this character owns, as listed in its player profile, in profile
    // order.  Empty until a profile has been seen.  Not stored in the database.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private List<AAId> _ownedAAs = new List<AAId>();

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // OwnedAAs
    //
    // The id of each AA record this character owns, in profile order.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public IReadOnlyList<AAId> OwnedAAs => _ownedAAs;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // _wornBonuses
    //
    // The bonus totals of every worn item, as of the last recalculation.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private StatBonuses _wornBonuses = new StatBonuses();

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // WornBonuses
    //
    // The bonus totals of every item worn by this character, as of the last recalculation.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public StatBonuses WornBonuses => _wornBonuses;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // CharacterId
    //
    // Our database key for this character, unrelated to the EQ IDs.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public DatabaseId DatabaseId { get; set; }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // PersistentId
    //
    // The server's persistent id for this character, unchanged across zones and sessions.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public CharacterId CharacterId { get; set; } = CharacterId.None;

    public EQClass Class { get; set; }
    public EQRace? Race { get; set; }
    public int AccountId { get; set; }
    public bool Progression { get; set; }
    public string Server { get; set; } = string.Empty;
    public List<RelayGroup> RelayGroups { get; set; } = new();
    public DateTime? LastObserved { get; set; }         // when this character's data was last seen on the network

    public uint? Level { get; set; }
    public uint? PracticePoints { get; set; }
    public uint? CurrentMana { get; set; }
    public uint? MaxMana { get; set; }
    public uint? Strength { get; set; }
    public uint? Stamina { get; set; }
    public uint? Charisma { get; set; }
    public uint? Dexterity { get; set; }
    public uint? Intelligence { get; set; }
    public uint? Agility { get; set; }
    public uint? Wisdom { get; set; }

    public ulong? Platinum { get; set; }
    public ulong? Gold { get; set; }
    public ulong? Silver { get; set; }
    public ulong? Copper { get; set; }
    public float? XPos { get; set; }
    public float? YPos { get; set; }
    public float? ZPos { get; set; }
    public float? Heading { get; set; }         // in degrees
    public EntityId TargetId { get; set; } = EntityId.None;     // the entity this character has targeted; None when there is no target

    public SpellId[] SpellBook { get; set; } = Array.Empty<SpellId>();
    public SpellId[] SpellGems { get; set; } = Array.Empty<SpellId>();
    public uint[] Skills { get; set; } = Array.Empty<uint>();      // skill values, indexed by skill id
    public uint? Mitigation { get; private set; }                   // client mitigation AC; null when an input is missing
    public ACMitigation? ACMitigation { get; private set; }         // parts of the last mitigation calculation; null when Mitigation is null

    // Mitigation calculation.  Worn item AC counts as ItemACNumerator / ItemACDenominator of itself.
    private const uint ItemACNumerator = 4;
    private const uint ItemACDenominator = 3;
    private const uint DefaultDefenseDivisor = 3;                   // defense skill per AC for a class with no entry in ClassDefenseDivisor
    private const uint AgilityThreshold = 70;                       // agility above this adds AC
    private const uint AgilityDivisor = 20;                         // agility per AC

    // AC added for the character's class and race.  A class or race not listed adds none.
    private static readonly Dictionary<EQClass, uint> ClassACBonus = new Dictionary<EQClass, uint>()
    {
        { EQClass.Monk, 16 }
    };

    private static readonly Dictionary<EQRace, uint> RaceACBonus = new Dictionary<EQRace, uint>()
    {
        { EQRace.Iksar, 10 }
    };

    // Defense skill per AC for the classes that do not use DefaultDefenseDivisor.
    private static readonly Dictionary<EQClass, uint> ClassDefenseDivisor = new Dictionary<EQClass, uint>()
    {
        { EQClass.Wizard, 2 },
        { EQClass.Magician, 2 },
        { EQClass.Enchanter, 2 }
    };

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ToString
    //
    // Formats the Character for display as its name.
    //
    // returns:  The Character's Name.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public override string ToString()
    {
        return Name;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ClearItems
    //
    // Removes every item instance held by this character.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void ClearItems()
    {
        int removedCount = _items.Count;
        _items.Clear();
        DebugLog.Write(LogChannel.Fields, "Character.ClearItems: removed " + removedCount +
            " items from '" + Name + "'", LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ClearActiveSpells
    //
    // Removes every spell currently affecting this character.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void ClearActiveSpells()
    {
        int removedCount = _activeSpells.Count;
        _activeSpells.Clear();
        DebugLog.Write(LogChannel.Fields, "Character.ClearActiveSpells: removed " + removedCount +
            " active spells from '" + Name + "'", LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // AddItemBonuses
    //
    // Adds an item instance to this character at the instance's position.  When a
    // parent is given, links the instance into the parent's Children and sets the
    // instance's Parent.  The instance is rejected when its position is invalid,
    // when another instance already occupies the position, when it already has a
    // parent, or when the given parent is not held by this character.
    //
    // item:    The instance to add.  Its Position must be valid.
    // parent:  The container or item holding this instance, or null for a
    //          top-level instance.
    //
    // Returns true if the instance was added, false if it was rejected.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public bool AddItem(ItemInstance item, ItemInstance? parent)
    {
        if (item.Location.Exists == false)
        {
            DebugLog.Write(LogChannel.Fields, "Character.AddItemBonuses: item " + item.Id +
                " has no position; not added to '" + Name + "'", LogLevel.Warn);
            return false;
        }

        if (_items.TryGetValue(item.Location, out ItemInstance? occupant))
        {
            DebugLog.Write(LogChannel.Fields, "Character.AddItemBonuses: position " + item.Location +
                " already holds item " + occupant.Id + "; item " + item.Id + " not added to '" +
                Name + "'", LogLevel.Warn);
            return false;
        }

        if (item.Parent != null)
        {
            DebugLog.Write(LogChannel.Fields, "Character.AddItemBonuses: item " + item.Id + " at " +
                item.Location + " already has a parent; not added to '" + Name + "'", LogLevel.Warn);
            return false;
        }

        if (parent != null)
        {
            if (_items.TryGetValue(parent.Location, out ItemInstance? heldParent) == false ||
                ReferenceEquals(heldParent, parent) == false)
            {
                DebugLog.Write(LogChannel.Fields, "Character.AddItemBonuses: parent at " + parent.Location +
                    " is not held by '" + Name + "'; item " + item.Id + " not added", LogLevel.Warn);
                return false;
            }

            item.Parent = parent;
            parent.Children.Add(item);
            DebugLog.Write(LogChannel.Fields, "Character.AddItemBonuses: linked item " + item.Id + " at " +
                item.Location + " under parent " + parent.Id + " at " + parent.Location, LogLevel.Trace);
        }

        _items[item.Location] = item;
        DebugLog.Write(LogChannel.Fields, "Character.AddItemBonuses: added item " + item.Id + " at " +
            item.Location + " to '" + Name + "'", LogLevel.Trace);
        return true;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetItem
    //
    // Looks up the item instance held by this character at a position.
    //
    // position:  The position to look up.
    // item:      Receives the instance at the position, or null when the position
    //            is invalid or empty.
    //
    // Returns true if an instance is held at the position, false otherwise.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public bool TryGetItem(ItemLocation position, out ItemInstance? item)
    {
        if (position.Exists == false)
        {
            item = null;
            DebugLog.Write(LogChannel.Fields, "Character.TryGetItem: invalid position on '" + Name +
                "'", LogLevel.Warn);
            return false;
        }

        if (_items.TryGetValue(position, out item) == false)
        {
            DebugLog.Write(LogChannel.Fields, "Character.TryGetItem: no item at " + position +
                " on '" + Name + "'", LogLevel.Trace);
            return false;
        }

        DebugLog.Write(LogChannel.Fields, "Character.TryGetItem: item " + item.Id + " at " +
            position + " on '" + Name + "'", LogLevel.Trace);
        return true;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetWornItem
    //
    // Looks up the item worn by this character at a worn position: the top-level item held in
    // the Carried storage system at that position, with no sub position and no aug position.
    // Augments socketed in the item are reached through the item's Children.
    //
    // position:  The worn position to look up.
    // item:      Receives the item worn at the position, or null when the position is not a
    //            worn position or is empty.
    //
    // Returns true if an item is worn at the position, false otherwise.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public bool TryGetWornItem(WornPosition position, out ItemInstance? item)
    {
        if (position.IsWorn() == false)
        {
            item = null;
            DebugLog.Write(LogChannel.Fields, "Character.TryGetWornItem: " + (uint)position
                + " is not a worn position on '" + Name + "'", LogLevel.Warn);
            return false;
        }

        ItemLocation location = new ItemLocation(StorageSystem.Carried, (uint)position, ItemLocation.Absent,
            ItemLocation.Absent);
        if (TryGetItem(location, out item) == false)
        {
            DebugLog.Write(LogChannel.Fields, "Character.TryGetWornItem: nothing worn at "
                + position.DisplayName() + " on '" + Name + "'", LogLevel.Trace);
            return false;
        }

        return true;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetWornPosition
    //
    // Tests whether an item location denotes worn equipment.  A location is worn
    // when the storage system is Carried and the main position is one of the
    // named worn positions.
    //
    // Note that multiple items may be at a location (armor + augments).  Callers need to be prepared.
    //
    // storageSystem:  Storage system holding the item
    // mainPosition:   Index within the storage system
    // wornPosition:   Receives the worn position when the location is worn,
    //                 WornPosition.None otherwise
    //
    // Returns true when the location is a worn position, false otherwise.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public static bool TryGetWornPosition(StorageSystem storageSystem, uint mainPosition, out WornPosition wornPosition)
    {
        wornPosition = WornPosition.None;

        if (storageSystem != StorageSystem.Carried)
        {
            return false;
        }

        WornPosition candidate = (WornPosition)mainPosition;

        if (candidate.IsWorn() == false)
        {
            DebugLog.Write(LogChannel.Fields, "TryGetWornPosition: carried position " + mainPosition +
                " is not a worn position", LogLevel.Trace);
            return false;
        }

        wornPosition = candidate;
        DebugLog.Write(LogChannel.Fields, "TryGetWornPosition: worn position " + candidate.DisplayName(), LogLevel.Trace);
        return true;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetActiveSpell
    //
    // Looks up the active spell held by this character at a buff position.
    //
    // position:  The buff position to look up.
    // spell:     Receives the active spell at the position, or null when the position is empty.
    //
    // Returns true if an active spell is held at the position, false otherwise.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public bool TryGetActiveSpell(uint position, out ActiveSpell? spell)
    {
        if (_activeSpells.TryGetValue(position, out spell) == false)
        {
            DebugLog.Write(LogChannel.Fields, "Character.TryGetActiveSpell: no active spell at position " +
                position + " on '" + Name + "'", LogLevel.Trace);
            return false;
        }

        DebugLog.Write(LogChannel.Fields, "Character.TryGetActiveSpell: spell " + spell.SpellId +
            " at position " + position + " on '" + Name + "'", LogLevel.Trace);
        return true;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // RemoveActiveSpell
    //
    // Removes the active spell held by this character at a buff position.  An empty position
    // is left unchanged.
    //
    // position:  The buff position to clear.
    //
    // Returns true if a spell was removed, false if the position was empty.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public bool RemoveActiveSpell(uint position)
    {
        if (_activeSpells.Remove(position, out ActiveSpell? removed) == false)
        {
            DebugLog.Write(LogChannel.Fields, "Character.RemoveActiveSpell: no active spell at position " +
                position + " on '" + Name + "'; nothing removed", LogLevel.Trace);
            return false;
        }

        DebugLog.Write(LogChannel.Fields, "Character.RemoveActiveSpell: removed spell " + removed.SpellId +
            " at position " + position + " from '" + Name + "'", LogLevel.Trace);
        return true;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // RecalculateWornBonuses
    //
    // Sums the bonuses of every item worn by this character and stores the totals, replacing the
    // totals stored before, then recalculates the character's mitigation from the new totals.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void RecalculateWornBonuses()
    {
        _wornBonuses = SumWornBonuses();
        DebugLog.Write(LogChannel.Fields, "Character.RecalculateWornBonuses: '" + Name
            + "' worn bonuses stored, HP " + _wornBonuses.HP + ", mana " + _wornBonuses.Mana + ".",
            LogLevel.Trace);
        RecalculateMitigation();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // RecalculateMitigation
    //
    // Computes this character's mitigation AC and stores it in Mitigation, with the parts of
    // the calculation in ACMitigation.  Both are null when an input is missing.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void RecalculateMitigation()
    {
        ACMitigation = null;

        if (Level.HasValue == false || Agility.HasValue == false || (uint)EQSkill.Defense >= Skills.Length)
        {
            Mitigation = null;
            DebugLog.Write(LogChannel.Fields, "Character.RecalculateMitigation: '" + Name
                + "' has no level, agility, or Defense skill yet; mitigation unknown.", LogLevel.Trace);
            return;
        }

        if (ACMitigationTable.Instance.TryGet(Class, Level.Value, out ACMitigationRecord? row) == false)
        {
            Mitigation = null;
            DebugLog.Write(LogChannel.Fields, "Character.RecalculateMitigation: '" + Name + "' has no AC mitigation row for "
                + Class + " at level " + Level.Value + "; mitigation unknown.", LogLevel.Warn);
            return;
        }

        long itemPart = (long)_wornBonuses.AC * ItemACNumerator / ItemACDenominator;
        if (ClassDefenseDivisor.TryGetValue(Class, out uint defenseDivisor) == false)
        {
            defenseDivisor = DefaultDefenseDivisor;
        }
        long defensePart = Skills[(uint)EQSkill.Defense] / defenseDivisor;
        DebugLog.Write(LogChannel.Fields, "Character.RecalculateMitigation: '" + Name + "' Defense skill "
            + Skills[(uint)EQSkill.Defense] + " with divisor " + defenseDivisor + " for " + Class + " gives "
            + defensePart + " AC.", LogLevel.Trace);

        long agility = (long)Agility.Value + _wornBonuses.Agility + _wornBonuses.HeroicAgility;
        long agilityPart = 0;
        if (agility > AgilityThreshold)
        {
            agilityPart = agility / AgilityDivisor;
        }

        ClassACBonus.TryGetValue(Class, out uint classBonus);
        uint raceBonus = 0;
        if (Race.HasValue)
        {
            RaceACBonus.TryGetValue(Race.Value, out raceBonus);
        }

        long total = itemPart + defensePart + agilityPart + classBonus + raceBonus;
        if (total < 0)
        {
            total = 0;
        }

        long shieldAC = 0;
        if (TryGetWornItem(WornPosition.Secondary, out ItemInstance? secondary) && secondary != null
            && ItemRepository.Instance.TryGet(secondary.Id, out ItemRecord? secondaryRecord)
            && (ItemType)secondaryRecord.ItemType1 == ItemType.Shield)
        {
            shieldAC = secondaryRecord.PlusAC;
        }

        long capPercent = SumCurrentAAEffects(SPAId.ArmorClassLimit);
        long capRaise = row.ACCap * capPercent / 100;
        long cap = row.ACCap + capRaise + shieldAC;

        long mitigation = total;
        if (total > cap)
        {
            mitigation = cap + (long)((total - cap) * row.SoftCapMultiplier);
        }

        Mitigation = (uint)mitigation;

        // the elements that make up mitigation, mainly for debug
        ACMitigation = new ACMitigation
        {
            Level = Level.Value,
            DefenseSkill = Skills[(uint)EQSkill.Defense],
            BaseAgility = Agility.Value,
            WornAgility = _wornBonuses.Agility,
            WornHeroicAgility = _wornBonuses.HeroicAgility,
            Agility = agility,
            ScaledItemAC = _wornBonuses.AC,
            UnscaledItemAC = _wornBonuses.UnscaledAC,
            ItemPart = itemPart,
            DefensePart = defensePart,
            AgilityPart = agilityPart,
            ClassBonus = classBonus,
            RaceBonus = raceBonus,
            Total = total,
            ShieldAC = shieldAC,
            TableCap = row.ACCap,
            CapPercent = capPercent,
            Cap = cap,
            SoftCapMultiplier = row.SoftCapMultiplier,
            Mitigation = (uint)mitigation
        };

        DebugLog.Write(LogChannel.Fields, "Character.RecalculateMitigation: '" + Name + "' mitigation " + Mitigation
            + " AC: item " + itemPart + " AC, defense " + defensePart + " AC, agility " + agilityPart + " AC, class "
             + classBonus + " AC, race " + raceBonus + " AC, total " + total + " AC, cap " + cap + " AC (table "
            + row.ACCap + " AC raised " + capPercent + "% = " + capRaise + " AC, shield " + shieldAC
            + " AC), multiplier " + row.SoftCapMultiplier + ".", LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SumCurrentAAEffects
    //
    // Adds up the Base of every effect with the given SPA across this character's owned AAs.
    // For each owned AA the rank used is the current rank at the character's level, which is
    // lower than the owned rank when the owned rank requires a higher level.  An owned AA with
    // no current rank adds nothing.  A current rank that is an estimate is counted.  A
    // character with no level gets 0.
    //
    // spa:  The effect to sum.
    //
    // Returns the sum of the Base values.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private long SumCurrentAAEffects(SPAId spa)
    {
        if (Level.HasValue == false)
        {
            DebugLog.Write(LogChannel.Fields, "Character.SumCurrentAAEffects: '" + Name + "' has no level; SPA "
                + (uint)spa + " (" + spa + ") sums to 0.", LogLevel.Trace);
            return 0;
        }

        long sum = 0;
        uint contributing = 0;
        uint estimated = 0;
        uint withoutRank = 0;

        foreach (AAId ownedId in _ownedAAs)
        {
            if (AARepository.Instance.FindCurrentRank(ownedId, Level.Value, out AARecord? record, out bool exact) == false)
            {
                withoutRank++;
                continue;
            }

            foreach (AAEffect effect in record.Effects)
            {
                if (effect.Spa != spa)
                {
                    continue;
                }

                sum += effect.Base;
                contributing++;
                if (exact == false)
                {
                    estimated++;
                }

                DebugLog.Write(LogChannel.Fields, "Character.SumCurrentAAEffects: '" + Name + "' AA " + record.Id + " '"
                    + record.Name + "' rank " + record.Rank + " adds " + effect.Base + " for SPA " + (uint)spa + " ("
                    + spa + "), exact " + exact + ".", LogLevel.Trace);
            }
        }

        DebugLog.Write(LogChannel.Fields, "Character.SumCurrentAAEffects: '" + Name + "' SPA " + (uint)spa + " (" + spa
            + ") sums to " + sum + " from " + contributing + " effects, " + estimated + " from estimated ranks, across "
            + _ownedAAs.Count + " owned AAs, " + withoutRank + " with no current rank.", LogLevel.Trace);
        return sum;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SumWornBonuses
    //
    // Builds new bonus totals from every item worn by this character.  A worn item is a
    // top-level item held in the Carried storage system at a worn position.  Each worn item's
    // bonuses and those of the items socketed in it are added together, then the combined
    // total is added to the character's totals, adjusted by the worn item's recommended level.
    // An item whose definition is not found is logged and skipped.  A character with no level
    // gets empty totals.
    //
    // Returns new totals holding the effective bonuses of the worn items.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public StatBonuses SumWornBonuses()
    {
        StatBonuses bonuses = new StatBonuses();

        if (Level.HasValue == false)
        {
            DebugLog.Write(LogChannel.Fields, "Character.SumWornBonuses: '" + Name +
                "' has no level; bonuses cannot be adjusted, returning empty totals", LogLevel.Warn);
            return bonuses;
        }

        uint characterLevel = Level.Value;
        uint counted = 0;
        uint missing = 0;

        foreach (ItemInstance item in _items.Values)
        {
            if (item.Parent != null)
            {
                continue;
            }

            ItemLocation location = item.Location;
            if (TryGetWornPosition(location.Storage, location.MainPosition, out WornPosition wornPosition) == false)
            {
                continue;
            }

            if (ItemRepository.Instance.TryGet(item.Id, out ItemRecord? record) == false)
            {
                missing++;
                DebugLog.Write(LogChannel.Fields, "Character.SumWornBonuses: no definition for worn item " +
                    item.Id + " at " + location + " on '" + Name + "'; skipped with its children", LogLevel.Warn);
                continue;
            }

            StatBonuses itemTotals = new StatBonuses();
            itemTotals.AddItemBonuses(record);
            counted++;

            foreach (ItemInstance child in item.Children)
            {
                if (ItemRepository.Instance.TryGet(child.Id, out ItemRecord? childRecord) == false)
                {
                    missing++;
                    DebugLog.Write(LogChannel.Fields, "Character.SumWornBonuses: no definition for item " +
                        child.Id + " at " + child.Location + " in '" + record.Name + "' on '" + Name +
                        "'; skipped", LogLevel.Warn);
                    continue;
                }

                itemTotals.AddItemBonuses(childRecord);
                counted++;
                DebugLog.Write(LogChannel.Fields, "Character.SumWornBonuses: added '" + childRecord.Name +
                    "' in '" + record.Name + "' on '" + Name + "'", LogLevel.Trace);
            }

            bonuses.AddScaledBonuses(itemTotals, characterLevel, record.RecommendedLevel);
            bonuses.UnscaledAC += itemTotals.AC;

            DebugLog.Write(LogChannel.Fields, "Character.SumWornBonuses: added '" + record.Name + "' at " +
                wornPosition.DisplayName() + " on '" + Name + "', item HP " + itemTotals.HP +
                ", recommended level " + record.RecommendedLevel, LogLevel.Trace);
        }

        DebugLog.Write(LogChannel.Fields, "Character.SumWornBonuses: '" + Name + "' worn bonuses from " +
            counted + " items, " + missing + " without definitions: HP " + bonuses.HP + ", mana " +
            bonuses.Mana + ", AC " + bonuses.AC, LogLevel.Trace);

        return bonuses;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SumActiveSpellBonuses
    //
    // Builds new bonus totals from every spell currently affecting this character.  Each
    // spell's stat effects are computed at the level of its caster.  A spell missing from the
    // spell catalog is logged and skipped.
    //
    // Returns new totals holding the bonuses of the active spells.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public StatBonuses SumActiveSpellBonuses()
    {
        StatBonuses bonuses = new StatBonuses();
        uint counted = 0;
        uint missing = 0;

        foreach (ActiveSpell spell in _activeSpells.Values)
        {
            if (SpellCatalog.Instance.TryGet(spell.SpellId, out SpellRecord? record) == false)
            {
                missing++;
                DebugLog.Write(LogChannel.Fields, "Character.SumActiveSpellBonuses: spell " + spell.SpellId +
                    " at position " + spell.Position + " on '" + Name + "' not in spell catalog; skipped",
                    LogLevel.Warn);
                continue;
            }

            bonuses.AddSpellBonuses(record, spell.CasterLevel);
            counted++;
        }

        DebugLog.Write(LogChannel.Fields, "Character.SumActiveSpellBonuses: '" + Name + "' bonuses from " +
            counted + " active spells, " + missing + " not in catalog: HP " + bonuses.HP + ", mana " +
            bonuses.Mana + ", AC " + bonuses.AC, LogLevel.Info);

        return bonuses;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SetActiveSpell
    //
    // Stores an active spell at its buff position on this character, replacing any spell
    // already held at that position.
    //
    // spell:  The active spell to store.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void SetActiveSpell(ActiveSpell spell)
    {
        if (_activeSpells.TryGetValue(spell.Position, out ActiveSpell? previous))
        {
            DebugLog.Write(LogChannel.Fields, "Character.SetActiveSpell: position " + spell.Position +
                " on '" + Name + "' held spell " + previous.SpellId + "; replaced by spell " +
                spell.SpellId, LogLevel.Trace);
        }
        else
        {
            DebugLog.Write(LogChannel.Fields, "Character.SetActiveSpell: stored spell " + spell.SpellId +
                " at position " + spell.Position + " on '" + Name + "'", LogLevel.Trace);
        }

        _activeSpells[spell.Position] = spell;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SetZonePlacement
    //
    // Records this character's placement for one of its zone sessions, replacing the placement
    // already held for the same session, or appending when there is none.
    //
    // placement:  The placement to record.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void SetZonePlacement(ZonePlacement placement)
    {
        for (int placementIndex = 0; placementIndex < _zonePlacements.Count; placementIndex++)
        {
            ZonePlacement held = _zonePlacements[placementIndex];
            if (held.SessionId == placement.SessionId)
            {
                _zonePlacements[placementIndex] = placement;
                DebugLog.Write(LogChannel.Fields, "Character.SetZonePlacement: '" + Name + "' session "
                    + placement.SessionId + " spawnId=0x" + held.SpawnId.Value.ToString("X4")
                    + " replaced by 0x" + placement.SpawnId.Value.ToString("X4") + " in zoneId="
                    + placement.ZoneId, LogLevel.Trace);
                return;
            }
        }

        _zonePlacements.Add(placement);
        DebugLog.Write(LogChannel.Fields, "Character.SetZonePlacement: '" + Name + "' session "
            + placement.SessionId + " placed at spawnId=0x" + placement.SpawnId.Value.ToString("X4")
            + " in zoneId=" + placement.ZoneId + ", " + _zonePlacements.Count + " placements held",
            LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ClearZonePlacements
    //
    // Removes every zone placement recorded for this character.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void ClearZonePlacements()
    {
        int removedCount = _zonePlacements.Count;
        _zonePlacements.Clear();
        DebugLog.Write(LogChannel.Fields, "Character.ClearZonePlacements: removed " + removedCount +
            " placements from '" + Name + "'", LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SetOwnedAAs
    //
    // Replaces the ids of the AA records this character owns with the given list.
    //
    // ownedAAs:  The id of each AA record the character owns, in profile order.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void SetOwnedAAs(List<AAId> ownedAAs)
    {
        int previousCount = _ownedAAs.Count;
        _ownedAAs = ownedAAs;

        DebugLog.Write(LogChannel.Fields, "Character.SetOwnedAAs: '" + Name + "' now owns " + _ownedAAs.Count
            + " AA records, previously " + previousCount + ".", LogLevel.Trace);

        RecalculateMitigation();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // DescribeStorageLocation
    //
    // Returns a printable string describing a storage system
    //
    // storageSystem:  Storage system holding an item
    //
    // Returns the printable string.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public static string DescribeStorageLocation(StorageSystem storageSystem)
    {
        string description;

        if (StorageSystemExtensions.StorageSystemNames.TryGetValue(storageSystem, out string? storageName))
        {
            description = storageName;
        }
        else
        {
            DebugLog.Write(LogChannel.Fields, "DescribeStorageLocation: unknown storage system " +
                (uint)storageSystem, LogLevel.Warn);
            description = "<unknown>";
        }

        return description;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // DescribePosition
    //
    // Returns a printable string describing a position in a storage system
    //
    // position:  index within the storage system (i.e bag slot)
    //
    // Returns the printable string.
    ///////////////////////////////////////////////////////////////////////////////////////////////

    public static string DescribePosition(uint position)
    {
        const uint NoPosition = 0xFFFF;

        if (position == NoPosition)
        {
            return "None";
        }
        else
        {
            return "Pocket " + position;
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // DescribeLocation
    //
    // Builds a printable description of an item location from the four wire
    // fields of the item serialization header.  Positions are reported as raw
    // 0-based wire values.  Worn positions within the carried storage system are
    // reported by name.  Sub position and aug position are appended only when
    // present (not 0xFFFF).
    //
    // storageSystem:  Storage system holding the item
    // mainPosition:   Index within the storage system
    // subPosition:    Index within a bag at mainPosition, 0xFFFF if none
    // augPosition:    Augment socket index within the item at the location,
    //                 0xFFFF if none
    //
    // Returns the printable location string.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public static string DescribeLocation(StorageSystem storageSystem, uint mainPosition, uint subPosition, uint augPosition)
    {
        const uint NoPosition = 0xFFFF;
        const uint AmmoPosition = 22;

        string location;

        if (storageSystem == StorageSystem.Carried)
        {
            WornPosition wornPosition = (WornPosition)mainPosition;

            if (wornPosition.IsWorn())
            {
                location = "Worn: " + wornPosition.DisplayName();
            }
            else if (mainPosition == AmmoPosition)
            {
                location = "Ammo ";
            }
            else if (mainPosition >= 23 && mainPosition <= 34)
            {
                location = "Inventory " + (mainPosition - 23);
            }
            else if (mainPosition == 35)
            {
                location = "Cursor";
            }
            else
            {
                DebugLog.Write(LogChannel.Fields, "DescribeLocation: unknown carried position " + mainPosition, LogLevel.Warn);
                location = "Carried " + mainPosition;
            }
        }
        else
        {
            if (StorageSystemExtensions.StorageSystemNames.TryGetValue(storageSystem, out string? storageName))
            {
                location = storageName + " " + mainPosition;
            }
            else
            {
                DebugLog.Write(LogChannel.Fields, "DescribeLocation: unknown storage system " + (uint)storageSystem, LogLevel.Warn);
                location = "Storage system " + (uint)storageSystem + " " + mainPosition;
            }
        }

        if (subPosition != NoPosition)
        {
            location += ", pocket " + subPosition;
        }

        if (augPosition != NoPosition)
        {
            location += ", augment " + augPosition;
        }

        return location;
    }
}

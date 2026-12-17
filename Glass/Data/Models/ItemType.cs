using Glass.Core.Logging;

namespace Glass.Data.Models;

///////////////////////////////////////////////////////////////////////////////////////////////
// ItemType
//
// Item types, with each member set to the raw wire value of the item's primary type
// (ItemRecord.ItemType1).  Only identified values are named.
///////////////////////////////////////////////////////////////////////////////////////////////
public enum ItemType : byte
{
    OneHandSlashing = 0,
    TwoHandSlashing = 1,
    OneHandPiercing = 2,
    OneHandBlunt = 3,
    TwoHandBlunt = 4,
    Bow = 5,
    LargeThrowing = 7,
    Shield = 8,
    Armor = 10,
    Miscellaneous = 11,
    LockPick = 12,
    Food = 14,
    Drink = 15,
    Light = 16,
    Combinable = 17,
    Bandage = 18,
    SmallThrowing = 19,
    Scroll = 20,
    Potion = 21,
    WindInstrument = 23,
    StringedInstrument = 24,
    BrassInstrument = 25,
    PercussionInstrument = 26,
    Arrow = 27,
    Jewelry = 29,
    Skull = 30,
    Book = 31,
    Note = 32,
    Key = 33,
    Coin = 34,
    TwoHandPiercing = 35,
    FishingPole = 36,
    FishingBait = 37,
    Alcohol = 38,
    Compass = 40,
    Poison = 42,
    HandToHand = 45,
    Charm = 52,
    Dye = 53,
    Augmentation = 54,
    AugmentationSolvent = 55,
    AugmentationDistiller = 56,
    FellowshipKit = 58,
    Recipe = 60,
    AdvancedRecipe = 61,
    Journal = 62,
    AlternateCurrency = 63,
    PerfectedAugmentationDistiller = 64,
    Container = 67,
    Mount = 68,
    Metamorph = 70,
    Teleport = 72
}

///////////////////////////////////////////////////////////////////////////////////////////////
// ItemTypeExtensions
//
// Display names for ItemType values.
///////////////////////////////////////////////////////////////////////////////////////////////
public static class ItemTypeExtensions
{
    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Names
    //
    // Printable names for the item types, keyed by item type.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private static readonly Dictionary<ItemType, string> Names = new Dictionary<ItemType, string>()
    {
        { ItemType.OneHandSlashing,                "1H Slashing" },
        { ItemType.TwoHandSlashing,                "2H Slashing" },
        { ItemType.OneHandPiercing,                "1H Piercing" },
        { ItemType.OneHandBlunt,                   "1H Blunt" },
        { ItemType.TwoHandBlunt,                   "2H Blunt" },
        { ItemType.Bow,                            "Bow" },
        { ItemType.LargeThrowing,                  "Large Throwing" },
        { ItemType.Shield,                         "Shield" },
        { ItemType.Armor,                          "Armor" },
        { ItemType.Miscellaneous,                  "Miscellaneous" },
        { ItemType.LockPick,                       "Lock Pick" },
        { ItemType.Food,                           "Food" },
        { ItemType.Drink,                          "Drink" },
        { ItemType.Light,                          "Light" },
        { ItemType.Combinable,                     "Combinable" },
        { ItemType.Bandage,                        "Bandage" },
        { ItemType.SmallThrowing,                  "Small Throwing" },
        { ItemType.Scroll,                         "Scroll" },
        { ItemType.Potion,                         "Potion" },
        { ItemType.WindInstrument,                 "Wind Instrument" },
        { ItemType.StringedInstrument,             "Stringed Instrument" },
        { ItemType.BrassInstrument,                "Brass Instrument" },
        { ItemType.PercussionInstrument,           "Percussion Instrument" },
        { ItemType.Arrow,                          "Arrow" },
        { ItemType.Jewelry,                        "Jewelry" },
        { ItemType.Skull,                          "Skull" },
        { ItemType.Book,                           "Book" },
        { ItemType.Note,                           "Note" },
        { ItemType.Key,                            "Key" },
        { ItemType.Coin,                           "Coin" },
        { ItemType.TwoHandPiercing,                "2H Piercing" },
        { ItemType.FishingPole,                    "Fishing Pole" },
        { ItemType.FishingBait,                    "Fishing Bait" },
        { ItemType.Alcohol,                        "Alcohol" },
        { ItemType.Compass,                        "Compass" },
        { ItemType.Poison,                         "Poison" },
        { ItemType.HandToHand,                     "Hand to Hand" },
        { ItemType.Charm,                          "Charm" },
        { ItemType.Dye,                            "Dye" },
        { ItemType.Augmentation,                   "Augmentation" },
        { ItemType.AugmentationSolvent,            "Augmentation Solvent" },
        { ItemType.AugmentationDistiller,          "Augmentation Distiller" },
        { ItemType.FellowshipKit,                  "Fellowship Kit" },
        { ItemType.Recipe,                         "Recipe" },
        { ItemType.AdvancedRecipe,                 "Advanced Recipe" },
        { ItemType.Journal,                        "Journal" },
        { ItemType.AlternateCurrency,              "Alternate Currency" },
        { ItemType.PerfectedAugmentationDistiller, "Perfected Augmentation Distiller" },
        { ItemType.Container,                      "Container" },
        { ItemType.Mount,                          "Mount" },
        { ItemType.Metamorph,                      "Metamorph" },
        { ItemType.Teleport,                       "Teleport" }
    };

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ToDisplayString
    //
    // Looks up the printable name of an item type.  Returns a descriptive placeholder for
    // unknown values rather than throwing.
    //
    // itemType:  The item type to query.
    //
    // Returns the item type name, or "Unknown(n)" when the value is not in the table.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public static string ToDisplayString(this ItemType itemType)
    {
        if (Names.TryGetValue(itemType, out string? name))
        {
            return name;
        }

        DebugLog.Write(LogChannel.Fields, "ItemTypeExtensions.ToDisplayString: item type " + (uint)itemType
            + " not in table, returning 'Unknown'.", LogLevel.Warn);
        return "Unknown (" + (uint)itemType + ")";
    }
}
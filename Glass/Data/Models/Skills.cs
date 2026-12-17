using Glass.Core.Logging;
using System.Collections.Generic;

namespace Glass.Data.Models;

///////////////////////////////////////////////////////////////////////////////////////////////
// EQSkill
//
// Skills, with each member set to the raw wire value of the skill id.  None is the reserved
// no-skill value.
///////////////////////////////////////////////////////////////////////////////////////////////
public enum EQSkill : uint
{
    OneHandBlunt = 0x0,
    OneHandSlashing = 0x1,
    TwoHandBlunt = 0x2,
    TwoHandSlashing = 0x3,
    Abjuration = 0x4,
    Alteration = 0x5,
    ApplyPoison = 0x6,
    Archery = 0x7,
    Backstab = 0x8,
    BindWound = 0x9,
    Bash = 0xA,
    Block = 0xB,
    BrassInstruments = 0xC,
    Channeling = 0xD,
    Conjuration = 0xE,
    Defense = 0xF,
    Disarm = 0x10,
    DisarmTraps = 0x11,
    Divination = 0x12,
    Dodge = 0x13,
    DoubleAttack = 0x14,
    DragonPunch = 0x15,
    DualWield = 0x16,
    EagleStrike = 0x17,
    Evocation = 0x18,
    FeignDeath = 0x19,
    FlyingKick = 0x1A,
    Forage = 0x1B,
    HandToHand = 0x1C,
    Hide = 0x1D,
    Kick = 0x1E,
    Meditate = 0x1F,
    Mend = 0x20,
    Offense = 0x21,
    Parry = 0x22,
    PickLock = 0x23,
    Piercing = 0x24,
    Riposte = 0x25,
    RoundKick = 0x26,
    SafeFall = 0x27,
    SenseHeading = 0x28,
    Singing = 0x29,
    Sneak = 0x2A,
    SpecializeAbjuration = 0x2B,
    SpecializeAlteration = 0x2C,
    SpecializeConjuration = 0x2D,
    SpecializeDivination = 0x2E,
    SpecializeEvocation = 0x2F,
    PickPocket = 0x30,
    StringedInstruments = 0x31,
    Swimming = 0x32,
    Throwing = 0x33,
    TigerClaw = 0x34,
    Tracking = 0x35,
    WindInstruments = 0x36,
    Fishing = 0x37,
    MakePoison = 0x38,
    Tinkering = 0x39,
    Research = 0x3A,
    Alchemy = 0x3B,
    Baking = 0x3C,
    Tailoring = 0x3D,
    SenseTraps = 0x3E,
    Blacksmithing = 0x3F,
    Fletching = 0x40,
    Brewing = 0x41,
    AlcoholTolerance = 0x42,
    Begging = 0x43,
    Jewelry = 0x44,
    Pottery = 0x45,
    PercussionInstruments = 0x46,
    Intimidation = 0x47,
    Berserking = 0x48,
    Taunt = 0x49,
    Spells = 0xE7,
    None = 0xFFFFFFFF
}

///////////////////////////////////////////////////////////////////////////////////////////////
// Skills
//
// Static skill id to skill name reference table. 
///////////////////////////////////////////////////////////////////////////////////////////////
public static class Skills
{
    private static readonly Dictionary<EQSkill, string> Names = new Dictionary<EQSkill, string>()
    {
        { EQSkill.OneHandBlunt, "1H Blunt" },
        { EQSkill.OneHandSlashing, "1H Slashing" },
        { EQSkill.TwoHandBlunt, "2H Blunt" },
        { EQSkill.TwoHandSlashing, "2H Slashing" },
        { EQSkill.Abjuration, "Abjuration" },
        { EQSkill.Alteration, "Alteration" },
        { EQSkill.ApplyPoison, "Apply Poison" },
        { EQSkill.Archery, "Archery" },
        { EQSkill.Backstab, "Backstab" },
        { EQSkill.BindWound, "Bind Wound" },
        { EQSkill.Bash, "Bash" },
        { EQSkill.Block, "Block" },
        { EQSkill.BrassInstruments, "Brass Instruments" },
        { EQSkill.Channeling, "Channeling" },
        { EQSkill.Conjuration, "Conjuration" },
        { EQSkill.Defense, "Defense" },
        { EQSkill.Disarm, "Disarm" },
        { EQSkill.DisarmTraps, "Disarm Traps" },
        { EQSkill.Divination, "Divination" },
        { EQSkill.Dodge, "Dodge" },
        { EQSkill.DoubleAttack, "Double Attack" },
        { EQSkill.DragonPunch, "Dragon Punch" },
        { EQSkill.DualWield, "Dual Wield" },
        { EQSkill.EagleStrike, "Eagle Strike" },
        { EQSkill.Evocation, "Evocation" },
        { EQSkill.FeignDeath, "Feign Death" },
        { EQSkill.FlyingKick, "Flying Kick" },
        { EQSkill.Forage, "Forage" },
        { EQSkill.HandToHand, "Hand to Hand" },
        { EQSkill.Hide, "Hide" },
        { EQSkill.Kick, "Kick" },
        { EQSkill.Meditate, "Meditate" },
        { EQSkill.Mend, "Mend" },
        { EQSkill.Offense, "Offense" },
        { EQSkill.Parry, "Parry" },
        { EQSkill.PickLock, "Pick Lock" },
        { EQSkill.Piercing, "Piercing" },
        { EQSkill.Riposte, "Riposte" },
        { EQSkill.RoundKick, "Round Kick" },
        { EQSkill.SafeFall, "Safe Fall" },
        { EQSkill.SenseHeading, "Sense Heading" },
        { EQSkill.Singing, "Singing" },
        { EQSkill.Sneak, "Sneak" },
        { EQSkill.SpecializeAbjuration, "Specialize Abjuration" },
        { EQSkill.SpecializeAlteration, "Specialize Alteration" },
        { EQSkill.SpecializeConjuration, "Specialize Conjuration" },
        { EQSkill.SpecializeDivination, "Specialize Divination" },
        { EQSkill.SpecializeEvocation, "Specialize Evocation" },
        { EQSkill.PickPocket, "Pick Pocket" },
        { EQSkill.StringedInstruments, "Stringed Instruments" },
        { EQSkill.Swimming, "Swimming" },
        { EQSkill.Throwing, "Throwing" },
        { EQSkill.TigerClaw, "Tiger Claw" },
        { EQSkill.Tracking, "Tracking" },
        { EQSkill.WindInstruments, "Wind Instruments" },
        { EQSkill.Fishing, "Fishing" },
        { EQSkill.MakePoison, "Make Poison" },
        { EQSkill.Tinkering, "Tinkering" },
        { EQSkill.Research, "Research" },
        { EQSkill.Alchemy, "Alchemy" },
        { EQSkill.Baking, "Baking" },
        { EQSkill.Tailoring, "Tailoring" },
        { EQSkill.SenseTraps, "Sense Traps" },
        { EQSkill.Blacksmithing, "Blacksmithing" },
        { EQSkill.Fletching, "Fletching" },
        { EQSkill.Brewing, "Brewing" },
        { EQSkill.AlcoholTolerance, "Alcohol Tolerance" },
        { EQSkill.Begging, "Begging" },
        { EQSkill.Jewelry, "Jewelry" },
        { EQSkill.Pottery, "Pottery" },
        { EQSkill.PercussionInstruments, "Percussion Instruments" },
        { EQSkill.Intimidation, "Intimidation" },
        { EQSkill.Berserking, "Berserking" },
        { EQSkill.Taunt, "Taunt" },
        { EQSkill.Spells, "Spells" },
        { EQSkill.None, "None" }
    };

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // GetSkillName
    //
    // Looks up a skill name. Returns a descriptive placeholder for unknown values rather than
    // throwing.
    //
    // skill:    The skill to query.
    //
    // Returns the skill name, or "Unknown(0x..)" when the skill is not in the table.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public static string GetSkillName(EQSkill skill)
    {
        if (Names.TryGetValue(skill, out string? name))
        {
            return name;
        }

        DebugLog.Write(LogChannel.General, "Skills.GetSkillName: skill=0x" + ((uint)skill).ToString("X2")
            + " not in table, returning 'Unknown'.", LogLevel.Warn);
        return "Unknown(0x" + ((uint)skill).ToString("X2") + ")";
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // IsIdentified
    //
    // Tests whether a skill is an identified skill: one with a name in the table.  None is not
    // a skill and is not identified.
    //
    // skill:  The skill to test.
    //
    // Returns true if the skill is identified, false otherwise.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public static bool IsIdentified(EQSkill skill)
    {
        if (skill == EQSkill.None)
        {
            DebugLog.Write(LogChannel.General, "Skills.IsIdentified: skill is None, not identified.",
                LogLevel.Trace);
            return false;
        }

        if (!Names.ContainsKey(skill))
        {
            DebugLog.Write(LogChannel.General, "Skills.IsIdentified: skill=0x" + ((uint)skill).ToString("X2")
                + " is not in the table.", LogLevel.Trace);
            return false;
        }

        return true;
    }
}
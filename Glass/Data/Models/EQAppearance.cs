using Glass.Core.Logging;
using System.Collections.Generic;

namespace Glass.Data.Models;

///////////////////////////////////////////////////////////////////////////////////////////////
// EQAppearance
//
// Appearance codes
///////////////////////////////////////////////////////////////////////////////////////////////
public enum EQAppearance
{
    Death = 0,
    LevelUp = 1,
    MaxHealth = 2,
    Invisibility = 3,
    PVP = 4,
    Light = 5,
    Animation = 14,
    Sneak = 15,
    SpawnID = 16,
    Health = 17,
    Linkdead = 18,
    Fly = 19,
    GM = 20,
    Anonymous = 21,
    GuildID = 22,
    GuildRank = 23,
    AFK = 24,
    Pet = 25,
    Summoned = 27,
    Split = 28,
    Size = 29,
    Type = 30,
    NameColor = 31,
    AARank = 32,
    CancelSneakHide = 33,
    AreaHealthRegen = 35,
    AreaManaRegen = 36,
    AreaEnduranceRegen = 37,
    FreezeBeneficialBuffs = 38,
    NPCTint = 39,
    GroupAutoConsent = 40,
    RaidAutoConsent = 41,
    GuildAutoConsent = 42,
    ShowHelm = 43,
    DamageState = 44,
    EQPlayers = 45,
    FindBits = 46,
    TextureType = 47,
    FacePick = 49,
    AntiCheat = 51,
    GuildShow = 52,
    OfflineMode = 53
}

public enum Animation
{
    Standing = 100,
    Freeze = 102,
    Looting = 105,
    Sitting = 110,
    Crouching = 111,
    Lying = 115
}
public static class EQAppearanceExtensions
{
    ///////////////////////////////////////////////////////////////////////////////////////////////
    // EQAppearances
    //
    // Printable names for the appearances
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public static readonly Dictionary<EQAppearance, string> EQAppearances = new Dictionary<EQAppearance, string>()
    {
        {EQAppearance.Death, "Death" },
        {EQAppearance.LevelUp, "Level Up" },
        {EQAppearance.MaxHealth, "MaxHealth" },
        {EQAppearance.Invisibility, "Invisible" },
        {EQAppearance.PVP, "PVP" },
        {EQAppearance.Light, "Generates light" },
        {EQAppearance.Animation, "Animation" },
        {EQAppearance.Sneak, "Sneak" },
        {EQAppearance.SpawnID, "SpawnID" },
        {EQAppearance.Health, "Health" },
        {EQAppearance.Linkdead, "Linkdead" },
        {EQAppearance.Fly, "Fly Mode" },
        {EQAppearance.GM, "GM" },
        {EQAppearance.Anonymous, "Anonymous" },
        {EQAppearance.GuildID, "Guild ID" },
        {EQAppearance.GuildRank, "Guild Rank" },
        {EQAppearance.AFK, "AFK" },
        {EQAppearance.Pet, "Pet Owner" },
        {EQAppearance.Summoned, "Summoned" },
        {EQAppearance.Split, "Auto Split" },
        {EQAppearance.Size, "Spawn Size" },
        {EQAppearance.Type, "Spawn Type" },
        {EQAppearance.NameColor, "Name Color" },
        {EQAppearance.AARank, "AA Rank Title ID" },
        {EQAppearance.CancelSneakHide, "Cancel Hide and Sneak" },
        {EQAppearance.AreaHealthRegen, "Guild Hall Pool Health Regen" },
        {EQAppearance.AreaManaRegen, "Guild Hall Pool Mana Regen" },
        {EQAppearance.AreaEnduranceRegen, "Guild Hall Pool Endurance Regen" },
        {EQAppearance.FreezeBeneficialBuffs, "Freeze Beneficial Buffs" },
        {EQAppearance.NPCTint, "NPC Tint" },
        {EQAppearance.GroupAutoConsent, "Group AutoConsent" },
        {EQAppearance.RaidAutoConsent, "Raid AutoConsent" },
        {EQAppearance.GuildAutoConsent, "Guild AutoConsent" },
        {EQAppearance.ShowHelm, "Show Helm" },
        {EQAppearance.DamageState, "Damage State" },
        {EQAppearance.EQPlayers, "EQ Players Update" },
        {EQAppearance.FindBits, "Find Bits" },
        {EQAppearance.TextureType, "Texture Type" },
        {EQAppearance.FacePick, "Face Pick Window" },
        {EQAppearance.AntiCheat, "Anti Cheat" },
        {EQAppearance.GuildShow, "Show Guild Name" },
        {EQAppearance.OfflineMode, "Offline Mode" },
    };

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ToDisplayString
    //
    // Looks up the printable name of an appearance.  Returns a descriptive placeholder for unknown
    // values rather than throwing.
    //
    // appearance:  The appearance code to query.
    //
    // Returns the appearance name, or "Unknown(n)" when the value is not in the table.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public static string ToDisplayString(this EQAppearance appearance)
    {
        if (EQAppearances.TryGetValue(appearance, out string? name))
        {
            return name;
        }

        DebugLog.Write(LogChannel.Fields, "EQAppearanceExtensions.ToDisplayString: Appearance code " +
            (uint)appearance + " not in table, returning 'Unknown'.", LogLevel.Warn);
        return "Unknown(" + (uint)appearance + ")";
    }
}

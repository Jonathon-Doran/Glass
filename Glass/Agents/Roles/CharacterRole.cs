using Glass.Core.Logging;

namespace Glass.Agents.Roles;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// CharacterRole
//
// The jobs a character can be given in a group or raid, in the order they are filled.  A character can hold more than
// one.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public enum CharacterRole : uint
{
    MainTank = 0,           // holds the main target's aggro and takes its damage
    OffTank = 1,            // holds adds, and takes over when the main tank cannot
    PrimaryHealing = 2,     // sustained healing of a tank
    PatchHealing = 3,       // fast heals when the primary healing is not enough
    MeleeDps = 4,
    CasterDps = 5,
    CrowdControl = 6        // keeps adds out of the fight
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// CharacterRoleExtensions
//
// Display names for the character roles.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public static class CharacterRoleExtensions
{
    private static readonly Dictionary<CharacterRole, string> Names = new Dictionary<CharacterRole, string>()
    {
        { CharacterRole.MainTank, "Main tank" },
        { CharacterRole.OffTank, "Off tank" },
        { CharacterRole.PrimaryHealing, "Primary healing" },
        { CharacterRole.PatchHealing, "Patch healing" },
        { CharacterRole.MeleeDps, "M-DPS" },
        { CharacterRole.CasterDps, "C-DPS" },
        { CharacterRole.CrowdControl, "CC" }
    };

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ToDisplayString
    //
    // Looks up the display name of a character role.
    //
    // role:  The role to name.
    //
    // Returns the name, or the role number as text when the value has no name.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static string ToDisplayString(this CharacterRole role)
    {
        if (Names.TryGetValue(role, out string? name))
        {
            return name;
        }

        DebugLog.Write(LogChannel.General, "CharacterRoleExtensions.ToDisplayString: role " + (uint)role
            + " has no name, returning the number.", LogLevel.Warn);
        return ((uint)role).ToString();
    }
}


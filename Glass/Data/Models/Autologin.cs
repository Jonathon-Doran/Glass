using Glass.Core.Logging;

namespace Glass.Data.Models;

///////////////////////////////////////////////////////////////////////////////////////////////
// LoginStage
//
// The stages a client passes through from startup to being in the world, in order, followed
// by the dialogs that can appear over the Password stage.  The values are the stage numbers
// stored in the database.  None means no stage is recognized.
///////////////////////////////////////////////////////////////////////////////////////////////
public enum LoginStage : uint
{
    None = 0,
    Eula = 1,               // license agreement dialog
    Logo = 2,               // Daybreak logo
    MainMenu = 3,
    Password = 4,           // user name and password boxes
    ServerSelect = 5,
    Loading = 6,            // loading screen with the progress bar
    CharacterSelect = 7,
    InWorld = 8,
    InvalidPassword = 9,    // dialog reporting that the user name or password was not valid
    FailedAttempts = 10     // dialog reporting failed login attempts since the last login
}
///////////////////////////////////////////////////////////////////////////////////////////////
// LoginAnchor
//
// The point on the client frame that a probe or marker offset is measured from.  The values
// are the anchor numbers stored in the database.
///////////////////////////////////////////////////////////////////////////////////////////////
public enum LoginAnchor : uint
{
    FrameCenter = 0,
    TopLeft = 1
}

///////////////////////////////////////////////////////////////////////////////////////////////
// LoginMarkerKind
//
// What happens at a marker during login.  The values are the kind numbers stored in the
// database.
///////////////////////////////////////////////////////////////////////////////////////////////
public enum LoginMarkerKind : uint
{
    Click = 0,              // a mouse click at the marker
    Keys = 1                // keys typed while this control has the input
}

///////////////////////////////////////////////////////////////////////////////////////////////
// AutologinMode
//
// Which clients autologin acts on.
///////////////////////////////////////////////////////////////////////////////////////////////
public enum AutologinMode
{
    Off,                    // no client is logged in automatically
    All,                    // every client that is being watched
    Current                 // only the activated client
}

///////////////////////////////////////////////////////////////////////////////////////////////
// LoginStageExtensions
//
// Display names for the login stages.
///////////////////////////////////////////////////////////////////////////////////////////////
public static class LoginStageExtensions
{
    private static readonly Dictionary<LoginStage, string> Names = new Dictionary<LoginStage, string>()
    {
        { LoginStage.None, "None" },
        { LoginStage.Eula, "EULA" },
        { LoginStage.Logo, "Daybreak logo" },
        { LoginStage.MainMenu, "Main menu" },
        { LoginStage.Password, "Password" },
        { LoginStage.ServerSelect, "Server select" },
        { LoginStage.Loading, "Loading" },
        { LoginStage.CharacterSelect, "Character select" },
        { LoginStage.InWorld, "In world" },
        { LoginStage.InvalidPassword, "Invalid password" },
        { LoginStage.FailedAttempts, "Failed attempts notice" }
    };

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ToDisplayString
    //
    // Looks up the display name of a login stage.
    //
    // stage:  The stage to name.
    //
    // Returns the name, or the stage number as text when the value has no name.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public static string ToDisplayString(this LoginStage stage)
    {
        if (Names.TryGetValue(stage, out string? name))
        {
            return name;
        }

        DebugLog.Write(LogChannel.General, "LoginStageExtensions.ToDisplayString: stage " + (uint)stage
            + " has no name, returning the number.", LogLevel.Warn);
        return ((uint)stage).ToString();
    }
}

///////////////////////////////////////////////////////////////////////////////////////////////
// LoginStageProbe
//
// One pixel test used to recognize a login stage: a point on the client frame, the color
// expected there, and how far the color may differ.
///////////////////////////////////////////////////////////////////////////////////////////////
public class LoginStageProbe
{
    public LoginStage Stage { get; }
    public LoginAnchor Anchor { get; }
    public int X { get; }                           // pixels right of the anchor
    public int Y { get; }                           // pixels below the anchor
    public byte Red { get; }
    public byte Green { get; }
    public byte Blue { get; }
    public byte Tolerance { get; }                  // largest difference allowed in any one channel

    ///////////////////////////////////////////////////////////////////////////////////////////
    // LoginStageProbe (constructor)
    //
    // stage:      The stage the probe helps recognize.
    // anchor:     The point the offset is measured from.
    // x:          The offset right of the anchor, in pixels.
    // y:          The offset below the anchor, in pixels.
    // red:        The expected red value.
    // green:      The expected green value.
    // blue:       The expected blue value.
    // tolerance:  The largest difference allowed in any one channel.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public LoginStageProbe(LoginStage stage, LoginAnchor anchor, int x, int y, byte red, byte green, byte blue,
        byte tolerance)
    {
        Stage = stage;
        Anchor = anchor;
        X = x;
        Y = y;
        Red = red;
        Green = green;
        Blue = blue;
        Tolerance = tolerance;
    }
}

///////////////////////////////////////////////////////////////////////////////////////////////
// LoginStageMarker
//
// One place on the client frame where something happens at a login stage: a mouse click, or
// keys typed.  X and Y give the center of the marker and change when the marker is moved.
///////////////////////////////////////////////////////////////////////////////////////////////
public class LoginStageMarker
{
    public DatabaseId Id { get; }                   // row id in LoginStageMarkers
    public LoginStage Stage { get; }
    public LoginMarkerKind Kind { get; }
    public LoginAnchor Anchor { get; }
    public int X { get; set; }                      // pixels right of the anchor
    public int Y { get; set; }                      // pixels below the anchor
    public string Name { get; }                     // what the marker points at

    ///////////////////////////////////////////////////////////////////////////////////////////
    // LoginStageMarker (constructor)
    //
    // id:      The row id of the marker.
    // stage:   The stage the marker belongs to.
    // kind:    What happens at the marker.
    // anchor:  The point the offset is measured from.
    // x:       The offset right of the anchor, in pixels.
    // y:       The offset below the anchor, in pixels.
    // name:    What the marker points at.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public LoginStageMarker(DatabaseId id, LoginStage stage, LoginMarkerKind kind, LoginAnchor anchor, int x, int y,
        string name)
    {
        Id = id;
        Stage = stage;
        Kind = kind;
        Anchor = anchor;
        X = x;
        Y = y;
        Name = name;
    }
}
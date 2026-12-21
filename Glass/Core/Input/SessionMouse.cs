using Glass.Core.Logging;

namespace Glass.Core.Input;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// SessionMouse
//
// Mouse actions sent to one Inner Space session.  Each action is one method of the Inner Space Mouse object, run in
// that session by ISXGlass.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public static class SessionMouse
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Send
    //
    // Sends one Mouse object method to a session.  Nothing is sent when the session name or the method is empty.
    //
    // sessionName:  The Inner Space session the method runs in.
    // method:       The Mouse object method name, spelled as Inner Space spells it.
    // arguments:    The method's arguments separated by spaces, or an empty string when it takes none.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void Send(string sessionName, string method, string arguments)
    {
        if (string.IsNullOrEmpty(sessionName) || string.IsNullOrEmpty(method))
        {
            DebugLog.Write(LogChannel.Sessions, "SessionMouse.Send: session name '" + sessionName + "' or method '"
                + method + "' is empty; nothing sent.", LogLevel.Warn);
            return;
        }

        string command = "mouse " + sessionName + " " + method;
        if (arguments.Length > 0)
        {
            command += " " + arguments;
        }

        DebugLog.Write(LogChannel.Sessions, "SessionMouse.Send: sending '" + command + "'.", defaultLoglevel);
        GlassContext.ISXGlassPipe.Send(command);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetPosition
    //
    // Moves a session's mouse pointer.
    //
    // sessionName:  The Inner Space session whose pointer moves.
    // x:            The horizontal position in pixels, measured from the left edge of the screen.
    // y:            The vertical position in pixels, measured from the top edge of the screen.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void SetPosition(string sessionName, int x, int y)
    {
        Send(sessionName, "SetPosition", x + " " + y);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // LeftClick
    //
    // Presses and immediately releases the left mouse button in a session.
    //
    // sessionName:  The Inner Space session that receives the click.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void LeftClick(string sessionName)
    {
        Send(sessionName, "LeftClick", string.Empty);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RightClick
    //
    // Presses and immediately releases the right mouse button in a session.
    //
    // sessionName:  The Inner Space session that receives the click.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void RightClick(string sessionName)
    {
        Send(sessionName, "RightClick", string.Empty);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // HoldLeft
    //
    // Presses and holds the left mouse button in a session.
    //
    // sessionName:  The Inner Space session whose button is pressed.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void HoldLeft(string sessionName)
    {
        Send(sessionName, "HoldLeft", string.Empty);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ReleaseLeft
    //
    // Releases the left mouse button in a session.
    //
    // sessionName:  The Inner Space session whose button is released.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void ReleaseLeft(string sessionName)
    {
        Send(sessionName, "ReleaseLeft", string.Empty);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // HoldRight
    //
    // Presses and holds the right mouse button in a session.
    //
    // sessionName:  The Inner Space session whose button is pressed.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void HoldRight(string sessionName)
    {
        Send(sessionName, "HoldRight", string.Empty);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ReleaseRight
    //
    // Releases the right mouse button in a session.
    //
    // sessionName:  The Inner Space session whose button is released.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void ReleaseRight(string sessionName)
    {
        Send(sessionName, "ReleaseRight", string.Empty);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Wheel
    //
    // Turns the mouse wheel in a session.
    //
    // sessionName:  The Inner Space session whose wheel turns.
    // amount:       The wheel amount, passed to Inner Space as given.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void Wheel(string sessionName, int amount)
    {
        Send(sessionName, "Wheel", amount.ToString());
    }
}

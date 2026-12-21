using Glass.Core.Logging;

namespace Glass.Core;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// SessionKeyboard
//
// Keyboard actions sent to one Inner Space session: single keys by name, and typed text.  ISXGlass runs each action
// in that session.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public static class SessionKeyboard
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SendKey
    //
    // Sends one key action to a session.  Nothing is sent when the session name or the key name is empty.
    //
    // sessionName:  The Inner Space session that receives the key.
    // action:       "press", "hold" or "release".
    // keyName:      The key's name, spelled as Inner Space spells it.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static void SendKey(string sessionName, string action, string keyName)
    {
        if (string.IsNullOrEmpty(sessionName) || string.IsNullOrEmpty(keyName))
        {
            DebugLog.Write(LogChannel.Sessions, "SessionKeyboard.SendKey: session name '" + sessionName
                + "' or key name '" + keyName + "' is empty; nothing sent.", LogLevel.Warn);
            return;
        }

        string command = "key " + sessionName + " " + action + " " + keyName;
        DebugLog.Write(LogChannel.Sessions, "SessionKeyboard.SendKey: sending '" + command + "'.", defaultLoglevel);
        GlassContext.ISXGlassPipe.Send(command);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Press
    //
    // Presses and releases one key in a session.
    //
    // sessionName:  The Inner Space session that receives the key.
    // keyName:      The key's name, spelled as Inner Space spells it.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void Press(string sessionName, string keyName)
    {
        SendKey(sessionName, "press", keyName);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Hold
    //
    // Presses one key in a session and keeps it down.
    //
    // sessionName:  The Inner Space session that receives the key.
    // keyName:      The key's name, spelled as Inner Space spells it.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void Hold(string sessionName, string keyName)
    {
        SendKey(sessionName, "hold", keyName);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Release
    //
    // Releases one key in a session.
    //
    // sessionName:  The Inner Space session that receives the key.
    // keyName:      The key's name, spelled as Inner Space spells it.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void Release(string sessionName, string keyName)
    {
        SendKey(sessionName, "release", keyName);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Type
    //
    // Types text into a session, one character at a time.  The text is never logged, only its length.  Nothing is
    // sent when the session name or the text is empty, or when the ISXGlass pipe is not connected.
    //
    // sessionName:  The Inner Space session that receives the text.
    // text:         The characters to type.
    // delayBaseMs:  The base of the randomized delay after each character, in milliseconds.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void Type(string sessionName, string text, uint delayBaseMs)
    {
        if (string.IsNullOrEmpty(sessionName) || string.IsNullOrEmpty(text))
        {
            DebugLog.Write(LogChannel.Sessions, "SessionKeyboard.Type: session name '" + sessionName
                + "' is empty or there is no text; nothing sent.", LogLevel.Warn);
            return;
        }

        if (!GlassContext.ISXGlassPipe.IsConnected)
        {
            DebugLog.Write(LogChannel.Sessions, "SessionKeyboard.Type: the ISXGlass pipe is not connected; "
                + text.Length + " characters not sent to " + sessionName + ".", LogLevel.Warn);
            return;
        }

        string quoted = "\"" + text.Replace("\"", "\"\"") + "\"";
        GlassContext.ISXGlassPipe.Send("type " + sessionName + " " + quoted + " " + delayBaseMs);
    }
}
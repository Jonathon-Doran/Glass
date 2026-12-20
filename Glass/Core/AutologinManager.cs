using Glass.Core.Logging;
using Glass.Core.Signals;
using Glass.Data.Models;
using Glass.Data.Repositories;

namespace Glass.Core;

///////////////////////////////////////////////////////////////////////////////////////////////
// AutologinManager
//
// Tracks the login stage of each Inner Space session.  It gives GlassVideo the probes for a
// session being logged in, records the stage GlassVideo reports for it, and ends the watch
// once the session is in the world.
///////////////////////////////////////////////////////////////////////////////////////////////
public class AutologinManager
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private readonly List<LoginStageProbe> _probes = new List<LoginStageProbe>();   // sent to GlassVideo for each watched session

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AutologinManager (constructor)
    //
    // Subscribes to SignalSessionAdded.  The signal bus must exist before this is called.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public AutologinManager()
    {
        GlassContext.SignalBus.Subscribe<SignalSessionAdded>(OnSessionAdded);
        DebugLog.Write(LogChannel.Sessions, "AutologinManager: created, subscribed to SignalSessionAdded.",
            defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // SetStage
    //
    // Records a new login stage on a session's entry, reports it on the Glass console, and
    // publishes SignalLoginStageChanged.  Nothing is done when the session has no entry or is
    // already in that stage.
    //
    // sessionName:  The Inner Space session whose stage is set.
    // stage:        The stage the session is now in.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void SetStage(string sessionName, LoginStage stage)
    {
        SessionRegistry.SessionEntry? entry = GlassContext.SessionRegistry.GetSession(sessionName);
        if (entry == null)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.SetStage: no session entry for " + sessionName
                + ", stage " + stage.ToDisplayString() + " (" + (uint)stage + ") not recorded.", LogLevel.Warn);
            return;
        }

        if (entry.LoginStage == stage)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.SetStage: " + sessionName + " is already in stage "
                + stage.ToDisplayString() + " (" + (uint)stage + ").", defaultLoglevel);
            return;
        }

        LoginStage previous = entry.LoginStage;
        entry.LoginStage = stage;

        DebugLog.Write(LogChannel.Console, sessionName + ": " + stage.ToDisplayString() + " (" + (uint)stage + ")",
            LogLevel.Info);
        DebugLog.Write(LogChannel.Sessions, "AutologinManager.SetStage: " + sessionName + " went from stage "
            + previous.ToDisplayString() + " (" + (uint)previous + ") to stage "
            + stage.ToDisplayString() + " (" + (uint)stage + ").", defaultLoglevel);

        GlassContext.SignalBus.Publish(new SignalLoginStageChanged(sessionName, stage));
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // StartWatching
    //
    // Starts login stage recognition for one session: sets its stage to None and sends
    // GlassVideo the probe list for that session, replacing any probes it held for it.
    //
    // sessionName:  The Inner Space session to watch.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public void StartWatching(string sessionName)
    {
        AutologinGateway.Instance.LoadProbes(_probes);

        if (_probes.Count == 0)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.StartWatching: no probes are loaded, "
                + sessionName + " is not watched.", LogLevel.Warn);
            return;
        }

        SetStage(sessionName, LoginStage.None);

        GlassContext.GlassVideoPipe.Send("stage_probe_clear " + sessionName);
        foreach (LoginStageProbe probe in _probes)
        {
            GlassContext.GlassVideoPipe.Send("stage_probe " + sessionName
                + " " + (uint)probe.Stage
                + " " + (uint)probe.Anchor
                + " " + probe.X
                + " " + probe.Y
                + " " + probe.Red
                + " " + probe.Green
                + " " + probe.Blue
                + " " + probe.Tolerance);
        }

        DebugLog.Write(LogChannel.Sessions, "AutologinManager.StartWatching: sent " + _probes.Count
            + " probes to GlassVideo for " + sessionName + ".", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // StopWatching
    //
    // Stops login stage recognition for one session by clearing its probes in GlassVideo.
    // The session's stage is left as it is.
    //
    // sessionName:  The Inner Space session to stop watching.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public void StopWatching(string sessionName)
    {
        GlassContext.GlassVideoPipe.Send("stage_probe_clear " + sessionName);
        DebugLog.Write(LogChannel.Sessions, "AutologinManager.StopWatching: cleared the probes for "
            + sessionName + " in GlassVideo.", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // HandleGlassVideoMessage
    //
    // Parses a message received from GlassVideo over its notify pipe.  A login_stage message
    // sets the stage of the named session, unless that session is already in the world.  Any
    // other message is logged.
    //
    // msg:  The message received.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public void HandleGlassVideoMessage(string msg)
    {
        DebugLog.Write(LogChannel.Sessions, "AutologinManager.HandleGlassVideoMessage: message in " + msg,
            defaultLoglevel);

        string[] parts = msg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.HandleGlassVideoMessage: empty message ignored.",
                LogLevel.Warn);
            return;
        }

        if (parts[0] != "login_stage")
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.HandleGlassVideoMessage: unhandled message: " + msg,
                defaultLoglevel);
            return;
        }

        if (parts.Length < 3)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.HandleGlassVideoMessage: malformed login_stage: "
                + msg, LogLevel.Warn);
            return;
        }

        string sessionName = parts[1];
        if (uint.TryParse(parts[2], out uint stageNumber) == false)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.HandleGlassVideoMessage: login_stage for "
                + sessionName + " has a stage that is not a number: " + msg, LogLevel.Warn);
            return;
        }

        SessionRegistry.SessionEntry? entry = GlassContext.SessionRegistry.GetSession(sessionName);
        if (entry != null && entry.LoginStage == LoginStage.InWorld)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.HandleGlassVideoMessage: " + sessionName
                + " is already in the world, stage " + stageNumber + " ignored.", defaultLoglevel);
            return;
        }

        SetStage(sessionName, (LoginStage)stageNumber);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // OnSessionAdded
    //
    // Handles SignalSessionAdded.  Marks the Inner Space session of the character that entered
    // a zone as in the world and stops watching it.  A session already in the world is left
    // alone.
    //
    // signal:  The signal naming the network session and character that were identified.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void OnSessionAdded(SignalSessionAdded signal)
    {
        string? sessionName = GlassContext.SessionRegistry.FindSessionBySessionId(signal.SessionId);
        if (sessionName == null)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.OnSessionAdded: no Inner Space session holds network session "
                + signal.SessionId + " for " + signal.CharacterName + ", login stage not changed.", LogLevel.Warn);
            return;
        }

        SessionRegistry.SessionEntry? entry = GlassContext.SessionRegistry.GetSession(sessionName);
        if (entry != null && entry.LoginStage == LoginStage.InWorld)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.OnSessionAdded: " + sessionName + " ("
                + signal.CharacterName + ") is already in the world.", defaultLoglevel);
            return;
        }

        DebugLog.Write(LogChannel.Sessions, "AutologinManager.OnSessionAdded: " + sessionName + " ("
            + signal.CharacterName + ") entered the world.", defaultLoglevel);
        SetStage(sessionName, LoginStage.InWorld);
        StopWatching(sessionName);
    }
}
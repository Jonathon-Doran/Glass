using Glass.Core.Input;
using Glass.Core.Logging;
using Glass.Core.Signals;
using Glass.Data.Models;
using Glass.Data.Repositories;
using Glass.UI.Dialogs;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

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

    private readonly List<LoginStageProbe> _probes = new List<LoginStageProbe>();       // sent to GlassVideo for each watched session

    private readonly List<LoginStageMarker> _markers = new List<LoginStageMarker>();    // read from the database when markers are turned on
    private readonly object _markerLock = new object();                                 // held while _markers is reloaded or read for a click
    private bool _markersEnabled = false;                                               // true while markers are drawn for the active client
                                                                                        // The login stages already acted on during the current watch, keyed by session name.
    private readonly Dictionary<string, HashSet<LoginStage>> _drivenStages =
        new Dictionary<string, HashSet<LoginStage>>();

    private readonly Dictionary<RegionOverlayWindow, LoginStageMarker> _markerWindows =
         new Dictionary<RegionOverlayWindow, LoginStageMarker>();                        // open marker windows and the marker each one shows
                                                                                         // Which clients autologin acts on.  Off each time Glass starts.
    public AutologinMode Mode { get; private set; } = AutologinMode.All;

    // A point in a window's client area or on the screen, in physical pixels
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    // The edges of a rectangle, in physical pixels
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    // Read the size of a window's client area
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetClientRect(IntPtr hWnd, out NativeRect rect);

    // Convert a point in a window's client area to screen coordinates
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ClientToScreen(IntPtr hWnd, ref NativePoint point);

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AutologinManager (constructor)
    //
    // Subscribes to SignalSessionAdded.  The signal bus must exist before this is called.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public AutologinManager()
    {
        GlassContext.SignalBus.Subscribe<SignalSessionAdded>(OnSessionAdded);
        GlassContext.FocusTracker.SessionActivated += OnSessionActivated;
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

        if (entry.LoginStage == LoginStage.InWorld)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.SetStage: " + sessionName
                + " is in the world, stage " + stage.ToDisplayString() + " (" + (uint)stage + ") refused.",
                defaultLoglevel);
            return;
        }

        LoginStage previous = entry.LoginStage;
        entry.LoginStage = stage;

        if (stage == LoginStage.InWorld)
        {
            DebugLog.Write(LogChannel.Console, entry.CharacterName + " is in the world.", LogLevel.Info);
        }

        DebugLog.Write(LogChannel.Sessions, "AutologinManager.SetStage: " + sessionName + " went from stage "
            + previous.ToDisplayString() + " (" + (uint)previous + ") to stage "
            + stage.ToDisplayString() + " (" + (uint)stage + ").", LogLevel.Info);

        GlassContext.SignalBus.Publish(new SignalLoginStageChanged(sessionName, stage));
        ScheduleStageActions(sessionName, stage);

        if (sessionName == GlassContext.FocusTracker.ActiveSession)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.SetStage: " + sessionName
                + " is the active client, markers redrawn.", defaultLoglevel);
            RefreshMarkers();
        }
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

        uint markerCount = 0;
        lock (_markerLock)
        {
            markerCount = AutologinGateway.Instance.LoadMarkers(_markers);
        }
        DebugLog.Write(LogChannel.Sessions, "AutologinManager.StartWatching: read " + markerCount + " markers for "
            + sessionName + ".", defaultLoglevel);

        if (_probes.Count == 0)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.StartWatching: no probes are loaded, "
                + sessionName + " is not watched.", LogLevel.Warn);
            return;
        }

        lock (_drivenStages)
        {
            _drivenStages.Remove(sessionName);
        }

        DebugLog.Write(LogChannel.Sessions, "AutologinManager.StartWatching: cleared the driven stages of "
            + sessionName + ".", defaultLoglevel);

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

        LoginStage reportedStage = (LoginStage)stageNumber;
        SetStage(sessionName, reportedStage);

        if (reportedStage != LoginStage.Loading)
        {
            return;
        }

        bool characterSelectDriven = false;
        lock (_drivenStages)
        {
            if (_drivenStages.TryGetValue(sessionName, out HashSet<LoginStage>? stages))
            {
                characterSelectDriven = stages.Contains(LoginStage.CharacterSelect);
            }
        }

        if (characterSelectDriven)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.HandleGlassVideoMessage: " + sessionName
                + " is loading after character select, login watch ended.", defaultLoglevel);
            StopWatching(sessionName);
        }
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

    ///////////////////////////////////////////////////////////////////////////////////////////
    // FindClientArea
    //
    // Reads where a window's client area is on the screen, in physical pixels.
    //
    // hwnd:    The window to measure.
    // left:    Receives the screen x of the client area's left edge.
    // top:     Receives the screen y of the client area's top edge.
    // width:   Receives the width of the client area.
    // height:  Receives the height of the client area.
    //
    // Returns true when the client area was read, false when the window cannot be measured.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private bool FindClientArea(IntPtr hwnd, out int left, out int top, out uint width, out uint height)
    {
        left = 0;
        top = 0;
        width = 0;
        height = 0;

        if (hwnd == IntPtr.Zero)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.FindClientArea: no window handle, client area "
                + "not read.", LogLevel.Warn);
            return false;
        }

        if (!GetClientRect(hwnd, out NativeRect rect))
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.FindClientArea: GetClientRect failed for window 0x"
                + hwnd.ToString("X") + ", Win32 error " + Marshal.GetLastWin32Error() + ".", LogLevel.Error);
            return false;
        }

        NativePoint origin = new NativePoint();
        if (!ClientToScreen(hwnd, ref origin))
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.FindClientArea: ClientToScreen failed for window 0x"
                + hwnd.ToString("X") + ", Win32 error " + Marshal.GetLastWin32Error() + ".", LogLevel.Error);
            return false;
        }

        left = origin.X;
        top = origin.Y;
        width = (uint)(rect.Right - rect.Left);
        height = (uint)(rect.Bottom - rect.Top);

        DebugLog.Write(LogChannel.Sessions, "AutologinManager.FindClientArea: window 0x" + hwnd.ToString("X")
            + " client area is " + width + " by " + height + " at (" + left + "," + top + ").", defaultLoglevel);
        return true;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // FindMarkerPoint
    //
    // Computes where a marker's point is on the screen, in physical pixels.
    //
    // marker:        The marker to locate.
    // clientLeft:    Screen x of the left edge of the client area, in physical pixels.
    // clientTop:     Screen y of the top edge of the client area, in physical pixels.
    // clientWidth:   Width of the client area, in physical pixels.
    // clientHeight:  Height of the client area, in physical pixels.
    // pointX:        Receives the screen x of the marker's point.
    // pointY:        Receives the screen y of the marker's point.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static void FindMarkerPoint(LoginStageMarker marker, int clientLeft, int clientTop, uint clientWidth,
        uint clientHeight, out int pointX, out int pointY)
    {
        pointX = clientLeft + marker.X;
        pointY = clientTop + marker.Y;
        if (marker.Anchor == LoginAnchor.FrameCenter)
        {
            pointX += (int)(clientWidth / 2);
            pointY += (int)(clientHeight / 2);
        }

        DebugLog.Write(LogChannel.Sessions, "AutologinManager.FindMarkerPoint: marker '" + marker.Name
            + "' is at screen (" + pointX + "," + pointY + ") pixels, offset (" + marker.X + "," + marker.Y
            + ") pixels from " + marker.Anchor + ".", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // CloseMarkers
    //
    // Closes every open marker window and forgets them.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void CloseMarkers()
    {
        List<RegionOverlayWindow> windows = new List<RegionOverlayWindow>(_markerWindows.Keys);
        _markerWindows.Clear();

        foreach (RegionOverlayWindow window in windows)
        {
            window.Close();
        }

        DebugLog.Write(LogChannel.Sessions, "AutologinManager.CloseMarkers: closed " + windows.Count
            + " marker windows.", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // FindActiveEntry
    //
    // Finds the session entry of the client that has focus, or last had it.
    //
    // Returns the entry, or null when no client has had focus or the session has no entry.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private SessionRegistry.SessionEntry? FindActiveEntry()
    {
        string? sessionName = GlassContext.FocusTracker.ActiveSession;
        if (sessionName == null)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.FindActiveEntry: no client has had focus.",
                defaultLoglevel);
            return null;
        }

        SessionRegistry.SessionEntry? entry = GlassContext.SessionRegistry.GetSession(sessionName);
        if (entry == null)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.FindActiveEntry: active session " + sessionName
                + " has no session entry.", LogLevel.Warn);
            return null;
        }

        DebugLog.Write(LogChannel.Sessions, "AutologinManager.FindActiveEntry: active session is " + sessionName
            + ", stage " + entry.LoginStage.ToDisplayString() + " (" + (uint)entry.LoginStage + ").", defaultLoglevel);
        return entry;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // OnMarkerReleased
    //
    // Handles the left mouse button being released on a marker window.  Takes the center of the
    // window as the marker's new point on the active client, and stores it when it has changed.
    //
    // sender:  The marker window.
    // e:       Event data, unused.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void OnMarkerReleased(object sender, MouseButtonEventArgs e)
    {
        RegionOverlayWindow? window = sender as RegionOverlayWindow;
        if (window == null || !_markerWindows.TryGetValue(window, out LoginStageMarker? marker))
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.OnMarkerReleased: the sender is not an open "
                + "marker window, nothing stored.", LogLevel.Warn);
            return;
        }

        SessionRegistry.SessionEntry? entry = FindActiveEntry();
        if (entry == null)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.OnMarkerReleased: no active client, marker '"
                + marker.Name + "' not stored.", LogLevel.Warn);
            return;
        }

        if (!FindClientArea(entry.Hwnd, out int clientLeft, out int clientTop, out uint clientWidth,
            out uint clientHeight))
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.OnMarkerReleased: client area of "
                + entry.SessionName + " not read, marker '" + marker.Name + "' not stored.", LogLevel.Warn);
            return;
        }

        PresentationSource? source = PresentationSource.FromVisual(window);
        if (source == null || source.CompositionTarget == null)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.OnMarkerReleased: marker window has no "
                + "presentation source, marker '" + marker.Name + "' not stored.", LogLevel.Error);
            return;
        }

        // Center of the marker window on the screen, in physical pixels.
        Point center = source.CompositionTarget.TransformToDevice.Transform(
            new Point(window.Left + window.Width / 2.0, window.Top + window.Height / 2.0));

        int x = (int)Math.Round(center.X) - clientLeft;
        int y = (int)Math.Round(center.Y) - clientTop;
        if (marker.Anchor == LoginAnchor.FrameCenter)
        {
            x -= (int)(clientWidth / 2);
            y -= (int)(clientHeight / 2);
        }

        if (x == marker.X && y == marker.Y)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.OnMarkerReleased: marker '" + marker.Name
                + "' has not moved from (" + x + "," + y + ").", defaultLoglevel);
            return;
        }

        DebugLog.Write(LogChannel.Sessions, "AutologinManager.OnMarkerReleased: marker '" + marker.Name
            + "' moved from (" + marker.X + "," + marker.Y + ") to (" + x + "," + y + ").", defaultLoglevel);

        marker.X = x;
        marker.Y = y;
        bool stored = AutologinGateway.Instance.StoreMarkerPosition(marker);
        if (!stored)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.OnMarkerReleased: marker '" + marker.Name
                + "' position was not stored in the database.", LogLevel.Error);
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ShowMarker
    //
    // Opens a marker window centered on a marker's point on a client, without activating it.
    // A click marker and a key marker each get their own color.
    //
    // marker:        The marker to show.
    // clientLeft:    Screen x of the left edge of the client area, in physical pixels.
    // clientTop:     Screen y of the top edge of the client area, in physical pixels.
    // clientWidth:   Width of the client area, in physical pixels.
    // clientHeight:  Height of the client area, in physical pixels.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void ShowMarker(LoginStageMarker marker, int clientLeft, int clientTop, uint clientWidth,
        uint clientHeight)
    {
        FindMarkerPoint(marker, clientLeft, clientTop, clientWidth, clientHeight, out int pointX, out int pointY);

        string brushKey = "GlassLoginClickMarkerBrush";
        if (marker.Kind == LoginMarkerKind.Keys)
        {
            brushKey = "GlassLoginKeyMarkerBrush";
        }

        double size = (double)Application.Current.FindResource("GlassLoginMarkerSize");
        Brush brush = (Brush)Application.Current.FindResource(brushKey);

        RegionOverlayWindow window = new RegionOverlayWindow();
        window.ShowActivated = false;
        window.BorderColor = brush;
        window.HandleColor = brush;
        window.Width = size;
        window.Height = size;
        window.Show();

        PresentationSource? source = PresentationSource.FromVisual(window);
        if (source == null || source.CompositionTarget == null)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.ShowMarker: marker window has no presentation "
                + "source, marker '" + marker.Name + "' not shown.", LogLevel.Error);
            window.Close();
            return;
        }

        // The marker point in WPF units, with the window centered on it.
        Point logical = source.CompositionTarget.TransformFromDevice.Transform(new Point(pointX, pointY));
        window.Left = logical.X - size / 2.0;
        window.Top = logical.Y - size / 2.0;

        window.MouseLeftButtonUp += OnMarkerReleased;
        _markerWindows[window] = marker;

        DebugLog.Write(LogChannel.Sessions, "AutologinManager.ShowMarker: marker '" + marker.Name + "' ("
            + marker.Kind + ") shown at screen (" + pointX + "," + pointY + "), offset (" + marker.X + ","
            + marker.Y + ") from " + marker.Anchor + ".", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // RefreshMarkers
    //
    // Closes the open markers and, when markers are turned on, shows the markers for the login
    // stage of the active client.  Runs on the UI thread, passing itself there when called from
    // another thread.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void RefreshMarkers()
    {
        if (!Application.Current.Dispatcher.CheckAccess())
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.RefreshMarkers: called off the UI thread, "
                + "passed to the UI thread.", defaultLoglevel);
            Application.Current.Dispatcher.BeginInvoke(new Action(RefreshMarkers));
            return;
        }

        CloseMarkers();

        if (!_markersEnabled)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.RefreshMarkers: markers are off, none shown.",
                defaultLoglevel);
            return;
        }

        SessionRegistry.SessionEntry? entry = FindActiveEntry();
        if (entry == null)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.RefreshMarkers: no active client, no markers "
                + "shown.", defaultLoglevel);
            return;
        }

        if (!FindClientArea(entry.Hwnd, out int clientLeft, out int clientTop, out uint clientWidth,
            out uint clientHeight))
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.RefreshMarkers: no active client, no markers "
                + "shown.", defaultLoglevel);
            DebugLog.Write(LogChannel.Console, "Login markers: None shown, no client has had focus.", LogLevel.Info);
            return;
        }

        uint shown = 0;
        foreach (LoginStageMarker marker in _markers)
        {
            if (marker.Stage != entry.LoginStage)
            {
                continue;
            }

            ShowMarker(marker, clientLeft, clientTop, clientWidth, clientHeight);
            shown++;
        }

        DebugLog.Write(LogChannel.Sessions, "AutologinManager.RefreshMarkers: " + shown + " markers shown for "
            + entry.SessionName + " in stage " + entry.LoginStage.ToDisplayString() + " ("
            + (uint)entry.LoginStage + ").", defaultLoglevel);
        DebugLog.Write(LogChannel.Console, "Login markers: " + shown + " shown for " + entry.SessionName + " in "
            + entry.LoginStage.ToDisplayString() + " (" + (uint)entry.LoginStage + ")", LogLevel.Info);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ToggleMarkers
    //
    // Turns the login markers on when they are off, and off when they are on.  Turning them on
    // reads the markers from the database.
    //
    // Returns true when the markers are now on, false when they are now off.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public bool ToggleMarkers()
    {
        _markersEnabled = !_markersEnabled;

        if (_markersEnabled)
        {
            uint loaded = AutologinGateway.Instance.LoadMarkers(_markers);
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.ToggleMarkers: markers turned on, " + loaded
                + " markers read from the database.", defaultLoglevel);
        }
        else
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.ToggleMarkers: markers turned off.",
                defaultLoglevel);
        }

        RefreshMarkers();
        return _markersEnabled;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // CycleMode
    //
    // Advances the autologin mode one step: Off to All, All to Current, Current to Off.  The
    // new mode is reported on the Glass console.  On entering Current, login stage recognition
    // is restarted for the activated client.
    //
    // Returns the new mode.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public AutologinMode CycleMode()
    {
        AutologinMode previous = Mode;

        switch (Mode)
        {
            case AutologinMode.Off:
                {
                    Mode = AutologinMode.All;
                    break;
                }
            case AutologinMode.All:
                {
                    Mode = AutologinMode.Current;
                    break;
                }
            default:
                {
                    Mode = AutologinMode.Off;
                    break;
                }
        }

        DebugLog.Write(LogChannel.Console, "Autologin: " + Mode, LogLevel.Info);
        DebugLog.Write(LogChannel.Sessions, "AutologinManager.CycleMode: mode went from " + previous + " to " + Mode
            + ".", defaultLoglevel);

        if (Mode != AutologinMode.Current)
        {
            return Mode;
        }

        string? activeSession = GlassContext.FocusTracker.ActiveSession;
        if (activeSession == null)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.CycleMode: no client is activated, no watch restarted.",
                LogLevel.Warn);
            return Mode;
        }

        DebugLog.Write(LogChannel.Sessions, "AutologinManager.CycleMode: restarting the watch for the activated client "
            + activeSession + ".", defaultLoglevel);
        StartWatching(activeSession);
        return Mode;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // IsDriven
    //
    // Tells whether the autologin mode covers a session: every session in All, only the
    // activated client in Current, and none in Off.
    //
    // sessionName:  The Inner Space session asked about.
    //
    // Returns true when autologin acts on the session.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private bool IsDriven(string sessionName)
    {
        bool driven = false;
        if (Mode == AutologinMode.All)
        {
            driven = true;
        }
        else if (Mode == AutologinMode.Current && sessionName == GlassContext.FocusTracker.ActiveSession)
        {
            driven = true;
        }

        DebugLog.Write(LogChannel.Sessions, "AutologinManager.IsDriven: " + sessionName + " in mode " + Mode
            + ", driven " + driven + ".", defaultLoglevel);
        return driven;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // FindDrivenEntry
    //
    // Finds a session's entry when autologin may act on it for a stage: the session has an
    // entry, is still in that stage, and is covered by the autologin mode.
    //
    // sessionName:  The Inner Space session to act on.
    // stage:        The stage the action belongs to.
    //
    // Returns the session's entry, or null when autologin may not act.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private SessionRegistry.SessionEntry? FindDrivenEntry(string sessionName, LoginStage stage)
    {
        SessionRegistry.SessionEntry? entry = GlassContext.SessionRegistry.GetSession(sessionName);
        if (entry == null)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.FindDrivenEntry: no session entry for "
                + sessionName + ", stage " + stage.ToDisplayString() + " (" + (uint)stage + ") not acted on.",
                LogLevel.Warn);
            return null;
        }

        if (entry.LoginStage != stage)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.FindDrivenEntry: " + sessionName
                + " has left stage " + stage.ToDisplayString() + " (" + (uint)stage + ") and is in "
                + entry.LoginStage.ToDisplayString() + " (" + (uint)entry.LoginStage + "), not acted on.",
                defaultLoglevel);
            return null;
        }

        if (!IsDriven(sessionName))
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.FindDrivenEntry: mode " + Mode
                + " does not cover " + sessionName + ", stage " + stage.ToDisplayString() + " (" + (uint)stage
                + ") not acted on.", defaultLoglevel);
            return null;
        }

        return entry;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // FindStageMarkers
    //
    // Collects the markers of one kind that belong to a login stage.
    //
    // stage:  The stage whose markers are wanted.
    // kind:   The kind of marker wanted.
    //
    // Returns the matching markers; an empty list when the stage has none of that kind.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private List<LoginStageMarker> FindStageMarkers(LoginStage stage, LoginMarkerKind kind)
    {
        List<LoginStageMarker> found = new List<LoginStageMarker>();
        lock (_markerLock)
        {
            foreach (LoginStageMarker marker in _markers)
            {
                if (marker.Stage == stage && marker.Kind == kind)
                {
                    found.Add(marker);
                }
            }
        }

        DebugLog.Write(LogChannel.Sessions, "AutologinManager.FindStageMarkers: stage " + stage.ToDisplayString()
            + " (" + (uint)stage + ") has " + found.Count + " markers of kind " + kind + ".", defaultLoglevel);
        return found;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ClickStageMarkers
    //
    // Clicks each Click marker of a login stage on a session.  Nothing is sent when the session
    // has left that stage, when the autologin mode does not cover the session, or when the
    // stage has no Click markers.
    //
    // sessionName:  The Inner Space session to click on.
    // stage:        The stage whose markers are clicked.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void ClickStageMarkers(string sessionName, LoginStage stage)
    {
        SessionRegistry.SessionEntry? entry = FindDrivenEntry(sessionName, stage);
        if (entry == null)
        {
            return;
        }

        List<LoginStageMarker> clickMarkers = FindStageMarkers(stage, LoginMarkerKind.Click);

        if (clickMarkers.Count == 0)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.ClickStageMarkers: stage "
                + stage.ToDisplayString() + " (" + (uint)stage + ") has no Click markers, no click sent to "
                + sessionName + ".", defaultLoglevel);
            return;
        }

        if (!FindClientArea(entry.Hwnd, out int clientLeft, out int clientTop, out uint clientWidth,
            out uint clientHeight))
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.ClickStageMarkers: client area of " + sessionName
                + " not read, no click sent.", LogLevel.Warn);
            return;
        }

        foreach (LoginStageMarker marker in clickMarkers)
        {
            FindMarkerPoint(marker, clientLeft, clientTop, clientWidth, clientHeight, out int pointX, out int pointY);
            SessionMouse.SetPosition(sessionName, pointX, pointY);
            uint pressDelayMs = HumanTiming.Delay(Glass.Properties.Settings.Default.AutologinPressDelayBaseMs);

            Thread.Sleep((int)pressDelayMs);
            SessionMouse.LeftClick(sessionName);
            uint parkDelayMs = HumanTiming.Delay(Glass.Properties.Settings.Default.AutologinParkDelayBaseMs);
            int parkX = clientLeft + (int)clientWidth - 1;
            int parkY = clientTop + (int)clientHeight - 1;

            Thread.Sleep((int)parkDelayMs);
            SessionMouse.SetPosition(sessionName, parkX, parkY);

            DebugLog.Write(LogChannel.Sessions, "AutologinManager.ClickStageMarkers: " + sessionName
                + " clicked marker '" + marker.Name + "' at screen (" + pointX + "," + pointY + ") pixels in stage "
                + stage.ToDisplayString() + " (" + (uint)stage + ").", LogLevel.Info);
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // SendStageKeys
    //
    // Sends the keys a login stage needs to a session: the account's stored password and Enter
    // at Password, and Enter at Server select and at Character select.  The pointer is first
    // moved onto the stage's Keys marker, when it has one.  Nothing is sent for a stage that
    // needs no keys, when autologin may not act on the session, or at Password when the
    // account has no stored password.
    //
    // sessionName:  The Inner Space session to send keys to.
    // stage:        The stage whose keys are sent.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void SendStageKeys(string sessionName, LoginStage stage)
    {
        if (stage != LoginStage.Password && stage != LoginStage.ServerSelect && stage != LoginStage.CharacterSelect)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.SendStageKeys: stage " + stage.ToDisplayString()
                + " (" + (uint)stage + ") needs no keys, none sent to " + sessionName + ".", defaultLoglevel);
            return;
        }

        SessionRegistry.SessionEntry? entry = FindDrivenEntry(sessionName, stage);
        if (entry == null)
        {
            return;
        }

        int clientLeft = 0;
        int clientTop = 0;
        uint clientWidth = 0;
        uint clientHeight = 0;

        List<LoginStageMarker> keyMarkers = FindStageMarkers(stage, LoginMarkerKind.Keys);
        if (keyMarkers.Count == 0)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.SendStageKeys: stage " + stage.ToDisplayString()
                + " (" + (uint)stage + ") has no Keys marker, pointer not moved for " + sessionName + ".",
                defaultLoglevel);
        }
        else if (!FindClientArea(entry.Hwnd, out clientLeft, out clientTop, out clientWidth, out clientHeight))
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.SendStageKeys: client area of " + sessionName
                + " not read, pointer not moved.", LogLevel.Warn);
        }
        else
        {
            LoginStageMarker marker = keyMarkers[0];
            FindMarkerPoint(marker, clientLeft, clientTop, clientWidth, clientHeight, out int pointX, out int pointY);
            SessionMouse.SetPosition(sessionName, pointX, pointY);

            uint pressDelayMs = HumanTiming.Delay(Glass.Properties.Settings.Default.AutologinPressDelayBaseMs);
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.SendStageKeys: " + sessionName
                + " pointer moved to marker '" + marker.Name + "', sending keys in " + pressDelayMs + " ms.",
                defaultLoglevel);
            Thread.Sleep((int)pressDelayMs);
        }

        if (stage == LoginStage.Password)
        {
            string? password = null;
            if (entry.AccountId.Exists)
            {
                AccountGateway accountGateway = new AccountGateway();
                password = accountGateway.GetPassword(entry.AccountId);
            }

            if (string.IsNullOrEmpty(password))
            {
                DebugLog.Write(LogChannel.Console, sessionName + ": No stored password for account "
                    + entry.AccountId + ", waiting for you to type it", LogLevel.Info);
                DebugLog.Write(LogChannel.Sessions, "AutologinManager.SendStageKeys: " + sessionName
                    + " has no stored password for account " + entry.AccountId + ", nothing typed.", LogLevel.Warn);
                return;
            }
            SessionKeyboard.Type(sessionName, password,
                Glass.Properties.Settings.Default.AutologinTypeDelayBaseMs);
            DebugLog.Write(LogChannel.Console, sessionName + ": Typed password", LogLevel.Info);
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.SendStageKeys: " + sessionName
                + " typed the password of account " + entry.AccountId + ".", defaultLoglevel);
        }

        SessionKeyboard.Press(sessionName, "Enter");
        DebugLog.Write(LogChannel.Console, sessionName + ": Pressed Enter", LogLevel.Info);
        DebugLog.Write(LogChannel.Sessions, "AutologinManager.SendStageKeys: " + sessionName
            + " pressed Enter in stage " + stage.ToDisplayString() + " (" + (uint)stage + ").", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ScheduleStageActions
    //
    // Waits a randomized human delay, then clicks the Click markers of a login stage on a
    // session and sends the keys the stage needs.  A stage is acted on once per watch.
    // Nothing is scheduled when the autologin mode does not cover the session, or when the
    // stage was already acted on in this watch.  An exception raised while acting is logged.
    //
    // sessionName:  The Inner Space session to act on.
    // stage:        The stage the session has just entered.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private async void ScheduleStageActions(string sessionName, LoginStage stage)
    {
        if (!IsDriven(sessionName))
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.ScheduleStageActions: mode " + Mode
                + " does not cover " + sessionName + ", nothing scheduled for stage " + stage.ToDisplayString()
                + " (" + (uint)stage + ").", defaultLoglevel);
            return;
        }

        uint baseMs = Glass.Properties.Settings.Default.AutologinPressDelayBaseMs;
        uint delayMs = HumanTiming.Delay(baseMs);
        DebugLog.Write(LogChannel.Sessions, "AutologinManager.ScheduleStageActions: " + sessionName + " stage "
            + stage.ToDisplayString() + " (" + (uint)stage + ") clicks scheduled in " + delayMs + " ms.",
            defaultLoglevel);

        bool firstTime;
        lock (_drivenStages)
        {
            if (_drivenStages.TryGetValue(sessionName, out HashSet<LoginStage>? stages) == false)
            {
                stages = new HashSet<LoginStage>();
                _drivenStages[sessionName] = stages;
            }

            firstTime = stages.Add(stage);
        }

        if (firstTime == false)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.ScheduleStageActions: " + sessionName
                + " was already driven through stage " + stage + " in this watch, nothing scheduled.",
                LogLevel.Warn);
            return;
        }

        DebugLog.Write(LogChannel.Sessions, "AutologinManager.ScheduleStageActions: " + sessionName
            + " recorded stage " + stage + " as driven for this watch.", defaultLoglevel);

        await Task.Delay((int)delayMs);

        try
        {
            await Task.Run(() =>
            {
                ClickStageMarkers(sessionName, stage);
                SendStageKeys(sessionName, stage);
            });
        }
        catch (Exception ex)
        {
            DebugLog.Write(LogChannel.Sessions, "AutologinManager.ScheduleStageActions: clicking for " + sessionName
                + " in stage " + stage.ToDisplayString() + " (" + (uint)stage + ") failed: " + ex.Message,
                LogLevel.Error);
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // OnSessionActivated
    //
    // Handles a different client gaining focus by redrawing the markers.
    //
    // sessionName:  The Inner Space session that gained focus.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void OnSessionActivated(string sessionName)
    {
        DebugLog.Write(LogChannel.Sessions, "AutologinManager.OnSessionActivated: " + sessionName
            + " gained focus, markers redrawn.", defaultLoglevel);
        RefreshMarkers();
    }
}
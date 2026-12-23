using Glass.Controls;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Signals;
using Glass.Data.Models;
using Glass.Input;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Glass;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// BarMonitorWindow
//
// A borderless window that covers the bar monitor.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public partial class BarMonitorWindow : Window
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private const uint SWP_NOZORDER = 0x0004;                   // keep the window at its original stacking order
    private const uint SWP_NOACTIVATE = 0x0010;                 // do not activate the window on move
    private const int GWL_EXSTYLE = -20;                        // the extended style flag
    private const ulong WS_EX_NOACTIVATE = 0x08000000;          // do not activate window on touch

    // Move and size a window in physical pixels
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int width, int height,
        uint flags);

    // Read the window's current extended style
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

    // Set the window's extended style
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr newValue);

    // Values of the Win32 FEEDBACK_TYPE enumeration that apply to touch.
    private enum FeedbackType : int
    {
        TouchContactVisualization = 1,
        TouchTap = 7,
        TouchDoubleTap = 8,
        TouchPressAndHold = 9,
        TouchRightTap = 10,
        GesturePressAndTap = 11
    }

    // The touch feedback visuals turned off on the window.
    private static readonly FeedbackType[] DisabledFeedback =
    {
        FeedbackType.TouchContactVisualization,
        FeedbackType.TouchTap,
        FeedbackType.TouchDoubleTap,
        FeedbackType.TouchPressAndHold,
        FeedbackType.TouchRightTap,
        FeedbackType.GesturePressAndTap
    };

    // Turn one feedback visual on or off for a window
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowFeedbackSetting(IntPtr hWnd, FeedbackType feedback, uint flags, uint size,
        ref int configuration);

    private bool _boundaryFeedbackReported = false; // true when boundary feedback suppressed and logged

    public bool IsPlaced { get; private set; } = false;         // If the window is on the bar monitor
    private readonly KeyboardOsdHost _keyboardOsdHost;
    private readonly DiagnosticsDisplay _diagnosticsDisplay;
    private readonly ClockDisplay _clockDisplay;
    private readonly HealingDisplay _healingDisplay;
    private readonly TankDisplay _tankDisplay;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // BarMonitorWindow (constructor)
    //
    // Creates the window from its XAML, starts the host that draws keyboard OSDs as tiles in the tile area, creates the
    // diagnostics display for the tile area, and starts the clock in the light bar.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public BarMonitorWindow()
    {
        InitializeComponent();
        _keyboardOsdHost = new KeyboardOsdHost(CreateKeyboardDisplay);
        _diagnosticsDisplay = new DiagnosticsDisplay(TileArea);
        _clockDisplay = new ClockDisplay(ClockGrid);
        _healingDisplay = new HealingDisplay(TileArea);
        _healingDisplay = new HealingDisplay(TileArea);

        ShowAutologinMode(GlassContext.AutologinManager.Mode);
        GlassContext.SignalBus.Subscribe<SignalUcsKeepaliveChanged>(OnUcsKeepaliveChanged);

        // Temporary: a text tile with styled spans, aligned fixed text, a replaced line, a removed line and enough
        // lines to scroll, removed when real tiles exist.
        TextTile textTile = new TextTile("TextTest", 0, 0, 1, 2, FrameScheme.Cyan);
        textTile.SetLine("heading", new TextSpan("Text test", TextStyle.Emphasis));
        textTile.SetLine("healer", new TextSpan("Healer: ", TextStyle.Dim), new TextSpan("first value", TextStyle.Normal));
        textTile.SetLine("removed", new TextSpan("This line should not appear", TextStyle.Warning));
        textTile.SetLine("warning", new TextSpan("Ward 3 has no healer", TextStyle.Warning));
        textTile.SetLine("fixed0", new TextSpan("Spell      Pct  Mana", TextStyle.Fixed));
        textTile.SetLine("fixed1", new TextSpan("Heal        80   120", TextStyle.Fixed));
        textTile.SetLine("fixed2", new TextSpan("Big Heal    45   300", TextStyle.Fixed));
        for (uint index = 1; index <= 40; index++)
        {
            textTile.SetLine("filler" + index, new TextSpan("Filler line " + index, TextStyle.Normal));
        }

        textTile.SetLine("healer", new TextSpan("Healer: ", TextStyle.Dim),
            new TextSpan("replaced value", TextStyle.Normal));
        textTile.RemoveLine("removed");

        // Temporary: test tiles of mixed sizes at fixed positions, including one that overlaps the map and is refused,
        // removed when real tiles exist.
        BarTile[] testTiles =
        {
            textTile,
            new BarTile("Sessions", 1, 0, 1, 1, FrameScheme.Magenta),
            new BarTile("Wide", 1, 1, 2, 1, FrameScheme.Gold),
            new BarTile("Single", 3, 0, 1, 1, FrameScheme.Red),
            new BarTile("Map", 4, 0, 2, 2, FrameScheme.Green) {Permanent = true },
            new BarTile("Overlap", 5, 1, 1, 1, FrameScheme.Red)
        };
        foreach (BarTile testTile in testTiles)
        {
            testTile.Title = testTile.TileType;
            bool placed = TileArea.Place(testTile);
            DebugLog.Write(LogChannel.UI, "BarMonitorWindow: test tile '" + testTile.TileType + "' placed: " + placed
                + ".", LogLevel.Trace);
        }

        DebugLog.Write(LogChannel.UI, "BarMonitorWindow: created, keyboard OSD host started.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Window_SourceInitialized
    //
    // Once the window handle exists, makes the window one that Windows does not activate, then places it over the bar
    // monitor.  The bar monitor is the monitor whose PnP model code matches the BarMonitorPnpId setting.  The window is
    // moved and sized in physical pixels, without changing its stacking order and without activating it.  When the bar
    // monitor cannot be found or the window cannot be moved, the window is left where it was created.
    //
    // sender:  The window.
    // e:       Event data, unused.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        AddNoActivateStyle(handle);
        DisableTouchFeedback(handle);

        string pnpId = Properties.Settings.Default.BarMonitorPnpId;
        MonitorBounds? bounds = MonitorInfoHelper.FindMonitorBounds(pnpId);
        if (bounds == null)
        {
            DebugLog.Write(LogChannel.UI, "BarMonitorWindow.Window_SourceInitialized: bar monitor with PnP id '"
                + pnpId + "' not found; window not placed.", LogLevel.Error);
            return;
        }

        bool moved = SetWindowPos(handle, IntPtr.Zero, bounds.Left, bounds.Top, (int)bounds.Width,
            (int)bounds.Height, SWP_NOZORDER | SWP_NOACTIVATE);
        if (!moved)
        {
            DebugLog.Write(LogChannel.UI, "BarMonitorWindow.Window_SourceInitialized: SetWindowPos failed, Win32 error "
                + Marshal.GetLastWin32Error() + "; window not placed.", LogLevel.Error);
            return;
        }

        IsPlaced = true;
        DebugLog.Write(LogChannel.UI, "BarMonitorWindow.Window_SourceInitialized: placed at (" + bounds.Left + ","
            + bounds.Top + ") pixels, " + bounds.Width + " by " + bounds.Height + " pixels.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // AddNoActivateStyle
    //
    // Adds WS_EX_NOACTIVATE to the window's extended style, so Windows does not activate the window or give it keyboard
    // focus when it is touched or clicked.  The other extended style bits are kept.  When the style cannot be read or
    // written, the window is left unchanged.
    //
    // handle:  The window's handle.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void AddNoActivateStyle(IntPtr handle)
    {
        Marshal.SetLastPInvokeError(0);
        IntPtr current = GetWindowLongPtr(handle, GWL_EXSTYLE);
        int readError = Marshal.GetLastPInvokeError();
        if (current == IntPtr.Zero && readError != 0)
        {
            DebugLog.Write(LogChannel.UI, "BarMonitorWindow.AddNoActivateStyle: extended style cannot be read, Win32 "
                + "error " + readError + "; window can still be activated.", LogLevel.Error);
            return;
        }

        ulong style = (ulong)current.ToInt64() | WS_EX_NOACTIVATE;
        Marshal.SetLastPInvokeError(0);
        IntPtr previous = SetWindowLongPtr(handle, GWL_EXSTYLE, new IntPtr((long)style));
        int writeError = Marshal.GetLastPInvokeError();
        if (previous == IntPtr.Zero && writeError != 0)
        {
            DebugLog.Write(LogChannel.UI, "BarMonitorWindow.AddNoActivateStyle: extended style cannot be written, "
                + "Win32 error " + writeError + "; window can still be activated.", LogLevel.Error);
            return;
        }

        DebugLog.Write(LogChannel.UI, "BarMonitorWindow.AddNoActivateStyle: extended style changed from 0x"
            + ((ulong)current.ToInt64()).ToString("X8") + " to 0x" + style.ToString("X8") + ".", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // DisableTouchFeedback
    //
    // Turns off each touch feedback visual in DisabledFeedback for the window, so Windows draws nothing at the finger
    // when the window is touched.  A setting that cannot be changed is logged and the remaining settings are still
    // applied.
    //
    // handle:  The window's handle.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void DisableTouchFeedback(IntPtr handle)
    {
        foreach (FeedbackType type in DisabledFeedback)
        {
            int enabled = 0;
            bool changed = SetWindowFeedbackSetting(handle, type, 0, (uint)sizeof(int), ref enabled);
            if (!changed)
            {
                DebugLog.Write(LogChannel.UI, "BarMonitorWindow.DisableTouchFeedback: " + type
                    + " could not be turned off, Win32 error " + Marshal.GetLastWin32Error() + ".", LogLevel.Error);
                continue;
            }

            DebugLog.Write(LogChannel.UI, "BarMonitorWindow.DisableTouchFeedback: " + type + " turned off.",
                defaultLoglevel);
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // KeepaliveButton_Click
    //
    // Turns the UCS keepalive off when it is running, and on when it is stopped.
    //
    // sender:  The UCS button.
    // e:       Event data, unused.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void KeepaliveButton_Click(object sender, RoutedEventArgs e)
    {
        DebugLog.Write(LogChannel.UI, "BarMonitorWindow.KeepaliveButton_Click: UCS button pressed, toggling keepalive.",
            defaultLoglevel);
        GlassContext.ProfileManager.ToggleUcsKeepalive();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // DiagnosticsButton_Click
    //
    // Shows the diagnostics tile when it is hidden, and hides it when it is shown.
    //
    // sender:  The Diag button.
    // e:       Event data, unused.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void DiagnosticsButton_Click(object sender, RoutedEventArgs e)
    {
        bool shown = _diagnosticsDisplay.Toggle();
        DebugLog.Write(LogChannel.UI, "BarMonitorWindow.DiagnosticsButton_Click: Diag button pressed, tile "
            + (shown ? "shown." : "hidden."), defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // HealingButton_Click
    //
    // Places the healing tile when it is not placed, and removes it when it is.
    //
    // sender:  The Heal button.
    // e:       Event data, unused.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void HealingButton_Click(object sender, RoutedEventArgs e)
    {
        bool placed = _healingDisplay.Toggle();
        DebugLog.Write(LogChannel.UI, "BarMonitorWindow.HealingButton_Click: Heal button pressed, tile "
            + (placed ? "placed." : "removed."), defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TankButton_Click
    //
    // Places the tank tile when it is not placed, and removes it when it is.
    //
    // sender:  The Tank button.
    // e:       Event data, unused.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void TankButton_Click(object sender, RoutedEventArgs e)
    {
        bool placed = _tankDisplay.Toggle();
        DebugLog.Write(LogChannel.UI, "BarMonitorWindow.TankButton_Click: Tank button pressed, tile "
            + (placed ? "placed." : "removed."), defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // AutologinButton_Click
    //
    // Advances the autologin mode one step and fills the button for the new mode.
    //
    // sender:  The Login button.
    // e:       Event data, unused.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void AutologinButton_Click(object sender, RoutedEventArgs e)
    {
        AutologinMode mode = GlassContext.AutologinManager.CycleMode();
        ShowAutologinMode(mode);

        DebugLog.Write(LogChannel.UI, "BarMonitorWindow.AutologinButton_Click: Login button pressed, mode is now "
            + mode + ".", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ShowAutologinMode
    //
    // Fills the Login button for an autologin mode: Green for All, Cyan for Current, and no fill for Off.
    //
    // mode:  The autologin mode to show.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void ShowAutologinMode(AutologinMode mode)
    {
        switch (mode)
        {
            case AutologinMode.All:
                {
                    AutologinButton.Fill = FrameScheme.Green;
                    break;
                }
            case AutologinMode.Current:
                {
                    AutologinButton.Fill = FrameScheme.Cyan;
                    break;
                }
            default:
                {
                    AutologinButton.Fill = null;
                    break;
                }
        }

        DebugLog.Write(LogChannel.UI, "BarMonitorWindow.ShowAutologinMode: Login button shows mode " + mode + ".",
            defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnUcsKeepaliveChanged
    //
    // Handles SignalUcsKeepaliveChanged.  Queues an update of the UCS button to the UI thread: a Green fill when the
    // keepalive is running, no fill when it is stopped.
    //
    // signal:  The signal carrying the new keepalive state.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnUcsKeepaliveChanged(SignalUcsKeepaliveChanged signal)
    {
        bool running = signal.Running;
        DebugLog.Write(LogChannel.UI, "BarMonitorWindow.OnUcsKeepaliveChanged: running=" + running
            + ", queueing the UCS button update.", defaultLoglevel);

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (running)
            {
                KeepaliveButton.Fill = FrameScheme.Green;
            }
            else
            {
                KeepaliveButton.Fill = null;
            }
        }));
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // CreateKeyboardDisplay
    //
    // Creates the bar monitor keyboard OSD display for a keyboard device, drawn over the tile area when shown.  It is
    // not shown when created.
    //
    // device:  The keyboard device the display shows.
    //
    // Returns the new display.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private IDisplayKeyboardPages CreateKeyboardDisplay(HidDeviceInstance device)
    {
        KeyboardOsdBarDisplay display = new KeyboardOsdBarDisplay(device.Type, TileArea);
        DebugLog.Write(LogChannel.UI, "BarMonitorWindow.CreateKeyboardDisplay: display for " + device + " created.",
            defaultLoglevel);
        return display;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnClosed
    //
    // Stops the keyboard OSD host, the diagnostics display, the healing display, the tank display and the clock when
    // the window closes.
    //
    // e:  Event data, passed on unchanged.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    protected override void OnClosed(EventArgs e)
    {
        _keyboardOsdHost.Close();
        _diagnosticsDisplay.Close();
        _healingDisplay.Close();
        _tankDisplay.Close();
        _clockDisplay.Close();
        GlassContext.SignalBus.Unsubscribe<SignalUcsKeepaliveChanged>(OnUcsKeepaliveChanged);
        DebugLog.Write(LogChannel.UI, "BarMonitorWindow.OnClosed: keyboard OSD host, diagnostics display, healing "
            + "display, tank display and clock closed.", defaultLoglevel);
        base.OnClosed(e);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnManipulationBoundaryFeedback
    //
    // Marks boundary feedback as handled and does not pass it on, so a touch pan that reaches the end of scrolling
    // content does not move the window.  The first suppression is logged.
    //
    // e:  The boundary feedback event data.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    protected override void OnManipulationBoundaryFeedback(System.Windows.Input.ManipulationBoundaryFeedbackEventArgs e)
    {
        e.Handled = true;
        if (!_boundaryFeedbackReported)
        {
            _boundaryFeedbackReported = true;
            DebugLog.Write(LogChannel.UI, "BarMonitorWindow.OnManipulationBoundaryFeedback: boundary feedback "
                + "suppressed; the window will not move when a pan reaches the end of its content.", defaultLoglevel);
        }
    }
}

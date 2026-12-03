using Glass.Controls;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Signals;
using Glass.Data.Models;
using Glass.Input;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Glass;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// KeyboardOsdWindow
//
// A standalone always-on-top borderless window showing the current page
// bindings for one keyboard device type.
// Created by KeyboardManager on profile load, shown/hidden on trigger.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public partial class KeyboardOsdWindow : Window, IDisplayKeyboardPages
{
    private readonly KeyboardOsd _osd;      // the key layout and page shown in the window

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // KeyboardOsdWindow (constructor)
    //
    // Creates the window holding the keyboard OSD for a keyboard type.  Escape hides the window.
    //
    // keyboardType:  The keyboard type, which determines the key layout drawn.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public KeyboardOsdWindow(KeyboardType keyboardType)
    {
        InitializeComponent();
        _osd = new KeyboardOsd(keyboardType);
        OsdArea.Children.Add(_osd);
        DebugLog.Write(LogChannel.Input, "KeyboardOsdWindow: created for " + keyboardType + ".", LogLevel.Trace);

        KeyDown += (s, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                DebugLog.Write(LogChannel.Input, "KeyboardOsdWindow: Escape pressed, window hidden.", LogLevel.Trace);
                Hide();
            }
        };
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetPage
    //
    // Shows the given page name and key display states in the window.  Called on the window's UI thread.
    //
    // pageName:  The name of the page.
    // keys:      The display state of each bound key, keyed by key name.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void SetPage(string pageName, Dictionary<string, KeyDisplay> keys)
    {
        _osd.SetPage(pageName, keys);
        DebugLog.Write(LogChannel.Input, "KeyboardOsdWindow.SetPage: page '" + pageName + "' shown.", LogLevel.Trace);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // UpdateKey
    //
    // Redraws one key in the window with the given display state.  Called on the window's UI thread.
    //
    // keyDisplay:  The key's new display state.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void UpdateKey(KeyDisplay keyDisplay)
    {
        _osd.UpdateKey(keyDisplay);
        DebugLog.Write(LogChannel.Input, "KeyboardOsdWindow.UpdateKey: key '" + keyDisplay.KeyName + "' redrawn.",
            LogLevel.Trace);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Window_MouseLeftButtonDown
    //
    // Allows the window to be dragged by clicking anywhere on it.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        DragMove();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetKeyDown
    //
    // Sets or clears the momentary pressed visual for one key in the window.  Called on the window's UI thread.
    //
    // keyName:  The physical key name, e.g. "G1" or "X-14".
    // isDown:   True while the key is held.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void SetKeyDown(string keyName, bool isDown)
    {
        _osd.SetKeyDown(keyName, isDown);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ToggleVisibility
    //
    // Shows the window if hidden, hides it if visible.  Safe to call from any
    // thread — the work is marshaled onto the window's dispatcher.
    //
    // Returns:  True if the window is visible after the toggle.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool ToggleVisibility()
    {
        return Dispatcher.Invoke(() =>
        {
            if (IsVisible)
            {
                Hide();
                DebugLog.Write(LogChannel.Input, "KeyboardOsdWindow.ToggleVisibility: hidden.", LogLevel.Trace);
                return false;
            }

            Show();
            DebugLog.Write(LogChannel.Input, "KeyboardOsdWindow.ToggleVisibility: shown.", LogLevel.Trace);
            return true;
        });
    }
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// KeyboardOsdHost
//
// Shows keyboard page OSDs, one display per keyboard device instance, each created the first time a keyboard signal
// names its device.  The displays are created by a function given to the host.  Every signal is handled on the
// dispatcher of the thread that created the host, so the displays and the table holding them are only touched by that
// thread.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class KeyboardOsdHost
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private readonly Dispatcher _dispatcher;
    private readonly Func<HidDeviceInstance, IDisplayKeyboardPages> _createDisplay;
    private readonly Dictionary<HidDeviceInstance, IDisplayKeyboardPages> _displays =
        new Dictionary<HidDeviceInstance, IDisplayKeyboardPages>();

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // KeyboardOsdHost (constructor)
    //
    // Creates the host with no displays, bound to the calling thread's dispatcher, and subscribes to the keyboard
    // signals.
    //
    // createDisplay:  Creates a hidden, empty display for a keyboard device instance.  Called on the host's dispatcher
    //                 thread.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public KeyboardOsdHost(Func<HidDeviceInstance, IDisplayKeyboardPages> createDisplay)
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        _createDisplay = createDisplay;

        GlassContext.SignalBus.Subscribe<SignalKeyboardPageChanged>(OnPageChanged);
        GlassContext.SignalBus.Subscribe<SignalKeyboardKeyStateChanged>(OnKeyStateChanged);
        GlassContext.SignalBus.Subscribe<SignalKeyboardToggleChanged>(OnToggleChanged);
        GlassContext.SignalBus.Subscribe<SignalKeyboardOsdToggled>(OnOsdToggled);
        GlassContext.SignalBus.Subscribe<SignalKeyboardPagesUnloaded>(OnPagesUnloaded);

        DebugLog.Write(LogChannel.Input, "KeyboardOsdHost: created, subscribed to keyboard signals.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetOrCreateDisplay
    //
    // Returns the display for a keyboard device instance, creating it the first time the instance is seen.  Must run on
    // the host's dispatcher thread.
    //
    // device:  The keyboard device instance.
    //
    // Returns the instance's display.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private IDisplayKeyboardPages GetOrCreateDisplay(HidDeviceInstance device)
    {
        if (_displays.TryGetValue(device, out IDisplayKeyboardPages? existing))
        {
            return existing;
        }

        IDisplayKeyboardPages created = _createDisplay(device);
        _displays[device] = created;
        DebugLog.Write(LogChannel.Input, "KeyboardOsdHost.GetOrCreateDisplay: display created for " + device + ".",
            defaultLoglevel);
        return created;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnPageChanged
    //
    // Draws a keyboard device's page in the device's display, on the host's dispatcher thread.  The display's
    // visibility is not changed.
    //
    // signal:  The device, page name, and key display states.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnPageChanged(SignalKeyboardPageChanged signal)
    {
        _dispatcher.BeginInvoke(() =>
        {
            IDisplayKeyboardPages display = GetOrCreateDisplay(signal.Device);
            display.SetPage(signal.PageName, new Dictionary<string, KeyDisplay>(signal.Keys));
            DebugLog.Write(LogChannel.Input, "KeyboardOsdHost.OnPageChanged: page '" + signal.PageName + "' with "
                + signal.Keys.Count + " keys drawn for " + signal.Device + ".", defaultLoglevel);
        });
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnKeyStateChanged
    //
    // Sets or clears the pressed visual for one key in its device's display, on the host's dispatcher thread.  A
    // device with no display yet is skipped.
    //
    // signal:  The device, key name, and whether the key is down.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnKeyStateChanged(SignalKeyboardKeyStateChanged signal)
    {
        _dispatcher.BeginInvoke(() =>
        {
            if (!_displays.TryGetValue(signal.Device, out IDisplayKeyboardPages? display))
            {
                DebugLog.Write(LogChannel.Input, "KeyboardOsdHost.OnKeyStateChanged: no display for " + signal.Device
                    + ", key '" + signal.KeyName + "' not drawn.", defaultLoglevel);
                return;
            }

            display.SetKeyDown(signal.KeyName, signal.IsPressed);
        });
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnToggleChanged
    //
    // Redraws one toggle key in its device's display with its new state, on the host's dispatcher thread.  A device
    // with no display yet is skipped.
    //
    // signal:  The device and the key's new display state.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnToggleChanged(SignalKeyboardToggleChanged signal)
    {
        _dispatcher.BeginInvoke(() =>
        {
            if (!_displays.TryGetValue(signal.Device, out IDisplayKeyboardPages? display))
            {
                DebugLog.Write(LogChannel.Input, "KeyboardOsdHost.OnToggleChanged: no display for " + signal.Device
                    + ", toggle key '" + signal.Key.KeyName + "' not drawn.", defaultLoglevel);
                return;
            }

            display.UpdateKey(signal.Key);
            DebugLog.Write(LogChannel.Input, "KeyboardOsdHost.OnToggleChanged: toggle key '" + signal.Key.KeyName
                + "' on " + signal.Device + " drawn, on=" + signal.Key.IsPressed + ".", defaultLoglevel);
        });
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnOsdToggled
    //
    // Shows a keyboard device's display if it is hidden, and hides it if it is shown, on the host's dispatcher thread.
    // The display is created the first time the device is seen.
    //
    // signal:  The device whose OSD chord was pressed.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnOsdToggled(SignalKeyboardOsdToggled signal)
    {
        _dispatcher.BeginInvoke(() =>
        {
            IDisplayKeyboardPages display = GetOrCreateDisplay(signal.Device);
            bool visible = display.ToggleVisibility();
            DebugLog.Write(LogChannel.Input, "KeyboardOsdHost.OnOsdToggled: display for " + signal.Device
                + " is now " + (visible ? "shown" : "hidden") + ".", defaultLoglevel);
        });
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnPagesUnloaded
    //
    // Empties and hides every display, on the host's dispatcher thread.  The displays are kept.
    //
    // signal:  Carries no data.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnPagesUnloaded(SignalKeyboardPagesUnloaded signal)
    {
        _dispatcher.BeginInvoke(() =>
        {
            foreach (IDisplayKeyboardPages display in _displays.Values)
            {
                display.SetPage(string.Empty, new Dictionary<string, KeyDisplay>());
                display.Hide();
            }

            DebugLog.Write(LogChannel.Input, "KeyboardOsdHost.OnPagesUnloaded: " + _displays.Count
                + " display(s) emptied and hidden.", defaultLoglevel);
        });
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Close
    //
    // Unsubscribes from the keyboard signals and closes every display.  This is the end of the host's lifetime.  Must
    // be called on the host's dispatcher thread.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Close()
    {
        GlassContext.SignalBus.Unsubscribe<SignalKeyboardPageChanged>(OnPageChanged);
        GlassContext.SignalBus.Unsubscribe<SignalKeyboardKeyStateChanged>(OnKeyStateChanged);
        GlassContext.SignalBus.Unsubscribe<SignalKeyboardToggleChanged>(OnToggleChanged);
        GlassContext.SignalBus.Unsubscribe<SignalKeyboardOsdToggled>(OnOsdToggled);
        GlassContext.SignalBus.Unsubscribe<SignalKeyboardPagesUnloaded>(OnPagesUnloaded);

        uint closed = 0;
        foreach (IDisplayKeyboardPages display in _displays.Values)
        {
            display.Close();
            closed++;
        }

        _displays.Clear();
        DebugLog.Write(LogChannel.Input, "KeyboardOsdHost.Close: unsubscribed, " + closed + " display(s) closed.",
            defaultLoglevel);
    }
}
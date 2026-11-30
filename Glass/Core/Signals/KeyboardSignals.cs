using Glass.Controls;
using Glass.Input;

namespace Glass.Core.Signals;

///////////////////////////////////////////////////////////////////////////////////////////////
// SignalKeyboardPageChanged
//
// Raised when a keyboard device's page is to be displayed: when a profile's start page is
// set, when a page is loaded, and when the OSD chord is pressed.  Carries the full page, so a
// display that first sees the device here can draw it completely.
//
// Published on whatever thread changed the page.  Subscribers that need a specific thread
// marshal in their handler.
///////////////////////////////////////////////////////////////////////////////////////////////
public class SignalKeyboardPageChanged
{
    public HidDeviceInstance Device
    {
        get;
    }

    public string PageName
    {
        get;
    }

    public IReadOnlyDictionary<string, KeyDisplay> Keys
    {
        get;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // SignalKeyboardPageChanged (constructor)
    //
    // device:    The keyboard device the page belongs to.
    // pageName:  The name of the page.
    // keys:      The display state of each bound key on the page, keyed by key name.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public SignalKeyboardPageChanged(HidDeviceInstance device, string pageName,
        IReadOnlyDictionary<string, KeyDisplay> keys)
    {
        Device = device;
        PageName = pageName;
        Keys = keys;
    }
}

///////////////////////////////////////////////////////////////////////////////////////////////
// SignalKeyboardKeyStateChanged
//
// Raised for every press and release of a key on a keyboard device, for the momentary
// pressed visual.
//
// Published on the device's reader thread.  Subscribers that need a specific thread marshal
// in their handler.
///////////////////////////////////////////////////////////////////////////////////////////////
public class SignalKeyboardKeyStateChanged
{
    public HidDeviceInstance Device
    {
        get;
    }

    public string KeyName
    {
        get;
    }

    public bool IsPressed
    {
        get;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // SignalKeyboardKeyStateChanged (constructor)
    //
    // device:     The keyboard device the key belongs to.
    // keyName:    The physical key name, e.g. "G1" or "X-14".
    // isPressed:  True when the key went down, false when it was released.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public SignalKeyboardKeyStateChanged(HidDeviceInstance device, string keyName, bool isPressed)
    {
        Device = device;
        KeyName = keyName;
        IsPressed = isPressed;
    }
}

///////////////////////////////////////////////////////////////////////////////////////////////
// SignalKeyboardToggleChanged
//
// Raised when a toggle key on a keyboard device is turned on or off.
//
// Published on the device's reader thread.  Subscribers that need a specific thread marshal
// in their handler.
///////////////////////////////////////////////////////////////////////////////////////////////
public class SignalKeyboardToggleChanged
{
    public HidDeviceInstance Device
    {
        get;
    }

    public KeyDisplay Key
    {
        get;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // SignalKeyboardToggleChanged (constructor)
    //
    // device:  The keyboard device the key belongs to.
    // key:     The key's new display state; IsPressed is true when the toggle is on.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public SignalKeyboardToggleChanged(HidDeviceInstance device, KeyDisplay key)
    {
        Device = device;
        Key = key;
    }
}

///////////////////////////////////////////////////////////////////////////////////////////////
// SignalKeyboardOsdToggled
//
// Raised when the OSD chord is pressed on a keyboard device: the device's page display is to
// be shown if hidden, and hidden if shown.
//
// Published on the device's reader thread.  Subscribers that need a specific thread marshal
// in their handler.
///////////////////////////////////////////////////////////////////////////////////////////////
public class SignalKeyboardOsdToggled
{
    public HidDeviceInstance Device
    {
        get;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // SignalKeyboardOsdToggled (constructor)
    //
    // device:  The keyboard device whose chord was pressed.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public SignalKeyboardOsdToggled(HidDeviceInstance device)
    {
        Device = device;
    }
}

///////////////////////////////////////////////////////////////////////////////////////////////
// SignalKeyboardPagesUnloaded
//
// Raised when the active profile's keyboard pages are unloaded.  Every keyboard page display
// is to be emptied and hidden.
//
// Published on whatever thread unloaded the profile.  Subscribers that need a specific
// thread marshal in their handler.
///////////////////////////////////////////////////////////////////////////////////////////////
public class SignalKeyboardPagesUnloaded
{
}
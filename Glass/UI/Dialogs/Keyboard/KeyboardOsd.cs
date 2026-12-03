using Glass.Controls;
using Glass.Core.Logging;
using Glass.Data.Models;
using System.Windows.Controls;
using System.Windows.Media;

namespace Glass;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// KeyboardOsd
//
// The content of a keyboard OSD: The key layout of one keyboard type, showing a page name and the display state of
// each bound key.  The layout is scaled to fit the space it is given; given unlimited space, it takes its natural size.
// It does not show, hide or place itself.  All members are called on the UI thread that owns it.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class KeyboardOsd : Decorator
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private readonly KeyboardLayoutControl _layout = new KeyboardLayoutControl();

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // KeyboardOsd (constructor)
    //
    // Creates the key layout for a keyboard type, with its page name label shown and no page, inside a scaler that
    // keeps the layout's proportions.
    //
    // keyboardType:  The keyboard type, which determines the key layout drawn.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public KeyboardOsd(KeyboardType keyboardType)
    {
        _layout.ShowLabel = true;
        _layout.Device = keyboardType;

        Viewbox scaler = new Viewbox();
        scaler.Stretch = Stretch.Uniform;
        scaler.Child = _layout;
        Child = scaler;
        DebugLog.Write(LogChannel.UI, "KeyboardOsd: created for " + keyboardType + ".", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetPage
    //
    // Shows the given page name and key display states.
    //
    // pageName:  The name of the page.
    // keys:      The display state of each bound key, keyed by key name.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void SetPage(string pageName, Dictionary<string, KeyDisplay> keys)
    {
        _layout.PageName = pageName;
        _layout.Keys = keys;
        DebugLog.Write(LogChannel.UI, "KeyboardOsd.SetPage: page '" + pageName + "' with " + keys.Count + " keys.",
            defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetKeyDown
    //
    // Sets or clears the momentary pressed visual for one key.
    //
    // keyName:  The physical key name, e.g. "G1" or "X-14".
    // isDown:   True while the key is held.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void SetKeyDown(string keyName, bool isDown)
    {
        _layout.SetKeyDown(keyName, isDown);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // UpdateKey
    //
    // Redraws one key with the given display state.
    //
    // keyDisplay:  The key's new display state.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void UpdateKey(KeyDisplay keyDisplay)
    {
        _layout.UpdateKey(keyDisplay);
        DebugLog.Write(LogChannel.UI, "KeyboardOsd.UpdateKey: key '" + keyDisplay.KeyName + "' redrawn.",
            defaultLoglevel);
    }
}

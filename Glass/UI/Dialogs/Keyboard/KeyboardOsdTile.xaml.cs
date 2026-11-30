using Glass.Controls;
using Glass.Core.Logging;
using Glass.Data.Models;
using System.Windows.Controls;

namespace Glass;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// KeyboardOsdTile
//
// A bar monitor tile showing the current page bindings for one keyboard device.  It starts collapsed.  All members are
// called on the UI thread that owns the tile.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public partial class KeyboardOsdTile : UserControl, IDisplayKeyboardPages
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // KeyboardOsdTile (constructor)
    //
    // keyboardType:  The keyboard type, which determines the key layout drawn.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public KeyboardOsdTile(KeyboardType keyboardType)
    {
        InitializeComponent();
        KeyLayoutControl.Device = keyboardType;
        DebugLog.Write(LogChannel.UI, "KeyboardOsdTile: created for " + keyboardType + ".", defaultLoglevel);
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
        KeyLayoutControl.PageName = pageName;
        KeyLayoutControl.Keys = keys;
        DebugLog.Write(LogChannel.UI, "KeyboardOsdTile.SetPage: page '" + pageName + "' with " + keys.Count
            + " keys.", defaultLoglevel);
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
        KeyLayoutControl.SetKeyDown(keyName, isDown);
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
        KeyLayoutControl.UpdateKey(keyDisplay);
        DebugLog.Write(LogChannel.UI, "KeyboardOsdTile.UpdateKey: key '" + keyDisplay.KeyName + "' redrawn.",
            defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ToggleVisibility
    //
    // Shows the tile if collapsed, and collapses it if shown.
    //
    // Returns true if the tile is shown afterward.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool ToggleVisibility()
    {
        if (Visibility == System.Windows.Visibility.Visible)
        {
            Visibility = System.Windows.Visibility.Collapsed;
            DebugLog.Write(LogChannel.UI, "KeyboardOsdTile.ToggleVisibility: collapsed.", defaultLoglevel);
            return false;
        }

        Visibility = System.Windows.Visibility.Visible;
        DebugLog.Write(LogChannel.UI, "KeyboardOsdTile.ToggleVisibility: shown.", defaultLoglevel);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Hide
    //
    // Collapses the tile, so it takes no space on the bar monitor.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Hide()
    {
        Visibility = System.Windows.Visibility.Collapsed;
        DebugLog.Write(LogChannel.UI, "KeyboardOsdTile.Hide: collapsed.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Close
    //
    // Removes the tile from the panel that holds it.  A tile with no panel is left as it is.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Close()
    {
        if (Parent is not Panel panel)
        {
            DebugLog.Write(LogChannel.UI, "KeyboardOsdTile.Close: tile has no panel, nothing removed.",
                defaultLoglevel);
            return;
        }

        panel.Children.Remove(this);
        DebugLog.Write(LogChannel.UI, "KeyboardOsdTile.Close: removed from its panel.", defaultLoglevel);
    }
}

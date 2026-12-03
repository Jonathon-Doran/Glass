using Glass.Controls;
using Glass.Core.Logging;
using Glass.Data.Models;

namespace Glass;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// KeyboardOsdBarDisplay
//
// Shows one keyboard device's OSD on the bar monitor.  The OSD is held in a tile with a fixed place in the tile grid,
// the two top left cells, and is shown as the grid's overlay.  All members are called on the UI thread that owns the
// grid.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class KeyboardOsdBarDisplay : IDisplayKeyboardPages
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    // The tile's fixed place in the tile grid and its frame color.
    private const uint TileOriginColumn = 0;
    private const uint TileOriginRow = 0;
    private const uint TileColumns = 3;
    private const uint TileRows = 1;
    private const FrameScheme TileScheme = FrameScheme.Cyan;

    private readonly TileGrid _grid;        // the grid the tile is shown over
    private readonly BarTile _tile;         // the tile holding the OSD
    private readonly KeyboardOsd _osd;      // the key layout and page shown in the tile

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // KeyboardOsdBarDisplay (constructor)
    //
    // Creates the OSD for a keyboard type inside a tile at its fixed place.  The tile is not shown.
    //
    // keyboardType:  The keyboard type, which determines the key layout drawn.
    // grid:          The tile grid the tile is shown over.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public KeyboardOsdBarDisplay(KeyboardType keyboardType, TileGrid grid)
    {
        _grid = grid;
        _osd = new KeyboardOsd(keyboardType);
        _tile = new BarTile("KeyboardOsd", TileOriginColumn, TileOriginRow, TileColumns, TileRows, TileScheme);
        _tile.Content = _osd;
        DebugLog.Write(LogChannel.UI, "KeyboardOsdBarDisplay: created for " + keyboardType + " at column "
            + TileOriginColumn + ", row " + TileOriginRow + ", " + TileColumns + " by " + TileRows + " cells.",
            defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetPage
    //
    // Shows the given page name and key display states in the OSD.  The tile's visibility is not changed.
    //
    // pageName:  The name of the page.
    // keys:      The display state of each bound key, keyed by key name.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void SetPage(string pageName, Dictionary<string, KeyDisplay> keys)
    {
        _osd.SetPage(pageName, keys);
        DebugLog.Write(LogChannel.UI, "KeyboardOsdBarDisplay.SetPage: page '" + pageName + "' set.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetKeyDown
    //
    // Sets or clears the momentary pressed visual for one key in the OSD.
    //
    // keyName:  The physical key name, e.g. "G1" or "X-14".
    // isDown:   True while the key is held.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void SetKeyDown(string keyName, bool isDown)
    {
        _osd.SetKeyDown(keyName, isDown);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // UpdateKey
    //
    // Redraws one key in the OSD with the given display state.
    //
    // keyDisplay:  The key's new display state.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void UpdateKey(KeyDisplay keyDisplay)
    {
        _osd.UpdateKey(keyDisplay);
        DebugLog.Write(LogChannel.UI, "KeyboardOsdBarDisplay.UpdateKey: key '" + keyDisplay.KeyName + "' redrawn.",
            defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ToggleVisibility
    //
    // Takes the tile down when it is the grid's overlay.  Otherwise shows it as the overlay, replacing any other
    // overlay.
    //
    // Returns true if the tile is shown afterward.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool ToggleVisibility()
    {
        if (_grid.Overlay == _tile)
        {
            _grid.HideOverlay(_tile);
            DebugLog.Write(LogChannel.UI, "KeyboardOsdBarDisplay.ToggleVisibility: shown, now taken down.",
                defaultLoglevel);
            return false;
        }

        bool shown = _grid.ShowOverlay(_tile);
        DebugLog.Write(LogChannel.UI, "KeyboardOsdBarDisplay.ToggleVisibility: not shown, show request "
            + (shown ? "succeeded." : "refused."), shown ? defaultLoglevel : LogLevel.Error);
        return shown;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Hide
    //
    // Takes the tile down when it is the grid's overlay.  Otherwise nothing changes.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Hide()
    {
        bool taken = _grid.HideOverlay(_tile);
        DebugLog.Write(LogChannel.UI, "KeyboardOsdBarDisplay.Hide: " + (taken ? "taken down." : "was not shown."),
            defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Close
    //
    // Ends the display's lifetime by taking the tile down when it is shown.  The tile is never placed in the grid, so
    // nothing else is removed.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Close()
    {
        Hide();
        DebugLog.Write(LogChannel.UI, "KeyboardOsdBarDisplay.Close: closed.", defaultLoglevel);
    }
}
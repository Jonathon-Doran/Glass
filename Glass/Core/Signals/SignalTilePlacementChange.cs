using Glass.Controls;

namespace Glass.Core.Signals;

///////////////////////////////////////////////////////////////////////////////////////////////
// SignalTilePlacementChange
//
// Raised when a tile is placed in the bar monitor's tile grid, or leaves it because it was
// removed or replaced by another tile.  Published on the UI thread that owns the grid.
///////////////////////////////////////////////////////////////////////////////////////////////
public class SignalTilePlacementChange
{
    public BarTile Tile
    {
        get;
    }

    // true when the tile was placed, false when it left the grid
    public bool Placed
    {
        get;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // SignalTilePlacementChange (constructor)
    //
    // tile:    The tile whose placement changed.
    // placed:  True when the tile was placed, false when it was removed or replaced.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public SignalTilePlacementChange(BarTile tile, bool placed)
    {
        Tile = tile;
        Placed = placed;
    }
}
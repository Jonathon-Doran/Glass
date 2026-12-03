using Glass.Core.Logging;
using System.Windows;
using System.Windows.Controls;

namespace Glass.Controls;
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// TileGrid
//
// The bar monitor's tile area: A grid of equal cells whose number of columns and rows comes from the theme.  Each
// tile occupies the cells given by its fixed origin and its span.  The grid records which tile occupies each cell
// and which tiles are placed.  One tile at a time may be drawn as an overlay above the placed tiles; it is not recorded
// in the cells, and the tiles it covers are collapsed while it is shown.  All members are called on the UI thread that
// owns the grid.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class TileGrid : Grid
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private readonly uint _columns;     // grid size in cells
    private readonly uint _rows;

    // tile storage
    private readonly BarTile?[,] _cells;
    private readonly List<BarTile> _tiles = new List<BarTile>();

    // overlay storage
    private const int OverlayZIndex = 1;                                // draws the overlay above the placed tiles
    private readonly List<BarTile> _coveredTiles = new List<BarTile>(); // tiles collapsed by the overlay

    // The tile drawn over the grid, or null when no overlay is shown.
    public BarTile? Overlay { get; private set; } = null;
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TileGrid (constructor)
    //
    // Creates an empty grid with the theme's number of columns and rows, all of equal size.  When either number is
    // missing or zero, the size is invalid, it is logged, and the grid has no cells.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public TileGrid()
    {
        uint columns = ReadDimension("GlassTileGridColumns");
        uint rows = ReadDimension("GlassTileGridRows");
        if (columns == 0 || rows == 0)
        {
            DebugLog.Write(LogChannel.UI, "TileGrid: grid size is " + columns + " by " + rows
                + ", which is invalid; no cells created.", LogLevel.Error);
            columns = 0;
            rows = 0;
        }

        _columns = columns;
        _rows = rows;
        _cells = new BarTile?[columns, rows];

        for (uint column = 0; column < columns; column++)
        {
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        for (uint row = 0; row < rows; row++)
        {
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }

        DebugLog.Write(LogChannel.UI, "TileGrid: created " + columns + " by " + rows + " cells.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ReadDimension
    //
    // Looks up one grid dimension in the theme.
    //
    // key:  The resource key of the dimension.
    //
    // Returns the value, or 0 when the theme has no unsigned value under that key.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private uint ReadDimension(string key)
    {
        if (TryFindResource(key) is uint value)
        {
            return value;
        }

        DebugLog.Write(LogChannel.UI, "TileGrid.ReadDimension: theme has no unsigned value '" + key + "'.",
            LogLevel.Error);
        return 0;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Place
    //
    // Places a tile at its fixed origin, covering its span.  The request is refused, and nothing changes, when the tile
    // is already placed, when its span extends past the grid, or when any cell of its span is occupied.
    //
    // tile:  The tile to place.
    //
    // Returns true when the tile was placed, false when the request was refused.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool Place(BarTile tile)
    {
        if (_tiles.Contains(tile))
        {
            DebugLog.Write(LogChannel.UI, "TileGrid.Place: '" + tile.TileType + "' is already placed; refused.",
                LogLevel.Error);
            return false;
        }

        uint endColumn = tile.OriginColumn + tile.Columns;
        uint endRow = tile.OriginRow + tile.Rows;
        if (endColumn > _columns || endRow > _rows)
        {
            DebugLog.Write(LogChannel.UI, "TileGrid.Place: '" + tile.TileType + "' at column " + tile.OriginColumn
                + ", row " + tile.OriginRow + ", " + tile.Columns + " by " + tile.Rows + " cells, extends past the "
                + _columns + " by " + _rows + " grid; refused.", LogLevel.Error);
            return false;
        }

        for (uint column = tile.OriginColumn; column < endColumn; column++)
        {
            for (uint row = tile.OriginRow; row < endRow; row++)
            {
                BarTile? occupant = _cells[column, row];
                if (occupant != null)
                {
                    DebugLog.Write(LogChannel.UI, "TileGrid.Place: '" + tile.TileType + "' refused; the cell at column "
                        + column + ", row " + row + " is occupied by '" + occupant.TileType + "'.", LogLevel.Warn);
                    return false;
                }
            }
        }

        for (uint column = tile.OriginColumn; column < endColumn; column++)
        {
            for (uint row = tile.OriginRow; row < endRow; row++)
            {
                _cells[column, row] = tile;
            }
        }

        _tiles.Add(tile);
        Grid.SetColumn(tile, (int)tile.OriginColumn);
        Grid.SetRow(tile, (int)tile.OriginRow);
        Grid.SetColumnSpan(tile, (int)tile.Columns);
        Grid.SetRowSpan(tile, (int)tile.Rows);
        Children.Add(tile);
        DebugLog.Write(LogChannel.UI, "TileGrid.Place: '" + tile.TileType + "' placed at column " + tile.OriginColumn
            + ", row " + tile.OriginRow + ", " + tile.Columns + " by " + tile.Rows + " cells.", defaultLoglevel);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Remove
    //
    // Removes a placed tile from the grid and clears the cells it covered.  When the tile is not placed, nothing
    // changes.
    //
    // tile:  The tile to remove.
    //
    // Returns true when the tile was removed, false when it was not placed.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool Remove(BarTile tile)
    {
        if (!_tiles.Contains(tile))
        {
            DebugLog.Write(LogChannel.UI, "TileGrid.Remove: '" + tile.TileType + "' is not placed; nothing removed.",
                LogLevel.Error);
            return false;
        }

        uint endColumn = tile.OriginColumn + tile.Columns;
        uint endRow = tile.OriginRow + tile.Rows;
        for (uint column = tile.OriginColumn; column < endColumn; column++)
        {
            for (uint row = tile.OriginRow; row < endRow; row++)
            {
                _cells[column, row] = null;
            }
        }

        _tiles.Remove(tile);
        Children.Remove(tile);
        DebugLog.Write(LogChannel.UI, "TileGrid.Remove: '" + tile.TileType + "' removed from column "
            + tile.OriginColumn + ", row " + tile.OriginRow + ".", defaultLoglevel);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ShowOverlay
    //
    // Draws a tile above the placed tiles at its fixed origin, covering its span, without recording it in the cells.
    // Every placed tile that covers any cell of the span is collapsed entirely and remembered.  When a different
    // overlay is shown, it is taken down first, so only the most recent overlay is shown.  When the tile is already the
    // overlay, nothing changes.  The request is refused when the tile is placed in the grid or its span extends past
    // the grid.
    //
    // overlay:  The tile to draw over the grid.
    //
    // Returns true when the tile is the overlay afterward, false when the request was refused.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool ShowOverlay(BarTile overlay)
    {
        if (_tiles.Contains(overlay))
        {
            DebugLog.Write(LogChannel.UI, "TileGrid.ShowOverlay: '" + overlay.TileType
                + "' is placed in the grid and cannot be an overlay; refused.", LogLevel.Error);
            return false;
        }

        if (Overlay == overlay)
        {
            DebugLog.Write(LogChannel.UI, "TileGrid.ShowOverlay: '" + overlay.TileType
                + "' is already the overlay; nothing changed.", defaultLoglevel);
            return true;
        }

        uint endColumn = overlay.OriginColumn + overlay.Columns;
        uint endRow = overlay.OriginRow + overlay.Rows;
        if (endColumn > _columns || endRow > _rows)
        {
            DebugLog.Write(LogChannel.UI, "TileGrid.ShowOverlay: '" + overlay.TileType + "' at column "
                + overlay.OriginColumn + ", row " + overlay.OriginRow + ", " + overlay.Columns + " by " + overlay.Rows
                + " cells, extends past the " + _columns + " by " + _rows + " grid; refused.", LogLevel.Error);
            return false;
        }

        if (Overlay != null)
        {
            DebugLog.Write(LogChannel.UI, "TileGrid.ShowOverlay: '" + Overlay.TileType + "' replaced by '"
                + overlay.TileType + "'.", defaultLoglevel);
            HideOverlay(Overlay);
        }

        foreach (BarTile tile in _tiles)
        {
            bool overlaps = tile.OriginColumn < endColumn && overlay.OriginColumn < tile.OriginColumn + tile.Columns
                && tile.OriginRow < endRow && overlay.OriginRow < tile.OriginRow + tile.Rows;
            if (!overlaps)
            {
                continue;
            }

            tile.Visibility = Visibility.Collapsed;
            _coveredTiles.Add(tile);
            DebugLog.Write(LogChannel.UI, "TileGrid.ShowOverlay: '" + tile.TileType + "' collapsed under '"
                + overlay.TileType + "'.", defaultLoglevel);
        }

        Grid.SetColumn(overlay, (int)overlay.OriginColumn);
        Grid.SetRow(overlay, (int)overlay.OriginRow);
        Grid.SetColumnSpan(overlay, (int)overlay.Columns);
        Grid.SetRowSpan(overlay, (int)overlay.Rows);
        Panel.SetZIndex(overlay, OverlayZIndex);
        Children.Add(overlay);
        Overlay = overlay;
        DebugLog.Write(LogChannel.UI, "TileGrid.ShowOverlay: '" + overlay.TileType + "' shown at column "
            + overlay.OriginColumn + ", row " + overlay.OriginRow + ", " + overlay.Columns + " by " + overlay.Rows
            + " cells, " + _coveredTiles.Count + " tile(s) collapsed.", defaultLoglevel);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // HideOverlay
    //
    // Takes down the overlay and shows every tile it collapsed.  When the tile is not the overlay, nothing changes.
    //
    // overlay:  The tile to take down.
    //
    // Returns true when the overlay was taken down, false when the tile was not the overlay.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool HideOverlay(BarTile overlay)
    {
        if (Overlay != overlay)
        {
            DebugLog.Write(LogChannel.UI, "TileGrid.HideOverlay: '" + overlay.TileType
                + "' is not the overlay; nothing changed.", defaultLoglevel);
            return false;
        }

        Children.Remove(overlay);
        Overlay = null;
        foreach (BarTile tile in _coveredTiles)
        {
            tile.Visibility = Visibility.Visible;
            DebugLog.Write(LogChannel.UI, "TileGrid.HideOverlay: '" + tile.TileType + "' shown again.",
                defaultLoglevel);
        }

        uint restored = (uint)_coveredTiles.Count;
        _coveredTiles.Clear();
        DebugLog.Write(LogChannel.UI, "TileGrid.HideOverlay: '" + overlay.TileType + "' taken down, " + restored
            + " tile(s) shown again.", defaultLoglevel);
        return true;
    }
}
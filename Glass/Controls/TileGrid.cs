using Glass.Core.Logging;
using System.Windows;
using System.Windows.Controls;

namespace Glass.Controls;
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// TileGrid
//
// The bar monitor's tile area: A grid of equal cells whose number of columns and rows comes from the theme.  Each
// tile occupies the cells given by its fixed origin and its span.  The grid records which tile occupies each cell
// and which tiles are placed.  All members are called on the UI thread that owns the grid.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class TileGrid : Grid
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private readonly uint _columns;     // grid size in cells
    private readonly uint _rows;

    // tile storage
    private readonly BarTile?[,] _cells;
    private readonly List<BarTile> _tiles = new List<BarTile>();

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
}
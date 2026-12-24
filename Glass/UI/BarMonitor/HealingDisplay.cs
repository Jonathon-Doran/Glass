using Glass.Agents.Healing;
using Glass.Controls;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Signals;
using System.Windows.Threading;

namespace Glass;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// HealingDisplay
//
// Shows the healing agent's wards in a text tile on the bar monitor, two lines per ward: its name and number of
// attackers, then its HP and the HP it is losing or gaining per second.  Wards losing HP fastest are listed first.  The
// tile has a fixed place in the tile grid and replaces the tiles there when it is placed.  While it is placed, its
// lines are refreshed once per second; while it is out of the grid, nothing is read.  All members are called on the UI
// thread that owns the grid.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class HealingDisplay
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    // The tile's fixed place in the tile grid and its frame color.
    private const uint TileOriginColumn = 0;
    private const uint TileOriginRow = 1;
    private const uint TileColumns = 1;
    private const uint TileRows = 1;
    private const FrameScheme TileScheme = FrameScheme.Gold;

    // How often the lines are refreshed while the tile is placed.
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(1);

    private readonly TileGrid _grid;                                        // the grid the tile is placed in
    private readonly TextTile _tile;                                        // the tile holding the lines
    private readonly DispatcherTimer _timer;                                // refreshes the lines while placed
    private readonly List<WardSummary> _summaries = new List<WardSummary>();    // the wards at the last refresh
    private uint _shownWards = 0;                                           // the number of wards with lines
    private readonly List<(string Name, string Reason)> _warnings = new List<(string Name, string Reason)>();   // healer warnings at the last refresh
    private uint _shownWarnings = 0;                                        // the number of warnings with lines

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // HealingDisplay (constructor)
    //
    // Creates the text tile at its fixed place and the refresh timer, and subscribes to tile placement changes.  The
    // tile is not placed and the timer is stopped.
    //
    // grid:  The tile grid the tile is placed in.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public HealingDisplay(TileGrid grid)
    {
        _grid = grid;
        _tile = new TextTile("Healing", TileOriginColumn, TileOriginRow, TileColumns, TileRows, TileScheme);
        _tile.Title = "Healing";

        _timer = new DispatcherTimer(DispatcherPriority.Background);
        _timer.Interval = RefreshInterval;
        _timer.Tick += OnTick;

        GlassContext.SignalBus.Subscribe<SignalTilePlacementChange>(OnTilePlacementChange);

        DebugLog.Write(LogChannel.UI, "HealingDisplay: created at column " + TileOriginColumn + ", row "
            + TileOriginRow + ", " + TileColumns + " by " + TileRows + " cells, subscribed to tile placement changes.",
            defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnTilePlacementChange
    //
    // Starts refreshing the lines when the tile is placed in the grid, and stops refreshing when the tile leaves the
    // grid.  Changes to other tiles are ignored.
    //
    // signal:  The tile whose placement changed and whether it was placed.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnTilePlacementChange(SignalTilePlacementChange signal)
    {
        if (signal.Tile != _tile)
        {
            DebugLog.Write(LogChannel.UI, "HealingDisplay.OnTilePlacementChange: '" + signal.Tile.TileType
                + "' is not the healing tile; ignored.", defaultLoglevel);
            return;
        }

        if (signal.Placed)
        {
            Refresh();
            _timer.Start();
            DebugLog.Write(LogChannel.UI, "HealingDisplay.OnTilePlacementChange: placed, refreshing every "
                + RefreshInterval.TotalSeconds + " seconds.", defaultLoglevel);
            return;
        }

        _timer.Stop();
        DebugLog.Write(LogChannel.UI, "HealingDisplay.OnTilePlacementChange: left the grid, refreshing stopped.",
            defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Toggle
    //
    // Removes the tile from the grid when it is placed.  Otherwise places the tile at its fixed place, replacing any
    // tiles there.
    //
    // Returns true if the tile is placed afterward.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool Toggle()
    {
        if (_grid.IsPlaced(_tile))
        {
            _grid.Remove(_tile);
            DebugLog.Write(LogChannel.UI, "HealingDisplay.Toggle: placed, now removed.", defaultLoglevel);
            return false;
        }

        bool placed = _grid.Place(_tile);
        if (!placed)
        {
            DebugLog.Write(LogChannel.UI, "HealingDisplay.Toggle: place request refused.", LogLevel.Warn);
            return false;
        }

        DebugLog.Write(LogChannel.UI, "HealingDisplay.Toggle: placed.", defaultLoglevel);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnTick
    //
    // Refreshes the lines.
    //
    // sender:  The refresh timer.
    // e:       Event data, unused.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnTick(object? sender, EventArgs e)
    {
        Refresh();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Close
    //
    // Ends the display's lifetime: unsubscribes from tile placement changes, stops refreshing, and removes the tile
    // when it is placed.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Close()
    {
        GlassContext.SignalBus.Unsubscribe<SignalTilePlacementChange>(OnTilePlacementChange);
        _timer.Stop();
        _timer.Tick -= OnTick;

        if (!_grid.IsPlaced(_tile))
        {
            DebugLog.Write(LogChannel.UI, "HealingDisplay.Close: closed, tile was not placed.", defaultLoglevel);
            return;
        }

        _grid.Remove(_tile);
        DebugLog.Write(LogChannel.UI, "HealingDisplay.Close: closed, tile removed.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Refresh
    //
    // Rewrites the tile from the current healer warnings and ward summaries: the warnings first, then the wards,
    // most total damage taken first and by name when the totals are equal.  When the number of warnings or wards has
    // changed, every line is cleared and written again in order; otherwise each line is replaced in place.  When
    // there are no wards, one line says so.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void Refresh()
    {
        HealingCoordinator.Instance.GetWardSummaries(DateTime.UtcNow, _summaries);
        _summaries.Sort((WardSummary first, WardSummary second) =>
        {
            if (first.DamageTaken != second.DamageTaken)
            {
                return second.DamageTaken.CompareTo(first.DamageTaken);
            }

            return string.CompareOrdinal(first.Name, second.Name);
        });
        _summaries.Sort((first, second) => string.CompareOrdinal(first.Name, second.Name));
        HealingCoordinator.Instance.GetHealerWarnings(_warnings);

        uint count = (uint)_summaries.Count;
        uint warningCount = (uint)_warnings.Count;
        if (count != _shownWards || warningCount != _shownWarnings)
        {
            DebugLog.Write(LogChannel.UI, "HealingDisplay.Refresh: " + _shownWarnings + " warning(s) and "
                + _shownWards + " ward(s) changed to " + warningCount + " and " + count + "; lines rewritten.",
                defaultLoglevel);
            ClearShownLines();
        }

        for (uint index = 0; index < warningCount; index++)
        {
            (string Name, string Reason) warning = _warnings[(int)index];
            _tile.SetLine("warn" + index + "name", new TextSpan(warning.Name, TextStyle.Warning));
            _tile.SetLine("warn" + index + "reason", new TextSpan("  " + warning.Reason, TextStyle.Warning));
        }

        if (count == 0)
        {
            _tile.SetLine("none", new TextSpan("No wards", TextStyle.Dim));
        }

        for (uint index = 0; index < count; index++)
        {
            WriteWard(index, _summaries[(int)index]);
        }

        _shownWarnings = warningCount;
        _shownWards = count;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ClearShownLines
    //
    // Removes every warning line, every ward line and the no-wards line from the tile, so the lines can be written
    // again in order.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void ClearShownLines()
    {
        for (uint index = 0; index < _shownWarnings; index++)
        {
            _tile.RemoveLine("warn" + index + "name");
            _tile.RemoveLine("warn" + index + "reason");
        }

        for (uint index = 0; index < _shownWards; index++)
        {
            _tile.RemoveLine("ward" + index + "name");
            _tile.RemoveLine("ward" + index + "hp");
            _tile.RemoveLine("ward" + index + "healer");
        }

        _tile.RemoveLine("none");
        DebugLog.Write(LogChannel.UI, "HealingDisplay.ClearShownLines: " + _shownWarnings + " warning(s) and "
            + _shownWards + " ward(s) cleared.", defaultLoglevel);
        _shownWarnings = 0;
        _shownWards = 0;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // WriteWard
    //
    // Writes the three lines for one ward at one position in the list: its name and number of attackers, its HP and
    // its loss or gain per second, and its assigned healer.  A ward with no name is shown by its EntityId; a ward with
    // no healer is shown in the warning style.
    //
    // index:    The ward's position in the list, from 0.
    // summary:  The ward's state.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void WriteWard(uint index, WardSummary summary)
    {
        string name = summary.Name;
        if (name.Length == 0)
        {
            name = summary.Ward.ToString();
        }

        _tile.SetLine("ward" + index + "name", new TextSpan(name, TextStyle.Emphasis),
            new TextSpan("  " + summary.Attackers + " attacking", TextStyle.Dim));

        string rateText;
        if (summary.NetLossRate >= 0.0)
        {
            rateText = "loss " + summary.NetLossRate.ToString("F1") + "/s";
        }
        else
        {
            rateText = "gain " + (-summary.NetLossRate).ToString("F1") + "/s";
        }

        _tile.SetLine("ward" + index + "hp", new TextSpan("  HP " + summary.CurrentHp + "/" + summary.MaxHp + ", "
            + rateText, TextStyle.Normal));

        if (summary.HealerName.Length == 0)
        {
            _tile.SetLine("ward" + index + "healer", new TextSpan("  no healer", TextStyle.Warning));
        }
        else
        {
            _tile.SetLine("ward" + index + "healer", new TextSpan("  healer " + summary.HealerName, TextStyle.Dim));
        }
    }
}
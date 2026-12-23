using Glass.Agents.Healing;
using Glass.Agents.Roles;
using Glass.Controls;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Signals;
using Glass.World;
using System.Windows.Threading;

namespace Glass;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// TankDisplay
//
// Shows the characters that hold a tank role in a text tile on the bar monitor, two lines per tank: Its role, name and
// number of attackers, then its HP and the HP it is losing or gaining per second.  The main tanks are listed first,
// then the off tanks, each in the order the role plan holds them, so a tank keeps its place.  The tile has a fixed
// place in the tile grid and replaces the tiles there when it is placed.  While it is placed, its lines are refreshed
// once per second; while it is out of the grid, nothing is read.  All members are called on the UI thread that owns
// the grid.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class TankDisplay
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    // The tile's fixed place in the tile grid and its frame color.
    private const uint TileOriginColumn = 1;
    private const uint TileOriginRow = 1;
    private const uint TileColumns = 1;
    private const uint TileRows = 1;
    private const FrameScheme TileScheme = FrameScheme.Cyan;

    // The short labels shown before a tank's name.
    private const string MainTankLabel = "MT";
    private const string OffTankLabel = "OT";

    // How often the lines are refreshed while the tile is placed.
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(1);

    private readonly TileGrid _grid;                                        // the grid the tile is placed in
    private readonly TextTile _tile;                                        // the tile holding the lines
    private readonly DispatcherTimer _timer;                                // refreshes the lines while placed
    private readonly List<WardSummary> _summaries = new List<WardSummary>();    // the wards at the last refresh
    private uint _shownTanks = 0;                                           // the number of tanks with lines

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TankDisplay (constructor)
    //
    // Creates the text tile at its fixed place and the refresh timer, and subscribes to tile placement changes.  The
    // tile is not placed and the timer is stopped.
    //
    // grid:  The tile grid the tile is placed in.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public TankDisplay(TileGrid grid)
    {
        _grid = grid;
        _tile = new TextTile("Tanks", TileOriginColumn, TileOriginRow, TileColumns, TileRows, TileScheme);
        _tile.Title = "Tanks";

        _timer = new DispatcherTimer(DispatcherPriority.Background);
        _timer.Interval = RefreshInterval;
        _timer.Tick += OnTick;

        GlassContext.SignalBus.Subscribe<SignalTilePlacementChange>(OnTilePlacementChange);

        DebugLog.Write(LogChannel.UI, "TankDisplay: created at column " + TileOriginColumn + ", row "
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
            DebugLog.Write(LogChannel.UI, "TankDisplay.OnTilePlacementChange: '" + signal.Tile.TileType
                + "' is not the tank tile; ignored.", defaultLoglevel);
            return;
        }

        if (signal.Placed)
        {
            Refresh();
            _timer.Start();
            DebugLog.Write(LogChannel.UI, "TankDisplay.OnTilePlacementChange: placed, refreshing every "
                + RefreshInterval.TotalSeconds + " seconds.", defaultLoglevel);
            return;
        }

        _timer.Stop();
        DebugLog.Write(LogChannel.UI, "TankDisplay.OnTilePlacementChange: left the grid, refreshing stopped.",
            defaultLoglevel);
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
            DebugLog.Write(LogChannel.UI, "TankDisplay.Toggle: placed, now removed.", defaultLoglevel);
            return false;
        }

        bool placed = _grid.Place(_tile);
        if (!placed)
        {
            DebugLog.Write(LogChannel.UI, "TankDisplay.Toggle: place request refused.", LogLevel.Warn);
            return false;
        }

        DebugLog.Write(LogChannel.UI, "TankDisplay.Toggle: placed.", defaultLoglevel);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Close
    //
    // Ends the display's lifetime: Unsubscribes from tile placement changes, stops refreshing, and removes the tile
    // when it is placed.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Close()
    {
        GlassContext.SignalBus.Unsubscribe<SignalTilePlacementChange>(OnTilePlacementChange);
        _timer.Stop();
        _timer.Tick -= OnTick;

        if (!_grid.IsPlaced(_tile))
        {
            DebugLog.Write(LogChannel.UI, "TankDisplay.Close: closed, tile was not placed.", defaultLoglevel);
            return;
        }

        _grid.Remove(_tile);
        DebugLog.Write(LogChannel.UI, "TankDisplay.Close: closed, tile removed.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Refresh
    //
    // Rewrites the tile from the role plans and the current ward summaries: The main tanks of every plan first, then
    // the off tanks, each in the order its plan holds them.  When the number of tanks has changed, every line is
    // cleared and written again in order; otherwise each line is replaced in place.  When no tank is assigned, one
    // line says so.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void Refresh()
    {
        HealingCoordinator.Instance.GetWardSummaries(DateTime.UtcNow, _summaries);

        Dictionary<EntityId, WardSummary> summariesByWard = new Dictionary<EntityId, WardSummary>();
        foreach (WardSummary summary in _summaries)
        {
            summariesByWard[summary.Ward] = summary;
        }

        List<RolePlan> plans = RolePlanDirectory.Instance.GetAllPlans();
        List<(EntityId Tank, string Label)> tanks = new List<(EntityId Tank, string Label)>();

        foreach (RolePlan plan in plans)
        {
            foreach (EntityId tank in plan.GetAssigned(CharacterRole.MainTank))
            {
                tanks.Add((tank, MainTankLabel));
            }
        }

        foreach (RolePlan plan in plans)
        {
            foreach (EntityId tank in plan.GetAssigned(CharacterRole.OffTank))
            {
                tanks.Add((tank, OffTankLabel));
            }
        }

        uint count = (uint)tanks.Count;
        if (count != _shownTanks)
        {
            DebugLog.Write(LogChannel.UI, "TankDisplay.Refresh: " + _shownTanks + " tank(s) changed to " + count
                + "; lines rewritten.", defaultLoglevel);
            ClearShownLines();
        }

        if (count == 0)
        {
            _tile.SetLine("none", new TextSpan("No tank assigned", TextStyle.Dim));
        }

        for (uint index = 0; index < count; index++)
        {
            (EntityId Tank, string Label) tank = tanks[(int)index];
            summariesByWard.TryGetValue(tank.Tank, out WardSummary? summary);
            WriteTank(index, tank.Label, tank.Tank, summary);
        }

        _shownTanks = count;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ClearShownLines
    //
    // Removes every tank line and the no-tank line from the tile, so the lines can be written again in order.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void ClearShownLines()
    {
        for (uint index = 0; index < _shownTanks; index++)
        {
            _tile.RemoveLine("tank" + index + "name");
            _tile.RemoveLine("tank" + index + "hp");
        }

        _tile.RemoveLine("none");
        DebugLog.Write(LogChannel.UI, "TankDisplay.ClearShownLines: " + _shownTanks + " tank(s) cleared.",
            defaultLoglevel);
        _shownTanks = 0;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // WriteTank
    //
    // Writes the two lines for one tank at one position in the list: Its role label, name and number of attackers,
    // then its HP and its loss or gain per second.  A tank with no name is shown by its EntityId.  A tank with no ward
    // summary is shown by its EntityId with a warning line in place of the HP.
    //
    // index:    The tank's position in the list, from 0.
    // label:    The short label of the tank's role.
    // tank:     The EntityId of the tank.
    // summary:  The tank's state as a ward, or null when it is not a ward.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void WriteTank(uint index, string label, EntityId tank, WardSummary? summary)
    {
        if (summary == null)
        {
            _tile.SetLine("tank" + index + "name", new TextSpan(label + " " + tank, TextStyle.Emphasis));
            _tile.SetLine("tank" + index + "hp", new TextSpan("  not a ward, no HP data", TextStyle.Warning));
            DebugLog.Write(LogChannel.UI, "TankDisplay.WriteTank: " + label + " " + tank
                + " is not a ward; no HP data shown.", defaultLoglevel);
            return;
        }

        string name = summary.Name;
        if (name.Length == 0)
        {
            name = summary.Ward.ToString();
        }

        _tile.SetLine("tank" + index + "name", new TextSpan(label + " " + name, TextStyle.Emphasis),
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

        _tile.SetLine("tank" + index + "hp", new TextSpan("  HP " + summary.CurrentHp + "/" + summary.MaxHp + ", "
            + rateText, TextStyle.Normal));
    }
}
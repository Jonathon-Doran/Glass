using Glass.Controls;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Signals;
using Glass.Network.Protocol;
using System.Diagnostics;
using System.Windows.Threading;

namespace Glass;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// DiagnosticsDisplay
//
// Shows Glass's running statistics in a text tile on the bar monitor: the message counts from opcode dispatch, the
// message counts of selected handlers, process and GC memory, and buffer pool usage.  The tile has a fixed place in
// the tile grid and replaces the tiles there when it is placed.  While it is placed, its lines are refreshed once per
// second; while it is out of the grid, nothing is read.  All members are called on the UI thread that owns the grid.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class DiagnosticsDisplay
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    // The tile's fixed place in the tile grid and its frame color.
    private const uint TileOriginColumn = 3;
    private const uint TileOriginRow = 0;
    private const uint TileColumns = 1;
    private const uint TileRows = 2;
    private const FrameScheme TileScheme = FrameScheme.Magenta;

    // How often the lines are refreshed while the tile is shown.
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(1);

    // The opcodes whose handler message counts are shown, one line each.
    private static readonly string[] WatchedOpcodes = { "OP_Level" };

    private readonly TileGrid _grid;                // the grid the tile is shown over
    private readonly TextTile _tile;                // the tile holding the lines
    private readonly DispatcherTimer _timer;        // refreshes the lines while the tile is shown

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // DiagnosticsDisplay (constructor)
    //
    // Creates the text tile at its fixed place and the refresh timer, and subscribes to tile placement changes.  The
    // tile is not placed and the timer is stopped.
    //
    // grid:  The tile grid the tile is placed in.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public DiagnosticsDisplay(TileGrid grid)
    {
        _grid = grid;
        _tile = new TextTile("Diagnostics", TileOriginColumn, TileOriginRow, TileColumns, TileRows, TileScheme);
        _tile.Title = "Diagnostics";

        _timer = new DispatcherTimer(DispatcherPriority.Background);
        _timer.Interval = RefreshInterval;
        _timer.Tick += OnTick;

        GlassContext.SignalBus.Subscribe<SignalTilePlacementChange>(OnTilePlacementChange);

        DebugLog.Write(LogChannel.UI, "DiagnosticsDisplay: created at column " + TileOriginColumn + ", row "
            + TileOriginRow + ", " + TileColumns + " by " + TileRows + " cells, subscribed to tile placement changes.",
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
            DebugLog.Write(LogChannel.UI, "DiagnosticsDisplay.Toggle: placed, now removed.", defaultLoglevel);
            return false;
        }

        bool placed = _grid.Place(_tile);
        if (!placed)
        {
            DebugLog.Write(LogChannel.UI, "DiagnosticsDisplay.Toggle: place request refused.", LogLevel.Warn);
            return false;
        }

        DebugLog.Write(LogChannel.UI, "DiagnosticsDisplay.Toggle: placed.", defaultLoglevel);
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
            DebugLog.Write(LogChannel.UI, "DiagnosticsDisplay.Close: closed, tile was not placed.", defaultLoglevel);
            return;
        }

        _grid.Remove(_tile);
        DebugLog.Write(LogChannel.UI, "DiagnosticsDisplay.Close: closed, tile removed.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Refresh
    //
    // Rewrites every line of the tile from the current statistics: the time since the last message, the dispatched
    // and unhandled message counts, one line per watched opcode with its handler's message count, the
    // process peak working set, the GC heap size and collection counts, and one line per buffer pool size class.  A
    // watched opcode shows "no dispatcher" when opcode dispatch has not been created, and "no handler" when no handler
    // is registered for it.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void Refresh()
    {
        const double BytesPerMegabyte = 1024.0 * 1024.0;

        DateTime? lastMessage = NetworkStatistics.LastMessageTime;
        string lastText = "none";
        if (lastMessage.HasValue)
        {
            double secondsAgo = (DateTime.UtcNow - lastMessage.Value).TotalSeconds;
            lastText = secondsAgo.ToString("F1") + " s ago";
        }
        _tile.SetLine("last", new TextSpan("Last message: ", TextStyle.Dim), new TextSpan(lastText, TextStyle.Normal));

        _tile.SetLine("dispatched", new TextSpan("Dispatched: ", TextStyle.Dim),
            new TextSpan(NetworkStatistics.MessagesDispatched + " messages", TextStyle.Normal));
        _tile.SetLine("unhandled", new TextSpan("No handler: ", TextStyle.Dim),
            new TextSpan(NetworkStatistics.MessagesUnhandled + " messages", TextStyle.Normal));

        bool dispatchCreated = OpcodeDispatch.IsCreated;
        foreach (string opcodeName in WatchedOpcodes)
        {
            string countText = "no dispatcher";
            if (dispatchCreated)
            {
                ulong? count = OpcodeDispatch.Instance.MessagesHandledFor(opcodeName);
                countText = count.HasValue ? count.Value + " messages" : "no handler";
            }
            _tile.SetLine("opcode:" + opcodeName, new TextSpan(opcodeName + ": ", TextStyle.Dim),
                new TextSpan(countText, TextStyle.Normal));
        }

        Process process = Process.GetCurrentProcess();
        long peakWorkingSet = process.PeakWorkingSet64;
        process.Dispose();
        _tile.SetLine("peak", new TextSpan("Peak working set: ", TextStyle.Dim),
            new TextSpan((peakWorkingSet / BytesPerMegabyte).ToString("F1") + " MB", TextStyle.Normal));

        GCMemoryInfo memoryInfo = GC.GetGCMemoryInfo();
        _tile.SetLine("heap", new TextSpan("GC heap: ", TextStyle.Dim),
            new TextSpan((memoryInfo.HeapSizeBytes / BytesPerMegabyte).ToString("F1") + " MB", TextStyle.Normal));
        _tile.SetLine("collections", new TextSpan("Collections: ", TextStyle.Dim),
            new TextSpan("gen0 " + GC.CollectionCount(0) + ", gen1 " + GC.CollectionCount(1) + ", gen2 "
                + GC.CollectionCount(2), TextStyle.Normal));

        for (uint classIndex = 0; classIndex < GlassContext.BufferPool.ClassCount; classIndex++)
        {
            if (!GlassContext.BufferPool.GetClassStatistics(classIndex, out uint size, out uint highWater,
                out uint depth, out uint waits))
            {
                continue;
            }

            _tile.SetLine("pool:" + classIndex, new TextSpan(size + ": ", TextStyle.Dim),
                new TextSpan("peak " + highWater + "/" + depth + " bufs, " + waits + " waits",
                    TextStyle.Normal));
        }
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
            DebugLog.Write(LogChannel.UI, "DiagnosticsDisplay.OnTilePlacementChange: '" + signal.Tile.TileType
                + "' is not the diagnostics tile; ignored.", defaultLoglevel);
            return;
        }

        if (signal.Placed)
        {
            Refresh();
            _timer.Start();
            DebugLog.Write(LogChannel.UI, "DiagnosticsDisplay.OnTilePlacementChange: placed, refreshing every "
                + RefreshInterval.TotalSeconds + " seconds.", defaultLoglevel);
            return;
        }

        _timer.Stop();
        DebugLog.Write(LogChannel.UI, "DiagnosticsDisplay.OnTilePlacementChange: left the grid, refreshing stopped.",
            defaultLoglevel);
    }
}

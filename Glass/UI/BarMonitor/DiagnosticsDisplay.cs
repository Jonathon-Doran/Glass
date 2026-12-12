using Glass.Controls;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Network.Protocol;
using System.Diagnostics;
using System.Windows.Threading;

namespace Glass;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// DiagnosticsDisplay
//
// Shows Glass's running statistics in a text tile on the bar monitor: the clock, the message counts from opcode
// dispatch, the message counts of selected handlers, process and GC memory, and buffer pool usage.  The tile has a
// fixed place in the tile grid and is shown as the grid's overlay.  While it is shown, its lines are refreshed once per
// second; while it is hidden, nothing is read.  All members are called on the UI thread that owns the grid.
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
    // Creates the text tile at its fixed place and the refresh timer.  The tile is not shown and the timer is stopped.
    //
    // grid:  The tile grid the tile is shown over.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public DiagnosticsDisplay(TileGrid grid)
    {
        _grid = grid;
        _tile = new TextTile("Diagnostics", TileOriginColumn, TileOriginRow, TileColumns, TileRows, TileScheme);
        _tile.Title = "Diagnostics";

        _timer = new DispatcherTimer(DispatcherPriority.Background);
        _timer.Interval = RefreshInterval;
        _timer.Tick += OnTick;

        DebugLog.Write(LogChannel.UI, "DiagnosticsDisplay: created at column " + TileOriginColumn + ", row "
            + TileOriginRow + ", " + TileColumns + " by " + TileRows + " cells.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Toggle
    //
    // Takes the tile down and stops refreshing when it is the grid's overlay.  Otherwise fills the lines, shows the
    // tile as the overlay, replacing any other overlay, and starts refreshing.
    //
    // Returns true if the tile is shown afterward.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool Toggle()
    {
        if (_grid.Overlay == _tile)
        {
            _timer.Stop();
            _grid.HideOverlay(_tile);
            DebugLog.Write(LogChannel.UI, "DiagnosticsDisplay.Toggle: shown, now taken down.", defaultLoglevel);
            return false;
        }

        Refresh();
        bool shown = _grid.ShowOverlay(_tile);
        if (!shown)
        {
            DebugLog.Write(LogChannel.UI, "DiagnosticsDisplay.Toggle: show request refused.", LogLevel.Error);
            return false;
        }

        _timer.Start();
        DebugLog.Write(LogChannel.UI, "DiagnosticsDisplay.Toggle: shown, refreshing every "
            + RefreshInterval.TotalSeconds + " seconds.", defaultLoglevel);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnTick
    //
    // Refreshes the lines while the tile is the grid's overlay.  When another overlay has replaced the tile, stops
    // refreshing.
    //
    // sender:  The refresh timer.
    // e:       Event data, unused.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnTick(object? sender, EventArgs e)
    {
        if (_grid.Overlay != _tile)
        {
            _timer.Stop();
            DebugLog.Write(LogChannel.UI, "DiagnosticsDisplay.OnTick: tile replaced by another overlay, refreshing "
                + "stopped.", defaultLoglevel);
            return;
        }

        Refresh();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Close
    //
    // Ends the display's lifetime: stops refreshing and takes the tile down when it is the grid's overlay.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Close()
    {
        _timer.Stop();
        _timer.Tick -= OnTick;
        bool taken = _grid.HideOverlay(_tile);
        DebugLog.Write(LogChannel.UI, "DiagnosticsDisplay.Close: closed, tile " + (taken ? "taken down." : "was not shown."),
            defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Refresh
    //
    // Rewrites every line of the tile from the current statistics: the clock, the time since the last message, the
    // dispatched and unhandled message counts, one line per watched opcode with its handler's message count, the
    // process peak working set, the GC heap size and collection counts, and one line per buffer pool size class.  A
    // watched opcode shows "no dispatcher" when opcode dispatch has not been created, and "no handler" when no handler
    // is registered for it.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void Refresh()
    {
        const double BytesPerMegabyte = 1024.0 * 1024.0;

        _tile.SetLine("clock", new TextSpan("Clock: ", TextStyle.Dim),
            new TextSpan(DateTime.Now.ToString("HH:mm:ss"), TextStyle.Normal));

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

            _tile.SetLine("pool:" + classIndex, new TextSpan(size + " B: ", TextStyle.Dim),
                new TextSpan("peak " + highWater + " of " + depth + " buffers, " + waits + " waits",
                    TextStyle.Normal));
        }
    }
}

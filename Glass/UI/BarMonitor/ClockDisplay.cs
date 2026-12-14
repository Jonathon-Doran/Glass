using Glass.Core.Logging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Glass;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// ClockDisplay
//
// Shows the local time on the bar monitor's light bar, one character per fixed-width grid column, so the time does not
// shift sideways when the digits change.  Digits and separators have their own column widths from the theme.  The
// time is checked several times per second and only the characters that change are rewritten.  All members are called
// on the UI thread that owns the grid.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class ClockDisplay
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private const string TimeFormat = "HH:mm:ss";

    // How often the time is checked.
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(250);

    private readonly Grid _grid;                    // the grid holding one text block per character
    private readonly TextBlock[] _cells;            // the text blocks, in character order
    private readonly DispatcherTimer _timer;        // checks the time
    private string _shown = string.Empty;           // the time currently shown

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ClockDisplay (constructor)
    //
    // Adds one column and one text block to the grid for each character of the formatted time, shows the current time,
    // and starts the timer that keeps it current.
    //
    // grid:  The empty grid that shows the time.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public ClockDisplay(Grid grid)
    {
        _grid = grid;
        GridLength digitWidth = ReadWidth("GlassLightBarClockDigitWidth");
        GridLength separatorWidth = ReadWidth("GlassLightBarClockSeparatorWidth");

        string sample = DateTime.Now.ToString(TimeFormat);
        _cells = new TextBlock[sample.Length];
        for (int index = 0; index < sample.Length; index++)
        {
            ColumnDefinition column = new ColumnDefinition();
            if (char.IsDigit(sample[index]))
            {
                column.Width = digitWidth;
            }
            else
            {
                column.Width = separatorWidth;
            }

            _grid.ColumnDefinitions.Add(column);

            TextBlock cell = new TextBlock();
            cell.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(cell, index);
            _grid.Children.Add(cell);
            _cells[index] = cell;
        }

        DebugLog.Write(LogChannel.UI, "ClockDisplay: " + _cells.Length + " character columns created for format '"
            + TimeFormat + "'.", defaultLoglevel);

        _timer = new DispatcherTimer(DispatcherPriority.Background);
        _timer.Interval = CheckInterval;
        _timer.Tick += OnTick;

        OnTick(null, EventArgs.Empty);
        _timer.Start();
        DebugLog.Write(LogChannel.UI, "ClockDisplay: started, checking every " + CheckInterval.TotalMilliseconds
            + " ms.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ReadWidth
    //
    // Looks up a column width in the theme.
    //
    // key:  The resource key of the width.
    //
    // Returns the width, or a column sized to its content when the theme has no width under that key.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private GridLength ReadWidth(string key)
    {
        if (_grid.TryFindResource(key) is double width)
        {
            DebugLog.Write(LogChannel.UI, "ClockDisplay.ReadWidth: '" + key + "' is " + width + ".", defaultLoglevel);
            return new GridLength(width);
        }

        DebugLog.Write(LogChannel.UI, "ClockDisplay.ReadWidth: theme has no width '" + key
            + "'; column sized to its content.", LogLevel.Error);
        return GridLength.Auto;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnTick
    //
    // Rewrites each character of the shown time that differs from the current time.
    //
    // sender:  The timer, or null when called directly.
    // e:       Event data, unused.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnTick(object? sender, EventArgs e)
    {
        string now = DateTime.Now.ToString(TimeFormat);
        if (now == _shown)
        {
            return;
        }

        for (int index = 0; index < _cells.Length; index++)
        {
            if (_shown.Length == _cells.Length && _shown[index] == now[index])
            {
                continue;
            }

            _cells[index].Text = now[index].ToString();
        }

        _shown = now;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Close
    //
    // Ends the display's lifetime: stops the timer.  The grid keeps the last time shown.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Close()
    {
        _timer.Stop();
        _timer.Tick -= OnTick;
        DebugLog.Write(LogChannel.UI, "ClockDisplay.Close: stopped.", defaultLoglevel);
    }
}
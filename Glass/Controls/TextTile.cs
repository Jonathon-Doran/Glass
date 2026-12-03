using Glass.Core.Logging;
using System.Windows;
using System.Windows.Controls;

namespace Glass.Controls;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// TextStyle
//
// The named styles a span of text can be drawn in.  Each name matches a text style in the theme, which defines its
// font family, size, weight and color.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public enum TextStyle
{
    Normal,
    Dim,
    Emphasis,
    Warning,
    Fixed
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// TextSpan
//
// One piece of text and the style it is drawn in.  A line of a text tile is made of one or more spans.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public sealed class TextSpan
{
    public string Text { get; }
    public TextStyle Style { get; }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TextSpan (constructor)
    //
    // text:   The text to draw.
    // style:  The style to draw it in.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public TextSpan(string text, TextStyle style)
    {
        Text = text;
        Style = style;
    }
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// TextTile
//
// A tile that shows lines of styled text.  Each line has a key and is made of one or more spans.  Lines appear in the
// order they were first added.  When the lines do not fit, they scroll in the shared scroll.  All members are called on
// the UI thread that owns the tile.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class TextTile : BarTile
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    // The stack the lines are drawn in, and each line's text block by key.
    private readonly StackPanel _lines = new StackPanel();
    private readonly Dictionary<string, TextBlock> _lineByKey = new Dictionary<string, TextBlock>();

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TextTile (constructor)
    //
    // Creates a text tile with no lines.  Its content is the shared scroll holding the stack of lines.
    //
    // tileType:      The name of the tile type.
    // originColumn:  The grid column of the tile's top left cell.
    // originRow:     The grid row of the tile's top left cell.
    // columns:       The width of the tile in grid cells.
    // rows:          The height of the tile in grid cells.
    // scheme:        The color scheme of the frame.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public TextTile(string tileType, uint originColumn, uint originRow, uint columns, uint rows, FrameScheme scheme)
        : base(tileType, originColumn, originRow, columns, rows, scheme)
    {
        ScrollViewer scroll = new ScrollViewer();
        scroll.SetResourceReference(StyleProperty, "GlassScrollStyle");
        scroll.Content = _lines;
        Content = scroll;
        DebugLog.Write(LogChannel.UI, "TextTile: '" + tileType + "' created.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // FindTextStyle
    //
    // Looks up a text style in the theme.  The resource key is "GlassText", the style name and "Style", so every
    // TextStyle name needs a matching style in the theme.
    //
    // style:  The name of the style.
    //
    // Returns the style, or null when no resource has that key or the resource under that key is not a style.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private Style? FindTextStyle(TextStyle style)
    {
        string key = "GlassText" + style + "Style";
        object? resource = TryFindResource(key);
        if (resource is Style found)
        {
            return found;
        }

        if (resource == null)
        {
            DebugLog.Write(LogChannel.UI, "TextTile.FindTextStyle: '" + TileType + "' no resource has key '" + key
                + "'.", LogLevel.Error);
            return null;
        }

        DebugLog.Write(LogChannel.UI, "TextTile.FindTextStyle: '" + TileType + "' resource '" + key + "' is a "
            + resource.GetType().Name + ", not a style.", LogLevel.Error);
        return null;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetLine
    //
    // Sets the line under a key to the given spans.  A new key adds a line at the bottom; an existing key replaces that
    // line's text in place.  Each span is drawn in its style from the theme, or unstyled when the style is missing.
    //
    // key:    The key of the line.
    // spans:  The pieces of text that make up the line, in order.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void SetLine(string key, params TextSpan[] spans)
    {
        if (_lineByKey.TryGetValue(key, out TextBlock? line))
        {
            line.Inlines.Clear();
            DebugLog.Write(LogChannel.UI, "TextTile.SetLine: '" + TileType + "' line '" + key + "' replaced with "
                + spans.Length + " spans.", defaultLoglevel);
        }
        else
        {
            line = new TextBlock();
            line.TextWrapping = TextWrapping.Wrap;
            line.SetResourceReference(MarginProperty, "GlassTextLineMargin");
            _lines.Children.Add(line);
            _lineByKey.Add(key, line);
            DebugLog.Write(LogChannel.UI, "TextTile.SetLine: '" + TileType + "' line '" + key + "' added with "
                + spans.Length + " spans.", defaultLoglevel);
        }

        foreach (TextSpan span in spans)
        {
            System.Windows.Documents.Run run = new System.Windows.Documents.Run(span.Text);
            Style? style = FindTextStyle(span.Style);
            if (style != null)
            {
                run.Style = style;
            }

            line.Inlines.Add(run);
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RemoveLine
    //
    // Removes the line under a key.  The lines below it move up.
    //
    // key:  The key of the line.
    //
    // Returns true when a line was removed, false when no line has that key.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool RemoveLine(string key)
    {
        if (!_lineByKey.TryGetValue(key, out TextBlock? line))
        {
            DebugLog.Write(LogChannel.UI, "TextTile.RemoveLine: '" + TileType + "' has no line '" + key
                + "'; nothing removed.", defaultLoglevel);
            return false;
        }

        _lines.Children.Remove(line);
        _lineByKey.Remove(key);
        DebugLog.Write(LogChannel.UI, "TextTile.RemoveLine: '" + TileType + "' line '" + key + "' removed.",
            defaultLoglevel);
        return true;
    }

}

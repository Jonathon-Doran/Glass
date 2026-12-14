using Glass.Core.Logging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Glass.Controls;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// BarTile
//
// The base of every bar monitor tile.  A tile has a type name, a fixed origin cell, a size in grid cells, a frame
// scheme and an optional title, and holds one content element.
// core line, drawn in the three shades of the tile's scheme.  The content is drawn above the frame, so it is not
// blurred and changing it does not redraw the glow.  A tile with no content is a blank tile.  The look comes from the
// BarTile style in Generic.xaml, which derived tiles share.  All members are called on the UI thread that owns the tile.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class BarTile : ContentControl
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    public static readonly DependencyProperty SchemeProperty = DependencyProperty.Register(nameof(Scheme),
        typeof(FrameScheme), typeof(BarTile), new FrameworkPropertyMetadata(FrameScheme.Green, OnSchemeChanged));

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title),
        typeof(string), typeof(BarTile), new FrameworkPropertyMetadata(string.Empty));

    private Border? _outer = null;
    private Border? _mid = null;
    private Border? _core = null;
    private TextBlock? _title = null;
    private bool _permanent = false;

    // The name of the tile type, for example "Healer".
    public string TileType { get; }

    // The tile's size in grid cells.
    public uint Columns { get; }
    public uint Rows { get; }
    public uint OriginColumn { get; }       // the column of the top left cell for a tile
    public uint OriginRow { get; }          // the row of the top left cell

    // True when the tile may not be replaced or covered by another tile.  Set once, when the tile is created.
    public bool Permanent
    {
        get
        {
            return _permanent;
        }
        init
        {
            _permanent = value;
            DebugLog.Write(LogChannel.UI, "BarTile.Permanent: '" + TileType + "' set to " + value + ".", defaultLoglevel);
        }
    }

    // The color scheme of the frame and title.
    public FrameScheme Scheme
    {
        get { return (FrameScheme)GetValue(SchemeProperty); }
        set { SetValue(SchemeProperty, value); }
    }

    // The text shown at the top of the tile.  An empty title takes no space.
    public string Title
    {
        get { return (string)GetValue(TitleProperty); }
        set { SetValue(TitleProperty, value); }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // BarTile (static constructor)
    //
    // Makes BarTile and every tile derived from it use the BarTile style.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    static BarTile()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(BarTile), new FrameworkPropertyMetadata(typeof(BarTile)));
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // BarTile (constructor)
    //
    // Creates a tile with no content and no title.  A requested width or height of zero cells is invalid, is logged,
    // and is replaced by one cell.
    //
    // tileType:      The name of the tile type.
    // originColumn:  The grid column of the tile's top left cell.
    // originRow:     The grid row of the tile's top left cell.
    // columns:       The width of the tile in grid cells.
    // rows:          The height of the tile in grid cells.
    // scheme:        The color scheme of the frame.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public BarTile(string tileType, uint originColumn, uint originRow, uint columns, uint rows, FrameScheme scheme)
    {
        if (columns == 0)
        {
            DebugLog.Write(LogChannel.UI, "BarTile: '" + tileType + "' requests 0 columns; 1 used.", LogLevel.Error);
            columns = 1;
        }

        if (rows == 0)
        {
            DebugLog.Write(LogChannel.UI, "BarTile: '" + tileType + "' requests 0 rows; 1 used.", LogLevel.Error);
            rows = 1;
        }

        TileType = tileType;
        OriginColumn = originColumn;
        OriginRow = originRow;
        Columns = columns;
        Rows = rows;
        Scheme = scheme;
        DebugLog.Write(LogChannel.UI, "BarTile: '" + tileType + "' created at column " + originColumn + ", row "
            + originRow + ", " + columns + " by " + rows + " cells, scheme " + scheme + ".", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnApplyTemplate
    //
    // Finds the frame borders and the title in the template, centers the mid and outer borders on the core line, and
    // colors the frame and title from the scheme.  When a part is missing, the frame is not drawn.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        _outer = GetTemplateChild("PART_Outer") as Border;
        _mid = GetTemplateChild("PART_Mid") as Border;
        _core = GetTemplateChild("PART_Core") as Border;
        _title = GetTemplateChild("PART_Title") as TextBlock;

        if (_outer == null || _mid == null || _core == null || _title == null)
        {
            DebugLog.Write(LogChannel.UI, "BarTile.OnApplyTemplate: '" + TileType
                + "' template is missing a frame part; frame not drawn.", LogLevel.Error);
            return;
        }

        CenterLayer(_mid, _core);
        CenterLayer(_outer, _core);
        ApplyScheme();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // CenterLayer
    //
    // Moves a frame border outward so the center of its line lies on the center of the core line, and enlarges its
    // corner radii by the same amount so its corners follow the core's.  A border draws its line inside its bounds, so a
    // wider line is moved out by half the difference in width.
    //
    // layer:  The mid or outer frame border.
    // core:   The core frame border.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static void CenterLayer(Border layer, Border core)
    {
        double offset = (layer.BorderThickness.Left - core.BorderThickness.Left) / 2.0;
        layer.Margin = new Thickness(-offset);

        CornerRadius corners = core.CornerRadius;
        layer.CornerRadius = new CornerRadius(Math.Max(0.0, corners.TopLeft + offset),
            Math.Max(0.0, corners.TopRight + offset), Math.Max(0.0, corners.BottomRight + offset),
            Math.Max(0.0, corners.BottomLeft + offset));
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnSchemeChanged
    //
    // Recolors a tile when its scheme changes.
    //
    // d:  The tile.
    // e:  The old and new scheme.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static void OnSchemeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        BarTile tile = (BarTile)d;
        DebugLog.Write(LogChannel.UI, "BarTile.OnSchemeChanged: '" + tile.TileType + "' scheme " + e.OldValue
            + " to " + e.NewValue + ".", defaultLoglevel);
        tile.ApplyScheme();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ApplyScheme
    //
    // Colors the core, mid and outer borders with the matching shades of the scheme, and the title with the mid shade.
    // Before the template is applied there is nothing to color, and the colors are set once it is.  When a shade cannot
    // be found, the colors are left as they were.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void ApplyScheme()
    {
        if (_outer == null || _mid == null || _core == null || _title == null)
        {
            DebugLog.Write(LogChannel.UI, "BarTile.ApplyScheme: '" + TileType
                + "' template not applied; colors set when it is.", defaultLoglevel);
            return;
        }

        Brush? core = FindSchemeBrush("Core");
        Brush? mid = FindSchemeBrush("Mid");
        Brush? outer = FindSchemeBrush("Outer");
        if (core == null || mid == null || outer == null)
        {
            DebugLog.Write(LogChannel.UI, "BarTile.ApplyScheme: '" + TileType + "' scheme " + Scheme
                + " is missing a shade; colors unchanged.", LogLevel.Error);
            return;
        }

        _core.BorderBrush = core;
        _mid.BorderBrush = mid;
        _outer.BorderBrush = outer;
        _title.Foreground = mid;
        DebugLog.Write(LogChannel.UI, "BarTile.ApplyScheme: '" + TileType + "' colored " + Scheme + ".",
            defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // FindSchemeBrush
    //
    // Looks up one shade of the tile's scheme in the theme.  The resource key is "Glass", the scheme name, the shade
    // name and "Brush", so every FrameScheme name needs matching brushes in the theme.
    //
    // shade:  "Core", "Mid" or "Outer".
    //
    // Returns the brush, or null when no resource has that key or the resource under that key is not a brush.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private Brush? FindSchemeBrush(string shade)
    {
        string key = "Glass" + Scheme + shade + "Brush";
        object? resource = TryFindResource(key);
        if (resource is Brush brush)
        {
            return brush;
        }

        if (resource == null)
        {
            DebugLog.Write(LogChannel.UI, "BarTile.FindSchemeBrush: '" + TileType + "' no resource has key '" + key
                + "'.", LogLevel.Error);
            return null;
        }

        DebugLog.Write(LogChannel.UI, "BarTile.FindSchemeBrush: '" + TileType + "' resource '" + key + "' is a "
            + resource.GetType().Name + ", not a brush.", LogLevel.Error);
        return null;
    }
}
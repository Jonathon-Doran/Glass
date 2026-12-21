using Glass.Core.Logging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Glass.Controls;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// NeonFrame
//
// Operations on the layered neon frame: a sharp core line with a blurred mid glow and outer glow, drawn in the three
// shades of a theme color family.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public static class NeonFrame
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // CenterLayer
    //
    // Moves a frame border outward so the center of its line lies on the center of the core line, and enlarges its
    // corner radii by the same amount so its corners follow the core's.
    //
    // layer:  The mid or outer frame border.
    // core:   The core frame border.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void CenterLayer(Border layer, Border core)
    {
        double offset = (layer.BorderThickness.Left - core.BorderThickness.Left) / 2.0;
        layer.Margin = new Thickness(-offset);

        CornerRadius corners = core.CornerRadius;
        layer.CornerRadius = new CornerRadius(Math.Max(0.0, corners.TopLeft + offset),
            Math.Max(0.0, corners.TopRight + offset), Math.Max(0.0, corners.BottomRight + offset),
            Math.Max(0.0, corners.BottomLeft + offset));

        DebugLog.Write(LogChannel.UI, "NeonFrame.CenterLayer: layer moved out by " + offset + " WPF units.",
            defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // FindSchemeBrush
    //
    // Looks up one shade of a color family in the theme.  The resource key is "Glass", the scheme name, the shade name
    // and "Brush".
    //
    // element:      The element whose resources are searched.
    // elementName:  Text that identifies the element in log messages.
    // scheme:       The color family.
    // shade:        "Core", "Mid" or "Outer".
    //
    // Returns the brush, or null when no resource has that key or the resource under that key is not a brush.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static Brush? FindSchemeBrush(FrameworkElement element, string elementName, FrameScheme scheme, string shade)
    {
        string key = "Glass" + scheme + shade + "Brush";
        object? resource = element.TryFindResource(key);
        if (resource is Brush brush)
        {
            DebugLog.Write(LogChannel.UI, "NeonFrame.FindSchemeBrush: '" + elementName + "' found '" + key + "'.",
                defaultLoglevel);
            return brush;
        }

        if (resource == null)
        {
            DebugLog.Write(LogChannel.UI, "NeonFrame.FindSchemeBrush: '" + elementName + "' no resource has key '"
                + key + "'.", LogLevel.Error);
            return null;
        }

        DebugLog.Write(LogChannel.UI, "NeonFrame.FindSchemeBrush: '" + elementName + "' resource '" + key + "' is a "
            + resource.GetType().Name + ", not a brush.", LogLevel.Error);
        return null;
    }
}
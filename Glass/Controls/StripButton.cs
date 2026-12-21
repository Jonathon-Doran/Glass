using Glass.Core.Logging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Glass.Controls;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// StripButton
//
// A button for the bar monitor's control strip that acts on touch as well as the mouse.  A touch press shows the
// button pressed, and a touch release over the button raises Click, so the action runs on release only when the
// press and the release are both on this button.  Mouse input that Windows generates from a touch is discarded, so
// one tap produces one Click whether or not that mouse input reaches the window.  Mouse input from a real mouse is
// handled as by any button.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class StripButton : Button
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    public static readonly DependencyProperty SchemeProperty = DependencyProperty.Register(nameof(Scheme),
        typeof(FrameScheme), typeof(StripButton), new FrameworkPropertyMetadata(FrameScheme.Green, OnColorChanged));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill),
        typeof(FrameScheme?), typeof(StripButton), new FrameworkPropertyMetadata(null, OnColorChanged));

    private Border? _outer = null;      // outer glow of the frame
    private Border? _mid = null;        // mid glow of the frame
    private Border? _core = null;       // core line of the frame
    private Border? _fill = null;       // colored area inside the frame

    // The share of perceived brightness carried by each color channel (Rec. 709 weights).
    private const double RedLuminanceWeight = 0.2126;
    private const double GreenLuminanceWeight = 0.7152;
    private const double BlueLuminanceWeight = 0.0722;

    // The color family of the frame and the label while the button has no fill.
    public FrameScheme Scheme
    {
        get
        {
            return (FrameScheme)GetValue(SchemeProperty);
        }
        set
        {
            SetValue(SchemeProperty, value);
        }
    }

    // The color family of the fill, which the frame also takes.  Null means the button has no fill.
    public FrameScheme? Fill
    {
        get
        {
            return (FrameScheme?)GetValue(FillProperty);
        }
        set
        {
            SetValue(FillProperty, value);
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // StripButton (static constructor)
    //
    // Makes StripButton use the StripButton style.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    static StripButton()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(StripButton),
            new FrameworkPropertyMetadata(typeof(StripButton)));
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnApplyTemplate
    //
    // Finds the frame borders and the fill in the template, centers the mid and outer borders on the core line, and
    // colors the button.  When a part is missing, the button is not colored.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        _outer = GetTemplateChild("PART_Outer") as Border;
        _mid = GetTemplateChild("PART_Mid") as Border;
        _core = GetTemplateChild("PART_Core") as Border;
        _fill = GetTemplateChild("PART_Fill") as Border;

        if (_outer == null || _mid == null || _core == null || _fill == null)
        {
            DebugLog.Write(LogChannel.UI, "StripButton.OnApplyTemplate: '" + Content
                + "' template is missing a frame or fill part; button not colored.", LogLevel.Error);
            return;
        }

        DebugLog.Write(LogChannel.UI, "StripButton.OnApplyTemplate: '" + Content
            + "' template parts found; centering the glow layers and coloring.", defaultLoglevel);
        NeonFrame.CenterLayer(_mid, _core);
        NeonFrame.CenterLayer(_outer, _core);
        ApplyColors();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnColorChanged
    //
    // Recolors a button when its scheme or its fill changes.
    //
    // d:  The button.
    // e:  The property that changed, with its old and new value.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static void OnColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        StripButton button = (StripButton) d;
        DebugLog.Write(LogChannel.UI, "StripButton.OnColorChanged: '" + button.Content + "' " + e.Property.Name
            + " " + (e.OldValue ?? "none") + " to " + (e.NewValue ?? "none") + ".", defaultLoglevel);
        button.ApplyColors();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // FindLabelBrush
    //
    // Chooses the label brush that contrasts with a background: the dark label for a bright background, the light
    // label for a dark one.
    //
    // background:  The brush the label is drawn on.
    //
    // Returns the label brush, or null when the background is not a solid color or a theme value is missing.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private Brush? FindLabelBrush(Brush background)
    {
        SolidColorBrush? solid = background as SolidColorBrush;
        if (solid == null)
        {
            DebugLog.Write(LogChannel.UI, "StripButton.FindLabelBrush: '" + Content + "' background is a "
                + background.GetType().Name + ", not a solid color; no label brush chosen.", LogLevel.Error);
            return null;
        }

        object? threshold = TryFindResource("GlassStripButtonDarkLabelLuminance");
        if (threshold is not double)
        {
            DebugLog.Write(LogChannel.UI, "StripButton.FindLabelBrush: '" + Content
                + "' theme value 'GlassStripButtonDarkLabelLuminance' is missing or not a number; no label brush chosen.",
                LogLevel.Error);
            return null;
        }

        double darkLabelLuminance = (double)threshold;
        double luminance = (RedLuminanceWeight * solid.Color.R + GreenLuminanceWeight * solid.Color.G
            + BlueLuminanceWeight * solid.Color.B) / byte.MaxValue;

        string key = "GlassTextNormalBrush";
        if (luminance >= darkLabelLuminance)
        {
            key = "GlassPanelBrush";
        }

        Brush? label = TryFindResource(key) as Brush;
        if (label == null)
        {
            DebugLog.Write(LogChannel.UI, "StripButton.FindLabelBrush: '" + Content + "' no brush has key '" + key
                + "'; no label brush chosen.", LogLevel.Error);
            return null;
        }

        DebugLog.Write(LogChannel.UI, "StripButton.FindLabelBrush: '" + Content + "' background luminance "
            + luminance.ToString("F2") + " on a 0 to 1 scale, threshold " + darkLabelLuminance.ToString("F2")
            + " on the same scale, label brush '" + key + "'.", defaultLoglevel);
        return label;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ApplyColors
    //
    // Colors the frame, the fill and the label.  The frame takes the fill's color family, or the scheme's when there is
    // no fill.  The fill shows the Core shade while the button is pressed, the Mid shade when it has a fill, and
    // nothing otherwise.  The label contrasts with the fill, or takes the Mid shade when nothing is behind it.  Before
    // the template is applied there is nothing to color.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void ApplyColors()
    {
        if (_outer == null || _mid == null || _core == null || _fill == null)
        {
            DebugLog.Write(LogChannel.UI, "StripButton.ApplyColors: '" + Content
                + "' template not applied; colors set when it is.", defaultLoglevel);
            return;
        }

        FrameScheme family = Fill ?? Scheme;
        string name = Content?.ToString() ?? string.Empty;

        Brush? core = NeonFrame.FindSchemeBrush(this, name, family, "Core");
        Brush? mid = NeonFrame.FindSchemeBrush(this, name, family, "Mid");
        Brush? outer = NeonFrame.FindSchemeBrush(this, name, family, "Outer");
        if (core == null || mid == null || outer == null)
        {
            DebugLog.Write(LogChannel.UI, "StripButton.ApplyColors: '" + Content + "' color family " + family
                + " is missing a shade; colors unchanged.", LogLevel.Error);
            return;
        }

        _core.BorderBrush = core;
        _mid.BorderBrush = mid;
        _outer.BorderBrush = outer;

        Brush? background = null;
        if (IsPressed)
        {
            background = core;
        }
        else if (Fill != null)
        {
            background = mid;
        }

        _fill.Background = background;

        if (background == null)
        {
            Foreground = mid;
            DebugLog.Write(LogChannel.UI, "StripButton.ApplyColors: '" + Content + "' colored " + family
                + ", no fill, label in the Mid shade.", defaultLoglevel);
            return;
        }

        Brush? label = FindLabelBrush(background);
        if (label == null)
        {
            DebugLog.Write(LogChannel.UI, "StripButton.ApplyColors: '" + Content + "' colored " + family
                + ", but no label brush was found; label color unchanged.", LogLevel.Error);
            return;
        }

        Foreground = label;
        DebugLog.Write(LogChannel.UI, "StripButton.ApplyColors: '" + Content + "' colored " + family + ", filled"
            + (IsPressed ? " (pressed)" : "") + ", label set to contrast.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnIsPressedChanged
    //
    // Recolors the button when it becomes pressed or stops being pressed.
    //
    // e:  The old and new pressed state.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsPressedChanged(e);
        DebugLog.Write(LogChannel.UI, "StripButton.OnIsPressedChanged: '" + Content + "' pressed is now " + IsPressed
            + "; recoloring.", defaultLoglevel);
        ApplyColors();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnTouchDown
    //
    // Starts a touch press: captures the touch to the button and shows the button pressed.  When the touch cannot be
    // captured, the press is not started.
    //
    // e:  The touch event data.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    protected override void OnTouchDown(TouchEventArgs e)
    {
        e.Handled = true;

        if (!CaptureTouch(e.TouchDevice))
        {
            DebugLog.Write(LogChannel.UI, "StripButton.OnTouchDown: '" + Content + "' could not capture touch "
                + e.TouchDevice.Id + "; press not started.", LogLevel.Warn);
            return;
        }

        IsPressed = true;
        DebugLog.Write(LogChannel.UI, "StripButton.OnTouchDown: '" + Content + "' pressed by touch "
            + e.TouchDevice.Id + ".", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnTouchUp
    //
    // Ends a touch press: releases the touch and shows the button unpressed.  When the touch is released over the
    // button, Click is raised.  A release of a touch the button did not capture is ignored.
    //
    // e:  The touch event data.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    protected override void OnTouchUp(TouchEventArgs e)
    {
        if (e.TouchDevice.Captured != this)
        {
            DebugLog.Write(LogChannel.UI, "StripButton.OnTouchUp: '" + Content + "' touch " + e.TouchDevice.Id
                + " was not captured by this button; ignored.", defaultLoglevel);
            return;
        }

        e.Handled = true;
        Point position = e.GetTouchPoint(this).Position;
        bool overButton = position.X >= 0 && position.X <= ActualWidth && position.Y >= 0 && position.Y <= ActualHeight;

        ReleaseTouchCapture(e.TouchDevice);
        IsPressed = false;

        if (!overButton)
        {
            DebugLog.Write(LogChannel.UI, "StripButton.OnTouchUp: '" + Content + "' touch " + e.TouchDevice.Id
                + " released off the button; no click.", defaultLoglevel);
            return;
        }

        DebugLog.Write(LogChannel.UI, "StripButton.OnTouchUp: '" + Content + "' touch " + e.TouchDevice.Id
            + " released on the button; raising Click.", defaultLoglevel);
        OnClick();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnLostTouchCapture
    //
    // Shows the button unpressed when it loses a touch it had captured, including a touch lost without a release.
    //
    // e:  The touch event data.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    protected override void OnLostTouchCapture(TouchEventArgs e)
    {
        IsPressed = false;
        DebugLog.Write(LogChannel.UI, "StripButton.OnLostTouchCapture: '" + Content + "' lost touch "
            + e.TouchDevice.Id + ".", defaultLoglevel);
        base.OnLostTouchCapture(e);
    }
}

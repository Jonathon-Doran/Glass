using Glass.Core.Logging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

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

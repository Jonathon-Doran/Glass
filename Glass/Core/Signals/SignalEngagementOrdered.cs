using Glass.World;

namespace Glass.Core.Signals;

///////////////////////////////////////////////////////////////////////////////////////////////
// SignalEngagementOrdered
//
// Raised when characters are ordered to engage or to disengage.
//
// Published on the thread that received the order.  Subscribers that need a specific thread
// (UI, for example) marshal in their handler.
//
// Carries whether the order is to engage (true) or to disengage (false).
///////////////////////////////////////////////////////////////////////////////////////////////
public class SignalEngagementOrdered
{
    public bool Engage
    {
        get;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // SignalEngagementOrdered (constructor)
    //
    // engage:      True for an order to engage, false for an order to disengage.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public SignalEngagementOrdered(bool engage)
    {
        Engage = engage;
    }
}
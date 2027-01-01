using Glass.Agents;

namespace Glass.Core.Signals;

///////////////////////////////////////////////////////////////////////////////////////////////
// SignalAgentOrdered
//
// Raised when an agent order is turned on, turned off, or given once.
//
// Published on the thread that received the order.  Subscribers that need a specific thread
// (UI, for example) marshal in their handler.
//
// Carries the order, and what is being done with it.
///////////////////////////////////////////////////////////////////////////////////////////////
public class SignalAgentOrdered
{
    public AgentOrder Order
    {
        get;
    }

    public AgentOrderAction Action
    {
        get;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // SignalAgentOrdered (constructor)
    //
    // order:   The order that was given.
    // action:  Whether the order was turned on, turned off, or given once.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public SignalAgentOrdered(AgentOrder order, AgentOrderAction action)
    {
        Order = order;
        Action = action;
    }
}
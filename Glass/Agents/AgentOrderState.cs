using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Signals;

namespace Glass.Agents;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// AgentOrderState
//
// Holds whether each agent order is on or off.  Every order is off until it is turned on.  The state is guarded by
// one lock, so any thread may read or change it.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class AgentOrderState
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private static readonly AgentOrderState _instance = new AgentOrderState();

    private readonly object _lock = new object();
    private readonly HashSet<AgentOrder> _ordersOn = new HashSet<AgentOrder>();    // guarded by _lock

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Instance
    //
    // Singleton accessor.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static AgentOrderState Instance
    {
        get
        {
            return _instance;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // AgentOrderState (constructor)
    //
    // Private constructor.  Every order starts off.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private AgentOrderState()
    {
        DebugLog.Write(LogChannel.General, "AgentOrderState: created, every order is off.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // IsOn
    //
    // Reads the state of one order.
    //
    // order:  The order to read.
    //
    // Returns true when the order is on, false when it is off.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool IsOn(AgentOrder order)
    {
        lock (_lock)
        {
            return _ordersOn.Contains(order);
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Give
    //
    // Turns one order on or off, or gives it once, and publishes SignalAgentOrdered.  An order that is already in the
    // requested state is left alone and nothing is published.  An order given once is always published, and its state
    // is not changed.
    //
    // order:   The order to give.
    // action:  Whether to turn the order on, turn it off, or give it once.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Give(AgentOrder order, AgentOrderAction action)
    {
        bool publish = false;

        switch (action)
        {
            case AgentOrderAction.On:
                {
                    lock (_lock)
                    {
                        publish = _ordersOn.Add(order);
                    }
                    break;
                }
            case AgentOrderAction.Off:
                {
                    lock (_lock)
                    {
                        publish = _ordersOn.Remove(order);
                    }
                    break;
                }
            case AgentOrderAction.Once:
                {
                    publish = true;
                    break;
                }
            default:
                {
                    DebugLog.Write(LogChannel.General, "AgentOrderState.Give: " + order + " given with unknown action "
                        + (uint)action + ", ignored.", LogLevel.Error);
                    return;
                }
        }

        if (!publish)
        {
            DebugLog.Write(LogChannel.General, "AgentOrderState.Give: " + order + " is already " + action
                + ", nothing published.", defaultLoglevel);
            return;
        }

        DebugLog.Write(LogChannel.General, "AgentOrderState.Give: " + order + " given, action " + action + ".",
            defaultLoglevel);

        if (action == AgentOrderAction.On)
        {
            DebugLog.Write(LogChannel.Console, order + " activated.", LogLevel.Info);
        }
        else if (action == AgentOrderAction.Off)
        {
            DebugLog.Write(LogChannel.Console, order + " deactivated.", LogLevel.Info);
        }

        GlassContext.SignalBus.Publish(new SignalAgentOrdered(order, action));
    }
}

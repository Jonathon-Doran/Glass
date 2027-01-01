using Glass.Core.Logging;

namespace Glass.Agents;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// AgentOrder
//
// The orders that change what the agents do.  The name of a value is the text used for the order in a command step.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public enum AgentOrder : uint
{
    Engage = 0,             // on: attack the current targets, off: stop attacking
    TankAbilities = 1       // on: the tanks' abilities are used for them, off: they are left to the player
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// AgentOrderAction
//
// What is being done with an agent order.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public enum AgentOrderAction : uint
{
    Off = 0,                // the order stops being in effect
    On = 1,                 // the order is in effect until it is turned off
    Once = 2                // the order is carried out one time, and is never on
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// AgentOrderExtensions
//
// Which agent orders are carried out one time.  Every order not listed here is turned on and off.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public static class AgentOrderExtensions
{
    private static readonly HashSet<AgentOrder> OneShotOrders = new HashSet<AgentOrder>();

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // IsOneShot
    //
    // Tells whether an order is carried out one time, instead of being turned on and off.
    //
    // order:  The order to check.
    //
    // Returns true when the order is carried out one time, false when it is turned on and off.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static bool IsOneShot(this AgentOrder order)
    {
        bool oneShot = OneShotOrders.Contains(order);
        DebugLog.Write(LogChannel.General, "AgentOrderExtensions.IsOneShot: " + order + " is "
            + (oneShot ? "carried out one time" : "turned on and off") + ".", LogLevel.Trace);
        return oneShot;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TryParse
    //
    // Finds the agent order with the given name.
    //
    // name:   The name of the order, compared without regard to letter case.
    // order:  Receives the order.  It has no meaning when no order has the name.
    //
    // Returns true when an order has the name, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static bool TryParse(string name, out AgentOrder order)
    {
        if (Enum.TryParse<AgentOrder>(name, true, out order) && Enum.IsDefined<AgentOrder>(order))
        {
            return true;
        }

        DebugLog.Write(LogChannel.General, "AgentOrderExtensions.TryParse: '" + name + "' is not an agent order.",
            LogLevel.Error);
        return false;
    }
}

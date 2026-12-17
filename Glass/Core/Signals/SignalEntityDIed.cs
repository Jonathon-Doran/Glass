using Glass.World;

namespace Glass.Core.Signals;

///////////////////////////////////////////////////////////////////////////////////////////////
// SignalEntityDied
//
// Raised once when an entity dies.  Repeated reports of the same death are not raised again.
//
// Published on the thread that decoded the death.  Subscribers that need a specific thread
// (UI, for example) marshal in their handler.
//
// Carries the EntityId of the entity that died, the EntityId of its killer (None when the
// killer has no entity), and the time of the death.
///////////////////////////////////////////////////////////////////////////////////////////////
public class SignalEntityDied
{
    public EntityId EntityId
    {
        get;
    }
    public EntityId Killer
    {
        get;
    }
    public DateTime Time
    {
        get;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // SignalEntityDied (constructor)
    //
    // entityId:  The entity that died.
    // killer:    The entity that killed it, or None when the killer has no entity.
    // time:      The time of the packet that carried the death.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public SignalEntityDied(EntityId entityId, EntityId killer, DateTime time)
    {
        EntityId = entityId;
        Killer = killer;
        Time = time;
    }
}

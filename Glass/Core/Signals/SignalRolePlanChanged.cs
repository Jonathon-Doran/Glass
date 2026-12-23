using Glass.Agents.Roles;
using Glass.Core.Logging;
using Glass.World;

namespace Glass.Core.Signals;

///////////////////////////////////////////////////////////////////////////////////////////////
// SignalRolePlanChanged
//
// Raised by a RolePlan when its assignments, the characters Glass sends no input to, or the
// characters marked do not touch change.  Published on the thread that made the change.
///////////////////////////////////////////////////////////////////////////////////////////////
public class SignalRolePlanChanged
{
    public RolePlan Plan { get; }                   // the plan that changed

    ///////////////////////////////////////////////////////////////////////////////////////////
    // SignalRolePlanChanged (constructor)
    //
    // plan:  The plan that changed.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public SignalRolePlanChanged(RolePlan plan)
    {
        Plan = plan;
    }
}
using Glass.Core.Logging;
using Glass.World;

namespace Glass.Agents.Roles;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// RolePlanDirectory
//
// Answers which RolePlan a character belongs to.  Every character belongs to the same plan, which is created with the
// directory.  Singleton.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class RolePlanDirectory
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private static readonly RolePlanDirectory _instance = new RolePlanDirectory();

    // The plan every character belongs to.
    private readonly RolePlan _sharedPlan;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Instance
    //
    // The single directory.  It is created when the class is first used.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static RolePlanDirectory Instance
    {
        get
        {
            return _instance;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RolePlanDirectory (constructor)
    //
    // Private constructor.  Creates the plan every character belongs to.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private RolePlanDirectory()
    {
        _sharedPlan = new RolePlan();
        DebugLog.Write(LogChannel.General, "RolePlanDirectory: singleton instance created with one plan.",
            defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetCharacterPlan
    //
    // Finds the plan one character belongs to.
    //
    // character:  The character to find the plan for.
    // Returns:    The character's plan.  Every character gets the same plan.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public RolePlan GetCharacterPlan(EntityId character)
    {
        DebugLog.Write(LogChannel.General, "RolePlanDirectory.GetCharacterPlan: character " + character + ": the shared plan.",
            defaultLoglevel);

        return _sharedPlan;
    }


    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetAllPlans
    //
    // Lists every plan the directory holds.
    //
    // Returns a new list holding the plans.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public List<RolePlan> GetAllPlans()
    {
        List<RolePlan> plans = new List<RolePlan>();
        plans.Add(_sharedPlan);

        DebugLog.Write(LogChannel.General, "RolePlanDirectory.GetAllPlans: " + plans.Count + " plan(s).",
            defaultLoglevel);

        return plans;
    }
}
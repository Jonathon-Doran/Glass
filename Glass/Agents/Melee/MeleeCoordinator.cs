using Glass.Agents.Roles;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Signals;
using Glass.Data.Models;
using Glass.Data.Repositories;
using Glass.World;

namespace Glass.Agents.Melee;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// MeleeAssignment
//
// One melee character under the melee coordinator's control: the target it was last positioned against, the distance
// and angle drawn for that target, and whether a move is running.  Guarded by the coordinator's lock.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class MeleeAssignment
{
    public Character Character { get; }
    public EntityId PositionedTarget { get; set; } = EntityId.None;
    public float StoppingDistance { get; set; } = 0.0f;     // game units from the target
    public float Angle { get; set; } = 0.0f;                // degrees from straight behind the target; used for Rogues only
    public bool MoveRunning { get; set; } = false;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MeleeAssignment (constructor)
    //
    // character:  The melee character under control.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public MeleeAssignment(Character character)
    {
        Character = character;
    }
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// MeleeCoordinator
//
// Positions the melee characters while they are engaged.  Each melee character gets a stopping distance, and a Rogue
// also gets an angle behind its target, drawn again whenever its target changes.  While engaged, every character is
// checked once a second and moved again when it is out of position.  The assignments are guarded by one lock.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class MeleeCoordinator
{
    private const LogLevel defaultLoglevel = LogLevel.Info;

    private const float MinimumStoppingDistance = 6.0f;      // game units; lowest stopping distance drawn
    private const float MaximumStoppingDistance = 12.0f;     // game units; highest stopping distance drawn
    private const float MaximumBehindAngle = 45.0f;          // degrees either side of straight behind that a Rogue's angle is drawn from
    private const float NearestMeleeDistance = 4.0f;         // game units; closer than this, a character is moved again
    private const float FarthestMeleeDistance = 15.0f;       // game units; farther than this, a character is moved again
    private const float BehindLimitDegrees = 80.0f;          // degrees from straight behind beyond which a Rogue is moved again
    private const uint RecheckMilliseconds = 1000;           // time between checks of every character while engaged

    private const string AttackOnCommandName = "AttackOn";   // command whose key step presses the attack on hot button
    private const string AttackOffCommandName = "AttackOff"; // command whose key step presses the attack off hot button

    private static MeleeCoordinator? _instance = null;

    private readonly object _lock = new object();
    private readonly Dictionary<EntityId, MeleeAssignment> _assignments = new Dictionary<EntityId, MeleeAssignment>();
    private readonly Random _random = new Random();
    private bool _engaged = false;                           // guarded by _lock
    private Thread? _recheckThread = null;                   // guarded by _lock
    private string _attackOnKey = string.Empty;              // Inner Space key name; empty when not loaded.  Guarded by _lock
    private string _attackOffKey = string.Empty;             // Inner Space key name; empty when not loaded.  Guarded by _lock

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Instance
    //
    // Lazy singleton accessor.  The instance is created on first access, not engaged and with no assignments.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static MeleeCoordinator Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new MeleeCoordinator();
                DebugLog.Write(LogChannel.General, "MeleeCoordinator.Instance: instance created.", defaultLoglevel);
            }

            return _instance;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MeleeCoordinator (constructor)
    //
    // Private constructor.  Subscribes to agent orders.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private MeleeCoordinator()
    {
        GlassContext.SignalBus.Subscribe<SignalAgentOrdered>(OnAgentOrdered);
        DebugLog.Write(LogChannel.General, "MeleeCoordinator: subscribed to agent orders.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ChooseRandomPlacement
    //
    // Choosed a stopping distance for a melee character, and for a Rogue an angle from straight behind its target.  Uses
    // the coordinator's Random, so this method must not be called from more than one thread at a time.
    //
    // character:         The melee character.
    // stoppingDistance:  Receives the stopping distance, in game units.
    // angle:             Receives the angle from straight behind the target, in degrees; 0 for a class other than Rogue.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void ChooseRandomPlacement(Character character, out float stoppingDistance, out float angle)
    {
        stoppingDistance = MinimumStoppingDistance
            + ((float)_random.NextDouble() * (MaximumStoppingDistance - MinimumStoppingDistance));
        angle = 0.0f;

        if (character.Class == EQClass.Rogue)
        {
            angle = ((float)_random.NextDouble() * 2.0f * MaximumBehindAngle) - MaximumBehindAngle;
            DebugLog.Write(LogChannel.General, "MeleeCoordinator.ChooseRandomPlacement: " + character.Name + " (Rogue) drew "
                + stoppingDistance.ToString("F1") + " game units at " + angle.ToString("F1")
                + " degrees from straight behind.", defaultLoglevel);
            return;
        }

        DebugLog.Write(LogChannel.General, "MeleeCoordinator.ChooseRandomPlacement: " + character.Name + " drew "
            + stoppingDistance.ToString("F1") + " game units.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // StartMove
    //
    // Starts a worker thread that moves a melee character into position against its target: a Rogue to a point behind
    // the target, any other class to within its stopping distance.  The assignment's MoveRunning is cleared when the
    // move ends.
    //
    // assignment:        The character's assignment.  Its MoveRunning must already be set.
    // stoppingDistance:  The distance from the target, in game units.
    // angle:             The angle from straight behind the target, in degrees; used for a Rogue only.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void StartMove(MeleeAssignment assignment, float stoppingDistance, float angle)
    {
        Character character = assignment.Character;
        bool rogue = (character.Class == EQClass.Rogue);

        Thread moveThread = new Thread(() =>
        {
            bool placed = false;
            try
            {
                if (rogue)
                {
                    placed = Positioner.MoveBehind(character, stoppingDistance, angle);
                }
                else
                {
                    placed = Positioner.ApproachTarget(character, stoppingDistance);
                }
            }
            finally
            {
                lock (_lock)
                {
                    assignment.MoveRunning = false;
                }
            }

            DebugLog.Write(LogChannel.General, "MeleeCoordinator.StartMove: move by " + character.Name
                + " ended, in position " + placed + ".", defaultLoglevel);
        });
        moveThread.IsBackground = true;
        moveThread.Name = "MeleeMove " + character.Name;

        if (rogue)
        {
            DebugLog.Write(LogChannel.General, "MeleeCoordinator.StartMove: moving " + character.Name + " to "
                + stoppingDistance.ToString("F1") + " game units behind its target at " + angle.ToString("F1")
                + " degrees.", defaultLoglevel);
        }
        else
        {
            DebugLog.Write(LogChannel.General, "MeleeCoordinator.StartMove: moving " + character.Name
                + " to within " + stoppingDistance.ToString("F1") + " game units of its target.", defaultLoglevel);
        }

        moveThread.Start();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // CheckCharacterPosition
    //
    // Decides whether a melee character needs a move and starts one when it does.  A character is left alone while a
    // move is running, while its client has focus, and while it has no live target.  When its target has changed, a
    // new placement is chosen and the character is moved.  Otherwise it is moved when it is closer to its target than
    // the nearest melee distance or farther than the farthest, or when it is a Rogue more than the behind limit from
    // straight behind its target.  Uses the coordinator's Random,
    // so this method must not be called from more than one thread at a time.
    //
    // assignment:  The character's assignment.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void CheckCharacterPosition(MeleeAssignment assignment)
    {
        Character character = assignment.Character;
        bool moveRunning;
        EntityId positionedTarget;
        float stoppingDistance;
        float angle;

        lock (_lock)
        {
            moveRunning = assignment.MoveRunning;
            positionedTarget = assignment.PositionedTarget;
            stoppingDistance = assignment.StoppingDistance;
            angle = assignment.Angle;
        }

        if (moveRunning)
        {
            return;
        }

        string sessionName = "is" + character.AccountId;
        if (sessionName == GlassContext.FocusTracker.ActiveSession)
        {
            return;
        }

        EntityId targetId = character.TargetId;
        if (targetId.Exists == false)
        {
            return;
        }

        Entity? target = EntityRepository.Instance.Lookup(targetId);
        if (target == null)
        {
            DebugLog.Write(LogChannel.General, "MeleeCoordinator.CheckCharacterPosition: the target of " + character.Name
                + " is not a known entity; not moving.", defaultLoglevel);
            return;
        }

        if (target.DeathReported)
        {
            return;
        }

        if (targetId != positionedTarget)
        {
            float newStoppingDistance;
            float newAngle;
            ChooseRandomPlacement(character, out newStoppingDistance, out newAngle);

            lock (_lock)
            {
                assignment.PositionedTarget = targetId;
                assignment.StoppingDistance = newStoppingDistance;
                assignment.Angle = newAngle;
                assignment.MoveRunning = true;
            }

            DebugLog.Write(LogChannel.General, "MeleeCoordinator.CheckCharacterPosition: " + character.Name
                + " has a new target, " + target.Name + "; moving.", defaultLoglevel);
            StartMove(assignment, newStoppingDistance, newAngle);
            return;
        }

        Position? characterPosition = character.CurrentPosition;
        Position? targetPosition = target.CurrentPosition;
        if ((characterPosition == null) || (targetPosition == null))
        {
            DebugLog.Write(LogChannel.General, "MeleeCoordinator.CheckCharacterPosition: no position stored for "
                + character.Name + " or " + target.Name + "; not checked.", defaultLoglevel);
            return;
        }

        float offsetX = characterPosition.X - targetPosition.X;
        float offsetY = characterPosition.Y - targetPosition.Y;
        float distance = MathF.Sqrt((offsetX * offsetX) + (offsetY * offsetY));

        string reason = string.Empty;
        if (distance < NearestMeleeDistance)
        {
            reason = "is " + distance.ToString("F1") + " game units from " + target.Name + ", too close (nearest is "
                + NearestMeleeDistance.ToString("F1") + " game units)";
        }
        else if (distance > FarthestMeleeDistance)
        {
            reason = "is " + distance.ToString("F1") + " game units from " + target.Name + ", too far (farthest is "
                + FarthestMeleeDistance.ToString("F1") + " game units)";
        }
        else if ((character.Class == EQClass.Rogue) && target.Heading.HasValue)
        {
            float bearingFromTarget = MathF.Atan2(offsetX, offsetY) * 180.0f / MathF.PI;
            float offBehind = bearingFromTarget - (target.Heading.Value + 180.0f);
            while (offBehind > 180.0f)
            {
                offBehind = offBehind - 360.0f;
            }
            while (offBehind < -180.0f)
            {
                offBehind = offBehind + 360.0f;
            }

            if (MathF.Abs(offBehind) > BehindLimitDegrees)
            {
                reason = "is " + MathF.Abs(offBehind).ToString("F1") + " degrees from straight behind " + target.Name;
            }
        }

        if (reason.Length == 0)
        {
            return;
        }

        lock (_lock)
        {
            assignment.MoveRunning = true;
        }

        DebugLog.Write(LogChannel.General, "MeleeCoordinator.CheckCharacterPosition: " + character.Name + " " + reason
            + "; moving.", defaultLoglevel);
        StartMove(assignment, stoppingDistance, angle);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RefreshAssignments
    //
    // Makes the assignments match the characters the role plans give the melee DPS role: a character newly given the
    // role gets an assignment, and the assignment of a character that no longer has it is removed.  Then copies the
    // current assignments out.
    //
    // assignments:  Receives the current assignments; cleared first.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void RefreshAssignments(List<MeleeAssignment> assignments)
    {
        assignments.Clear();

        Dictionary<EntityId, Character> melee = new Dictionary<EntityId, Character>();
        foreach (RolePlan plan in RolePlanDirectory.Instance.GetAllPlans())
        {
            foreach (EntityId entityId in plan.GetAssigned(CharacterRole.MeleeDps))
            {
                Character? character = EntityRepository.Instance.Lookup(entityId) as Character;
                if (character == null)
                {
                    DebugLog.Write(LogChannel.General, "MeleeCoordinator.RefreshAssignments: melee DPS entity "
                        + entityId + " is not a known character; skipped.", defaultLoglevel);
                    continue;
                }

                melee[entityId] = character;
            }
        }

        List<Character> added = new List<Character>();
        List<MeleeAssignment> removed = new List<MeleeAssignment>();

        lock (_lock)
        {
            foreach (KeyValuePair<EntityId, Character> pair in melee)
            {
                if (_assignments.ContainsKey(pair.Key) == false)
                {
                    _assignments[pair.Key] = new MeleeAssignment(pair.Value);
                    added.Add(pair.Value);
                }
            }

            foreach (KeyValuePair<EntityId, MeleeAssignment> pair in _assignments)
            {
                if (melee.ContainsKey(pair.Key) == false)
                {
                    removed.Add(pair.Value);
                }
            }

            foreach (MeleeAssignment assignment in removed)
            {
                _assignments.Remove(assignment.Character.EntityId);
            }

            assignments.AddRange(_assignments.Values);
        }

        foreach (Character character in added)
        {
            DebugLog.Write(LogChannel.General, "MeleeCoordinator.RefreshAssignments: " + character.Name
                + " has the melee DPS role; now under control.", defaultLoglevel);
        }

        foreach (MeleeAssignment assignment in removed)
        {
            DebugLog.Write(LogChannel.General, "MeleeCoordinator.RefreshAssignments: " + assignment.Character.Name
                + " no longer has the melee DPS role; released.", defaultLoglevel);
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RecheckLoop
    //
    // Body of the recheck thread.  While engaged, refreshes the assignments and checks every character's position once each
    // recheck interval.  Ends when the coordinator is no longer engaged, clearing the thread reference in the same lock
    // that reads the engaged flag.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void RecheckLoop()
    {
        List<MeleeAssignment> assignments = new List<MeleeAssignment>();
        DebugLog.Write(LogChannel.General, "MeleeCoordinator.RecheckLoop: started, checking every "
            + RecheckMilliseconds + " ms.", defaultLoglevel);

        while (true)
        {
            lock (_lock)
            {
                if (_engaged == false)
                {
                    _recheckThread = null;
                    break;
                }
            }

            try
            {
                RefreshAssignments(assignments);
                foreach (MeleeAssignment assignment in assignments)
                {
                    CheckCharacterPosition(assignment);
                }
            }
            catch (Exception ex)
            {
                DebugLog.Write(LogChannel.General, "MeleeCoordinator.RecheckLoop: a pass failed: " + ex.Message
                    + "; continuing.", LogLevel.Error);
            }

            Thread.Sleep((int)RecheckMilliseconds);
        }

        DebugLog.Write(LogChannel.General, "MeleeCoordinator.RecheckLoop: ended, no longer engaged.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ResolveCommandKey
    //
    // Finds the key a command presses: the value of its first key step, resolved through the key aliases.  A value with
    // no alias entry is used as the key name.
    //
    // commandName:  The name of the command, among the commands loaded for the profile.
    //
    // Returns:  The Inner Space key name, or an empty string when the command is not loaded or has no key step.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private string ResolveCommandKey(string commandName)
    {
        Command? command = GlassContext.KeyboardManager.GetCommandByName(commandName);
        if (command == null)
        {
            DebugLog.Write(LogChannel.General, "MeleeCoordinator.ResolveCommandKey: no command named '" + commandName
                + "' is loaded; that key will not be pressed.", LogLevel.Warn);
            return string.Empty;
        }

        CommandStep? keyStep = null;
        if (command.Steps != null)
        {
            foreach (CommandStep step in command.Steps.OrderBy(s => s.Sequence))
            {
                if (step.Type == "key")
                {
                    keyStep = step;
                    break;
                }
            }
        }

        if (keyStep == null)
        {
            DebugLog.Write(LogChannel.General, "MeleeCoordinator.ResolveCommandKey: command '" + commandName
                + "' has no key step; that key will not be pressed.", LogLevel.Warn);
            return string.Empty;
        }

        string? resolved = new KeyAliasGateway().Resolve(keyStep.Value);
        if (resolved == null)
        {
            DebugLog.Write(LogChannel.General, "MeleeCoordinator.ResolveCommandKey: '" + keyStep.Value
                + "' in command '" + commandName + "' has no alias entry; used as the key name.", defaultLoglevel);
            return keyStep.Value;
        }

        DebugLog.Write(LogChannel.General, "MeleeCoordinator.ResolveCommandKey: command '" + commandName
            + "' presses '" + resolved + "' (alias '" + keyStep.Value + "').", defaultLoglevel);
        return resolved;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // LoadAttackKeys
    //
    // Finds the keys pressed by the attack on and attack off commands among the commands loaded for the profile, and
    // keeps them.  A key that is not found is kept as empty, and that key is not pressed.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void LoadAttackKeys()
    {
        string attackOnKey = ResolveCommandKey(AttackOnCommandName);
        string attackOffKey = ResolveCommandKey(AttackOffCommandName);

        lock (_lock)
        {
            _attackOnKey = attackOnKey;
            _attackOffKey = attackOffKey;
        }

        DebugLog.Write(LogChannel.General, "MeleeCoordinator.LoadAttackKeys: attack on key '" + attackOnKey
            + "', attack off key '" + attackOffKey + "'.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnAgentOrdered
    //
    // Handles an agent order.  Only the Engage order is acted on, and only when it is turned on or off.
    //
    // signal:  The order, and what is being done with it.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnAgentOrdered(SignalAgentOrdered signal)
    {
        if (signal.Order != AgentOrder.Engage)
        {
            DebugLog.Write(LogChannel.General, "MeleeCoordinator.OnAgentOrdered: " + signal.Order
                + " is not an order to engage, ignored.", LogLevel.Trace);
            return;
        }

        switch (signal.Action)
        {
            case AgentOrderAction.On:
                {
                    DebugLog.Write(LogChannel.General, "MeleeCoordinator.OnAgentOrdered: ordered to engage.",
                        defaultLoglevel);
                    SetEngaged(true);
                    break;
                }
            case AgentOrderAction.Off:
                {
                    DebugLog.Write(LogChannel.General, "MeleeCoordinator.OnAgentOrdered: ordered to disengage.",
                        defaultLoglevel);
                    SetEngaged(false);
                    break;
                }
            default:
                {
                    DebugLog.Write(LogChannel.General, "MeleeCoordinator.OnAgentOrdered: Engage given with action "
                        + signal.Action + ", ignored.", LogLevel.Warn);
                    break;
                }
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetEngaged
    //
    // Engages or disengages the melee characters.  To engage, the coordinator becomes engaged, the recheck thread is
    // started when none is running, and every melee character is told to attack.  To disengage, the coordinator stops
    // being engaged, every character under control is told to stop attacking, and the assignments are cleared.
    //
    // engage:  True to engage, false to disengage.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void SetEngaged(bool engage)
    {
        List<MeleeAssignment> assignments = new List<MeleeAssignment>();

        if (engage)
        {
            Thread? threadToStart = null;
            lock (_lock)
            {
                _engaged = true;
                if (_recheckThread == null)
                {
                    _recheckThread = new Thread(RecheckLoop);
                    _recheckThread.IsBackground = true;
                    _recheckThread.Name = "MeleeRecheck";
                    threadToStart = _recheckThread;
                }
            }

            RefreshAssignments(assignments);
            DebugLog.Write(LogChannel.General, "MeleeCoordinator.OnEngagementOrdered: engaging "
                + assignments.Count + " melee characters.", defaultLoglevel);
            DebugLog.Write(LogChannel.Console, "Engaging "
                + assignments.Count + " melee characters.", LogLevel.Info);

            foreach (MeleeAssignment assignment in assignments)
            {
                PressAttackKey(assignment.Character, true);
            }

            if (threadToStart != null)
            {
                threadToStart.Start();
            }

            return;
        }

        lock (_lock)
        {
            _engaged = false;
            assignments.AddRange(_assignments.Values);
            _assignments.Clear();
        }

        DebugLog.Write(LogChannel.General, "MeleeCoordinator.OnEngagementOrdered: disengaging "
            + assignments.Count + " melee characters.", defaultLoglevel);
        DebugLog.Write(LogChannel.Console, "Disengaging "
            + assignments.Count + " melee characters.", LogLevel.Info);

        foreach (MeleeAssignment assignment in assignments)
        {
            PressAttackKey(assignment.Character, false);
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // PressAttackKey
    //
    // Presses the attack on or attack off key in one character's client.  Nothing is pressed when that key was not
    // loaded, or when the character's client has focus.
    //
    // character:  The melee character.
    // attack:     True to press the attack on key, false to press the attack off key.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void PressAttackKey(Character character, bool attack)
    {
        string keyName;
        lock (_lock)
        {
            if (attack)
            {
                keyName = _attackOnKey;
            }
            else
            {
                keyName = _attackOffKey;
            }
        }

        string state = attack ? "attack on" : "attack off";
        if (keyName.Length == 0)
        {
            DebugLog.Write(LogChannel.General, "MeleeCoordinator.PressAttackKey: no " + state + " key loaded; "
                + character.Name + " not told.", defaultLoglevel);
            return;
        }

        string sessionName = "is" + character.AccountId;
        if (sessionName == GlassContext.FocusTracker.ActiveSession)
        {
            DebugLog.Write(LogChannel.General, "MeleeCoordinator.PressAttackKey: " + character.Name
                + "'s client has focus; " + state + " not pressed.", defaultLoglevel);
            return;
        }

        SessionKeyboard.Press(sessionName, keyName);
        DebugLog.Write(LogChannel.General, "MeleeCoordinator.PressAttackKey: pressed " + state + " ('" + keyName
            + "') for " + character.Name + ".", defaultLoglevel);
    }

}
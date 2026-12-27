using Glass.Core;
using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Data.Repositories;
using Glass.World;

namespace Glass.Agents.Melee;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// Positioner
//
// Works out how long a turn key must be held to turn a character by a number of degrees.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public static class Positioner
{
    // Note on wait time:  This was measured to minimize the chance of a missed update causing an incorrect heading calculation.

    private const LogLevel defaultLoglevel = LogLevel.Info;
    private const uint HeadingWaitMilliseconds = 1500;     // wait after a turn key is released before the heading is read
    private const uint PositionWaitMilliseconds = 1500;    // wait after the run key is released before the position is read
    private const float DefaultRunSpeed = 51.8f;           // units per second assumed for a character with no measured run speed; the fastest speed measured, so a first move stops short

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TurnSample
    //
    // One measured result of holding a turn key: the length of the hold and the mean number of degrees the
    // character turned.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private struct TurnSample
    {
        public uint HoldMilliseconds;   // how long the turn key was held
        public float Degrees;           // mean degrees turned for that hold
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MeasuredTurns
    //
    // Mean degrees turned for each key hold length, measured over five runs on 2026-12-24.  Ordered from the
    // shortest hold to the longest.  Glass will interpolate/extrapolate from these values as needed.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static readonly TurnSample[] MeasuredTurns =
    {
        new TurnSample { HoldMilliseconds = 50, Degrees = 0.7f },
        new TurnSample { HoldMilliseconds = 100, Degrees = 3.3f },
        new TurnSample { HoldMilliseconds = 150, Degrees = 5.9f },
        new TurnSample { HoldMilliseconds = 200, Degrees = 8.3f },
        new TurnSample { HoldMilliseconds = 250, Degrees = 14.0f },
        new TurnSample { HoldMilliseconds = 300, Degrees = 17.4f },
        new TurnSample { HoldMilliseconds = 400, Degrees = 29.8f },
        new TurnSample { HoldMilliseconds = 500, Degrees = 46.8f },
        new TurnSample { HoldMilliseconds = 750, Degrees = 88.5f },
        new TurnSample { HoldMilliseconds = 1000, Degrees = 127.7f }
    };

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // HoldForTurn
    //
    // Returns how long a turn key must be held to turn a character by a number of degrees, from the measured
    // turns.  A turn no larger than the first measured row uses that row's hold, a turn between two rows is
    // interpolated between them, and a turn larger than the last row adds time at the full turn rate.
    //
    // degrees:  The size of the turn, in degrees.  Never negative.
    //
    // Returns:  The hold length in milliseconds.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static uint HoldForTurn(float degrees)
    {
        const float FullRateDegreesPerSecond = 168.7f;      // measured turn rate once a turn is at full speed

        TurnSample first = MeasuredTurns[0];
        if (degrees <= first.Degrees)
        {
            DebugLog.Write(LogChannel.General, "Positioner.HoldForTurn: " + degrees.ToString("F1")
                + " degrees is no larger than the first measured row, hold " + first.HoldMilliseconds + " ms.",
                defaultLoglevel);
            return first.HoldMilliseconds;
        }

        for (uint index = 1; index < MeasuredTurns.Length; index++)
        {
            TurnSample lower = MeasuredTurns[index - 1];
            TurnSample upper = MeasuredTurns[index];
            if (degrees <= upper.Degrees)
            {
                float fraction = (degrees - lower.Degrees) / (upper.Degrees - lower.Degrees);
                float holdBetween = lower.HoldMilliseconds
                    + (fraction * (upper.HoldMilliseconds - lower.HoldMilliseconds));
                uint interpolatedHold = (uint)Math.Round(holdBetween);
                DebugLog.Write(LogChannel.General, "Positioner.HoldForTurn: " + degrees.ToString("F1")
                    + " degrees lies between the " + lower.HoldMilliseconds + " ms and " + upper.HoldMilliseconds
                    + " ms rows, hold " + interpolatedHold + " ms.", defaultLoglevel);
                return interpolatedHold;
            }
        }

        TurnSample last = MeasuredTurns[MeasuredTurns.Length - 1];
        float extraMilliseconds = ((degrees - last.Degrees) / FullRateDegreesPerSecond) * 1000.0f;
        uint extendedHold = (uint)Math.Round(last.HoldMilliseconds + extraMilliseconds);
        DebugLog.Write(LogChannel.General, "Positioner.HoldForTurn: " + degrees.ToString("F1")
            + " degrees is beyond the last measured row, hold " + extendedHold + " ms.", defaultLoglevel);
        return extendedHold;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetTargetPosition
    //
    // Finds the position of a character's target.
    //
    // character:   The character whose target is wanted.
    // targetName:  Receives the name of the target.
    // targetX:     Receives the x coordinate of the target.
    // targetY:     Receives the y coordinate of the target.
    //
    // Returns:  True when the position was found.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static bool TryGetTargetPosition(Character character, out string targetName, out float targetX,
        out float targetY)
    {
        targetName = string.Empty;
        targetX = 0.0f;
        targetY = 0.0f;

        if (character.TargetId.Exists == false)
        {
            DebugLog.Write(LogChannel.General, "Positioner.TryGetTargetPosition: " + character.Name
                + " has no target.", defaultLoglevel);
            return false;
        }

        Entity? target = EntityRepository.Instance.Lookup(character.TargetId);
        if (target == null)
        {
            DebugLog.Write(LogChannel.General, "Positioner.TryGetTargetPosition: The target of " + character.Name
                + " is not a known entity.", defaultLoglevel);
            return false;
        }

        targetName = target.Name;
        Position? position = target.CurrentPosition;
        if (position == null)
        {
            DebugLog.Write(LogChannel.General, "Positioner.TryGetTargetPosition: " + target.Name
                + " has no position stored.", defaultLoglevel);
            return false;
        }

        targetX = position.X;
        targetY = position.Y;

        DebugLog.Write(LogChannel.General, "Positioner.TryGetTargetPosition: target of " + character.Name + " is "
            + targetName + " at (" + targetX.ToString("F2") + "," + targetY.ToString("F2") + ").", defaultLoglevel);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // CalculateHeadingTo
    //
    // Calculates the heading from a character's stored position to a position.
    //
    // character:  The character the heading is measured from.  Its position must be known.
    // x:          The x coordinate of the position.
    // y:          The y coordinate of the position.
    //
    // Returns:  The heading in degrees, from 0 up to but not including 360.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static float CalculateHeadingTo(Character character, float x, float y)
    {
        const float HeadingFacingPositiveY = 0.0f;      // heading of a character facing along positive y
        const float HeadingSignTowardPositiveX = 1.0f;  // +1 when heading rises as the facing swings toward positive x

        float deltaX = x - character.CurrentPosition!.X;
        float deltaY = y - character.CurrentPosition!.Y;
        float heading = HeadingFacingPositiveY + (HeadingSignTowardPositiveX
            * (MathF.Atan2(deltaX, deltaY) * 180.0f / MathF.PI));
        while (heading < 0.0f)
        {
            heading = heading + 360.0f;
        }
        while (heading >= 360.0f)
        {
            heading = heading - 360.0f;
        }

        DebugLog.Write(LogChannel.General, "Positioner.CalculateHeadingTo: from " + character.Name
            + " to (" + x.ToString("F2") + "," + y.ToString("F2") + ")"
            + " heading " + heading.ToString("F1") + " degrees.", defaultLoglevel);
        return heading;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // FaceTarget
    //
    // Turns a character to face its target, on the calling thread.
    //
    // character:  The character to turn.
    //
    // Returns:  True when the character is facing its target.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static bool FaceTarget(Character character)
    {
        string targetName;
        float targetX;
        float targetY;
        if (TryGetTargetPosition(character, out targetName, out targetX, out targetY) == false)
        {
            DebugLog.Write(LogChannel.General, "Positioner.FaceTarget: no target position for " + character.Name
                + ", not turning.", defaultLoglevel);
            return false;
        }

        DebugLog.Write(LogChannel.General, "Positioner.FaceTarget: " + character.Name + " to face " + targetName
            + " at (" + targetX.ToString("F2") + "," + targetY.ToString("F2") + ").", defaultLoglevel);
        return FacePosition(character, targetX, targetY);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // FacePosition
    //
    // Turns a character to face a position, on the calling thread.
    //
    // character:  The character to turn.
    // x:          The x coordinate of the position to face.
    // y:          The y coordinate of the position to face.
    //
    // Returns:  True when the character is facing the position.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static bool FacePosition(Character character, float x, float y)
    {
        if (character.CurrentPosition == null)
        {
            DebugLog.Write(LogChannel.General, "Positioner.FacePosition: " + character.Name
                + " has no position stored, cannot face (" + x.ToString("F2") + "," + y.ToString("F2") + ").",
                LogLevel.Warn);
            return false;
        }

        float heading = CalculateHeadingTo(character, x, y);
        DebugLog.Write(LogChannel.General, "Positioner.FacePosition: " + character.Name + " to face ("
            + x.ToString("F2") + "," + y.ToString("F2") + ") turns to heading " + heading.ToString("F1")
            + " degrees.", defaultLoglevel);
        return FaceHeading(character, heading);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // FaceHeading
    //
    // Turns a character to a heading, on the calling thread.  It holds a turn key for the time the size of the
    // turn calls for, waits, reads the heading again, and repeats until the heading is within tolerance or the
    // maximum number of turns has been made.  Progress is written to the General.
    //
    // character:  The character to turn.
    // heading:    The heading to turn to, in degrees.
    //
    // Returns:  True when the character is within tolerance of the heading.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static bool FaceHeading(Character character, float heading)
    {
        const float HeadingSignOfLeftTurn = 1.0f;       // +1 when a left turn raises the heading
        const float FacingToleranceDegrees = 2.0f;      // a stored heading this close to the wanted heading counts as facing
        const uint MaximumTurns = 6;                    // turns made before giving up
        const string TurnLeftKey = "Left";              // key that turns the character left
        const string TurnRightKey = "Right";            // key that turns the character right

        string sessionName = "is" + character.AccountId;
        uint turnsMade = 0;
        while (true)
        {
            if (character.Heading.HasValue == false)
            {
                DebugLog.Write(LogChannel.General, "Positioner.FaceHeading: " + character.Name
                    + " has no heading stored.", LogLevel.Warn);
                return false;
            }

            float currentHeading = character.Heading.Value;
            float headingChange = heading - currentHeading;
            while (headingChange > 180.0f)
            {
                headingChange = headingChange - 360.0f;
            }
            while (headingChange <= -180.0f)
            {
                headingChange = headingChange + 360.0f;
            }

            float turnSize = MathF.Abs(headingChange);
            if (turnSize < FacingToleranceDegrees)
            {
                DebugLog.Write(LogChannel.General, "Positioner.FaceHeading: " + character.Name + " heading "
                    + currentHeading.ToString("F1") + " degrees, wanted "
                    + heading.ToString("F1") + " degrees, within " + FacingToleranceDegrees.ToString("F1")
                    + " degrees after " + turnsMade + " turns.", defaultLoglevel);
                return true;
            }

            if (turnsMade >= MaximumTurns)
            {
                DebugLog.Write(LogChannel.General, "Positioner.FaceHeading: " + character.Name + " heading "
                    + currentHeading.ToString("F1") + " degrees, wanted "
                    + heading.ToString("F1") + " degrees, within " + FacingToleranceDegrees.ToString("F1")
                    + " degrees after " + turnsMade + " turns.", defaultLoglevel);
                return false;
            }

            string turnKey = TurnRightKey;
            string direction = "right";
            if ((headingChange * HeadingSignOfLeftTurn) > 0.0f)
            {
                turnKey = TurnLeftKey;
                direction = "left";
            }

            uint holdMilliseconds = HoldForTurn(turnSize);
            turnsMade = turnsMade + 1;
            DebugLog.Write(LogChannel.General, "Positioner.FaceHeading: " + character.Name + " heading "
                + currentHeading.ToString("F1") + " degrees, wanted "
                + heading.ToString("F1") + " degrees, turning " + direction + " "
                + turnSize.ToString("F1") + " degrees (" + holdMilliseconds + " ms), turn " + turnsMade
                + ".", defaultLoglevel);

            SessionKeyboard.Hold(sessionName, turnKey);
            try
            {
                Thread.Sleep((int)holdMilliseconds);
            }
            finally
            {
                SessionKeyboard.Release(sessionName, turnKey);
            }

            DebugLog.Write(LogChannel.General, "Positioner.FaceHeading: " + turnKey + " released in "
                + sessionName + " after " + holdMilliseconds + " ms, waiting " + HeadingWaitMilliseconds
                + " ms.", defaultLoglevel);

            Thread.Sleep((int)HeadingWaitMilliseconds);
        }
    }
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RunToPosition
    //
    // Runs the character in straight moves toward a point until it is within the arrival distance of it.  Before each
    // move the character turns to face the point, and the run key is held for the time the measured run speed needs to
    // cover the remaining distance.  The character is not turned again after it arrives.
    //
    // character:        The character to move
    // x:                The x coordinate of the point
    // y:                The y coordinate of the point
    // arrivalDistance:  The distance from the point, in game units, at which the character has arrived
    //
    // Returns:          true when the character is within the arrival distance, false when it has no position, could
    //                   not face the point, or used all of its moves
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static bool RunToPosition(Character character, float x, float y, float arrivalDistance)
    {
        const uint MaximumMoves = 6;                    // moves made before giving up
        const uint MinimumHoldMilliseconds = 50;        // shortest run key hold; it moves the character about one step
        const string RunForwardKey = "Up";              // key that runs the character forward

        string sessionName = "is" + character.AccountId;
        uint movesMade = 0;
        while (true)
        {
            Position? position = character.CurrentPosition;
            if (position == null)
            {
                DebugLog.Write(LogChannel.General, "Positioner.RunToPosition: " + character.Name
                    + " has no position stored, cannot run to (" + x.ToString("F2") + "," + y.ToString("F2") + ").",
                    LogLevel.Warn);
                return false;
            }

            float deltaX = x - position.X;
            float deltaY = y - position.Y;
            float distance = MathF.Sqrt((deltaX * deltaX) + (deltaY * deltaY));
            if (distance <= arrivalDistance)
            {
                DebugLog.Write(LogChannel.General, "Positioner.RunToPosition: " + character.Name
                    + " is " + distance.ToString("F1") + " units"
                    + " from (" + x.ToString("F2") + "," + y.ToString("F2") + ")"
                    + ", at or inside " + arrivalDistance.ToString("F1") + " units"
                    + " after " + movesMade + " moves.", defaultLoglevel);
                return true;
            }

            if (movesMade >= MaximumMoves)
            {
                DebugLog.Write(LogChannel.General, "Positioner.RunToPosition: " + character.Name
                    + " is " + distance.ToString("F1") + " units"
                    + " from (" + x.ToString("F2") + "," + y.ToString("F2") + ")"
                    + ", still outside " + arrivalDistance.ToString("F1") + " units"
                    + " after " + movesMade + " moves, giving up.", defaultLoglevel);
                return false;
            }

            if (FacePosition(character, x, y) == false)
            {
                DebugLog.Write(LogChannel.General, "Positioner.RunToPosition: " + character.Name
                    + " could not face (" + x.ToString("F2") + "," + y.ToString("F2") + "), not moving.",
                    LogLevel.Warn);
                return false;
            }

            float runSpeed = DefaultRunSpeed;
            if (character.EffectiveRunSpeed.HasValue)
            {
                runSpeed = character.EffectiveRunSpeed.Value;
            }
            else
            {
                DebugLog.Write(LogChannel.General, "Positioner.RunToPosition: " + character.Name
                    + " has no measured run speed, using " + DefaultRunSpeed.ToString("F1") + " units per second.",
                    defaultLoglevel);
            }

            float remainingDistance = distance - arrivalDistance;
            uint holdMilliseconds = (uint)MathF.Round((remainingDistance / runSpeed) * 1000.0f);
            if (holdMilliseconds < MinimumHoldMilliseconds)
            {
                DebugLog.Write(LogChannel.General, "Positioner.RunToPosition: " + character.Name
                    + " hold of " + holdMilliseconds + " ms is below the minimum, using "
                    + MinimumHoldMilliseconds + " ms.", defaultLoglevel);
                holdMilliseconds = MinimumHoldMilliseconds;
            }

            movesMade = movesMade + 1;
            DebugLog.Write(LogChannel.General, "Positioner.RunToPosition: " + character.Name
                + " is " + distance.ToString("F1") + " units"
                + " from (" + x.ToString("F2") + "," + y.ToString("F2") + ")"
                + ", running " + remainingDistance.ToString("F1") + " units"
                + " at " + runSpeed.ToString("F1") + " units per second"
                + " (" + holdMilliseconds + " ms), move " + movesMade + ".", defaultLoglevel);

            SessionKeyboard.Hold(sessionName, RunForwardKey);
            try
            {
                Thread.Sleep((int)holdMilliseconds);
            }
            finally
            {
                SessionKeyboard.Release(sessionName, RunForwardKey);
            }

            DebugLog.Write(LogChannel.General, "Positioner.RunToPosition: " + RunForwardKey + " released in "
                + sessionName + " after " + holdMilliseconds + " ms, waiting " + PositionWaitMilliseconds
                + " ms.", defaultLoglevel);

            Thread.Sleep((int)PositionWaitMilliseconds);
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MoveToPosition
    //
    // Moves a character to within a distance of a position, on the calling thread.  It faces the position, holds the
    // run key for the time the remaining distance calls for at the character's run speed, waits, reads the position
    // again, and repeats until the character is at or inside the stopping distance or the maximum number of moves
    // has been made.
    //
    // character:         The character to move.
    // x:                 The x coordinate of the position to approach.
    // y:                 The y coordinate of the position to approach.
    // stoppingDistance:  The distance from the position, in units, at or inside which the character is close enough.
    //
    // Returns:  True when the character is at or inside the stopping distance.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static bool MoveToPosition(Character character, float x, float y, float stoppingDistance)
    {
        const uint MaximumMoves = 6;                    // moves made before giving up
        const uint MinimumHoldMilliseconds = 50;        // shortest run key hold; it moves the character about one step
        const string RunForwardKey = "Up";              // key that runs the character forward

        string sessionName = "is" + character.AccountId;
        uint movesMade = 0;
        while (true)
        {
            Position? position = character.CurrentPosition;
            if (position == null)
            {
                DebugLog.Write(LogChannel.General, "Positioner.MoveToPosition: " + character.Name
                    + " has no position stored, cannot approach (" + x.ToString("F2") + "," + y.ToString("F2") + ").",
                    LogLevel.Warn);
                return false;
            }

            float deltaX = x - position.X;
            float deltaY = y - position.Y;
            float distance = MathF.Sqrt((deltaX * deltaX) + (deltaY * deltaY));
            if (distance <= stoppingDistance)
            {
                DebugLog.Write(LogChannel.General, "Positioner.MoveToPosition: " + character.Name
                    + " is " + distance.ToString("F1") + " units"
                    + " from (" + x.ToString("F2") + "," + y.ToString("F2") + ")"
                    + ", at or inside " + stoppingDistance.ToString("F1") + " units"
                    + " after " + movesMade + " moves.", defaultLoglevel);
                return true;
            }

            if (movesMade >= MaximumMoves)
            {
                DebugLog.Write(LogChannel.General, "Positioner.MoveToPosition: " + character.Name
                    + " is " + distance.ToString("F1") + " units"
                    + " from (" + x.ToString("F2") + "," + y.ToString("F2") + ")"
                    + ", still outside " + stoppingDistance.ToString("F1") + " units"
                    + " after " + movesMade + " moves, giving up.", defaultLoglevel);
                return false;
            }

            if (FacePosition(character, x, y) == false)
            {
                DebugLog.Write(LogChannel.General, "Positioner.MoveToPosition: " + character.Name
                    + " could not face (" + x.ToString("F2") + "," + y.ToString("F2") + "), not moving.",
                    LogLevel.Warn);
                return false;
            }

            float runSpeed = DefaultRunSpeed;
            if (character.EffectiveRunSpeed.HasValue)
            {
                runSpeed = character.EffectiveRunSpeed.Value;
            }
            else
            {
                DebugLog.Write(LogChannel.General, "Positioner.MoveToPosition: " + character.Name
                    + " has no measured run speed, using " + DefaultRunSpeed.ToString("F1") + " units per second.",
                    defaultLoglevel);
            }

            float remainingDistance = distance - stoppingDistance;
            uint holdMilliseconds = (uint)MathF.Round((remainingDistance / runSpeed) * 1000.0f);
            if (holdMilliseconds < MinimumHoldMilliseconds)
            {
                DebugLog.Write(LogChannel.General, "Positioner.MoveToPosition: " + character.Name
                    + " hold of " + holdMilliseconds + " ms is below the minimum, using "
                    + MinimumHoldMilliseconds + " ms.", defaultLoglevel);
                holdMilliseconds = MinimumHoldMilliseconds;
            }

            movesMade = movesMade + 1;
            DebugLog.Write(LogChannel.General, "Positioner.MoveToPosition: " + character.Name
                + " is " + distance.ToString("F1") + " units"
                + " from (" + x.ToString("F2") + "," + y.ToString("F2") + ")"
                + ", running " + remainingDistance.ToString("F1") + " units"
                + " at " + runSpeed.ToString("F1") + " units per second"
                + " (" + holdMilliseconds + " ms), move " + movesMade + ".", defaultLoglevel);

            SessionKeyboard.Hold(sessionName, RunForwardKey);
            try
            {
                Thread.Sleep((int)holdMilliseconds);
            }
            finally
            {
                SessionKeyboard.Release(sessionName, RunForwardKey);
            }

            DebugLog.Write(LogChannel.General, "Positioner.MoveToPosition: " + RunForwardKey + " released in "
                + sessionName + " after " + holdMilliseconds + " ms, waiting " + PositionWaitMilliseconds
                + " ms.", defaultLoglevel);

            Thread.Sleep((int)PositionWaitMilliseconds);
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ApproachTarget
    //
    // Moves a character to within a distance of its target, on the calling thread.  The target's position is read
    // once, before the first move.
    //
    // character:         The character to move.
    // stoppingDistance:  The distance from the target, in units, at or inside which the character is close enough.
    //
    // Returns:  True when the character is at or inside the stopping distance of the target's position.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static bool ApproachTarget(Character character, float stoppingDistance)
    {
        string targetName;
        float targetX;
        float targetY;
        if (TryGetTargetPosition(character, out targetName, out targetX, out targetY) == false)
        {
            DebugLog.Write(LogChannel.General, "Positioner.ApproachTarget: no target position for " + character.Name
                + ", not moving.", defaultLoglevel);
            return false;
        }

        DebugLog.Write(LogChannel.General, "Positioner.ApproachTarget: " + character.Name + " to approach " + targetName
            + " at (" + targetX.ToString("F2") + "," + targetY.ToString("F2") + ") to within "
            + stoppingDistance.ToString("F1") + " units.", defaultLoglevel);
        if (MoveToPosition(character, targetX, targetY, stoppingDistance) == false)
        {
            DebugLog.Write(LogChannel.General, "Positioner.ApproachTarget: " + character.Name + " did not get within "
                + stoppingDistance.ToString("F1") + " units of " + targetName + ", not turning.", defaultLoglevel);
            return false;
        }

        if (FaceTarget(character) == false)
        {
            DebugLog.Write(LogChannel.General, "Positioner.ApproachTarget: " + character.Name + " is within "
                + stoppingDistance.ToString("F1") + " units of " + targetName + " but could not face it.",
                LogLevel.Warn);
            return true;
        }

        DebugLog.Write(LogChannel.General, "Positioner.ApproachTarget: " + character.Name + " is within "
            + stoppingDistance.ToString("F1") + " units of " + targetName + " and facing it.", defaultLoglevel);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MoveBehind
    //
    // Moves a character to the point behind its target, then turns it to face the target.  The target's position and
    // heading are read once.  A character in front of the target first moves to the point beside the target on the
    // side it is already on, so that its path does not cross the target.
    //
    // character:  The character to move.
    // distance:   The distance behind the target, in game units.
    // angle:      The offset from straight behind the target, in degrees.  A positive angle moves the point toward the
    //             target's right.
    //
    // Returns:  True when the character reached the point behind its target.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static bool MoveBehind(Character character, float distance, float angle)
    {
        const float ArrivalDistance = 3.0f;     // distance from a point, in game units, at which a leg has arrived

        if (character.TargetId.Exists == false)
        {
            DebugLog.Write(LogChannel.General, "Positioner.MoveBehind: " + character.Name + " has no target.",
                defaultLoglevel);
            return false;
        }

        Entity? target = EntityRepository.Instance.Lookup(character.TargetId);
        if (target == null)
        {
            DebugLog.Write(LogChannel.General, "Positioner.MoveBehind: the target of " + character.Name
                + " is not a known entity.", defaultLoglevel);
            return false;
        }

        Position? targetPosition = target.CurrentPosition;
        if (targetPosition == null)
        {
            DebugLog.Write(LogChannel.General, "Positioner.MoveBehind: " + target.Name
                + " has no position stored, not moving " + character.Name + ".", defaultLoglevel);
            return false;
        }

        if (target.Heading.HasValue == false)
        {
            DebugLog.Write(LogChannel.General, "Positioner.MoveBehind: " + target.Name
                + " has no heading stored, not moving " + character.Name + ".", defaultLoglevel);
            return false;
        }

        Position? characterPosition = character.CurrentPosition;
        if (characterPosition == null)
        {
            DebugLog.Write(LogChannel.General, "Positioner.MoveBehind: " + character.Name
                + " has no position stored, not moving.", LogLevel.Warn);
            return false;
        }

        float headingRadians = target.Heading.Value * MathF.PI / 180.0f;
        float forwardX = MathF.Sin(headingRadians);
        float forwardY = MathF.Cos(headingRadians);
        float behindRadians = (target.Heading.Value + 180.0f + angle) * MathF.PI / 180.0f;
        float behindX = targetPosition.X + (distance * MathF.Sin(behindRadians));
        float behindY = targetPosition.Y + (distance * MathF.Cos(behindRadians));

        float offsetX = characterPosition.X - targetPosition.X;
        float offsetY = characterPosition.Y - targetPosition.Y;
        float forwardAmount = (offsetX * forwardX) + (offsetY * forwardY);
        float sideAmount = (offsetX * forwardY) - (offsetY * forwardX);

        DebugLog.Write(LogChannel.General, "Positioner.MoveBehind: " + target.Name + " at ("
            + targetPosition.X.ToString("F2") + "," + targetPosition.Y.ToString("F2") + ") heading "
            + target.Heading.Value.ToString("F1") + " degrees, point behind at " + angle.ToString("F1")
            + " degrees off center at (" + behindX.ToString("F2") + "," + behindY.ToString("F2") + "), "
            + character.Name + " is " + forwardAmount.ToString("F1") + " units ahead of it and "
            + sideAmount.ToString("F1") + " units to its side.", defaultLoglevel);

        if (forwardAmount > 0.0f)
        {
            float sideSign = 1.0f;
            if (sideAmount < 0.0f)
            {
                sideSign = -1.0f;
            }

            float besideX = targetPosition.X + (sideSign * distance * forwardY);
            float besideY = targetPosition.Y - (sideSign * distance * forwardX);

            DebugLog.Write(LogChannel.General, "Positioner.MoveBehind: " + character.Name + " is in front of "
                + target.Name + ", moving first to the point beside it at (" + besideX.ToString("F2") + ","
                + besideY.ToString("F2") + ").", defaultLoglevel);

            if (MoveToPosition(character, besideX, besideY, ArrivalDistance) == false)
            {
                DebugLog.Write(LogChannel.General, "Positioner.MoveBehind: " + character.Name
                    + " did not reach the point beside " + target.Name + ".", defaultLoglevel);
                return false;
            }
        }

        if (MoveToPosition(character, behindX, behindY, ArrivalDistance) == false)
        {
            DebugLog.Write(LogChannel.General, "Positioner.MoveBehind: " + character.Name
                + " did not reach the point behind " + target.Name + ".", defaultLoglevel);
            return false;
        }

        if (FaceTarget(character) == false)
        {
            DebugLog.Write(LogChannel.General, "Positioner.MoveBehind: " + character.Name + " is behind "
                + target.Name + " but could not face it.", LogLevel.Warn);
            return true;
        }

        DebugLog.Write(LogChannel.General, "Positioner.MoveBehind: " + character.Name + " is behind "
            + target.Name + " and facing it.", defaultLoglevel);
        return true;
    }
}
using Glass.Agents.Melee;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Signals;
using Glass.Data.Models;
using Glass.Data.Repositories;
using Glass.Network.Protocol;
using Glass.Network.Protocol.Fields;
using Glass.World;

namespace Glass.Network.Handlers;

///////////////////////////////////////////////////////////////////////////////////////////////
// HandleClientUpdate
//
// Handles OP_ClientUpdate packets.  
///////////////////////////////////////////////////////////////////////////////////////////////
public class HandleClientUpdate : OpcodeHandler
{
    private readonly CollectionHandle _collectionHandle;
    private readonly GateDefinitionHandle _top_level_gate;
    private bool DataLogPositions = false;
    private bool DataLogRunSpeed = true;
    private const float MinimumMoveThreshold = 1.0f;
    private const double MaximumUpdateGapMs = 2000.0;       // a longer gap between updates is a pause, not part of a run
    private const float MinimumRunSpeed = 20.0f;            // a speed below this, in units per second, is not a run
    private const float SpeedAgreementTolerance = 0.05f;    // two consecutive pair speeds agree when they differ by no more than this fraction of the larger one
    private const float SpeedChangeBand = 0.05f;            // a reading changes the stored run speed only when it differs from it by more than this fraction of it
    private const uint ReadingsToChangeSpeed = 3;           // readings in a row on the same side of the band that it takes to change the stored run speed

    private readonly SlotId _sequenceSlot;
    private readonly SlotId _playerIdSlot;
    private readonly SlotId _xPosSlot;
    private readonly SlotId _yPosSlot;
    private readonly SlotId _zPosSlot;
    private readonly SlotId _headingSlot;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleClientUpdate(constructor)
    //
    // Resolves the opcode and caches the field slots this handler reads.
    //
    // patchLevel:  The patch level this handler decodes against.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public HandleClientUpdate(PatchLevel patchLevel)
        : base(patchLevel, "OP_ClientUpdate")
    {
        _opcodeHandled = _registry.GetBaseOpcode(_patchLevel, _opcodeName);
        if (_opcodeHandled == PatchOpcode.None)
        {
            // happens when replaying captures before the opcode was added
            return;
        }

        _top_level_gate = _registry.GetOpcodeGateDefinition(_opcodeHandled);

        // handles of collections that we expect
        _collectionHandle = _registry.GetCollectionHandle(_patchLevel, "OP_ClientUpdate");

        _sequenceSlot = _registry.IndexOfField(_collectionHandle, "sequence");
        _playerIdSlot = _registry.IndexOfField(_collectionHandle, "player_id");
        _xPosSlot = _registry.IndexOfField(_collectionHandle, "x_pos");
        _yPosSlot = _registry.IndexOfField(_collectionHandle, "y_pos");
        _zPosSlot = _registry.IndexOfField(_collectionHandle, "z_pos");
        _headingSlot = _registry.IndexOfField(_collectionHandle, "heading");
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandlePacket
    //
    // Dispatches to direction-specific handlers.
    //
    // data:       The application payload
    // metadata:  Packet metadata (timestamp, source/dest)
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public override void HandlePacket(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        switch (metadata.Channel)
        {
            case SoeConstants.StreamId.StreamClientToZone:
                HandleClientToZone(data, metadata);
                break;
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleClientToZone
    //
    // Processes client-to-zone
    //
    // data:    The application payload
    // metadata:  Packet metadata (timestamp, source/dest)
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void HandleClientToZone(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        FieldExtractor extractor = GlassContext.FieldExtractor;

        try
        {
            GateHandle rootGate = extractor.Extract(_top_level_gate, data);

            if (metadata.Character == null)
            {
                // Inhibit multiple reports for this character.
                if (metadata.Session.UnidentifiedReported == false)
                {
                    DebugLog.Write(LogChannel.Opcodes, "HandleClientUpdate.HandleClientToZone: message "
                        + metadata.MessageId + " on session " + metadata.Session.SessionId
                        + " has position updates but no Character; this session was never identified, positions"
                        + " are not stored.", LogLevel.Warn);
                    metadata.Session.MarkUnidentifiedReported();
                }

                return;
            }

            string characterName = metadata.Character.Name;

            uint bagCount = extractor.BagCount(rootGate);


            for (uint bagIndex = 0; bagIndex < bagCount; bagIndex++)
            {
                extractor.EnterGate(rootGate, bagIndex);
                uint playerId = extractor.GetUIntAt(_playerIdSlot);

                float xPos = extractor.GetFloatAt(_xPosSlot);
                float yPos = extractor.GetFloatAt(_yPosSlot);
                float zPos = extractor.GetFloatAt(_zPosSlot);
                uint sequence = extractor.GetUIntAt(_sequenceSlot);

                // Note on heading:  measured as 160-degrees per second to within 0.2%.  One degree is 6.25ms of keypress.  
                float heading = extractor.GetUIntAt(_headingSlot) / 2048.0f * 360.0f;

                Character character = metadata.Character;
                bool positionChanged;
                Position? lastPosition = character.CurrentPosition;
                if (lastPosition == null)
                {
                    positionChanged = true;
                }
                else
                {
                    float deltaX = xPos - lastPosition.X;
                    float deltaY = yPos - lastPosition.Y;
                    float deltaZ = zPos - lastPosition.Z;
                    float distanceSquared = (deltaX * deltaX) + (deltaY * deltaY) + (deltaZ * deltaZ);
                    positionChanged = (distanceSquared >= (MinimumMoveThreshold * MinimumMoveThreshold));
                }

                character.Heading = heading;
                UpdateEffectiveRunSpeed(character, xPos, yPos, metadata.Timestamp);

                if (positionChanged == false)
                {
                    DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".HandleClientToZone: '" + characterName
                        + "' moved less than " + MinimumMoveThreshold + ", position not updated, no signal.", LogLevel.Trace);
                }
                else
                {
                    Position position = new Position(xPos, yPos, zPos);
                    character.CurrentPosition = position;

                    if (character.EntityId.Exists == false)
                    {
                        DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".HandleClientToZone: '" + characterName
                            + "' position stored but it has no entityId, no signal.", LogLevel.Warn);
                    }
                    else
                    {
                        GlassContext.SignalBus.Publish(new SignalPositionChanged(character.EntityId, position));
                        DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".HandleClientToZone: '" + characterName
                            + "' entityId=" + character.EntityId + " moved to (" + xPos.ToString("F2") + ","
                            + yPos.ToString("F2") + "," + zPos.ToString("F2") + "), signal published.",
                            LogLevel.Trace);
                    }
                }

                if (DataLogPositions)
                {
                    DebugLog.Write(LogChannel.DataLogging, "POS," + metadata.MessageId + ","
                        + metadata.Timestamp.ToString("HH:mm:ss.fff") + "," + characterName + ",0x"
                        + playerId.ToString("X4") + "," + sequence + "," + xPos.ToString("F2") + ","
                        + yPos.ToString("F2") + "," + zPos.ToString("F2") + "," + heading.ToString("F1"),
                        LogLevel.Info);
                }

            }
        }
        finally
        {
            extractor.Release();
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // UpdateEffectiveRunSpeed
    //
    // Measures a character's top run speed from its position updates.  An update that moves the
    // character gives a speed from the distance moved and the time since the last such update.
    // When two consecutive speeds are at or above MinimumRunSpeed and agree within
    // SpeedAgreementTolerance, their mean is a reading.  A reading within SpeedChangeBand of the
    // effective run speed changes nothing.  ReadingsToChangeSpeed readings in a row above the
    // band, or in a row below it, replace it.  The value is stored as a whole number.  Must run
    // before the new position is stored on the character.
    //
    // character:  The character the update is for.
    // xPos:       The x coordinate in the update.
    // yPos:       The y coordinate in the update.
    // timestamp:  The time of the packet that carried the update.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void UpdateEffectiveRunSpeed(Character character, float xPos, float yPos, DateTime timestamp)
    {
        DateTime? previousTime = character.LastPositionUpdateTime;
        Position? lastPosition = character.CurrentPosition;

        if ((previousTime.HasValue == false) || (lastPosition == null))
        {
            character.LastPositionUpdateTime = timestamp;
            character.PreviousSpeedSample = null;
            if (DataLogRunSpeed)
            {
                DebugLog.Write(LogChannel.Movement, _opcodeName + ".UpdateEffectiveRunSpeed: '" + character.Name
                    + "' has no earlier update to measure from.", LogLevel.Info);
            }
            return;
        }

        float deltaX = xPos - lastPosition.X;
        float deltaY = yPos - lastPosition.Y;
        float distance = MathF.Sqrt((deltaX * deltaX) + (deltaY * deltaY));
        if (distance < MinimumMoveThreshold)
        {
            DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".UpdateEffectiveRunSpeed: '" + character.Name
                + "' moved " + distance.ToString("F2") + " units, less than " + MinimumMoveThreshold
                + " units, no speed taken.", LogLevel.Trace);
            return;
        }

        character.LastPositionUpdateTime = timestamp;

        double gapMilliseconds = (timestamp - previousTime.Value).TotalMilliseconds;
        if ((gapMilliseconds <= 0.0) || (gapMilliseconds > MaximumUpdateGapMs))
        {
            character.PreviousSpeedSample = null;
            if (DataLogRunSpeed)
            {
                DebugLog.Write(LogChannel.Movement, _opcodeName + ".UpdateEffectiveRunSpeed: '" + character.Name
                    + "' gap " + gapMilliseconds.ToString("F0") + " ms is not between 0 and "
                    + MaximumUpdateGapMs.ToString("F0") + " ms, no speed taken.", LogLevel.Info);
            }
            return;
        }

        float speed = distance / (float)(gapMilliseconds / 1000.0);
        if (speed < MinimumRunSpeed)
        {
            character.PreviousSpeedSample = null;
            if (DataLogRunSpeed)
            {
                DebugLog.Write(LogChannel.Movement, _opcodeName + ".UpdateEffectiveRunSpeed: '" + character.Name
                    + "' moved " + distance.ToString("F1") + " units in " + gapMilliseconds.ToString("F0")
                    + " ms, speed " + speed.ToString("F1") + " units per second is below "
                    + MinimumRunSpeed.ToString("F1") + " units per second, not a run, no speed taken.",
                    LogLevel.Info);
            }
            return;
        }

        float? previousSpeed = character.PreviousSpeedSample;
        character.PreviousSpeedSample = speed;

        if (previousSpeed.HasValue == false)
        {
            if (DataLogRunSpeed)
            {
                DebugLog.Write(LogChannel.Movement, _opcodeName + ".UpdateEffectiveRunSpeed: '" + character.Name
                    + "' moved " + distance.ToString("F1") + " units"
                    + " in " + gapMilliseconds.ToString("F0") + " ms"
                    + ", speed " + speed.ToString("F1") + " units per second"
                    + ", no previous pair to compare with, no reading taken.", LogLevel.Info);
            }
            return;
        }

        float higherSpeed = MathF.Max(speed, previousSpeed.Value);
        float lowerSpeed = MathF.Min(speed, previousSpeed.Value);
        if ((higherSpeed - lowerSpeed) > (higherSpeed * SpeedAgreementTolerance))
        {
            if (DataLogRunSpeed)
            {
                DebugLog.Write(LogChannel.Movement, _opcodeName + ".UpdateEffectiveRunSpeed: '" + character.Name
                    + "' moved " + distance.ToString("F1") + " units"
                    + " in " + gapMilliseconds.ToString("F0") + " ms"
                    + ", speed " + speed.ToString("F1") + " units per second"
                    + " and previous pair speed " + previousSpeed.Value.ToString("F1") + " units per second"
                    + " differ by more than " + (SpeedAgreementTolerance * 100.0f).ToString("F0") + "%"
                    + ", no reading taken.", LogLevel.Info);
            }
            return;
        }

        float reading = (speed + previousSpeed.Value) / 2.0f;
        float roundedReading = MathF.Round(reading, MidpointRounding.AwayFromZero);
        float? currentSpeed = character.EffectiveRunSpeed;
        if (currentSpeed.HasValue == false)
        {
            character.EffectiveRunSpeed = roundedReading;
            character.HighSpeedReadingCount = 0;
            character.LowSpeedReadingCount = 0;
            if (DataLogRunSpeed)
            {
                DebugLog.Write(LogChannel.Movement, _opcodeName + ".UpdateEffectiveRunSpeed: '" + character.Name
                    + "' pair speeds " + previousSpeed.Value.ToString("F1") + " units per second"
                    + " and " + speed.ToString("F1") + " units per second"
                    + " give a reading of " + reading.ToString("F1") + " units per second"
                    + ", no effective run speed yet, set to " + roundedReading.ToString("F1")
                    + " units per second.", LogLevel.Info);
            }
            return;
        }

        float bandSize = currentSpeed.Value * SpeedChangeBand;
        if (reading > (currentSpeed.Value + bandSize))
        {
            uint highReadingCount = character.HighSpeedReadingCount + 1;
            character.LowSpeedReadingCount = 0;
            if (highReadingCount < ReadingsToChangeSpeed)
            {
                character.HighSpeedReadingCount = highReadingCount;
                if (DataLogRunSpeed)
                {
                    DebugLog.Write(LogChannel.Movement, _opcodeName + ".UpdateEffectiveRunSpeed: '" + character.Name
                        + "' pair speeds " + previousSpeed.Value.ToString("F1") + " units per second"
                        + " and " + speed.ToString("F1") + " units per second"
                        + " give a reading of " + reading.ToString("F1") + " units per second"
                        + ", more than " + (SpeedChangeBand * 100.0f).ToString("F0") + "%"
                        + " above effective run speed " + currentSpeed.Value.ToString("F1") + " units per second"
                        + ", high reading " + highReadingCount + " of " + ReadingsToChangeSpeed
                        + ", no change.", LogLevel.Info);
                }
                return;
            }

            character.EffectiveRunSpeed = roundedReading;
            character.HighSpeedReadingCount = 0;
            if (DataLogRunSpeed)
            {
                DebugLog.Write(LogChannel.Movement, _opcodeName + ".UpdateEffectiveRunSpeed: '" + character.Name
                    + "' pair speeds " + previousSpeed.Value.ToString("F1") + " units per second"
                    + " and " + speed.ToString("F1") + " units per second"
                    + " give a reading of " + reading.ToString("F1") + " units per second"
                    + ", more than " + (SpeedChangeBand * 100.0f).ToString("F0") + "%"
                    + " above effective run speed " + currentSpeed.Value.ToString("F1") + " units per second"
                    + ", high reading " + highReadingCount + " of " + ReadingsToChangeSpeed
                    + ", changed to " + roundedReading.ToString("F1") + " units per second.", LogLevel.Info);
            }
            return;
        }

        if (reading >= (currentSpeed.Value - bandSize))
        {
            character.HighSpeedReadingCount = 0;
            character.LowSpeedReadingCount = 0;
            if (DataLogRunSpeed)
            {
                DebugLog.Write(LogChannel.Movement, _opcodeName + ".UpdateEffectiveRunSpeed: '" + character.Name
                    + "' pair speeds " + previousSpeed.Value.ToString("F1") + " units per second"
                    + " and " + speed.ToString("F1") + " units per second"
                    + " give a reading of " + reading.ToString("F1") + " units per second"
                    + ", within " + (SpeedChangeBand * 100.0f).ToString("F0") + "%"
                    + " of effective run speed " + currentSpeed.Value.ToString("F1") + " units per second"
                    + ", no change.", LogLevel.Info);
            }
            return;
        }

        uint lowReadingCount = character.LowSpeedReadingCount + 1;
        character.HighSpeedReadingCount = 0;
        if (lowReadingCount < ReadingsToChangeSpeed)
        {
            character.LowSpeedReadingCount = lowReadingCount;
            if (DataLogRunSpeed)
            {
                DebugLog.Write(LogChannel.Movement, _opcodeName + ".UpdateEffectiveRunSpeed: '" + character.Name
                    + "' pair speeds " + previousSpeed.Value.ToString("F1") + " units per second"
                    + " and " + speed.ToString("F1") + " units per second"
                    + " give a reading of " + reading.ToString("F1") + " units per second"
                    + ", more than " + (SpeedChangeBand * 100.0f).ToString("F0") + "%"
                    + " below effective run speed " + currentSpeed.Value.ToString("F1") + " units per second"
                    + ", low reading " + lowReadingCount + " of " + ReadingsToChangeSpeed
                    + ", no change.", LogLevel.Info);
            }
            return;
        }

        character.EffectiveRunSpeed = roundedReading;
        character.LowSpeedReadingCount = 0;
        if (DataLogRunSpeed)
        {
            DebugLog.Write(LogChannel.Movement, _opcodeName + ".UpdateEffectiveRunSpeed: '" + character.Name
                + "' pair speeds " + previousSpeed.Value.ToString("F1") + " units per second"
                + " and " + speed.ToString("F1") + " units per second"
                + " give a reading of " + reading.ToString("F1") + " units per second"
                + ", more than " + (SpeedChangeBand * 100.0f).ToString("F0") + "%"
                + " below effective run speed " + currentSpeed.Value.ToString("F1") + " units per second"
                + ", low reading " + lowReadingCount + " of " + ReadingsToChangeSpeed
                + ", changed to " + roundedReading.ToString("F1") + " units per second.", LogLevel.Info);
        }
    }


    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Describe
    //
    // Extracts OP_ClientUpdate against the active patch and builds a display tree: a root node for
    // the collection with one leaf child per field each carrying its payload byte range.
    //
    // data:      The application payload
    // metadata:  Packet metadata (timestamp, source/dest)
    //
    // Returns:   The root FieldDisplayNode.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public override FieldDisplayNode Describe(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        ZoneId zoneId = GlassContext.SessionRegistry.ZoneFromMetadata(metadata);
        FieldDisplayNode root = new FieldDisplayNode();
        string characterName;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleClientUpdate:  No RootGate", LogLevel.Error);
                return root;
            }

            float XPos = _extractor.GetFloatAt(_xPosSlot);
            float YPos = _extractor.GetFloatAt(_yPosSlot);
            float ZPos = _extractor.GetFloatAt(_zPosSlot);
            uint sequence = _extractor.GetUIntAt(_sequenceSlot);
            SpawnId playerId = (SpawnId) _extractor.GetUIntAt(_playerIdSlot);
            // Note on heading:  measured as 160-degrees per second to within 0.2%.  One degree is 6.25ms of keypress.  
            float Heading = ((float)_extractor.GetUIntAt(_headingSlot) / 2048.0f) * 360.0f;
            characterName = ZoneRepository.Instance.LookupSpawnName(zoneId, playerId);

            FieldNodes.AddLabeledNode(_extractor, _playerIdSlot, "Character: " + characterName + " (" +
                 playerId + ", 0x" + playerId.Value.ToString("X4") + ")", root);

            FieldDisplayNode positionNode = new FieldDisplayNode();
            root.AddChild(positionNode);

            positionNode.Text = "position = (" + XPos.ToString("F2") + "," +
                YPos.ToString("F2") + "," + ZPos.ToString("F2") + ")";

            FieldDisplayNode xNode = new FieldDisplayNode("x = " + XPos);
            xNode.AddByteRange(_extractor.GetByteRangeFor(_xPosSlot));
            positionNode.AddChild(xNode);

            FieldDisplayNode yNode = new FieldDisplayNode("y = " + YPos);
            yNode.AddByteRange(_extractor.GetByteRangeFor(_yPosSlot));
            positionNode.AddChild(yNode);

            FieldDisplayNode zNode = new FieldDisplayNode("z = " + ZPos);
            zNode.AddByteRange(_extractor.GetByteRangeFor(_zPosSlot));
            positionNode.AddChild(zNode);

            positionNode.AddByteRange(_extractor.GetByteRangeFor(_xPosSlot));
            positionNode.AddByteRange(_extractor.GetByteRangeFor(_yPosSlot));
            positionNode.AddByteRange(_extractor.GetByteRangeFor(_zPosSlot));


            FieldDisplayNode headingNode = new FieldDisplayNode("heading (degrees) = " + Heading);
            headingNode.AddByteRange(_extractor.GetByteRangeFor(_headingSlot));
            root.AddChild(headingNode);

            FieldDisplayNode sequenceNode = new FieldDisplayNode("sequence = " + sequence);
            sequenceNode.AddByteRange(_extractor.GetByteRangeFor(_sequenceSlot));
            root.AddChild(sequenceNode);
        }
        finally
        {
            _extractor.Release();
        }

        root.Text = "ClientUpdate (" + characterName + ")";
        return root;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ResolveVersion
    //
    // Returns the opcode version for a packet.
    //
    // data:      The application payload.
    // metadata:  Packet metadata
    //
    // Returns:   The resolved version number.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public override uint ResolveVersion(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        if (metadata.ToServer)
        {
            return 1;
        }
        else
        {
            return 2;
        }
    }
}

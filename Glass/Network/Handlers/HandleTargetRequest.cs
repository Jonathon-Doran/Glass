using Glass.Core;
using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Data.Repositories;
using Glass.Network.Protocol;
using Glass.Network.Protocol.Fields;
using Glass.World;
using System;
using System.Buffers.Binary;
using System.Security.Policy;

namespace Glass.Network.Handlers;

///////////////////////////////////////////////////////////////////////////////////////////////
// HandleTargetRequest
//
// Handles OP_TargetRequest packets.  
///////////////////////////////////////////////////////////////////////////////////////////////
public class HandleTargetRequest : OpcodeHandler
{
    private readonly CollectionHandle _collectionHandle;
    private readonly GateDefinitionHandle _top_level_gate;

    private readonly SlotId _spawnIdSlot;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleTargetRequest  (constructor)
    //
    // Resolves the opcode and caches the field slots this handler reads.
    //
    // patchLevel:  The patch level this handler decodes against.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public HandleTargetRequest(PatchLevel patchLevel)
        : base(patchLevel, "OP_Target_Request")
    {
        _opcodeHandled = _registry.GetBaseOpcode(_patchLevel, _opcodeName);
        if (_opcodeHandled == PatchOpcode.None)
        {
            // happens when replaying captures before the opcode was added
            return;
        }
        _collectionHandle = _registry.GetCollectionHandle(_patchLevel, "Target_Request");
        _top_level_gate = _registry.GetOpcodeGateDefinition(_opcodeHandled);

        _spawnIdSlot = _registry.IndexOfField(_collectionHandle, "Spawn-id");
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandlePacket
    //
    // Dispatches to direction-specific handlers.
    //
    // data:       The application payload
    // metadata:   Packet metadata (timestamp, source/dest)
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
    // Sets the target of the character that sent a target request.  A spawn id of zero clears the
    // target.  Any other spawn id is looked up in the session's zone, and the target is set to None
    // when the message has no session or the spawn id matches no entity.
    //
    // data:      The application payload
    // metadata:  Packet metadata, carrying the session and the sending character
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void HandleClientToZone(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        const uint ClearTargetSpawnId = 0;      // the spawn id a request carries when the target is cleared

        Character? character = metadata.Character;

        if (character == null)
        {
            DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".HandleClientToZone: message " + metadata.MessageId
                + " cannot be mapped to a character; target not changed", LogLevel.Warn);
            return;
        }

        SpawnId spawnId;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);

            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".HandleClientToZone: message " + metadata.MessageId
                    + " from '" + character.Name + "' has no root gate; target not changed", LogLevel.Error);
                return;
            }

            spawnId = (SpawnId)_extractor.GetUIntAt(_spawnIdSlot);
        }
        finally
        {
            _extractor.Release();
        }

        if (spawnId.Value != ClearTargetSpawnId)
        {
            if (metadata.Session == null)
            {
                character.TargetId = EntityId.None;
                DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".HandleClientToZone: message "
                    + metadata.MessageId + " from '" + character.Name + "' has no session, spawnId=" + spawnId
                    + " (0x" + spawnId.Value.ToString("X4") + ") cannot be looked up; target set to None",
                    LogLevel.Warn);
                return;
            }

            Entity? target = ZoneRepository.Instance.LookupEntity(metadata.Session.ZoneId, spawnId);
            if (target == null)
            {
                character.TargetId = EntityId.None;
                DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".HandleClientToZone: message "
                    + metadata.MessageId + " from '" + character.Name + "' requests spawnId=" + spawnId
                    + " (0x" + spawnId.Value.ToString("X4") + ") in zoneId=" + metadata.Session.ZoneId
                    + ", which matches no entity; target set to None", LogLevel.Warn);
                return;
            }

            character.TargetId = target.EntityId;
            DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".HandleClientToZone: '" + character.Name
                + "' targets '" + target.Name + "' entityId=" + target.EntityId, LogLevel.Trace);
            return;
        }

        character.TargetId = EntityId.None;
        DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".HandleClientToZone: '" + character.Name
            + "' cleared its target; target set to None", LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Describe
    //
    // Extracts OP_TargetRequest against the active patch and builds a display tree: a root node for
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
        string targetName;
        SpawnId spawnId;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (! rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleTargetRequest:  No RootGate", LogLevel.Error);
                return root;
            }

            spawnId = (SpawnId) _extractor.GetUIntAt(_spawnIdSlot);

            targetName = ZoneRepository.Instance.LookupSpawnName(zoneId, spawnId);

            FieldNodes.AddLabeledNode(_extractor, _spawnIdSlot, "Spawn: " + targetName + " (" +
                    spawnId + ", 0x" + spawnId.Value.ToString("X4") + ")", root);
        }
        finally
        {
            _extractor.Release();
        }

        if (spawnId == 0x0000)
        {
            root.Text = metadata.CharacterName + " requests target clear";
        }
        else
        {
            root.Text = metadata.CharacterName + " requests target " + targetName;
        }

        return root;
    }
}
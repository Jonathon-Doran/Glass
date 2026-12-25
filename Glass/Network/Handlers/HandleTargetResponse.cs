using Glass.Core;
using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Data.Reference;
using Glass.Data.Repositories;
using Glass.Network.Protocol;
using Glass.Network.Protocol.Fields;
using Glass.World;
using System;
using System.Buffers.Binary;
using System.Security.Policy;

namespace Glass.Network.Handlers;

///////////////////////////////////////////////////////////////////////////////////////////////
// HandleTargetResponse
//
// Handles OP_TargetResponse packets.  
///////////////////////////////////////////////////////////////////////////////////////////////
public class HandleTargetResponse : OpcodeHandler
{
    private readonly CollectionHandle _collectionHandle;
    private readonly GateDefinitionHandle _top_level_gate;

    private readonly SlotId _spawnIdSlot;
    private readonly SlotId _hpPercentSlot;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleTargetResponse  (constructor)
    //
    // Resolves the opcode and caches the field slots this handler reads.
    //
    // patchLevel:  The patch level this handler decodes against.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public HandleTargetResponse(PatchLevel patchLevel)
        : base(patchLevel, "OP_TargetResponse")
    {
        _opcodeHandled = _registry.GetBaseOpcode(_patchLevel, _opcodeName);
        if (_opcodeHandled == PatchOpcode.None)
        {
            // happens when replaying captures before the opcode was added
            return;
        }

        _collectionHandle = _registry.GetCollectionHandle(_patchLevel, "Target_Response");
        _top_level_gate = _registry.GetOpcodeGateDefinition(_opcodeHandled);

        _spawnIdSlot = _registry.IndexOfField(_collectionHandle, "Spawn-id");
        _hpPercentSlot = _registry.IndexOfField(_collectionHandle, "HP-Percent");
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
            case SoeConstants.StreamId.StreamZoneToClient:
                HandleZoneToClient(data, metadata);
                break;
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleZoneToClient
    //
    // Reads the spawn id from a target response.  Nothing is stored.
    //
    // data:      The application payload
    // metadata:  Packet metadata, carrying the receiving character
    ///////////////////////////////////////////////////////////////////////////////////////////////

    private void HandleZoneToClient(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        Character? character = metadata.Character;

        if (character == null)
        {
            DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".HandleZoneToClient: message " + metadata.MessageId
                + " cannot be mapped to a character; target not stored", LogLevel.Warn);
            return;
        }

        SpawnId spawnId;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);

            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".HandleZoneToClient: message " + metadata.MessageId
                    + " to '" + character.Name + "' has no root gate; target not stored", LogLevel.Error);
                return;
            }

            spawnId = (SpawnId) _extractor.GetUIntAt(_spawnIdSlot);
        }
        finally
        {
            _extractor.Release();
        }

        DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".HandleZoneToClient: '" + character.Name
            + "' received a response naming spawnId=" + spawnId + " (0x" + spawnId.Value.ToString("X4")
            + "); target not changed by a response", LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Describe
    //
    // Extracts OP_TargetResponse against the active patch and builds a display tree: a root node for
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
            spawnId = (SpawnId) _extractor.GetUIntAt(_spawnIdSlot);
            targetName = ZoneRepository.Instance.LookupSpawnName(zoneId, spawnId);

            FieldNodes.AddLabeledNode(_extractor, _spawnIdSlot, "Spawn: " + targetName + " (" +
                    spawnId + ", 0x" + spawnId.Value.ToString("X4") + ")", root);

            FieldNodes.AddUIntNode(_extractor, _hpPercentSlot, "HP Percent", root, "D");
        }
        finally
        {
            _extractor.Release();
        }

        if (spawnId == 0x0000)
        {
            root.Text = metadata.CharacterName + " clears target";
        }
        else
        {
            root.Text = metadata.CharacterName + " targets " + targetName;
        }

        return root;
    }
}
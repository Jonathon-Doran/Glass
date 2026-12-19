using Glass.Core;
using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Data.Repositories;
using Glass.Network.Protocol;
using Glass.Network.Protocol.Fields;
using Glass.World;
using System;
using System.Buffers.Binary;

namespace Glass.Network.Handlers;

///////////////////////////////////////////////////////////////////////////////////////////////
// HandleManaUpdate
//
// Handles OP_ManaUpdate packets.  
///////////////////////////////////////////////////////////////////////////////////////////////
public class HandleManaUpdate : OpcodeHandler
{
    private readonly CollectionHandle _collectionHandle;
    private readonly GateDefinitionHandle _top_level_gate;

    private readonly SlotId _playerIdSlot;
    private readonly SlotId _currentManaSlot;
    private readonly SlotId _maxManaSlot;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleManaUpdate (constructor)
    //
    // Resolves the opcode and caches the field slots this handler reads.
    //
    // patchLevel:  The patch level this handler decodes against.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public HandleManaUpdate(PatchLevel patchLevel)
        : base(patchLevel, "OP_ManaUpdate")
    {
        _opcodeHandled = _registry.GetBaseOpcode(_patchLevel, _opcodeName);
        if (_opcodeHandled == PatchOpcode.None)
        {
            // happens when replaying captures before the opcode was added
            return;
        }

        _collectionHandle = _registry.GetCollectionHandle(_patchLevel, "OP_ManaUpdate");
        _top_level_gate = _registry.GetOpcodeGateDefinition(_opcodeHandled);

        _playerIdSlot = _registry.IndexOfField(_collectionHandle, "player_id");
        _currentManaSlot = _registry.IndexOfField(_collectionHandle, "current_mana");
        _maxManaSlot = _registry.IndexOfField(_collectionHandle, "max_mana");
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandlePacket
    //
    // Dispatches to direction-specific handlers.
    //
    // data:      The application payload
    // metadata:  Packet metadata (timestamp, source/dest)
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
    // Stores the maximum mana from a mana update into the character the update concerns, found
    // by its spawn id in the session's zone.  An update with no session, or one whose spawn id
    // matches no character in that zone, stores nothing.
    //
    // data:      The payload of the update.
    // metadata:  The packet's metadata, carrying its session.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void HandleZoneToClient(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            SpawnId spawnId = (SpawnId)_extractor.GetUIntAt(_playerIdSlot);
            uint wireMaxMana = _extractor.GetUIntAt(_maxManaSlot);

            if (metadata.Session == null)
            {
                DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".HandleZoneToClient: no session for spawnId=0x"
                    + spawnId.Value.ToString("X4") + "; fields not stored", LogLevel.Warn);
                return;
            }

            Entity? entity = ZoneRepository.Instance.LookupEntity(metadata.Session.ZoneId, spawnId);
            Character? character = entity as Character;
            if (character == null)
            {
                DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".HandleZoneToClient: message " + metadata.MessageId
                    + " names spawnId=0x" + spawnId.Value.ToString("X4") + " in zoneId=" + metadata.Session.ZoneId
                    + ", which matches no character; fields not stored", LogLevel.Warn);
                return;
            }

            character.MaxMana = wireMaxMana;
            DebugLog.Write(LogChannel.Opcodes, _opcodeName + ".HandleZoneToClient: '" + character.Name
                + "' max mana stored: " + wireMaxMana + " mana", LogLevel.Trace);
        }
        finally
        {
            _extractor.Release();
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Describe
    //
    // Extracts OP_ManaUpdate against the active patch and builds a display tree: a root node for
    // the collection with one leaf child per field each carrying its payload byte range.
    //
    // data:      The application payload
    // metadata:  Packet metadata (timestamp, source/dest)
    //
    // Returns:   The root FieldDisplayNode.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public override FieldDisplayNode Describe(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        FieldDisplayNode root = new FieldDisplayNode();
        ZoneId zoneId = GlassContext.SessionRegistry.ZoneFromMetadata(metadata);
        String characterName;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);

            SpawnId playerId = (SpawnId) _extractor.GetUIntAt(_playerIdSlot);
            characterName = ZoneRepository.Instance.LookupSpawnName(zoneId, playerId);

            uint currentMana = _extractor.GetUIntAt(_currentManaSlot);
            uint maxMana = _extractor.GetUIntAt(_maxManaSlot);

            FieldNodes.AddLabeledNode(_extractor, _playerIdSlot, "Spawn: " + characterName + " (" +
                    playerId + ", 0x" + playerId.Value.ToString("X4") + ")", root);

            FieldNodes.AddUIntNode(_extractor, _currentManaSlot, "Current Mana", root, "D");
            FieldNodes.AddUIntNode(_extractor, _maxManaSlot, "Max Mana", root, "D");
        }
        finally
        {
            _extractor.Release();
        }

        root.Text = "Mana Update (" + characterName + ")";
        return root;
    }
}
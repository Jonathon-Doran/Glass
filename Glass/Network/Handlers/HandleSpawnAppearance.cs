using Glass.Agents.Healing;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Data.Reference;
using Glass.Data.Repositories;
using Glass.Network.Protocol;
using Glass.Network.Protocol.Fields;
using Glass.World;

namespace Glass.Network.Handlers;

///////////////////////////////////////////////////////////////////////////////////////////////
// HandleSpawnAppearance
//
// Handles OP_SpawnAppearance messages.  
///////////////////////////////////////////////////////////////////////////////////////////////
public class HandleSpawnAppearance : OpcodeHandler
{
    private readonly CollectionHandle _collectionHandle;
    private readonly GateDefinitionHandle _top_level_gate;

    private readonly SlotId _spawnId_Slot;
    private readonly SlotId _appearance_Slot;
    private readonly SlotId _value_Slot;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleSpawnAppearance (constructor)
    //
    // Resolves the wire opcode and loads the field definitions for OP_SpawnAppearance from
    // the current patch via GlassContext.FieldExtractor and GlassContext.CurrentPatchLevel.
    // Caches the index of each field the handler reads so the hot path can access the bag
    // by integer index without name lookup.
    //
    // If the current patch does not define OP_SpawnAppearance, GetOpcodeValue returns 0 and
    // the handler is effectively disabled — OpcodeDispatch refuses to register handlers
    // with a zero opcode, so this handler simply will not receive packets.  All field
    // index lookups resolve to -1 in that case but are never consulted.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public HandleSpawnAppearance(PatchLevel patchLevel)
        : base(patchLevel, "OP_SpawnAppearance")
    {
        _opcodeHandled = _registry.GetBaseOpcode(_patchLevel, _opcodeName);
        if (_opcodeHandled == PatchOpcode.None)
        {
            // happens when replaying captures before the opcode was added
            return;
        }

        _collectionHandle = _registry.GetCollectionHandle(_patchLevel, "OP_Spawn_Appearance");
        _top_level_gate = _registry.GetOpcodeGateDefinition(_opcodeHandled);

        _spawnId_Slot = _registry.IndexOfField(_collectionHandle, "Spawn_ID");
        _appearance_Slot = _registry.IndexOfField(_collectionHandle, "Appearance");
        _value_Slot = _registry.IndexOfField(_collectionHandle, "Value");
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
            case SoeConstants.StreamId.StreamClientToZone:
                HandleClientToZone(data, metadata);
                break;
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleZoneToClient
    //
    // Processes zone-to-client traffic
    //
    // data:      The application payload
    // metadata:  Packet metadata (timestamp, source/dest)
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void HandleZoneToClient(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        uint spawnId;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleSpawnAppearance:  No RootGate", LogLevel.Error);
                return;
            }

            spawnId = _extractor.GetUIntAt(_spawnId_Slot);

        }
        finally
        {
            _extractor.Release();
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleClientToZone
    //
    // Processes client-to-zone traffic
    //
    // data:      The application payload
    // metadata:  Packet metadata (timestamp, source/dest)
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void HandleClientToZone(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        uint spawnId;       // usually no spawn-id for C2Z as the spawn is the sender

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleSpawnAppearance:  No RootGate", LogLevel.Error);
                return;
            }

            spawnId = _extractor.GetUIntAt(_spawnId_Slot);

        }
        finally
        {
            _extractor.Release();
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Describe
    //
    // Extracts OP_SpawnAppearance against the active patch and builds a display tree: a root node for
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
        string spawnName;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleSpawnAppearance:  No RootGate", LogLevel.Error);
                return root;
            }

            SpawnId spawnId = (SpawnId)_extractor.GetUIntAt(_spawnId_Slot);

            spawnName = ZoneRepository.Instance.LookupSpawnName(zoneId, spawnId);

            FieldNodes.AddLabeledNode(_extractor, _spawnId_Slot, "Spawn: " + spawnName + " (" +
                    spawnId + ", 0x" + spawnId.Value.ToString("X4") + ")", root);

            EQAppearance appearanceId = (EQAppearance) _extractor.GetUIntAt(_appearance_Slot);
            string appearance = appearanceId.ToString();

            FieldNodes.AddLabeledNode(_extractor, _spawnId_Slot, "Appearance: " + appearance + " (" +
                    (uint) appearanceId + ", 0x" + appearanceId.ToString("X") + ")", root);
            FieldNodes.AddInt64Node(_extractor, _value_Slot, "Value", root, "D");
        }
        finally
        {
            _extractor.Release();
        }

        root.Text = "SpawnAppearance (" + spawnName + ")";
        return root;
    }
}
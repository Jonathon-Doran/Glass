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
// HandleLevel
//
// Handles OP_Level messages.  
///////////////////////////////////////////////////////////////////////////////////////////////
public class HandleLevel : OpcodeHandler
{
    private readonly CollectionHandle _collectionHandle;
    private readonly GateDefinitionHandle _top_level_gate;

    private readonly SlotId _newLevel_Slot;
    private readonly SlotId _prevLevel_Slot;
    private readonly SlotId _expOverflow_Slot;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleLevel (constructor)
    //
    // Resolves the wire opcode and loads the field definitions for OP_Level from
    // the current patch via GlassContext.FieldExtractor and GlassContext.CurrentPatchLevel.
    // Caches the index of each field the handler reads so the hot path can access the bag
    // by integer index without name lookup.
    //
    // If the current patch does not define OP_Level, GetOpcodeValue returns 0 and
    // the handler is effectively disabled — OpcodeDispatch refuses to register handlers
    // with a zero opcode, so this handler simply will not receive packets.  All field
    // index lookups resolve to -1 in that case but are never consulted.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public HandleLevel(PatchLevel patchLevel)
        : base(patchLevel, "OP_Level")
    {
        _opcodeHandled = _registry.GetBaseOpcode(_patchLevel, _opcodeName);
        if (_opcodeHandled == PatchOpcode.None)
        {
            // happens when replaying captures before the opcode was added
            return;
        }

        _collectionHandle = _registry.GetCollectionHandle(_patchLevel, "OP_Level");
        _top_level_gate = _registry.GetOpcodeGateDefinition(_opcodeHandled);

        _newLevel_Slot = _registry.IndexOfField(_collectionHandle, "New_Level");
        _prevLevel_Slot = _registry.IndexOfField(_collectionHandle, "Prev_Level");
        _expOverflow_Slot = _registry.IndexOfField(_collectionHandle, "Exp_Overflow");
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
    // Sets the character's new level, then recalculates its worn bonuses and mitigation, since both depend on level.
    //
    // data:      The application payload
    // metadata:  Packet metadata (timestamp, source/dest)
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void HandleZoneToClient(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleLevel:  No RootGate", LogLevel.Error);
                return;
            }

            uint newLevel = _extractor.GetUIntAt(_newLevel_Slot);
            if (metadata.Character == null)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleZoneToClient: level " + newLevel
                    + " received with no character for the session; not applied.", LogLevel.Error);
            }
            else
            {
                metadata.Character.Level = newLevel;
                metadata.Character.RecalculateWornBonuses();
                DebugLog.Write(LogChannel.Opcodes, "HandleZoneToClient: '" + metadata.Character.Name
                    + "' is now level " + newLevel + ".", LogLevel.Trace);
            }
        }
        finally
        {
            _extractor.Release();
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Describe
    //
    // Extracts OP_Level against the active patch and builds a display tree: a root node for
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
        uint level = 0;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleLevel:  No RootGate", LogLevel.Error);
                return root;
            }

            level = FieldNodes.AddUIntNode(_extractor, _newLevel_Slot, "Level", root, "D");
            FieldNodes.AddUIntNode(_extractor, _prevLevel_Slot, "Prev Level", root, "D");
            FieldNodes.AddUIntNode(_extractor, _expOverflow_Slot, "Exp Overflow", root, "D");
        }
        finally
        {
            _extractor.Release();
        }

        root.Text = metadata.CharacterName + ": Level " + level;
        return root;
    }
}
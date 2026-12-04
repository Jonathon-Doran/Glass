using Glass.Core;
using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Data.Reference;
using Glass.Data.Repositories;
using Glass.Network.Protocol;
using Glass.Network.Protocol.Fields;
using System;
using System.Buffers.Binary;
using System.Security.Policy;

namespace Glass.Network.Handlers;

///////////////////////////////////////////////////////////////////////////////////////////////
// HandleHeal
//
// Handles OP_Heal messages.  
///////////////////////////////////////////////////////////////////////////////////////////////
public class HandleHeal : OpcodeHandler
{
    private readonly CollectionHandle _collectionHandle;
    private readonly GateDefinitionHandle _top_level_gate;
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private readonly SlotId _target_Slot;
    private readonly SlotId _caster_Slot;
    private readonly SlotId _spellId_Slot;
    private readonly SlotId _amountHealed_Slot;
    private readonly SlotId _unknown1_Slot;
    private readonly SlotId _unknown2_Slot;


    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleHeal (constructor)
    //
    // Resolves the wire opcode and loads the field definitions for OP_Heal from
    // the current patch via GlassContext.FieldExtractor and GlassContext.CurrentPatchLevel.
    // Caches the index of each field the handler reads so the hot path can access the bag
    // by integer index without name lookup.
    //
    // If the current patch does not define OP_Heal, GetOpcodeValue returns 0 and
    // the handler is effectively disabled — OpcodeDispatch refuses to register handlers
    // with a zero opcode, so this handler simply will not receive packets.  All field
    // index lookups resolve to -1 in that case but are never consulted.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public HandleHeal(PatchLevel patchLevel)
        : base(patchLevel, "OP_Heal")
    {
        _opcodeHandled = _registry.GetBaseOpcode(_patchLevel, _opcodeName);
        if (_opcodeHandled == PatchOpcode.None)
        {
            // happens when replaying captures before the opcode was added
            return;
        }

        _collectionHandle = _registry.GetCollectionHandle(_patchLevel, "OP_Heal");
        _top_level_gate = _registry.GetOpcodeGateDefinition(_opcodeHandled);

        _target_Slot = _registry.IndexOfField(_collectionHandle, "Target");
        _caster_Slot = _registry.IndexOfField(_collectionHandle, "Caster");
        _spellId_Slot = _registry.IndexOfField(_collectionHandle, "Spell_ID");
        _amountHealed_Slot = _registry.IndexOfField(_collectionHandle, "Amount_Healed");
        _unknown1_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_1");
        _unknown2_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_2");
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
    // Processes zone-to-client traffic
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
                DebugLog.Write(LogChannel.Opcodes, "HandleHeal:  No RootGate", LogLevel.Error);
                return;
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
    // Extracts OP_Heal against the active patch and builds a display tree: a root node for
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
        string casterName;
        uint amountHealed = 0;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleHeal:  No RootGate", LogLevel.Error);
                return root;
            }

            SpawnId targetId = (SpawnId)_extractor.GetUIntAt(_target_Slot);
            SpawnId casterId = (SpawnId)_extractor.GetUIntAt(_caster_Slot);
            SpellId spellId = (SpellId)_extractor.GetUIntAt(_spellId_Slot);

            targetName = ZoneRepository.Instance.LookupSpawnName(zoneId, targetId);
            casterName = ZoneRepository.Instance.LookupSpawnName(zoneId, casterId);

            FieldNodes.AddLabeledNode(_extractor, _target_Slot, "Target: " + targetName + " (" +
                    targetId + ", 0x" + targetId.Value.ToString("X4") + ")", root);

            FieldNodes.AddLabeledNode(_extractor, _caster_Slot, "Caster: " + casterName + " (" +
                    casterId + ", 0x" + casterId.Value.ToString("X4") + ")", root);
            amountHealed = FieldNodes.AddUIntNode(_extractor, _amountHealed_Slot, "Amount Healed", root, "D");

            string spellName = SpellCatalog.Instance.LookupSpell(spellId);
            FieldNodes.AddLabeledNode(_extractor, _spellId_Slot, "Spell: " + spellName + " (" +
                spellId + ", 0x" + spellId.Value.ToString("X4") + ")", root);
            FieldNodes.AddUIntNode(_extractor, _unknown1_Slot, "Unknown 1", root, "?");
            FieldNodes.AddUIntNode(_extractor, _unknown2_Slot, "Unknown 2", root, "?");
        }
        finally
        {
            _extractor.Release();
        }

        root.Text = "Heal " + targetName + " for " + amountHealed;
        return root;
    }
}
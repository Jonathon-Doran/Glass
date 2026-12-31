using Glass.Agents.Healing;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Signals;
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
// HandleSkillComplete_V2
//
// Handles OP_SkillComplete_V2 messages.  
///////////////////////////////////////////////////////////////////////////////////////////////
public class HandleSkillComplete_V2 : OpcodeHandler
{
    private readonly CollectionHandle _collectionHandle;
    private readonly GateDefinitionHandle _top_level_gate;

    private readonly SlotId _targetId_Slot;
    private readonly SlotId _sourceId_Slot;
    private readonly SlotId _spellId_Slot;
    private readonly SlotId _heading_Slot;
    private readonly SlotId _skill_Slot;
    private readonly SlotId _sourceLevel_Slot;
    private readonly SlotId _unknown1_Slot;
    private readonly SlotId _unknown2_Slot;
    private readonly SlotId _unknown3_Slot;
    private readonly SlotId _unknown4_Slot;
    private readonly SlotId _unknown5_Slot;
    private readonly SlotId _unknown6_Slot;
    private readonly SlotId _unknown7_Slot;
    private readonly SlotId _unknown8_Slot;
    private readonly SlotId _unknown9_Slot;
    private readonly SlotId _unknown10_Slot;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleSkillComplete_V2 (constructor)
    //
    // Resolves the wire opcode and loads the field definitions for OP_SkillComplete_V2 from
    // the current patch via GlassContext.FieldExtractor and GlassContext.CurrentPatchLevel.
    // Caches the index of each field the handler reads so the hot path can access the bag
    // by integer index without name lookup.
    //
    // If the current patch does not define OP_SkillComplete_V2, GetOpcodeValue returns 0 and
    // the handler is effectively disabled — OpcodeDispatch refuses to register handlers
    // with a zero opcode, so this handler simply will not receive packets.  All field
    // index lookups resolve to -1 in that case but are never consulted.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public HandleSkillComplete_V2(PatchLevel patchLevel)
        : base(patchLevel, "OP_SkillComplete_V2")
    {
        PatchOpcode baseOpcode = _registry.GetBaseOpcode(_patchLevel, _opcodeName);
        _opcodeHandled = baseOpcode with { Version = 2 };
        if (_opcodeHandled == PatchOpcode.None)
        {
            // happens when replaying captures before the opcode was added
            return;
        }

        _collectionHandle = _registry.GetCollectionHandle(_patchLevel, "OP_SkillComplete_V2");
        _top_level_gate = _registry.GetOpcodeGateDefinition(_opcodeHandled);

        _targetId_Slot = _registry.IndexOfField(_collectionHandle, "Target_ID");
        _sourceId_Slot = _registry.IndexOfField(_collectionHandle, "Source_ID");
        _spellId_Slot = _registry.IndexOfField(_collectionHandle, "Spell_ID");
        _heading_Slot = _registry.IndexOfField(_collectionHandle, "Heading");
        _skill_Slot = _registry.IndexOfField(_collectionHandle, "Skill");
        _sourceLevel_Slot = _registry.IndexOfField(_collectionHandle, "Source_Level");
        _unknown1_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_1");
        _unknown2_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_2");
        _unknown3_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_3");
        _unknown4_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_4");
        _unknown5_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_5");
        _unknown6_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_6");
        _unknown7_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_7");
        _unknown8_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_8");
        _unknown9_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_9");
        _unknown10_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_10");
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
                DebugLog.Write(LogChannel.Opcodes, "HandleSkillComplete_V2:  No RootGate", LogLevel.Error);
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
    // Extracts OP_SkillComplete_V2 against the active patch and builds a display tree: a root node for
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



        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleSkillComplete_V2:  No RootGate", LogLevel.Error);
                return root;
            }

            SpawnId targetId = (SpawnId)_extractor.GetUIntAt(_targetId_Slot);
            SpawnId sourceId = (SpawnId)_extractor.GetUIntAt(_sourceId_Slot);
            SpellId spellId = (SpellId)_extractor.GetUIntAt(_spellId_Slot);
            float rawHeading = _extractor.GetFloatAt(_heading_Slot);
            float headingDeg = (rawHeading / 512.0f) * 360.0f;
            EQSkill skillId = (EQSkill)_extractor.GetUIntAt(_skill_Slot);

            string targetName = ZoneRepository.Instance.LookupSpawnName(zoneId, targetId);
            string sourceName = ZoneRepository.Instance.LookupSpawnName(zoneId, sourceId);

            FieldNodes.AddLabeledNode(_extractor, _targetId_Slot, "Target: " + targetName + " (" +
                    targetId + ", 0x" + targetId.Value.ToString("X4") + ")", root);

            FieldNodes.AddLabeledNode(_extractor, _sourceId_Slot, "Source: " + sourceName + " (" +
                    sourceId + ", 0x" + sourceId.Value.ToString("X4") + ")", root);

            FieldNodes.AddLabeledNode(_extractor, _skill_Slot, "Skill: " + Skills.GetSkillName(skillId), root);

            string spellName = SpellCatalog.Instance.GetSpellName(spellId);
            FieldNodes.AddLabeledNode(_extractor, _spellId_Slot, "Spell: " + spellName + " (" +
                spellId + ", 0x" + spellId.Value.ToString("X4") + ")", root);

            FieldNodes.AddUIntNode(_extractor, _sourceLevel_Slot, "Source Level", root, "D");
            FieldNodes.AddLabeledNode(_extractor, _heading_Slot, "Heading: " + headingDeg + " deg.", root);

            FieldNodes.AddUIntNode(_extractor, _unknown1_Slot, "Unknown 1", root, "?");
            FieldNodes.AddFloatNode(_extractor, _unknown2_Slot, "Unknown 2", root);
            FieldNodes.AddFloatNode(_extractor, _unknown3_Slot, "Unknown 3", root);
            FieldNodes.AddUIntNode(_extractor, _unknown4_Slot, "Unknown 4", root, "?");
            FieldNodes.AddUIntNode(_extractor, _unknown5_Slot, "Unknown 5", root, "?");
            FieldNodes.AddUIntNode(_extractor, _unknown6_Slot, "Unknown 6", root, "?");
            FieldNodes.AddUIntNode(_extractor, _unknown7_Slot, "Unknown 7", root, "?");
            FieldNodes.AddUIntNode(_extractor, _unknown8_Slot, "Unknown 8", root, "?");
            FieldNodes.AddUIntNode(_extractor, _unknown9_Slot, "Unknown 9", root, "?");
            FieldNodes.AddUIntNode(_extractor, _unknown10_Slot, "Unknown 10", root, "?");
        }
        finally
        {
            _extractor.Release();
        }

        root.Text = "SkillComplete_V2";
        return root;
    }
}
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
// HandleSkillComplete_V1
//
// Handles OP_SkillComplete_V1 messages.  
///////////////////////////////////////////////////////////////////////////////////////////////
public class HandleSkillComplete_V1 : OpcodeHandler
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

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleSkillComplete_V1 (constructor)
    //
    // Resolves the wire opcode and loads the field definitions for OP_SkillComplete_V1 from
    // the current patch via GlassContext.FieldExtractor and GlassContext.CurrentPatchLevel.
    // Caches the index of each field the handler reads so the hot path can access the bag
    // by integer index without name lookup.
    //
    // If the current patch does not define OP_SkillComplete_V1, GetOpcodeValue returns 0 and
    // the handler is effectively disabled — OpcodeDispatch refuses to register handlers
    // with a zero opcode, so this handler simply will not receive packets.  All field
    // index lookups resolve to -1 in that case but are never consulted.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public HandleSkillComplete_V1(PatchLevel patchLevel)
        : base(patchLevel, "OP_SkillComplete_V1")
    {
        _opcodeHandled = _registry.GetBaseOpcode(_patchLevel, _opcodeName);
        if (_opcodeHandled == PatchOpcode.None)
        {
            // happens when replaying captures before the opcode was added
            return;
        }

        _collectionHandle = _registry.GetCollectionHandle(_patchLevel, "OP_SkillComplete_V1");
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
                DebugLog.Write(LogChannel.Opcodes, "HandleSkillComplete_V1:  No RootGate", LogLevel.Error);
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
    // Extracts OP_SkillComplete_V1 against the active patch and builds a display tree: a root node for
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
                DebugLog.Write(LogChannel.Opcodes, "HandleSkillComplete_V1:  No RootGate", LogLevel.Error);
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
            string skillName = Skills.GetSkillName(skillId);

            FieldNodes.AddLabeledNode(_extractor, _targetId_Slot, "Target: " + targetName + " (" +
                    targetId + ", 0x" + targetId.Value.ToString("X4") + ")", root);

            FieldNodes.AddLabeledNode(_extractor, _sourceId_Slot, "Source: " + sourceName + " (" +
                    sourceId + ", 0x" + sourceId.Value.ToString("X4") + ")", root);

            FieldNodes.AddLabeledNode(_extractor, _skill_Slot, "Skill: " + skillName, root);

            string spellName = SpellCatalog.Instance.GetSpellName(spellId);
            FieldNodes.AddLabeledNode(_extractor, _spellId_Slot, "Spell: " + spellName + " (" +
                spellId + ", 0x" + spellId.Value.ToString("X4") + ")", root);

            FieldNodes.AddUIntNode(_extractor, _sourceLevel_Slot, "Source Level", root, "D");
            FieldNodes.AddLabeledNode(_extractor, _heading_Slot, "Heading: " + headingDeg + " deg.", root);

            FieldNodes.AddUIntNode(_extractor, _unknown1_Slot, "Unknown 1", root, "?");
            FieldNodes.AddFloatNode(_extractor, _unknown2_Slot, "Unknown 2", root);
            FieldNodes.AddFloatNode(_extractor, _unknown3_Slot, "Unknown 3", root);
            FieldNodes.AddUIntNode(_extractor, _unknown4_Slot, "Unknown 4", root, "?");

            if (skillId == EQSkill.Spells)
            {
                root.Text = "SkillComplete V1 (" + sourceName + " casts " + spellName + " on " + targetName + ")";
            }
            else
            {
                root.Text = "SkillComplete V1 (" + sourceName + " " + skillName + " on " + targetName + ")";
            }
        }
        finally
        {
            _extractor.Release();
        }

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
        switch (data.Length)
        {
            case 64:
                return 1;

            case 88:
                return 2;
        }

        return 0;
    }
}
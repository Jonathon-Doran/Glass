using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Signals;
using Glass.Data.Models;
using Glass.Data.Reference;
using Glass.Data.Repositories;
using Glass.Network.Protocol;
using Glass.Network.Protocol.Fields;
using Glass.World;


namespace Glass.Network.Handlers;

///////////////////////////////////////////////////////////////////////////////////////////////
// HandleCombatAbility
//
// Handles OP_CombatAbility messages.  
///////////////////////////////////////////////////////////////////////////////////////////////
public class HandleCombatAbility : OpcodeHandler
{
    private readonly CollectionHandle _collectionHandle;
    private readonly GateDefinitionHandle _top_level_gate;

    private readonly SlotId _spawnId_Slot;
    private readonly SlotId _skill_Slot;
    private readonly SlotId _unknown_1_Slot;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleCombatAbility (constructor)
    //
    // Resolves the wire opcode and loads the field definitions for OP_CombatAbility from
    // the current patch via GlassContext.FieldExtractor and GlassContext.CurrentPatchLevel.
    // Caches the index of each field the handler reads so the hot path can access the bag
    // by integer index without name lookup.
    //
    // If the current patch does not define OP_CombatAbility, GetOpcodeValue returns 0 and
    // the handler is effectively disabled — OpcodeDispatch refuses to register handlers
    // with a zero opcode, so this handler simply will not receive packets.  All field
    // index lookups resolve to -1 in that case but are never consulted.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public HandleCombatAbility(PatchLevel patchLevel)
        : base(patchLevel, "OP_CombatAbility")
    {
        _opcodeHandled = _registry.GetBaseOpcode(_patchLevel, _opcodeName);
        if (_opcodeHandled == PatchOpcode.None)
        {
            // happens when replaying captures before the opcode was added
            return;
        }

        _collectionHandle = _registry.GetCollectionHandle(_patchLevel, "OP_CombatAbility");
        _top_level_gate = _registry.GetOpcodeGateDefinition(_opcodeHandled);

        _spawnId_Slot = _registry.IndexOfField(_collectionHandle, "Spawn_ID");
        _skill_Slot = _registry.IndexOfField(_collectionHandle, "Skill");
        _unknown_1_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_1");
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
            case SoeConstants.StreamId.StreamClientToZone:
                HandleClientToZone(data, metadata);
                break;
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleClientToZone
    //
    // Processes zone-to-client traffic
    //
    // data:      The application payload
    // metadata:  Packet metadata (timestamp, source/dest)
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void HandleClientToZone(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        uint spawnId;
        uint skillId;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleCombatAbility:  No RootGate", LogLevel.Error);
                return;
            }

            spawnId = _extractor.GetUIntAt(_spawnId_Slot);
            skillId = _extractor.GetUIntAt(_skill_Slot);

        }
        finally
        {
            _extractor.Release();
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Describe
    //
    // Extracts OP_CombatAbility against the active patch and builds a display tree: a root node for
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
        string skillName;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleCombatAbility:  No RootGate", LogLevel.Error);
                return root;
            }

            SpawnId spawnId = (SpawnId)_extractor.GetUIntAt(_spawnId_Slot);
            EQSkill skillId = (EQSkill)_extractor.GetUIntAt(_skill_Slot);

            targetName = ZoneRepository.Instance.LookupSpawnName(zoneId, spawnId);
            skillName = Skills.GetSkillName(skillId);

            FieldNodes.AddLabeledNode(_extractor, _spawnId_Slot, "Target: " + targetName + " (" +
                    spawnId + ", 0x" + spawnId.Value.ToString("X4") + ")", root);

            FieldNodes.AddLabeledNode(_extractor, _skill_Slot, "Skill: " + skillName + " (" +
                    ((uint)skillId).ToString() + ", 0x" + ((uint)skillId).ToString("X4") + ")", root);

            FieldNodes.AddUIntNode(_extractor, _unknown_1_Slot, "Unknown 1", root, "D");
        }
        finally
        {
            _extractor.Release();
        }

        root.Text = "CombatAbility (" + skillName + " performed on " + targetName + ")";
            
        return root;
    }
}
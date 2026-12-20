using Glass.Agents.Healing;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Data.Reference;
using Glass.Data.Repositories;
using Glass.Network.Protocol;
using Glass.Network.Protocol.Fields;
using Glass.World;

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
    private readonly SlotId _adjustedHealAmt_Slot;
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
        _adjustedHealAmt_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_1");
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
    // Reads a heal message and passes the target, caster, spell, amount healed, the two unknown
    // fields and the time to the healing coordinator.  Only a message whose destination is the
    // target, or the target's owner for a companion, is processed; a target with no entity is
    // ignored.  The caster is passed as its EntityId, which is None when the caster has no entity.
    //
    // data:      The application payload
    // metadata:  Packet metadata (timestamp, source/dest)
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void HandleZoneToClient(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        EntityId target = EntityId.None;
        EntityId caster = EntityId.None;
        SpellId spellId;
        uint amountHealed;
        uint adjustedAmtHealed;
        uint unknown2;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleHeal.HandleZoneToClient: no root gate", LogLevel.Error);
                return;
            }

            SpawnId targetId = (SpawnId)_extractor.GetUIntAt(_target_Slot);
            SpawnId casterId = (SpawnId)_extractor.GetUIntAt(_caster_Slot);
            spellId = (SpellId)_extractor.GetUIntAt(_spellId_Slot);
            amountHealed = _extractor.GetUIntAt(_amountHealed_Slot);
            adjustedAmtHealed = _extractor.GetUIntAt(_adjustedHealAmt_Slot);
            unknown2 = _extractor.GetUIntAt(_unknown2_Slot);

            if (metadata.Session == null)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleHeal.HandleZoneToClient: no session for target 0x"
                    + targetId.Value.ToString("X4") + "; not passed", LogLevel.Warn);
                return;
            }

            ZoneId zoneId = metadata.Session.ZoneId;
            Entity? targetEntity = ZoneRepository.Instance.LookupEntity(zoneId, targetId);
            if (targetEntity == null || IsDestination(targetEntity, metadata) == false)
            {
                return;
            }

            target = targetEntity.EntityId;
            caster = ZoneRepository.Instance.ResolveEntityId(zoneId, casterId);

            DebugLog.Write(LogChannel.Opcodes, "HandleHeal.HandleZoneToClient: '" + targetEntity.Name + "' healed by "
                + ZoneRepository.Instance.LookupSpawnName(zoneId, casterId) + " for " + amountHealed + ", spell "
                + spellId + ", adjusted amount " + adjustedAmtHealed + ", unknown2 " + unknown2, defaultLoglevel);
        }
        finally
        {
            _extractor.Release();
        }

        HealingCoordinator.Instance.OnHeal(target, caster, spellId, amountHealed, adjustedAmtHealed, unknown2,
            metadata.Timestamp);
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
            FieldNodes.AddUIntNode(_extractor, _amountHealed_Slot, "Amount Healed", root, "D");
            amountHealed = FieldNodes.AddUIntNode(_extractor, _adjustedHealAmt_Slot, "Adjusted Amount", root, "D");

            string spellName = SpellCatalog.Instance.GetSpellName(spellId);
            FieldNodes.AddLabeledNode(_extractor, _spellId_Slot, "Spell: " + spellName + " (" +
                spellId + ", 0x" + spellId.Value.ToString("X4") + ")", root);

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
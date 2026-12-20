using Glass.Agents.Healing;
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
// HandleDamage
//
// Handles OP_Death messages.  
///////////////////////////////////////////////////////////////////////////////////////////////
public class HandleDamage : OpcodeHandler
{
    private readonly CollectionHandle _collectionHandle;
    private readonly GateDefinitionHandle _top_level_gate;
    private bool DataLogDamage = false;

    private readonly SlotId _targetId_Slot;
    private readonly SlotId _attackerId_Slot;
    private readonly SlotId _damage_Slot;
    private readonly SlotId _flags_Slot;
    private readonly SlotId _spellId_Slot;
    private readonly SlotId _attackerLevel_Slot;
    private readonly SlotId _unknown1_Slot;
    private readonly SlotId _heading_Slot;
    private readonly SlotId _skill_Slot;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleDamage (constructor)
    //
    // Resolves the wire opcode and loads the field definitions for OP_Damage from
    // the current patch via GlassContext.FieldExtractor and GlassContext.CurrentPatchLevel.
    // Caches the index of each field the handler reads so the hot path can access the bag
    // by integer index without name lookup.
    //
    // If the current patch does not define OP_Damage, GetOpcodeValue returns 0 and
    // the handler is effectively disabled — OpcodeDispatch refuses to register handlers
    // with a zero opcode, so this handler simply will not receive packets.  All field
    // index lookups resolve to -1 in that case but are never consulted.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public HandleDamage(PatchLevel patchLevel)
        : base(patchLevel, "OP_Damage")
    {
        _opcodeHandled = _registry.GetBaseOpcode(_patchLevel, _opcodeName);
        if (_opcodeHandled == PatchOpcode.None)
        {
            // happens when replaying captures before the opcode was added
            return;
        }

        _collectionHandle = _registry.GetCollectionHandle(_patchLevel, "OP_Damage");
        _top_level_gate = _registry.GetOpcodeGateDefinition(_opcodeHandled);

        _targetId_Slot = _registry.IndexOfField(_collectionHandle, "TargetSpawn");
        _attackerId_Slot = _registry.IndexOfField(_collectionHandle, "AttackerSpawn");
        _damage_Slot = _registry.IndexOfField(_collectionHandle, "Damage");
        _flags_Slot = _registry.IndexOfField(_collectionHandle, "Flags");
        _spellId_Slot = _registry.IndexOfField(_collectionHandle, "SpellId");
        _attackerLevel_Slot = _registry.IndexOfField(_collectionHandle, "AttackerLevel");
        _unknown1_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_1");
        _heading_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_2");
        _skill_Slot = _registry.IndexOfField(_collectionHandle, "Skill");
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
    // Reads a damage message and passes the target, the attacker and the time to the healing
    // coordinator.  Only a message whose destination is the target, or the target's owner for a
    // companion, is processed; a target with no entity is ignored.  The attacker is passed as its
    // EntityId, which is None when the attacker has no entity.
    //
    // data:      The application payload
    // metadata:  Packet metadata
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void HandleZoneToClient(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        EntityId target = EntityId.None;
        EntityId attacker = EntityId.None;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleDamage.HandleZoneToClient: no root gate", LogLevel.Error);
                return;
            }

            SpawnId targetId = (SpawnId)_extractor.GetUIntAt(_targetId_Slot);
            SpawnId attackerId = (SpawnId)_extractor.GetUIntAt(_attackerId_Slot);
            int damage = _extractor.GetIntAt(_damage_Slot);
            uint flags = _extractor.GetUIntAt(_flags_Slot);
            SpellId spellId = (SpellId) _extractor.GetUIntAt(_spellId_Slot);
            EQSkill skillId = (EQSkill)_extractor.GetUIntAt(_skill_Slot);

            if (metadata.Session == null)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleDamage.HandleZoneToClient: no session for target "
                    + targetId + "; not recorded", LogLevel.Warn);
                return;
            }

            ZoneId zoneId = metadata.Session.ZoneId;
            Entity? targetEntity = ZoneRepository.Instance.LookupEntity(zoneId, targetId);
            if (targetEntity == null || IsDestination(targetEntity, metadata) == false)
            {
                return;
            }

            target = targetEntity.EntityId;
            attacker = ZoneRepository.Instance.ResolveEntityId(zoneId, attackerId);

            string targetName = targetEntity.Name;
            string attackerName = ZoneRepository.Instance.LookupSpawnName(zoneId, attackerId);

            DebugLog.Write(LogChannel.Opcodes, "HandleDamage.HandleZoneToClient: " + attackerName + " damaged '"
                + targetName + "' for " + damage + ", flags 0x" + flags.ToString("X2") + ", spell " + spellId
                + ", skill 0x" + ((uint)skillId).ToString("X4"), LogLevel.Trace);

            if (DataLogDamage)
            {
                DebugLog.Write(LogChannel.DataLogging, "DMG," + metadata.MessageId + ","
                    + metadata.Timestamp.ToString("HH:mm:ss.fff") + "," + zoneId + ","
                    + "0x" + targetId.Value.ToString("X4") + "," + targetName + ","
                    + "0x" + attackerId.Value.ToString("X4") + "," + attackerName + ","
                    + metadata.CharacterName + "," + damage + ",0x" + flags.ToString("X2") + "," + spellId
                    + ",0x" + ((uint)skillId).ToString("X4"), LogLevel.Info);
            }

            if ((flags & 0x10) != 0)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleDamage.HandleZoneToClient: " + attackerName + " on '"
                    + targetName + "' has flag 0x10 (spell landing), spell " + spellId + "; not passed", LogLevel.Trace);
                return;
            }

            if (spellId == SpellId.None)
            {
                MobRepository.Instance.RecordMeleeOnOurs(attacker, damage, metadata.Timestamp);
            }
            else
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleDamage.HandleZoneToClient: " + attackerName + " on '"
                    + targetName + "' is spell " + spellId + " damage, not recorded as melee", LogLevel.Trace);
            }
        }
        finally
        {
            _extractor.Release();
        }

        if (target.Exists == false)
        {
            return;
        }

        if (attacker.Type == EntityType.Character)
        {
            DebugLog.Write(LogChannel.Opcodes, "HandleDamage.HandleZoneToClient: target " + target + " and attacker "
                + attacker + " are both our characters, not passed.", LogLevel.Trace);
            return;
        }

        HealingCoordinator.Instance.OnDamage(target, attacker, metadata.Timestamp);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Describe
    //
    // Extracts OP_Damage against the active patch and builds a display tree: a root node for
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
        string attackerName;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleDeath:  No RootGate", LogLevel.Error);
                return root;
            }

            SpawnId targetId = (SpawnId)_extractor.GetUIntAt(_targetId_Slot);
            SpawnId attackerId = (SpawnId)_extractor.GetUIntAt(_attackerId_Slot);
            int damage = _extractor.GetIntAt(_damage_Slot);
            SpellId spellId = (SpellId) _extractor.GetUIntAt(_spellId_Slot);
            float unknown_1 = _extractor.GetFloatAt(_unknown1_Slot);
            EQSkill skillId = (EQSkill)_extractor.GetUIntAt(_skill_Slot);

            targetName = ZoneRepository.Instance.LookupSpawnName(zoneId, targetId);
            attackerName = ZoneRepository.Instance.LookupSpawnName(zoneId, attackerId);

            FieldNodes.AddLabeledNode(_extractor, _targetId_Slot, "Target: " + targetName + " (" +
                    targetId + ", 0x" + targetId.Value.ToString("X4") + ")", root);

            FieldNodes.AddLabeledNode(_extractor, _attackerId_Slot, "Attacker: " + attackerName + " (" +
                    attackerId + ", 0x" + attackerId.Value.ToString("X4") + ")", root);
            FieldNodes.AddIntNode(_extractor, _damage_Slot, "Damage", root, "D");
            FieldNodes.AddUIntNode(_extractor, _flags_Slot, "Flags", root, "X2");
            string spellName = SpellCatalog.Instance.GetSpellName(spellId);
            FieldNodes.AddLabeledNode(_extractor, _spellId_Slot, "Spell: " + spellName + " (" + ((int) (spellId.Value)).ToString() + ")", root);
            FieldNodes.AddUIntNode(_extractor, _attackerLevel_Slot, "Attacker Level", root, "D");
            FieldNodes.AddFloatNode(_extractor, _unknown1_Slot, "Unknown 1", root, "F2");

            float heading = _extractor.GetFloatAt(_heading_Slot) / 512.0f * 360.0f;
            FieldNodes.AddLabeledNode(_extractor, _heading_Slot, "Attacker Heading: " + heading.ToString("F2") + " deg", root);
            string skillName = Skills.GetSkillName(skillId);
            FieldNodes.AddLabeledNode(_extractor, _skill_Slot, "Skill: " + skillName + 
                " (0x" + ((uint)skillId).ToString("X4") + ")", root);
        }
        finally
        {
            _extractor.Release();
        }

        root.Text = "Damage (" + targetName + ")";
        return root;
    }
}

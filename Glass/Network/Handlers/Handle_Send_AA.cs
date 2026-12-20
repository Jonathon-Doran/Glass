///////////////////////////////////////////////////////////////////////////////////////////////
// HandleSend_AA
//
// Handles OP_Send_AA messages.  
///////////////////////////////////////////////////////////////////////////////////////////////
using Accessibility;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Data.Reference;
using Glass.Data.Repositories;
using Glass.Network.Handlers;
using Glass.Network.Protocol;
using Glass.Network.Protocol.Fields;
using System.Xml.Linq;
using static System.Net.Mime.MediaTypeNames;

public class HandleSend_AA : OpcodeHandler
{
    private readonly CollectionHandle _collectionHandle;
    private readonly GateDefinitionHandle _top_level_gate;

    private readonly SlotId _AA_ID_Slot;
    private readonly SlotId _Upper_Hotkey_Slot;
    private readonly SlotId _Lower_Hotkey_Slot;
    private readonly SlotId _Name_Slot;
    private readonly SlotId _Desc_Slot;
    private readonly SlotId _Required_Level_Slot;
    private readonly SlotId _Cost_Slot;
    private readonly SlotId _Alt_Activate_Slot;
    private readonly SlotId _Rank_Slot;
    private readonly SlotId _Spell_ID_Slot;
    private readonly SlotId _Total_Ranks_Slot;
    private readonly SlotId _Previous_ID_Slot;
    private readonly SlotId _Next_ID_Slot;
    private readonly SlotId _Points_Spent_Slot;
    private readonly SlotId _Timer_Slot;
    private readonly SlotId _Cooldown_Slot; 

    // Effect Slots
    private readonly SlotId _SPA_ID_Slot;
    private readonly SlotId _Base_Slot;
    private readonly SlotId _Unknown_1_Slot;
    private readonly SlotId _Unknown_2_Slot;
    private readonly SlotId _Unknown_3_Slot;
    private readonly SlotId _Unknown_4_Slot;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleSend_AA (constructor)
    //
    // Resolves the opcode and caches the field slots this handler reads.
    //
    // patchLevel:  The patch level this handler decodes against.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public HandleSend_AA(PatchLevel patchLevel)
        : base(patchLevel, "OP_Send_AA")
    {
        _opcodeHandled = _registry.GetBaseOpcode(_patchLevel, _opcodeName);

        if (_opcodeHandled == PatchOpcode.None)
        {
            // happens when replaying captures before the opcode was added
            return;
        }

        _collectionHandle = _registry.GetCollectionHandle(_patchLevel, "Send_AA");
        _top_level_gate = _registry.GetOpcodeGateDefinition(_opcodeHandled);

        _AA_ID_Slot = _registry.IndexOfField(_collectionHandle, "ID");
        _Upper_Hotkey_Slot = _registry.IndexOfField(_collectionHandle, "Upper_Hotkey_SID");
        _Lower_Hotkey_Slot = _registry.IndexOfField(_collectionHandle, "Lower_Hotkey_SID");
        _Name_Slot = _registry.IndexOfField(_collectionHandle, "Name_SID");
        _Desc_Slot = _registry.IndexOfField(_collectionHandle, "Desc_SID");
        _Required_Level_Slot = _registry.IndexOfField(_collectionHandle, "Required_Level");
        _Cost_Slot = _registry.IndexOfField(_collectionHandle, "Cost");
        _Alt_Activate_Slot = _registry.IndexOfField(_collectionHandle, "Alt_Activate");
        _Rank_Slot = _registry.IndexOfField(_collectionHandle, "Rank");
        _Spell_ID_Slot = _registry.IndexOfField(_collectionHandle, "Spell_ID");
        _Total_Ranks_Slot = _registry.IndexOfField(_collectionHandle, "Total_Ranks");
        _Previous_ID_Slot = _registry.IndexOfField(_collectionHandle, "Previous_ID");
        _Next_ID_Slot = _registry.IndexOfField(_collectionHandle, "Next_ID");
        _Points_Spent_Slot = _registry.IndexOfField(_collectionHandle, "Points_Spent");
        _Timer_Slot = _registry.IndexOfField(_collectionHandle, "Timer_ID");
        _Cooldown_Slot = _registry.IndexOfField(_collectionHandle, "Cooldown");

        CollectionHandle effectsCollection = _registry.GetCollectionHandle(_patchLevel, "AA_Effects");
        _SPA_ID_Slot = _registry.IndexOfField(effectsCollection, "SPA_ID");
        _Base_Slot = _registry.IndexOfField(effectsCollection, "Base");
        _Unknown_1_Slot = _registry.IndexOfField(effectsCollection, "Unknown_1");
        _Unknown_2_Slot = _registry.IndexOfField(effectsCollection, "Unknown_2");
        _Unknown_3_Slot = _registry.IndexOfField(effectsCollection, "Unknown_3");
        _Unknown_4_Slot = _registry.IndexOfField(effectsCollection, "Unknown_4");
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
    // Processes a zone-to-client Send_AA packet.  The payload is extracted into an AARecord and
    // the record is given to the AA repository to store.  A payload that yields no record is
    // logged and dropped.
    //
    // data:      The application payload.
    // metadata:  Packet metadata (timestamp, source/dest).
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void HandleZoneToClient(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        AARecord? record = BuildAARecord(data);
        if (record == null)
        {
            DebugLog.Write(LogChannel.Opcodes, "HandleSend_AA.HandleZoneToClient: no record could be built " +
                "from the payload; message dropped.", LogLevel.Error);
            return;
        }

        bool written = AARepository.Instance.Store(record);
        DebugLog.Write(LogChannel.Opcodes, "HandleSend_AA.HandleZoneToClient: AA " + record.Id + " '" + record.Name +
            "' rank " + record.Rank + " of " + record.TotalRanks + " given to the repository, written " + written + ".",
            LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Describe
    //
    // Extracts OP_Tracking V2 against the active patch and builds a display tree.  The top-level
    // Once gate yields the single Tracking_V2 bag, whose tracking_entries slot holds the Times gate
    // over the per-target entries.  A root node is built with one child node per entry, each
    // carrying that entry's name, spawn id, and level with their payload byte ranges.
    //
    // data:      The application payload.
    // metadata:  Packet metadata (timestamp, source/dest).
    //
    // Returns:   The root FieldDisplayNode.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public override FieldDisplayNode Describe(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        ZoneId zoneId = GlassContext.SessionRegistry.ZoneFromMetadata(metadata);
        FieldDisplayNode root = new FieldDisplayNode();

        string Name;
        uint ID = 0;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleSend_AA:  No RootGate", LogLevel.Error);
                return root;
            }
            int Name_SID = _extractor.GetIntAt(_Name_Slot);
            Name = DbStringGateway.Instance.LookupString(DbStringType.AAName, (uint) Name_SID);

            ID = FieldNodes.AddUIntNode(_extractor, _AA_ID_Slot, "ID", root, "?");
            FieldNodes.AddDbStringNode(_extractor, _Name_Slot, DbStringType.AAName, "Name", root);
            FieldNodes.AddDbStringNode(_extractor, _Desc_Slot, DbStringType.AADescription, "Description", root);
            FieldNodes.AddDbStringNode(_extractor, _Upper_Hotkey_Slot, DbStringType.AAName, "Upper Hotkey", root);
            FieldNodes.AddDbStringNode(_extractor, _Lower_Hotkey_Slot, DbStringType.AAName, "Lower Hotkey", root);
            FieldNodes.AddUIntNode(_extractor, _Required_Level_Slot, "Required Level", root, "D");
            FieldNodes.AddIntNode(_extractor, _Spell_ID_Slot, "Spell ID", root, "D");
            FieldNodes.AddUIntNode(_extractor, _Alt_Activate_Slot, "Alt Activate", root, "D");
            FieldNodes.AddUIntNode(_extractor, _Timer_Slot, "Timer #", root, "D");
            uint cooldown = _extractor.GetUIntAt(_Cooldown_Slot);
            FieldNodes.AddLabeledNode(_extractor, _Cooldown_Slot, "Cooldown: " + AARecord.FormatCooldown(cooldown), root);

            FieldNodes.AddUIntNode(_extractor, _Rank_Slot, "Rank", root, "D");
            FieldNodes.AddUIntNode(_extractor, _Total_Ranks_Slot, "Total Ranks", root, "D");
            FieldNodes.AddIntNode(_extractor, _Previous_ID_Slot, "Previous ID", root, "D");
            FieldNodes.AddIntNode(_extractor, _Next_ID_Slot, "Next ID", root, "D");
            FieldNodes.AddUIntNode(_extractor, _Points_Spent_Slot, "Points Spent", root, "D");
            FieldNodes.AddUIntNode(_extractor, _Cost_Slot, "Cost", root, "D");

            SlotId effectsSlot = _registry.IndexOfField(_collectionHandle, "Effects_Gate");

            if (_extractor.IsPresent(effectsSlot) == false)
            {
                DebugLog.Write(LogChannel.Opcodes,
                    "Handle_Send_AA.Describe: no effects gate present", LogLevel.Warn);
                root.Text = "SendAA";
                return root;
            }

            GateHandle effectsGate = _extractor.GetGateAt(effectsSlot);
            if (effectsGate.Exists == false)
            {
                DebugLog.Write(LogChannel.Opcodes,
                    "HandleSendAA.Describe: effects present but no gate", LogLevel.Warn);
                root.Text = "SendAA";
                return root;
            }

            uint bagCount = _extractor.BagCount(effectsGate);

            for (uint bagIndex = 0; bagIndex < bagCount; bagIndex++)
            {
                _extractor.EnterGate(effectsGate, bagIndex);

                FieldDisplayNode entryNode = new FieldDisplayNode("Effect " + (bagIndex + 1));
                root.AddChild(entryNode);

                FieldNodes.AddUIntNode(_extractor, _SPA_ID_Slot, "SPA ID", entryNode, "?");
                FieldNodes.AddUIntNode(_extractor, _Base_Slot, "Base", entryNode, "?");
                FieldNodes.AddUIntNode(_extractor, _Unknown_1_Slot, "Unknown 1", entryNode, "?");
                FieldNodes.AddUIntNode(_extractor, _Unknown_2_Slot, "Unknown 2", entryNode, "?");
                FieldNodes.AddUIntNode(_extractor, _Unknown_3_Slot, "Unknown 3", entryNode, "?");
                FieldNodes.AddUIntNode(_extractor, _Unknown_4_Slot, "Unknown 4", entryNode, "?");
            }
        }
        finally
        {
            _extractor.Release();
        }
        root.Text = "AA: " + Name + " (" + ID + ")";
        return root;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // BuildAARecord
    //
    // Extracts one Send_AA payload into an AARecord.  The name and description text are read from
    // the stored database strings by the payload's name and description string ids.  A negative
    // string id means the payload carries no string and leaves that text empty.  A string id with
    // no stored string gives the text "unknown".  One AAEffect is built for each entry of the
    // effects gate.
    //
    // data:     The application payload.
    //
    // Returns:  The record, or null when the payload has no root gate.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private AARecord? BuildAARecord(ReadOnlySpan<byte> data)
    {
        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleSend_AA.BuildAARecord: no root gate.", LogLevel.Error);
                return null;
            }

            AARecord record = new AARecord();
            record.Id = (AAId)_extractor.GetUIntAt(_AA_ID_Slot);
            record.RequiredLevel = _extractor.GetUIntAt(_Required_Level_Slot);
            record.Cost = _extractor.GetUIntAt(_Cost_Slot);
            record.AltActivate = _extractor.GetUIntAt(_Alt_Activate_Slot);
            record.Timer = _extractor.GetUIntAt(_Timer_Slot);
            record.Cooldown = _extractor.GetUIntAt(_Cooldown_Slot);
            record.Rank = _extractor.GetUIntAt(_Rank_Slot);
            record.TotalRanks = _extractor.GetUIntAt(_Total_Ranks_Slot);
            record.PreviousRankId = (AAId)(uint)_extractor.GetIntAt(_Previous_ID_Slot);
            record.NextRankId = (AAId)(uint)_extractor.GetIntAt(_Next_ID_Slot);
            record.PointsSpent = _extractor.GetUIntAt(_Points_Spent_Slot);
            record.SpellId = (SpellId)(uint)_extractor.GetIntAt(_Spell_ID_Slot);

            int nameSid = _extractor.GetIntAt(_Name_Slot);
            if (nameSid < 0)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleSend_AA.BuildAARecord: AA " + record.Id +
                    " carries no name string id.", LogLevel.Warn);
            }
            else
            {
                record.Name = DbStringGateway.Instance.LookupString(DbStringType.AAName, (uint)nameSid);
                DebugLog.Write(LogChannel.Opcodes, "HandleSend_AA.BuildAARecord: AA " + record.Id +
                    " name string id " + nameSid + " is '" + record.Name + "'.", LogLevel.Trace);
            }

            int descSid = _extractor.GetIntAt(_Desc_Slot);
            if (descSid < 0)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleSend_AA.BuildAARecord: AA " + record.Id +
                    " carries no description string id.", LogLevel.Warn);
            }
            else
            {
                record.Description = DbStringGateway.Instance.LookupString(DbStringType.AADescription, (uint)descSid);
                DebugLog.Write(LogChannel.Opcodes, "HandleSend_AA.BuildAARecord: AA " + record.Id +
                    " description string id " + descSid + " read, " + record.Description.Length + " characters.",
                    LogLevel.Trace);
            }

            SlotId effectsSlot = _registry.IndexOfField(_collectionHandle, "Effects_Gate");
            if (_extractor.IsPresent(effectsSlot) == false)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleSend_AA.BuildAARecord: AA " + record.Id +
                    " has no effects gate.", LogLevel.Trace);
                return record;
            }

            GateHandle effectsGate = _extractor.GetGateAt(effectsSlot);
            if (effectsGate.Exists == false)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleSend_AA.BuildAARecord: AA " + record.Id +
                    " effects slot is present but holds no gate.", LogLevel.Warn);
                return record;
            }

            uint bagCount = _extractor.BagCount(effectsGate);
            for (uint bagIndex = 0; bagIndex < bagCount; bagIndex++)
            {
                _extractor.EnterGate(effectsGate, bagIndex);

                AAEffect effect = new AAEffect();
                effect.Spa = (SPAId)_extractor.GetUIntAt(_SPA_ID_Slot);
                effect.Base = unchecked((int)_extractor.GetUIntAt(_Base_Slot));
                effect.Unknown_1 = _extractor.GetUIntAt(_Unknown_1_Slot);
                effect.Unknown_2 = _extractor.GetUIntAt(_Unknown_2_Slot);
                effect.Unknown_3 = _extractor.GetUIntAt(_Unknown_3_Slot);
                effect.Slot = _extractor.GetUIntAt(_Unknown_4_Slot);
                record.Effects.Add(effect);
            }

            DebugLog.Write(LogChannel.Opcodes, "HandleSend_AA.BuildAARecord: built AA " + record.Id + " '" +
                record.Name + "' with " + record.Effects.Count + " effects.", LogLevel.Trace);
            return record;
        }
        finally
        {
            _extractor.Release();
        }
    }
}
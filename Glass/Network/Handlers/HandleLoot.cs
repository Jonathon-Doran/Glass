using Glass.Core;
using Glass.Core.Logging;
using Glass.Data.Reference;
using Glass.Data.Repositories;
using Glass.Network.Protocol;
using Glass.Network.Protocol.Fields;

namespace Glass.Network.Handlers;

///////////////////////////////////////////////////////////////////////////////////////////////
// HandleLoot
//
// Handles OP_Loot messages.  
///////////////////////////////////////////////////////////////////////////////////////////////
public class HandleLoot : OpcodeHandler
{
    private readonly CollectionHandle _collectionHandle;
    private readonly GateDefinitionHandle _top_level_gate;
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private readonly SlotId _unknown1_Slot;
    private readonly SlotId _killerId_Slot;
    private readonly SlotId _itemCount_Slot;
    private readonly SlotId _mobName_Slot;
    private readonly SlotId _unknown2_Slot;

    // item list
    private readonly SlotId _itemList_Gate_Slot;
    private readonly SlotId _entryQuads_Slot;
    private readonly SlotId _entryName_Slot;
    private readonly SlotId _entryString_Slot;
    private readonly SlotId _entryMask1_Slot;
    private readonly SlotId _entryMask2_Slot;

    private readonly SlotId _entryUnknown1_Slot;
    private readonly SlotId _entryUnknown2_Slot;
    private readonly SlotId _entryUnknown3_Slot;
    private readonly SlotId _entryUnknown4_Slot;
    private readonly SlotId _entryUnknown5_Slot;
    private readonly SlotId _entryUnknown6_Slot;
    private readonly SlotId _entryUnknown7_Slot;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleLoot (constructor)
    //
    // Resolves the wire opcode and loads the field definitions for OP_Loot from
    // the current patch via GlassContext.FieldExtractor and GlassContext.CurrentPatchLevel.
    // Caches the index of each field the handler reads so the hot path can access the bag
    // by integer index without name lookup.
    //
    // If the current patch does not define OP_Loot, GetOpcodeValue returns 0 and
    // the handler is effectively disabled — OpcodeDispatch refuses to register handlers
    // with a zero opcode, so this handler simply will not receive packets.  All field
    // index lookups resolve to -1 in that case but are never consulted.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public HandleLoot(PatchLevel patchLevel)
        : base(patchLevel, "OP_Loot")
    {
        _opcodeHandled = _registry.GetBaseOpcode(_patchLevel, _opcodeName);
        if (_opcodeHandled == PatchOpcode.None)
        {
            // happens when replaying captures before the opcode was added
            return;
        }

        _collectionHandle = _registry.GetCollectionHandle(_patchLevel, "OP_Loot");
        _top_level_gate = _registry.GetOpcodeGateDefinition(_opcodeHandled);

        // header slots
        _killerId_Slot = _registry.IndexOfField(_collectionHandle, "Killer_ID");
        _itemCount_Slot = _registry.IndexOfField(_collectionHandle, "Item_Count");
        _mobName_Slot = _registry.IndexOfField(_collectionHandle, "Mob_Name");
        _unknown1_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_1");
        _unknown2_Slot = _registry.IndexOfField(_collectionHandle, "Unknown_2");

        _itemList_Gate_Slot = _registry.IndexOfField(_collectionHandle, "Item_List");
        CollectionHandle lootEntryCollection = _registry.GetCollectionHandle(_patchLevel, "OP_Loot_Entry");

        // item entry slots
        _entryQuads_Slot = _registry.IndexOfField(lootEntryCollection, "Quads");
        _entryName_Slot = _registry.IndexOfField(lootEntryCollection, "Item_Name");
        _entryString_Slot = _registry.IndexOfField(lootEntryCollection, "Item_String");
        _entryMask1_Slot = _registry.IndexOfField(lootEntryCollection, "Mask_1");
        _entryMask2_Slot = _registry.IndexOfField(lootEntryCollection, "Mask_2");
        _entryUnknown1_Slot = _registry.IndexOfField(lootEntryCollection, "Unknown_1");
        _entryUnknown2_Slot = _registry.IndexOfField(lootEntryCollection, "Unknown_2");
        _entryUnknown3_Slot = _registry.IndexOfField(lootEntryCollection, "Unknown_3");
        _entryUnknown4_Slot = _registry.IndexOfField(lootEntryCollection, "Unknown_4");
        _entryUnknown5_Slot = _registry.IndexOfField(lootEntryCollection, "Unknown_5");
        _entryUnknown6_Slot = _registry.IndexOfField(lootEntryCollection, "Unknown_6");
        _entryUnknown7_Slot = _registry.IndexOfField(lootEntryCollection, "Unknown_7");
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
                DebugLog.Write(LogChannel.Opcodes, "HandleLoot:  No RootGate", LogLevel.Error);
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
    // Extracts OP_Loot against the active patch and builds a display tree: a root node for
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

        string mobName;

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (!rootGate.Exists)
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleLoot:  No RootGate", LogLevel.Error);
                return root;
            }

            GateHandle itemsGate = _extractor.GetGateAt(_itemList_Gate_Slot);
            if (itemsGate.Exists == false)
            {
                DebugLog.Write(LogChannel.Opcodes,
                    "HandleLoot.Describe: No item list gate found", LogLevel.Warn);
                root.Text = "Loot";
                return root;
            }

            // The message includes what I believe to be the killer.  Perhaps it is the looter.
            SpawnId killerId = (SpawnId)_extractor.GetUIntAt(_killerId_Slot);
            string killerName = ZoneRepository.Instance.LookupSpawnName(zoneId, killerId);
            mobName = FieldNodes.AddStringNode(_extractor, _mobName_Slot, data, "Mob", root);

            // unknown 1 is a blob, unknown 2
            FieldNodes.AddUIntNode(_extractor, _unknown2_Slot, "Unknown 2", root, "?");

            uint bagCount = _extractor.BagCount(itemsGate);
            for (uint bagIndex = 0; bagIndex < bagCount; bagIndex++)
            {
                _extractor.EnterGate(itemsGate, bagIndex);
                FieldDisplayNode itemNode = new FieldDisplayNode("Entry " + (bagIndex + 1));
                root.AddChild(itemNode);

                FieldNodes.AddStringNode(_extractor, _entryName_Slot, data, "Item", itemNode);
                FieldNodes.AddStringNode(_extractor, _entryString_Slot, data, "Item String", itemNode);

                FieldDisplayNode quadSubtree = new FieldDisplayNode("Item Quads");
                itemNode.AddChild(quadSubtree);

                ReadOnlySpan<uint> itemQuads = _extractor.GetUIntSpanAt(_entryQuads_Slot);
                for (int index = 0; index < itemQuads.Length; index++)
                {
                    FieldNodes.AddLabeledNode(_extractor, _entryQuads_Slot, "Value " + index + ": 0x" +
                        itemQuads[index].ToString("X8"), quadSubtree);
                }
                FieldNodes.AddBinaryNode(_extractor, _entryMask1_Slot, "Mask 1", itemNode);
                FieldNodes.AddBinaryNode(_extractor, _entryMask2_Slot, "Mask 2", itemNode);
                FieldNodes.AddUIntNode(_extractor, _entryUnknown1_Slot, "Unknown 1", itemNode, "?");
                FieldNodes.AddUIntNode(_extractor, _entryUnknown2_Slot, "Unknown 2", itemNode, "?");
                FieldNodes.AddUIntNode(_extractor, _entryUnknown3_Slot, "Unknown 3", itemNode, "?");
                FieldNodes.AddUIntNode(_extractor, _entryUnknown4_Slot, "Unknown 4", itemNode, "?");
                FieldNodes.AddUIntNode(_extractor, _entryUnknown5_Slot, "Unknown 5", itemNode, "?");
                FieldNodes.AddUIntNode(_extractor, _entryUnknown6_Slot, "Unknown 6", itemNode, "?");
                FieldNodes.AddUIntNode(_extractor, _entryUnknown7_Slot, "Unknown 7", itemNode, "?");
            }
        }
        finally
        {
            _extractor.Release();
        }

        root.Text = "Loot from " + mobName;
        return root;
    }
}
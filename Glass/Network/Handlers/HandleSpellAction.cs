using Glass.Agents.Healing;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Data.Reference;
using Glass.Data.Repositories;
using Glass.Network.Protocol;
using Glass.Network.Protocol.Fields;

namespace Glass.Network.Handlers;

///////////////////////////////////////////////////////////////////////////////////////////////
// HandleSpellAction 
//
// Handles OP_SpellAction  packets.  
///////////////////////////////////////////////////////////////////////////////////////////////
public class HandleSpellAction : OpcodeHandler
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;
    private readonly CollectionHandle _collectionHandle;
    private readonly GateDefinitionHandle _top_level_gate;

    private readonly SlotId _spellGemSlot;
    private readonly SlotId _spellIDSlot;
    private readonly SlotId _actionSlot;

    private readonly HashSet<uint> _unknownActionsReported = new HashSet<uint>();   // unknown actions already logged

    // Action codes
    private const uint MemorizeAction = 1;      // a spell is placed in the gem
    private const uint ReadyAction = 2;         // the gem becomes ready to cast
    private const uint ForgetAction = 3;        // the spell is removed from the gem
    private const uint CastAction = 4;          // seen after the gem's spell is cast

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleSpellAction  (constructor)
    //
    // Resolves the opcode and caches the field slots this handler reads.
    //
    // patchLevel:  The patch level this handler decodes against.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public HandleSpellAction(PatchLevel patchLevel)
        : base(patchLevel, "OP_SpellAction")
    {
        _opcodeHandled = _registry.GetBaseOpcode(_patchLevel, _opcodeName);
        if (_opcodeHandled == PatchOpcode.None)
        {
            // happens when replaying captures before the opcode was added
            return;
        }

        _collectionHandle = _registry.GetCollectionHandle(_patchLevel, "OP_SpellAction");
        _top_level_gate = _registry.GetOpcodeGateDefinition(_opcodeHandled);

        _spellGemSlot = _registry.IndexOfField(_collectionHandle, "Slot");
        _spellIDSlot = _registry.IndexOfField(_collectionHandle, "SpellID");
        _actionSlot = _registry.IndexOfField(_collectionHandle, "Action");
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandlePacket
    //
    // Dispatches to direction-specific handlers.
    //
    // data:       The application payload
    // metadata:   Packet metadata (timestamp, source/dest)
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
    // HandleClientToZone
    //
    // Processes client-to-zone traffic
    //
    // data:      The application payload
    // metadata:  Packet metadata (timestamp, source/dest)
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void HandleClientToZone(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        Character? character = metadata.Character;

        if (character == null)
        {
            DebugLog.Write(LogChannel.Opcodes, "SpellAction: metadata cannot be "
                + "mapped to a character.", LogLevel.Warn);
            return;
        }

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);

            uint spellGem = _extractor.GetUIntAt(_spellGemSlot);
            uint spellID = _extractor.GetUIntAt(_spellIDSlot);
            uint action = _extractor.GetUIntAt(_actionSlot);
        }
        finally
        {
            _extractor.Release();
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleZoneToClient
    //
    // Processes the server's confirmation of a spell gem action.  A memorize places the spell in
    // the character's gem and a forget clears the gem; when the gem changes, the healing
    // coordinator is told.  Ready and after-cast actions do not change the gem.  An unknown
    // action is logged the first time it is seen.  The wire slot is used directly as the gem
    // index.
    //
    // data:      The application payload
    // metadata:  Packet metadata (timestamp, source/dest)
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void HandleZoneToClient(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        Character? character = metadata.Character;

        if (character == null)
        {
            DebugLog.Write(LogChannel.Opcodes, "SpellAction: metadata cannot be "
                + "mapped to a character.", LogLevel.Warn);
            return;
        }

        uint spellGem;
        uint spellID;
        uint action;
        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);

            spellGem = _extractor.GetUIntAt(_spellGemSlot);
            spellID = _extractor.GetUIntAt(_spellIDSlot);
            action = _extractor.GetUIntAt(_actionSlot);
        }
        finally
        {
            _extractor.Release();
        }

        if (action == ReadyAction || action == CastAction)
        {
            DebugLog.Write(LogChannel.Opcodes, "HandleSpellAction.HandleZoneToClient: '" + character.Name
                + "' action " + action + " on slot " + spellGem + "; gem unchanged.", defaultLoglevel);
            return;
        }

        if (action != MemorizeAction && action != ForgetAction)
        {
            if (_unknownActionsReported.Add(action))
            {
                DebugLog.Write(LogChannel.Opcodes, "HandleSpellAction.HandleZoneToClient: unknown action " + action
                    + " from '" + character.Name + "' on slot " + spellGem + ", spell " + spellID + "; ignored.",
                    LogLevel.Warn);
            }

            return;
        }

        if (spellGem >= character.SpellGems.Length)
        {
            DebugLog.Write(LogChannel.Opcodes, "HandleSpellAction.HandleZoneToClient: '" + character.Name
                + "' slot " + spellGem + " is outside its " + character.SpellGems.Length + " gems; action " + action
                + " ignored.", LogLevel.Error);
            return;
        }

        SpellId previous = character.SpellGems[spellGem];
        SpellId next = SpellId.None;
        if (action == MemorizeAction)
        {
            next = (SpellId)spellID;
        }

        if (previous == next)
        {
            DebugLog.Write(LogChannel.Opcodes, "HandleSpellAction.HandleZoneToClient: '" + character.Name
                + "' slot " + spellGem + " already holds " + next + "; unchanged.", defaultLoglevel);
            return;
        }

        character.SpellGems[spellGem] = next;
        DebugLog.Write(LogChannel.Opcodes, "HandleSpellAction.HandleZoneToClient: '" + character.Name + "' slot "
            + spellGem + " changed from " + SpellCatalog.Instance.GetSpellName(previous) + " to "
            + SpellCatalog.Instance.GetSpellName(next) + ".", defaultLoglevel);
        HealingCoordinator.Instance.OnSpellGemsChanged(character.EntityId);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Describe
    //
    // Extracts OP_SpellAction  against the active patch and builds a display tree: a root node for
    // the collection with one leaf child per field each carrying its payload byte range.
    //
    // data:      The application payload
    // metadata:  Packet metadata (timestamp, source/dest)
    //
    // Returns:   The root FieldDisplayNode.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public override FieldDisplayNode Describe(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        FieldDisplayNode root = new FieldDisplayNode();
        string spellName;
        string actionText = string.Empty;
        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);

            SpellId spellID = (SpellId) _extractor.GetUIntAt(_spellIDSlot);
            spellName = SpellCatalog.Instance.GetSpellName(spellID);

            FieldNodes.AddLabeledNode(_extractor, _spellIDSlot, "Spell: " + spellName + " (" +
                spellID + ", 0x" + spellID.Value.ToString("X4") + ")", root);
            FieldNodes.AddUIntNode(_extractor, _spellGemSlot, "Spell Gem", root, "D");
            SpellAction action = (SpellAction)_extractor.GetUIntAt(_actionSlot);
            actionText = action.ToDisplayString();
            FieldNodes.AddLabeledNode(_extractor, _actionSlot, "Action: " + action.ToDisplayString(), root);
        }
        finally
        {
            _extractor.Release();
        }

        root.Text = "SpellGem Action (" + actionText + " " + spellName + ")";
        return root;
    }
}

public enum SpellAction
{
    Scribe = 0,
    Memorize = 1,
    Ready = 2,
    Forget = 3,
    Cast = 4
}

public static class SpellActionEtensions
{
    public static readonly Dictionary<SpellAction, string> SpellActionNames = new Dictionary<SpellAction, string>()
    {
        { SpellAction.Scribe, "Scribe" },
        { SpellAction.Memorize, "Memorize" },
        { SpellAction.Ready, "Ready" },
        { SpellAction.Forget, "Forget" },
        { SpellAction.Cast, "Cast" }
    };

    public static string ToDisplayString(this SpellAction action)
    {
        if (SpellActionNames.TryGetValue(action, out string? name))
        {
            return name;
        }

        return "Unknown (" + (uint)action + ")";
    }
}


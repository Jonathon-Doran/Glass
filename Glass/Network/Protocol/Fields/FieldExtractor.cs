using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Memory;
using Glass.Data;
using Glass.Network.Protocol.Fields;
using Microsoft.Data.Sqlite;
using PacketDotNet;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Glass.Network.Protocol.Fields;

///////////////////////////////////////////////////////////////////////////////////////////////
// FieldExtractor
//
// Decodes a packet payload into a tree of collection instances.  Owns two stores for the
// extraction in progress: a Gate forest (_gates), whose nodes link the collection instances
// and reference their decoded bags, and a bag store (_bags), whose records hold each
// instance's slots and arena.  Gates are addressed by GateHandle and bags by BagHandle,
// each handle being an index into its store.
//
// Lifetime and threading: the extractor holds per-extraction state, so it decodes one tree
// at a time and is not shared across threads.  Concurrent extraction is achieved by
// constructing one FieldExtractor per thread.  One instance is constructed in
// ProtocolStackBootstrap.Initialize and reached through GlassContext.
///////////////////////////////////////////////////////////////////////////////////////////////
public class FieldExtractor
{
    // a list of collectoins to trace
    private readonly HashSet<uint> _traceCollections = new HashSet<uint> { 18u };

    // The Gate forest for the extraction in progress, indexed by GateHandle.  Reset between
    // extractions.
    private readonly List<Gate> _gates;

    // The bag store for the extraction in progress, indexed by BagHandle.  Reset between
    // extractions.
    private readonly List<FieldBag> _bags;

    // Idle FieldBag objects available for reuse.
    private readonly Stack<FieldBag> _freeBags;

    // The absolute payload bit position where the current collection instance begins.  Read
    // as the relocation base when resolving each field's absolute position. Reset to zero at the start of each extraction.
    private uint _bitCursor;

    // The transient child-index for the gate most recently entered.  EnterGate walks that
    // gate's instance bags into this array; ChildBag reads instance i from it.  Grown to
    // the largest gate seen and reused across EnterGate calls; the live extent is the first
    // _indexCount entries.
    private BagHandle[] _childIndex;

    // The bag selected by the most recent EnterGate call — instance bagIndex of the gate
    // entered.  The handle-keyed reads resolve a SlotId against this bag.  Set only by
    // EnterGate; BagHandle.None until the first EnterGate of an extraction.
    private BagHandle _activeBag;

    // The root gate of the extraction in progress.  GateHandle.None when no extraction
    // has completed.
    private GateHandle _rootGate;

    // extraction abort guards: no legitimate collection approaches these
    private const uint MaxMultiplicity = 10000;    // largest observed real count is 65
    private const int MaxExpandDepth = 32;         // real nesting is 2-3 levels
    private const int MaxBagsPerExtract = 2000;    // class-4 pool holds 4000 buffers
    private int _expandDepth = 0;                  // current ExpandMultiplicity nesting depth

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // FieldExtractor (constructor)
    //
    // Constructs the Gate forest and bag store the extractor fills during a single
    // extraction.  Both are empty until an extraction populates them and are reset between
    // extractions.  One FieldExtractor is constructed in ProtocolStackBootstrap.Initialize
    // and reached through GlassContext; it extracts one tree at a time.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public FieldExtractor()
    {
        _gates = new List<Gate>();
        _bags = new List<FieldBag>();
        _freeBags = new Stack<FieldBag>();
        _childIndex = Array.Empty<BagHandle>();
        _activeBag = BagHandle.None;
        _rootGate = GateHandle.None;
    }
    ///////////////////////////////////////////////////////////////////////////////////////////
    // SetCursor
    //
    // Sets the bit cursor to the given absolute bit position.
    //
    // absoluteBit:  The absolute bit position to set the cursor to.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void SetCursor(uint absoluteBit)
    {
        _bitCursor = absoluteBit;
   }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AlignCursor
    //
    // Rounds the bit cursor up to the next byte boundary.  Called once at the end of each
    // collection instance after all fields have been extracted.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AlignCursor()
    {
        uint aligned = (_bitCursor + 7u) & ~7u;
        _bitCursor = aligned;
    }


    ///////////////////////////////////////////////////////////////////////////////////////////
    // Extract
    //
    // Decodes a packet payload into a tree of collection instances, beginning at the given
    // top-level gate definition.  Resets the bit cursor, resolves the gate definition once
    // for its name, then expands the top-level gate — which creates its gate and instance
    // bags and recurses through any nested gates — and returns the handle of the gate
    // created for that top-level definition.  The returned handle is the root the consumer
    // navigates from.
    //
    // gateDefinitionHandle:  The top-level gate definition to expand.
    // payload:               The raw payload bytes to decode.
    //
    // Returns:  The handle of the root gate, or GateHandle.None when the gate definition
    //           does not resolve or the payload is empty.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public GateHandle Extract(GateDefinitionHandle gateDefinitionHandle,
        ReadOnlySpan<byte> payload)
    {
        _bitCursor = 0u;
        _expandDepth = 0;
        //_bagsThisExtract = 0;
        GateDefinition gateDefinition;
        bool gateFound;
        string gateName;
        GateHandle rootGate;

        try
        {

            gateFound = GlassContext.PatchRegistry.TryGetGateDefinition(
                GlassContext.CurrentPatchLevel, gateDefinitionHandle, out gateDefinition);
            if (gateFound == false)
            {
                DebugLog.Write(LogChannel.Fields, "FieldExtractor.Extract: no gate definition for "
                    + "handle " + gateDefinitionHandle + ", returning GateHandle.None", LogLevel.Warn);
                return GateHandle.None;
            }

            gateName = gateDefinition.Name;

            DebugLog.Write(LogChannel.Fields, "FieldExtractor.Extract: top-level gate '" + gateName
                + "' (" + gateDefinitionHandle + "), payload " + payload.Length + " bytes",
                LogLevel.Trace);

            if (payload.Length == 0)
            {
                DebugLog.Write(LogChannel.Fields, "FieldExtractor.Extract: 0 length payload passed "
                    + "to extract for gate '" + gateName + "'", LogLevel.Warn);
                return GateHandle.None;
            }

            rootGate = ExpandMultiplicity(gateDefinitionHandle, BagHandle.None, payload);
            _activeBag = _gates[(int)(uint)rootGate].Head;
            _rootGate = rootGate;
        }
        catch (ExtractionAbortedException aborted)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.Extract: aborted at bit "
                + aborted.BitOffset + " depth " + aborted.Depth + " field '" + aborted.FieldName
                + "' count " + aborted.ResolvedCount + ": " + aborted.Message
                + "; returning GateHandle.None", LogLevel.Error);
            return GateHandle.None;
        }


        DebugLog.Write(LogChannel.Fields, "FieldExtractor.Extract: descent complete, root gate " +
            rootGate + " (" + gateName + "): " + _bags.Count + " bag(s) filled",
            LogLevel.Trace);

        return rootGate;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ExpandMultiplicity
    //
    // Creates the gate for the given definition within the spawning bag, then decodes its
    // child collection according to its multiplicity kind.  Each instance gets its own bag:
    // the bag is created, linked back to the gate through ParentGate to weave the resolution
    // spine, appended to the gate's instance chain, and filled.
    //
    // gateDefinitionHandle:  The gate definition to instantiate and run.
    // spawningBag:           The bag being filled when the gate was reached, or BagHandle.None
    //                        at the top level.  Becomes the gate's ParentBag.
    // payload:               The raw payload bytes the instances decode from.
    //
    // Returns:  The handle of the gate created and run.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private GateHandle ExpandMultiplicity(GateDefinitionHandle gateDefinitionHandle,
     BagHandle spawningBag, ReadOnlySpan<byte> payload)
    {
        GateDefinition gateDefinition;
        bool gateFound = GlassContext.PatchRegistry.TryGetGateDefinition(
            GlassContext.CurrentPatchLevel, gateDefinitionHandle, out gateDefinition);
        if (gateFound == false)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExpandMultiplicity: no gate definition for "
                + "handle " + gateDefinitionHandle + ", returning GateHandle.None", LogLevel.Warn);
            return GateHandle.None;
        }
        _expandDepth++;
        if (_expandDepth > MaxExpandDepth)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExpandMultiplicity: depth "
                + _expandDepth + " exceeds " + MaxExpandDepth + " at cursor " + _bitCursor
                + ", aborting extraction", LogLevel.Error);
            throw new ExtractionAbortedException("expansion depth exceeded",
                _bitCursor, gateDefinition.Name, 0, _expandDepth);
        }
        GateHandle gateHandle = CreateGate(gateDefinitionHandle, spawningBag);
        Gate gate = _gates[(int)(uint)gateHandle];
        String gateName = gateDefinition.Name;
        DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExpandMultiplicity: gate " + gateHandle +
            " (" + gateName + ") kind " + gate.Kind + " child " + gate.ChildCollection +
            " (" + CollectionNameOf(gate.ChildCollection) + ")", LogLevel.Trace);
        DebugLog.Write(LogChannel.Memory, "Starting Expand for '" + gateName + "'", LogLevel.Trace);
        //GlassContext.BufferPool.LogStatistics();
        switch (gate.Kind)
        {
            case MultiplicityKind.Once:
                {
                    BagHandle bagHandle = CreateBag(gate.ChildCollection);
                    _bags[(int)(uint)bagHandle].ParentGate = gateHandle;
                    AppendInstanceBag(gateHandle, bagHandle);
                    uint cursorBefore = _bitCursor;
                    bool extracted = ExtractCollection(gate.ChildCollection, payload, bagHandle);
                    if (extracted == false)
                    {
                        string failure = "FieldExtractor.ExpandMultiplicity: gate '" + gateName
                            + "' Once instance bag " + bagHandle + " failed extraction at cursor "
                            + cursorBefore + "; a required single instance ran off the payload";
                        DebugLog.WriteMultiline(LogChannel.Fields, failure + Environment.NewLine
                            + Environment.StackTrace, LogLevel.Error);
                        Environment.FailFast(failure);
                    }
                    gate = _gates[(int)(uint)gateHandle];
                    gate.BitsConsumed += _bitCursor - cursorBefore;
                    _gates[(int)(uint)gateHandle] = gate;
                    DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExpandMultiplicity: gate " + gateHandle +
                        " (" + gateName + "):  Once bag " + bagHandle + " consumed "
                        + (_bitCursor - cursorBefore) + " bits, total " + gate.BitsConsumed, LogLevel.Trace);
                    break;
                }
            case MultiplicityKind.Times:
                {
                    uint resolvedCount = ResolveCount(spawningBag, gateDefinition);
                    DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExpandMultiplicity: gate " + gateHandle +
                        " (" + gateName + ") Times count resolved to " + resolvedCount, LogLevel.Trace);
                    uint remainingBits = (uint)payload.Length * 8u - _bitCursor;
                    if (resolvedCount > MaxMultiplicity || resolvedCount > remainingBits)
                    {
                        DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExpandMultiplicity: gate "
                            + gateHandle + " (" + gateName + ") Times count " + resolvedCount
                            + " fails sanity (max " + MaxMultiplicity + ", remaining bits "
                            + remainingBits + ") at cursor " + _bitCursor + " depth " + _expandDepth
                            + ", aborting extraction", LogLevel.Error);
                        throw new ExtractionAbortedException("implausible multiplicity",
                            _bitCursor, gateName, resolvedCount, _expandDepth);
                    }
                    for (uint instanceIndex = 0; instanceIndex < resolvedCount; instanceIndex++)
                    {
                        if (_traceCollections.Contains((uint)gate.ChildCollection))
                        {
                            String name = CollectionNameOf(gate.ChildCollection);
                            DebugLog.Write(LogChannel.Fields, "Collection (" + name + ") Times iteration " +
                                instanceIndex + " of " + resolvedCount + ":", LogLevel.Trace);
                        }
                        BagHandle bagHandle = CreateBag(gate.ChildCollection);
                        _bags[(int)(uint)bagHandle].ParentGate = gateHandle;
                        AppendInstanceBag(gateHandle, bagHandle);
                        uint cursorBefore = _bitCursor;
                        bool extracted = ExtractCollection(gate.ChildCollection, payload, bagHandle);
                        if (extracted == false)
                        {
                            string failure = "FieldExtractor.ExpandMultiplicity: gate " + gateHandle
                                + " (" + gateName + ") Times instance " + instanceIndex + " of " + resolvedCount
                                + " bag " + bagHandle + " failed extraction at cursor " + cursorBefore
                                + "; a counted instance ran off the payload";
                            DebugLog.WriteMultiline(LogChannel.Fields, failure + Environment.NewLine
                                + Environment.StackTrace, LogLevel.Error);
                            Environment.FailFast(failure);
                        }
                        gate = _gates[(int)(uint)gateHandle];
                        gate.BitsConsumed += _bitCursor - cursorBefore;
                        _gates[(int)(uint)gateHandle] = gate;
                        DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExpandMultiplicity: gate " + gateHandle
                            + " (" + gateName + ") Times instance " + instanceIndex + " of " + resolvedCount
                            + " bag " + bagHandle + " consumed " + (_bitCursor - cursorBefore)
                            + " bits, total " + gate.BitsConsumed, LogLevel.Trace);
                    }
                    break;
                }
            case MultiplicityKind.UntilEnd:
                {
                    uint payloadBits = (uint)payload.Length * 8u;
                    while (_bitCursor < payloadBits)
                    {
                        BagHandle bagHandle = CreateBag(gate.ChildCollection);
                        _bags[(int)(uint)bagHandle].ParentGate = gateHandle;
                        AppendInstanceBag(gateHandle, bagHandle);
                        uint cursorBefore = _bitCursor;
                        bool extracted = ExtractCollection(gate.ChildCollection, payload, bagHandle);
                        if (extracted == false)
                        {
                            RemoveInstanceBag(gateHandle, bagHandle);
                            _bags[(int)(uint)bagHandle].Release();
                            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExpandMultiplicity: gate " + gateHandle
                                + " (" + gateName + ") UntilEnd terminated at cursor " + _bitCursor + " of "
                                + payloadBits + "; discarded partial bag " + bagHandle, LogLevel.Trace);
                            break;
                        }
                        uint consumed = _bitCursor - cursorBefore;
                        gate = _gates[(int)(uint)gateHandle];
                        gate.BitsConsumed += consumed;
                        _gates[(int)(uint)gateHandle] = gate;
                        DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExpandMultiplicity: gate " + gateHandle
                            + " (" + gateName + ") UntilEnd instance bag " + bagHandle + " consumed "
                            + consumed + " bits, cursor " + _bitCursor + " of " + payloadBits, LogLevel.Trace);
                    }
                    break;
                }
            default:
                {
                    string failure = "FieldExtractor.ExpandMultiplicity: gate " + gateHandle + " (" + gateName
                        + ") has unhandled multiplicity kind " + gate.Kind;
                    DebugLog.WriteMultiline(LogChannel.Fields, failure + Environment.NewLine
                        + Environment.StackTrace, LogLevel.Error);
                    Environment.FailFast(failure);
                    break;
                }
        }
        gate = _gates[(int)(uint)gateHandle];
        DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExpandMultiplicity: gate " + gateHandle + " (" + gateName
            + ") complete; head " + gate.Head + " tail " + gate.Tail, LogLevel.Trace);
        _expandDepth--;
        return gateHandle;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ExtractCollection
    //
    // Walks the field definitions for the given collection and writes one FieldSlot per
    // definition into the bag addressed by bagHandle, preserving definition-to-slot index
    // alignment. Fills the bag for one instance: the instance begins at the current bit cursor,
    // captured as collectionStartBit, and each field's absolute payload position is computed as
    // collectionStartBit plus the field's collection-local start bit.  The cursor is advanced
    // after each field and rounded to the next byte boundary at the end of the instance, and
    // true is returned.
    //
    // A field carrying a predicate is decoded only when its predicate holds; when it does not
    // the slot is left Empty and no payload is consumed.  This is a successful skip and the
    // walk continues.  A field carrying a gate decodes its child collection; the gate field's
    // own slot is added for alignment and left Empty.
    //
    // A field whose decode does not succeed for a reason other than payload length (Unknown
    // encoding, unsupported bit width) produces a slot that is added but left Empty, and the
    // walk continues.
    //
    // The instance fails when a non-predicate-skipped field fails the HasBits bounds check.
    // The walk stops at once, the bit cursor is left where the instance began -- the final
    // advance is never reached -- and false is returned.  The bag holds the partial slots
    // walked before the failure; this method neither clears the bag nor unlinks it.
    //
    // A collection with no field definitions for the current patch is treated as a failed
    // instance: false is returned and no slots are written.
    //
    // collection:  The collection whose field definitions to walk.
    // payload:     The raw payload bytes.  Field offsets are relocated past the bit cursor
    //              into this span.
    // bagHandle:   The handle of the bag to fill.  Resolved locally; the bag is mutated in
    //              place.
    //
    // Returns:  true when every definition was walked and the cursor advanced past the
    //           instance; false when a field failed the bounds check, or the collection has no
    //           field definitions, and the instance was abandoned with the cursor untouched.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private bool ExtractCollection(CollectionHandle collection, ReadOnlySpan<byte> payload,
            BagHandle bagHandle)
    {
        PatchLevel patchLevel = GlassContext.CurrentPatchLevel;
        FieldBag bag = _bags[(int)(uint)bagHandle];
        String CollectionName = CollectionNameOf(collection);

        FieldDefinition[]? definitions = GlassContext.PatchRegistry.GetFields(collection);
        if (definitions == null)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractCollection: collection "
                + CollectionName + " has no field definitions for this patch, nothing extracted", LogLevel.Warn);
            return false;
        }

        Span<uint> resolvedEndBits = stackalloc uint[definitions.Length];
        uint collectionStartBit = _bitCursor;

        for (uint definitionIndex = 0; definitionIndex < definitions.Length; definitionIndex++)
        {
            FieldDefinition definition = definitions[definitionIndex];

            ref FieldSlot slot = ref bag.AddSlot();
            slot.SetName(bag, definition.Name);
            slot.Sequence = (ushort)definition.Sequence;

            uint localStartBit = ResolveFieldStartBit(definitions, resolvedEndBits, definitionIndex);
            uint effectiveBitOffset = collectionStartBit + localStartBit;
            slot.WireBitOffset = effectiveBitOffset;
            slot.WireBitLength = 0;


            if (_traceCollections.Contains((uint)collection))
            {
                DebugLog.Write(LogChannel.Fields, "Collection (" + CollectionNameOf(collection) + ") Inventory field '"
                    + definition.Name + "' bitCursor=0x" + _bitCursor.ToString("X4") + "=" + _bitCursor.ToString()
                    + " byteCursor=" + (_bitCursor / 8u).ToString("X4")
                    + " localStart=" + localStartBit
                    + " effectiveOffset=" + effectiveBitOffset
                    + " effectiveByte=" + (effectiveBitOffset / 8u)
                    + " bitLength=" + definition.BitLength
                    + " byteLength=" + (definition.BitLength / 8u), LogLevel.Trace);
            }

            if (definition.Predicate.Steps != null)
            {
                if (EvaluatePredicateProgram(bag, definition.Predicate) == false)
                {
                    resolvedEndBits[(int)definitionIndex] = localStartBit;
                    DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractCollection: field '"
                        + definition.Name + "' in collection (" + CollectionNameOf(collection) 
                        + ") predicate false, skipped", LogLevel.Trace);
                    continue;
                }
            }

            if (HasBits(payload, effectiveBitOffset, definition.BitLength) == false)
            {
                DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractCollection: field '"
                    + definition.Name + "' ran off payload at offset " + effectiveBitOffset
                    + " for length " + definition.BitLength + "; abandoning instance, cursor left at "
                    + _bitCursor, LogLevel.Trace);
                return false;
            }

            switch (definition.Encoding)
            {
                case FieldEncoding.Unknown:
                    break;

                case FieldEncoding.UInt:
                    {
                        ulong raw;
                        if (TryReadBitsLE(payload, effectiveBitOffset, definition.BitLength, out raw) == true)
                        {
                            slot.SetUInt((uint)raw);
                        }
                        slot.WireBitLength = definition.BitLength;
                        break;
                    }

                case FieldEncoding.Int:
                    {
                        ulong raw;
                        if (TryReadBitsLE(payload, effectiveBitOffset, definition.BitLength, out raw) == true)
                        {
                            int signed = SignExtend(raw, definition.BitLength);
                            slot.SetInt(signed);
                        }
                        slot.WireBitLength = definition.BitLength;
                        break;
                    }
                case FieldEncoding.Int64:
                    {
                        if (definition.BitLength != 64u)
                        {
                            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractCollection: Int64 field '"
                                + definition.Name + "' is defined with bit length " + definition.BitLength
                                + ", expected 64, slot left empty", LogLevel.Error);
                        }
                        else
                        {
                            ulong raw;
                            if (TryReadBitsLE(payload, effectiveBitOffset, definition.BitLength, out raw) == true)
                            {
                                slot.SetInt64(bag, (long)raw);
                            }
                            else
                            {
                                DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractCollection: Int64 field '"
                                    + definition.Name + "' read of 64 bits at bit offset " + effectiveBitOffset
                                    + " failed, slot left empty", LogLevel.Warn);
                            }
                        }
                        slot.WireBitLength = definition.BitLength;
                        break;
                    }

                case FieldEncoding.UInt64:
                    {
                        if (definition.BitLength != 64u)
                        {
                            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractCollection: UInt64 field '"
                                + definition.Name + "' is defined with bit length " + definition.BitLength
                                + ", expected 64, slot left empty", LogLevel.Error);
                        }
                        else
                        {
                            ulong raw;
                            if (TryReadBitsLE(payload, effectiveBitOffset, definition.BitLength, out raw) == true)
                            {
                                slot.SetUInt64(bag, raw);
                            }
                            else
                            {
                                DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractCollection: UInt64 field '"
                                    + definition.Name + "' read of 64 bits at bit offset " + effectiveBitOffset
                                    + " failed, slot left empty", LogLevel.Warn);
                            }
                        }
                        slot.WireBitLength = definition.BitLength;
                        break;
                    }

                case FieldEncoding.UIntMsb:
                    ExtractUIntMsb(payload, effectiveBitOffset, definition.BitLength, ref slot);
                    slot.WireBitLength = definition.BitLength;
                    break;



                case FieldEncoding.Float:
                    ExtractFloatLE(payload, effectiveBitOffset, definition.BitLength, ref slot);
                    slot.WireBitLength = definition.BitLength;
                    break;

                case FieldEncoding.Double:
                    {
                        if (definition.BitLength != 64u)
                        {
                            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractCollection: Double field '"
                                + definition.Name + "' is defined with bit length " + definition.BitLength
                                + ", expected 64, slot left empty", LogLevel.Error);
                        }
                        else
                        {
                            ulong raw;
                            if (TryReadBitsLE(payload, effectiveBitOffset, definition.BitLength, out raw) == true)
                            {
                                double value = BitConverter.UInt64BitsToDouble(raw);
                                slot.SetDouble(bag, value);
                            }
                            else
                            {
                                DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractCollection: Double field '"
                                    + definition.Name + "' read of 64 bits at bit offset " + effectiveBitOffset
                                    + " failed, slot left empty", LogLevel.Warn);
                            }
                        }
                        slot.WireBitLength = definition.BitLength;
                        break;
                    }

                case FieldEncoding.UIntMasked:
                    {
                        ulong raw;
                        if (TryReadBitsLE(payload, effectiveBitOffset, definition.BitLength, out raw) == true)
                        {
                            slot.SetUInt((uint)raw);
                        }
                        slot.WireBitLength = definition.BitLength;
                        break;
                    }

                case FieldEncoding.SignMagnitudeLsb:
                    ExtractSignMagnitudeLsb(payload, effectiveBitOffset, definition.BitLength, definition.Divisor, ref slot);
                    slot.WireBitLength = definition.BitLength;
                    break;

                case FieldEncoding.SignMagnitudeMsb:
                    ExtractSignMagnitudeMsb(payload, effectiveBitOffset, definition.BitLength, definition.Divisor, ref slot);
                    slot.WireBitLength = definition.BitLength;
                    break;

                case FieldEncoding.OptSignMagnitudeMsb:
                    break;

                case FieldEncoding.CsvToken:
                    break;

                case FieldEncoding.StringNullTerminated:
                    slot.WireBitLength = ExtractNullTerminatedString(payload, effectiveBitOffset, bag, ref slot) * 8u;
                    break;

                case FieldEncoding.StringLengthPrefixed:
                    slot.WireBitLength = ExtractLengthPrefixedString(payload, effectiveBitOffset, bag, ref slot) * 8u;
                    break;
                case FieldEncoding.Blob:
                    {
                        uint bytesConsumed = ExtractBlob(payload, effectiveBitOffset,
                            definition.ByteCount, bag, ref slot);
                        slot.WireBitLength = (bytesConsumed * 8u);
                        break;
                    }
                case FieldEncoding.UIntArray:
                    {
                        uint bytesConsumed = ExtractUIntArray(payload, effectiveBitOffset,
                            definition.ByteCount, bag, ref slot);
                        slot.WireBitLength = (bytesConsumed * 8u);
                        break;
                    }
                case FieldEncoding.Gate:
                    {
                        SetCursor(effectiveBitOffset);
                        GateHandle gateHandle = ExpandMultiplicity(definition.Gate, bagHandle, payload);
                        String gateName = GateNameOf(gateHandle);

                        slot.SetGate(gateHandle);
                        slot.WireBitLength = _gates[(int)(uint)gateHandle].BitsConsumed;
                        AppendChildGate(bagHandle, gateHandle);

                        DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractCollection: gate field '"
                            + definition.Name + "' stored child gate " + gateHandle + " (" + 
                            gateName + ") in bag " + bagHandle + ", consumed " + slot.WireBitLength + 
                            " bits", LogLevel.Trace);
                        break;
                    }

                default:
                    {
                        string failure = "FieldExtractor.ExtractCollection: unhandled encoding "
                            + definition.Encoding + " for field '" + definition.Name + "'";
                        DebugLog.Write(LogChannel.Fields, failure, LogLevel.Error);
                        Environment.FailFast(failure);
                        break;
                    }
            }

            if (_traceCollections.Contains((uint)collection))
            {
                DebugLog.Write(LogChannel.Fields, "Inventory field '"
                    + definition.Name + "' value='" + slot.AsString(bag, payload)
                    + "' wireBitLength=" + slot.WireBitLength
                    + " wireByteLength=" + (slot.WireBitLength / 8u) + "\n\n", LogLevel.Trace);
            }

            uint localEndBit = localStartBit + slot.WireBitLength;
            resolvedEndBits[(int)definitionIndex] = localEndBit;
            if (definition.Encoding != FieldEncoding.Gate)
            {
                SetCursor(collectionStartBit + localEndBit);
            }
        }

        AlignCursor();
        return true;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // EnumerateBags
    //
    // Yields the BagHandle of each bag in the current extraction, in creation order, for the
    // first count bags of the bag store.  Separated from Extract so the eager decode runs to
    // completion before any handle is yielded: Extract performs the full descent, then returns
    // this enumerable over the bags that descent produced.  A yield method cannot take the
    // payload span, so the span is consumed entirely in Extract and never reaches here.
    //
    // count:  The number of bags to yield, captured as _bags.Count at the end of the descent.
    //
    // Returns:  An enumerable yielding count BagHandles, values 0 through count - 1.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private IEnumerable<BagHandle> EnumerateBags(int count)
    {
        DebugLog.Write(LogChannel.Fields, "FieldExtractor.EnumerateBags: yielding " + count
            + " bag handle(s)", LogLevel.Trace);

        for (uint bagIndex = 0; bagIndex < (uint)count; bagIndex++)
        {
            yield return (BagHandle)bagIndex;
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // CreateBag
    //
    // Creates one bag for the given collection: computes the collection's slot and arena
    // capacities, rents a lease large enough to hold both regions, takes a FieldBag from the
    // free list or constructs one, initializes it over the lease, appends it to the bag store,
    // and returns the handle that addresses it.  The returned handle's value is the bag's
    // index in the store.
    //
    // collection:  The collection this bag decodes.
    //
    // Returns:  A BagHandle addressing the newly created bag.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private BagHandle CreateBag(CollectionHandle collection)
    {
        PatchLevel patchLevel = GlassContext.CurrentPatchLevel;
        ushort slotCapacity = GlassContext.PatchRegistry.GetSlotCount(collection);
        uint arenaCapacity = GlassContext.PatchRegistry.GetArenaCapacity(patchLevel, collection);

        uint addressableArenaBytes = (uint)ushort.MaxValue + 1u;
        if (arenaCapacity > addressableArenaBytes)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.CreateBag: collection ("
                + CollectionNameOf(collection) + ") arenaCapacity " + arenaCapacity
                + " exceeds addressable arena bytes " + addressableArenaBytes, LogLevel.Error);
        }

        uint required = FieldBag.BytesNeeded(slotCapacity, arenaCapacity);

        BufferLease lease = GlassContext.BufferPool.Rent(required);

        FieldBag bag;
        if (_freeBags.Count > 0)
        {
            bag = _freeBags.Pop();
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.CreateBag: reused bag from free list, "
                + (_freeBags.Count) + " remaining", LogLevel.Trace);
        }
        else
        {
            bag = new FieldBag();
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.CreateBag: free list empty, constructed new bag",
                LogLevel.Trace);
        }

        bag.Initialize(lease, collection, slotCapacity, arenaCapacity);

        BagHandle handle = (BagHandle)(uint)_bags.Count;
        _bags.Add(bag);

        DebugLog.Write(LogChannel.Fields, "FieldExtractor.CreateBag: bag " + handle
            + " for collection (" + CollectionNameOf(collection) + "), slotCapacity " + slotCapacity
            + ", arenaCapacity " + arenaCapacity + ", lease length " + lease.Length, LogLevel.Trace);

        return handle;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // CreateGate
    //
    // Creates a gate node for the given definition within the spawning bag, lifting the
    // multiplicity policy from the definition.  The gate's ParentBag is set to the spawning
    // bag, establishing the gate's upward step on the resolution spine.  The new gate is
    // appended to the extractor's gate list and its handle returned.
    //
    // gateDefinitionHandle:  The static gate definition to instantiate.
    // parent:            The bag this gate is created in, and which contains the gateDefinitionHandle.
    //                    Will be BagHandle.None at the root.
    //
    // Returns:  The handle of the newly-created gate.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private GateHandle CreateGate(GateDefinitionHandle gateDefinitionHandle, BagHandle parent)
    {
        PatchLevel patchLevel = GlassContext.CurrentPatchLevel;
        GateDefinition gateDefinition;
        bool gateFound = GlassContext.PatchRegistry.TryGetGateDefinition(
            GlassContext.CurrentPatchLevel, gateDefinitionHandle, out gateDefinition);
        if (gateFound == false)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.CreateGate: no gate definition for "
                + "handle " + gateDefinitionHandle + ", returning GateHandle.None", LogLevel.Warn);
            return GateHandle.None;
        }

        GateHandle selfHandle = (GateHandle)(uint)_gates.Count;

        Gate gate = new Gate();
        gate.Definition = gateDefinitionHandle;
        gate.Kind = gateDefinition.Kind;
        gate.ChildCollection = gateDefinition.ChildCollection;
        gate.ParentBag = parent;
        gate.NextSibling = GateHandle.None;
        gate.Head = BagHandle.None;
        gate.Tail = BagHandle.None;
        gate.BagCount = 0;
        gate.Self = selfHandle;
        gate.BitsConsumed = 0u;
        _gates.Add(gate);

        DebugLog.Write(LogChannel.Fields, "FieldExtractor.CreateGate: gate '" + gateDefinition.Name
            + "' created as " + selfHandle + " kind=" + gate.Kind + " child=" + gate.ChildCollection
            + " (" + CollectionNameOf(gate.ChildCollection) + ") parentBag=" + parent, LogLevel.Trace);
        return selfHandle;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AppendChildGate
    //
    // Appends a gate to the tail of a bag's child-gate chain.  When the bag has no child
    // gates the gate becomes both the bag's FirstChildGate and LastChildGate; otherwise the
    // current last child gate's NextSibling is set to the gate and the bag's LastChildGate
    // advances to it.  Threads the forward link that lives on the gate store and the head and
    // tail that live on the bag store, which is why the append is performed here, where both
    // stores are in scope, rather than on either type alone.
    //
    // bag:   The handle of the bag whose child-gate chain receives the gate.
    // gateHandle:  The handle of the gate to append.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AppendChildGate(BagHandle bag, GateHandle gateHandle)
    {
        FieldBag bagObject = _bags[(int)(uint)bag];
        String gateName = GateNameOf(gateHandle);

        if (bagObject.LastChildGate.Exists == false)
        {
            bagObject.FirstChildGate = gateHandle;
            bagObject.LastChildGate = gateHandle;

            DebugLog.Write(LogChannel.Fields, "FieldExtractor.AppendChildGate: bag " + bag
                + " first child gate " + gateHandle + " (" + gateName + ")", LogLevel.Trace);
        }
        else
        {
            GateHandle priorTail = bagObject.LastChildGate;
            Gate priorTailGate = _gates[(int)(uint)priorTail];
            priorTailGate.NextSibling = gateHandle;
            _gates[(int)(uint)priorTail] = priorTailGate;

            bagObject.LastChildGate = gateHandle;

            DebugLog.Write(LogChannel.Fields, "FieldExtractor.AppendChildGate: bag " + bag
                + " appended child gate " + gateHandle + "(" + gateName + ") after " + priorTail, LogLevel.Trace);
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AppendInstanceBag
    //
    // Appends a bag to the tail of a gate's instance chain.  When the gate has no instances
    // the bag becomes both the gate's Head and Tail; otherwise the current tail bag's NextBag
    // is set to the bag and the gate's Tail advances to it.  Bumps the gate's BagCount in
    // either case.  Threads the forward link that lives on the bag store and the head, tail,
    // and count that live on the gate store, which is why the append is performed here, where
    // both stores are in scope, rather than on either type alone.
    //
    // gateHandle:  The handle of the gate whose instance chain receives the bag.
    // bag:   The handle of the bag to append.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AppendInstanceBag(GateHandle gateHandle, BagHandle bag)
    {
        Gate gateObject = _gates[(int)(uint)gateHandle];
        String gateName = GateNameOf(gateHandle);

        if (gateObject.Head.Exists == false)
        {
            gateObject.Head = bag;
            gateObject.Tail = bag;

            DebugLog.Write(LogChannel.Fields, "FieldExtractor.AppendInstanceBag: gate " + gateHandle
                + "(" + gateName + ") first instance bag " + bag, LogLevel.Trace);
        }
        else
        {
            BagHandle priorTail = gateObject.Tail;
            _bags[(int)(uint)priorTail].NextBag = bag;

            gateObject.Tail = bag;

            DebugLog.Write(LogChannel.Fields, "FieldExtractor.AppendInstanceBag: gate " + gateHandle
                + "(" + gateName + ") appended instance bag " + bag + " after " + priorTail, LogLevel.Trace);
        }

        gateObject.BagCount = gateObject.BagCount + 1u;
        _gates[(int)(uint)gateHandle] = gateObject;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // RemoveInstanceBag
    //
    // Removes a bag from a gate's instance chain, the inverse of AppendInstanceBag.  When the
    // bag is the gate's sole instance both Head and Tail are reset to None; otherwise the chain
    // is walked from Head to the bag's predecessor, the predecessor's NextBag is unlinked past
    // the removed bag, and the gate's Tail is retreated to the predecessor when the removed bag
    // was the tail.  Decrements the gate's BagCount in either case.  Threads the forward link
    // that lives on the bag store and the head, tail, and count that live on the gate store,
    // which is why the removal is performed here, where both stores are in scope, rather than on
    // either type alone.
    //
    // The removed bag's storage is not touched: unlinking it from the chain is this method's
    // whole responsibility, and the caller releases the bag.
    //
    // gate:  The handle of the gate whose instance chain gives up the bag.
    // bag:   The handle of the bag to remove.  Must be present in the gate's instance chain.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void RemoveInstanceBag(GateHandle gateHandle, BagHandle bag)
    {
        Gate gateObject = _gates[(int)(uint)gateHandle];
        String gateName = GateNameOf(gateHandle);

        if (gateObject.Head.Equals(bag) == true && gateObject.Tail.Equals(bag) == true)
        {
            gateObject.Head = BagHandle.None;
            gateObject.Tail = BagHandle.None;

            DebugLog.Write(LogChannel.Fields, "FieldExtractor.RemoveInstanceBag: gate " + gateHandle
                + " (" + gateName + ") removed sole instance bag " + bag, LogLevel.Trace);
        }
        else
        {
            BagHandle walk = gateObject.Head;
            BagHandle predecessor = BagHandle.None;
            while (walk.Exists == true)
            {
                BagHandle next = _bags[(int)(uint)walk].NextBag;
                if (next.Equals(bag) == true)
                {
                    predecessor = walk;
                    break;
                }
                walk = next;
            }

            if (predecessor.Exists == false)
            {
                string failure = "FieldExtractor.RemoveInstanceBag: bag " + bag
                    + " not found in gate " + gateHandle + " (" + gateName + ") instance chain";
                DebugLog.WriteMultiline(LogChannel.Fields, failure + Environment.NewLine
                    + Environment.StackTrace, LogLevel.Error);
                Environment.FailFast(failure);
            }

            _bags[(int)(uint)predecessor].NextBag = _bags[(int)(uint)bag].NextBag;

            if (gateObject.Tail.Equals(bag) == true)
            {
                gateObject.Tail = predecessor;
            }

            DebugLog.Write(LogChannel.Fields, "FieldExtractor.RemoveInstanceBag: gate " + gateHandle
                + " (" + gateName + ") removed instance bag " + bag + " after predecessor " + predecessor, LogLevel.Trace);
        }

        gateObject.BagCount = gateObject.BagCount - 1u;
        _gates[(int)(uint)gateHandle] = gateObject;
        _bags[(int)(uint)bag].Invalidate();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ResolveCount
    //
    // Resolves the instance count for a Times gate.  Called only on the Times arm of
    // ExpandMultiplicity.
    //
    // When the definition carries no FieldSlot and no CountFieldName the count is the constant
    // on the definition and is returned directly.
    //
    // For a local gate (FieldSlotLocal true): when FieldSlot exists it is read directly from
    // the spawning bag.  When FieldSlot is None the count field name is resolved dynamically
    // against the spawning bag's collection via IndexOfField, then read from the spawning bag.
    // A dynamic lookup that fails to find the field is an integrity failure and halts the
    // process via FailFast.
    //
    // For a non-local gate (FieldSlotLocal false): the spine is walked from the spawning bag
    // upward until a bag whose collection matches the slot's collection is found, and the count
    // is read from there.  A spine walk that exhausts without matching is an integrity failure
    // and halts the process via FailFast.
    //
    // startBag:    The bag being filled when the gate field was reached.
    // definition:  The gate definition carrying the count policy.
    //
    // Returns:  The resolved instance count.  Does not return on any resolution failure.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private uint ResolveCount(BagHandle startBag, GateDefinition definition)
    {
        if (definition.FieldSlot.Exists == false && string.IsNullOrEmpty(definition.CountFieldName) == true)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveCount: Times gate '"
                + definition.Name + "' uses constant count " + definition.Count, LogLevel.Trace);
            return definition.Count;
        }

        if (definition.FieldSlotLocal == true)
        {
            SlotId slot = definition.FieldSlot;

            if (slot.Exists == false)
            {
                FieldBag spawningBag = _bags[(int)(uint)startBag];
                CollectionHandle spawningCollection = spawningBag.Collection;

                slot = GlassContext.PatchRegistry.IndexOfField(spawningCollection,
                    definition.CountFieldName);

                if (slot.Exists == false)
                {
                    string failure = "FieldExtractor.ResolveCount: Times gate '" + definition.Name
                        + "' dynamic lookup of count field '" + definition.CountFieldName
                        + "' failed in spawning collection " + CollectionNameOf(spawningCollection);
                    DebugLog.WriteMultiline(LogChannel.Fields, failure + Environment.NewLine
                        + Environment.StackTrace, LogLevel.Error);
                    Environment.FailFast(failure);
                }

                DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveCount: Times gate '"
                    + definition.Name + "' dynamically resolved '" + definition.CountFieldName
                    + "' to slot " + slot + " in spawning collection " + CollectionNameOf(spawningCollection), LogLevel.Trace);
            }

            uint localCount = _bags[(int)(uint)startBag].GetUIntAt(slot);
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveCount: Times gate '"
                + definition.Name + "' local count from slot " + slot
                + " in bag " + startBag + " = " + localCount, LogLevel.Trace);
            return localCount;
        }

        // Non-local: walk the spine to find the ancestor bag whose collection matches.
        BagHandle walkBag = startBag;
        while (walkBag.Exists == true)
        {
            FieldBag bag = _bags[(int)(uint)walkBag];
            if (bag.Collection == definition.FieldSlot.Collection)
            {
                uint spineCount = bag.GetUIntAt(definition.FieldSlot);
                DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveCount: Times gate '"
                    + definition.Name + "' non-local count from slot " + definition.FieldSlot
                    + " in ancestor bag " + walkBag + " = " + spineCount, LogLevel.Trace);
                return spineCount;
            }

            GateHandle parentGate = bag.ParentGate;
            if (parentGate.Exists == false)
            {
                break;
            }
            walkBag = _gates[(int)(uint)parentGate].ParentBag;
        }

        string nonLocalFailure = "FieldExtractor.ResolveCount: Times gate '" + definition.Name
            + "' non-local count field " + definition.FieldSlot
            + " names collection not found (" + CollectionNameOf(definition.FieldSlot.Collection)
            + ") on the spine from bag " + startBag;
        DebugLog.WriteMultiline(LogChannel.Fields, nonLocalFailure + Environment.NewLine
            + Environment.StackTrace, LogLevel.Error);
        Environment.FailFast(nonLocalFailure);
        return 0u;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ResolveFieldStartBit
    //
    // Computes the collection-local bit position where the field at definitionIndex begins.
    // An absolute field starts at its schema BitOffset.  A relative field starts at its
    // anchor field's recorded end bit plus its schema BitOffset; the anchor's end is read
    // from resolvedEndBits, where it was stored after the anchor was decoded.
    //
    // The returned position is collection-local; the caller relocates it past the bit cursor
    // to an absolute payload position before reading.  This method does not record the
    // field's own end bit — that is known only after the field is decoded and is stored by
    // the caller.
    //
    // definitions:      The field definitions for the collection.
    // resolvedEndBits:  Per-instance end bits of already-decoded fields, indexed by
    //                   definition index.  Read for the anchor of a relative field.
    // definitionIndex:  Index of the field whose start bit to resolve.
    //
    // Returns:  The collection-local start bit of the field.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static uint ResolveFieldStartBit(
        FieldDefinition[] definitions,
        Span<uint> resolvedEndBits,
        uint definitionIndex)
    {
        FieldDefinition definition = definitions[definitionIndex];
        uint startBit;

        if (definition.RelativeToSlot == null)
        {
            startBit = definition.BitOffset;
        }
        else
        {
            uint anchorIndex = definition.RelativeToSlot.Value;
            uint anchorEndBit = resolvedEndBits[(int)anchorIndex];
            startBit = anchorEndBit + definition.BitOffset;
        }

        return startBit;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HasBits
    //
    // Verifies that the payload contains at least bitLength bits starting at bitOffset.
    // Called from ExtractCollection before each per-encoding read to guard against truncated payloads
    // or field definitions that don't match the actual packet shape.
    //
    // The check converts the bit range to a byte range covering it (which may span a
    // partial byte at each end) and compares against the payload's byte length.
    //
    // On failure this method is silent; the caller leaves the slot in its default Empty
    // state, which consumers detect via the slot's type tag.  Per-field bounds failures
    // are an expected condition during Inference (every handler is tried against every
    // packet) and logging them would flood the log with non-anomalies.
    //
    // Parameters:
    //   payload    - The packet payload being decoded.
    //   bitOffset  - The bit offset at which the read would start.  Taken from the field
    //                definition unchanged.
    //   bitLength  - The number of bits the read needs.  Taken from the field definition
    //                unchanged.
    //
    // Returns:
    //   true  - The payload has enough bits; the caller may proceed with the read.
    //   false - The payload is too short; the caller must skip the decode and leave the
    //           slot in its default state.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private bool HasBits(ReadOnlySpan<byte> payload, uint bitOffset, uint bitLength)
    {
        uint lastBitExclusive = bitOffset + bitLength;
        uint requiredBytes = (lastBitExclusive + 7u) / 8u;
        if (requiredBytes > (uint)payload.Length)
        {
            return false;
        }
        return true;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // TryReadBitsLE
    //
    // Reads bitLength bits from the payload starting at bitOffset, treating the payload
    // bytes as a little-endian bit stream — that is, byte 0 holds the lowest-addressed
    // bits, with bit 0 of each byte being the lowest bit of that byte's contribution.
    //
    // On success, the extracted bits are written to value, right-justified in a ulong with
    // all higher bits zero.  Callers interpret those bits according to the field's encoding
    // (signed, unsigned, fixed-point, IEEE float, etc.).  On failure, value is set to 0 and
    // the caller must treat the result as unread; the slot stays Empty.
    //
    // The caller must have already verified the read fits in the payload via HasBits.  This
    // method does not bounds-check the payload; out-of-range reads will throw at the
    // underlying payload access.
    //
    // Width support: this implementation reads at most 8 source bytes.  That allows up to
    // 64 bits at a byte-aligned offset, or up to 56 bits at a non-byte-aligned offset (the
    // worst case being bit offset 7 plus 56 bits = bit 63, the last bit of byte 7).  Reads
    // that would exceed those limits return false rather than silently truncating.  All
    // current field definitions are 32 bits or smaller, well within both limits.  If a
    // wider non-aligned read is ever needed, this method must be extended to read a 9th
    // source byte.
    //
    // Parameters:
    //   payload    - The packet payload.  Treated as a contiguous bit stream.
    //   bitOffset  - The starting bit offset within the payload.  May be non-byte-aligned.
    //   bitLength  - The number of bits to read.  Must be in [1, 64] for byte-aligned reads
    //                or [1, 56] for non-byte-aligned reads.
    //   value      - On success, receives the extracted bits right-justified in a ulong.
    //                On failure, set to 0 and must not be used.
    //
    // Returns:
    //   true   - The read succeeded; value holds the extracted bits.
    //   false  - bitLength is out of range (zero, or wider than this method supports at the
    //            given bit offset).  value is set to 0.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private bool TryReadBitsLE(ReadOnlySpan<byte> payload, uint bitOffset, uint bitLength,
        out ulong value)
    {
        value = 0ul;

        if (bitLength == 0u)
        {
            return false;
        }

        if (bitLength > 64u)
        {
            return false;
        }

        uint bitShift = bitOffset % 8u;
        if (bitShift > 0u && bitLength > 56u)
        {
            return false;
        }

        uint byteOffset = bitOffset / 8u;
        uint lastBitExclusive = bitShift + bitLength;
        uint byteCount = (lastBitExclusive + 7u) / 8u;

        ulong assembled = 0ul;
        for (uint byteIndex = 0u; byteIndex < byteCount; byteIndex++)
        {
            ulong sourceByte = payload[(int)(byteOffset + byteIndex)];
            assembled = assembled | (sourceByte << (int)(byteIndex * 8u));
        }

        ulong shifted = assembled >> (int)bitShift;

        ulong mask;
        if (bitLength == 64u)
        {
            mask = ulong.MaxValue;
        }
        else
        {
            mask = (1ul << (int)bitLength) - 1ul;
        }

        value = shifted & mask;
        return true;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SignExtend
    //
    // Treats the low bitLength bits of raw as a signed integer in two's-complement form and
    // returns the value sign-extended to a 32-bit signed int.  If the top bit of the bit
    // range (bit at position bitLength - 1) is set, the result is negative; otherwise
    // positive.
    //
    // Used by the signed integer encodings (Int16LE, Int32LE) to convert the raw bits
    // returned by TryReadBitsLE — which are right-justified and zero-extended — into a
    // properly-signed C# int.
    //
    // Parameters:
    //   raw        - The bits to interpret, right-justified in a ulong with all higher bits
    //                zero (the form returned by TryReadBitsLE on success).
    //   bitLength  - The width of the signed value in bits.  Must be in [1, 32]; widths
    //                outside that range fall through with the raw low bits cast to int,
    //                which is acceptable because ExtractCollection has already validated the field
    //                via TryReadBitsLE before calling this.
    //
    // Returns:
    //   The sign-extended 32-bit signed integer.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private int SignExtend(ulong raw, uint bitLength)
    {
        if (bitLength == 0u || bitLength >= 32u)
        {
            return (int)raw;
        }

        ulong signBit = 1ul << (int)(bitLength - 1u);
        if ((raw & signBit) == 0ul)
        {
            return (int)raw;
        }

        ulong fillMask = ~((1ul << (int)bitLength) - 1ul);
        ulong extended = raw | fillMask;
        return (int)extended;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ExtractFloatLE
    //
    // Reads a 32-bit IEEE single-precision float in little-endian bit order from the payload
    // at the given bit offset and stores it in the slot.  The bits are read via
    // TryReadBitsLE and reinterpreted as a float without any numeric conversion — the bit
    // pattern is the float.
    //
    // On any read failure the slot is left in its default Empty state.  HasBits has already
    // confirmed the payload has enough bytes; failures here would mean the bit length is
    // out of range for TryReadBitsLE, which for a properly defined float field (BitLength
    // of 32) cannot happen.
    //
    // Parameters:
    //   payload    - The packet payload being decoded.
    //   bitOffset  - The bit offset to read from.  Caller-computed: definition.BitOffset
    //                for required fields, the running offset for optional fields.
    //   bitLength  - The number of bits to read.  Should be 32 for a standard IEEE single;
    //                other widths are read but the result is undefined.
    //   slot       - The slot to fill.  Already has its name set.  Stays Empty on failure.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void ExtractFloatLE(ReadOnlySpan<byte> payload, uint bitOffset, uint bitLength,
        ref FieldSlot slot)
    {
        ulong raw;
        if (TryReadBitsLE(payload, bitOffset, bitLength, out raw) == false)
        {
            return;
        }

        int bits = (int)raw;
        float value = BitConverter.Int32BitsToSingle(bits);
        slot.SetFloat(value);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ExtractNullTerminatedString
    //
    // Decodes a null-terminated ASCII string beginning at the given bit offset, which must
    // be byte-aligned.  The wire bytes up to but not including the terminator are stored
    // in the slot.  If the offset lies past the payload, or no terminator exists in the
    // remaining payload, the slot is left unset.
    //
    // payload:    The application payload being decoded.
    // bitOffset:  Bit offset into the payload where the string begins.
    // bag:        The bag that owns the slot; supplies the field name for logging.
    // slot:       The slot to receive the decoded string.
    //
    // Returns:    Number of bytes consumed including the terminator, or 0 if no string
    //             was decoded.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private uint ExtractNullTerminatedString(ReadOnlySpan<byte> payload, uint bitOffset,
        FieldBag bag, ref FieldSlot slot)
    {
        uint byteOffset = bitOffset / 8u;
        if (byteOffset >= (uint)payload.Length)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractNullTerminatedString: field '"
                + slot.GetName(bag) + "' byteOffset " + byteOffset + " is at or past payload length "
                + payload.Length + ", slot left empty", LogLevel.Error);
            return 0;
        }
        ReadOnlySpan<byte> tail = payload.Slice((int)byteOffset);
        int nullIndex = tail.IndexOf((byte)0x00);
        if (nullIndex < 0)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractNullTerminatedString: field '"
                + slot.GetName(bag) + "' at byteOffset " + byteOffset
                + " has no null terminator within remaining " + tail.Length
                + " bytes, slot left empty", LogLevel.Error);
            return 0;
        }
        ReadOnlySpan<byte> stringBytes = tail.Slice(0, nullIndex);
        slot.SetStringType(bag, FieldType.NullTerminatedString);
        if (stringBytes.Length > 0)
        {
            int logLength = stringBytes.Length > 100 ? 100 : stringBytes.Length;
            string logString = System.Text.Encoding.ASCII.GetString(stringBytes.Slice(0, logLength));
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractNullTerminatedString: field '"
                + slot.GetName(bag) + "' at byteOffset " + byteOffset
                + " value='" + logString + "' length=" + stringBytes.Length, LogLevel.Trace);
        }

        return (uint)stringBytes.Length + 1;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ExtractLengthPrefixedString
    //
    // Reads a uint32 little-endian length prefix at the given byte offset (derived from
    // the bit offset), then reads that many bytes immediately following as an ASCII
    // string.  BitLength is not used by this encoding; the length prefix determines the
    // string length.  The string is stored at its full declared length.
    //
    // On any failure the slot is left in its default Empty state and the failure is logged.
    // Handlers that care about a specific failure can detect it by checking the slot's type
    // tag after extraction.
    //
    // A length prefix of zero is a successful decode producing a zero-length string;
    // the slot's type becomes AsciiString and its payload length is zero.  This is
    // distinguishable from a failure (which leaves the slot Empty).
    //
    // Parameters:
    //   payload    - The packet payload being decoded.
    //   bitOffset  - The bit offset to read from.  Caller-computed: definition.BitOffset
    //                for required fields, the running offset for optional fields.  Divided
    //                by 8 to produce the byte offset; non-byte-aligned length-prefixed
    //                strings are not supported and would mis-locate the prefix.
    //   bag        - The bag that owns the slot; supplies the field name for logging.
    //   slot       - The slot to fill.  Already has its name set.  Stays Empty on failure.
    //
    // Returns:
    //   The wire length of the extracted string (in bytes) including the prefix, or 0 on
    //   failure.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private uint ExtractLengthPrefixedString(ReadOnlySpan<byte> payload, uint bitOffset,
        FieldBag bag, ref FieldSlot slot)
    {
        uint byteOffset = bitOffset / 8u;
        if (byteOffset + 4u > (uint)payload.Length)
        {
            DebugLog.Write(LogChannel.Fields,
                $"FieldExtractor.ExtractLengthPrefixedString: field '{slot.GetName(bag)}' length prefix at byte {byteOffset} " +
                $"exceeds payload length {(uint)payload.Length}, slot not set", LogLevel.Error);
            return 0;
        }
        uint declaredLength = BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice((int)byteOffset));
        uint stringStart = byteOffset + 4u;
        uint available = (uint)payload.Length - stringStart;
        if (declaredLength > available)
        {
            DebugLog.Write(LogChannel.Fields,
                $"FieldExtractor.ExtractLengthPrefixedString: field '{slot.GetName(bag)}' declared length {declaredLength} " +
                $"at byte {byteOffset} exceeds available {available}, slot not set", LogLevel.Error);
            return 0;
        }

        ReadOnlySpan<byte> stringBytes = payload.Slice((int)stringStart, (int)declaredLength);
        slot.SetStringType(bag, FieldType.LengthPrefixedString);

        DebugLog.Write(LogChannel.Fields,
            $"FieldExtractor.ExtractLengthPrefixedString: field '{slot.GetName(bag)}' stored {declaredLength} bytes " +
            $"from byte {stringStart}", LogLevel.Trace);

        return declaredLength + 4u;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ExtractUIntMsb
    //
    // Reads an unsigned integer value packed MSB-first within each byte.  No sign bit;
    // all bits contribute to the unsigned magnitude.
    //
    // On any read failure the slot is left in its default Empty state.
    //
    // Parameters:
    //   payload    - The packet payload being decoded.
    //   bitOffset  - The bit offset to read from.
    //   bitLength  - The total number of bits.  Must be at least 1 and at most 32.
    //   slot       - The slot to fill.  Already has its name set.  Stays Empty on failure.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void ExtractUIntMsb(ReadOnlySpan<byte> payload, uint bitOffset,
        uint bitLength, ref FieldSlot slot)
    {
        if (bitLength < 1u || bitLength > 32u)
        {
            return;
        }

        uint bitPosition = bitOffset;
        uint bitsLeft = bitLength;
        uint result = 0u;

        while (bitsLeft > 0u)
        {
            uint byteIndex = bitPosition / 8u;
            uint bitInByte = bitPosition % 8u;
            uint bitsInThisByte = 8u - bitInByte;

            uint bitsToTake;
            if (bitsLeft < bitsInThisByte)
            {
                bitsToTake = bitsLeft;
            }
            else
            {
                bitsToTake = bitsInThisByte;
            }

            uint shift = bitsInThisByte - bitsToTake;
            uint mask = (1u << (int)bitsToTake) - 1u;
            uint chunk = ((uint)payload[(int)byteIndex] >> (int)shift) & mask;

            result = (result << (int)bitsToTake) | chunk;
            bitPosition = bitPosition + bitsToTake;
            bitsLeft = bitsLeft - bitsToTake;
        }

        slot.SetUInt(result);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ExtractSignMagnitudeMsb
    //
    // Reads a signed coordinate value packed MSB-first within each byte, sign-magnitude
    // encoded (first bit is the sign, 1 = negative; remaining bits are the unsigned
    // magnitude), then divides by Divisor.
    //
    // This is the bit-reading convention of the EQ client shared with BitReader.
    // It is distinct from the LSB-first /
    // two's-complement encoding used by ExtractSignExtendedDiv8 — they must not be
    // confused; values decoded with the wrong convention will be wrong, sometimes
    // wildly so.
    //
    // On any read failure the slot is left in its default Empty state.
    //
    // Parameters:
    //   payload    - The packet payload being decoded.
    //   bitOffset  - The bit offset to read from.
    //   bitLength  - The total number of bits including the sign bit.  Must be at least 2
    //                (one sign bit + one magnitude bit) and at most 32.
    //   divisor    - Divisor used to create a floating point value.
    //   slot       - The slot to fill.  Already has its name set.  Stays Empty on failure.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void ExtractSignMagnitudeMsb(ReadOnlySpan<byte> payload, uint bitOffset,
        uint bitLength, float divisor, ref FieldSlot slot)
    {
        if (bitLength < 2u || bitLength > 32u)
        {
            return;
        }

        uint bitPosition = bitOffset;
        uint bitsLeft = bitLength;
        uint result = 0u;

        while (bitsLeft > 0u)
        {
            uint byteIndex = bitPosition / 8u;
            uint bitInByte = bitPosition % 8u;
            uint bitsInThisByte = 8u - bitInByte;

            uint bitsToTake;
            if (bitsLeft < bitsInThisByte)
            {
                bitsToTake = bitsLeft;
            }
            else
            {
                bitsToTake = bitsInThisByte;
            }

            uint shift = bitsInThisByte - bitsToTake;
            uint mask = (1u << (int)bitsToTake) - 1u;
            uint chunk = ((uint)payload[(int)byteIndex] >> (int)shift) & mask;

            result = (result << (int)bitsToTake) | chunk;
            bitPosition = bitPosition + bitsToTake;
            bitsLeft = bitsLeft - bitsToTake;
        }

        uint signBit = result >> (int)(bitLength - 1u);
        uint magnitudeMask = (1u << (int)(bitLength - 1u)) - 1u;
        uint magnitude = result & magnitudeMask;

        int signedValue;
        if (signBit != 0u)
        {
            signedValue = -(int)magnitude;
        }
        else
        {
            signedValue = (int)magnitude;
        }

        float fValue = signedValue / divisor;
        slot.SetFloat(fValue);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ExtractSignMagnitudeLsb
    //
    // Reads a sign-extended fixed-point coordinate value at the given bit offset and bit
    // length, then divides by 8.0 to convert to a floating-point world coordinate.  Used
    // by MobUpdate / NpcMoveUpdate position fields, which pack each coordinate as a
    // signed integer (commonly 19 bits) in units of 1/8 world unit.
    //
    // On any read failure the slot is left in its default Empty state.
    //
    // Parameters:
    //   payload    - The packet payload being decoded.
    //   bitOffset  - The bit offset to read from.  Caller-computed: definition.BitOffset
    //                for required fields, the running offset for optional fields.
    //   bitLength  - The number of bits in the packed signed integer; the divide by 8 is
    //                implicit in the encoding.
    //   slot       - The slot to fill.  Already has its name set.  Stays Empty on failure.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void ExtractSignMagnitudeLsb(ReadOnlySpan<byte> payload, uint bitOffset,
        uint bitLength, float divisor, ref FieldSlot slot)
    {
        ulong raw;
        if (TryReadBitsLE(payload, bitOffset, bitLength, out raw) == false)
        {
            return;
        }

        int signedValue = SignExtend(raw, bitLength);
        float fValue = signedValue / divisor;
        slot.SetFloat(fValue);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ExtractBlob
    //
    // Reads byteCount raw bytes from the payload at the given bit offset, which must be
    // byte-aligned, and stores them in the slot via SetBlob.  On any failure the slot is
    // left in its default Empty state.
    //
    // payload:     The packet payload being decoded.
    // bitOffset:   Bit offset into the payload where the blob begins.  Must be byte-aligned.
    // byteCount:   Number of bytes to read.
    // bag:         The bag that owns the slot; receives the blob bytes into its arena.
    // slot:        The slot to fill.
    //
    // Returns:     The number of bytes consumed, or 0 on failure.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private uint ExtractBlob(ReadOnlySpan<byte> payload, uint bitOffset, uint byteCount,
        FieldBag bag, ref FieldSlot slot)
    {
        uint byteOffset = bitOffset / 8u;

        DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractBlob: byteOffset=" + byteOffset
            + " byteCount=" + byteCount, LogLevel.Trace);

        if (byteOffset + byteCount > (uint)payload.Length)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractBlob: ran off payload at byteOffset="
                + byteOffset + " byteCount=" + byteCount + " payloadLength=" + payload.Length,
                LogLevel.Warn);
            return 0u;
        }

        slot.SetBlob(bag, payload.Slice((int)byteOffset, (int)byteCount));

        DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractBlob: stored " + byteCount
            + " bytes", LogLevel.Trace);

        return byteCount;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // ExtractUIntArray
    //
    // Reads byteCount raw bytes from the payload at the given bit offset, which must be
    // byte-aligned, and stores them in the slot via SetUIntArray as a run of 32-bit
    // unsigned integers in wire order.  The byte count must be a multiple of four.  On any
    // failure the slot is left in its default Empty state.
    //
    // payload:     The packet payload being decoded.
    // bitOffset:   Bit offset into the payload where the array begins.  Must be byte-aligned.
    // byteCount:   Number of bytes to read; must be a multiple of four.
    // bag:         The bag that owns the slot; receives the array bytes into its arena.
    // slot:        The slot to fill.
    //
    // Returns:     The number of bytes consumed, or 0 on failure.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private uint ExtractUIntArray(ReadOnlySpan<byte> payload, uint bitOffset, uint byteCount,
        FieldBag bag, ref FieldSlot slot)
    {
        uint byteOffset = bitOffset / 8u;
        DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractUIntArray: byteOffset=" + byteOffset
            + " byteCount=" + byteCount, LogLevel.Trace);

        if ((byteCount % 4u) != 0u)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractUIntArray: byteCount="
                + byteCount + " is not a multiple of 4, slot left empty", LogLevel.Error);
            return 0u;
        }

        if (byteOffset + byteCount > (uint)payload.Length)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractUIntArray: ran off payload at byteOffset="
                + byteOffset + " byteCount=" + byteCount + " payloadLength=" + payload.Length,
                LogLevel.Warn);
            return 0u;
        }

        slot.SetUIntArray(bag, payload.Slice((int)byteOffset, (int)byteCount));
        DebugLog.Write(LogChannel.Fields, "FieldExtractor.ExtractUIntArray: stored "
            + (byteCount / 4u) + " elements", LogLevel.Trace);
        return byteCount;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // EvaluatePredicateProgram
    //
    // Evaluates a predicate program against the given bag by walking its steps in postfix
    // order with a stack of results sized to the program's maximum depth.  A Comparison step
    // evaluates its comparison and pushes the result.  And and Or pop two results and push
    // their conjunction or disjunction.  Not inverts the result on top of the stack.  Every
    // Comparison step is evaluated; there is no short-circuit.
    //
    // A program with null steps carries no predicate and holds.  A program whose steps do not
    // fit its maximum depth, pop from an empty stack, carry an unknown kind, or leave other
    // than one result is a broken predicate definition and halts the process via FailFast
    // with the failure details preserved in the Fields log channel.
    //
    // bag:      The bag containing the source slots of the program's comparisons.
    // program:  The resolved predicate program to evaluate.
    //
    // Returns:  The program's result.  Does not return when the program is broken.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private bool EvaluatePredicateProgram(FieldBag bag, PredicateProgram program)
    {
        PredicateStep[]? steps = program.Steps;
        if (steps == null)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.EvaluatePredicateProgram: no steps, "
                + "predicate holds", LogLevel.Trace);
            return true;
        }

        if (program.MaxDepth == 0)
        {
            string message = "FieldExtractor.EvaluatePredicateProgram: program of " + steps.Length
                + " step(s) has maximum depth 0 -- broken predicate definition, aborting";
            DebugLog.WriteMultiline(LogChannel.Fields, message + Environment.NewLine
                + Environment.StackTrace, LogLevel.Error);
            Environment.FailFast(message);
            return false;
        }

        Span<bool> results = stackalloc bool[(int)program.MaxDepth];
        uint depth = 0;

        for (int stepIndex = 0; stepIndex < steps.Length; stepIndex++)
        {
            PredicateStepKind kind = steps[stepIndex].Kind;

            if (kind == PredicateStepKind.Comparison)
            {
                if (depth >= program.MaxDepth)
                {
                    string message = "FieldExtractor.EvaluatePredicateProgram: step " + stepIndex
                        + " pushes past maximum depth " + program.MaxDepth
                        + " -- broken predicate definition, aborting";
                    DebugLog.WriteMultiline(LogChannel.Fields, message + Environment.NewLine
                        + Environment.StackTrace, LogLevel.Error);
                    Environment.FailFast(message);
                    return false;
                }

                bool comparisonResult = EvaluatePredicate(bag, steps[stepIndex].Comparison);
                results[(int)depth] = comparisonResult;
                depth++;

                DebugLog.Write(LogChannel.Fields, "FieldExtractor.EvaluatePredicateProgram: step "
                    + stepIndex + " Comparison on slot " + steps[stepIndex].Comparison.SourceSlot
                    + " is " + comparisonResult + ", depth now " + depth, LogLevel.Trace);
            }
            else if ((kind == PredicateStepKind.And) || (kind == PredicateStepKind.Or))
            {
                if (depth < 2)
                {
                    string message = "FieldExtractor.EvaluatePredicateProgram: step " + stepIndex
                        + " " + kind + " needs 2 results but the stack holds " + depth
                        + " -- broken predicate definition, aborting";
                    DebugLog.WriteMultiline(LogChannel.Fields, message + Environment.NewLine
                        + Environment.StackTrace, LogLevel.Error);
                    Environment.FailFast(message);
                    return false;
                }

                bool right = results[(int)(depth - 1)];
                bool left = results[(int)(depth - 2)];
                bool combined;
                if (kind == PredicateStepKind.And)
                {
                    combined = left && right;
                }
                else
                {
                    combined = left || right;
                }

                depth--;
                results[(int)(depth - 1)] = combined;

                DebugLog.Write(LogChannel.Fields, "FieldExtractor.EvaluatePredicateProgram: step "
                    + stepIndex + " " + kind + " of " + left + " and " + right + " is " + combined
                    + ", depth now " + depth, LogLevel.Trace);
            }
            else if (kind == PredicateStepKind.Not)
            {
                if (depth < 1)
                {
                    string message = "FieldExtractor.EvaluatePredicateProgram: step " + stepIndex
                        + " Not on an empty stack -- broken predicate definition, aborting";
                    DebugLog.WriteMultiline(LogChannel.Fields, message + Environment.NewLine
                        + Environment.StackTrace, LogLevel.Error);
                    Environment.FailFast(message);
                    return false;
                }

                bool inverted = !results[(int)(depth - 1)];
                results[(int)(depth - 1)] = inverted;

                DebugLog.Write(LogChannel.Fields, "FieldExtractor.EvaluatePredicateProgram: step "
                    + stepIndex + " Not gives " + inverted + ", depth now " + depth, LogLevel.Trace);
            }
            else
            {
                string message = "FieldExtractor.EvaluatePredicateProgram: step " + stepIndex
                    + " has unknown kind " + kind + " -- broken predicate definition, aborting";
                DebugLog.WriteMultiline(LogChannel.Fields, message + Environment.NewLine
                    + Environment.StackTrace, LogLevel.Error);
                Environment.FailFast(message);
                return false;
            }
        }

        if (depth != 1)
        {
            string message = "FieldExtractor.EvaluatePredicateProgram: program of " + steps.Length
                + " step(s) leaves " + depth + " result(s) instead of 1 -- broken predicate "
                + "definition, aborting";
            DebugLog.WriteMultiline(LogChannel.Fields, message + Environment.NewLine
                + Environment.StackTrace, LogLevel.Error);
            Environment.FailFast(message);
            return false;
        }

        DebugLog.Write(LogChannel.Fields, "FieldExtractor.EvaluatePredicateProgram: program of "
            + steps.Length + " step(s) is " + results[0], LogLevel.Trace);
        return results[0];
    }


    ///////////////////////////////////////////////////////////////////////////////////////////////
    // EvaluatePredicate
    //
    // Evaluates the predicate against its source slot in the given bag, then inverts the
    // result when the predicate is negated.  The source slot must hold an integer type; any
    // other type means the gating field is absent or mistyped, which is a schema or
    // extraction integrity violation and halts the process via FailFast with the failure
    // details preserved in the Fields log channel.
    //
    // bag:        The bag containing the predicate's source slot.
    // predicate:  The predicate to evaluate.
    //
    // Returns:    The predicate result, after negation.  Does not return if the source slot
    //             is not an integer type.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private bool EvaluatePredicate(FieldBag bag, FieldPredicate predicate)
    {
        FieldType sourceType = bag.GetTypeAt(predicate.SourceSlot);

        bool result;
        if (sourceType == FieldType.UInt)
        {
            uint sourceValue = bag.GetUIntAt(predicate.SourceSlot);
            result = EvaluateInteger(sourceValue, false, predicate);
        }
        else if (sourceType == FieldType.Int)
        {
            int sourceValue = bag.GetIntAt(predicate.SourceSlot);
            result = EvaluateInteger(sourceValue, true, predicate);
        }
        else
        {
            string message = "FieldExtractor.EvaluatePredicate: source slot " + predicate.SourceSlot
                + " has type " + sourceType + ", which is not an integer the predicate can test; "
                + "the gating field is absent or mistyped, packet or schema is broken -- aborting";
            DebugLog.WriteMultiline(LogChannel.Fields, message + Environment.NewLine
                + Environment.StackTrace, LogLevel.Error);
            Environment.FailFast(message);
            return false;
        }

        if (predicate.Negated == true)
        {
            result = !result;
        }

        return result;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // OperandValue
    //
    // Converts one predicate operand to an Int128 for comparison against an integer source.
    // A 32-bit operand (UInt or Int) is read by its raw 32 bits in the source's signedness: as
    // uint against an unsigned source and as int against a signed source, so a literal of -1
    // matches an unsigned source value of 0xFFFFFFFF.  A 64-bit operand (UInt64 or Int64) is
    // read in its own signedness and compares by value.
    //
    // Parameters:
    //   operand         - The operand to convert.
    //   sourceIsSigned  - true when the source field is signed, false when it is unsigned.
    //
    // Returns:
    //   The operand's value as an Int128.  Does not return for an operand that is not an
    //   integer kind.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private Int128 OperandValue(PredicateOperand operand, bool sourceIsSigned)
    {
        if ((operand.Kind == PredicateOperandKind.UInt) || (operand.Kind == PredicateOperandKind.Int))
        {
            uint rawBits = unchecked((uint)operand.Bits);
            if (sourceIsSigned == true)
            {
                return unchecked((int)rawBits);
            }
            return rawBits;
        }

        if (operand.Kind == PredicateOperandKind.UInt64)
        {
            return operand.Bits;
        }

        if (operand.Kind == PredicateOperandKind.Int64)
        {
            return unchecked((long)operand.Bits);
        }

        string message = "FieldExtractor.OperandValue: operand of kind " + operand.Kind
            + " is not an integer and cannot be compared with an integer source -- "
            + "broken predicate definition, aborting";

        DebugLog.WriteMultiline(LogChannel.Fields, message + Environment.NewLine
            + Environment.StackTrace, LogLevel.Error);

        Environment.FailFast(message);
        return 0;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // EvaluateInteger
    //
    // Applies the predicate's operator to an integer source value, comparing against the
    // predicate's operands converted for the source's signedness.  Every operator other than
    // In tests the first operand.  BitmaskNonZero is satisfied when (source & operand) is
    // non-zero and applies only to an unsigned source.  Equal, NotEqual, Greater,
    // GreaterOrEqual, Less, and LessOrEqual compare by value.  In is satisfied when the source
    // equals any one of the operands.  Negation is not applied here.
    //
    // Parameters:
    //   sourceValue     - The source field's value, widened to Int128.
    //   sourceIsSigned  - true when the source field is signed, false when it is unsigned.
    //   predicate       - The resolved predicate carrying the operator and operands.
    //
    // Returns:
    //   true when the comparison holds, false otherwise.  Does not return when the predicate
    //   has no operands, applies & to a signed source, or carries an unhandled operator.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private bool EvaluateInteger(Int128 sourceValue, bool sourceIsSigned, FieldPredicate predicate)
    {
        PredicateOperand[]? operands = predicate.Operands;
        if ((operands == null) || (operands.Length == 0))
        {
            string message = "FieldExtractor.EvaluateInteger: predicate op '" + predicate.Op
                + "' has no operands -- broken predicate definition, aborting";

            DebugLog.WriteMultiline(LogChannel.Fields, message + Environment.NewLine
                + Environment.StackTrace, LogLevel.Error);

            Environment.FailFast(message);
            return false;
        }

        if (predicate.Op == PredicateOp.In)
        {
            for (int operandIndex = 0; operandIndex < operands.Length; operandIndex++)
            {
                if (sourceValue == OperandValue(operands[operandIndex], sourceIsSigned))
                {
                    return true;
                }
            }
            return false;
        }

        Int128 operandValue = OperandValue(operands[0], sourceIsSigned);

        bool result;
        switch (predicate.Op)
        {
            case PredicateOp.BitmaskNonZero:
                {
                    if (sourceIsSigned == true)
                    {
                        string message = "FieldExtractor.EvaluateInteger: BitmaskNonZero applied to a "
                            + "signed source field; a bitmask test requires an unsigned field -- "
                            + "broken schema definition, aborting";

                        DebugLog.WriteMultiline(LogChannel.Fields, message + Environment.NewLine
                            + Environment.StackTrace, LogLevel.Error);

                        Environment.FailFast(message);
                        result = false;
                        break;
                    }

                    result = (sourceValue & operandValue) != 0;
                    break;
                }

            case PredicateOp.Equal:
                result = sourceValue == operandValue;
                break;

            case PredicateOp.NotEqual:
                result = sourceValue != operandValue;
                break;

            case PredicateOp.Greater:
                result = sourceValue > operandValue;
                break;

            case PredicateOp.GreaterOrEqual:
                result = sourceValue >= operandValue;
                break;

            case PredicateOp.Less:
                result = sourceValue < operandValue;
                break;

            case PredicateOp.LessOrEqual:
                result = sourceValue <= operandValue;
                break;

            default:
                {
                    string message = "FieldExtractor.EvaluateInteger: unhandled predicate op '"
                        + predicate.Op + "' -- broken predicate definition, aborting";

                    DebugLog.WriteMultiline(LogChannel.Fields, message + Environment.NewLine
                        + Environment.StackTrace, LogLevel.Error);

                    Environment.FailFast(message);
                    result = false;
                    break;
                }
        }

        return result;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // CollectionOf
    //
    // Returns the collection handle of the active bag, letting a consumer discriminate which
    // collection the active bag decodes and read its slots accordingly.  The active bag is the
    // one selected by the most recently entered gate, or the root bag set when the extraction
    // completed.
    //
    // Returns:  The collection handle the active bag decodes.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public CollectionHandle CollectionOf()
    {
        return _bags[(int)(uint)_activeBag].Collection;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // GetIntAt
    //
    // Reads the slot as a 32-bit signed integer from the active bag.  Forwards to the bag's
    // own accessor, which FailFasts on a read failure.  The active bag is the one selected by
    // the most recently entered gate, or the root bag set when the extraction completed.
    //
    // slot:  The slot to read.
    //
    // Returns:  The slot's signed integer value.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public int GetIntAt(SlotId slot)
    {
        return _bags[(int)(uint)_activeBag].GetIntAt(slot);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // GetUIntAt
    //
    // Reads the slot as a 32-bit unsigned integer from the active bag.  Forwards to the bag's
    // own accessor, which FailFasts on a read failure.  The active bag is the one selected by
    // the most recently entered gate, or the root bag set when the extraction completed.
    //
    // slot:  The slot to read.
    //
    // Returns:  The slot's unsigned integer value.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public uint GetUIntAt(SlotId slot)
    {
        return _bags[(int)(uint)_activeBag].GetUIntAt(slot);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // GetInt64At
    //
    // Reads the slot as a 64-bit signed integer from the active bag.  Forwards to the bag's
    // own accessor, which FailFasts on a read failure.  The active bag is the one selected by
    // the most recently entered gate, or the root bag set when the extraction completed.
    //
    // slot:  The slot to read.
    //
    // Returns:  The slot's signed 64-bit integer value.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public long GetInt64At(SlotId slot)
    {
        return _bags[(int)(uint)_activeBag].GetInt64At(slot);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // GetUInt64At
    //
    // Reads the slot as a 64-bit unsigned integer from the active bag.  Forwards to the bag's
    // own accessor, which FailFasts on a read failure.  The active bag is the one selected by
    // the most recently entered gate, or the root bag set when the extraction completed.
    //
    // slot:  The slot to read.
    //
    // Returns:  The slot's unsigned 64-bit integer value.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public ulong GetUInt64At(SlotId slot)
    {
        return _bags[(int)(uint)_activeBag].GetUInt64At(slot);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // GetFloatAt
    //
    // Reads the slot as a 32-bit float from the active bag.  Forwards to the bag's own
    // accessor, which FailFasts on a read failure.  The active bag is the one selected by the
    // most recently entered gate, or the root bag set when the extraction completed.
    //
    // slot:  The slot to read.
    //
    // Returns:  The slot's float value.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public float GetFloatAt(SlotId slot)
    {
        return _bags[(int)(uint)_activeBag].GetFloatAt(slot);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // GetDoubleAt
    //
    // Reads the slot as a 64-bit IEEE double from the active bag.  Forwards to the bag's own
    // accessor, which FailFasts on a read failure.  The active bag is the one selected by the
    // most recently entered gate, or the root bag set when the extraction completed.
    //
    // slot:  The slot to read.
    //
    // Returns:  The slot's double value.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public double GetDoubleAt(SlotId slot)
    {
        return _bags[(int)(uint)_activeBag].GetDoubleAt(slot);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // GetBytesAt
    //
    // Reads the slot as a span over its ASCII string bytes from the active bag.  Forwards to
    // the bag's own accessor, which FailFasts on a read failure.  The active bag is the one
    // selected by the most recently entered gate, or the root bag set when the extraction
    // completed.
    //
    // The returned span is valid only until the bag is cleared or released, or as long as
    // the payload for a string held in the payload.
    //
    // slot:     The slot to read.
    // payload:  The payload the active bag was extracted from.
    //
    // Returns:  The span over the slot's string bytes.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public ReadOnlySpan<byte> GetBytesAt(SlotId slot, ReadOnlySpan<byte> payload)
    {
        return _bags[(int)(uint)_activeBag].GetBytesAt(slot, payload);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // GetUIntSpanAt
    //
    // Reads the slot at the given index in the active bag as a read-only span of 32-bit
    // unsigned integers, resolved from that bag's arena with no copying.
    //
    // slot:     The slot identifier to read.
    //
    // Returns:  The span over the slot's uint elements; empty for a zero-length array.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public ReadOnlySpan<uint> GetUIntSpanAt(SlotId slot)
    {
        return _bags[(int)(uint)_activeBag].GetUIntSpanAt(slot);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // GetStringAt
    //
    // Reads the slot as an ASCII string from the active bag, decoding the slot's bytes into
    // a newly-allocated string.  Forwards to the bag's GetBytesAt accessor for the bytes,
    // which FailFasts on a read failure, then decodes them as ASCII.  The active bag is the
    // one selected by the most recently entered gate, or the root bag set when the
    // extraction completed.
    //
    // The returned string is an independent copy with no reference back to the arena or the
    // payload, so it stays valid after the bag is released and after the payload is gone.
    //
    // slot:     The slot to read.
    // payload:  The payload the active bag was extracted from.
    //
    // Returns:  The slot's decoded ASCII string.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public string GetStringAt(SlotId slot, ReadOnlySpan<byte> payload)
    {
        ReadOnlySpan<byte> bytes = _bags[(int)(uint)_activeBag].GetBytesAt(slot, payload);
        string value = System.Text.Encoding.ASCII.GetString(bytes);

        return value;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // GetBlobAt
    //
    // Reads the slot as a span over its raw blob bytes from the active bag.  Forwards to
    // the bag's own accessor, which FailFasts on a read failure.  The active bag is the one
    // selected by the most recently entered gate, or the root bag set when the extraction
    // completed.
    //
    // The returned span is valid only until the bag is cleared or released; after that the
    // arena bytes may belong to a new tenant.
    //
    // slot:  The slot to read.
    //
    // Returns:  The span over the slot's blob bytes.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public ReadOnlySpan<byte> GetBlobAt(SlotId slot)
    {
        return _bags[(int)(uint)_activeBag].GetBlobAt(slot);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // GetGateAt
    //
    // Reads the gate-encoded slot from the active bag and returns the handle of the child gate
    // it decoded through.  Forwards to the bag's own accessor, which FailFasts on a read
    // failure.  The active bag is the one selected by the most recently entered, or the root
    // bag set when the extraction completed.  The returned handle selects an instance of the
    // child gate.
    //
    // slot:  The gate-encoded slot to read.
    //
    // Returns:  The handle of the child gate.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public GateHandle GetGateAt(SlotId slot)
    {
        return _bags[(int)(uint)_activeBag].GetGateAt(slot);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // EnterGate
    //
    // Selects an instance bag of the given gate as the active bag, the bag the handle-keyed
    // reads resolve a SlotId against.  Walks the gate's instance chain from Head through each
    // bag's NextBag into the child index in instance order, then sets the active bag to the
    // entry at bagIndex.  The walk runs on every call: each call may select a bag in an
    // unrelated part of the tree, so no index is carried between calls.
    //
    // A walked count that disagrees with the gate's BagCount, or a bagIndex outside the walked
    // range, is an integrity failure and halts the process via FailFast.
    //
    // gateHandle:      The handle of the gate whose instance bag to select.
    // bagIndex:  The instance index within the gate, in [0, BagCount).
    //
    // Returns:  The gate's instance bag count.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public uint EnterGate(GateHandle gateHandle, uint bagIndex)
    {
        String gateName = GateNameOf(gateHandle);
        Gate gateObject = _gates[(int)(uint)gateHandle];
        uint count = gateObject.BagCount;

        if ((uint)_childIndex.Length < count)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.EnterGate: growing child index from "
                + _childIndex.Length + " to " + count, LogLevel.Trace);
            Array.Resize(ref _childIndex, (int)count);
        }

        uint filled = 0u;
        BagHandle walk = gateObject.Head;
        while (walk.Exists == true)
        {
            _childIndex[(int)filled] = walk;
            filled = filled + 1u;
            walk = _bags[(int)(uint)walk].NextBag;
        }

        if (filled != count)
        {
            string failure = "FieldExtractor.EnterGate: gate " + gateHandle + " (" + gateName + ") walked " + filled
                + " instance bags but BagCount is " + count + "; instance chain and count disagree";
            DebugLog.WriteMultiline(LogChannel.Fields, failure + Environment.NewLine
                + Environment.StackTrace, LogLevel.Error);
            Environment.FailFast(failure);
        }

        if (bagIndex >= count)
        {
            string failure = "FieldExtractor.EnterGate: gate " + gateHandle + " (" + gateName + ") bagIndex " + bagIndex
                + " out of range [0, " + count + ")";
            DebugLog.WriteMultiline(LogChannel.Fields, failure + Environment.NewLine
                + Environment.StackTrace, LogLevel.Error);
            Environment.FailFast(failure);
        }

        _activeBag = _childIndex[(int)bagIndex];

        DebugLog.Write(LogChannel.Fields, "FieldExtractor.EnterGate: gate " + gateHandle
            + " (" + gateName + ") selected instance " + bagIndex + " of " + count + ", active bag " + _activeBag, LogLevel.Trace);

        return count;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ParsePathSegment
    //
    // Splits one path segment into a collection name and an instance index.  A segment is
    // either a bare name ("Item"), giving index 0, or a name with a bracketed index
    // ("Item[3]").  The name must be non-empty and the index must be a valid unsigned
    // decimal number.
    //
    // segment:  The path segment to parse.
    // name:     Receives the collection name, or empty string on failure.
    // index:    Receives the instance index, or 0 on failure.
    //
    // Returns:  true when the segment parsed; false when the segment is malformed.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private bool ParsePathSegment(string segment, out string name, out uint index)
    {
        name = string.Empty;
        index = 0u;

        if (string.IsNullOrEmpty(segment) == true)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ParsePathSegment: empty segment",
                LogLevel.Warn);
            return false;
        }

        int bracketStart = segment.IndexOf('[');
        if (bracketStart < 0)
        {
            name = segment;
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ParsePathSegment: '" + segment
                + "' parsed as name '" + name + "' index 0", LogLevel.Trace);
            return true;
        }

        if (bracketStart == 0)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ParsePathSegment: segment '"
                + segment + "' has no name before bracket", LogLevel.Warn);
            return false;
        }

        if (segment.EndsWith("]") == false)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ParsePathSegment: segment '"
                + segment + "' has unterminated bracket", LogLevel.Warn);
            return false;
        }

        string indexText = segment.Substring(bracketStart + 1,
            segment.Length - bracketStart - 2);
        if (uint.TryParse(indexText, out index) == false)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ParsePathSegment: segment '"
                + segment + "' has non-numeric index '" + indexText + "'", LogLevel.Warn);
            return false;
        }

        name = segment.Substring(0, bracketStart);
        DebugLog.Write(LogChannel.Fields, "FieldExtractor.ParsePathSegment: '" + segment
            + "' parsed as name '" + name + "' index " + index, LogLevel.Trace);
        return true;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // FindChildGate
    //
    // Walks the child-gate chain of the given bag looking for the gate whose child
    // collection matches the given handle.  The walk follows FirstChildGate through each
    // gate's NextSibling.
    //
    // bag:         The handle of the bag whose child gates to search.
    // collection:  The handle of the collection to match.
    //
    // Returns:  The handle of the matching gate, or GateHandle.None when the bag has no
    //           child gate for that collection.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private GateHandle FindChildGate(BagHandle bag, CollectionHandle collection)
    {
        if (bag.Exists == false)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.FindChildGate: BagHandle.None "
                + "passed while looking for collection (" + CollectionNameOf(collection) + ")",
                LogLevel.Warn);
            return GateHandle.None;
        }

        GateHandle walk = _bags[(int)(uint)bag].FirstChildGate;
        while (walk.Exists == true)
        {
            Gate gate = _gates[(int)(uint)walk];

            DebugLog.Write(LogChannel.Fields, "FieldExtractor.FindChildGate: bag has child "
                + "gate for collection (" + CollectionNameOf(gate.ChildCollection) + ")",
                LogLevel.Trace);

            if (gate.ChildCollection == collection)
            {
                DebugLog.Write(LogChannel.Fields, "FieldExtractor.FindChildGate: found gate '"
                    + GateNameOf(walk) + "' for collection (" + CollectionNameOf(collection)
                    + ")", LogLevel.Trace);
                return walk;
            }
            walk = gate.NextSibling;
        }

        DebugLog.Write(LogChannel.Fields, "FieldExtractor.FindChildGate: no child gate for "
            + "collection (" + CollectionNameOf(collection) + ")", LogLevel.Warn);
        return GateHandle.None;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ResolveGate
    //
    // Resolves a path of collection names to the gate addressed by the final segment.  A
    // path beginning with '/' resolves from the root gate's first instance bag; any other
    // path resolves from the active bag.  Segments are separated by '/'.  A segment is a
    // collection name with an optional bracketed instance index ("Item[3]", default 0),
    // "." for the current bag, or ".." for the parent bag.  Intermediate segments descend
    // through the named gate into its indexed instance bag; the final segment's gate is
    // returned without descending, so an index on the final segment is ignored.
    //
    // path:  The path to resolve.
    //
    // Returns:  The handle of the gate the final segment names, or GateHandle.None when
    //           any segment fails to resolve.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public GateHandle ResolveGate(string path)
    {
        if (string.IsNullOrEmpty(path) == true)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: empty path",
                LogLevel.Warn);
            return GateHandle.None;
        }

        PatchLevel patchLevel = GlassContext.CurrentPatchLevel;
        BagHandle currentBag;

        if (path[0] == '/')
        {
            if (_rootGate.Exists == false)
            {
                DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: absolute path '"
                    + path + "' but no extraction has completed", LogLevel.Warn);
                return GateHandle.None;
            }
            currentBag = _gates[(int)(uint)_rootGate].Head;
        }
        else
        {
            currentBag = _activeBag;
        }

        if (currentBag.Exists == false)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: path '" + path
                + "' has no starting bag", LogLevel.Warn);
            return GateHandle.None;
        }

        string[] segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: path '" + path
                + "' has no segments", LogLevel.Warn);
            return GateHandle.None;
        }

        for (uint segmentIndex = 0; segmentIndex < (uint)segments.Length; segmentIndex++)
        {
            string segment = segments[segmentIndex];
            bool isFinalSegment = (segmentIndex == (uint)segments.Length - 1u);

            if (segment == ".")
            {
                if (isFinalSegment == true)
                {
                    DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: path '"
                        + path + "' ends in '.', no gate to return", LogLevel.Warn);
                    return GateHandle.None;
                }
                DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: '.' segment, "
                    + "staying at current bag", LogLevel.Trace);
                continue;
            }

            if (segment == "..")
            {
                GateHandle parentGate = _bags[(int)(uint)currentBag].ParentGate;
                if (parentGate.Exists == false)
                {
                    DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: path '"
                        + path + "' segment '..' at root, no parent", LogLevel.Warn);
                    return GateHandle.None;
                }
                if (isFinalSegment == true)
                {
                    DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: path '"
                        + path + "' resolved to parent gate for collection ("
                        + CollectionNameOf(_gates[(int)(uint)parentGate].ChildCollection)
                        + ")", LogLevel.Trace);
                    return parentGate;
                }
                currentBag = _gates[(int)(uint)parentGate].ParentBag;
                if (currentBag.Exists == false)
                {
                    DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: path '"
                        + path + "' segment '..' reached the top, no parent bag",
                        LogLevel.Warn);
                    return GateHandle.None;
                }
                DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: '..' segment, "
                    + "moved up to collection ("
                    + CollectionNameOf(_bags[(int)(uint)currentBag].Collection) + ")",
                    LogLevel.Trace);
                continue;
            }

            string segmentName;
            uint instanceIndex;
            if (ParsePathSegment(segment, out segmentName, out instanceIndex) == false)
            {
                DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: path '" + path
                    + "' segment '" + segment + "' is malformed", LogLevel.Warn);
                return GateHandle.None;
            }

            CollectionHandle collection = GlassContext.PatchRegistry.GetCollectionHandle(
                patchLevel, segmentName);
            if (collection.Exists == false)
            {
                DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: path '" + path
                    + "' segment '" + segmentName + "' is not a collection in this patch",
                    LogLevel.Warn);
                return GateHandle.None;
            }

            GateHandle segmentGate = FindChildGate(currentBag, collection);
            if (segmentGate.Exists == false)
            {
                DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: path '" + path
                    + "' collection (" + segmentName + ") has no gate here", LogLevel.Warn);
                return GateHandle.None;
            }

            if (isFinalSegment == true)
            {
                if (segment.IndexOf('[') >= 0)
                {
                    DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: path '"
                        + path + "' final segment index ignored, result is a gate",
                        LogLevel.Warn);
                }
                DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: path '" + path
                    + "' resolved to gate for collection (" + segmentName + ")",
                    LogLevel.Trace);
                return segmentGate;
            }

            Gate gate = _gates[(int)(uint)segmentGate];
            if (instanceIndex >= gate.BagCount)
            {
                DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: path '" + path
                    + "' collection (" + segmentName + ") index " + instanceIndex
                    + " out of range [0, " + gate.BagCount + ")", LogLevel.Warn);
                return GateHandle.None;
            }

            BagHandle walk = gate.Head;
            for (uint step = 0; step < instanceIndex; step++)
            {
                walk = _bags[(int)(uint)walk].NextBag;
            }
            currentBag = walk;

            DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: descended into "
                + "collection (" + segmentName + ") instance " + instanceIndex,
                LogLevel.Trace);
        }

        DebugLog.Write(LogChannel.Fields, "FieldExtractor.ResolveGate: path '" + path
            + "' walk ended without resolving a gate", LogLevel.Warn);
        return GateHandle.None;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // GateNameOf
    //
    // Resolves the display name of the gate addressed by the given GateHandle.  Reads the
    // gate's Definition handle from the gate store and resolves it through the
    // PatchRegistry.  A handle that does not resolve produces a placeholder string rather
    // than failing, since this method exists to serve log messages.
    //
    // gateHandle:  The handle of the gate whose name to resolve.
    //
    // Returns:  The gate's name, or a placeholder identifying the unresolvable handle.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private string GateNameOf(GateHandle gateHandle)
    {
        if (gateHandle.Exists == false)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.GateNameOf: GateHandle.None passed",
                LogLevel.Warn);
            return "<no gate>";
        }

        if ((uint)gateHandle >= (uint)_gates.Count)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.GateNameOf: gate handle " + gateHandle
                + " out of range, " + _gates.Count + " gate(s) in store", LogLevel.Warn);
            return "<invalid gate " + gateHandle + ">";
        }

        GateDefinitionHandle definitionHandle = _gates[(int)(uint)gateHandle].Definition;

        GateDefinition gateDefinition;
        bool gateFound = GlassContext.PatchRegistry.TryGetGateDefinition(
            GlassContext.CurrentPatchLevel, definitionHandle, out gateDefinition);
        if (gateFound == false)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.GateNameOf: gate " + gateHandle
                + " has unresolvable definition handle " + definitionHandle, LogLevel.Warn);
            return "<unresolved gate " + gateHandle + ">";
        }

        return gateDefinition.Name;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // CollectionNameOf
    //
    // Resolves the display name of the collection addressed by the given CollectionHandle.
    // Resolves through the PatchRegistry.  A handle that does not resolve produces a
    // placeholder string rather than failing, since this method exists to serve log
    // messages.
    //
    // collectionHandle:  The handle of the collection whose name to resolve.
    //
    // Returns:  The collection's name, or a placeholder identifying the unresolvable handle.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private string CollectionNameOf(CollectionHandle collectionHandle)
    {
        if (collectionHandle.Exists == false)
        {
            DebugLog.Write(LogChannel.Fields, "FieldExtractor.CollectionNameOf: "
                + "CollectionHandle.None passed", LogLevel.Warn);
            return "<no collection>";
        }

        return GlassContext.PatchRegistry.GetCollectionName(collectionHandle);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // IsPresent
    //
    // Returns whether the slot holds a value in the active bag, letting a handler distinguish
    // an absent field from one present with a zero value.  Forwards to the bag's own accessor.
    // The active bag is the one selected by the most recently entered gate, or the root bag set when
    // the extraction completed.
    //
    // slot:  The slot to test.
    //
    // Returns:  true if the slot holds a value; false if it is Empty or the index is out of
    //           range.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public bool IsPresent(SlotId slot)
    {
        return _bags[(int)(uint)_activeBag].IsPresent(slot);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // GetByteRangeFor
    //
    // Returns the ByteRange for the slot indicated by SlotId.  This is relative to the start
    // of the packet payload.
    //
    // slot:  The slot to query.
    //
    // Returns:  The byte range covering the slot's content.  Does not return on failure.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public ByteRange GetByteRangeFor(SlotId slot)
    {
        return _bags[(int)(uint)_activeBag].GetByteRangeFor(slot);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // GetWireBitLengthFor
    //
    // Returns the number of bits this slot occupies on the wire.  Zero for an absent field
    // whose predicate did not hold.
    //
    // slot:     The ID of the slot to query.
    //
    // Returns:  The wire bit length, or zero if the slot index is out of range.
    ///////////////////////////////////////////////////////////////////////////////////////////////

    public uint GetBitLengthOf(SlotId slot)
    {
        return _bags[(int)(uint)_activeBag].GetWireBitLengthFor(slot);
    }
    ///////////////////////////////////////////////////////////////////////////////////////////
    // WalkBag
    //
    // Returns a walker over the filled slots of the active bag, letting a consumer enumerate
    // the bag's fields in sequence order.  The active bag is the one selected by the most
    // recently entered, or the root bag set when the extraction completed.
    //
    // Returns:  A walker positioned at the start of the active bag.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public BagWalker WalkBag()
    {
        return _bags[(int)(uint)_activeBag].Walk();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // BagCount
    //
    // Returns the number of instance bags the given gate decoded, letting a consumer bound an
    // instance loop before selecting a bag.  Reads the count the gate carries,
    // maintained as each instance bag was appended; no instance chain is walked.
    //
    // gate:  The handle of the gate to query.
    //
    // Returns:  The gate's instance bag count.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public uint BagCount(GateHandle gate)
    {
        if (gate.Exists == false)
        {
            return 0;
        }
        return _gates[(int)(uint)gate].BagCount;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Release
    //
    // Ends the current extraction: releases each active bag's lease back to the pool, returns
    // each bag object to the free list for reuse, and empties the bag and gate stores.  The
    // consumer calls this when done reading an extraction's results; handles from that
    // extraction must not be used afterward.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void Release()
    {
        DebugLog.Write(LogChannel.Fields, "FieldExtractor.Release: releasing " + _bags.Count
            + " bags, " + _gates.Count + " gates; free list before " + _freeBags.Count, LogLevel.Trace);

        for (int bagIndex = 0; bagIndex < _bags.Count; bagIndex++)
        {
            FieldBag bag = _bags[bagIndex];
            bag.Release();
            _freeBags.Push(bag);
        }

        _bags.Clear();
        _gates.Clear();
        _activeBag = BagHandle.None;
        _rootGate = GateHandle.None;

        DebugLog.Write(LogChannel.Fields, "FieldExtractor.Release: free list after " + _freeBags.Count, LogLevel.Trace);
    }
}
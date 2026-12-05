using Glass.Core.Logging;
using System;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Glass.Network.Protocol.Fields;

///////////////////////////////////////////////////////////////////////////////////////////////
// FieldSlot
//
// One named field value, stored as a 20-byte packed record.  A FieldBag holds an array of
// these.  32-bit numeric payloads (Int, UInt, Float) and gate handles live in the 32-bit
// value field.  64-bit numeric payloads (Int64, UInt64, Double), blobs, and uint arrays
// live in the owning bag's arena; the slot holds a 16-bit arena offset and carries the
// byte length in the value field.  String bytes are not stored: a string slot locates
// its bytes in the payload from its wire bit offset, wire bit length, and type.  The
// field name's bytes live in the arena null-terminated, referenced by a separate 16-bit
// offset.  The slot's Type tag determines how the value field is interpreted.
//
// The slot holds no reference to the arena.  Setters and getters that touch arena-backed
// data take the arena as a span parameter supplied by the owning bag.
//
// On any type mismatch in a getter, the slot logs and returns a default value rather than
// throwing — a misconfigured field definition should not crash the dispatch loop.
///////////////////////////////////////////////////////////////////////////////////////////////
[StructLayout(LayoutKind.Sequential, Pack = 2, Size = 20)]
public struct FieldSlot
{
    public const ushort NoArenaData = 0xFFFF;

    private uint _value;
    private uint _wireBitOffset;
    private uint _wireBitLength;
    private ushort _sequence;
    private ushort _arenaOffset;
    private ushort _nameOffset;
    private FieldType _type;
    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Type
    //
    // The data type currently stored in the slot.  Empty indicates an unused slot.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public FieldType Type
    {
        get { return _type; }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // WireBitOffset
    //
    // Absolute bit offset into the packet payload where this slot's value was read from.
    // Set by the extractor at decode time.  Reported for any consumer that needs the
    // field's on-wire position; in practice the extractor reads it to resolve the start
    // bit of a field anchored relative to this one.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public uint WireBitOffset
    {
        get { return _wireBitOffset; }
        set { _wireBitOffset = value; }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // WireBitLength
    //
    // Number of bits this slot's value occupied on the wire.  Set by the extractor at
    // decode time, independent of decoded storage size (GetLength).  Zero for a field that
    // is absent because its predicate did not hold, so a following field anchored on it
    // resolves to the same start bit the absent field would have yielded.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public uint WireBitLength
    {
        get { return _wireBitLength; }
        set { _wireBitLength = value; }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Sequence
    //
    // The field's display order within its collection.  Set by the extractor at decode time.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public ushort Sequence
    {
        get { return _sequence; }
        set { _sequence = value; }
    }


    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Clear
    //
    // Resets the slot to the Empty state.  Arena offsets are set to the NoArenaData
    // sentinel so a cleared slot can never alias bytes left in the arena by a prior
    // tenant.  Called by FieldBag when a bag is recycled.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void Clear()
    {
        _type = FieldType.Empty;
        _value = 0;
        _wireBitOffset = 0;
        _wireBitLength = 0;
        _sequence = 0;
        _arenaOffset = NoArenaData;
        _nameOffset = NoArenaData;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SetName
    //
    // Stores the field name's ASCII bytes in the owning bag's arena, null-terminated, and
    // records the arena offset of the first byte in the slot.  The name's identity is the
    // arena offset alone; its extent is the terminator.  Names longer than 255 characters
    // are truncated and logged.  A null or empty name stores nothing and records the
    // NoArenaData sentinel.
    //
    // bag:   The bag that owns this slot; receives the name bytes into its arena.
    // name:  The field name (e.g. "hp", "level"); ASCII expected.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void SetName(FieldBag bag, string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.SetName: null or empty name, treating as unnamed");
            _nameOffset = NoArenaData;
            return;
        }

        int characterCount = name.Length;
        if (characterCount > 255)
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.SetName: name '" + name
                + "' length " + characterCount + " exceeds 255, truncating");
            characterCount = 255;
        }

        Span<byte> encoded = stackalloc byte[256];
        int byteCount = Encoding.ASCII.GetBytes(name.AsSpan(0, characterCount), encoded);
        encoded[byteCount] = 0;

        _nameOffset = bag.InsertIntoArena(encoded.Slice(0, byteCount + 1));
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // GetName
    //
    // Returns the slot's field name, resolved from the owning bag's arena by scanning to
    // the name's null terminator, as an ASCII string.  Returns "(unnamed)" if the bag is
    // null or no name has been set.
    //
    // bag:      The bag that owns this slot; supplies the arena bytes.
    //
    // Returns:  The field name, or "(unnamed)" as described above.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public string GetName(FieldBag bag)
    {
        if (_nameOffset == NoArenaData)
        {
            return "(unnamed)";
        }

        ReadOnlySpan<byte> nameBytes = bag.SliceArenaString(_nameOffset);
        return Encoding.ASCII.GetString(nameBytes);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SetInt
    //
    // Stores a signed integer in the slot's value field, sign-extended to 64 bits.  The
    // arena offset is set to the NoArenaData sentinel — numeric slots own no arena bytes.
    //
    // value:  The integer to store.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void SetInt(int value)
    {
        _value = (uint) value;
        _arenaOffset = NoArenaData;
        _type = FieldType.Int;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SetUInt
    //
    // Stores an unsigned integer in the slot's value field.  The arena offset is set to
    // the NoArenaData sentinel — numeric slots own no arena bytes.
    //
    // value:  The unsigned integer to store.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void SetUInt(uint value)
    {
        _value = value;
        _arenaOffset = NoArenaData;
        _type = FieldType.UInt;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetInt
    //
    // Reads the slot as a 64-bit signed integer.  Accepts slots of type Int or UInt; the
    // stored 64 bits are reinterpreted as signed, so an unsigned value with the high bit
    // set reads back negative.
    //
    // value:    Receives the slot's value on success, zero on type mismatch.
    //
    // Returns:  SlotReadResult.Success on success, SlotReadResult.TypeMismatch if the
    //           slot's type is neither Int nor UInt.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public SlotReadResult TryGetInt(out int value)
    {
        if ((_type != FieldType.UInt) && (_type != FieldType.Int))
        {
            value = 0;
            return SlotReadResult.TypeMismatch;
        }

        value = (int) _value;
        return SlotReadResult.Success;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetUInt
    //
    // Reads the slot as a 64-bit unsigned integer.  Accepts only slots of type UInt.
    //
    // value:    Receives the slot's value on success, zero on type mismatch.
    //
    // Returns:  SlotReadResult.Success on success, SlotReadResult.TypeMismatch if the
    //           slot's type is not UInt.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public SlotReadResult TryGetUInt(out uint value)
    {
        if (_type != FieldType.UInt)
        {
            value = 0;
            return SlotReadResult.TypeMismatch;
        }

        value = _value;
        return SlotReadResult.Success;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SetInt64
    //
    // Stores a 64-bit signed integer as eight little-endian bytes in the owning bag's arena
    // and records the arena offset in the slot.  The byte count (8) is stored in the value
    // field.
    //
    // bag:    The bag that owns this slot; receives the eight bytes into its arena.
    // value:  The integer to store.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void SetInt64(FieldBag bag, long value)
    {
        Span<byte> encoded = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(encoded, value);

        _arenaOffset = bag.InsertIntoArena(encoded);
        _value = 8u;
        _type = FieldType.Int64;

        DebugLog.Write(LogChannel.Fields, "FieldSlot.SetInt64: stored " + value
            + " at arena offset " + _arenaOffset, LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetInt64
    //
    // Reads the slot as a 64-bit signed integer, decoded from the eight little-endian bytes
    // held in the owning bag's arena.  Accepts only slots of type Int64.
    //
    // bag:      The bag that owns this slot; supplies the arena bytes.
    // value:    Receives the slot's value on success, zero otherwise.
    //
    // Returns:  SlotReadResult.Success on success, SlotReadResult.TypeMismatch if the
    //           slot's type is not Int64, SlotReadResult.EmptyPayload if no bytes were
    //           stored.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public SlotReadResult TryGetInt64(FieldBag bag, out long value)
    {
        if (_type != FieldType.Int64)
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.TryGetInt64: " + GetName(bag)
                + " is type " + _type + ", not Int64", LogLevel.Warn);
            value = 0;
            return SlotReadResult.TypeMismatch;
        }

        if (_arenaOffset == NoArenaData)
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.TryGetInt64: " + GetName(bag)
                + " has no stored bytes, returning 0", LogLevel.Warn);
            value = 0;
            return SlotReadResult.EmptyPayload;
        }

        ReadOnlySpan<byte> rawBytes = bag.SliceArenaBytes(_arenaOffset, _value);
        value = BinaryPrimitives.ReadInt64LittleEndian(rawBytes);

        DebugLog.Write(LogChannel.Fields, "FieldSlot.TryGetInt64: " + GetName(bag)
            + " read " + value + " from arena offset " + _arenaOffset, LogLevel.Trace);
        return SlotReadResult.Success;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SetUInt64
    //
    // Stores a 64-bit unsigned integer as eight little-endian bytes in the owning bag's arena
    // and records the arena offset in the slot.  The byte count (8) is stored in the value
    // field.
    //
    // bag:    The bag that owns this slot; receives the eight bytes into its arena.
    // value:  The unsigned integer to store.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void SetUInt64(FieldBag bag, ulong value)
    {
        Span<byte> encoded = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(encoded, value);

        _arenaOffset = bag.InsertIntoArena(encoded);
        _value = 8u;
        _type = FieldType.UInt64;

        DebugLog.Write(LogChannel.Fields, "FieldSlot.SetUInt64: stored 0x" + value.ToString("X16")
            + " at arena offset " + _arenaOffset, LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetUInt64
    //
    // Reads the slot as a 64-bit unsigned integer, decoded from the eight little-endian bytes
    // held in the owning bag's arena.  Accepts only slots of type UInt64.
    //
    // bag:      The bag that owns this slot; supplies the arena bytes.
    // value:    Receives the slot's value on success, zero otherwise.
    //
    // Returns:  SlotReadResult.Success on success, SlotReadResult.TypeMismatch if the
    //           slot's type is not UInt64, SlotReadResult.EmptyPayload if no bytes were
    //           stored.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public SlotReadResult TryGetUInt64(FieldBag bag, out ulong value)
    {
        if (_type != FieldType.UInt64)
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.TryGetUInt64: " + GetName(bag)
                + " is type " + _type + ", not UInt64", LogLevel.Warn);
            value = 0;
            return SlotReadResult.TypeMismatch;
        }

        if (_arenaOffset == NoArenaData)
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.TryGetUInt64: " + GetName(bag)
                + " has no stored bytes, returning 0", LogLevel.Warn);
            value = 0;
            return SlotReadResult.EmptyPayload;
        }

        ReadOnlySpan<byte> rawBytes = bag.SliceArenaBytes(_arenaOffset, _value);
        value = BinaryPrimitives.ReadUInt64LittleEndian(rawBytes);

        DebugLog.Write(LogChannel.Fields, "FieldSlot.TryGetUInt64: " + GetName(bag)
            + " read 0x" + value.ToString("X16") + " from arena offset " + _arenaOffset,
            LogLevel.Trace);
        return SlotReadResult.Success;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SetFloat
    //
    // Stores a 32-bit IEEE float in the slot's value field as its raw bit pattern, widened
    // to 64 bits.  The encoding (LE or BE) of the source bytes is the extractor's concern;
    // by the time the value reaches this setter the bits have already been interpreted
    // into a host-order float.  The arena offset is set to the NoArenaData sentinel —
    // numeric slots own no arena bytes.
    //
    // value:  The float to store.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void SetFloat(float value)
    {
        _value = BitConverter.SingleToUInt32Bits(value);
        _arenaOffset = NoArenaData;
        _type = FieldType.Float;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetFloat
    //
    // Reads the slot as a 32-bit IEEE float, reconstructed from the raw bit pattern in the
    // low 32 bits of the value field.  Accepts only slots of type Float.
    //
    // value:    Receives the slot's value on success, zero on type mismatch.
    //
    // Returns:  SlotReadResult.Success on success, SlotReadResult.TypeMismatch if the
    //           slot's type is not Float.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public SlotReadResult TryGetFloat(out float value)
    {
        if (_type != FieldType.Float)
        {
            value = 0;
            return SlotReadResult.TypeMismatch;
        }

        value = BitConverter.UInt32BitsToSingle(_value);
        return SlotReadResult.Success;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SetDouble
    //
    // Stores a 64-bit IEEE double as eight little-endian bytes in the owning bag's arena and
    // records the arena offset in the slot.  The byte count (8) is stored in the value field.
    //
    // bag:    The bag that owns this slot; receives the eight bytes into its arena.
    // value:  The double to store.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void SetDouble(FieldBag bag, double value)
    {
        Span<byte> encoded = stackalloc byte[8];
        BinaryPrimitives.WriteDoubleLittleEndian(encoded, value);

        _arenaOffset = bag.InsertIntoArena(encoded);
        _value = 8u;
        _type = FieldType.Double;

        DebugLog.Write(LogChannel.Fields, "FieldSlot.SetDouble: stored " + value
            + " at arena offset " + _arenaOffset, LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetDouble
    //
    // Reads the slot as a 64-bit IEEE double, decoded from the eight little-endian bytes held
    // in the owning bag's arena.  Accepts only slots of type Double.
    //
    // bag:      The bag that owns this slot; supplies the arena bytes.
    // value:    Receives the slot's value on success, zero otherwise.
    //
    // Returns:  SlotReadResult.Success on success, SlotReadResult.TypeMismatch if the
    //           slot's type is not Double, SlotReadResult.EmptyPayload if no bytes were
    //           stored.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public SlotReadResult TryGetDouble(FieldBag bag, out double value)
    {
        if (_type != FieldType.Double)
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.TryGetDouble: " + GetName(bag)
                + " is type " + _type + ", not Double", LogLevel.Warn);
            value = 0;
            return SlotReadResult.TypeMismatch;
        }

        if (_arenaOffset == NoArenaData)
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.TryGetDouble: " + GetName(bag)
                + " has no stored bytes, returning 0", LogLevel.Warn);
            value = 0;
            return SlotReadResult.EmptyPayload;
        }

        ReadOnlySpan<byte> rawBytes = bag.SliceArenaBytes(_arenaOffset, _value);
        value = BinaryPrimitives.ReadDoubleLittleEndian(rawBytes);

        DebugLog.Write(LogChannel.Fields, "FieldSlot.TryGetDouble: " + GetName(bag)
            + " read " + value + " from arena offset " + _arenaOffset, LogLevel.Trace);
        return SlotReadResult.Success;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SetBlob
    //
    // Stores raw blob bytes in the owning bag's arena and records the arena offset in the slot.
    // The byte count is stored in the value field.  An empty input stores nothing and records
    // the NoArenaData sentinel.
    //
    // bag:    The bag that owns this slot; receives the blob bytes into its arena.
    // bytes:  The raw bytes to store.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void SetBlob(FieldBag bag, ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0)
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.SetBlob: zero-length blob, storing NoArenaData", LogLevel.Trace);
            _arenaOffset = NoArenaData;
            _value = 0u;
            _type = FieldType.Blob;
            return;
        }

        _arenaOffset = bag.InsertIntoArena(bytes);
        _value = (uint)bytes.Length;
        _type = FieldType.Blob;

        DebugLog.Write(LogChannel.Fields, "FieldSlot.SetBlob: stored " + bytes.Length
            + " bytes at arena offset " + _arenaOffset, LogLevel.Trace);
    }
    ///////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetBlobBytes
    //
    // Returns a read-only span over the slot's raw blob bytes, resolved from the owning bag's
    // arena.  The byte count is carried in the value field.
    //
    // bag:    The bag that owns this slot; supplies the arena bytes.
    // value:  Receives the span on success, an empty span on failure.
    //
    // Returns:  SlotReadResult.Success on success, SlotReadResult.TypeMismatch if the slot's
    //           type is not Blob, SlotReadResult.EmptyPayload if no bytes were stored.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public SlotReadResult TryGetBlobBytes(FieldBag bag, out ReadOnlySpan<byte> value)
    {
        if (_type != FieldType.Blob)
        {
            value = ReadOnlySpan<byte>.Empty;
            return SlotReadResult.TypeMismatch;
        }

        if (_arenaOffset == NoArenaData)
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.TryGetBlobBytes: " + GetName(bag)
                + " has no stored bytes, returning empty span", LogLevel.Warn);
            value = ReadOnlySpan<byte>.Empty;
            return SlotReadResult.EmptyPayload;
        }

        value = bag.SliceArenaBytes(_arenaOffset, _value);
        return SlotReadResult.Success;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SetUIntArray
    //
    // Stores the raw bytes of a run of 32-bit unsigned integers in the owning bag's arena
    // and records the arena offset in the slot.  The bytes are stored exactly as given, in
    // wire order; interpretation as uint elements happens at read time.  The byte count is
    // stored in the value field.  A byte count that is not a multiple of four is logged and
    // rejected, storing nothing.  An empty input stores nothing and records the NoArenaData
    // sentinel.
    //
    // bag:    The bag that owns this slot; receives the array bytes into its arena.
    // bytes:  The raw bytes of the uint elements, in wire order.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void SetUIntArray(FieldBag bag, ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0)
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.SetUIntArray: zero-length array, storing NoArenaData", LogLevel.Trace);
            _arenaOffset = NoArenaData;
            _value = 0u;
            _type = FieldType.UIntArray;
            return;
        }

        if ((bytes.Length % 4) != 0)
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.SetUIntArray: byte count " + bytes.Length
                + " is not a multiple of 4, storing NoArenaData", LogLevel.Error);
            _arenaOffset = NoArenaData;
            _value = 0u;
            _type = FieldType.UIntArray;
            return;
        }

        _arenaOffset = bag.InsertIntoArena(bytes);
        _value = (uint)bytes.Length;
        _type = FieldType.UIntArray;

        DebugLog.Write(LogChannel.Fields, "FieldSlot.SetUIntArray: stored " + (bytes.Length / 4)
            + " elements (" + bytes.Length + " bytes) at arena offset " + _arenaOffset, LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetUIntSpan
    //
    // Returns a read-only span of 32-bit unsigned integers over the slot's stored array,
    // resolved from the owning bag's arena and reinterpreted in place — no copying.  The
    // byte count is carried in the value field; the element count is that divided by four.
    //
    // The returned span is valid only until the bag is cleared or released; after that the
    // arena bytes may belong to a new tenant.
    //
    // bag:      The bag that owns this slot; supplies the arena bytes.
    // value:    Receives the span on success, an empty span otherwise.
    //
    // Returns:  SlotReadResult.Success on success, SlotReadResult.TypeMismatch if the
    //           slot's type is not UIntArray, SlotReadResult.EmptyPayload if no bytes
    //           were stored.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public SlotReadResult TryGetUIntSpan(FieldBag bag, out ReadOnlySpan<uint> value)
    {
        if (_type != FieldType.UIntArray)
        {
            value = ReadOnlySpan<uint>.Empty;
            return SlotReadResult.TypeMismatch;
        }

        if (_arenaOffset == NoArenaData)
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.TryGetUIntSpan: " + GetName(bag)
                + " has no stored bytes, returning empty span", LogLevel.Warn);
            value = ReadOnlySpan<uint>.Empty;
            return SlotReadResult.EmptyPayload;
        }

        ReadOnlySpan<byte> rawBytes = bag.SliceArenaBytes(_arenaOffset, _value);
        value = MemoryMarshal.Cast<byte, uint>(rawBytes);
        return SlotReadResult.Success;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SetGate
    //
    // Stores a GateHandle in the slot's value field as its raw uint.  The arena offset is
    // set to the NoArenaData sentinel — a gate slot owns no arena bytes.  The handle
    // addresses the gate whose instance bags this field decoded through.
    //
    // value:  The gate handle to store.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void SetGate(GateHandle value)
    {
        _value = (uint)value;
        _arenaOffset = NoArenaData;
        _type = FieldType.Gate;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetGate
    //
    // Reads the slot as a GateHandle, reconstructed from the raw uint in the value field.
    // Accepts only slots of type Gate.
    //
    // value:    Receives the slot's gate handle on success, GateHandle.None on type
    //           mismatch.
    //
    // Returns:  SlotReadResult.Success on success, SlotReadResult.TypeMismatch if the
    //           slot's type is not Gate.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public SlotReadResult TryGetGate(out GateHandle value)
    {
        if (_type != FieldType.Gate)
        {
            value = GateHandle.None;
            return SlotReadResult.TypeMismatch;
        }
        value = (GateHandle)_value;
        return SlotReadResult.Success;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // SetStringType
    //
    // Marks the slot as a string whose bytes remain in the packet payload.  No bytes are
    // stored; the string's location is derived at read time from the slot's wire bit offset
    // and wire bit length, which the caller sets separately.  The arena offset is set to the
    // NoArenaData sentinel.  A type other than NullTerminatedString or LengthPrefixedString
    // is logged and leaves the slot unchanged.
    //
    // bag:   The bag that owns this slot; supplies the field name for logging.
    // type:  NullTerminatedString or LengthPrefixedString.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void SetStringType(FieldBag bag, FieldType type)
    {
        if ((type != FieldType.NullTerminatedString) && (type != FieldType.LengthPrefixedString))
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.SetStringType: " + GetName(bag)
                + " given type " + type + ", which is not a string type, slot unchanged", LogLevel.Error);
            return;
        }

        _value = 0u;
        _arenaOffset = NoArenaData;
        _type = type;

        DebugLog.Write(LogChannel.Fields, "FieldSlot.SetStringType: " + GetName(bag)
            + " set to " + type, LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetStringBytes
    //
    // Returns a read-only span over the slot's string bytes in the given payload.  For a
    // NullTerminatedString the first string byte is at the wire byte offset and the length
    // is the wire byte length minus the terminator.  For a LengthPrefixedString the first
    // string byte is four bytes past the wire byte offset and the length is the wire byte
    // length minus the four prefix bytes.  The terminator and prefix are excluded from the
    // span.
    //
    // The returned span is valid only as long as the payload it was taken from.
    //
    // bag:      The bag that owns this slot; supplies the field name for logging.
    // payload:  The payload the slot was extracted from.
    // value:    Receives the span on success, an empty span otherwise.
    //
    // Returns:  SlotReadResult.Success on success, SlotReadResult.TypeMismatch if the
    //           slot's type is not NullTerminatedString or LengthPrefixedString,
    //           SlotReadResult.InvalidSlot if the wire length is too short for the layout
    //           or the string lies outside the payload.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public SlotReadResult TryGetStringBytes(FieldBag bag, ReadOnlySpan<byte> payload,
        out ReadOnlySpan<byte> value)
    {
        uint overheadBytes;
        uint leadingBytes;
        if (_type == FieldType.NullTerminatedString)
        {
            overheadBytes = 1u;
            leadingBytes = 0u;
        }
        else if (_type == FieldType.LengthPrefixedString)
        {
            overheadBytes = 4u;
            leadingBytes = 4u;
        }
        else
        {
            value = ReadOnlySpan<byte>.Empty;
            return SlotReadResult.TypeMismatch;
        }

        uint wireStart = _wireBitOffset / 8u;
        uint wireByteLength = _wireBitLength / 8u;
        if (wireByteLength < overheadBytes)
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.TryGetStringBytes: " + GetName(bag)
                + " type " + _type + " wire length " + wireByteLength + " is less than "
                + overheadBytes + " overhead bytes", LogLevel.Error);
            value = ReadOnlySpan<byte>.Empty;
            return SlotReadResult.InvalidSlot;
        }

        uint stringStart = wireStart + leadingBytes;
        uint stringLength = wireByteLength - overheadBytes;
        if ((ulong)stringStart + stringLength > (ulong)payload.Length)
        {
            DebugLog.Write(LogChannel.Fields, "FieldSlot.TryGetStringBytes: " + GetName(bag)
                + " type " + _type + " string at byte " + stringStart + " length " + stringLength
                + " exceeds payload length " + payload.Length, LogLevel.Error);
            value = ReadOnlySpan<byte>.Empty;
            return SlotReadResult.InvalidSlot;
        }

        value = payload.Slice((int)stringStart, (int)stringLength);
        return SlotReadResult.Success;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // GetLength
    //
    // Returns the decoded payload length in bytes for this slot.  Numeric types (Int,
    // UInt, Float) report 4, the decoded width of a 32-bit value; 64-bit types report 8;
    // a UIntArray reports its byte count.  String slots, Empty slots, and all other types
    // report zero.
    //
    // bag:      The bag that owns this slot.  Not used.
    //
    // Returns:  Payload length in bytes.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public uint GetLength(FieldBag bag)
    {
        switch (_type)
        {
            case FieldType.Int:
            case FieldType.UInt:
            case FieldType.Float:
                return 4;

            case FieldType.Int64:
            case FieldType.UInt64:
            case FieldType.Double:
                return 8;

            case FieldType.UIntArray:
                return _value;

            default:
                return 0;
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // GetByteRange
    //
    // Returns the half-open byte range [start, end) of whole payload bytes that enclose this
    // slot's wire bits, computed from WireBitOffset and WireBitLength.  A slot with zero wire
    // bit length yields an empty range whose start equals its end.
    //
    // Returns:  The enclosing byte range.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public ByteRange GetByteRange()
    {
        if (_wireBitLength == 0)
        {
            uint emptyStart = _wireBitOffset / 8u;
            DebugLog.Write(LogChannel.Fields,
                "FieldSlot.GetWireByteRange: zero wire bit length at bit offset " + _wireBitOffset
                + ", returning empty range at byte " + emptyStart, LogLevel.Trace);
            return new ByteRange(emptyStart, emptyStart);
        }

        uint startByte = _wireBitOffset / 8u;
        uint endBitExclusive = _wireBitOffset + _wireBitLength;
        uint endByteExclusive = (endBitExclusive + 7u) / 8u;

        DebugLog.Write(LogChannel.Fields,
            "FieldSlot.GetWireByteRange: bitOffset=" + _wireBitOffset + " bitLength=" + _wireBitLength
            + " -> bytes [" + startByte + ", " + endByteExclusive + ")", LogLevel.Trace);

        return new ByteRange(startByte, endByteExclusive);
    }

    public void debugDump()
    {
        DebugLog.Write(LogChannel.Fields, "value = 0x" + _value.ToString("x8"));
        DebugLog.Write(LogChannel.Fields, "type = " + _type);
        DebugLog.Write(LogChannel.Fields, "nameOffset = " + _nameOffset);
        DebugLog.Write(LogChannel.Fields, "arenaOffset = " + _arenaOffset);
        DebugLog.Write(LogChannel.Fields, "wireBitOffset = " + _wireBitOffset + ", length = " + _wireBitLength);
    }
    ///////////////////////////////////////////////////////////////////////////////////////////////
    // AsString
    //
    // Returns the slot's value formatted as a string according to its current type.
    // Integer types render in hex with a "0x" prefix and eight-digit zero padding,
    // followed by the decimal value in parentheses.  Float and Double render as decimal with
    // three digits after the radix.  NullTerminatedString and LengthPrefixedString render as
    // their characters, resolved from the payload; an empty string renders as an empty string.
    // Any read failure or unconvertible type is logged and renders as an empty string.
    //
    // bag:      The bag that owns this slot; supplies the arena bytes for the name and
    //           for AsciiString values.
    // payload:  The payload the bag was extracted from; supplies the bytes for
    //           NullTerminatedString and LengthPrefixedString values.
    //
    // Returns:  The formatted value, or an empty string on any failure described above.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    internal string AsString(FieldBag bag, ReadOnlySpan<byte> payload)
    {
        switch (_type)
        {
            case FieldType.Int:
                {
                    int value;
                    SlotReadResult result = TryGetInt(out value);
                    if (result == SlotReadResult.Success)
                    {
                        return "0x" + value.ToString("X8") + " (" + value + ")";
                    }
                    DebugLog.Write(LogChannel.Fields, "FieldSlot.AsString: " + GetName(bag)
                        + " Int read failed: " + result);
                    return string.Empty;
                }

            case FieldType.UInt:
                {
                    uint value;
                    SlotReadResult result = TryGetUInt(out value);
                    if (result == SlotReadResult.Success)
                    {
                        return "0x" + value.ToString("X8") + " (" + value + ")";
                    }
                    DebugLog.Write(LogChannel.Fields, "FieldSlot.AsString: " + GetName(bag)
                        + " UInt read failed: " + result);
                    return string.Empty;
                }
            case FieldType.Int64:
                {
                    long value;
                    SlotReadResult result = TryGetInt64(bag, out value);
                    if (result == SlotReadResult.Success)
                    {
                        return "0x" + value.ToString("X16") + " (" + value + ")";
                    }
                    DebugLog.Write(LogChannel.Fields, "FieldSlot.AsString: " + GetName(bag)
                        + " Int64 read failed: " + result, LogLevel.Warn);
                    return string.Empty;
                }

            case FieldType.UInt64:
                {
                    ulong value;
                    SlotReadResult result = TryGetUInt64(bag, out value);
                    if (result == SlotReadResult.Success)
                    {
                        return "0x" + value.ToString("X16") + " (" + value + ")";
                    }
                    DebugLog.Write(LogChannel.Fields, "FieldSlot.AsString: " + GetName(bag)
                        + " UInt64 read failed: " + result, LogLevel.Warn);
                    return string.Empty;
                }


            case FieldType.Float:
                {
                    float value;
                    SlotReadResult result = TryGetFloat(out value);
                    if (result == SlotReadResult.Success)
                    {
                        return value.ToString("F3");
                    }
                    DebugLog.Write(LogChannel.Fields, "FieldSlot.AsString: " + GetName(bag)
                        + " Float read failed: " + result);
                    return string.Empty;
                }

            case FieldType.Double:
                {
                    double value;
                    SlotReadResult result = TryGetDouble(bag, out value);
                    if (result == SlotReadResult.Success)
                    {
                        return value.ToString("F3");
                    }
                    DebugLog.Write(LogChannel.Fields, "FieldSlot.AsString: " + GetName(bag)
                        + " Double read failed: " + result, LogLevel.Warn);
                    return string.Empty;
                }

            case FieldType.NullTerminatedString:
            case FieldType.LengthPrefixedString:
                {
                    ReadOnlySpan<byte> bytes;
                    SlotReadResult result = TryGetStringBytes(bag, payload, out bytes);
                    if (result == SlotReadResult.Success)
                    {
                        return Encoding.ASCII.GetString(bytes);
                    }
                    DebugLog.Write(LogChannel.Fields, "FieldSlot.AsString: " + GetName(bag)
                        + " " + _type + " read failed: " + result, LogLevel.Warn);
                    return string.Empty;
                }
            case FieldType.Blob:
                {
                    ReadOnlySpan<byte> bytes;
                    SlotReadResult result = TryGetBlobBytes(bag, out bytes);
                    if (result == SlotReadResult.Success)
                    {
                        return SoeHexDump.Format(bytes);
                    }
                    if (result == SlotReadResult.EmptyPayload)
                    {
                        return string.Empty;
                    }
                    DebugLog.Write(LogChannel.Fields, "FieldSlot.AsString: " + GetName(bag)
                        + " Blob read failed: " + result, LogLevel.Warn);
                    return string.Empty;
                }
            case FieldType.UIntArray:
                {
                    return "array of " + (_value / 4u) + " integers";
                }
            default:
                {
                    DebugLog.Write(LogChannel.Fields, "FieldSlot.AsString: " + GetName(bag)
                        + " type " + _type + " has no string conversion");
                    return string.Empty;
                }
        }
    }
}

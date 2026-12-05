using Glass.Core.Logging;
using Glass.Network.Protocol;
using Glass.Network.Protocol.Fields;

///////////////////////////////////////////////////////////////////////////////////////////////
// Collection
//
// One collection's load-time data: its name, its ordered field definitions, and the two
// bag-sizing quantities derived from them.  A collection is a named ordered list of
// fields; arrays and nesting are expressed by gates among the fields, not here.
//
// SlotCount and ArenaEstimate are computed once when the collection is built and read
// directly by the bag-sizing path, so renting a bag for a collection needs no walk of the
// field array.  SlotCount is the field count.  ArenaEstimate is a generous upper bound on
// the arena bytes a bag for this collection may need, sized from the count of string-typed
// fields.
//
// PatchLevel records which patch load produced this collection, so a handle resolved
// against the wrong patch is detectable.
///////////////////////////////////////////////////////////////////////////////////////////////

public struct Collection
{
    private readonly string _name;
    private FieldDefinition[] _fields;
    private ushort _slotCount;
    private uint _arenaEstimate;
    private uint _stringFieldCount;
    private const uint Value64ArenaBytes = 8;

    ///////////////////////////////////////////////////////////////////////////////////////////
    // StringFieldCount
    //
    // The number of string-typed fields (null-terminated or length-prefixed) in this
    // collection.  Each one stores at most one terminator byte in a bag's arena beyond its
    // string bytes.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public uint StringFieldCount
    {
        get { return _stringFieldCount; }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Collection (constructor)
    //
    // Builds a collection with its name and originating patch level.  The field
    // definitions and the bag-sizing quantities derived from them are set later by
    // SetFields, once the fields have been loaded for this collection's handle.
    //
    // name:        The collection's name.
    // patchLevel:  The patch load that produced this collection.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public Collection(string name, PatchLevel patchLevel)
    {
        _name = name;
        _fields = Array.Empty<FieldDefinition>();
        _slotCount = 0;
        _arenaEstimate = 0;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Fields
    //
    // The collection's ordered field definitions.  Setting them computes the bag-sizing
    // quantities in a single walk: SlotCount becomes the field count; StringFieldCount
    // becomes the count of string-typed fields; ArenaEstimate becomes the arena bytes that
    // do not depend on the payload: each non-empty field name's length plus its terminator,
    // 8 bytes per 64-bit field (Int64, UInt64, Double), and the declared byte count of every
    // field that carries one.
    //
    // Must be set through the collection array element directly
    // (_collections[handle].Fields = ...); set on a copy, the computed values are lost.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public FieldDefinition[] Fields
    {
        get
        {
            return _fields;
        }

        set
        {
            _fields = value;

            uint stringFieldCount = 0;
            uint value64FieldCount = 0;
            uint blobByteTotal = 0;
            uint nameByteTotal = 0;
            for (uint fieldIndex = 0; fieldIndex < (uint)value.Length; fieldIndex++)
            {
                FieldEncoding encoding = value[fieldIndex].Encoding;
                if ((encoding == FieldEncoding.StringNullTerminated)
                    || (encoding == FieldEncoding.StringLengthPrefixed))
                {
                    stringFieldCount++;
                }

                if ((encoding == FieldEncoding.Int64)
                    || (encoding == FieldEncoding.UInt64)
                    || (encoding == FieldEncoding.Double))
                {
                    value64FieldCount++;
                }

                string fieldName = value[fieldIndex].Name;
                if (string.IsNullOrEmpty(fieldName) == false)
                {
                    nameByteTotal += (uint)fieldName.Length + 1u;
                }

                blobByteTotal += value[fieldIndex].ByteCount;
            }

            _slotCount = (ushort)value.Length;
            _stringFieldCount = stringFieldCount;
            _arenaEstimate = nameByteTotal
                            + (value64FieldCount * Value64ArenaBytes)
                            + blobByteTotal;

            DebugLog.Write(LogChannel.Fields, "Collection.Fields: '" + _name + "' slotCount "
                + _slotCount + ", strings " + stringFieldCount + ", name bytes " + nameByteTotal
                + ", 64-bit fields " + value64FieldCount + ", blob bytes " + blobByteTotal
                + ", arenaEstimate " + _arenaEstimate, LogLevel.Trace);
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Name
    //
    // The collection's name.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public string Name
    {
        get { return _name; }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // SlotCount
    //
    // The number of slots a bag for this collection requires: the field count.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public ushort SlotCount
    {
        get { return _slotCount; }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ArenaEstimate
    //
    // The arena bytes a bag for this collection needs that do not depend on the payload:
    // field names with terminators, 64-bit values, and declared-size fields.  String bytes
    // are not included.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public uint ArenaEstimate
    {
        get { return _arenaEstimate; }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ToString
    //
    // Renders the collection as its name.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public override string ToString()
    {
        return _name;
    }
}

using Glass.Core.Logging;
using Glass.Data.Repositories;
using Glass.Network.Protocol;
using Glass.Network.Protocol.Fields;
using System.Configuration;
using System.Text;

namespace Glass.Network.Handlers;

///////////////////////////////////////////////////////////////////////////////////////////////
// FieldNodes
//
// Static helpers that build FieldDisplayNodes for basic field types.  Each helper reads a
// field from the supplied extractor's active bag, formats it, attaches the slot's byte
// range, and adds the new node beneath the supplied parent.  All state is passed in; the
// helpers hold none.
///////////////////////////////////////////////////////////////////////////////////////////////
public static class FieldNodes
{
    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddUIntNode
    //
    // Builds a display node for a uint field and adds it beneath the supplied parent.  The
    // field's value is read from the extractor's active bag, formatted per the format string,
    // and the slot's byte range is attached to the new node.
    //
    // extractor:  The extractor whose active bag holds the field.
    // slotId:     The slot to extract.
    // label:      The label to use in the new display node.
    // parent:     The display node's parent.
    // format:     Numeric format string.  "?" renders hex and decimal together; a format
    //             beginning with 'X' renders hex with a 0x prefix; any other format is passed
    //             to ToString directly.  Defaults to "X".
    ///////////////////////////////////////////////////////////////////////////////////////////

    public static uint AddUIntNode(FieldExtractor extractor, SlotId slotId, string label,
        FieldDisplayNode parent, string format = "X")
    {
        uint value = extractor.GetUIntAt(slotId);
        string valueString;
        if (format == "?")
        {
            valueString = "0x" + value.ToString("X") + " (" + value.ToString("D") + ")";
        }
        else if (format[0] == 'X')
        {
            valueString = "0x" + value.ToString(format);
        }
        else
        {
            valueString = value.ToString(format);
        }
        FieldDisplayNode newNode = new FieldDisplayNode(label + ": " + valueString);
        newNode.AddByteRange(extractor.GetByteRangeFor(slotId));
        parent.AddChild(newNode);
        return value;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddIntNode
    //
    // Builds a display node for an int field and adds it beneath the supplied parent.  The
    // field's value is read from the extractor's active bag, formatted per the format string,
    // and the slot's byte range is attached to the new node.
    //
    // extractor:  The extractor whose active bag holds the field.
    // slotId:     The slot to extract.
    // label:      The label to use in the new display node.
    // parent:     The display node's parent.
    // format:     Numeric format string.  "?" renders hex and decimal together; a format
    //             beginning with 'X' renders hex with a 0x prefix; any other format is passed
    //             to ToString directly.  Defaults to "X".
    ///////////////////////////////////////////////////////////////////////////////////////////
    public static int AddIntNode(FieldExtractor extractor, SlotId slotId, string label,
        FieldDisplayNode parent, string format = "X")
    {
        int value = extractor.GetIntAt(slotId);
        string valueString;
        if (format == "?")
        {
            valueString = "0x" + value.ToString("X") + " (" + value.ToString("D") + ")";
        }
        else if (format[0] == 'X')
        {
            valueString = "0x" + value.ToString(format);
        }
        else
        {
            valueString = value.ToString(format);
        }
        FieldDisplayNode newNode = new FieldDisplayNode(label + ": " + valueString);
        newNode.AddByteRange(extractor.GetByteRangeFor(slotId));
        parent.AddChild(newNode);
        return value;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddInt64Node
    //
    // Builds a display node for a 64-bit int field and adds it beneath the supplied parent.
    // The field's value is read from the extractor's active bag, formatted per the format
    // string, and the slot's byte range is attached to the new node.
    //
    // extractor:  The extractor whose active bag holds the field.
    // slotId:     The slot to extract.
    // label:      The label to use in the new display node.
    // parent:     The display node's parent.
    // format:     Numeric format string.  "?" renders hex and decimal together; a format
    //             beginning with 'X' renders hex with a 0x prefix; any other format is passed
    //             to ToString directly.  Defaults to "X".
    ///////////////////////////////////////////////////////////////////////////////////////////
    public static long AddInt64Node(FieldExtractor extractor, SlotId slotId, string label,
        FieldDisplayNode parent, string format = "X")
    {
        long value = extractor.GetInt64At(slotId);
        string valueString;
        if (format == "?")
        {
            valueString = "0x" + value.ToString("X") + " (" + value.ToString("D") + ")";
        }
        else if (format[0] == 'X')
        {
            valueString = "0x" + value.ToString(format);
        }
        else
        {
            valueString = value.ToString(format);
        }
        FieldDisplayNode newNode = new FieldDisplayNode(label + ": " + valueString);
        newNode.AddByteRange(extractor.GetByteRangeFor(slotId));
        parent.AddChild(newNode);
        return value;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddUInt64Node
    //
    // Builds a display node for a 64-bit uint field and adds it beneath the supplied parent.
    // The field's value is read from the extractor's active bag, formatted per the format
    // string, and the slot's byte range is attached to the new node.
    //
    // extractor:  The extractor whose active bag holds the field.
    // slotId:     The slot to extract.
    // label:      The label to use in the new display node.
    // parent:     The display node's parent.
    // format:     Numeric format string.  "?" renders hex and decimal together; a format
    //             beginning with 'X' renders hex with a 0x prefix; any other format is passed
    //             to ToString directly.  Defaults to "X".
    ///////////////////////////////////////////////////////////////////////////////////////////
    public static ulong AddUInt64Node(FieldExtractor extractor, SlotId slotId, string label,
        FieldDisplayNode parent, string format = "X")
    {
        ulong value = extractor.GetUInt64At(slotId);
        string valueString;
        if (format == "?")
        {
            valueString = "0x" + value.ToString("X") + " (" + value.ToString("D") + ")";
        }
        else if (format[0] == 'X')
        {
            valueString = "0x" + value.ToString(format);
        }
        else
        {
            valueString = value.ToString(format);
        }
        FieldDisplayNode newNode = new FieldDisplayNode(label + ": " + valueString);
        newNode.AddByteRange(extractor.GetByteRangeFor(slotId));
        parent.AddChild(newNode);
        return value;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // AddBinaryNode
    //
    // Reads an unsigned field and adds a display node showing its value in binary.  The number of
    // digits is the field's wire bit length.  Digits run from the most significant bit to the
    // least, with a space between each group of four counted from the least significant bit.  When
    // the bit length is zero or greater than 32 the value cannot be shown in binary; an error node
    // is added in its place.
    //
    // extractor:  The extractor holding the decoded field.
    // slotId:     The slot of the field to display.
    // label:      The label shown before the value.
    // parent:     The node the new node is added under.
    //
    // Returns:
    //   The field's value.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public static uint AddBinaryNode(FieldExtractor extractor, SlotId slotId, string label,
        FieldDisplayNode parent)
    {
        uint value = extractor.GetUIntAt(slotId);
        uint bitLength = extractor.GetBitLengthOf(slotId);

        if (bitLength == 0 || bitLength > 32)
        {
            DebugLog.Write(LogChannel.Fields, "FieldNodes.AddBinaryNode: '" + label + "' bit length "
                + bitLength + " cannot be shown in binary", LogLevel.Error);
            FieldDisplayNode errorNode = new FieldDisplayNode(label + ": bit length " + bitLength
                + " cannot be shown in binary");
            errorNode.AddByteRange(extractor.GetByteRangeFor(slotId));
            parent.AddChild(errorNode);
            return value;
        }

        StringBuilder digits = new StringBuilder("0b ");
        for (uint remaining = bitLength; remaining > 0; remaining--)
        {
            uint bitIndex = remaining - 1;
            uint bit = (value >> (int)bitIndex) & 1u;
            if (bit == 1u)
            {
                digits.Append('1');
            }
            else
            {
                digits.Append('0');
            }

            if (bitIndex % 4u == 0u && bitIndex != 0u)
            {
                digits.Append(' ');
            }
        }

        FieldDisplayNode newNode = new FieldDisplayNode(label + ": " + digits.ToString());
        newNode.AddByteRange(extractor.GetByteRangeFor(slotId));
        parent.AddChild(newNode);

        DebugLog.Write(LogChannel.Fields, "FieldNodes.AddBinaryNode: '" + label + "' shown as "
            + bitLength + " bit(s)", LogLevel.Trace);
        return value;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddFloatNode
    //
    // Builds a display node for a float field and adds it beneath the supplied parent.  The
    // field's value is read from the extractor's active bag, formatted per the format string,
    // and the slot's byte range is attached to the new node.
    //
    // extractor:  The extractor whose active bag holds the field.
    // slotId:     The slot to extract.
    // label:      The label to use in the new display node.
    // parent:     The display node's parent.
    // format:     Numeric format string passed to ToString.  Defaults to "F".
    ///////////////////////////////////////////////////////////////////////////////////////////
    public static float AddFloatNode(FieldExtractor extractor, SlotId slotId, string label,
        FieldDisplayNode parent, string format = "F")
    {
        float value = extractor.GetFloatAt(slotId);
        FieldDisplayNode newNode = new FieldDisplayNode(label + ": " + value.ToString(format));
        newNode.AddByteRange(extractor.GetByteRangeFor(slotId));
        parent.AddChild(newNode);
        return value;
    }
    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddDoubleNode
    //
    // Builds a display node for a double field and adds it beneath the supplied parent.  The
    // field's value is read from the extractor's active bag, formatted per the format string,
    // and the slot's byte range is attached to the new node.
    //
    // extractor:  The extractor whose active bag holds the field.
    // slotId:     The slot to extract.
    // label:      The label to use in the new display node.
    // parent:     The display node's parent.
    // format:     Numeric format string passed to ToString.  Defaults to "F".
    ///////////////////////////////////////////////////////////////////////////////////////////
    public static double AddDoubleNode(FieldExtractor extractor, SlotId slotId, string label,
        FieldDisplayNode parent, string format = "F")
    {
        double value = extractor.GetDoubleAt(slotId);
        FieldDisplayNode newNode = new FieldDisplayNode(label + ": " + value.ToString(format));
        newNode.AddByteRange(extractor.GetByteRangeFor(slotId));
        parent.AddChild(newNode);
        return value;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddStringNode
    //
    // Builds a display node for a string field and adds it beneath the supplied parent.  The
    // field's value is read from the extractor's active bag, and the slot's byte range is
    // attached to the new node.  An empty string is shown as "None".
    //
    // extractor:  The extractor whose active bag holds the field.
    // slotId:     The slot to extract.
    // payload:    The payload the active bag was extracted from.
    // label:      The label to use in the new display node.
    // parent:     The display node's parent.
    //
    // Returns:    The text shown for the field.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public static string AddStringNode(FieldExtractor extractor, SlotId slotId,
        ReadOnlySpan<byte> payload, string label, FieldDisplayNode parent)
    {
        string value = extractor.GetStringAt(slotId, payload);
        if (value.Length == 0)
        {
            DebugLog.Write(LogChannel.Fields, "FieldNodes.AddStringNode: '" + label
                + "' is empty, shown as None", LogLevel.Trace);
            value = "None";
        }
        FieldDisplayNode newNode = new FieldDisplayNode(label + ": " + value);
        newNode.AddByteRange(extractor.GetByteRangeFor(slotId));
        parent.AddChild(newNode);
        return value;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddBooleanNode
    //
    // Builds a display node for a Boolean field and adds it beneath the supplied parent.  The
    // field's value is read from the extractor's active bag, and the slot's byte range is
    // attached to the new node.
    //
    // extractor:  The extractor whose active bag holds the field.
    // slotId:     The slot to extract.
    // label:      The label to use in the new display node.
    // parent:     The display node's parent.
    // format:     Numeric format string.  "?" renders hex and decimal together; a format
    //             beginning with 'X' renders hex with a 0x prefix; any other format is passed
    //             to ToString directly.  Defaults to "X".
    ///////////////////////////////////////////////////////////////////////////////////////////

    public static uint AddBooleanNode(FieldExtractor extractor, SlotId slotId, string label,
        FieldDisplayNode parent)
    {
        string valueString;
        uint value = extractor.GetUIntAt(slotId);

        if (value == 0)
        {
            valueString = "false";
        }
        else
        {
            valueString = "true";
        }

        FieldDisplayNode newNode = new FieldDisplayNode(label + ": " + valueString);
        newNode.AddByteRange(extractor.GetByteRangeFor(slotId));
        parent.AddChild(newNode);
        return value;
    }


    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddLabeledNode
    //
    // Builds a display node carrying the supplied label text verbatim and adds it beneath the
    // supplied parent, attaching the slot's byte range.  The caller formats the label, including
    // any field values or lookups it embeds; no field is read here.
    //
    // extractor:  The extractor holding the byte range for the slot.
    // slotId:     The slot whose byte range the new node carries.
    // label:      The complete display text for the new node.
    // parent:     The display node's parent.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public static FieldDisplayNode AddLabeledNode(FieldExtractor extractor, SlotId slotId, string label,
        FieldDisplayNode parent)
    {
        FieldDisplayNode newNode = new FieldDisplayNode(label);
        newNode.AddByteRange(extractor.GetByteRangeFor(slotId));
        parent.AddChild(newNode);
        return newNode;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddDbStringNode
    //
    // Builds a display node for a field holding a database string id and adds it beneath the
    // supplied parent.  The field is read as a signed value from the extractor's active bag.
    // The node shows the stored text for the string id, followed by the string id in
    // parentheses, and carries the slot's byte range.  A negative string id means the field
    // carries no string and is shown as "none".
    //
    // extractor:  The extractor whose active bag holds the field.
    // slotId:     The slot to extract.
    // type:       The string type the id belongs to.
    // label:      The label to use in the new display node.
    // parent:     The display node's parent.
    //
    // Returns:    The text shown for the string id.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public static string AddDbStringNode(FieldExtractor extractor, SlotId slotId, DbStringType type,
        string label, FieldDisplayNode parent)
    {
        int stringId = extractor.GetIntAt(slotId);
        string text;

        if (stringId < 0)
        {
            text = "None";
            DebugLog.Write(LogChannel.Opcodes, "FieldNodes.AddDbStringNode: " + label +
                " carries no string id.", LogLevel.Trace);
        }
        else
        {
            text = DbStringGateway.Instance.LookupString(type, (uint)stringId);
            DebugLog.Write(LogChannel.Opcodes, "FieldNodes.AddDbStringNode: " + label + " string id " +
                stringId + " is '" + text + "'.", LogLevel.Trace);
        }

        FieldDisplayNode newNode = new FieldDisplayNode(label + ": " + text + " (SID " + stringId + ")");
        newNode.AddByteRange(extractor.GetByteRangeFor(slotId));
        parent.AddChild(newNode);
        return text;
    }
}
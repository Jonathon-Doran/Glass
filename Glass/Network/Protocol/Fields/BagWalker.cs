namespace Glass.Network.Protocol.Fields;

///////////////////////////////////////////////////////////////////////////////////////////////
// BagWalker
//
// Iterator over the filled slots of a FieldBag.  Holds its own position so
// multiple walkers can traverse the same bag concurrently.  Produced by
// FieldBag.Walk; not constructed directly by callers.
///////////////////////////////////////////////////////////////////////////////////////////////
public struct BagWalker
{
    private readonly FieldBag _bag;
    private int _position;

    ///////////////////////////////////////////////////////////////////////////////////////////
    // BagWalker (constructor)
    //
    // bag:  The bag to walk.
    ///////////////////////////////////////////////////////////////////////////////////////////
    internal BagWalker(FieldBag bag)
    {
        _bag = bag;
        _position = -1;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Next
    //
    // Advances past any Empty slots and returns the next filled slot as a
    // FieldBinding.  Returns null when there are no more filled slots.
    //
    // payload:  The payload the bag was extracted from.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public FieldBinding? Next(ReadOnlySpan<byte> payload)
    {
        return _bag.NextAfter(ref _position, payload);
    }
}

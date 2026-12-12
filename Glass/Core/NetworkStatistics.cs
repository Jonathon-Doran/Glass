using Glass.Core.Logging;

namespace Glass.Core;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// NetworkStatistics
//
// Counts the application messages that reach opcode dispatch: those passed to a handler and those with no handler, and
// the time of the most recent one.  The counters are updated on the network thread without locking and read on the
// UI thread for display.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public static class NetworkStatistics
{
    private const LogLevel defaultLoglevel = LogLevel.Info;

    private static ulong _messagesDispatched = 0;    // messages passed to a handler
    private static ulong _messagesUnhandled = 0;     // messages with no handler for their opcode
    private static long _lastMessageTicks = 0;       // DateTime ticks of the most recent message, 0 when none

    // The number of messages passed to a handler.
    public static ulong MessagesDispatched => Interlocked.Read(ref _messagesDispatched);

    // The number of messages whose opcode has no handler.
    public static ulong MessagesUnhandled => Interlocked.Read(ref _messagesUnhandled);

    // The capture time of the most recent message, or null when no message has been counted.
    public static DateTime? LastMessageTime
    {
        get
        {
            long ticks = Interlocked.Read(ref _lastMessageTicks);
            if (ticks == 0)
            {
                return null;
            }
            return new DateTime(ticks);
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // CountMessage
    //
    // Counts one application message as passed to a handler or as having no handler, and records its time as the time
    // of the most recent message.  Safe to call from any thread.
    //
    // handled:  True when the message was passed to a handler, false when its opcode has no handler.
    // time:     The time the message was captured.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void CountMessage(bool handled, DateTime time)
    {
        if (handled)
        {
            Interlocked.Increment(ref _messagesDispatched);
        }
        else
        {
            Interlocked.Increment(ref _messagesUnhandled);
        }

        Interlocked.Exchange(ref _lastMessageTicks, time.Ticks);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Reset
    //
    // Sets both message counts to zero and clears the time of the most recent message.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void Reset()
    {
        Interlocked.Exchange(ref _messagesDispatched, 0);
        Interlocked.Exchange(ref _messagesUnhandled, 0);
        Interlocked.Exchange(ref _lastMessageTicks, 0);

        DebugLog.Write(LogChannel.Network, "NetworkStatistics.Reset: message counts cleared.", defaultLoglevel);
    }
}
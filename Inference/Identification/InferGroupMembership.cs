using Glass.Core;
using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Network.Client;
using Glass.Network.Protocol;
using Inference.Core;
using Inference.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace Inference.Identification;

///////////////////////////////////////////////////////////////////////////////////////////////
// InferGroupMembership
//
// Identifies the four group membership opcodes together, as one group: the group roster,
// the join confirmation, the leader notice, and the leave notice.  Every feature rests on
// identifiers: the names and character ids of the characters on the capture's zone
// sessions, and the server group id, which is taken from the first four bytes of roster
// packets.  The four are proposed and accepted as a unit.
///////////////////////////////////////////////////////////////////////////////////////////////
public class InferGroupMembership : IInferOpcodes
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private const string RosterOpcodeName = "OP_Group_Roster";
    private const string JoinOpcodeName = "OP_Group_Join";
    private const string LeaderOpcodeName = "OP_Group_Leader";
    private const string LeaveOpcodeName = "OP_Group_Leave";
    private const string GroupLabelConstant = "Group membership";

    private const int GroupIdLength = 4;                 // bytes in the server group id at the start of a roster
    private const int MemberCountOffset = 4;             // byte offset of the 32-bit member count member
    private const int RosterNameRepeats = 2;             // times one known name appears in a roster packet (the leader)
    private const int JoinIdRepeats = 2;                 // times the named character's id appears in a join packet
    private const int ReportedGroups = 3;                // best groups returned, highest confidence first
    private const int ExampleCount = 5;                  // packet numbers reported per failed test
    private const int MinHits = 2;                       // hits a wire value needs before it can be chosen
    private const double ReportThreshold = 0.40;         // minimum group confidence to emit a proposal
    private const double RosterThreshold = 0.40;         // minimum roster confidence for the chosen roster

    ///////////////////////////////////////////////////////////////////////////////////////////
    // MemberPacket
    //
    // One unaccepted zone-to-client packet holding a roster candidate's group id and exactly
    // one known character name.  PacketIndex is its message number, WireValue its wire value
    // and Length its payload length.  Named is the character whose name it holds.
    // OnNamedSession is true when it arrived on that character's own session.  IdCount is
    // the number of times that character's id appears in the payload.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private class MemberPacket
    {
        public uint PacketIndex;
        public OpcodeValue WireValue = OpcodeValue.None;
        public int Length;
        public Character? Named;
        public bool OnNamedSession;
        public int IdCount;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // MemberEvent
    //
    // The copies of one message: member packets with the same wire value and identical
    // payload bytes.  FirstIndex is the message number of the first copy, WireValue the wire
    // value, Length the payload length, and Named the character the copies name.
    // ReachedNamed is true when any copy arrived on the named character's own session, and
    // ReachedIndex is then the message number of the first such copy; ReachedIndex has no
    // meaning when ReachedNamed is false.  NextRosterLeader is true when the next roster
    // packet on the named character's session after ReachedIndex holds the named
    // character's name at least RosterNameRepeats times.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private class MemberEvent
    {
        public uint FirstIndex;
        public OpcodeValue WireValue = OpcodeValue.None;
        public int Length;
        public Character? Named;
        public bool ReachedNamed;
        public uint ReachedIndex;
        public bool NextRosterLeader;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Infer
    //
    // Identifies the group membership opcodes in two phases.  Phase 1 chooses the roster,
    // which anchors the group: every unaccepted wire value with more than one payload size
    // whose packets yield at least one group id is scored as a roster, and the one with the
    // highest roster confidence is chosen.  No roster is chosen when two wire values share
    // the highest confidence, or when the highest is below RosterThreshold; the reason is
    // added to the result's messages.  Phase 2 chooses the join, leader and leave wire values
    // against the chosen roster and builds the group proposal.  The proposal is reported when
    // its group confidence reaches ReportThreshold; otherwise its evidence is added to the
    // result's messages.  The counts at each stage are added to the result's messages.
    //
    // catalog:  The session's cataloged packets.
    //
    // Returns:  The result for the group membership group.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public IdentificationResult Infer(PacketCatalog catalog)
    {
        DebugLog.Write(LogChannel.InferenceDebug, "InferGroupMembership.Infer: starting", defaultLoglevel);

        IdentificationResult result = new IdentificationResult();
        result.OpcodeNames.Add(RosterOpcodeName);
        result.OpcodeNames.Add(JoinOpcodeName);
        result.OpcodeNames.Add(LeaderOpcodeName);
        result.OpcodeNames.Add(LeaveOpcodeName);
        result.GroupLabel = GroupLabelConstant;

        List<Character> characters = InferSupport.CollectCharacters(catalog);
        if (characters.Count == 0)
        {
            result.Messages.Add("no zone session has a character");
            DebugLog.Write(LogChannel.InferenceDebug,
                "InferGroupMembership.Infer: no zone session has a character", LogLevel.Warn);
            return result;
        }
        result.Messages.Add(characters.Count + " characters");

        List<CatalogedPacket> packets = InferSupport.BuildZoneToClientList(catalog);
        if (packets.Count == 0)
        {
            result.Messages.Add("no unaccepted zone-to-client traffic");
            DebugLog.Write(LogChannel.InferenceDebug,
                "InferGroupMembership.Infer: no unaccepted zone-to-client traffic", LogLevel.Warn);
            return result;
        }

        // Phase 1: choose the roster
        OpcodeValue roster = OpcodeValue.None;
        double rosterConfidence = 0.0;
        string rosterEvidence = string.Empty;
        HashSet<uint> rosterGroupIds = new HashSet<uint>();
        List<OpcodeValue> tied = new List<OpcodeValue>();
        int rosterCandidates = 0;

        List<OpcodeValue> ranked = catalog.OpcodesByCountDescending();
        for (int rank = 0; rank < ranked.Count; rank++)
        {
            OpcodeValue wireValue = ranked[rank];
            if (AcceptedOpcodes.Instance.IsAccepted(wireValue))
            {
                continue;
            }

            OpcodeStats? statsOrNull = catalog.StatsFor(wireValue);
            if (statsOrNull == null)
            {
                DebugLog.Write(LogChannel.InferenceDebug,
                    "InferGroupMembership.Infer: no stats for wireValue " + wireValue, LogLevel.Warn);
                continue;
            }
            if (statsOrNull.Value.DistinctSizeCount < 2)
            {
                continue;
            }

            HashSet<uint> groupIds = new HashSet<uint>();
            string evidence;
            double confidence = ScoreRoster(wireValue, packets, characters, groupIds, out evidence);
            if (groupIds.Count == 0)
            {
                DebugLog.Write(LogChannel.InferenceDebug,
                    "InferGroupMembership.Infer: wireValue " + wireValue + " yields no group id, not a roster candidate",
                    defaultLoglevel);
                continue;
            }
            rosterCandidates++;

            if (confidence > rosterConfidence)
            {
                roster = wireValue;
                rosterConfidence = confidence;
                rosterEvidence = evidence;
                rosterGroupIds = groupIds;
                tied.Clear();
                tied.Add(wireValue);
            }
            else if (confidence == rosterConfidence)
            {
                tied.Add(wireValue);
            }

            DebugLog.Write(LogChannel.InferenceDebug,
                "InferGroupMembership.Infer: roster candidate " + wireValue + " roster "
                + confidence.ToString("F3") + ", " + groupIds.Count + " group ids", defaultLoglevel);
        }

        result.Messages.Add(rosterCandidates + " roster candidates");

        if (!roster.Exists)
        {
            DebugLog.Write(LogChannel.InferenceDebug,
                "InferGroupMembership.Infer: no roster candidates", LogLevel.Warn);
            return result;
        }

        if (tied.Count > 1)
        {
            string tiedList = string.Join(", ", tied);
            result.Messages.Add("roster tie at " + rosterConfidence.ToString("F2") + " between " + tiedList
                + ", no roster chosen");
            DebugLog.Write(LogChannel.InferenceDebug,
                "InferGroupMembership.Infer: roster tie at " + rosterConfidence.ToString("F3") + " between "
                + tiedList + ", no roster chosen", LogLevel.Warn);
            return result;
        }

        if (rosterConfidence < RosterThreshold)
        {
            result.Messages.Add("best roster " + roster + " at " + rosterConfidence.ToString("F2")
                + " is below the roster threshold " + RosterThreshold.ToString("F2"));
            DebugLog.Write(LogChannel.InferenceDebug,
                "InferGroupMembership.Infer: best roster " + roster + " at " + rosterConfidence.ToString("F3")
                + " below roster threshold", LogLevel.Warn);
            return result;
        }

        result.Messages.Add("roster " + roster + " at " + rosterConfidence.ToString("F2"));
        DebugLog.Write(LogChannel.InferenceDebug,
            "InferGroupMembership.Infer: chose roster " + roster + " at " + rosterConfidence.ToString("F3")
            + ", " + rosterGroupIds.Count + " group ids", defaultLoglevel);

        // Phase 2: find the group around the chosen roster
        List<MemberPacket> members = CollectMembers(packets, roster, rosterGroupIds, characters);
        List<MemberEvent> events = BuildEvents(catalog, members);
        MarkRosterLeaders(packets, roster, events);
        InferenceProposal group = ScoreMembers(roster, rosterConfidence, rosterEvidence, members, events);

        if (group.Confidence < ReportThreshold)
        {
            result.Messages.Add("group below threshold: " + group.Evidence);
            DebugLog.Write(LogChannel.InferenceDebug,
                "InferGroupMembership.Infer: roster " + roster + " group " + group.Confidence.ToString("F3")
                + " below threshold, " + members.Count + " member packets, " + events.Count + " events",
                LogLevel.Warn);
            return result;
        }

        result.Proposals.Add(group);
        DebugLog.Write(LogChannel.InferenceDebug,
            "InferGroupMembership.Infer: roster " + roster + ", " + members.Count + " member packets, "
            + events.Count + " events, group " + group.Confidence.ToString("F3"), defaultLoglevel);
        return result;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ScoreRoster
    //
    // Scores one wire value as the group roster over its packets in the zone-to-client list.
    // A packet is a hit when its first GroupIdLength bytes, read as a little-endian value, are
    // not 0, and the 32-bit little-endian member count at MemberCountOffset equals the number
    // of distinct known character names in the payload.  The group id of each hit is added to
    // the group ids.  The confidence is hits / tests, or 0 when the wire value has no packets
    // in the list.
    //
    // wireValue:   The wire value taken as the roster.
    // packets:     The unaccepted zone-to-client packets.
    // characters:  The known characters.
    // groupIds:    Receives the group ids read from the hits.
    // evidence:    Receives the hit count, test count, and up to ExampleCount message
    //              numbers of misses.
    //
    // Returns:  The roster confidence.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static double ScoreRoster(OpcodeValue wireValue, List<CatalogedPacket> packets,
        List<Character> characters, HashSet<uint> groupIds, out string evidence)
    {
        const int MemberCountLength = 4;                 // bytes in the 32-bit member count

        List<byte[]> nameBytes = new List<byte[]>();
        for (int characterIndex = 0; characterIndex < characters.Count; characterIndex++)
        {
            nameBytes.Add(Encoding.ASCII.GetBytes(characters[characterIndex].Name));
        }

        int tests = 0;
        int hits = 0;
        List<uint> misses = new List<uint>();

        for (int packetIndex = 0; packetIndex < packets.Count; packetIndex++)
        {
            CatalogedPacket packet = packets[packetIndex];
            if (packet.Metadata.WireValue != wireValue)
            {
                continue;
            }
            tests++;

            ReadOnlySpan<byte> payload = packet.Payload.AsReadOnlySpan();
            if (payload.Length < MemberCountOffset + MemberCountLength)
            {
                if (misses.Count < ExampleCount)
                {
                    misses.Add(packet.PacketIndex);
                }
                continue;
            }

            uint groupId = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(payload);
            if (groupId == 0)
            {
                if (misses.Count < ExampleCount)
                {
                    misses.Add(packet.PacketIndex);
                }
                continue;
            }

            uint memberCount = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(
                payload.Slice(MemberCountOffset, MemberCountLength));

            uint namesFound = 0;
            for (int nameIndex = 0; nameIndex < nameBytes.Count; nameIndex++)
            {
                if (InferSupport.CountName(payload, nameBytes[nameIndex]) > 0)
                {
                    namesFound++;
                }
            }

            if ((namesFound == 0) || (namesFound != memberCount))
            {
                if (misses.Count < ExampleCount)
                {
                    misses.Add(packet.PacketIndex);
                }
                continue;
            }
            hits++;

            if (groupIds.Add(groupId))
            {
                DebugLog.Write(LogChannel.InferenceDebug,
                    "InferGroupMembership.ScoreRoster: wireValue " + wireValue + " packet " + packet.PacketIndex
                    + " group id 0x" + groupId.ToString("X") + ", " + memberCount + " members", defaultLoglevel);
            }
        }

        double confidence = tests > 0 ? (double)hits / tests : 0.0;
        evidence = hits + "/" + tests + " packets with a member count matching their names"
            + (misses.Count > 0 ? ", missing at " + string.Join(", ", misses) : string.Empty);

        DebugLog.Write(LogChannel.InferenceDebug,
            "InferGroupMembership.ScoreRoster: wireValue " + wireValue + " " + evidence + ", "
            + groupIds.Count + " group ids, confidence " + confidence.ToString("F2"), defaultLoglevel);
        return confidence;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // CollectMembers
    //
    // Gathers the member packets for one roster candidate: zone-to-client packets of other
    // wire values that hold at least one of the candidate's group ids and the name of
    // exactly one known character.  Each records the named character, whether the packet
    // arrived on that character's own session, and how many times that character's id
    // occurs in the payload.
    //
    // packets:          The unaccepted zone-to-client packets.
    // rosterWireValue:  The wire value taken as the roster; its packets are not members.
    // groupIds:         The group ids read from the roster candidate.
    // characters:       The known characters.
    //
    // Returns:  The member packets, in arrival order.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static List<MemberPacket> CollectMembers(List<CatalogedPacket> packets, OpcodeValue rosterWireValue,
        HashSet<uint> groupIds, List<Character> characters)
    {
        List<byte[]> nameBytes = new List<byte[]>();
        for (int characterIndex = 0; characterIndex < characters.Count; characterIndex++)
        {
            nameBytes.Add(Encoding.ASCII.GetBytes(characters[characterIndex].Name));
        }

        List<MemberPacket> members = new List<MemberPacket>();
        int withGroupId = 0;
        int multipleNames = 0;

        for (int packetIndex = 0; packetIndex < packets.Count; packetIndex++)
        {
            CatalogedPacket packet = packets[packetIndex];
            if (packet.Metadata.WireValue == rosterWireValue)
            {
                continue;
            }

            ReadOnlySpan<byte> payload = packet.Payload.AsReadOnlySpan();
            bool holdsGroupId = false;
            foreach (uint groupId in groupIds)
            {
                if (InferSupport.CountUInt(payload, groupId) > 0)
                {
                    holdsGroupId = true;
                    break;
                }
            }
            if (!holdsGroupId)
            {
                continue;
            }
            withGroupId++;

            Character? named = null;
            int namesFound = 0;
            for (int nameIndex = 0; nameIndex < nameBytes.Count; nameIndex++)
            {
                if (InferSupport.CountName(payload, nameBytes[nameIndex]) > 0)
                {
                    namesFound++;
                    named = characters[nameIndex];
                }
            }
            if (namesFound == 0 || named == null)
            {
                continue;
            }
            if (namesFound > 1)
            {
                multipleNames++;
                continue;
            }

            Character? owner = packet.Metadata.Session.Character;

            MemberPacket member = new MemberPacket();
            member.PacketIndex = packet.PacketIndex;
            member.WireValue = packet.Metadata.WireValue;
            member.Length = payload.Length;
            member.Named = named;
            member.OnNamedSession = owner != null && owner.Name == named.Name;
            member.IdCount = InferSupport.CountUInt(payload, named.CharacterId.Value);
            members.Add(member);
        }

        DebugLog.Write(LogChannel.InferenceDebug,
            "InferGroupMembership.CollectMembers: roster " + rosterWireValue + ", " + withGroupId
            + " packets with a group id, " + multipleNames + " with several names left out, "
            + members.Count + " member packets", defaultLoglevel);
        return members;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // BuildEvents
    //
    // Groups member packets into events: packets with the same wire value and identical
    // payload bytes are copies of one event.  An event reached the named character when any
    // of its copies arrived on that character's own session, and the message number of the
    // first such copy is recorded as the event's ReachedIndex.  Each member's payload is read
    // from the catalog by message number; a member whose packet cannot be read is left out.
    //
    // catalog:  The session's cataloged packets.
    // members:  The member packets, in arrival order.
    //
    // Returns:  The events, in order of their first copy.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static List<MemberEvent> BuildEvents(PacketCatalog catalog, List<MemberPacket> members)
    {
        List<MemberEvent> events = new List<MemberEvent>();
        Dictionary<string, MemberEvent> byContent = new Dictionary<string, MemberEvent>();

        for (int memberIndex = 0; memberIndex < members.Count; memberIndex++)
        {
            MemberPacket member = members[memberIndex];

            CatalogedPacket? packetOrNull = catalog.PacketAt(member.PacketIndex);
            if (packetOrNull == null)
            {
                DebugLog.Write(LogChannel.InferenceDebug,
                    "InferGroupMembership.BuildEvents: no packet at index " + member.PacketIndex, LogLevel.Error);
                continue;
            }

            string key = member.WireValue + ":" + Convert.ToHexString(packetOrNull.Value.Payload.AsReadOnlySpan());

            MemberEvent? memberEvent;
            if (!byContent.TryGetValue(key, out memberEvent))
            {
                memberEvent = new MemberEvent();
                memberEvent.FirstIndex = member.PacketIndex;
                memberEvent.WireValue = member.WireValue;
                memberEvent.Length = member.Length;
                memberEvent.Named = member.Named;
                byContent[key] = memberEvent;
                events.Add(memberEvent);
            }

            if (member.OnNamedSession && !memberEvent.ReachedNamed)
            {
                memberEvent.ReachedNamed = true;
                memberEvent.ReachedIndex = member.PacketIndex;
                DebugLog.Write(LogChannel.InferenceDebug,
                    "InferGroupMembership.BuildEvents: event at " + memberEvent.FirstIndex + " wireValue "
                    + memberEvent.WireValue + " reached '" + member.Named?.Name + "' at " + member.PacketIndex,
                    defaultLoglevel);
            }
        }

        DebugLog.Write(LogChannel.InferenceDebug,
            "InferGroupMembership.BuildEvents: " + members.Count + " member packets, " + events.Count + " events",
            defaultLoglevel);
        return events;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // MarkRosterLeaders
    //
    // Sets NextRosterLeader on each event that reached its named character, from the next
    // roster packet on that character's own session after the copy that reached it.  The
    // packets are walked once in arrival order: the packet at an event's ReachedIndex places
    // the event in waiting on that packet's session, and a roster packet resolves every event
    // waiting on its session, marking it when the event's character's name occurs in the
    // roster at least RosterNameRepeats times.  An event that did not reach its named
    // character, or that has no later roster on that character's session, is left unmarked.
    //
    // packets:          The unaccepted zone-to-client packets, in arrival order.
    // rosterWireValue:  The wire value taken as the roster.
    // events:           The events to mark.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static void MarkRosterLeaders(List<CatalogedPacket> packets, OpcodeValue rosterWireValue,
        List<MemberEvent> events)
    {
        Dictionary<uint, MemberEvent> byReachedIndex = new Dictionary<uint, MemberEvent>();
        int notReached = 0;
        for (int eventIndex = 0; eventIndex < events.Count; eventIndex++)
        {
            MemberEvent memberEvent = events[eventIndex];
            if (!memberEvent.ReachedNamed)
            {
                notReached++;
                DebugLog.Write(LogChannel.InferenceDebug,
                    "InferGroupMembership.MarkRosterLeaders: event at " + memberEvent.FirstIndex + " wireValue "
                    + memberEvent.WireValue + " did not reach its named character, not resolved", defaultLoglevel);
                continue;
            }
            byReachedIndex[memberEvent.ReachedIndex] = memberEvent;
        }

        Dictionary<Session, List<MemberEvent>> waiting = new Dictionary<Session, List<MemberEvent>>();
        int resolved = 0;
        int matched = 0;

        for (int packetIndex = 0; packetIndex < packets.Count; packetIndex++)
        {
            CatalogedPacket packet = packets[packetIndex];
            Session session = packet.Metadata.Session;

            MemberEvent? memberEvent;
            if (byReachedIndex.TryGetValue(packet.PacketIndex, out memberEvent))
            {
                List<MemberEvent>? sessionWaiting;
                if (!waiting.TryGetValue(session, out sessionWaiting))
                {
                    sessionWaiting = new List<MemberEvent>();
                    waiting[session] = sessionWaiting;
                }
                sessionWaiting.Add(memberEvent);
                continue;
            }

            if (packet.Metadata.WireValue != rosterWireValue)
            {
                continue;
            }

            List<MemberEvent>? rosterWaiting;
            if (!waiting.TryGetValue(session, out rosterWaiting) || rosterWaiting.Count == 0)
            {
                continue;
            }

            ReadOnlySpan<byte> payload = packet.Payload.AsReadOnlySpan();
            for (int waitingIndex = 0; waitingIndex < rosterWaiting.Count; waitingIndex++)
            {
                MemberEvent pending = rosterWaiting[waitingIndex];
                resolved++;
                if (pending.Named == null)
                {
                    DebugLog.Write(LogChannel.InferenceDebug,
                        "InferGroupMembership.MarkRosterLeaders: event at " + pending.FirstIndex
                        + " has no named character", LogLevel.Error);
                    continue;
                }

                byte[] nameBytes = Encoding.ASCII.GetBytes(pending.Named.Name);
                pending.NextRosterLeader = InferSupport.CountName(payload, nameBytes) >= RosterNameRepeats;
                if (pending.NextRosterLeader)
                {
                    matched++;
                }

                DebugLog.Write(LogChannel.InferenceDebug,
                    "InferGroupMembership.MarkRosterLeaders: event at " + pending.FirstIndex + " wireValue "
                    + pending.WireValue + " '" + pending.Named.Name + "' reached at " + pending.ReachedIndex
                    + ", roster at " + packet.PacketIndex
                    + (pending.NextRosterLeader ? " names it leader" : " does not name it leader"),
                    defaultLoglevel);
            }
            rosterWaiting.Clear();
        }

        int reached = events.Count - notReached;
        DebugLog.Write(LogChannel.InferenceDebug,
            "InferGroupMembership.MarkRosterLeaders: roster " + rosterWireValue + ", " + events.Count + " events, "
            + notReached + " not reaching the named character, " + resolved + " followed by a roster, " + matched
            + " named leader, " + (reached - resolved) + " with no later roster", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ScoreMembers
    //
    // Chooses the join, leader and leave wire values for one roster candidate and builds the
    // group proposal.  Every share is scored as hits / tests, and only a wire value with at
    // least MinHits hits can be chosen.  When two or more wire values share the best score,
    // none is chosen and the tied wire values are named in the member's evidence.  A member
    // with no choice has confidence 0.
    //
    // The join is chosen first, over member packets: a hit is a packet on the named
    // character's own session holding that character's id at least JoinIdRepeats times.  The
    // leader is chosen next, over events of the other wire values: a hit is an event that
    // reached the named character and whose next roster names that character leader.  The
    // leave is chosen last, over events of the remaining wire values: a hit is an event that
    // did not reach the named character.  The group confidence is the lowest of the four
    // member confidences.  Each member's evidence lists up to ExampleCount message numbers
    // where its test failed.
    //
    // rosterWireValue:   The wire value taken as the roster.
    // rosterConfidence:  The roster's confidence.
    // rosterEvidence:    The roster's evidence.
    // members:           The member packets for this roster candidate.
    // events:            The events built from those member packets.
    //
    // Returns:  The group proposal.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static InferenceProposal ScoreMembers(OpcodeValue rosterWireValue, double rosterConfidence,
        string rosterEvidence, List<MemberPacket> members, List<MemberEvent> events)
    {
        static OpcodeValue BestShare(string memberName, Dictionary<OpcodeValue, int> tests,
            Dictionary<OpcodeValue, int> hits, out int bestHits, out int bestTests, out string tied)
        {
            OpcodeValue winner = OpcodeValue.None;
            double bestShare = 0.0;
            bestHits = 0;
            bestTests = 0;
            List<OpcodeValue> best = new List<OpcodeValue>();

            foreach (KeyValuePair<OpcodeValue, int> entry in hits)
            {
                if (entry.Value < MinHits)
                {
                    DebugLog.Write(LogChannel.InferenceDebug,
                        "InferGroupMembership.ScoreMembers.BestShare: " + memberName + " wireValue " + entry.Key
                        + " has " + entry.Value + " hits, below " + MinHits + ", not eligible", defaultLoglevel);
                    continue;
                }

                int testCount = tests[entry.Key];
                double share = (double)entry.Value / testCount;
                if (share > bestShare)
                {
                    winner = entry.Key;
                    bestShare = share;
                    bestHits = entry.Value;
                    bestTests = testCount;
                    best.Clear();
                    best.Add(entry.Key);
                }
                else if (share == bestShare)
                {
                    best.Add(entry.Key);
                }
            }

            if (best.Count > 1)
            {
                tied = string.Join(", ", best);
                DebugLog.Write(LogChannel.InferenceDebug,
                    "InferGroupMembership.ScoreMembers.BestShare: " + memberName + " tie at share "
                    + bestShare.ToString("F2") + " between " + tied + ", none chosen", LogLevel.Warn);
                bestHits = 0;
                bestTests = 0;
                return OpcodeValue.None;
            }

            tied = string.Empty;
            DebugLog.Write(LogChannel.InferenceDebug,
                "InferGroupMembership.ScoreMembers.BestShare: " + memberName + " chose " + winner + " at "
                + bestHits + "/" + bestTests, defaultLoglevel);
            return winner;
        }

        // join, over member packets
        Dictionary<OpcodeValue, int> joinTests = new Dictionary<OpcodeValue, int>();
        Dictionary<OpcodeValue, int> joinHits = new Dictionary<OpcodeValue, int>();
        for (int memberIndex = 0; memberIndex < members.Count; memberIndex++)
        {
            MemberPacket member = members[memberIndex];
            joinTests[member.WireValue] = joinTests.GetValueOrDefault(member.WireValue) + 1;
            if (member.OnNamedSession && member.IdCount >= JoinIdRepeats)
            {
                joinHits[member.WireValue] = joinHits.GetValueOrDefault(member.WireValue) + 1;
            }
        }

        int joinVotes;
        int joinCount;
        string joinTied;
        OpcodeValue join = BestShare(JoinOpcodeName, joinTests, joinHits, out joinVotes, out joinCount, out joinTied);

        List<uint> joinMissing = new List<uint>();
        for (int memberIndex = 0; memberIndex < members.Count; memberIndex++)
        {
            MemberPacket member = members[memberIndex];
            if (!join.Exists || member.WireValue != join)
            {
                continue;
            }
            bool joinHit = member.OnNamedSession && member.IdCount >= JoinIdRepeats;
            if (!joinHit && joinMissing.Count < ExampleCount)
            {
                joinMissing.Add(member.PacketIndex);
            }
        }

        if (!join.Exists)
        {
            DebugLog.Write(LogChannel.InferenceDebug,
                "InferGroupMembership.ScoreMembers: roster " + rosterWireValue + " has no join chosen",
                LogLevel.Warn);
        }

        // leader, over events of the other wire values
        Dictionary<OpcodeValue, int> leaderTests = new Dictionary<OpcodeValue, int>();
        Dictionary<OpcodeValue, int> leaderHits = new Dictionary<OpcodeValue, int>();
        for (int eventIndex = 0; eventIndex < events.Count; eventIndex++)
        {
            MemberEvent memberEvent = events[eventIndex];
            if (join.Exists && memberEvent.WireValue == join)
            {
                continue;
            }
            leaderTests[memberEvent.WireValue] = leaderTests.GetValueOrDefault(memberEvent.WireValue) + 1;
            if (memberEvent.ReachedNamed && memberEvent.NextRosterLeader)
            {
                leaderHits[memberEvent.WireValue] = leaderHits.GetValueOrDefault(memberEvent.WireValue) + 1;
            }
        }

        int leaderVotes;
        int leaderCount;
        string leaderTied;
        OpcodeValue leader = BestShare(LeaderOpcodeName, leaderTests, leaderHits, out leaderVotes, out leaderCount,
            out leaderTied);

        // leave, over events of the remaining wire values
        Dictionary<OpcodeValue, int> leaveTests = new Dictionary<OpcodeValue, int>();
        Dictionary<OpcodeValue, int> leaveHits = new Dictionary<OpcodeValue, int>();
        for (int eventIndex = 0; eventIndex < events.Count; eventIndex++)
        {
            MemberEvent memberEvent = events[eventIndex];
            if (join.Exists && memberEvent.WireValue == join)
            {
                continue;
            }
            if (leader.Exists && memberEvent.WireValue == leader)
            {
                continue;
            }
            leaveTests[memberEvent.WireValue] = leaveTests.GetValueOrDefault(memberEvent.WireValue) + 1;
            if (!memberEvent.ReachedNamed)
            {
                leaveHits[memberEvent.WireValue] = leaveHits.GetValueOrDefault(memberEvent.WireValue) + 1;
            }
        }

        int leaveVotes;
        int leaveCount;
        string leaveTied;
        OpcodeValue leave = BestShare(LeaveOpcodeName, leaveTests, leaveHits, out leaveVotes, out leaveCount,
            out leaveTied);

        List<uint> leaderMissing = new List<uint>();
        List<uint> leaveMissing = new List<uint>();
        for (int eventIndex = 0; eventIndex < events.Count; eventIndex++)
        {
            MemberEvent memberEvent = events[eventIndex];
            bool leaderHit = memberEvent.ReachedNamed && memberEvent.NextRosterLeader;
            bool leaveHit = !memberEvent.ReachedNamed;
            if (leader.Exists && memberEvent.WireValue == leader && !leaderHit
                && leaderMissing.Count < ExampleCount)
            {
                leaderMissing.Add(memberEvent.FirstIndex);
            }
            if (leave.Exists && memberEvent.WireValue == leave && !leaveHit
                && leaveMissing.Count < ExampleCount)
            {
                leaveMissing.Add(memberEvent.FirstIndex);
            }
        }

        double joinConfidence = join.Exists ? (double)joinVotes / joinCount : 0.0;
        double leaderConfidence = leader.Exists ? (double)leaderVotes / leaderCount : 0.0;
        double leaveConfidence = leave.Exists ? (double)leaveVotes / leaveCount : 0.0;

        PatchLevel level = GlassContext.CurrentPatchLevel;
        InferenceProposal proposal = new InferenceProposal();

        proposal.Assignments.Add(new OpcodeAssignment
        {
            OpcodeName = RosterOpcodeName,
            Label = RosterOpcodeName,
            Opcode = new PatchOpcode(level, rosterWireValue),
            Confidence = rosterConfidence,
            Evidence = rosterEvidence
        });
        proposal.Assignments.Add(new OpcodeAssignment
        {
            OpcodeName = JoinOpcodeName,
            Label = JoinOpcodeName,
            Opcode = join.Exists ? new PatchOpcode(level, join) : PatchOpcode.None,
            Confidence = joinConfidence,
            Evidence = joinVotes + "/" + joinCount + " packets on the named session with its id twice"
                + (joinMissing.Count > 0 ? ", missing at " + string.Join(", ", joinMissing) : string.Empty)
                + (joinTied.Length > 0 ? ", tied between " + joinTied : string.Empty)
        });
        proposal.Assignments.Add(new OpcodeAssignment
        {
            OpcodeName = LeaderOpcodeName,
            Label = LeaderOpcodeName,
            Opcode = leader.Exists ? new PatchOpcode(level, leader) : PatchOpcode.None,
            Confidence = leaderConfidence,
            Evidence = leaderVotes + "/" + leaderCount + " events reaching the named character and named leader by the next roster"
                + (leaderMissing.Count > 0 ? ", missing at " + string.Join(", ", leaderMissing) : string.Empty)
                + (leaderTied.Length > 0 ? ", tied between " + leaderTied : string.Empty)
        });
        proposal.Assignments.Add(new OpcodeAssignment
        {
            OpcodeName = LeaveOpcodeName,
            Label = LeaveOpcodeName,
            Opcode = leave.Exists ? new PatchOpcode(level, leave) : PatchOpcode.None,
            Confidence = leaveConfidence,
            Evidence = leaveVotes + "/" + leaveCount + " events not reaching the named character"
                + (leaveMissing.Count > 0 ? ", missing at " + string.Join(", ", leaveMissing) : string.Empty)
                + (leaveTied.Length > 0 ? ", tied between " + leaveTied : string.Empty)
        });

        proposal.Confidence = Math.Min(Math.Min(rosterConfidence, joinConfidence),
            Math.Min(leaderConfidence, leaveConfidence));
        proposal.Evidence = "roster " + rosterConfidence.ToString("F2") + ", join " + joinConfidence.ToString("F2")
            + ", leader " + leaderConfidence.ToString("F2") + ", leave " + leaveConfidence.ToString("F2")
            + " | group " + proposal.Confidence.ToString("F3");

        DebugLog.Write(LogChannel.InferenceDebug,
            "InferGroupMembership.ScoreMembers: roster " + rosterWireValue + " join " + join + " leader " + leader
            + " leave " + leave + " | " + proposal.Evidence, defaultLoglevel);
        return proposal;
    }
}
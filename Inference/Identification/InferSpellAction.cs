using Glass.Core;
using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Network.Client;
using Glass.Network.Protocol;
using Glass.World;
using Inference.Core;
using Inference.Models;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Inference.Identification;

///////////////////////////////////////////////////////////////////////////////////////////////
// InferSpellAction
//
// Identifies OP_SpellAction, the message that reports a change to one spell gem.  Payloads
// seen so far are three little-endian 32-bit values, the gem slot, the spell id and the
// action, followed by 4 bytes of zero.  The same wire value travels in both directions: a
// client-to-zone message is answered on its session by a zone-to-client message carrying the
// same slot and spell id.  Actions seen so far are 1 (memorize), 2 (ready), 3 (forget) and 4
// (after a cast); they appear to be allocated sequentially, so any small action is accepted.
//
// Only packets on zone sessions are examined.  Every application wire value with such
// packets is examined so that each background covers all zone traffic; wire values already
// accepted are kept in the backgrounds but not proposed.  Each candidate is scored on its
// lengths, the slot and action shape, the spell id against the session character's
// spellbook, the echo of its client-to-zone messages, and the action that follows each
// memorize.
///////////////////////////////////////////////////////////////////////////////////////////////
public class InferSpellAction : IInferOpcodes
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private const string OpcodeNameConstant = "OP_SpellAction";
    private const int SlotOffset = 0;                      // offset of the 32-bit gem slot
    private const int SpellIdOffset = 4;                   // offset of the 32-bit spell id
    private const int ActionOffset = 8;                    // offset of the 32-bit action
    private const uint GemLimit = 18;                      // slot must be below this, the length of the profile's gem array
    private const uint ActionLimit = 16;                   // action must be below this
    private const uint ActionMemorize = 1;                 // action reported when a spell is memorized
    private const uint ActionReady = 2;                    // action reported when a memorized gem becomes ready
    private const int ExpectedLength = 16;                 // current OP_SpellAction payload length
    private const double LeakProbability = 0.001;          // per-packet allowance for a failed shape or spellbook test
    private const double EchoLeakProbability = 0.05;       // per client-to-zone message allowed no echo
    private const double LengthLeakProbability = 0.01;     // per distinct length other than ExpectedLength
    private const double LengthDistancePenalty = 0.5;      // log-LR per byte away from ExpectedLength
    private const double SequenceSupportLogLR = 0.2;       // log-LR per memorize followed by ready
    private const double SequenceLeakProbability = 0.01;   // per memorize followed by an action other than ready
    private const double MaxAbsLogLR = 12.0;               // clamp per feature, roughly +/- 52 decibans
    private const double ReportThreshold = 0.40;           // minimum posterior to emit a proposal

    ///////////////////////////////////////////////////////////////////////////////////////////
    // WireFacts
    //
    // One wire value's packets on zone sessions.  Packets counts them and ShapePass how many
    // pass the slot and action test.  BookTested counts the packets whose session has an
    // identified character, and BookPass how many of those carry a spell in that character's
    // spellbook.  EchoTrials counts the client-to-zone packets that pass the shape test, and
    // EchoHits how many are answered on their session by a zone-to-client packet of the same
    // wire value carrying the same slot and spell id.  SequenceConfirmed counts memorize
    // actions whose next action on the same session, direction and slot is ready, and
    // SequenceViolations those whose next action is anything else.  Lengths holds the
    // packet count per length.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private class WireFacts
    {
        public OpcodeValue WireValue;
        public int Packets = 0;
        public int ShapePass = 0;
        public int BookTested = 0;
        public int BookPass = 0;
        public int EchoTrials = 0;
        public int EchoHits = 0;
        public int SequenceConfirmed = 0;
        public int SequenceViolations = 0;
        public Dictionary<int, int> Lengths = new Dictionary<int, int>();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // PendingEcho
    //
    // A client-to-zone packet still waiting for its zone-to-client echo.  PacketIndex is the
    // packet's message number, and Slot and SpellId the gem slot and spell id it carries.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private class PendingEcho
    {
        public uint PacketIndex;
        public uint Slot;
        public uint SpellId;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Infer
    //
    // Examines every application wire value on zone sessions, counts how many of them pass
    // each of the shape, spellbook and echo tests on every packet tested, then scores each
    // unaccepted wire value against those counts.
    //
    // catalog:  The session's cataloged packets.
    //
    // Returns:  The result, with proposals ordered by posterior descending; no proposals
    //           when no wire value has packets on a zone session or nothing scores at
    //           threshold.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public IdentificationResult Infer(PacketCatalog catalog)
    {
        DebugLog.Write(LogChannel.InferenceDebug, "InferSpellAction.Infer: starting", defaultLoglevel);
        IdentificationResult result = IdentificationResult.ForOpcode(OpcodeNameConstant);

        List<WireFacts> facts = new List<WireFacts>();
        OpcodeValue[] known = catalog.KnownOpcodes();
        for (int knownIndex = 0; knownIndex < known.Length; knownIndex++)
        {
            if (SoeConstants.IsNetOpcode(known[knownIndex].Value))
            {
                continue;
            }

            WireFacts wire = ExamineWireValue(catalog, known[knownIndex]);
            if (wire.Packets > 0)
            {
                facts.Add(wire);
            }
        }

        if (facts.Count == 0)
        {
            result.Messages.Add("no packets on zone sessions");
            DebugLog.Write(LogChannel.InferenceDebug,
                "InferSpellAction.Infer: no packets on zone sessions, no proposals", LogLevel.Warn);
            return result;
        }

        int allShape = 0;
        int allBook = 0;
        int allEcho = 0;
        for (int factIndex = 0; factIndex < facts.Count; factIndex++)
        {
            WireFacts wire = facts[factIndex];
            if (wire.ShapePass == wire.Packets)
            {
                allShape++;
            }
            if (wire.BookTested > 0 && wire.BookPass == wire.BookTested)
            {
                allBook++;
            }
            if (wire.EchoTrials > 0 && wire.EchoHits == wire.EchoTrials)
            {
                allEcho++;
            }
        }

        Dictionary<int, int> pooledSizes = catalog.PooledSizeHistogram();
        for (int factIndex = 0; factIndex < facts.Count; factIndex++)
        {
            if (AcceptedOpcodes.Instance.IsAccepted(facts[factIndex].WireValue))
            {
                continue;
            }

            InferenceProposal? proposal = ScoreCandidate(facts[factIndex], allShape, allBook, allEcho,
                facts.Count, pooledSizes);
            if (proposal != null)
            {
                result.Proposals.Add(proposal);
            }
        }

        result.Proposals.Sort((first, second) => second.Confidence.CompareTo(first.Confidence));
        result.Messages.Add(facts.Count + " wire values examined, " + result.Proposals.Count + " proposals");

        DebugLog.Write(LogChannel.InferenceDebug,
            "InferSpellAction.Infer: " + facts.Count + " wire values examined, shape on all packets "
            + allShape + ", spellbook on all packets " + allBook + ", echo on all trials " + allEcho + ", "
            + result.Proposals.Count + " proposals", defaultLoglevel);
        return result;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // IsZonePacket
    //
    // Tests whether a packet belongs to a zone session.
    //
    // packet:  The packet.
    //
    // Returns:  True when the packet's Session is a zone session.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static bool IsZonePacket(CatalogedPacket packet)
    {
        Session session = packet.Metadata.Session;
        return session != null && session.ServerType == ServerType.Zone;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // PassesShape
    //
    // Tests whether a payload holds a slot and an action in range: the little-endian 32-bit
    // value at SlotOffset is below GemLimit, and the one at ActionOffset is below
    // ActionLimit.  A payload too short to hold the action fails.
    //
    // payload:  The bytes to test.
    //
    // Returns:  True when the slot and the action are in range.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static bool PassesShape(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < ActionOffset + 4)
        {
            return false;
        }

        uint slot = BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(SlotOffset));
        if (slot >= GemLimit)
        {
            return false;
        }

        uint action = BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(ActionOffset));
        return action < ActionLimit;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // PassesSpellbook
    //
    // Tests whether the little-endian 32-bit value at SpellIdOffset is a spell in a
    // character's spellbook.  A payload too short to hold the spell id fails.
    //
    // payload:    The bytes to test.
    // character:  The character whose spellbook is searched.
    //
    // Returns:  True when the spell id is in the character's spellbook.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static bool PassesSpellbook(ReadOnlySpan<byte> payload, Character character)
    {
        if (payload.Length < SpellIdOffset + 4)
        {
            return false;
        }

        Id<SpellTag> spellId = (Id<SpellTag>)BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(SpellIdOffset));
        Id<SpellTag>[] spellBook = character.SpellBook;
        for (int bookIndex = 0; bookIndex < spellBook.Length; bookIndex++)
        {
            if (spellBook[bookIndex] == spellId)
            {
                return true;
            }
        }

        return false;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ExamineWireValue
    //
    // Walks one wire value's packets once in message order, keeping only packets on zone
    // sessions, and tallies the tests.  Every packet counts toward Packets and Lengths.  A
    // packet whose session has an identified character is tested against that character's
    // spellbook.  A packet that passes the shape test is then used twice.  For the sequence
    // test, its action is compared with the last action seen for the same session, direction
    // and slot: when that last action was memorize, ready confirms and anything else is a
    // violation.  For the echo test, a client-to-zone packet becomes a pending echo on its
    // session, and a zone-to-client packet answers the oldest pending echo on its session
    // with the same slot and spell id.
    //
    // catalog:    The session's cataloged packets.
    // wireValue:  The wire value.
    //
    // Returns:  The wire value's facts.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static WireFacts ExamineWireValue(PacketCatalog catalog, OpcodeValue wireValue)
    {
        WireFacts wire = new WireFacts();
        wire.WireValue = wireValue;

        Dictionary<Session, List<PendingEcho>> pendingEchoes = new Dictionary<Session, List<PendingEcho>>();
        Dictionary<Session, Dictionary<uint, uint>> lastActionsToZone = new Dictionary<Session, Dictionary<uint, uint>>();
        Dictionary<Session, Dictionary<uint, uint>> lastActionsToClient = new Dictionary<Session, Dictionary<uint, uint>>();

        List<CatalogedPacket> bucket = catalog.PacketsFor(wireValue, null, null, int.MaxValue);
        bucket.Sort((first, second) => first.PacketIndex.CompareTo(second.PacketIndex));

        for (int bucketIndex = 0; bucketIndex < bucket.Count; bucketIndex++)
        {
            CatalogedPacket packet = bucket[bucketIndex];
            if (!IsZonePacket(packet))
            {
                continue;
            }

            Session session = packet.Metadata.Session;
            ReadOnlySpan<byte> payload = packet.Payload.AsReadOnlySpan();

            wire.Packets++;
            int seen;
            if (wire.Lengths.TryGetValue(payload.Length, out seen))
            {
                wire.Lengths[payload.Length] = seen + 1;
            }
            else
            {
                wire.Lengths[payload.Length] = 1;
            }

            Character? character = packet.Metadata.Character;
            if (character != null)
            {
                wire.BookTested++;
                if (PassesSpellbook(payload, character))
                {
                    wire.BookPass++;
                }
            }

            if (!PassesShape(payload))
            {
                continue;
            }
            wire.ShapePass++;

            uint slot = BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(SlotOffset));
            uint spellId = BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(SpellIdOffset));
            uint action = BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(ActionOffset));
            bool toZone = packet.Metadata.ToServer;

            Dictionary<Session, Dictionary<uint, uint>> lastActions = toZone ? lastActionsToZone : lastActionsToClient;
            Dictionary<uint, uint>? slotActions;
            if (!lastActions.TryGetValue(session, out slotActions))
            {
                slotActions = new Dictionary<uint, uint>();
                lastActions[session] = slotActions;
            }

            uint previousAction;
            if (slotActions.TryGetValue(slot, out previousAction) && previousAction == ActionMemorize)
            {
                if (action == ActionReady)
                {
                    wire.SequenceConfirmed++;
                }
                else
                {
                    wire.SequenceViolations++;
                    DebugLog.Write(LogChannel.InferenceDebug,
                        "InferSpellAction.ExamineWireValue: wireValue=" + wireValue + " packet " + packet.PacketIndex
                        + " slot " + slot + " action " + action + " follows memorize, sequence violation",
                        defaultLoglevel);
                }
            }
            slotActions[slot] = action;

            if (toZone)
            {
                wire.EchoTrials++;
                List<PendingEcho>? pending;
                if (!pendingEchoes.TryGetValue(session, out pending))
                {
                    pending = new List<PendingEcho>();
                    pendingEchoes[session] = pending;
                }

                PendingEcho echo = new PendingEcho();
                echo.PacketIndex = packet.PacketIndex;
                echo.Slot = slot;
                echo.SpellId = spellId;
                pending.Add(echo);
                continue;
            }

            List<PendingEcho>? waiting;
            if (!pendingEchoes.TryGetValue(session, out waiting))
            {
                continue;
            }

            for (int waitingIndex = 0; waitingIndex < waiting.Count; waitingIndex++)
            {
                if (waiting[waitingIndex].Slot == slot && waiting[waitingIndex].SpellId == spellId)
                {
                    wire.EchoHits++;
                    DebugLog.Write(LogChannel.InferenceDebug,
                        "InferSpellAction.ExamineWireValue: wireValue=" + wireValue + " packet "
                        + waiting[waitingIndex].PacketIndex + " slot " + slot + " spell " + spellId
                        + " echoed by packet " + packet.PacketIndex, defaultLoglevel);
                    waiting.RemoveAt(waitingIndex);
                    break;
                }
            }
        }

        if (wire.Packets > 0)
        {
            DebugLog.Write(LogChannel.InferenceDebug,
                "InferSpellAction.ExamineWireValue: wireValue=" + wireValue + " " + wire.Packets
                + " packets, shape " + wire.ShapePass + ", spellbook " + wire.BookPass + "/" + wire.BookTested
                + ", echo " + wire.EchoHits + "/" + wire.EchoTrials + ", sequence " + wire.SequenceConfirmed
                + " confirmed, " + wire.SequenceViolations + " violations", defaultLoglevel);
        }
        return wire;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // SequenceLogLR
    //
    // Log likelihood ratio from the actions that follow memorize.  Each memorize followed by
    // ready earns SequenceSupportLogLR, a small amount, since a ready after a memorize is
    // expected but a few such pairs could appear by chance.  Each memorize followed by any
    // other action is charged log(SequenceLeakProbability), since the hypothesis allows that
    // only rarely.  A memorize with nothing after it contributes nothing.  The total is
    // clamped to +/- MaxAbsLogLR.
    //
    // confirmed:   Memorize actions followed by ready.
    // violations:  Memorize actions followed by an action other than ready.
    //
    // Returns:  Natural-log likelihood ratio from the sequence, clamped.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static double SequenceLogLR(int confirmed, int violations)
    {
        double logLR = (confirmed * SequenceSupportLogLR) + (violations * Math.Log(SequenceLeakProbability));

        if (logLR > MaxAbsLogLR)
        {
            logLR = MaxAbsLogLR;
        }
        if (logLR < -MaxAbsLogLR)
        {
            logLR = -MaxAbsLogLR;
        }

        DebugLog.Write(LogChannel.InferenceDebug,
            "InferSpellAction.SequenceLogLR: confirmed=" + confirmed + " violations=" + violations
            + " logLR=" + logLR.ToString("F3"), defaultLoglevel);
        return logLR;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ScoreCandidate
    //
    // Scores one wire value on five pieces of evidence and sums them.  Length is scored
    // against ExpectedLength, weakening with each byte a length lies from it.  The shape,
    // spellbook and echo tests are each scored once for the wire value: passing on every
    // packet tested is compared with how many other examined wire values do the same, and
    // each failing packet is charged the leak.  A test with no packets to test abstains.  The
    // sequence is scored from the actions that follow memorize.  The total is converted to a
    // posterior with prior odds of one over the number of examined wire values, and a
    // proposal with an itemized deciban ledger is built when the posterior reaches
    // ReportThreshold.
    //
    // candidate:      The candidate's facts.
    // allShape:       Examined wire values whose every packet passes the shape test.
    // allBook:        Examined wire values with packets tested against a spellbook, every one
    //                 of which passes.
    // allEcho:        Examined wire values with client-to-zone packets that pass the shape
    //                 test, every one of which is echoed.
    // examinedCount:  Number of examined wire values.
    // pooledSizes:    Message count per length across the capture.
    //
    // Returns:  The proposal, or null when the posterior is below threshold.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private InferenceProposal? ScoreCandidate(WireFacts candidate, int allShape, int allBook, int allEcho,
        int examinedCount, Dictionary<int, int> pooledSizes)
    {
        int others = examinedCount - 1;

        double lengthLogLR = EvidenceScoring.SizeRangeLogLR(candidate.Lengths, ExpectedLength,
            ExpectedLength, pooledSizes, LengthLeakProbability, LengthDistancePenalty, MaxAbsLogLR);

        int othersShape = allShape - (candidate.ShapePass == candidate.Packets ? 1 : 0);
        double shapeLogLR = EvidenceScoring.PayloadPredicateLogLR(candidate.ShapePass, candidate.Packets,
            othersShape, others, LeakProbability, MaxAbsLogLR);

        bool candidateAllBook = candidate.BookTested > 0 && candidate.BookPass == candidate.BookTested;
        int othersBook = allBook - (candidateAllBook ? 1 : 0);
        double bookLogLR = EvidenceScoring.PayloadPredicateLogLR(candidate.BookPass, candidate.BookTested,
            othersBook, others, LeakProbability, MaxAbsLogLR);

        bool candidateAllEcho = candidate.EchoTrials > 0 && candidate.EchoHits == candidate.EchoTrials;
        int othersEcho = allEcho - (candidateAllEcho ? 1 : 0);
        double echoLogLR = EvidenceScoring.PayloadPredicateLogLR(candidate.EchoHits, candidate.EchoTrials,
            othersEcho, others, EchoLeakProbability, MaxAbsLogLR);

        double sequenceLogLR = SequenceLogLR(candidate.SequenceConfirmed, candidate.SequenceViolations);

        double totalLogLR = lengthLogLR + shapeLogLR + bookLogLR + echoLogLR + sequenceLogLR;
        double posterior = EvidenceScoring.CombinePosterior(totalLogLR, 1.0 / examinedCount);

        string ledger = candidate.Packets + " packets, shape " + candidate.ShapePass
            + ", spellbook " + candidate.BookPass + "/" + candidate.BookTested
            + ", echo " + candidate.EchoHits + "/" + candidate.EchoTrials
            + ", sequence " + candidate.SequenceConfirmed + " confirmed, " + candidate.SequenceViolations
            + " violations | "
            + "length " + EvidenceScoring.ToDecibans(lengthLogLR).ToString("F1") + " db, "
            + "shape " + EvidenceScoring.ToDecibans(shapeLogLR).ToString("F1") + " db, "
            + "spellbook " + EvidenceScoring.ToDecibans(bookLogLR).ToString("F1") + " db, "
            + "echo " + EvidenceScoring.ToDecibans(echoLogLR).ToString("F1") + " db, "
            + "sequence " + EvidenceScoring.ToDecibans(sequenceLogLR).ToString("F1") + " db | "
            + "total " + EvidenceScoring.ToDecibans(totalLogLR).ToString("F1") + " db, "
            + "prior 1/" + examinedCount + ", posterior " + posterior.ToString("F3");

        DebugLog.Write(LogChannel.InferenceDebug,
            "InferSpellAction.ScoreCandidate: wireValue=" + candidate.WireValue + " " + ledger, defaultLoglevel);

        if (posterior < ReportThreshold)
        {
            return null;
        }

        return InferenceProposal.ForOpcode(OpcodeNameConstant,
            new PatchOpcode(GlassContext.CurrentPatchLevel, candidate.WireValue), posterior, ledger);
    }
}
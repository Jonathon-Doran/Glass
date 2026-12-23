using Glass.Agents.Loadout;
using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.World;

namespace Glass.Agents.Roles;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// RoleEstimator
//
// Estimates the roles of characters from their classes and measured values, and stores its findings in a plan.
// Holds no state.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public static class RoleEstimator
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    // Shown in place of a value that is not known.
    private const string NotKnownText = "None";

    // Short texts used in the reason for a role decision.
    private const string ValuesNotKnownText = "Values not known";
    private const string ClassOrderText = "Class order";
    private const string LevelOrderText = "Level";
    private const string NameOrderText = "Name order";
    private const string OnlyCandidateText = "Only candidate";

    private const string HybridClassText = "Hybrid class";
    private const string PrimaryHealerText = "Primary healer";
    private const string SparePriestText = "Priest, not primary";
    private const string PriestsPresentText = "Priests present";
    private const string HoldsTankRoleText = "Holds tank role";
    private const string ClassRoleText = "By class";

    // Labels of the values in the reason for a role decision.
    private const string MitigationLabel = "Mit";
    private const string HitPointsLabel = "HP";
    private const string HealRateLabel = "HP/s";
    private const string ManaLabel = "mana";

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetTankRank
    //
    // Ranks a class as a tank: Warrior 0, Shadowknight 1, Paladin 2.  A lower rank is the better tank.  Every other
    // class has no tank rank.
    //
    // eqClass:  The class to rank.
    // rank:     Receives the tank rank, or 0 when the class has none.
    //
    // Returns true if the class is a tank class, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static bool TryGetTankRank(EQClass eqClass, out uint rank)
    {
        switch (eqClass)
        {
            case EQClass.Warrior:
                rank = 0;
                return true;

            case EQClass.Shadowknight:
                rank = 1;
                return true;

            case EQClass.Paladin:
                rank = 2;
                return true;

            default:
                rank = 0;
                DebugLog.Write(LogChannel.General, "RoleEstimator.TryGetTankRank: " + eqClass
                    + " is not a tank class.", defaultLoglevel);
                return false;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetHealerRank
    //
    // Ranks a class as a healer.  The priests are Cleric 0, Shaman 1, Druid 2.  The hybrids are Paladin 3, Beastlord 4,
    // Ranger 5.  A lower rank is the better healer.  Every other class has no healer rank.
    //
    // eqClass:  The class to rank.
    // rank:     Receives the healer rank, or 0 when the class has none.
    // priest:   Receives true when the class is a priest, false when it is a hybrid or has no healer rank.
    //
    // Returns true if the class has a healer rank, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static bool TryGetHealerRank(EQClass eqClass, out uint rank, out bool priest)
    {
        switch (eqClass)
        {
            case EQClass.Cleric:
                rank = 0;
                priest = true;
                return true;

            case EQClass.Shaman:
                rank = 1;
                priest = true;
                return true;

            case EQClass.Druid:
                rank = 2;
                priest = true;
                return true;

            case EQClass.Paladin:
                rank = 3;
                priest = false;
                return true;

            case EQClass.Beastlord:
                rank = 4;
                priest = false;
                return true;

            case EQClass.Ranger:
                rank = 5;
                priest = false;
                return true;

            default:
                rank = 0;
                priest = false;
                DebugLog.Write(LogChannel.General, "RoleEstimator.TryGetHealerRank: " + eqClass
                    + " has no healer rank.", defaultLoglevel);
                return false;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // CompareByValues
    //
    // Compares two characters by a pair of values each, where higher is better for both values.  One is better when
    // neither of its values is lower than the other's and at least one is higher.  The values do not decide when they
    // are equal, or when each character has one higher value.
    //
    // firstPrimary:     The first character's primary value.
    // firstSecondary:   The first character's secondary value.
    // secondPrimary:    The second character's primary value.
    // secondSecondary:  The second character's secondary value.
    // disagree:         Receives true when each character has one higher value.
    //
    // Returns 1 when the first is better, -1 when the second is better, and 0 when the values do not decide.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static int CompareByValues(double firstPrimary, double firstSecondary, double secondPrimary,
        double secondSecondary, out bool disagree)
    {
        bool primaryHigher = firstPrimary > secondPrimary;
        bool primaryLower = firstPrimary < secondPrimary;
        bool secondaryHigher = firstSecondary > secondSecondary;
        bool secondaryLower = firstSecondary < secondSecondary;

        disagree = (primaryHigher && secondaryLower) || (primaryLower && secondaryHigher);

        int result = 0;
        if ((primaryHigher || secondaryHigher) && !primaryLower && !secondaryLower)
        {
            result = 1;
        }
        else if ((primaryLower || secondaryLower) && !primaryHigher && !secondaryHigher)
        {
            result = -1;
        }

        DebugLog.Write(LogChannel.General, "RoleEstimator.CompareByValues: first (" + firstPrimary.ToString("F1") + ", "
            + firstSecondary.ToString("F1") + ") against second (" + secondPrimary.ToString("F1") + ", "
            + secondSecondary.ToString("F1") + "): result " + result + ", disagree " + disagree + ".", defaultLoglevel);
        return result;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // DescribeValues
    //
    // Builds the short text that sets two characters' values side by side, with the first character's value on the
    // left of each sign, for example "AC 1450>1300, HP 5200<5600".  Values are shown as whole numbers.
    //
    // primaryLabel:     The label of the primary value.
    // firstPrimary:     The first character's primary value.
    // secondPrimary:    The second character's primary value.
    // secondaryLabel:   The label of the secondary value.
    // firstSecondary:   The first character's secondary value.
    // secondSecondary:  The second character's secondary value.
    //
    // Returns the text.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static string DescribeValues(string primaryLabel, double firstPrimary, double secondPrimary,
        string secondaryLabel, double firstSecondary, double secondSecondary)
    {
        string primarySign = "=";
        if (firstPrimary > secondPrimary)
        {
            primarySign = ">";
        }
        else if (firstPrimary < secondPrimary)
        {
            primarySign = "<";
        }

        string secondarySign = "=";
        if (firstSecondary > secondSecondary)
        {
            secondarySign = ">";
        }
        else if (firstSecondary < secondSecondary)
        {
            secondarySign = "<";
        }

        string text = primaryLabel + " " + firstPrimary.ToString("F0") + primarySign + secondPrimary.ToString("F0")
            + ", " + secondaryLabel + " " + firstSecondary.ToString("F0") + secondarySign
            + secondSecondary.ToString("F0");

        DebugLog.Write(LogChannel.General, "RoleEstimator.DescribeValues: '" + text + "'.", defaultLoglevel);
        return text;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // DescribeNeighbor
    //
    // Builds one line that says how a character compares with a neighbor in the order: "Split with" when their values
    // disagree, otherwise "Beats" or "Behind", then the neighbor's name and the basis of the comparison.
    //
    // neighborName:    The name of the neighbor.
    // better:          True when the character is placed ahead of the neighbor.
    // valuesDisagree:  True when each of the two has one higher value.
    // basis:           The basis of the comparison, as short text.
    //
    // Returns the line.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static string DescribeNeighbor(string neighborName, bool better, bool valuesDisagree, string basis)
    {
        string lead = "Behind ";
        if (valuesDisagree)
        {
            lead = "Split with ";
        }
        else if (better)
        {
            lead = "Beats ";
        }

        string line = lead + neighborName + ": " + basis;

        DebugLog.Write(LogChannel.General, "RoleEstimator.DescribeNeighbor: '" + line + "'.", defaultLoglevel);
        return line;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // StoreCandidate
    //
    // Stores the finding for one character that is a candidate for one role.
    //
    // plan:            The plan that receives the finding.
    // character:       The character the finding is for.
    // role:            The role the character is a candidate for.
    // primaryValue:    The first value the candidate is judged by; higher is better.
    // secondaryValue:  The second value the candidate is judged by; higher is better.
    // valueText:       The two values as display text, with their units.
    // reason:          Why the character is or is not proposed for the role, as display text.
    // proposed:        True when the character is proposed for the role.
    // openChoice:      True when the values do not settle between this character and the next one in the order.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static void StoreCandidate(RolePlan plan, Character character, CharacterRole role, double primaryValue,
        double secondaryValue, string valueText, string reason, bool proposed, bool openChoice)
    {
        RoleEntry entry = new RoleEntry(role);
        entry.IsCandidate = true;
        entry.PrimaryValue = primaryValue;
        entry.SecondaryValue = secondaryValue;
        entry.ValueText = valueText;
        entry.Reason = reason;
        entry.IsProposed = proposed;
        entry.IsOpenChoice = openChoice;
        plan.StoreFinding(character.EntityId, entry);

        DebugLog.Write(LogChannel.General, "RoleEstimator.StoreCandidate: '" + character.Name + "' as "
            + role.ToDisplayString() + " (" + valueText + "): proposed " + proposed + ", open choice " + openChoice
            + ", reason '" + reason + "'.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // IsBetterTank
    //
    // Decides whether one tank candidate is a better tank than another.  The candidate is better when neither its
    // mitigation nor its max HP is lower than the other's and at least one is higher.  When the values do not decide,
    // because each character has one higher value, the values are equal, or a value is not known, the better tank
    // rank wins, then the higher level, then the name in ordinal order.
    //
    // candidate:       The character being judged.  Must be of a tank class.
    // other:           The character it is judged against.  Must be of a tank class.
    // valuesDisagree:  Receives true when one character has the higher mitigation and the other the higher max HP.
    // basis:           Receives what the decision rests on, as short text with the candidate's values on the left.
    //
    // Returns true if the candidate is the better tank, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static bool IsBetterTank(Character candidate, Character other, out bool valuesDisagree, out string basis)
    {
        valuesDisagree = false;

        uint candidateMitigation = candidate.Mitigation ?? 0;
        uint otherMitigation = other.Mitigation ?? 0;
        bool valuesKnown = candidate.Mitigation.HasValue && other.Mitigation.HasValue
            && candidate.MaxHP != 0 && other.MaxHP != 0;

        string valuesText = ValuesNotKnownText;
        if (valuesKnown)
        {
            valuesText = DescribeValues(MitigationLabel, candidateMitigation, otherMitigation, HitPointsLabel,
                candidate.MaxHP, other.MaxHP);

            int result = CompareByValues(candidateMitigation, candidate.MaxHP, otherMitigation, other.MaxHP,
                out valuesDisagree);
            if (result != 0)
            {
                basis = valuesText;
                DebugLog.Write(LogChannel.General, "RoleEstimator.IsBetterTank: by values, '" + candidate.Name
                    + "' better than '" + other.Name + "' is " + (result > 0) + " (" + basis + ").", defaultLoglevel);
                return result > 0;
            }
        }

        TryGetTankRank(candidate.Class, out uint candidateRank);
        TryGetTankRank(other.Class, out uint otherRank);
        uint candidateLevel = candidate.Level ?? 0;
        uint otherLevel = other.Level ?? 0;

        bool better;
        string orderText;
        if (candidateRank != otherRank)
        {
            better = candidateRank < otherRank;
            orderText = ClassOrderText;
        }
        else if (candidateLevel != otherLevel)
        {
            better = candidateLevel > otherLevel;
            orderText = LevelOrderText;
        }
        else
        {
            better = string.CompareOrdinal(candidate.Name, other.Name) < 0;
            orderText = NameOrderText;
        }

        basis = valuesText + ". " + orderText;

        DebugLog.Write(LogChannel.General, "RoleEstimator.IsBetterTank: values do not decide between '"
            + candidate.Name + "' and '" + other.Name + "' (values known " + valuesKnown + ", disagree "
            + valuesDisagree + "); '" + candidate.Name + "' better is " + better + " (" + basis + ").",
            defaultLoglevel);
        return better;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OrderTanks
    //
    // Puts tank candidates in order from the best tank down.  The list given is not changed.
    //
    // candidates:  The candidates to order.  Each must be of a tank class.
    //
    // Returns a new list holding the candidates in order, best first.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static List<Character> OrderTanks(List<Character> candidates)
    {
        List<Character> remaining = new List<Character>(candidates);
        List<Character> ordered = new List<Character>();

        while (remaining.Count > 0)
        {
            Character best = remaining[0];
            foreach (Character candidate in remaining)
            {
                if (!ReferenceEquals(candidate, best)
                    && IsBetterTank(candidate, best, out bool disagree, out string basis))
                {
                    best = candidate;
                }
            }

            ordered.Add(best);
            remaining.Remove(best);
        }

        DebugLog.Write(LogChannel.General, "RoleEstimator.OrderTanks: " + ordered.Count + " candidate(s) ordered.",
            defaultLoglevel);
        return ordered;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // DescribeTankPlace
    //
    // Builds the reason for one tank's place in the order: One line for how it compares with the tank above it, and
    // one line for the tank below it.  A tank with no neighbor gets the only candidate text.
    //
    // ordered:     The tank candidates in order, best first.
    // position:    The position of the tank in the order, from 0.
    // splitAbove:  Receives true when the tank's values disagree with those of the tank above it.
    // splitBelow:  Receives true when the tank's values disagree with those of the tank below it.
    //
    // Returns the reason, one line per comparison.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static string DescribeTankPlace(List<Character> ordered, uint position, out bool splitAbove,
        out bool splitBelow)
    {
        splitAbove = false;
        splitBelow = false;

        Character tank = ordered[(int)position];
        List<string> lines = new List<string>();

        if (position > 0)
        {
            Character above = ordered[(int)position - 1];
            bool better = IsBetterTank(tank, above, out splitAbove, out string basis);
            lines.Add(DescribeNeighbor(above.Name, better, splitAbove, basis));
        }

        if (position + 1 < (uint)ordered.Count)
        {
            Character below = ordered[(int)position + 1];
            bool better = IsBetterTank(tank, below, out splitBelow, out string basis);
            lines.Add(DescribeNeighbor(below.Name, better, splitBelow, basis));
        }

        if (lines.Count == 0)
        {
            lines.Add(OnlyCandidateText);
        }

        string reason = string.Join(Environment.NewLine, lines);

        DebugLog.Write(LogChannel.General, "RoleEstimator.DescribeTankPlace: '" + tank.Name + "' at position "
            + position + ": " + lines.Count + " line(s).", defaultLoglevel);
        return reason;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // AssessTanks
    //
    // Stores the Main tank and Off tank findings for a set of characters in a plan.  Characters of a tank class are
    // candidates for both roles and are put in order from the best tank down.  The best is proposed as main tank and
    // the second as off tank.  A cell is marked an open choice when the proposed character and the next one in the
    // order have values that disagree.  Each finding carries the reason: How the character compares with the one above
    // it and the one below it in the order.  Characters of other classes get no finding.
    //
    // characters:  The characters to assess.
    // plan:        The plan that receives the findings.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static void AssessTanks(IReadOnlyList<Character> characters, RolePlan plan)
    {
        List<Character> candidates = new List<Character>();
        foreach (Character character in characters)
        {
            if (TryGetTankRank(character.Class, out uint rank))
            {
                candidates.Add(character);
            }
        }

        if (candidates.Count == 0)
        {
            DebugLog.Write(LogChannel.General, "RoleEstimator.AssessTanks: no tank class among " + characters.Count
                + " character(s); no finding stored.", defaultLoglevel);
            return;
        }

        List<Character> ordered = OrderTanks(candidates);
        uint count = (uint)ordered.Count;

        DebugLog.Write(LogChannel.General, "RoleEstimator.AssessTanks: " + count + " tank candidate(s).",
            defaultLoglevel);

        for (uint position = 0; position < count; position++)
        {
            Character tank = ordered[(int)position];
            string reason = DescribeTankPlace(ordered, position, out bool splitAbove, out bool splitBelow);

            string mitigationText = NotKnownText;
            if (tank.Mitigation.HasValue)
            {
                mitigationText = tank.Mitigation.Value.ToString();
            }

            string hpText = NotKnownText;
            if (tank.MaxHP != 0)
            {
                hpText = tank.MaxHP.ToString();
            }

            string valueText = MitigationLabel + " " + mitigationText + ", " + HitPointsLabel + " " + hpText;

            bool mainTankOpen = (position == 0 && splitBelow) || (position == 1 && splitAbove);
            bool offTankOpen = (position == 1 && splitBelow) || (position == 2 && splitAbove);

            StoreCandidate(plan, tank, CharacterRole.MainTank, tank.Mitigation ?? 0, tank.MaxHP, valueText, reason,
                position == 0, mainTankOpen);
            StoreCandidate(plan, tank, CharacterRole.OffTank, tank.Mitigation ?? 0, tank.MaxHP, valueText, reason,
                position == 1, offTankOpen);

            DebugLog.Write(LogChannel.General, "RoleEstimator.AssessTanks: '" + tank.Name + "' is tank " + position
                + " in the order (" + valueText + ").", defaultLoglevel);
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SelectTank
    //
    // Picks the tank among a set of characters: the best tank rank, then the higher level, then the name in ordinal
    // order.  A character with no known level is taken as level 0.  Characters of classes with no tank rank are not
    // considered.
    //
    // candidates:  The characters to choose from.
    //
    // Returns the tank, or null when no candidate is of a tank class.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static Character? SelectTank(IReadOnlyList<Character> candidates)
    {
        Character? chosen = null;
        uint chosenRank = 0;
        uint chosenLevel = 0;

        foreach (Character candidate in candidates)
        {
            if (!TryGetTankRank(candidate.Class, out uint rank))
            {
                continue;
            }

            uint level = candidate.Level ?? 0;
            bool better;
            if (chosen == null)
            {
                better = true;
            }
            else if (rank != chosenRank)
            {
                better = rank < chosenRank;
            }
            else if (level != chosenLevel)
            {
                better = level > chosenLevel;
            }
            else
            {
                better = string.CompareOrdinal(candidate.Name, chosen.Name) < 0;
            }

            if (better)
            {
                chosen = candidate;
                chosenRank = rank;
                chosenLevel = level;
            }
        }

        if (chosen == null)
        {
            DebugLog.Write(LogChannel.General, "RoleEstimator.SelectTank: no tank among " + candidates.Count
                + " character(s).", defaultLoglevel);
            return null;
        }

        DebugLog.Write(LogChannel.General, "RoleEstimator.SelectTank: '" + chosen.Name + "' (" + chosen.Class
            + ", level " + chosenLevel + ") is the tank among " + candidates.Count + " character(s).", defaultLoglevel);
        return chosen;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // IsBetterHealer
    //
    // Decides whether one healer candidate is a better healer than another, by heal rate and max mana together.  The
    // heal rate is the fast rate or the direct rate, as asked.  When the values do not decide, or a value is not
    // known, the better healer rank wins, then the higher level, then the name in ordinal order.
    //
    // candidate:       The candidate being judged.
    // other:           The candidate it is judged against.
    // fastHeals:       True to judge by the fast rate, false to judge by the direct rate.
    // valuesDisagree:  Receives true when one candidate has the higher heal rate and the other the higher max mana.
    // basis:           Receives what the decision rests on, as short text with the candidate's values on the left.
    //
    // Returns true if the candidate is the better healer, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static bool IsBetterHealer(HealerCandidate candidate, HealerCandidate other, bool fastHeals,
        out bool valuesDisagree, out string basis)
    {
        valuesDisagree = false;

        double candidateRate = fastHeals ? candidate.FastRate : candidate.DirectRate;
        double otherRate = fastHeals ? other.FastRate : other.DirectRate;
        bool valuesKnown = candidate.RatesKnown && other.RatesKnown
            && candidate.Character.MaxMana.HasValue && other.Character.MaxMana.HasValue;

        string valuesText = ValuesNotKnownText;
        if (valuesKnown)
        {
            double candidateMana = candidate.Character.MaxMana ?? 0;
            double otherMana = other.Character.MaxMana ?? 0;

            valuesText = DescribeValues(HealRateLabel, candidateRate, otherRate, ManaLabel, candidateMana, otherMana);

            int result = CompareByValues(candidateRate, candidateMana, otherRate, otherMana, out valuesDisagree);
            if (result != 0)
            {
                basis = valuesText;
                DebugLog.Write(LogChannel.General, "RoleEstimator.IsBetterHealer: by values, '"
                    + candidate.Character.Name + "' better than '" + other.Character.Name + "' is " + (result > 0)
                    + " (" + basis + ", fast heals " + fastHeals + ").", defaultLoglevel);
                return result > 0;
            }
        }

        uint candidateLevel = candidate.Character.Level ?? 0;
        uint otherLevel = other.Character.Level ?? 0;

        bool better;
        string orderText;
        if (candidate.Rank != other.Rank)
        {
            better = candidate.Rank < other.Rank;
            orderText = ClassOrderText;
        }
        else if (candidateLevel != otherLevel)
        {
            better = candidateLevel > otherLevel;
            orderText = LevelOrderText;
        }
        else
        {
            better = string.CompareOrdinal(candidate.Character.Name, other.Character.Name) < 0;
            orderText = NameOrderText;
        }

        basis = valuesText + ". " + orderText;

        DebugLog.Write(LogChannel.General, "RoleEstimator.IsBetterHealer: values do not decide between '"
            + candidate.Character.Name + "' and '" + other.Character.Name + "' (values known " + valuesKnown
            + ", disagree " + valuesDisagree + ", fast heals " + fastHeals + "); '" + candidate.Character.Name
            + "' better is " + better + " (" + basis + ").", defaultLoglevel);
        return better;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OrderHealers
    //
    // Puts healer candidates in order from the best healer down.  The list given is not changed.
    //
    // candidates:  The candidates to order.
    // fastHeals:   True to judge by the fast rate, false to judge by the direct rate.
    //
    // Returns a new list holding the candidates in order, best first.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static List<HealerCandidate> OrderHealers(List<HealerCandidate> candidates, bool fastHeals)
    {
        List<HealerCandidate> remaining = new List<HealerCandidate>(candidates);
        List<HealerCandidate> ordered = new List<HealerCandidate>();

        while (remaining.Count > 0)
        {
            HealerCandidate best = remaining[0];
            foreach (HealerCandidate candidate in remaining)
            {
                if (!ReferenceEquals(candidate, best)
                    && IsBetterHealer(candidate, best, fastHeals, out bool disagree, out string basis))
                {
                    best = candidate;
                }
            }

            ordered.Add(best);
            remaining.Remove(best);
        }

        DebugLog.Write(LogChannel.General, "RoleEstimator.OrderHealers: " + ordered.Count
            + " candidate(s) ordered, fast heals " + fastHeals + ".", defaultLoglevel);
        return ordered;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // DescribeHealerPlace
    //
    // Builds the reason for one healer's place in the order: One line for how it compares with the healer above it,
    // and one line for the healer below it.  A healer with no neighbor gets the only candidate text.
    //
    // ordered:     The healer candidates in order, best first.
    // position:    The position of the healer in the order, from 0.
    // fastHeals:   True when the order is by the fast rate, false when it is by the direct rate.
    // splitAbove:  Receives true when the healer's values disagree with those of the healer above it.
    // splitBelow:  Receives true when the healer's values disagree with those of the healer below it.
    //
    // Returns the reason, one line per comparison.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static string DescribeHealerPlace(List<HealerCandidate> ordered, uint position, bool fastHeals,
        out bool splitAbove, out bool splitBelow)
    {
        splitAbove = false;
        splitBelow = false;

        HealerCandidate healer = ordered[(int)position];
        List<string> lines = new List<string>();

        if (position > 0)
        {
            HealerCandidate above = ordered[(int)position - 1];
            bool better = IsBetterHealer(healer, above, fastHeals, out splitAbove, out string basis);
            lines.Add(DescribeNeighbor(above.Character.Name, better, splitAbove, basis));
        }

        if (position + 1 < (uint)ordered.Count)
        {
            HealerCandidate below = ordered[(int)position + 1];
            bool better = IsBetterHealer(healer, below, fastHeals, out splitBelow, out string basis);
            lines.Add(DescribeNeighbor(below.Character.Name, better, splitBelow, basis));
        }

        if (lines.Count == 0)
        {
            lines.Add(OnlyCandidateText);
        }

        string reason = string.Join(Environment.NewLine, lines);

        DebugLog.Write(LogChannel.General, "RoleEstimator.DescribeHealerPlace: '" + healer.Character.Name
            + "' at position " + position + ", fast heals " + fastHeals + ": " + lines.Count + " line(s).",
            defaultLoglevel);
        return reason;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // StoreHealerCells
    //
    // Stores the Primary healing and Patch healing findings for one healer candidate.  The Primary healing finding
    // carries the direct heal rate and max mana, and the Patch healing finding the fast heal rate and max mana.
    //
    // plan:             The plan that receives the findings.
    // healer:           The candidate the findings are for.
    // primaryReason:    Why the candidate is or is not proposed for Primary healing.
    // primaryProposed:  True when the candidate is proposed for Primary healing.
    // primaryOpen:      True when the Primary healing cell is an open choice.
    // patchReason:      Why the candidate is or is not proposed for Patch healing.
    // patchProposed:    True when the candidate is proposed for Patch healing.
    // patchOpen:        True when the Patch healing cell is an open choice.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static void StoreHealerCells(RolePlan plan, HealerCandidate healer, string primaryReason,
        bool primaryProposed, bool primaryOpen, string patchReason, bool patchProposed, bool patchOpen)
    {
        double mana = healer.Character.MaxMana ?? 0;

        string manaText = NotKnownText;
        if (healer.Character.MaxMana.HasValue)
        {
            manaText = healer.Character.MaxMana.Value.ToString();
        }

        string directText = NotKnownText;
        string fastText = NotKnownText;
        if (healer.RatesKnown)
        {
            directText = healer.DirectRate.ToString("F0");
            fastText = healer.FastRate.ToString("F0");
        }

        StoreCandidate(plan, healer.Character, CharacterRole.PrimaryHealing, healer.DirectRate, mana,
            HealRateLabel + " " + directText + ", " + ManaLabel + " " + manaText, primaryReason, primaryProposed,
            primaryOpen);
        StoreCandidate(plan, healer.Character, CharacterRole.PatchHealing, healer.FastRate, mana,
            HealRateLabel + " " + fastText + ", " + ManaLabel + " " + manaText, patchReason, patchProposed,
            patchOpen);

        DebugLog.Write(LogChannel.General, "RoleEstimator.StoreHealerCells: '" + healer.Character.Name
            + "': primary proposed " + primaryProposed + ", patch proposed " + patchProposed + ".", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // AssessHealers
    //
    // Stores the Primary healing and Patch healing findings for a set of characters in a plan.  Characters of a class
    // with a healer rank are candidates for both roles.  The priests are put in order by direct heal rate and max mana,
    // and one priest per tank is proposed for Primary healing, or one priest when there is no tank.  Every other priest
    // is proposed for Patch healing.  A hybrid is proposed for neither role, except that with no priest at all the
    // best hybrid by fast heal rate and max mana that holds no tank role is proposed for Patch healing.  A cell is
    // marked an open choice when the last proposed character and the next one in the order have values that disagree.
    // Each finding carries its reason.  Characters of other classes get no finding.
    //
    // characters:  The characters to assess.
    // plan:        The plan that receives the findings.
    // tanks:       The characters that hold a tank role.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static void AssessHealers(IReadOnlyList<Character> characters, RolePlan plan, HashSet<EntityId> tanks)
    {
        List<HealerCandidate> priests = new List<HealerCandidate>();
        List<HealerCandidate> hybrids = new List<HealerCandidate>();

        foreach (Character character in characters)
        {
            if (!TryGetHealerRank(character.Class, out uint rank, out bool priest))
            {
                continue;
            }

            bool ratesKnown = LoadoutAdvisor.TryGetHealRates(character, out double directRate, out double fastRate);
            HealerCandidate candidate = new HealerCandidate(character, rank, priest, ratesKnown, directRate, fastRate);
            if (priest)
            {
                priests.Add(candidate);
            }
            else
            {
                hybrids.Add(candidate);
            }
        }

        if (priests.Count == 0 && hybrids.Count == 0)
        {
            DebugLog.Write(LogChannel.General, "RoleEstimator.AssessHealers: no class with a healer rank among "
                + characters.Count + " character(s); no finding stored.", defaultLoglevel);
            return;
        }

        uint primaryCount = 1;
        if (tanks.Count > 0)
        {
            primaryCount = (uint)tanks.Count;
        }

        DebugLog.Write(LogChannel.General, "RoleEstimator.AssessHealers: " + priests.Count + " priest(s), "
            + hybrids.Count + " hybrid(s), " + tanks.Count + " tank(s), up to " + primaryCount
            + " proposed for Primary healing.", defaultLoglevel);

        List<HealerCandidate> orderedPriests = OrderHealers(priests, false);
        uint priestCount = (uint)orderedPriests.Count;

        for (uint position = 0; position < priestCount; position++)
        {
            HealerCandidate healer = orderedPriests[(int)position];
            string primaryReason = DescribeHealerPlace(orderedPriests, position, false, out bool splitAbove,
                out bool splitBelow);

            bool primary = position < primaryCount;
            bool primaryOpen = (position + 1 == primaryCount && splitBelow) || (position == primaryCount && splitAbove);

            string patchReason = SparePriestText;
            if (primary)
            {
                patchReason = PrimaryHealerText;
            }

            StoreHealerCells(plan, healer, primaryReason, primary, primaryOpen, patchReason, !primary, false);
        }

        List<HealerCandidate> eligibleHybrids = new List<HealerCandidate>();
        if (priestCount == 0)
        {
            foreach (HealerCandidate hybrid in hybrids)
            {
                if (!tanks.Contains(hybrid.Character.EntityId))
                {
                    eligibleHybrids.Add(hybrid);
                }
            }
        }

        List<HealerCandidate> orderedHybrids = OrderHealers(eligibleHybrids, true);
        uint hybridCount = (uint)orderedHybrids.Count;

        for (uint position = 0; position < hybridCount; position++)
        {
            HealerCandidate healer = orderedHybrids[(int)position];
            string patchReason = DescribeHealerPlace(orderedHybrids, position, true, out bool splitAbove,
                out bool splitBelow);

            bool patchOpen = (position == 0 && splitBelow) || (position == 1 && splitAbove);

            StoreHealerCells(plan, healer, HybridClassText, false, false, patchReason, position == 0, patchOpen);
        }

        foreach (HealerCandidate healer in hybrids)
        {
            if (orderedHybrids.Contains(healer))
            {
                continue;
            }

            string patchReason = PriestsPresentText;
            if (priestCount == 0)
            {
                patchReason = HoldsTankRoleText;
            }

            StoreHealerCells(plan, healer, HybridClassText, false, false, patchReason, false, false);
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SelectHealer
    //
    // Chooses a healer for a ward from a list of capable healers.  Only healers in the ward's zone are considered; the
    // zone stands in for healing range, which is not yet calculated.  Among those, the healer with the best healer rank
    // is chosen, and among equal ranks, the one with the fewest wards already assigned.
    //
    // candidates:  The capable healers to choose from.
    // zone:        The zone the ward is in.
    // wardCounts:  The number of wards already assigned to each healer; a healer not present has none.
    //
    // Returns the chosen healer, or null when no candidate is in the zone.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static Character? SelectHealer(List<Character> candidates, ZoneId zone,
        Dictionary<EntityId, uint> wardCounts)
    {
        Character? chosen = null;
        uint chosenRank = 0;
        uint chosenCount = 0;

        foreach (Character candidate in candidates)
        {
            if (candidate.ZoneId != zone)
            {
                continue;
            }

            if (!RoleEstimator.TryGetHealerRank(candidate.Class, out uint rank, out bool priest))
            {
                DebugLog.Write(LogChannel.Healing, "HealingCoordinator.SelectHealer: '" + candidate.Name
                    + "' has no healer rank; skipped.", LogLevel.Warn);
                continue;
            }

            uint count = 0;
            wardCounts.TryGetValue(candidate.EntityId, out count);

            bool better;
            if (chosen == null)
            {
                better = true;
            }
            else if (rank != chosenRank)
            {
                better = rank < chosenRank;
            }
            else
            {
                better = count < chosenCount;
            }

            if (better)
            {
                chosen = candidate;
                chosenRank = rank;
                chosenCount = count;
            }
        }

        if (chosen == null)
        {
            DebugLog.Write(LogChannel.Healing, "HealingCoordinator.SelectHealer: no candidate in zone " + zone + ".",
                defaultLoglevel);
            return null;
        }

        DebugLog.Write(LogChannel.Healing, "HealingCoordinator.SelectHealer: '" + chosen.Name + "' chosen in zone "
            + zone + " with healer rank " + chosenRank + " and " + chosenCount + " ward(s) already assigned.",
            defaultLoglevel);
        return chosen;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // AssessClassRoles
    //
    // Stores the Melee DPS, Caster DPS, and Crowd control findings for a set of characters in a plan.  The class alone
    // decides, and the candidates are not ranked.  Melee DPS: Rogue, Monk, Berserker, Ranger, Beastlord, Bard, Warrior,
    // Paladin, Shadowknight.  Caster DPS: Wizard, Magician, Necromancer, Druid, Shaman.  Crowd control: Enchanter,
    // Bard.  Every candidate is proposed, except that a character that holds a tank role is not proposed for Melee
    // DPS.  Characters of other classes get no finding.
    //
    // characters:  The characters to assess.
    // plan:        The plan that receives the findings.
    // tanks:       The characters that hold a tank role.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static void AssessClassRoles(IReadOnlyList<Character> characters, RolePlan plan, HashSet<EntityId> tanks)
    {
        foreach (Character character in characters)
        {
            bool melee = false;
            bool caster = false;
            bool crowdControl = false;

            switch (character.Class)
            {
                case EQClass.Rogue:
                case EQClass.Monk:
                case EQClass.Berserker:
                case EQClass.Ranger:
                case EQClass.Beastlord:
                case EQClass.Warrior:
                case EQClass.Paladin:
                case EQClass.Shadowknight:
                    melee = true;
                    break;

                case EQClass.Bard:
                    melee = true;
                    crowdControl = true;
                    break;

                case EQClass.Wizard:
                case EQClass.Magician:
                case EQClass.Necromancer:
                case EQClass.Druid:
                case EQClass.Shaman:
                    caster = true;
                    break;

                case EQClass.Enchanter:
                    crowdControl = true;
                    break;

                default:
                    DebugLog.Write(LogChannel.General, "RoleEstimator.AssessClassRoles: '" + character.Name + "' ("
                        + character.Class + ") has no Melee DPS, Caster DPS, or Crowd control finding.",
                        defaultLoglevel);
                    break;
            }

            double level = character.Level ?? 0;
            string levelText = character.Level.HasValue ? "Level " + character.Level.Value : NotKnownText;

            if (melee)
            {
                bool holdsTankRole = tanks.Contains(character.EntityId);
                string meleeReason = ClassRoleText;
                if (holdsTankRole)
                {
                    meleeReason = HoldsTankRoleText;
                }

                StoreCandidate(plan, character, CharacterRole.MeleeDps, level, 0.0, levelText, meleeReason,
                    !holdsTankRole, false);
            }

            if (caster)
            {
                StoreCandidate(plan, character, CharacterRole.CasterDps, level, 0.0, levelText, ClassRoleText, true,
                    false);
            }

            if (crowdControl)
            {
                StoreCandidate(plan, character, CharacterRole.CrowdControl, level, 0.0, levelText, ClassRoleText,
                    true, false);
            }
        }

        DebugLog.Write(LogChannel.General, "RoleEstimator.AssessClassRoles: " + characters.Count
            + " character(s) assessed, " + tanks.Count + " tank(s).", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // AssessRoles
    //
    // Assesses a set of characters for every role and stores the findings in a plan.  A character that Glass sends no
    // input to, or that is marked do not touch, is left out and gets no role.  Entries of characters that are left out
    // or are outside the set are discarded first.  The tank findings are stored and applied before the others, because
    // the healing and Melee DPS findings depend on which characters hold a tank role once the user's decisions are
    // counted.
    //
    // characters:  The characters to assess.
    // plan:        The plan that receives the findings.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void AssessRoles(IReadOnlyList<Character> characters, RolePlan plan)
    {
        List<Character> eligible = new List<Character>();
        HashSet<EntityId> present = new HashSet<EntityId>();

        foreach (Character character in characters)
        {
            if (!plan.IsManaged(character.EntityId) || plan.IsDoNotTouch(character.EntityId))
            {
                DebugLog.Write(LogChannel.General, "RoleEstimator.AssessRoles: '" + character.Name
                    + "' is sent no input or is marked do not touch; left out, no role.", defaultLoglevel);
                continue;
            }

            eligible.Add(character);
            present.Add(character.EntityId);
        }

        DebugLog.Write(LogChannel.General, "RoleEstimator.AssessRoles: assessing " + eligible.Count + " of "
            + characters.Count + " character(s).", defaultLoglevel);

        plan.RemoveAbsent(present);

        AssessTanks(eligible, plan);
        plan.ApplyFindings();

        HashSet<EntityId> tanks = new HashSet<EntityId>(plan.GetAssigned(CharacterRole.MainTank));
        tanks.UnionWith(plan.GetAssigned(CharacterRole.OffTank));

        DebugLog.Write(LogChannel.General, "RoleEstimator.AssessRoles: " + tanks.Count
            + " character(s) hold a tank role.", defaultLoglevel);

        AssessHealers(eligible, plan, tanks);
        AssessClassRoles(eligible, plan, tanks);
        plan.ApplyFindings();

        DebugLog.Write(LogChannel.General, "RoleEstimator.AssessRoles: assessment complete.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // AssessAllPlans
    //
    // Assesses a set of characters that may belong to different plans.  Every plan receives the findings for the
    // characters that belong to it.  A plan that none of the characters belongs to is assessed with no characters.
    //
    // characters:  The characters to assess.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void AssessAllPlans(IReadOnlyList<Character> characters)
    {
        List<RolePlan> plans = RolePlanDirectory.Instance.GetAllPlans();

        DebugLog.Write(LogChannel.General, "RoleEstimator.AssessAllPlans: " + characters.Count + " character(s), "
            + plans.Count + " plan(s).", defaultLoglevel);

        foreach (RolePlan plan in plans)
        {
            List<Character> members = new List<Character>();
            foreach (Character character in characters)
            {
                if (ReferenceEquals(RolePlanDirectory.Instance.GetCharacterPlan(character.EntityId), plan))
                {
                    members.Add(character);
                }
            }

            DebugLog.Write(LogChannel.General, "RoleEstimator.AssessAllPlans: plan with " + members.Count
                + " character(s).", defaultLoglevel);

            AssessRoles(members, plan);
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // HealerCandidate
    //
    // One character of a class with a healer rank, together with the values its healing is judged by.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private class HealerCandidate
    {
        public Character Character { get; }
        public uint Rank { get; }               // healer rank of the class; a lower rank is the better healer
        public bool Priest { get; }             // true for a priest, false for a hybrid
        public bool RatesKnown { get; }         // false when the spellbook could not be evaluated
        public double DirectRate { get; }       // highest HP per second among the single-target direct heals
        public double FastRate { get; }         // highest HP per second among the Fast heals

        //////////////////////////////////////////////////////////////////////////////////////////////////////////////////
        // HealerCandidate (constructor)
        //
        // character:   The character.
        // rank:        The healer rank of the character's class.
        // priest:      True when the class is a priest, false when it is a hybrid.
        // ratesKnown:  True when the spellbook could be evaluated.
        // directRate:  The highest HP per second among the single-target direct heals.
        // fastRate:    The highest HP per second among the Fast heals.
        //////////////////////////////////////////////////////////////////////////////////////////////////////////////////
        public HealerCandidate(Character character, uint rank, bool priest, bool ratesKnown, double directRate,
            double fastRate)
        {
            Character = character;
            Rank = rank;
            Priest = priest;
            RatesKnown = ratesKnown;
            DirectRate = directRate;
            FastRate = fastRate;
        }
    }
}
using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.World;

namespace Glass.Agents.Roles;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// RoleEstimator
//
// Estimates the roles of characters from their classes and levels.  Holds no state.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public static class RoleEstimator
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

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
    // Ranks a class as a healer: Cleric 0, Shaman 1, Druid 2.  A lower rank is the better healer.  Every other class
    // has no healer rank.
    //
    // eqClass:  The class to rank.
    // rank:     Receives the healer rank, or 0 when the class has none.
    //
    // Returns true if the class is a healer class, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static bool TryGetHealerRank(EQClass eqClass, out uint rank)
    {
        switch (eqClass)
        {
            case EQClass.Cleric:
                rank = 0;
                return true;

            case EQClass.Shaman:
                rank = 1;
                return true;

            case EQClass.Druid:
                rank = 2;
                return true;

            default:
                rank = 0;
                DebugLog.Write(LogChannel.General, "RoleEstimator.TryGetHealerRank: " + eqClass
                    + " is not a healer class.", defaultLoglevel);
                return false;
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

            if (!RoleEstimator.TryGetHealerRank(candidate.Class, out uint rank))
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
}
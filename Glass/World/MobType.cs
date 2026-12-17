using Glass.Core;
using System;

namespace Glass.World;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// MobType
//
// Record for one type of mob in one zone, identified by the zone and the spawn name with its trailing
// instance digits removed.  MobTypeId is the Glass-assigned identifier and is the MobTypes row id.  The
// ZoneEntry fields hold the values from the most recent ZoneEntry of this type, except the level range,
// which widens to cover every level seen.  The combat fields accumulate across every mob of this type: each
// measured quantity is a running summary of its observations, and the win and loss counts are totals.  All are
// zero until combat observations are recorded.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class MobType
{
    public MobId Id;
    public ZoneId ZoneId;
    public string BaseName = string.Empty;

    // From ZoneEntry.
    public uint Model;
    public uint Class;
    public uint BodyType;
    public float Size;
    public float WalkSpeed;
    public float RunSpeed;
    public ushort LevelMin;
    public ushort LevelMax;

    // Bookkeeping.
    public DateTime FirstSeen;
    public DateTime LastSeen;
    public uint Sightings;

    // Combat, accumulated.
    public RunningSummary HitSize = new RunningSummary("HP");                   // damage per hit on our characters
    public RunningSummary DamageRate = new RunningSummary("HP/s");              // damage taken by our characters, one observation per fight
    public RunningSummary FightTimeSeconds = new RunningSummary("s");           // fight time, one observation per win
    public RunningSummary MaxHp = new RunningSummary("HP");                     // max HP estimate, one observation per fight
    public uint SpellsCast;
    public RunningSummary ManaPool = new RunningSummary("mana");                // mana pool estimate, one observation per mob measured
    public uint Wins;                                                           // mobs of this type our characters killed
    public uint Losses;                                                         // our characters killed by this type
}
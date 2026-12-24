using Glass.World;

namespace Glass.Agents.Healing;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// WardSummary
//
// A copy of one ward's state at one moment, for display: its name, its HP, the HP it is losing per second, the number
// of attackers that damaged it recently, and its assigned healer.  It does not change after it is created.
//
// Ward:         The EntityId of the ward.
// Name:         The ward's name, or empty when the entity is not known.
// CurrentHp:    The ward's current HP.  May be negative.
// MaxHp:        The ward's maximum HP, or 0 when it is not known.
// NetLossRate:  The HP lost per second, after healing and regeneration.  Negative when the ward is gaining HP.
// Attackers:    The number of attackers whose last damage to the ward is recent.
// HealerName:   The name of the ward's assigned healer, or empty when it has none.
// DamageTaken:  The sum of every drop in HP seen for the ward since it became a ward.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public sealed record WardSummary(EntityId Ward, string Name, long CurrentHp, ulong MaxHp, double NetLossRate,
    uint Attackers, string HealerName, ulong DamageTaken);
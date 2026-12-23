using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Glass.Agents.Roles;


public class RoleEntry
{
    public CharacterRole Role { get; }
    public bool IsCandidate { get; set; }                       // true when the character's class and data allow the role
    public double PrimaryValue { get; set; }                    // first value candidates are ordered by; higher is better
    public double SecondaryValue { get; set; }                  // second value candidates are ordered by; higher is better
    public string ValueText { get; set; } = string.Empty;       // the values with their units, as the cell shows them
    public string Reason { get; set; } = string.Empty;          // why the character is or is not proposed for the role
    public bool IsOpenChoice { get; set; }                      // true when the two values order this candidate differently against another
    public bool IsProposed { get; set; }                        // true when the proposal gives the character this role
    public bool? Override { get; set; }                         // the user's decision: true assigned, false not assigned, null no decision
    public bool IsAssigned => Override ?? IsProposed;           // the override when there is one, otherwise the proposal

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RoleEntry (constructor)
    //
    // Creates the entry for one role with no candidacy, no proposal, and no override.
    //
    // role:  The role the entry is for.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public RoleEntry(CharacterRole role)
    {
        Role = role;
    }
}

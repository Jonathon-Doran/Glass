namespace Glass.Data.Models;

///////////////////////////////////////////////////////////////////////////////////////////////
// ACMitigation
//
// The inputs and intermediate values of one mitigation AC calculation for one character.
// The inputs are the level, the Defense skill, the three agility values, and the two worn
// item AC totals.  ItemPart, DefensePart, AgilityPart, ClassBonus, and RaceBonus are the
// amounts added together to make Total.  TableCap is the AC cap for the class and level, Cap
// is TableCap plus ShieldAC, and SoftCapMultiplier is applied to the part of Total above Cap
// to give Mitigation.
///////////////////////////////////////////////////////////////////////////////////////////////
public class ACMitigation
{
    public uint Level { get; set; }
    public uint DefenseSkill { get; set; }              // skill points
    public uint BaseAgility { get; set; }               // agility before worn bonuses
    public int WornAgility { get; set; }
    public int WornHeroicAgility { get; set; }
    public long Agility { get; set; }                   // base plus worn plus worn heroic
    public int ScaledItemAC { get; set; }               // worn AC after recommended level scaling
    public int UnscaledItemAC { get; set; }             // worn AC before recommended level scaling
    public long ItemPart { get; set; }                  // AC
    public long DefensePart { get; set; }               // AC
    public long AgilityPart { get; set; }               // AC
    public uint ClassBonus { get; set; }                // AC
    public uint RaceBonus { get; set; }                 // AC
    public long Total { get; set; }                     // AC, before the cap
    public long ShieldAC { get; set; }                  // AC
    public uint TableCap { get; set; }                  // AC
    public long CapPercent { get; set; }                // percent added to TableCap by the current ranks of owned AAs
    public long Cap { get; set; }                       // AC
    public double SoftCapMultiplier { get; set; }
    public uint Mitigation { get; set; }                // AC
}
using Glass.Core.Logging;
using Glass.Data.Reference;
using System.Text;

namespace Glass.Data.Models;

///////////////////////////////////////////////////////////////////////////////////////////////
// AAEffect
//
// One effect of an alternate advancement ability.  Slot is the effect's position number
// within the ability, starting at 1.  Spa identifies the effect and Base is its primary
// value.  The three unknown values are stored as raw wire values, uninterpreted.
///////////////////////////////////////////////////////////////////////////////////////////////
public class AAEffect
{
    public uint Slot { get; set; }
    public SPAId Spa { get; set; }
    public int Base { get; set; }
    public uint Unknown_1 { get; set; }
    public uint Unknown_2 { get; set; }
    public uint Unknown_3 { get; set; }
}

///////////////////////////////////////////////////////////////////////////////////////////////
// AARecord
//
// One rank of an alternate advancement ability, as the server describes it.  Id is AAId.None
// until a real identifier is assigned.  Name and Description hold display text and are empty
// when no text is known.  Rank is the rank this record describes, out of TotalRanks.
// PreviousRankId and NextRankId are the ids of the records for the adjacent ranks;
// PreviousRankId is None for the first rank.  PointsSpent is the AA points spent through this
// rank.  Effects holds the effects of this rank in slot order and is empty for a rank with
// none.
///////////////////////////////////////////////////////////////////////////////////////////////
public class AARecord
{
    public AAId Id { get; set; } = AAId.None;
    public string Name { get; set; } = string.Empty;
    public uint Rank { get; set; }
    public AAId PreviousRankId { get; set; } = AAId.None;
    public AAId NextRankId { get; set; } = AAId.None;
    public uint TotalRanks { get; set; }
    public uint PointsSpent { get; set; }                           // AA points spent through this rank
    public string Description { get; set; } = string.Empty;
    public uint RequiredLevel { get; set; }
    public uint Cost { get; set; }
    public uint AltActivate { get; set; }
    public SpellId SpellId { get; set; } = SpellId.None;            // optional spell cast by the AA
    public uint Cooldown { get; set; }
    public uint Timer { get; set; }                                 // timer used for cooldown, possibly shared

    public List<AAEffect> Effects { get; set; } = new List<AAEffect>();
    
    // These tables are a stupid idea

    // Divisors for showing an effect's Base in description text, by SPA, taken from comparing
    // the stored values with the client's text.  An SPA not listed is shown unscaled.
    private static readonly Dictionary<SPAId, uint> BaseDivisors = new Dictionary<SPAId, uint>()
    {
        { SPAId.HitpointsMaxPercent, 100 },     // 1950 shows as 19.5%
        { SPAId.FinishingBlow, 10 }             // 550 shows as 55%
    };

    // Divisors for showing an effect's Unknown_2 value in description text, by SPA, taken from
    // comparing the stored values with the client's text.  An SPA not listed is shown unscaled.
    private static readonly Dictionary<SPAId, uint> Unknown2Divisors = new Dictionary<SPAId, uint>()
    {
        { SPAId.FinishingBlowMaximum, 10 }      // 100 shows as 10%
    };

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // FormatDescription
    //
    // Builds this ability's description for display.  Each <br> becomes a line break, and color
    // tags are removed, keeping the text between them.  A #N token is replaced by the Base of
    // effect number N, and a $N token by the second value (Unknown_2) of effect number N, read
    // as signed.  When the effect's SPA has a divisor for that value, the value is divided by
    // it and shown with up to two decimal places.  A token starting with * refers to spell
    // data and is copied unchanged: the *, then any run of *, @, #, $, and digits, then a %
    // with the uppercase letter after it when present.  A #N or $N token naming an effect
    // number this ability does not have is copied unchanged.
    //
    // Returns the formatted description.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public string FormatDescription()
    {
        string text = Description.Replace("<br>", "\n").Replace("</c>", string.Empty);
        StringBuilder result = new StringBuilder(text.Length);
        uint replaced = 0;
        uint unresolved = 0;
        int index = 0;

        while (index < text.Length)
        {
            char current = text[index];

            if (current == '<' && index + 2 < text.Length && text[index + 1] == 'c' && text[index + 2] == ' ')
            {
                int close = text.IndexOf('>', index);
                if (close < 0)
                {
                    DebugLog.Write(LogChannel.Fields, "AARecord.FormatDescription: AA " + Id + " '" + Name
                        + "' has a color tag with no closing '>'; rest of the text copied unchanged.", LogLevel.Warn);
                    result.Append(text, index, text.Length - index);
                    break;
                }

                index = close + 1;
                continue;
            }

            if (current == '*')
            {
                int tokenStart = index;
                index++;
                while (index < text.Length && (text[index] == '*' || text[index] == '@' || text[index] == '#'
                    || text[index] == '$' || char.IsDigit(text[index])))
                {
                    index++;
                }

                if (index + 1 < text.Length && text[index] == '%' && char.IsUpper(text[index + 1]))
                {
                    index += 2;
                }

                result.Append(text, tokenStart, index - tokenStart);
                continue;
            }

            if ((current == '#' || current == '$') && index + 1 < text.Length && char.IsDigit(text[index + 1]))
            {
                int tokenStart = index;
                uint effectNumber = 0;
                index++;
                while (index < text.Length && char.IsDigit(text[index]))
                {
                    effectNumber = effectNumber * 10 + (uint)(text[index] - '0');
                    index++;
                }

                AAEffect? effect = null;
                foreach (AAEffect candidate in Effects)
                {
                    if (candidate.Slot == effectNumber)
                    {
                        effect = candidate;
                        break;
                    }
                }

                if (effect == null)
                {
                    unresolved++;
                    result.Append(text, tokenStart, index - tokenStart);
                    continue;
                }

                int value;
                Dictionary<SPAId, uint> divisors;
                if (current == '#')
                {
                    value = effect.Base;
                    divisors = BaseDivisors;
                }
                else
                {
                    value = unchecked((int)effect.Unknown_2);
                    divisors = Unknown2Divisors;
                }

                if (divisors.TryGetValue(effect.Spa, out uint divisor))
                {
                    decimal scaled = (decimal)value / divisor;
                    result.Append(scaled.ToString("0.##"));
                }
                else
                {
                    result.Append(value);
                }

                replaced++;
                continue;
            }

            result.Append(current);
            index++;
        }

        if (unresolved > 0)
        {
            DebugLog.Write(LogChannel.Fields, "AARecord.FormatDescription: AA " + Id + " '" + Name + "' has "
                + unresolved + " tokens naming an effect number it does not have; copied unchanged.", LogLevel.Warn);
        }

        DebugLog.Write(LogChannel.Fields, "AARecord.FormatDescription: AA " + Id + " '" + Name + "' formatted, "
            + replaced + " tokens replaced.", LogLevel.Trace);
        return result.ToString();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // FormatCooldown
    //
    // Format a time value in seconds as a printable string.  Example:  120 = "0:02:00"
    //
    // timer_seconds:  The time value in seconds
    //
    // Returns a string with the formatted time
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public static string FormatCooldown(uint timer_seconds)
    {
        uint hours = timer_seconds / 3600;
        uint minutes = (timer_seconds % 3600) / 60;
        uint seconds = timer_seconds % 60;

        string value = hours + ":" + minutes.ToString("D2") + ":" + seconds.ToString("D2");
        return value;
    }
}
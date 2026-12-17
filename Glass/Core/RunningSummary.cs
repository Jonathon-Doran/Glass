using Glass.Core.Logging;

namespace Glass.Core;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// RunningSummary
//
// Fixed-size summary of the observations of one quantity: the number of observations, their sum, the sum of their
// squares, and the smallest and largest values seen.  The mean and an interval around it are computed from these five
// values, so no individual observation is kept.  Values are in the units of the quantity summarized.  Min and Max are
// meaningful only when Count is greater than 0.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class RunningSummary
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    public uint Count;              // number of observations
    public double Sum;              // sum of the observations
    public double SumSquares;       // sum of the squares of the observations
    public double Min;              // smallest observation, meaningful only when Count is greater than 0
    public double Max;              // largest observation, meaningful only when Count is greater than 0
    public readonly string Unit;    // unit of the quantity summarized, used in log text

    private const double SpreadDeviations95 = 1.96;    // standard deviations each side of the mean holding about 95% of observations, assuming a bell-shaped distribution

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RunningSummary (constructor)
    //
    // Creates an empty summary with no observations.
    //
    // unit:  The unit of the quantity summarized, such as "HP" or "ms", used in log text.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public RunningSummary(string unit)
    {
        Unit = unit;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Add
    //
    // Adds one observation to the summary.  The count, sum, and sum of squares are increased, and the minimum and
    // maximum are widened to include the value.  The first observation sets both the minimum and the maximum.
    //
    // value:  The observation, in the summary's unit.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Add(double value)
    {
        if (Count == 0)
        {
            Min = value;
            Max = value;
            DebugLog.Write(LogChannel.General, "RunningSummary.Add: first observation " + value + " " + Unit
                + " sets min and max.", defaultLoglevel);
        }
        else
        {
            if (value < Min)
            {
                Min = value;
                DebugLog.Write(LogChannel.General, "RunningSummary.Add: new min " + Min + " " + Unit + ".",
                    defaultLoglevel);
            }

            if (value > Max)
            {
                Max = value;
                DebugLog.Write(LogChannel.General, "RunningSummary.Add: new max " + Max + " " + Unit + ".",
                    defaultLoglevel);
            }
        }

        Count++;
        Sum += value;
        SumSquares += value * value;

        DebugLog.Write(LogChannel.General, "RunningSummary.Add: " + value + " " + Unit + " added, count " + Count
            + ", min " + Min + " " + Unit + ", max " + Max + " " + Unit + ".", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetMean
    //
    // Computes the mean of the observations.  A summary with no observations has no mean.
    //
    // mean:  Receives the mean in the summary's unit, or 0 when there are no observations.
    //
    // Returns true when a mean was computed, false when there are no observations.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool TryGetMean(out double mean)
    {
        if (Count == 0)
        {
            mean = 0.0;
            DebugLog.Write(LogChannel.General, "RunningSummary.TryGetMean: no observations, unit " + Unit
                + ", no mean.", defaultLoglevel);
            return false;
        }

        mean = Sum / Count;
        DebugLog.Write(LogChannel.General, "RunningSummary.TryGetMean: mean " + mean + " " + Unit + " from "
            + Count + " observations.", defaultLoglevel);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetSpread95
    //
    // Computes the range expected to hold about 95% of observations: the mean plus or minus SpreadDeviations95 sample
    // standard deviations.  This assumes a roughly bell-shaped distribution, and the low bound can fall below any value
    // that is actually possible when the observations are skewed.  At least 2 observations are required.  A variance
    // that comes out negative from rounding is treated as 0.
    //
    // low:   Receives the low bound in the summary's unit, or 0 when there are fewer than 2 observations.
    // high:  Receives the high bound in the summary's unit, or 0 when there are fewer than 2 observations.
    //
    // Returns true when the range was computed, false when there are fewer than 2 observations.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool TryGetSpread95(out double low, out double high)
    {
        if (Count < 2)
        {
            low = 0.0;
            high = 0.0;
            DebugLog.Write(LogChannel.General, "RunningSummary.TryGetSpread95: " + Count + " observations, unit "
                + Unit + ", at least 2 needed, no spread.", defaultLoglevel);
            return false;
        }

        double mean = Sum / Count;
        double variance = (SumSquares - (Sum * Sum / Count)) / (Count - 1);

        if (variance < 0.0)
        {
            DebugLog.Write(LogChannel.General, "RunningSummary.TryGetSpread95: variance " + variance + " " + Unit
                + " squared is negative from rounding, treated as 0.", defaultLoglevel);
            variance = 0.0;
        }

        double halfWidth = SpreadDeviations95 * Math.Sqrt(variance);
        low = mean - halfWidth;
        high = mean + halfWidth;

        DebugLog.Write(LogChannel.General, "RunningSummary.TryGetSpread95: mean " + mean + " " + Unit + ", range "
            + low + " " + Unit + " to " + high + " " + Unit + " from " + Count + " observations.", defaultLoglevel);
        return true;
    }
}
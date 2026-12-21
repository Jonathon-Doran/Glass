using Glass.Core.Logging;

namespace Glass.Core.Input;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// HumanTiming
//
// Randomized delays that vary the way a person's timing does: usually quick, sometimes a brief pause, occasionally a
// hesitation.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public static class HumanTiming
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    // Chance of each band, out of PercentScale.  The hesitation band takes what is left.
    private const uint PercentScale = 100;
    private const uint FastChancePercent = 60;
    private const uint PauseChancePercent = 30;

    // The limits of each band, as a percent of the base delay.  The fast band runs from FastMinPercent to
    // FastMaxPercent, the pause band from FastMaxPercent to PauseMaxPercent, and the hesitation band from
    // PauseMaxPercent to HesitationMaxPercent.
    private const uint FastMinPercent = 40;
    private const uint FastMaxPercent = 80;
    private const uint PauseMaxPercent = 140;
    private const uint HesitationMaxPercent = 300;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Delay
    //
    // Picks a randomized delay scaled around a base value.  A band is chosen by chance, then a percent of the base is
    // chosen evenly within that band.
    //
    // baseMs:  The base delay in milliseconds.
    //
    // Returns the delay in milliseconds, or 0 when the base is 0.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static uint Delay(uint baseMs)
    {
        if (baseMs == 0)
        {
            DebugLog.Write(LogChannel.General, "HumanTiming.Delay: base is 0 ms, delay is 0 ms.", defaultLoglevel);
            return 0;
        }

        uint roll = (uint)Random.Shared.Next(0, (int)PercentScale);

        uint percent = 0;
        string band = string.Empty;
        if (roll < FastChancePercent)
        {
            percent = (uint)Random.Shared.Next((int)FastMinPercent, (int)FastMaxPercent + 1);
            band = "fast";
        }
        else if (roll < FastChancePercent + PauseChancePercent)
        {
            percent = (uint)Random.Shared.Next((int)FastMaxPercent, (int)PauseMaxPercent + 1);
            band = "pause";
        }
        else
        {
            percent = (uint)Random.Shared.Next((int)PauseMaxPercent, (int)HesitationMaxPercent + 1);
            band = "hesitation";
        }

        uint delayMs = baseMs * percent / PercentScale;
        DebugLog.Write(LogChannel.General, "HumanTiming.Delay: base " + baseMs + " ms, " + band + " band, "
            + percent + " percent of base, delay " + delayMs + " ms.", defaultLoglevel);
        return delayMs;
    }
}
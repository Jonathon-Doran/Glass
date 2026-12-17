using Glass.Data.Models;

namespace Glass.Data.Reference;

///////////////////////////////////////////////////////////////////////////////////////////////
// ACMitigationRecord
//
// One row of the client's AC mitigation table: for one class at one level, the AC cap and the
// multiplier applied to AC above the cap.
///////////////////////////////////////////////////////////////////////////////////////////////
public class ACMitigationRecord
{
    public EQClass Class { get; }
    public uint Level { get; }
    public uint ACCap { get; }                      // AC
    public double SoftCapMultiplier { get; }        // applied to AC above the cap

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ACMitigationRecord (constructor)
    //
    // eqClass:            The class the row applies to.
    // level:              The level the row applies to.
    // acCap:              The AC cap, in AC.
    // softCapMultiplier:  The multiplier applied to AC above the cap.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public ACMitigationRecord(EQClass eqClass, uint level, uint acCap, double softCapMultiplier)
    {
        Class = eqClass;
        Level = level;
        ACCap = acCap;
        SoftCapMultiplier = softCapMultiplier;
    }
}

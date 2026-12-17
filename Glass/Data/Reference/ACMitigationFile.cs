using Glass.Core.Logging;
using Glass.Data.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Glass.Data.Reference;

///////////////////////////////////////////////////////////////////////////////////////////////
// ACMitigationFile
//
// The contents of the client's AC mitigation file.  The first line is a header starting with
// '#'.  Each other line is a caret-delimited class, level, AC cap, and soft cap multiplier,
// with a trailing caret.
///////////////////////////////////////////////////////////////////////////////////////////////
public class ACMitigationFile
{
    private readonly List<ACMitigationRecord> _records = new List<ACMitigationRecord>();

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Records
    //
    // One record per row of the file, in file order.  Empty until a file has been parsed.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public IReadOnlyList<ACMitigationRecord> Records
    {
        get { return _records; }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ParseFile
    //
    // Reads the given AC mitigation file and fills the records, replacing any earlier
    // contents.  Empty lines and lines starting with '#' are skipped.  A line with fewer than
    // four columns, a field that cannot be parsed, or a class that is not an EQClass member is
    // logged at Warn and skipped.
    //
    // filePath:  Full path to the AC mitigation file (ACMitigation.txt).
    //
    // Returns:   True when the file was read, false when the file does not exist.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public bool ParseFile(string filePath)
    {
        if (File.Exists(filePath) == false)
        {
            DebugLog.Write(LogChannel.Reference, "ACMitigationFile.ParseFile: file not found: " + filePath,
                LogLevel.Warn);
            return false;
        }

        _records.Clear();

        uint lineNumber = 0;
        uint skipped = 0;

        foreach (string line in File.ReadLines(filePath))
        {
            lineNumber++;

            if (line.Length == 0 || line.StartsWith("#"))
            {
                continue;
            }

            string[] columns = line.Split('^');
            if (columns.Length < 4)
            {
                skipped++;
                DebugLog.Write(LogChannel.Reference, "ACMitigationFile.ParseFile: line " + lineNumber + " has "
                    + columns.Length + " columns, skipping.", LogLevel.Warn);
                continue;
            }

            uint classNumber;
            uint level;
            uint acCap;
            double softCapMultiplier;
            if (uint.TryParse(columns[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out classNumber) == false
                || uint.TryParse(columns[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out level) == false
                || uint.TryParse(columns[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out acCap) == false
                || double.TryParse(columns[3], NumberStyles.Float, CultureInfo.InvariantCulture,
                    out softCapMultiplier) == false)
            {
                skipped++;
                DebugLog.Write(LogChannel.Reference, "ACMitigationFile.ParseFile: line " + lineNumber
                    + " has a field that cannot be parsed, skipping.", LogLevel.Warn);
                continue;
            }

            if (Enum.IsDefined(typeof(EQClass), (int)classNumber) == false)
            {
                skipped++;
                DebugLog.Write(LogChannel.Reference, "ACMitigationFile.ParseFile: line " + lineNumber + " class "
                    + classNumber + " is not an EQClass, skipping.", LogLevel.Warn);
                continue;
            }

            _records.Add(new ACMitigationRecord((EQClass)classNumber, level, acCap, softCapMultiplier));
        }

        DebugLog.Write(LogChannel.Reference, "ACMitigationFile.ParseFile: read " + lineNumber + " lines from "
            + filePath + ", " + _records.Count + " records, " + skipped + " skipped.", LogLevel.Trace);
        return true;
    }
}

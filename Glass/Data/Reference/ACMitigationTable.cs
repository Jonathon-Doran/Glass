using Glass.Core.Logging;
using Glass.Data;
using Glass.Data.Models;
using Glass.Data.Repositories;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Glass.Data.Reference;

///////////////////////////////////////////////////////////////////////////////////////////////
// ACMitigationTable
//
// Lookup of the client's AC mitigation rows keyed by class and level, loaded once from the
// database when the table is first used.  The table is reference data: it is populated by
// Load and only read thereafter.  A table that failed to load is empty, and every lookup
// misses.
///////////////////////////////////////////////////////////////////////////////////////////////
public class ACMitigationTable
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private static readonly ACMitigationTable _instance = new ACMitigationTable();

    private readonly Dictionary<(EQClass Class, uint Level), ACMitigationRecord> _records =
        new Dictionary<(EQClass Class, uint Level), ACMitigationRecord>();

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ACMitigationTable (constructor)
    //
    // Loads the table from the database.  An unopened database or an empty table leaves the
    // lookup empty; Load logs that condition.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private ACMitigationTable()
    {
        Load();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Instance
    //
    // The process-wide table instance.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public static ACMitigationTable Instance
    {
        get { return _instance; }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Load
    //
    // Fills the lookup from the database, replacing any earlier contents.  When the database
    // is not initialized or the table holds no rows, the lookup is left empty.  A row whose
    // class and level are already held replaces the earlier row.
    //
    // Returns:  The number of rows held.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public uint Load()
    {
        _records.Clear();

        if (Database.IsInitialized == false)
        {
            DebugLog.Write(LogChannel.Reference, "ACMitigationTable.Load: the database is not initialized, "
                + "table left empty.", LogLevel.Warn);
            return 0;
        }

        List<ACMitigationRecord> rows = new List<ACMitigationRecord>();
        uint read = ACMitigationGateway.Instance.Load(rows);
        if (read == 0)
        {
            DebugLog.Write(LogChannel.Reference, "ACMitigationTable.Load: no rows stored, table left empty.",
                LogLevel.Warn);
            return 0;
        }

        foreach (ACMitigationRecord row in rows)
        {
            _records[(row.Class, row.Level)] = row;
        }

        DebugLog.Write(LogChannel.Reference, "ACMitigationTable.Load: " + _records.Count + " rows held from "
            + read + " read.", defaultLoglevel);
        return (uint)_records.Count;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // TryGet
    //
    // Looks up the row for a class at a level.
    //
    // eqClass:  The class to look up.
    // level:    The level to look up.
    // record:   Receives the row on success, null on a miss.
    //
    // Returns:  True if the table holds a row for that class and level, false otherwise.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public bool TryGet(EQClass eqClass, uint level, [NotNullWhen(true)] out ACMitigationRecord? record)
    {
        if (_records.TryGetValue((eqClass, level), out record) == false)
        {
            DebugLog.Write(LogChannel.Reference, "ACMitigationTable.TryGet: no row for " + eqClass + " at level "
                + level + ".", defaultLoglevel);
            return false;
        }

        return true;
    }
}

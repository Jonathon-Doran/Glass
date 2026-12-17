using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Data.Reference;
using Microsoft.Data.Sqlite;

namespace Glass.Data.Repositories;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// ACMitigationGateway
//
// Database-backed store of the client's AC mitigation table: the AC cap and soft cap multiplier for each class at each
// level.  Nothing is cached here.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class ACMitigationGateway
{
    private static ACMitigationGateway? _instance = null;
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Instance
    //
    // Lazy singleton accessor.  The instance is created on first access.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static ACMitigationGateway Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new ACMitigationGateway();
            }
            return _instance;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ACMitigationGateway (constructor)
    //
    // Private constructor.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private ACMitigationGateway()
    {
        DebugLog.Write(LogChannel.Database, "ACMitigationGateway: singleton instance created.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Store
    //
    // Replaces every row of the ACMitigation table with the given records, in one transaction.  An empty list is
    // refused and nothing changes.  A failure rolls the transaction back and leaves the previous rows in place.
    //
    // records:  The records to store, one per class and level.
    //
    // Returns true if the records were stored, false if the list was empty.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool Store(IReadOnlyList<ACMitigationRecord> records)
    {
        if (records.Count == 0)
        {
            DebugLog.Write(LogChannel.Database, "ACMitigationGateway.Store: no records given, table left unchanged.",
                LogLevel.Warn);
            return false;
        }

        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteTransaction tx = conn.BeginTransaction();
        try
        {
            using SqliteCommand deleteCmd = conn.CreateCommand();
            deleteCmd.Transaction = tx;
            deleteCmd.CommandText = "DELETE FROM ACMitigation";
            int deleted = deleteCmd.ExecuteNonQuery();
            DebugLog.Write(LogChannel.Database, "ACMitigationGateway.Store: deleted " + deleted + " rows.",
                defaultLoglevel);

            using SqliteCommand insertCmd = conn.CreateCommand();
            insertCmd.Transaction = tx;
            insertCmd.CommandText = "INSERT INTO ACMitigation (class, level, ac_cap, soft_cap_multiplier) "
                + "VALUES (@class, @level, @ac_cap, @soft_cap_multiplier)";
            SqliteParameter classParameter = insertCmd.Parameters.Add("@class", SqliteType.Integer);
            SqliteParameter levelParameter = insertCmd.Parameters.Add("@level", SqliteType.Integer);
            SqliteParameter capParameter = insertCmd.Parameters.Add("@ac_cap", SqliteType.Integer);
            SqliteParameter multiplierParameter = insertCmd.Parameters.Add("@soft_cap_multiplier", SqliteType.Real);

            foreach (ACMitigationRecord record in records)
            {
                classParameter.Value = (int)record.Class;
                levelParameter.Value = record.Level;
                capParameter.Value = record.ACCap;
                multiplierParameter.Value = record.SoftCapMultiplier;
                insertCmd.ExecuteNonQuery();
            }

            tx.Commit();
            DebugLog.Write(LogChannel.Database, "ACMitigationGateway.Store: stored " + records.Count + " rows.",
                defaultLoglevel);
            return true;
        }
        catch (Exception ex)
        {
            tx.Rollback();
            DebugLog.Write(LogChannel.Database, "ACMitigationGateway.Store: failed, previous rows kept: "
                + ex.Message, LogLevel.Error);
            throw;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Load
    //
    // Reads every row of the ACMitigation table.
    //
    // records:  Receives one record per row; cleared first.
    //
    // Returns the number of records read.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public uint Load(List<ACMitigationRecord> records)
    {
        records.Clear();

        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteCommand selectCmd = conn.CreateCommand();
        selectCmd.CommandText = "SELECT class, level, ac_cap, soft_cap_multiplier FROM ACMitigation";

        using (SqliteDataReader reader = selectCmd.ExecuteReader())
        {
            while (reader.Read())
            {
                EQClass eqClass = (EQClass)reader.GetInt32(0);
                uint level = (uint)reader.GetInt64(1);
                uint acCap = (uint)reader.GetInt64(2);
                double softCapMultiplier = reader.GetDouble(3);
                records.Add(new ACMitigationRecord(eqClass, level, acCap, softCapMultiplier));
            }
        }

        if (records.Count == 0)
        {
            DebugLog.Write(LogChannel.Database, "ACMitigationGateway.Load: the ACMitigation table is empty.",
                LogLevel.Warn);
            return 0;
        }

        DebugLog.Write(LogChannel.Database, "ACMitigationGateway.Load: read " + records.Count + " rows.",
            defaultLoglevel);
        return (uint)records.Count;
    }
}
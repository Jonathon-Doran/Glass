using Glass.Core.Logging;
using Microsoft.Data.Sqlite;

namespace Glass.Data.Repositories;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// EqStringGateway
//
// Database interface for the message strings of the client's eqstr_us.txt file.  Nothing is cached here;
// every read and write goes to the EqStrings table.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class EqStringGateway
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private static EqStringGateway? _instance = null;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Instance
    //
    // Lazy singleton accessor.  The instance is created on first access.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static EqStringGateway Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new EqStringGateway();
            }
            return _instance;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // EqStringGateway
    //
    // Private constructor.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private EqStringGateway()
    {
        DebugLog.Write(LogChannel.Database, "EqStringGateway: singleton instance created.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // LookupString
    //
    // Reads the text of one message string from the database.
    //
    // messageNumber:  The message number of the string.
    //
    // Returns the text, or null when no row has that message number.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public string? LookupString(uint messageNumber)
    {
        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT text FROM EqStrings WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", messageNumber);

        object? result = cmd.ExecuteScalar();
        if ((result == null) || (result == DBNull.Value))
        {
            DebugLog.Write(LogChannel.Database, "EqStringGateway.LookupString: no row for message number "
                + messageNumber + ".", defaultLoglevel);
            return null;
        }

        string text = (string)result;
        DebugLog.Write(LogChannel.Database, "EqStringGateway.LookupString: message number " + messageNumber
            + " is '" + text + "'.", defaultLoglevel);
        return text;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // StoreStrings
    //
    // Stores message strings in one transaction.  A string with no stored row is inserted.  A string whose
    // stored text differs is updated.  A string whose stored text matches is left alone.  Stored strings that
    // are absent from the set are kept.  A failure rolls the transaction back and leaves the previous rows in
    // place.
    //
    // strings:  The text to store, keyed by message number.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void StoreStrings(IReadOnlyDictionary<uint, string> strings)
    {
        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteTransaction tx = conn.BeginTransaction();
        try
        {
            using SqliteCommand cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                INSERT INTO EqStrings (id, text)
                VALUES (@id, @text)
                ON CONFLICT(id) DO UPDATE SET text = excluded.text
                WHERE EqStrings.text <> excluded.text";
            SqliteParameter idParam = cmd.Parameters.Add("@id", SqliteType.Integer);
            SqliteParameter textParam = cmd.Parameters.Add("@text", SqliteType.Text);

            uint written = 0;
            uint unchanged = 0;

            foreach (KeyValuePair<uint, string> entry in strings)
            {
                idParam.Value = entry.Key;
                textParam.Value = entry.Value;
                int rowsChanged = cmd.ExecuteNonQuery();
                if (rowsChanged > 0)
                {
                    written++;
                }
                else
                {
                    unchanged++;
                }
            }

            tx.Commit();
            DebugLog.Write(LogChannel.Database, "EqStringGateway.StoreStrings: committed " + written
                + " strings written, " + unchanged + " strings unchanged.", defaultLoglevel);
        }
        catch (Exception ex)
        {
            tx.Rollback();
            DebugLog.Write(LogChannel.Database, "EqStringGateway.StoreStrings: failed, transaction rolled back: "
                + ex.Message, LogLevel.Error);
            throw;
        }
    }
}
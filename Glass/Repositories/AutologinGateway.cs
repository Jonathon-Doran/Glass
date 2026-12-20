using Glass.Core.Logging;
using Glass.Data.Models;
using Microsoft.Data.Sqlite;

namespace Glass.Data.Repositories;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// AutologinGateway
//
// Database interface for the login stage probes and markers.  Nothing is cached here.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class AutologinGateway
{
    private static AutologinGateway? _instance = null;
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Instance
    //
    // Lazy singleton accessor.  The instance is created on first access.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static AutologinGateway Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new AutologinGateway();
            }
            return _instance;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // AutologinGateway (constructor)
    //
    // Private constructor.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private AutologinGateway()
    {
        DebugLog.Write(LogChannel.Database, "AutologinGateway: singleton instance created.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // LoadProbes
    //
    // Reads every row of the LoginStageProbes table, in stage order.
    //
    // probes:  Receives one probe per row; cleared first.
    //
    // Returns the number of probes read.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public uint LoadProbes(List<LoginStageProbe> probes)
    {
        probes.Clear();

        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteCommand selectCmd = conn.CreateCommand();
        selectCmd.CommandText = "SELECT stage, anchor, x, y, red, green, blue, tolerance "
            + "FROM LoginStageProbes ORDER BY stage, id";

        using (SqliteDataReader reader = selectCmd.ExecuteReader())
        {
            while (reader.Read())
            {
                LoginStage stage = (LoginStage)(uint)reader.GetInt64(0);
                LoginAnchor anchor = (LoginAnchor)(uint)reader.GetInt64(1);
                int x = reader.GetInt32(2);
                int y = reader.GetInt32(3);
                byte red = reader.GetByte(4);
                byte green = reader.GetByte(5);
                byte blue = reader.GetByte(6);
                byte tolerance = reader.GetByte(7);
                probes.Add(new LoginStageProbe(stage, anchor, x, y, red, green, blue, tolerance));
            }
        }

        if (probes.Count == 0)
        {
            DebugLog.Write(LogChannel.Database, "AutologinGateway.LoadProbes: the LoginStageProbes table is empty.",
                LogLevel.Warn);
            return 0;
        }

        DebugLog.Write(LogChannel.Database, "AutologinGateway.LoadProbes: read " + probes.Count + " probes.",
            defaultLoglevel);
        return (uint)probes.Count;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // LoadMarkers
    //
    // Reads every row of the LoginStageMarkers table, in stage order.
    //
    // markers:  Receives one marker per row; cleared first.
    //
    // Returns the number of markers read.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public uint LoadMarkers(List<LoginStageMarker> markers)
    {
        markers.Clear();

        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteCommand selectCmd = conn.CreateCommand();
        selectCmd.CommandText = "SELECT id, stage, kind, anchor, x, y, name "
            + "FROM LoginStageMarkers ORDER BY stage, id";

        using (SqliteDataReader reader = selectCmd.ExecuteReader())
        {
            while (reader.Read())
            {
                DatabaseId id = (DatabaseId)(uint)reader.GetInt64(0);
                LoginStage stage = (LoginStage)(uint)reader.GetInt64(1);
                LoginMarkerKind kind = (LoginMarkerKind)(uint)reader.GetInt64(2);
                LoginAnchor anchor = (LoginAnchor)(uint)reader.GetInt64(3);
                int x = reader.GetInt32(4);
                int y = reader.GetInt32(5);
                string name = reader.GetString(6);
                markers.Add(new LoginStageMarker(id, stage, kind, anchor, x, y, name));
            }
        }

        if (markers.Count == 0)
        {
            DebugLog.Write(LogChannel.Database, "AutologinGateway.LoadMarkers: the LoginStageMarkers table is empty.",
                LogLevel.Warn);
            return 0;
        }

        DebugLog.Write(LogChannel.Database, "AutologinGateway.LoadMarkers: read " + markers.Count + " markers.",
            defaultLoglevel);
        return (uint)markers.Count;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // StoreMarkerPosition
    //
    // Writes the X and Y of one marker to its row in the LoginStageMarkers table.
    //
    // marker:  The marker whose position is stored.  Its Id selects the row.
    //
    // Returns true if the row was updated, false if no row has that id.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool StoreMarkerPosition(LoginStageMarker marker)
    {
        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteCommand updateCmd = conn.CreateCommand();
        updateCmd.CommandText = "UPDATE LoginStageMarkers SET x = @x, y = @y WHERE id = @id";
        updateCmd.Parameters.AddWithValue("@x", marker.X);
        updateCmd.Parameters.AddWithValue("@y", marker.Y);
        updateCmd.Parameters.AddWithValue("@id", marker.Id.Value);
        int updated = updateCmd.ExecuteNonQuery();

        if (updated != 1)
        {
            DebugLog.Write(LogChannel.Database, "AutologinGateway.StoreMarkerPosition: no row for marker id "
                + marker.Id + " '" + marker.Name + "', nothing stored.", LogLevel.Warn);
            return false;
        }

        DebugLog.Write(LogChannel.Database, "AutologinGateway.StoreMarkerPosition: marker id " + marker.Id + " '"
            + marker.Name + "' stored at x " + marker.X + " pixels, y " + marker.Y + " pixels.", defaultLoglevel);
        return true;
    }
}
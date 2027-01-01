using Glass.Core.Logging;
using Glass.World;
using Microsoft.Data.Sqlite;
using System;
using System.Diagnostics.CodeAnalysis;

namespace Glass.Data.Repositories;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// MobTypeGateway
//
// Database interface for the MobTypes table.  Nothing is cached here; every read and write goes to the
// table.  Timestamps are stored as ISO 8601 text.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class MobTypeGateway
{
    private static MobTypeGateway? _instance = null;

    // Every MobTypes column, in the order ReadRecord reads them.
    private const string SelectColumns = @"
                   id, zone_id, base_name, model, class, body_type, size, walk_speed, run_speed,
                   level_min, level_max, first_seen, last_seen, sightings,
                   hits_observed, damage_total, damage_sum_squares, damage_min, damage_max,
                   damage_rate_count, damage_rate_sum, damage_rate_sum_squares, damage_rate_min, damage_rate_max,
                   fight_time_count, fight_time_sum_s, fight_time_sum_squares, fight_time_min_s, fight_time_max_s,
                   max_hp_count, max_hp_sum, max_hp_sum_squares, max_hp_min, max_hp_max,
                   mana_pool_count, mana_pool_sum, mana_pool_sum_squares, mana_pool_min, mana_pool_max,
                   spells_cast, wins, losses";

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Instance
    //
    // Lazy singleton accessor.  The instance is created on first access.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static MobTypeGateway Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new MobTypeGateway();
            }
            return _instance;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MobTypeGateway
    //
    // Private constructor.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private MobTypeGateway()
    {
        DebugLog.Write(LogChannel.Database, "MobTypeGateway: singleton instance created.", LogLevel.Trace);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Insert
    //
    // Inserts a new MobTypes row from the given record and assigns the row id to the record's Id.  A record
    // whose Id already exists, or whose BaseName is empty, is rejected and nothing is written.  A base name
    // that already has a row raises a constraint exception, which is not caught here.
    //
    // Spawns for dynamicc zones are not written to the database.
    //
    // mobType:  The record to insert.  Every column is written from the record's current field values.
    //
    // Returns the assigned MobId, or MobId.None when the record was rejected.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public MobId Insert(MobType mobType)
    {
        if (mobType.Id.Exists)
        {
            DebugLog.Write(LogChannel.Database, "MobTypeGateway.Insert: record already has id=" + mobType.Id
                + ", nothing written.", LogLevel.Error);
            return MobId.None;
        }

        if (ZoneRepository.IsDynamicZone(mobType.ZoneId))
        {
            return MobId.None;
        }

        if (string.IsNullOrEmpty(mobType.BaseName) == true)
        {
            DebugLog.Write(LogChannel.Database, "MobTypeGateway.Insert: record has no base name, nothing written.",
                LogLevel.Error);
            return MobId.None;
        }

        if (mobType.ZoneId.Exists == false)
        {
            DebugLog.Write(LogChannel.Database, "MobTypeGateway.Insert: record for '" + mobType.BaseName
                + "' has no zone id, nothing written.", LogLevel.Error);
            return MobId.None;
        }

        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO MobTypes (zone_id, base_name, model, class, body_type, size, walk_speed, run_speed,
                                  level_min, level_max, first_seen, last_seen, sightings,
                                  hits_observed, damage_total, damage_sum_squares, damage_min, damage_max,
                                  damage_rate_count, damage_rate_sum, damage_rate_sum_squares, damage_rate_min, damage_rate_max,
                                  fight_time_count, fight_time_sum_s, fight_time_sum_squares, fight_time_min_s, fight_time_max_s,
                                  max_hp_count, max_hp_sum, max_hp_sum_squares, max_hp_min, max_hp_max,
                                  mana_pool_count, mana_pool_sum, mana_pool_sum_squares, mana_pool_min, mana_pool_max,
                                  spells_cast, wins, losses)
            VALUES (@zone_id, @base_name, @model, @class, @body_type, @size, @walk_speed, @run_speed,
                    @level_min, @level_max, @first_seen, @last_seen, @sightings,
                    @hits_observed, @damage_total, @damage_sum_squares, @damage_min, @damage_max,
                    @damage_rate_count, @damage_rate_sum, @damage_rate_sum_squares, @damage_rate_min, @damage_rate_max,
                    @fight_time_count, @fight_time_sum_s, @fight_time_sum_squares, @fight_time_min_s, @fight_time_max_s,
                    @max_hp_count, @max_hp_sum, @max_hp_sum_squares, @max_hp_min, @max_hp_max,
                    @mana_pool_count, @mana_pool_sum, @mana_pool_sum_squares, @mana_pool_min, @mana_pool_max,
                    @spells_cast, @wins, @losses);
            SELECT last_insert_rowid();";
        AddParameters(cmd, mobType);

        object? result = cmd.ExecuteScalar();
        if ((result == null) || (result == DBNull.Value))
        {
            DebugLog.Write(LogChannel.Database, "MobTypeGateway.Insert: no row id returned for base_name='"
                + mobType.BaseName + "'.", LogLevel.Error);
            return MobId.None;
        }

        mobType.Id = new MobId((uint)(long)result);
        DebugLog.Write(LogChannel.Database, "MobTypeGateway.Insert: inserted id=" + mobType.Id + " base_name='"
            + mobType.BaseName + "'.", LogLevel.Trace);
        return mobType.Id;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Update
    //
    // Writes every column of the MobTypes row whose id matches the record's Id from the record's current
    // field values.  A record whose Id is None is rejected and nothing is written.  An id with no row is
    // logged at Error.
    //
    // Updates are not performed for mobs in dynamic zones.
    //
    // mobType:  The record to write.
    //
    // Returns true if one row was updated, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool Update(MobType mobType)
    {
        if (mobType.Id.Exists == false)
        {
            DebugLog.Write(LogChannel.Database, "MobTypeGateway.Update: record has no id, nothing written.",
                LogLevel.Error);
            return false;
        }

        if (ZoneRepository.IsDynamicZone(mobType.ZoneId))
        {
            return false;
        }

        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = @"
            UPDATE MobTypes SET
                zone_id = @zone_id, base_name = @base_name, model = @model, class = @class, body_type = @body_type,
                size = @size, walk_speed = @walk_speed, run_speed = @run_speed,
                level_min = @level_min, level_max = @level_max,
                first_seen = @first_seen, last_seen = @last_seen, sightings = @sightings,
                hits_observed = @hits_observed, damage_total = @damage_total, damage_sum_squares = @damage_sum_squares,
                damage_min = @damage_min, damage_max = @damage_max,
                damage_rate_count = @damage_rate_count, damage_rate_sum = @damage_rate_sum,
                damage_rate_sum_squares = @damage_rate_sum_squares, damage_rate_min = @damage_rate_min,
                damage_rate_max = @damage_rate_max,
                fight_time_count = @fight_time_count, fight_time_sum_s = @fight_time_sum_s,
                fight_time_sum_squares = @fight_time_sum_squares, fight_time_min_s = @fight_time_min_s,
                fight_time_max_s = @fight_time_max_s,
                max_hp_count = @max_hp_count, max_hp_sum = @max_hp_sum, max_hp_sum_squares = @max_hp_sum_squares,
                max_hp_min = @max_hp_min, max_hp_max = @max_hp_max,
                mana_pool_count = @mana_pool_count, mana_pool_sum = @mana_pool_sum,
                mana_pool_sum_squares = @mana_pool_sum_squares, mana_pool_min = @mana_pool_min,
                mana_pool_max = @mana_pool_max,
                spells_cast = @spells_cast, wins = @wins, losses = @losses
            WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", mobType.Id.Value);
        AddParameters(cmd, mobType);

        int rowsChanged = cmd.ExecuteNonQuery();
        if (rowsChanged != 1)
        {
            DebugLog.Write(LogChannel.Database, "MobTypeGateway.Update: id=" + mobType.Id + " changed " + rowsChanged
                + " rows, expected 1.", LogLevel.Error);
            return false;
        }

        DebugLog.Write(LogChannel.Database, "MobTypeGateway.Update: updated id=" + mobType.Id + " base_name='"
            + mobType.BaseName + "'.", LogLevel.Trace);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // AddParameters
    //
    // Copies data out of a MobType to the given cmd.  Timestamps are written as ISO 8601 text.
    //
    // cmd:      The command receiving the parameters.
    // mobType:  The record supplying the values.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static void AddParameters(SqliteCommand cmd, MobType mobType)
    {
        cmd.Parameters.AddWithValue("@zone_id", mobType.ZoneId.Value);
        cmd.Parameters.AddWithValue("@base_name", mobType.BaseName);
        cmd.Parameters.AddWithValue("@model", mobType.Model);
        cmd.Parameters.AddWithValue("@class", mobType.Class);
        cmd.Parameters.AddWithValue("@body_type", mobType.BodyType);
        cmd.Parameters.AddWithValue("@size", mobType.Size);
        cmd.Parameters.AddWithValue("@walk_speed", mobType.WalkSpeed);
        cmd.Parameters.AddWithValue("@run_speed", mobType.RunSpeed);
        cmd.Parameters.AddWithValue("@level_min", mobType.LevelMin);
        cmd.Parameters.AddWithValue("@level_max", mobType.LevelMax);
        cmd.Parameters.AddWithValue("@first_seen", mobType.FirstSeen.ToString("o"));
        cmd.Parameters.AddWithValue("@last_seen", mobType.LastSeen.ToString("o"));
        cmd.Parameters.AddWithValue("@sightings", mobType.Sightings);

        cmd.Parameters.AddWithValue("@hits_observed", mobType.HitSize.Count);
        cmd.Parameters.AddWithValue("@damage_total", mobType.HitSize.Sum);
        cmd.Parameters.AddWithValue("@damage_sum_squares", mobType.HitSize.SumSquares);
        cmd.Parameters.AddWithValue("@damage_min", mobType.HitSize.Min);
        cmd.Parameters.AddWithValue("@damage_max", mobType.HitSize.Max);

        cmd.Parameters.AddWithValue("@damage_rate_count", mobType.DamageRate.Count);
        cmd.Parameters.AddWithValue("@damage_rate_sum", mobType.DamageRate.Sum);
        cmd.Parameters.AddWithValue("@damage_rate_sum_squares", mobType.DamageRate.SumSquares);
        cmd.Parameters.AddWithValue("@damage_rate_min", mobType.DamageRate.Min);
        cmd.Parameters.AddWithValue("@damage_rate_max", mobType.DamageRate.Max);

        cmd.Parameters.AddWithValue("@fight_time_count", mobType.FightTimeSeconds.Count);
        cmd.Parameters.AddWithValue("@fight_time_sum_s", mobType.FightTimeSeconds.Sum);
        cmd.Parameters.AddWithValue("@fight_time_sum_squares", mobType.FightTimeSeconds.SumSquares);
        cmd.Parameters.AddWithValue("@fight_time_min_s", mobType.FightTimeSeconds.Min);
        cmd.Parameters.AddWithValue("@fight_time_max_s", mobType.FightTimeSeconds.Max);

        cmd.Parameters.AddWithValue("@max_hp_count", mobType.MaxHp.Count);
        cmd.Parameters.AddWithValue("@max_hp_sum", mobType.MaxHp.Sum);
        cmd.Parameters.AddWithValue("@max_hp_sum_squares", mobType.MaxHp.SumSquares);
        cmd.Parameters.AddWithValue("@max_hp_min", mobType.MaxHp.Min);
        cmd.Parameters.AddWithValue("@max_hp_max", mobType.MaxHp.Max);

        cmd.Parameters.AddWithValue("@mana_pool_count", mobType.ManaPool.Count);
        cmd.Parameters.AddWithValue("@mana_pool_sum", mobType.ManaPool.Sum);
        cmd.Parameters.AddWithValue("@mana_pool_sum_squares", mobType.ManaPool.SumSquares);
        cmd.Parameters.AddWithValue("@mana_pool_min", mobType.ManaPool.Min);
        cmd.Parameters.AddWithValue("@mana_pool_max", mobType.ManaPool.Max);

        cmd.Parameters.AddWithValue("@spells_cast", mobType.SpellsCast);
        cmd.Parameters.AddWithValue("@wins", mobType.Wins);
        cmd.Parameters.AddWithValue("@losses", mobType.Losses);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // LoadAll
    //
    // Reads every MobTypes row into a new MobType record.  Timestamps that do not parse as ISO 8601 text
    // are logged at Warn and left at DateTime.MinValue.
    //
    // Returns the records in ascending id order; empty when the table has no rows.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public List<MobType> LoadAll()
    {
        List<MobType> mobTypes = new List<MobType>();

        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT " + SelectColumns + @"
            FROM MobTypes
            ORDER BY id";

        using SqliteDataReader reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            mobTypes.Add(ReadRecord(reader));
        }

        DebugLog.Write(LogChannel.Database, "MobTypeGateway.LoadAll: read " + mobTypes.Count + " mob types.",
            LogLevel.Trace);
        return mobTypes;
    }


    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // LoadByZone
    //
    // Reads every MobTypes row for the given zone into new MobType records.  A zone id that is None yields
    // an empty list.
    //
    // zoneId:  The zone whose types are read.
    //
    // Returns the records in ascending id order; empty when there are none.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public List<MobType> LoadByZone(ZoneId zoneId)
    {
        List<MobType> mobTypes = new List<MobType>();

        if (zoneId.Exists == false)
        {
            DebugLog.Write(LogChannel.Database, "MobTypeGateway.LoadByZone: zoneId is None.", LogLevel.Warn);
            return mobTypes;
        }

        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT " + SelectColumns + @"
            FROM MobTypes
            WHERE zone_id = @zone_id
            ORDER BY id";
        cmd.Parameters.AddWithValue("@zone_id", zoneId.Value);

        using SqliteDataReader reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            mobTypes.Add(ReadRecord(reader));
        }

        DebugLog.Write(LogChannel.Database, "MobTypeGateway.LoadByZone: zoneId=" + zoneId + " read "
            + mobTypes.Count + " mob types.", LogLevel.Trace);
        return mobTypes;
    }


    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TryLoadByName
    //
    // Reads the one MobTypes row with the given base name into a new MobType record.
    //
    // zoneId:    The zone this type belongs to
    // baseName:  The base name to look up, matched exactly.
    // mobType:   Receives the record if a row exists, null otherwise.
    //
    // Returns true if a row was found, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool TryLoadByName(ZoneId zoneId, string baseName, [NotNullWhen(true)] out MobType? mobType)
    {
        mobType = null;

        if (string.IsNullOrEmpty(baseName) == true)
        {
            DebugLog.Write(LogChannel.Database, "MobTypeGateway.TryLoadByName: base name is empty.", LogLevel.Warn);
            return false;
        }

        if (zoneId.Exists == false)
        {
            DebugLog.Write(LogChannel.Database, "MobTypeGateway.TryLoadByName: zoneId is None.", LogLevel.Warn);
            return false;
        }

        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT " + SelectColumns + @"
            FROM MobTypes
            WHERE zone_id = @zone_id AND base_name = @base_name";
        cmd.Parameters.AddWithValue("@zone_id", zoneId.Value);
        cmd.Parameters.AddWithValue("@base_name", baseName);

        using SqliteDataReader reader = cmd.ExecuteReader();
        if (reader.Read() == false)
        {
            DebugLog.Write(LogChannel.Database, "MobTypeGateway.TryLoadByName: no row for zoneId=" + zoneId + " base_name='" + baseName
                + "'.", LogLevel.Trace);
            return false;
        }

        mobType = ReadRecord(reader);
        DebugLog.Write(LogChannel.Database, "MobTypeGateway.TryLoadByName: loaded id=" + mobType.Id + " base_name='"
            + baseName + "'.", LogLevel.Trace);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ReadRecord
    //
    // Builds a MobType record from the current row of a reader positioned on a MobTypes SELECT of SelectColumns,
    // reading each column by its position in that list.
    //
    // reader:  A reader positioned on the row to read.
    //
    // Returns the new record.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static MobType ReadRecord(SqliteDataReader reader)
    {
        MobType mobType = new MobType();
        mobType.Id = new MobId((uint)reader.GetInt64(0));
        mobType.ZoneId = new ZoneId((uint)reader.GetInt64(1));
        mobType.BaseName = reader.GetString(2);
        mobType.Model = (uint)reader.GetInt64(3);
        mobType.Class = (uint)reader.GetInt64(4);
        mobType.BodyType = (uint)reader.GetInt64(5);
        mobType.Size = (float)reader.GetDouble(6);
        mobType.WalkSpeed = (float)reader.GetDouble(7);
        mobType.RunSpeed = (float)reader.GetDouble(8);
        mobType.LevelMin = (ushort)reader.GetInt64(9);
        mobType.LevelMax = (ushort)reader.GetInt64(10);
        mobType.FirstSeen = ParseTimestamp(reader.GetString(11), mobType.Id, "first_seen");
        mobType.LastSeen = ParseTimestamp(reader.GetString(12), mobType.Id, "last_seen");
        mobType.Sightings = (uint)reader.GetInt64(13);

        mobType.HitSize.Count = (uint)reader.GetInt64(14);
        mobType.HitSize.Sum = reader.GetDouble(15);
        mobType.HitSize.SumSquares = reader.GetDouble(16);
        mobType.HitSize.Min = reader.GetDouble(17);
        mobType.HitSize.Max = reader.GetDouble(18);

        mobType.DamageRate.Count = (uint)reader.GetInt64(19);
        mobType.DamageRate.Sum = reader.GetDouble(20);
        mobType.DamageRate.SumSquares = reader.GetDouble(21);
        mobType.DamageRate.Min = reader.GetDouble(22);
        mobType.DamageRate.Max = reader.GetDouble(23);

        mobType.FightTimeSeconds.Count = (uint)reader.GetInt64(24);
        mobType.FightTimeSeconds.Sum = reader.GetDouble(25);
        mobType.FightTimeSeconds.SumSquares = reader.GetDouble(26);
        mobType.FightTimeSeconds.Min = reader.GetDouble(27);
        mobType.FightTimeSeconds.Max = reader.GetDouble(28);

        mobType.MaxHp.Count = (uint)reader.GetInt64(29);
        mobType.MaxHp.Sum = reader.GetDouble(30);
        mobType.MaxHp.SumSquares = reader.GetDouble(31);
        mobType.MaxHp.Min = reader.GetDouble(32);
        mobType.MaxHp.Max = reader.GetDouble(33);

        mobType.ManaPool.Count = (uint)reader.GetInt64(34);
        mobType.ManaPool.Sum = reader.GetDouble(35);
        mobType.ManaPool.SumSquares = reader.GetDouble(36);
        mobType.ManaPool.Min = reader.GetDouble(37);
        mobType.ManaPool.Max = reader.GetDouble(38);

        mobType.SpellsCast = (uint)reader.GetInt64(39);
        mobType.Wins = (uint)reader.GetInt64(40);
        mobType.Losses = (uint)reader.GetInt64(41);

        return mobType;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ParseTimestamp
    //
    // Converts ISO 8601 text from a MobTypes timestamp column to a DateTime.  Text that does not parse is
    // logged at Warn and yields DateTime.MinValue.
    //
    // text:    The stored timestamp text.
    // id:      The row's MobId, for the log message.
    // column:  The column name, for the log message.
    //
    // Returns the parsed DateTime, or DateTime.MinValue when the text does not parse.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static DateTime ParseTimestamp(string text, MobId id, string column)
    {
        DateTime value = DateTime.MinValue;
        if (DateTime.TryParse(text, null, System.Globalization.DateTimeStyles.RoundtripKind, out value) == false)
        {
            DebugLog.Write(LogChannel.Database, "MobTypeGateway.ParseTimestamp: id=" + id + " " + column + "='"
                + text + "' does not parse, using MinValue.", LogLevel.Warn);
            return DateTime.MinValue;
        }

        return value;
    }
}

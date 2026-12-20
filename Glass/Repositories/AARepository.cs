using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Data.Reference;
using Microsoft.Data.Sqlite;
using System.Diagnostics.CodeAnalysis;

namespace Glass.Data.Repositories;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// AARepository
//
// In-memory repository of alternate advancement ability records and their effects, keyed by AA id.
// Each record describes one rank of an ability.  The records are read from the AARecords and AAEffects
// tables when the instance is created.  A stored record is cached, and is written to those tables
// when world data writes are enabled.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class AARepository
{
    private static AARepository? _instance = null;
    private readonly Dictionary<AAId, AARecord> _recordsById;
    private readonly HashSet<AAId> _estimatesReported;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Instance
    //
    // Lazy singleton accessor.  The instance is created on first access.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static AARepository Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new AARepository();
            }
            return _instance;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // AARepository
    //
    // Private constructor.  Creates the record cache and fills it from the AARecords and AAEffects tables.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private AARepository()
    {
        _recordsById = new Dictionary<AAId, AARecord>();
        _estimatesReported = new HashSet<AAId>();

        LoadRecords();
        DebugLog.Write(LogChannel.Database, "AARepository: singleton instance created with " + _recordsById.Count +
            " records cached.", LogLevel.Trace);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // LoadRecords
    //
    // Fills the record cache from the database.  Any records already cached are discarded.  The ids of
    // all AARecords rows are read first, then each ability and its effects are read and cached under
    // the ability's id.  An id whose row cannot be read is not cached.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void LoadRecords()
    {
        _recordsById.Clear();

        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        List<AAId> ids = new List<AAId>();
        using (SqliteCommand idCmd = conn.CreateCommand())
        {
            idCmd.CommandText = "SELECT id FROM AARecords ORDER BY id";

            using SqliteDataReader idReader = idCmd.ExecuteReader();
            while (idReader.Read())
            {
                ids.Add((AAId)(uint)idReader.GetInt64(0));
            }
        }
        DebugLog.Write(LogChannel.Database, "AARepository.LoadRecords: found " + ids.Count + " AARecords rows.",
            LogLevel.Trace);

        uint unreadable = 0;
        foreach (AAId id in ids)
        {
            AARecord? record = ReadRecord(conn, null, id);
            if (record == null)
            {
                unreadable++;
                DebugLog.Write(LogChannel.Database, "AARepository.LoadRecords: AA " + id +
                    " was listed but could not be read; not cached.", LogLevel.Warn);
                continue;
            }

            _recordsById[id] = record;
        }

        DebugLog.Write(LogChannel.Database, "AARepository.LoadRecords: cached " + _recordsById.Count + " records, " +
            unreadable + " could not be read.", LogLevel.Trace);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // LookupRecord
    //
    // Looks up one ability in the record cache.  The database is not read.
    //
    // id:  The ability to look up.
    //
    // Returns the cached ability, or null when the id is AAId.None or no cached record has that id.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public AARecord? LookupRecord(AAId id)
    {
        if (!id.Exists)
        {
            DebugLog.Write(LogChannel.Database, "AARepository.LookupRecord: called with no id.", LogLevel.Warn);
            return null;
        }

        if (!_recordsById.TryGetValue(id, out AARecord? record))
        {
            DebugLog.Write(LogChannel.Database, "AARepository.LookupRecord: AA " + id + " is not cached.",
                LogLevel.Trace);
            return null;
        }

        DebugLog.Write(LogChannel.Database, "AARepository.LookupRecord: found AA " + id + " '" + record.Name +
            "' in the cache.", LogLevel.Trace);
        return record;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ReadRecord
    //
    // Reads one ability and its effects through an open connection.  The effects are returned in slot
    // order.
    //
    // conn:  The open connection to read through.
    // tx:    The transaction the reads belong to, or null when there is none.
    // id:    The ability to read.
    //
    // Returns the ability, or null when no row has that id.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private AARecord? ReadRecord(SqliteConnection conn, SqliteTransaction? tx, AAId id)
    {
        AARecord record = new AARecord();

        using (SqliteCommand recordCmd = conn.CreateCommand())
        {
            recordCmd.Transaction = tx;
            recordCmd.CommandText = @"
                SELECT name, description, required_level, cost, alt_activate, spell_id, rank, previous_rank_id,
                       next_rank_id, total_ranks, points_spent, cooldown, timer
                FROM AARecords
                WHERE id = @id";
            recordCmd.Parameters.AddWithValue("@id", id.Value);

            using SqliteDataReader recordReader = recordCmd.ExecuteReader();
            if (!recordReader.Read())
            {
                DebugLog.Write(LogChannel.Database, "AAGateway.ReadRecord: no row for AA " + id + ".",
                    LogLevel.Trace);
                return null;
            }

            record.Id = id;
            record.Name = recordReader.GetString(0);
            record.Description = recordReader.GetString(1);
            record.RequiredLevel = (uint)recordReader.GetInt64(2);
            record.Cost = (uint)recordReader.GetInt64(3);
            record.AltActivate = (uint)recordReader.GetInt64(4);
            record.SpellId = (SpellId)unchecked((uint)recordReader.GetInt64(5));
            record.Rank = (uint)recordReader.GetInt64(6);
            record.PreviousRankId = (AAId)(uint)recordReader.GetInt64(7);
            record.NextRankId = (AAId)(uint)recordReader.GetInt64(8);
            record.TotalRanks = (uint)recordReader.GetInt64(9);
            record.PointsSpent = (uint)recordReader.GetInt64(10);
            record.Cooldown = (uint)recordReader.GetInt64(11);
            record.Timer = (uint)recordReader.GetInt64(12);
        }

        using (SqliteCommand effectCmd = conn.CreateCommand())
        {
            effectCmd.Transaction = tx;
            effectCmd.CommandText = @"
                SELECT slot, spa, base, unknown_1, unknown_2, unknown_3
                FROM AAEffects
                WHERE aa_id = @aa_id
                ORDER BY slot";
            effectCmd.Parameters.AddWithValue("@aa_id", id.Value);

            using SqliteDataReader effectReader = effectCmd.ExecuteReader();
            while (effectReader.Read())
            {
                AAEffect effect = new AAEffect();
                effect.Slot = (uint)effectReader.GetInt64(0);
                effect.Spa = (SPAId)effectReader.GetInt32(1);
                effect.Base = effectReader.GetInt32(2);
                effect.Unknown_1 = (uint)effectReader.GetInt64(3);
                effect.Unknown_2 = (uint)effectReader.GetInt64(4);
                effect.Unknown_3 = (uint)effectReader.GetInt64(5);
                record.Effects.Add(effect);
            }
        }

        DebugLog.Write(LogChannel.Database, "AAGateway.ReadRecord: read AA " + id + " '" + record.Name +
            "' with " + record.Effects.Count + " effects.", LogLevel.Trace);
        return record;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // WriteRecord
    //
    // Writes one ability and its effects through an open connection.  The AARecords row is inserted, or
    // updated in place when a row with the same id exists.  The ability's existing AAEffects rows are
    // deleted and one row is inserted for each of its current effects.
    //
    // conn:    The open connection to write through.
    // tx:      The transaction the writes belong to.
    // record:  The ability to write.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void WriteRecord(SqliteConnection conn, SqliteTransaction tx, AARecord record)
    {
        using (SqliteCommand recordCmd = conn.CreateCommand())
        {
            recordCmd.Transaction = tx;
            recordCmd.CommandText = @"
                INSERT INTO AARecords (id, name, description, required_level, cost, alt_activate, spell_id, rank,
                    previous_rank_id, next_rank_id, total_ranks, points_spent, cooldown, timer)
                VALUES (@id, @name, @description, @required_level, @cost, @alt_activate, @spell_id, @rank,
                    @previous_rank_id, @next_rank_id, @total_ranks, @points_spent, @cooldown, @timer)
                ON CONFLICT(id) DO UPDATE SET
                    name = excluded.name,
                    description = excluded.description,
                    required_level = excluded.required_level,
                    cost = excluded.cost,
                    alt_activate = excluded.alt_activate,
                    spell_id = excluded.spell_id,
                    rank = excluded.rank,
                    previous_rank_id = excluded.previous_rank_id,
                    next_rank_id = excluded.next_rank_id,
                    total_ranks = excluded.total_ranks,
                    points_spent = excluded.points_spent,
                    cooldown = excluded.cooldown,
                    timer = excluded.timer";

            recordCmd.Parameters.AddWithValue("@id", record.Id.Value);
            recordCmd.Parameters.AddWithValue("@name", record.Name);
            recordCmd.Parameters.AddWithValue("@description", record.Description);
            recordCmd.Parameters.AddWithValue("@required_level", record.RequiredLevel);
            recordCmd.Parameters.AddWithValue("@cost", record.Cost);
            recordCmd.Parameters.AddWithValue("@alt_activate", record.AltActivate);
            recordCmd.Parameters.AddWithValue("@spell_id", unchecked((int)record.SpellId.Value));
            recordCmd.Parameters.AddWithValue("@rank", record.Rank);
            recordCmd.Parameters.AddWithValue("@previous_rank_id", record.PreviousRankId.Value);
            recordCmd.Parameters.AddWithValue("@next_rank_id", record.NextRankId.Value);
            recordCmd.Parameters.AddWithValue("@total_ranks", record.TotalRanks);
            recordCmd.Parameters.AddWithValue("@points_spent", record.PointsSpent);
            recordCmd.Parameters.AddWithValue("@cooldown", record.Cooldown);
            recordCmd.Parameters.AddWithValue("@timer", record.Timer);
            recordCmd.ExecuteNonQuery();
        }
        DebugLog.Write(LogChannel.Database, "AAGateway.WriteRecord: wrote AARecords row for AA " + record.Id +
            " '" + record.Name + "'.", LogLevel.Trace);

        using (SqliteCommand deleteCmd = conn.CreateCommand())
        {
            deleteCmd.Transaction = tx;
            deleteCmd.CommandText = "DELETE FROM AAEffects WHERE aa_id = @aa_id";
            deleteCmd.Parameters.AddWithValue("@aa_id", record.Id.Value);
            int deleted = deleteCmd.ExecuteNonQuery();
            DebugLog.Write(LogChannel.Database, "AAGateway.WriteRecord: deleted " + deleted +
                " AAEffects rows for AA " + record.Id + ".", LogLevel.Trace);
        }

        using (SqliteCommand effectCmd = conn.CreateCommand())
        {
            effectCmd.Transaction = tx;
            effectCmd.CommandText = @"
                INSERT INTO AAEffects (aa_id, slot, spa, base, unknown_1, unknown_2, unknown_3)
                VALUES (@aa_id, @slot, @spa, @base, @unknown_1, @unknown_2, @unknown_3)";
            effectCmd.Parameters.AddWithValue("@aa_id", record.Id.Value);
            SqliteParameter slotParam = effectCmd.Parameters.Add("@slot", SqliteType.Integer);
            SqliteParameter spaParam = effectCmd.Parameters.Add("@spa", SqliteType.Integer);
            SqliteParameter baseParam = effectCmd.Parameters.Add("@base", SqliteType.Integer);
            SqliteParameter unknown1Param = effectCmd.Parameters.Add("@unknown_1", SqliteType.Integer);
            SqliteParameter unknown2Param = effectCmd.Parameters.Add("@unknown_2", SqliteType.Integer);
            SqliteParameter unknown3Param = effectCmd.Parameters.Add("@unknown_3", SqliteType.Integer);

            foreach (AAEffect effect in record.Effects)
            {
                slotParam.Value = effect.Slot;
                spaParam.Value = (int)effect.Spa;
                baseParam.Value = effect.Base;
                unknown1Param.Value = effect.Unknown_1;
                unknown2Param.Value = effect.Unknown_2;
                unknown3Param.Value = effect.Unknown_3;
                effectCmd.ExecuteNonQuery();
            }
        }
        DebugLog.Write(LogChannel.Database, "AAGateway.WriteRecord: inserted " + record.Effects.Count +
            " AAEffects rows for AA " + record.Id + ".", LogLevel.Trace);
    }

   
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Store
    //
    // Stores one ability.  An ability without an identifier is rejected.  When the record cache holds an
    // ability with the same id and the same values, nothing is done.  Otherwise the ability is written to
    // the AARecords and AAEffects tables in one transaction and then placed in the record cache,
    // replacing a cached ability with the same id.  When world data writes are disabled, the ability is
    // cached but not written.  A failed write rolls the transaction back, leaves the record cache
    // unchanged, and rethrows.
    //
    // record:  The ability to store.  Its Id must exist.
    //
    // Returns true if the ability was written to the tables, false if it was rejected, was already
    // cached with the same values, or world data writes are disabled.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool Store(AARecord record)
    {
        if (!record.Id.Exists)
        {
            DebugLog.Write(LogChannel.Database, "AARepository.Store: ability '" + record.Name +
                "' has no id; not stored.", LogLevel.Warn);
            return false;
        }

        if (_recordsById.TryGetValue(record.Id, out AARecord? held))
        {
            if (SameValues(held, record))
            {
                DebugLog.Write(LogChannel.Database, "AARepository.Store: AA " + record.Id + " '" + record.Name +
                    "' already cached with the same values; nothing done.", LogLevel.Trace);
                return false;
            }

            DebugLog.Write(LogChannel.Database, "AARepository.Store: AA " + record.Id + " '" + record.Name +
                "' differs from the cached copy; replacing.", LogLevel.Trace);
        }
        else
        {
            DebugLog.Write(LogChannel.Database, "AARepository.Store: AA " + record.Id + " '" + record.Name +
                "' is not cached; adding.", LogLevel.Trace);
        }

        bool written = false;
        if (Database.WorldWritesEnabled)
        {
            using SqliteConnection conn = Database.Instance.Connect();
            conn.Open();

            using SqliteTransaction tx = conn.BeginTransaction();
            try
            {
                WriteRecord(conn, tx, record);
                tx.Commit();
                written = true;
                DebugLog.Write(LogChannel.Database, "AARepository.Store: committed AA " + record.Id + ".",
                    LogLevel.Trace);
            }
            catch (Exception ex)
            {
                tx.Rollback();
                DebugLog.Write(LogChannel.Database, "AARepository.Store: write of AA " + record.Id +
                    " failed, transaction rolled back: " + ex.Message, LogLevel.Error);
                throw;
            }
        }
        else
        {
            DebugLog.Write(LogChannel.Database, "AARepository.Store: world writes disabled, AA " + record.Id +
                " not written.", LogLevel.Trace);
        }

        _recordsById[record.Id] = record;
        DebugLog.Write(LogChannel.Database, "AARepository.Store: cached AA " + record.Id + " '" + record.Name +
            "', written " + written + ", cache now holds " + _recordsById.Count + ".", LogLevel.Trace);
        return written;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // FindCurrentRank
    //
    // Finds the rank of an ability that is in effect for a character of a given level.  Starting at the
    // owned rank, the previous rank is taken for as long as the rank's required level is above the given
    // level.  When a previous rank is needed but is not in the record cache, the lowest rank reached is
    // returned as an estimate.  The first estimate for an owned id is logged as a warning and later ones
    // as trace.  Only the record cache is consulted.
    //
    // ownedId:  The AA id of the rank the character owns.
    // level:    The character's level.
    // record:   Receives the rank in effect, or the estimate, or null when there is none.
    // exact:    Receives true when the answer is certain: the returned rank is usable at the given level,
    //           or the first rank of the ability is above the given level.  Receives false when the
    //           returned rank is an estimate, or when nothing is known about the owned id.
    //
    // Returns true if a record was returned, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool FindCurrentRank(AAId ownedId, uint level, [NotNullWhen(true)] out AARecord? record, out bool exact)
    {
        record = null;
        exact = false;

        if (!ownedId.Exists)
        {
            DebugLog.Write(LogChannel.Database, "AARepository.FindCurrentRank: called with no id.", LogLevel.Warn);
            return false;
        }

        if (!_recordsById.TryGetValue(ownedId, out AARecord? current))
        {
            LogLevel severity = _estimatesReported.Add(ownedId) ? LogLevel.Warn : LogLevel.Trace;
            DebugLog.Write(LogChannel.Database, "AARepository.FindCurrentRank: owned AA " + ownedId +
                " is not cached; nothing is known about it.", severity);
            return false;
        }

        uint steps = 0;
        while (current.RequiredLevel > level)
        {
            AAId previousId = current.PreviousRankId;
            if (!previousId.Exists)
            {
                exact = true;
                DebugLog.Write(LogChannel.Database, "AARepository.FindCurrentRank: owned AA " + ownedId + ", first rank AA " +
                    current.Id + " '" + current.Name + "' requires level " + current.RequiredLevel + ", above level " +
                    level + "; no rank in effect.", LogLevel.Trace);
                return false;
            }

            if (steps >= _recordsById.Count)
            {
                record = current;
                DebugLog.Write(LogChannel.Database, "AARepository.FindCurrentRank: owned AA " + ownedId + ", stopped after " +
                    steps + " steps at AA " + current.Id + "; the previous rank ids form a loop.  Returning rank " +
                    current.Rank + " as an estimate.", LogLevel.Error);
                return true;
            }

            if (!_recordsById.TryGetValue(previousId, out AARecord? previous))
            {
                record = current;
                LogLevel severity = _estimatesReported.Add(ownedId) ? LogLevel.Warn : LogLevel.Trace;
                DebugLog.Write(LogChannel.Database, "AARepository.FindCurrentRank: owned AA " + ownedId + ", AA " + current.Id +
                    " '" + current.Name + "' rank " + current.Rank + " requires level " + current.RequiredLevel +
                    ", above level " + level + ", and previous rank AA " + previousId +
                    " is not cached.  Returning rank " + current.Rank + " as an estimate.", severity);
                return true;
            }

            DebugLog.Write(LogChannel.Database, "AARepository.FindCurrentRank: owned AA " + ownedId + ", AA " + current.Id +
                " rank " + current.Rank + " requires level " + current.RequiredLevel + ", above level " + level +
                "; backing off to AA " + previousId + ".", LogLevel.Trace);
            current = previous;
            steps++;
        }

        record = current;
        exact = true;
        DebugLog.Write(LogChannel.Database, "AARepository.FindCurrentRank: owned AA " + ownedId + ", AA " + current.Id + " '" +
            current.Name + "' rank " + current.Rank + " is in effect at level " + level + " after " + steps +
            " steps back.", LogLevel.Trace);
        return true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SameValues
    //
    // Compares two abilities value by value, including their effects in order.  Needed to update stale AA records.
    //
    // first:   One ability.
    // second:  The other ability.
    //
    // Returns true when every value of the two abilities matches.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static bool SameValues(AARecord first, AARecord second)
    {
        if ((first.Id != second.Id) ||
            (first.Name != second.Name) ||
            (first.Description != second.Description) ||
            (first.RequiredLevel != second.RequiredLevel) ||
            (first.Cost != second.Cost) ||
            (first.AltActivate != second.AltActivate) ||
            (first.SpellId != second.SpellId) ||
            (first.Rank != second.Rank) ||
            (first.PreviousRankId != second.PreviousRankId) ||
            (first.NextRankId != second.NextRankId) ||
            (first.TotalRanks != second.TotalRanks) ||
            (first.PointsSpent != second.PointsSpent) ||
            (first.Cooldown != second.Cooldown) ||
            (first.Timer != second.Timer))
        {
            DebugLog.Write(LogChannel.Database, "AAGateway.SameValues: AA " + first.Id + " and AA " + second.Id +
                " differ in the record values.", LogLevel.Trace);
            return false;
        }

        if (first.Effects.Count != second.Effects.Count)
        {
            DebugLog.Write(LogChannel.Database, "AAGateway.SameValues: AA " + first.Id + " effect count differs, " +
                first.Effects.Count + " and " + second.Effects.Count + ".", LogLevel.Trace);
            return false;
        }

        for (int index = 0; index < first.Effects.Count; index++)
        {
            AAEffect firstEffect = first.Effects[index];
            AAEffect secondEffect = second.Effects[index];

            if ((firstEffect.Slot != secondEffect.Slot) ||
                (firstEffect.Spa != secondEffect.Spa) ||
                (firstEffect.Base != secondEffect.Base) ||
                (firstEffect.Unknown_1 != secondEffect.Unknown_1) ||
                (firstEffect.Unknown_2 != secondEffect.Unknown_2) ||
                (firstEffect.Unknown_3 != secondEffect.Unknown_3))
            {
                DebugLog.Write(LogChannel.Database, "AAGateway.SameValues: AA " + first.Id +
                    " differs at effect index " + index + ".", LogLevel.Trace);
                return false;
            }
        }

        DebugLog.Write(LogChannel.Database, "AAGateway.SameValues: AA " + first.Id + " matches.", LogLevel.Trace);
        return true;
    }
}
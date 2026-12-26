using Glass.Core;
using Glass.Core.Logging;
using Glass.Data;
using Glass.Data.Models;
using Glass.World;
using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;


namespace Glass.Data.Repositories;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// CharacterRepository
//
// Loads and caches all characters from the database on construction.
// All public methods operate against the in-memory cache.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class CharacterRepository
{
    private static CharacterRepository? _instance = null;
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private readonly List<Character> _characters;
    private readonly Dictionary<DatabaseId, Character> _charactersByDatabaseId;
    private readonly Dictionary<CharacterId, Character> _charactersByCharacterId;
    private readonly Dictionary<string, CharacterId> _characterIdsByName;
    private readonly Dictionary<EntityId, Character> _charactersByEntityId;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Instance
    //
    // Lazy singleton accessor. The instance is created on first access with empty caches;
    // no database work is performed by the constructor.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static CharacterRepository Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new CharacterRepository();
            }
            return _instance;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // CharacterRepository
    //
    // Private constructor. Initializes empty caches. Does no database work.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private CharacterRepository()
    {
        _characters = new List<Character>();
        _charactersByCharacterId = new Dictionary<CharacterId, Character>();
        _characterIdsByName = new Dictionary<string, CharacterId>(StringComparer.OrdinalIgnoreCase);
        _charactersByDatabaseId = new Dictionary<DatabaseId, Character>();
        _charactersByEntityId = new Dictionary<EntityId, Character>();

        DebugLog.Write(LogChannel.Database, "CharacterRepository: singleton instance created with empty caches.", defaultLoglevel);
    }

    // Returns all cached characters.
    public IReadOnlyList<Character> GetAll() => _characters.AsReadOnly();

    // Returns all characters belonging to the given account.
    public IReadOnlyList<Character> GetByAccount(int accountId) =>
        _characters.Where(c => c.AccountId == accountId).ToList().AsReadOnly();

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Load
    //
    // Loads characters from the database into the cache, one character at a time.  Idempotent: characters already
    // cached are skipped, not re-read or duplicated.
    //
    // Cold path. Two usage modes:
    //   - Load(null) or Load() : loads all characters in the Characters table.
    //   - Load(idList)         : loads only the characters with the given ids.
    //
    // databaseIds:  Optional list of Character IDs to load. If null, all characters are loaded.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Load(List<DatabaseId>? databaseIds = null)
    {
        // Resolve the full id list when no list was supplied.
        if (databaseIds == null)
        {
            databaseIds = new List<DatabaseId>();

            using SqliteConnection conn = Database.Instance.Connect();
            conn.Open();

            using SqliteCommand idsCmd = conn.CreateCommand();
            idsCmd.CommandText = "SELECT id FROM Characters";
            using SqliteDataReader idsReader = idsCmd.ExecuteReader();
            while (idsReader.Read())
            {
                databaseIds.Add((DatabaseId)(uint)idsReader.GetInt32(0));
            }

            DebugLog.Write(LogChannel.Database, "CharacterRepository.Load: no id list given, " + databaseIds.Count
                + " ids in Characters.", defaultLoglevel);
        }

        foreach (DatabaseId databaseId in databaseIds)
        {
            LoadById(databaseId);
        }

        DebugLog.Write(LogChannel.Database, "CharacterRepository.Load: processed " + databaseIds.Count
            + " ids, " + _characters.Count + " characters cached.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // LoadById
    //
    // Reads the character row with the given database id and adds the character to the cache: the character list,
    // the dictionaries keyed by database id, by EntityId when he has one, and by character id and name when he has a
    // character id.  His spells are loaded with him.  A character already cached is not read again.
    //
    // databaseId:  The database id (Characters.id) of the character.
    //
    // Returns the cached character, or null when the database has no row with that id.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private Character? LoadById(DatabaseId databaseId)
    {
        if (_charactersByDatabaseId.TryGetValue(databaseId, out Character? cached))
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.LoadById: databaseId=" + databaseId
                + " already cached as '" + cached.Name + "'.", defaultLoglevel);
            return cached;
        }

        Character? character = null;
        {
            using SqliteConnection conn = Database.Instance.Connect();
            conn.Open();

            using SqliteCommand cmd = conn.CreateCommand();
            cmd.CommandText = @"
            SELECT id, name, class, account_id, progression, server,
                   level, practice_points, max_hp, max_mana,
                   strength, stamina, charisma, dexterity,
                   intelligence, agility, wisdom,
                   platinum, gold, silver, copper, current_zone,
                   character_id, last_observed, current_hp, current_mana,
                   x_position, y_position, z_position, heading_degrees, race, effective_run_speed
            FROM Characters
            WHERE id = @id";
            cmd.Parameters.AddWithValue("@id", databaseId.Value);

            using SqliteDataReader reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                character = ReadCharacterRow(reader);
            }
        }

        if (character == null)
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.LoadById: no database row for databaseId="
                + databaseId + ", nothing loaded.", defaultLoglevel);
            return null;
        }

        CharacterSpellGateway.Instance.LoadSpells(character);
        CharacterSkillGateway.Instance.StoreSkills(character);
        _characters.Add(character);
        _charactersByDatabaseId[character.DatabaseId] = character;

        if (character.EntityId.Exists)
        {
            _charactersByEntityId[character.EntityId] = character;
        }
        else
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.LoadById: '" + character.Name
                + "' has no entityId, not added to the dictionary keyed by EntityId.", LogLevel.Warn);
        }

        DebugLog.Write(LogChannel.Database, "CharacterRepository.LoadById: loaded '" + character.Name
            + "' databaseId=" + character.DatabaseId + ".", defaultLoglevel);

        if (character.CharacterId.Exists)
        {
            if (_charactersByCharacterId.TryGetValue(character.CharacterId, out Character? existing))
            {
                DebugLog.Write(LogChannel.Database, "CharacterRepository.LoadById: characterId="
                    + character.CharacterId + " is already indexed for '" + existing.Name
                    + "', replacing it with '" + character.Name + "'", LogLevel.Warn);
            }

            _charactersByCharacterId[character.CharacterId] = character;
            _characterIdsByName[character.Name] = character.CharacterId;

            DebugLog.Write(LogChannel.Database, "CharacterRepository.LoadById: indexed '" + character.Name
                + "' by characterId=" + character.CharacterId, defaultLoglevel);
        }
        else
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.LoadById: '" + character.Name
                + "' has no character id, not indexed by character id", defaultLoglevel);
        }

        return character;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // LoadCharacter
    //
    // Returns the character with the given name on the given server, loading him from the database into the cache
    // when he is not already cached.  Names and servers are compared without regard to letter case.  No row is
    // created; when the database has no such character, nothing is loaded.
    //
    // server:  The server the character is on.
    // name:    The character name.
    //
    // Returns the cached character, or null when the database has no character with that name on that server.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public Character? LoadCharacter(string server, string name)
    {
        Character? cached = _characters.FirstOrDefault(c =>
            string.Equals(c.Server, server, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

        if (cached != null)
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.LoadCharacter: '" + name + "' on '" + server
                + "' already cached, databaseId=" + cached.DatabaseId + ".", defaultLoglevel);
            return cached;
        }

        object? result;
        {
            using SqliteConnection conn = Database.Instance.Connect();
            conn.Open();

            using SqliteCommand cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id FROM Characters WHERE name = @name COLLATE NOCASE AND server = @server COLLATE NOCASE";
            cmd.Parameters.AddWithValue("@name", name);
            cmd.Parameters.AddWithValue("@server", server);
            result = cmd.ExecuteScalar();
        }

        if (result == null)
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.LoadCharacter: no database row for '" + name
                + "' on '" + server + "', nothing loaded.", defaultLoglevel);
            return null;
        }

        DatabaseId databaseId = (DatabaseId)Convert.ToUInt32(result);
        DebugLog.Write(LogChannel.Database, "CharacterRepository.LoadCharacter: '" + name + "' on '" + server
            + "' is databaseId=" + databaseId + ", loading.", defaultLoglevel);

        return LoadById(databaseId);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // LoadByCharacterId
    //
    // Returns the character with the given server assigned character id, loading him from the database into the cache
    // when he is not already cached.  No server is needed, since character ids are taken to be unique across servers.
    // No row is created; when the database has no character with that id, nothing is loaded.
    //
    // characterId:  The server assigned persistent character id.
    //
    // Returns the cached character, or null when the id is None or the database has no character with that id.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public Character? LoadByCharacterId(CharacterId characterId)
    {
        if (characterId.Exists == false)
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.LoadByCharacterId: characterId is None, nothing "
                + "loaded.", LogLevel.Warn);
            return null;
        }

        if (_charactersByCharacterId.TryGetValue(characterId, out Character? cached))
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.LoadByCharacterId: characterId=" + characterId
                + " already cached as '" + cached.Name + "', databaseId=" + cached.DatabaseId + ".", defaultLoglevel);
            return cached;
        }

        object? result;
        {
            using SqliteConnection conn = Database.Instance.Connect();
            conn.Open();

            using SqliteCommand cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id FROM Characters WHERE character_id = @characterId";
            cmd.Parameters.AddWithValue("@characterId", characterId.Value);
            result = cmd.ExecuteScalar();
        }

        if (result == null)
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.LoadByCharacterId: no database row for characterId="
                + characterId + ", nothing loaded.", defaultLoglevel);
            return null;
        }

        DatabaseId databaseId = (DatabaseId)Convert.ToUInt32(result);
        DebugLog.Write(LogChannel.Database, "CharacterRepository.LoadByCharacterId: characterId=" + characterId
            + " is databaseId=" + databaseId + ", loading.", defaultLoglevel);

        return LoadById(databaseId);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ReadCharacterRow
    //
    // Builds a Character from the current row of the supplied SqliteDataReader. The reader is expected
    // to have been opened with the canonical SELECT used by Load. Caller is responsible for
    // advancing the reader (this method does not call Read()).
    //
    // Persisted fields are populated from the reader. Ephemeral fields (SpawnId) remain None.  The character
    // is issued a new Character EntityId for this run.
    //
    // reader:  The reader positioned on a row to convert.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private Character ReadCharacterRow(SqliteDataReader reader)
    {
        Character character = new Character
        {
            DatabaseId = (DatabaseId) (uint) reader.GetInt32(0),
            Name = reader.GetString(1),
            Class = (EQClass)reader.GetInt32(2),
            AccountId = reader.GetInt32(3),
            Progression = reader.GetInt32(4) != 0,
            Server = reader.GetString(5),

            Level = reader.IsDBNull(6) ? null : (uint?)reader.GetInt32(6),
            PracticePoints = reader.IsDBNull(7) ? null : (uint?)reader.GetInt32(7),
            MaxHP = reader.IsDBNull(8) ? 0UL : (ulong)reader.GetInt64(8),
            MaxMana = reader.IsDBNull(9) ? null : (uint?)reader.GetInt32(9),

            Strength = reader.IsDBNull(10) ? null : (uint?)reader.GetInt32(10),
            Stamina = reader.IsDBNull(11) ? null : (uint?)reader.GetInt32(11),
            Charisma = reader.IsDBNull(12) ? null : (uint?)reader.GetInt32(12),
            Dexterity = reader.IsDBNull(13) ? null : (uint?)reader.GetInt32(13),
            Intelligence = reader.IsDBNull(14) ? null : (uint?)reader.GetInt32(14),
            Agility = reader.IsDBNull(15) ? null : (uint?)reader.GetInt32(15),
            Wisdom = reader.IsDBNull(16) ? null : (uint?)reader.GetInt32(16),

            Platinum = reader.IsDBNull(17) ? null : (ulong?)reader.GetInt64(17),
            Gold = reader.IsDBNull(18) ? null : (ulong?)reader.GetInt64(18),
            Silver = reader.IsDBNull(19) ? null : (ulong?)reader.GetInt64(19),
            Copper = reader.IsDBNull(20) ? null : (ulong?)reader.GetInt64(20),

            ZoneId = reader.IsDBNull(21) ? ZoneId.None : (ZoneId) (uint)reader.GetInt32(21),
            CharacterId = reader.IsDBNull(22) ? CharacterId.None : (CharacterId)(uint)reader.GetInt64(22),
            LastObserved = reader.IsDBNull(23) ? null : DateTime.ParseExact(reader.GetString(23),
                "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
            CurrentHP = reader.IsDBNull(24) ? 0L : reader.GetInt64(24),
            CurrentMana = reader.IsDBNull(25) ? null : (uint?)reader.GetInt32(25),

            CurrentPosition = (reader.IsDBNull(26) || reader.IsDBNull(27) || reader.IsDBNull(28)) ? null
                : new Position((float)reader.GetDouble(26), (float)reader.GetDouble(27), (float)reader.GetDouble(28)),

            Heading = reader.IsDBNull(29) ? null : (float?)reader.GetDouble(29),
            Race = reader.IsDBNull(30) ? null : (EQRace?)reader.GetInt32(30),
            EffectiveRunSpeed = reader.IsDBNull(31) ? null : (float?)reader.GetDouble(31),

            EntityId = EntityRepository.Instance.IssueId(EntityType.Character)
        };

        DebugLog.Write(LogChannel.Database, "CharacterRepository.ReadCharacterRow: '" + character.Name
            + "' databaseId=" + character.DatabaseId
            + " hp=" + (character.MaxHP != 0 ? character.CurrentHP + "/" + character.MaxHP : "null")
            + " mana=" + (character.CurrentMana?.ToString() ?? "null") + "/" + (character.MaxMana?.ToString() ?? "null")
            + " zone=" + character.ZoneId
            + " position=" + (character.CurrentPosition == null ? "null"
                : character.CurrentPosition.X + "," + character.CurrentPosition.Y + "," + character.CurrentPosition.Z)
             + " heading=" + (character.Heading?.ToString() ?? "null")
            + " race=" + (character.Race?.ToDisplayString() ?? "null")
            + " effectiveRunSpeed=" + (character.EffectiveRunSpeed?.ToString() ?? "null"), defaultLoglevel);

        return character;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Add
    //
    // Inserts a new character into the database and updates the in-memory cache.  Note that most fields
    // are initially null and will be set via the network.    
    // A character with no EntityId is issued a new Character EntityId for this run.  Every added character that
    // has an EntityId is also added to the dictionary keyed by EntityId.
    //
    // character:  The character to add.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public void Add(Character character)
    {
        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO Characters (name, class, account_id, server, progression) VALUES (@name, @class, @accountId, @server, @progression); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("@name", character.Name);
        cmd.Parameters.AddWithValue("@class", (int)character.Class);
        cmd.Parameters.AddWithValue("@accountId", character.AccountId);
        cmd.Parameters.AddWithValue("@server", character.Server);
        cmd.Parameters.AddWithValue("@progression", character.Progression ? 1 : 0);

        character.DatabaseId = (DatabaseId) Convert.ToUInt32(cmd.ExecuteScalar());

        if (character.EntityId.Exists == false)
        {
            character.EntityId = EntityRepository.Instance.IssueId(EntityType.Character);
        }
        else
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.Add: '" + character.Name
                + "' already has entityId=" + character.EntityId + ", kept.", defaultLoglevel);
        }

        _characters.Add(character);
        _charactersByDatabaseId[(DatabaseId) (uint) character.DatabaseId] = character;

        if (character.EntityId.Exists)
        {
            _charactersByEntityId[character.EntityId] = character;
        }
        else
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.Add: '" + character.Name
                + "' has no entityId, not added to the dictionary keyed by EntityId.", LogLevel.Warn);
        }

        DebugLog.Write(LogChannel.Database, "CharacterRepository.Add: added character="
            + character.Name + " id=" + character.DatabaseId
            + " server=" + character.Server
            + " class=" + character.Class
            + " accountId=" + character.AccountId, defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Save
    //
    // Persists the cached character's full row to the database, including position, heading, current HP and current
    // mana.  The cache is the source of truth.  When world data writes are disabled, nothing is written and the cached
    // character is left as is.  Current HP is written only when a max HP has been reported, since current HP has no
    // meaning without one.
    //
    // databaseId:  The database id (Characters.id) of the character to save.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Save(DatabaseId databaseId)
    {
        if (Database.WorldWritesEnabled == false)
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.Save: world writes disabled, databaseId="
                + databaseId + " not saved.", defaultLoglevel);
            return;
        }

        if (!_charactersByDatabaseId.TryGetValue(databaseId, out Character? character))
        {
            DebugLog.Write(LogChannel.Database, $"CharacterRepository.Save: databaseId={databaseId} not in cache, ignoring.", LogLevel.Warn);
            return;
        }

        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = @"
            UPDATE Characters SET
                name = @name,
                class = @class,
                account_id = @accountId,
                server = @server,
                progression = @progression,
                level = @level,
                practice_points = @practicePoints,
                max_hp = @maxHp,
                current_hp = @currentHp,
                max_mana = @maxMana,
                current_mana = @currentMana,
                strength = @strength,
                stamina = @stamina,
                charisma = @charisma,
                dexterity = @dexterity,
                intelligence = @intelligence,
                agility = @agility,
                wisdom = @wisdom,
                platinum = @platinum,
                gold = @gold,
                silver = @silver,
                copper = @copper,
                current_zone = @currentZone,
                x_position = @xPosition,
                y_position = @yPosition,
                z_position = @zPosition,
                heading_degrees = @headingDegrees,
                character_id = @characterId,
                last_observed = @lastObserved,
                race = @race,
                effective_run_speed = @effectiveRunSpeed
            WHERE id = @id";

        cmd.Parameters.AddWithValue("@name", character.Name);
        cmd.Parameters.AddWithValue("@class", (int)character.Class);
        cmd.Parameters.AddWithValue("@accountId", character.AccountId);
        cmd.Parameters.AddWithValue("@server", character.Server);
        cmd.Parameters.AddWithValue("@progression", character.Progression ? 1 : 0);

        cmd.Parameters.AddWithValue("@level", character.Level.HasValue ? character.Level.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@practicePoints", character.PracticePoints.HasValue ? character.PracticePoints.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@maxHp", character.MaxHP != 0 ? character.MaxHP : DBNull.Value);
        cmd.Parameters.AddWithValue("@currentHp", character.MaxHP != 0 ? character.CurrentHP : DBNull.Value);
        cmd.Parameters.AddWithValue("@maxMana", character.MaxMana.HasValue ? character.MaxMana.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@currentMana", character.CurrentMana.HasValue ? character.CurrentMana.Value : DBNull.Value);

        cmd.Parameters.AddWithValue("@strength", character.Strength.HasValue ? character.Strength.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@stamina", character.Stamina.HasValue ? character.Stamina.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@charisma", character.Charisma.HasValue ? character.Charisma.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@dexterity", character.Dexterity.HasValue ? character.Dexterity.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@intelligence", character.Intelligence.HasValue ? character.Intelligence.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@agility", character.Agility.HasValue ? character.Agility.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@wisdom", character.Wisdom.HasValue ? character.Wisdom.Value : DBNull.Value);

        cmd.Parameters.AddWithValue("@platinum", character.Platinum.HasValue ? character.Platinum.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@gold", character.Gold.HasValue ? character.Gold.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@silver", character.Silver.HasValue ? character.Silver.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@copper", character.Copper.HasValue ? character.Copper.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@currentZone", character.ZoneId.Exists ? character.ZoneId.Value : DBNull.Value);

        Position? position = character.CurrentPosition;
        cmd.Parameters.AddWithValue("@xPosition", position != null ? position.X : DBNull.Value);
        cmd.Parameters.AddWithValue("@yPosition", position != null ? position.Y : DBNull.Value);
        cmd.Parameters.AddWithValue("@zPosition", position != null ? position.Z : DBNull.Value);
        cmd.Parameters.AddWithValue("@headingDegrees", character.Heading.HasValue ? character.Heading.Value : DBNull.Value);

        cmd.Parameters.AddWithValue("@characterId", character.CharacterId.Exists ? character.CharacterId.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@lastObserved", character.LastObserved.HasValue
            ? character.LastObserved.Value.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)
            : DBNull.Value);
        cmd.Parameters.AddWithValue("@race", character.Race.HasValue ? (int)character.Race.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@effectiveRunSpeed", character.EffectiveRunSpeed.HasValue ? character.EffectiveRunSpeed.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@id", character.DatabaseId.Value);

        cmd.ExecuteNonQuery();
        
        CharacterSpellGateway.Instance.StoreSpells(character);
        CharacterSkillGateway.Instance.StoreSkills(character);

        DebugLog.Write(LogChannel.Database, "CharacterRepository.Save: persisted character record " + character.DatabaseId
            + " name=" + character.Name
            + " class=" + character.Class
            + " level=" + (character.Level?.ToString() ?? "null")
            + " hp=" + (character.MaxHP != 0 ? character.CurrentHP + "/" + character.MaxHP : "null")
            + " mana=" + (character.CurrentMana?.ToString() ?? "null") + "/" + (character.MaxMana?.ToString() ?? "null")
            + " zone=" + character.ZoneId
            + " position=" + (character.CurrentPosition == null ? "null"
                : character.CurrentPosition.X + "," + character.CurrentPosition.Y + "," + character.CurrentPosition.Z)
            + " heading=" + (character.Heading?.ToString() ?? "null")
            + " race=" + (character.Race?.ToDisplayString() ?? "null")
            + " effectiveRunSpeed=" + (character.EffectiveRunSpeed?.ToString() ?? "null")
            + " lastObserved=" + (character.LastObserved?.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) ?? "null"),
            defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetByName
    //
    // Finds the loaded character with the given name.  Names are compared without regard to letter case, since the
    // server can send a name in a case other than the character's own.
    //
    // name:  The character name to look up.
    //
    // Returns the character, or null when no loaded character has that name.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public Character? GetByName(string name)
    {
        Character? character = _characters.FirstOrDefault(c => string.Equals(c.Name, name,
            StringComparison.OrdinalIgnoreCase));

        if (character == null)
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.GetByName: no character named '" + name + "'.",
                defaultLoglevel);
            return null;
        }

        DebugLog.Write(LogChannel.Database, "CharacterRepository.GetByName: '" + name + "' is '" + character.Name
            + "' databaseId=" + character.DatabaseId + ".", defaultLoglevel);
        return character;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetByDatabaseId
    //
    // Returns the cached Character whose row in the Characters table has the given database id.
    //
    // databaseId:  The database id (Characters.id) of the character.
    //
    // Returns:  The cached Character, or null if no cached character has that database id.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public Character? GetByDatabaseId(DatabaseId databaseId)
    {
        if (_charactersByDatabaseId.TryGetValue(databaseId, out Character? character))
        {
            return character;
        }

        DebugLog.Write(LogChannel.Database, "CharacterRepository.GetByDatabaseId: no cached character for databaseId="
            + databaseId, defaultLoglevel);
        return null;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetByCharacterId
    //
    // Returns the cached Character whose row in the Characters table has the given character id.
    //
    // characterId:  The server assigned persistent character id of the character.
    //
    // Returns:  The cached Character, or null if no cached character has that character id.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public Character? GetByCharacterId(CharacterId characterId)
    {
        if (_charactersByCharacterId.TryGetValue(characterId, out Character? character))
        {
            return character;
        }

        DebugLog.Write(LogChannel.Database, "CharacterRepository.GetByCharacterId: no cached character for characterId="
            + characterId, defaultLoglevel);
        return null;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetByEntityId
    //
    // Finds the cached Character with the given EntityId.
    //
    // entityId:  The EntityId of the character.
    //
    // Returns the cached Character, or null when no cached character has that EntityId.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public Character? GetByEntityId(EntityId entityId)
    {
        if (_charactersByEntityId.TryGetValue(entityId, out Character? character))
        {
            return character;
        }

        DebugLog.Write(LogChannel.Database, "CharacterRepository.GetByEntityId: no cached character for entityId="
            + entityId + ".", defaultLoglevel);
        return null;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetZoneSpawn
    //
    // Places the packet's character in its session's zone under a spawn id.  The character's previous placement, read
    // from its current zone and spawn id, is removed from the zone repository first.  The new zone and spawn id are then
    // assigned to the character, placed in the zone repository under the character's EntityId, and recorded on the
    // character for the packet's session.  A packet with no character, or a zone id or spawn id that is None, is
    // rejected and nothing changes.
    //
    // spawnId:   The server assigned spawn id within the zone.
    // metadata:  The packet's metadata, carrying the character and its zone session.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void SetZoneSpawn(SpawnId spawnId, PacketMetadata metadata)
    {
        Character? character = metadata.Character;
        if (character == null)
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.SetZoneSpawn: packet has no character, spawnId="
                + spawnId + " not placed.", LogLevel.Error);
            return;
        }

        ZoneId zoneId = metadata.Session.ZoneId;

        if (zoneId.Exists == false || spawnId.Exists == false)
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.SetZoneSpawn: '" + character.Name + "' zoneId="
                + zoneId + " spawnId=" + spawnId + " is not a valid placement, nothing changed.", LogLevel.Error);
            return;
        }

        if (character.ZoneId.Exists && character.SpawnId.Exists)
        {
            ZoneRepository.Instance.RemovePlacement(character.ZoneId, character.SpawnId, character.EntityId);
            DebugLog.Write(LogChannel.Database, "CharacterRepository.SetZoneSpawn: removed '" + character.Name
                + "' entityId=" + character.EntityId + " from zoneId=" + character.ZoneId + " spawnId="
                + character.SpawnId, LogLevel.Trace);
        }

        character.ZoneId = zoneId;
        character.SpawnId = spawnId;

        if (ZoneRepository.Instance.PlaceEntity(zoneId, spawnId, character.EntityId))
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.SetZoneSpawn: '" + character.Name + "' entityId="
                + character.EntityId + " placed at zoneId=" + zoneId + " spawnId=" + spawnId, LogLevel.Trace);
        }
        else
        {
            DebugLog.Write(LogChannel.Database, "CharacterRepository.SetZoneSpawn: '" + character.Name + "' entityId="
                + character.EntityId + " was not placed at zoneId=" + zoneId + " spawnId=" + spawnId, LogLevel.Warn);
        }

        character.SetZonePlacement(new ZonePlacement(zoneId, metadata.Session.SessionId, spawnId));
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ClearZonePlacements
    //
    // Removes the zone placements recorded on every character held by the repository.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void ClearZonePlacements()
    {
        for (int characterIndex = 0; characterIndex < _characters.Count; characterIndex++)
        {
            _characters[characterIndex].ClearZonePlacements();
        }

        DebugLog.Write(LogChannel.Database, "CharacterRepository.ClearZonePlacements: cleared placements on "
            + _characters.Count + " characters", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TryGetCharacterIdByName
    //
    // Converts a character name to its persistent character id.
    //
    // name:         The character name.
    // characterId:  Receives the character id if the name is held, None otherwise.
    //
    // Returns true if the name converted to a character id, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool TryGetCharacterIdByName(string name, out CharacterId characterId)
    {
        if (_characterIdsByName.TryGetValue(name, out characterId))
        {
            return true;
        }

        characterId = CharacterId.None;
        DebugLog.Write(LogChannel.Database, "CharacterRepository.TryGetCharacterIdByName: no character id for '"
            + name + "'.", defaultLoglevel);
        return false;
    }
}
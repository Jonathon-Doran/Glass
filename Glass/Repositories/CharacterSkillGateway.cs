using Glass.Core.Logging;
using Glass.Data.Models;
using Microsoft.Data.Sqlite;

namespace Glass.Data.Repositories;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// CharacterSkillGateway
//
// Database-backed store of each character's identified skill values.  A character's rows are replaced as a whole
// from the character's current skills; nothing is cached here, the character object is the in-memory copy.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class CharacterSkillGateway
{
    private static CharacterSkillGateway? _instance = null;
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Instance
    //
    // Lazy singleton accessor.  The instance is created on first access.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static CharacterSkillGateway Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new CharacterSkillGateway();
            }
            return _instance;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // CharacterSkillGateway (constructor)
    //
    // Private constructor.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private CharacterSkillGateway()
    {
        DebugLog.Write(LogChannel.Database, "CharacterSkillGateway: singleton instance created.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // StoreSkills
    //
    // Writes a character's current skill values to the CharacterSkills table in one transaction: a skill with no row
    // gets one, and a skill with a row has its value replaced.  Only identified skills are written; a value at an
    // unidentified skill id is skipped.  A failure rolls the transaction back and leaves the previous rows in place.
    // A character with no server character id is not written.  When world data writes are disabled, nothing is
    // written.
    //
    // character:  The character whose skills are written.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void StoreSkills(Character character)
    {
        if (Database.WorldWritesEnabled == false)
        {
            DebugLog.Write(LogChannel.Database, "CharacterSkillGateway.StoreSkills: world writes disabled, skills of '"
                + character.Name + "' not stored.", defaultLoglevel);
            return;
        }

        if (character.CharacterId.Exists == false)
        {
            DebugLog.Write(LogChannel.Database, "CharacterSkillGateway.StoreSkills: '" + character.Name
                + "' has no valid characterId; skills not stored.", LogLevel.Warn);
            return;
        }

        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteTransaction tx = conn.BeginTransaction();
        try
        {
            using SqliteCommand upsertCmd = conn.CreateCommand();
            upsertCmd.Transaction = tx;
            upsertCmd.CommandText = "INSERT INTO CharacterSkills (character_id, skill_id, value) "
                + "VALUES (@character_id, @skill_id, @value) "
                + "ON CONFLICT (character_id, skill_id) DO UPDATE SET value = excluded.value";
            upsertCmd.Parameters.AddWithValue("@character_id", character.CharacterId.Value);
            SqliteParameter skillParameter = upsertCmd.Parameters.Add("@skill_id", SqliteType.Integer);
            SqliteParameter valueParameter = upsertCmd.Parameters.Add("@value", SqliteType.Integer);

            uint written = 0;
            for (uint index = 0; index < character.Skills.Length; index++)
            {
                EQSkill skill = (EQSkill)index;
                if (!Skills.IsIdentified(skill))
                {
                    continue;
                }

                skillParameter.Value = (uint)skill;
                valueParameter.Value = character.Skills[index];
                upsertCmd.ExecuteNonQuery();
                written++;
            }

            tx.Commit();
            DebugLog.Write(LogChannel.Database, "CharacterSkillGateway.StoreSkills: '" + character.Name + "' stored "
                + written + " identified skills of " + character.Skills.Length + " values.", defaultLoglevel);
        }
        catch (Exception ex)
        {
            tx.Rollback();
            DebugLog.Write(LogChannel.Database, "CharacterSkillGateway.StoreSkills: failed for '" + character.Name
                + "', previous rows kept: " + ex.Message, LogLevel.Error);
            throw;
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // LoadSkills
    //
    // Replaces a character's skill values with the rows stored for the character.  The array is sized to the highest
    // stored skill id plus one; a skill id with no row holds 0.  A character with no stored rows gets an empty array.
    // A character with no server character id is left unchanged.
    //
    // character:  The character whose skills are loaded.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void LoadSkills(Character character)
    {
        if (character.CharacterId.Exists == false)
        {
            DebugLog.Write(LogChannel.Database, "CharacterSkillGateway.LoadSkills: '" + character.Name
                + "' has no valid characterId; skills not loaded.", LogLevel.Warn);
            return;
        }

        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        List<KeyValuePair<EQSkill, uint>> rows = new List<KeyValuePair<EQSkill, uint>>();
        uint skillCount = 0;

        using SqliteCommand selectCmd = conn.CreateCommand();
        selectCmd.CommandText = "SELECT skill_id, value FROM CharacterSkills WHERE character_id = @character_id";
        selectCmd.Parameters.AddWithValue("@character_id", character.CharacterId.Value);

        using (SqliteDataReader reader = selectCmd.ExecuteReader())
        {
            while (reader.Read())
            {
                EQSkill skill = (EQSkill)(uint)reader.GetInt64(0);
                uint value = (uint)reader.GetInt64(1);
                rows.Add(new KeyValuePair<EQSkill, uint>(skill, value));

                if ((uint)skill + 1 > skillCount)
                {
                    skillCount = (uint)skill + 1;
                }
            }
        }

        uint[] skills = new uint[skillCount];
        foreach (KeyValuePair<EQSkill, uint> row in rows)
        {
            skills[(uint)row.Key] = row.Value;
        }

        character.Skills = skills;

        DebugLog.Write(LogChannel.Database, "CharacterSkillGateway.LoadSkills: '" + character.Name + "' loaded "
            + rows.Count + " skills in " + skillCount + " positions.", defaultLoglevel);
    }
}
using Glass.Core.Logging;
using Glass.Data.Reference;
using Glass.Data.Repositories;
using System;
using System.Collections.Generic;
using System.IO;

namespace Inference.Core;

///////////////////////////////////////////////////////////////////////////////////////////////
// ClientFileImporter
//
// Imports the contents of the client's data files into the database.  The files are read
// from the folder named by the EverQuestFolder setting.
///////////////////////////////////////////////////////////////////////////////////////////////
public class ClientFileImporter
{
    // Name of the database string file within the EverQuest folder.
    private const string DbStringFileName = "dbstr_us.txt";

    // Name of the message string file within the EverQuest folder.
    private const string EqStringFileName = "eqstr_us.txt";

    // Path of the AC mitigation file within the EverQuest folder.
    private const string ACMitigationFileName = @"Resources\ACMitigation.txt";

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ImportDbStringFile
    //
    // Parses the database string file and stores every retained string type in the
    // DbStrings table.  Spell category strings are also stored as spell categories.  An
    // exception raised while storing is not caught here.
    //
    // Returns:  True when the file was parsed and stored, false when the EverQuestFolder
    //           setting is empty or the file does not exist.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public bool ImportDbStringFile()
    {
        string folder = Properties.Settings.Default.EverQuestFolder;
        if (string.IsNullOrEmpty(folder) == true)
        {
            DebugLog.Write(LogChannel.Reference, "ClientFileImporter.ImportDbStringFile: the EverQuestFolder " +
                "setting is empty, nothing stored.", LogLevel.Warn);
            return false;
        }

        string filePath = Path.Combine(folder, DbStringFileName);

        DbStringFile file = new DbStringFile();
        if (file.ParseFile(filePath) == false)
        {
            DebugLog.Write(LogChannel.Reference, "ClientFileImporter.ImportDbStringFile: " + filePath +
                " could not be parsed, nothing stored.", LogLevel.Warn);
            return false;
        }

        uint stored = 0;

        foreach (KeyValuePair<DbStringType, Dictionary<uint, string>> entry in file.Strings)
        {
            DbStringGateway.Instance.StoreStrings(entry.Key, entry.Value);
            stored += (uint)entry.Value.Count;
            DebugLog.Write(LogChannel.Reference, "ClientFileImporter.ImportDbStringFile: stored " +
                entry.Value.Count + " strings of type " + entry.Key + ".", LogLevel.Trace);
        }

        Dictionary<uint, string>? categoryStrings = null;
        if (file.Strings.TryGetValue(DbStringType.SpellCategory, out categoryStrings) == true)
        {
            Dictionary<SpellCategoryId, string> categories = new Dictionary<SpellCategoryId, string>();
            foreach (KeyValuePair<uint, string> category in categoryStrings)
            {
                categories[(SpellCategoryId)category.Key] = category.Value;
            }

            SpellGateway.Instance.StoreCategories(categories);
            DebugLog.Write(LogChannel.Reference, "ClientFileImporter.ImportDbStringFile: stored " +
                categories.Count + " spell categories.", LogLevel.Trace);
        }
        else
        {
            DebugLog.Write(LogChannel.Reference, "ClientFileImporter.ImportDbStringFile: no spell category " +
                "strings in " + filePath + ".", LogLevel.Warn);
        }

        DebugLog.Write(LogChannel.Reference, "ClientFileImporter.ImportDbStringFile: stored " + stored +
            " strings of " + file.Strings.Count + " types from " + filePath + ".", LogLevel.Trace);
        return true;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ImportEqStringFile
    //
    // Reads the message string file and stores every message string in the EqStrings table.
    // Each line is a message number, a space, and the text, after a two line header.  A line
    // not in that form is skipped.  An exception raised while storing is not caught here.
    //
    // Returns:  True when the file was read and stored, false when the EverQuestFolder
    //           setting is empty or the file does not exist.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public bool ImportEqStringFile()
    {
        const uint HeaderLineCount = 2;     // the format tag line and the string count line

        string folder = Properties.Settings.Default.EverQuestFolder;
        if (string.IsNullOrEmpty(folder) == true)
        {
            DebugLog.Write(LogChannel.Reference, "ClientFileImporter.ImportEqStringFile: the EverQuestFolder " +
                "setting is empty, nothing stored.", LogLevel.Warn);
            return false;
        }

        string filePath = Path.Combine(folder, EqStringFileName);
        if (File.Exists(filePath) == false)
        {
            DebugLog.Write(LogChannel.Reference, "ClientFileImporter.ImportEqStringFile: file not found: " +
                filePath + ", nothing stored.", LogLevel.Warn);
            return false;
        }

        Dictionary<uint, string> strings = new Dictionary<uint, string>();
        uint lineNumber = 0;
        uint skipped = 0;

        foreach (string line in File.ReadLines(filePath))
        {
            lineNumber++;
            if (lineNumber <= HeaderLineCount)
            {
                continue;
            }

            int separator = line.IndexOf(' ');
            if (separator <= 0)
            {
                skipped++;
                continue;
            }

            uint messageNumber = 0;
            if (uint.TryParse(line.Substring(0, separator), out messageNumber) == false)
            {
                skipped++;
                continue;
            }

            strings[messageNumber] = line.Substring(separator + 1);
        }

        EqStringGateway.Instance.StoreStrings(strings);

        DebugLog.Write(LogChannel.Reference, "ClientFileImporter.ImportEqStringFile: stored " + strings.Count +
            " strings from " + filePath + ", read " + lineNumber + " lines, skipped " + skipped + " lines.",
            LogLevel.Trace);
        return true;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ImportSpells
    //
    // Stores every spell held by the spell catalog in the database, replacing the spells
    // stored before.  Nothing is stored when the catalog holds no spells, so an empty catalog
    // cannot erase the stored spells.  An exception raised while storing is not caught here.
    //
    // Returns:  True when the spells were stored, false when the catalog holds no spells.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public bool ImportSpells()
    {
        List<SpellRecord> spells = SpellCatalog.Instance.FindSpells(new SpellFilter());
        if (spells.Count == 0)
        {
            DebugLog.Write(LogChannel.Reference, "ClientFileImporter.ImportSpells: the spell catalog holds " +
                "no spells, nothing stored.", LogLevel.Warn);
            return false;
        }

        SpellGateway.Instance.StoreSpells(spells);

        DebugLog.Write(LogChannel.Reference, "ClientFileImporter.ImportSpells: stored " + spells.Count +
            " spells.", LogLevel.Trace);
        return true;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ImportACMitigation
    //
    // Parses the client's AC mitigation file and replaces the ACMitigation table with its
    // rows.  An exception raised while storing is not caught here.
    //
    // Returns:  True when the file was parsed and stored, false when the EverQuestFolder
    //           setting is empty, the file does not exist, or the file holds no rows.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public bool ImportACMitigation()
    {
        string folder = Properties.Settings.Default.EverQuestFolder;
        if (string.IsNullOrEmpty(folder) == true)
        {
            DebugLog.Write(LogChannel.Reference, "ClientFileImporter.ImportACMitigation: the EverQuestFolder " +
                "setting is empty, nothing stored.", LogLevel.Warn);
            return false;
        }

        string filePath = Path.Combine(folder, ACMitigationFileName);

        ACMitigationFile file = new ACMitigationFile();
        if (file.ParseFile(filePath) == false)
        {
            DebugLog.Write(LogChannel.Reference, "ClientFileImporter.ImportACMitigation: " + filePath +
                " could not be parsed, nothing stored.", LogLevel.Warn);
            return false;
        }

        if (ACMitigationGateway.Instance.Store(file.Records) == false)
        {
            DebugLog.Write(LogChannel.Reference, "ClientFileImporter.ImportACMitigation: " + filePath +
                " holds no rows, nothing stored.", LogLevel.Warn);
            return false;
        }

        DebugLog.Write(LogChannel.Reference, "ClientFileImporter.ImportACMitigation: stored " +
            file.Records.Count + " rows from " + filePath + ".", LogLevel.Trace);
        return true;
    }
}
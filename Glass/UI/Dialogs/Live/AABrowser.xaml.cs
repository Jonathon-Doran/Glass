using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Data.Reference;
using Glass.Data.Repositories;
using Glass.Network.Client;
using Glass.World;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Glass;

///////////////////////////////////////////////////////////////////////////////////////////////
// AABrowser
//
// Modeless read-only browser over the AAs owned by one character that has a session.  Lists
// the AAs by name, narrows the list by a filter, and copies the text of the selected AAs or
// of all of them.  The window never changes any character.
///////////////////////////////////////////////////////////////////////////////////////////////
public partial class AABrowser : Window
{
    internal const LogLevel defaultLoglevel = LogLevel.Trace;

    private List<AABrowserRow> _rows = new List<AABrowserRow>();    // every owned AA of the selected character, in name order
    private string _header = string.Empty;                          // first line of copied text: the selected character's name, class, and level

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AABrowser (constructor)
    //
    // Builds the window and fills the character picker once.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public AABrowser()
    {
        InitializeComponent();
        RefreshCharacters();
        DebugLog.Write(LogChannel.UI, "AABrowser: window built.", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // BuildSPATotals
    //
    // Builds the text that totals the Base of every effect by SPA, across the current rank of
    // each of the character's AAs.  An AA with no current rank adds nothing.
    //
    // Returns the totals text: a title line, then one line per SPA in SPA number order.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private string BuildSPATotals()
    {
        SortedDictionary<SPAId, long> totals = new SortedDictionary<SPAId, long>();
        SortedDictionary<SPAId, uint> counts = new SortedDictionary<SPAId, uint>();

        foreach (AABrowserRow row in _rows)
        {
            if (row.CurrentRecord == null)
            {
                continue;
            }

            foreach (AAEffect effect in row.CurrentRecord.Effects)
            {
                totals.TryGetValue(effect.Spa, out long total);
                counts.TryGetValue(effect.Spa, out uint count);
                totals[effect.Spa] = total + effect.Base;
                counts[effect.Spa] = count + 1;
            }
        }

        List<string> lines = new List<string>();
        lines.Add("Totals by SPA across current ranks:");
        foreach (KeyValuePair<SPAId, long> entry in totals)
        {
            lines.Add("SPA " + (uint)entry.Key + " (" + entry.Key + ")"
                + ": Base total " + entry.Value
                + " from " + counts[entry.Key] + " effects");
        }

        DebugLog.Write(LogChannel.UI, "AABrowser.BuildSPATotals: " + totals.Count + " SPAs totaled across "
            + _rows.Count + " AAs.", defaultLoglevel);
        return string.Join(Environment.NewLine, lines);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // BuildCopyText
    //
    // Builds the text to copy: the header line, then the text of each included AA, separated
    // by blank lines.  The SPA totals are added at the end when everything is included.
    //
    // everything:  True for all of the character's AAs with the SPA totals, false for only
    //              the AAs selected in the list, in list order.
    //
    // Returns the text, or an empty string when no AA is included.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private string BuildCopyText(bool everything)
    {
        List<string> blocks = new List<string>();
        blocks.Add(_header);

        if (everything)
        {
            foreach (AABrowserRow row in _rows)
            {
                blocks.Add(row.Text);
            }
        }
        else
        {
            foreach (AABrowserRow row in AAList.Items)
            {
                if (AAList.SelectedItems.Contains(row))
                {
                    blocks.Add(row.Text);
                }
            }
        }

        if (blocks.Count == 1)
        {
            DebugLog.Write(LogChannel.UI, "AABrowser.BuildCopyText: no AA included, everything " + everything
                + ".", defaultLoglevel);
            return string.Empty;
        }

        uint included = (uint)(blocks.Count - 1);
        if (everything)
        {
            blocks.Add(BuildSPATotals());
        }

        DebugLog.Write(LogChannel.UI, "AABrowser.BuildCopyText: " + included + " AAs included, everything "
            + everything + ".", defaultLoglevel);
        return string.Join(Environment.NewLine + Environment.NewLine, blocks);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // CopyToClipboard
    //
    // Places the copy text on the clipboard and reports the result on the count line.  With no
    // AA included, the clipboard is left unchanged.
    //
    // everything:  True for all of the character's AAs with the SPA totals, false for only
    //              the AAs selected in the list.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void CopyToClipboard(bool everything)
    {
        string text = BuildCopyText(everything);
        if (text.Length == 0)
        {
            ResultCount.Text = "Nothing to copy";
            DebugLog.Write(LogChannel.UI, "AABrowser.CopyToClipboard: nothing to copy, everything " + everything
                + ".", defaultLoglevel);
            return;
        }

        try
        {
            Clipboard.SetText(text);
        }
        catch (ExternalException ex)
        {
            ResultCount.Text = "Copy failed: The clipboard is in use by another program";
            DebugLog.Write(LogChannel.UI, "AABrowser.CopyToClipboard: clipboard write failed, everything "
                + everything + ": " + ex.Message, LogLevel.Error);
            return;
        }

        ResultCount.Text = "Copied " + text.Length + " characters to the clipboard";
        DebugLog.Write(LogChannel.UI, "AABrowser.CopyToClipboard: copied " + text.Length
            + " characters, everything " + everything + ".", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ApplyFilter
    //
    // Fills the list with the character's AAs that match the text in the filter box.  The
    // count line reports how many are shown.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void ApplyFilter()
    {
        string filter = FilterText.Text.Trim();

        List<AABrowserRow> shown = new List<AABrowserRow>();
        foreach (AABrowserRow row in _rows)
        {
            if (row.Matches(filter))
            {
                shown.Add(row);
            }
        }

        AAList.ItemsSource = shown;
        ResultCount.Text = shown.Count + " of " + _rows.Count + " AAs shown";

        DebugLog.Write(LogChannel.UI, "AABrowser.ApplyFilter: filter '" + filter + "', "
            + shown.Count + " of " + _rows.Count + " AAs shown.", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // LoadCharacter
    //
    // Rebuilds the rows and the header line for one character, in AA name order, and refills
    // the list.  With no character, or one whose level is not known, the list is emptied and
    // the count line says why.
    //
    // character:  The character to show, or null when none is selected.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void LoadCharacter(Character? character)
    {
        _rows = new List<AABrowserRow>();
        _header = string.Empty;
        string problem = string.Empty;

        if (character == null)
        {
            problem = "No character selected";
            DebugLog.Write(LogChannel.UI, "AABrowser.LoadCharacter: no character selected.", defaultLoglevel);
        }
        else if (character.Level.HasValue == false)
        {
            problem = "'" + character.Name + "' has no level; its AAs cannot be shown";
            DebugLog.Write(LogChannel.UI, "AABrowser.LoadCharacter: '" + character.Name + "' has no level.",
                LogLevel.Warn);
        }
        else
        {
            uint level = character.Level.Value;
            foreach (AAId ownedId in character.OwnedAAs)
            {
                _rows.Add(new AABrowserRow(ownedId, level));
            }

            _rows.Sort((AABrowserRow first, AABrowserRow second) =>
                string.Compare(first.Name, second.Name, StringComparison.OrdinalIgnoreCase));

            _header = character.Name + ", " + character.Class.ToDisplayString()
                + ", level " + level
                + ", " + _rows.Count + " owned AAs";
            DebugLog.Write(LogChannel.UI, "AABrowser.LoadCharacter: '" + character.Name + "' loaded, "
                + _rows.Count + " owned AAs.", defaultLoglevel);
        }

        ApplyFilter();
        if (problem.Length > 0)
        {
            ResultCount.Text = problem;
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // RefreshCharacters
    //
    // Refills the character picker with the characters that have a session, in name order.
    // The character selected before stays selected when it is still listed; otherwise the
    // first entry is selected.  With no characters, the list is emptied.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void RefreshCharacters()
    {
        Character? previous = null;
        ComboBoxItem? previousItem = CharacterPicker.SelectedItem as ComboBoxItem;
        if (previousItem != null)
        {
            previous = previousItem.Tag as Character;
        }

        List<Character> characters = SessionStore.Instance.GetSessionCharacters();
        characters.Sort((Character first, Character second) => string.CompareOrdinal(first.Name, second.Name));

        CharacterPicker.Items.Clear();
        ComboBoxItem? toSelect = null;
        foreach (Character character in characters)
        {
            ComboBoxItem item = new ComboBoxItem();
            item.Content = character.Name;
            item.Tag = character;
            CharacterPicker.Items.Add(item);

            if (ReferenceEquals(character, previous))
            {
                toSelect = item;
            }
        }

        if (toSelect == null && CharacterPicker.Items.Count > 0)
        {
            toSelect = (ComboBoxItem)CharacterPicker.Items[0];
        }

        if (toSelect == null)
        {
            LoadCharacter(null);
            DebugLog.Write(LogChannel.UI, "AABrowser.RefreshCharacters: no characters have a session.",
                defaultLoglevel);
            return;
        }

        CharacterPicker.SelectedItem = toSelect;
        DebugLog.Write(LogChannel.UI, "AABrowser.RefreshCharacters: " + characters.Count
            + " character(s) listed, '" + toSelect.Content + "' selected.", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Button_Refresh_Click
    //
    // Refills the character picker and rebuilds the AA list from the session characters.
    //
    // sender:  The refresh button.
    // e:       The routed event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void Button_Refresh_Click(object sender, RoutedEventArgs e)
    {
        DebugLog.Write(LogChannel.UI, "AABrowser.Button_Refresh_Click: refresh requested.", defaultLoglevel);
        RefreshCharacters();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // CharacterPicker_SelectionChanged
    //
    // Shows the AAs of the character selected in the picker.  With nothing selected, the list
    // is emptied.
    //
    // sender:  The character picker.
    // e:       The selection change event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void CharacterPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        Character? character = null;
        ComboBoxItem? item = CharacterPicker.SelectedItem as ComboBoxItem;
        if (item != null)
        {
            character = item.Tag as Character;
        }

        if (character == null)
        {
            DebugLog.Write(LogChannel.UI, "AABrowser.CharacterPicker_SelectionChanged: nothing selected.",
                defaultLoglevel);
        }
        else
        {
            DebugLog.Write(LogChannel.UI, "AABrowser.CharacterPicker_SelectionChanged: '" + character.Name
                + "' selected.", defaultLoglevel);
        }

        LoadCharacter(character);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // FilterText_TextChanged
    //
    // Refills the list to match the filter box each time its text changes.
    //
    // sender:  The filter box.
    // e:       The text change event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void FilterText_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyFilter();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AAList_SelectionChanged
    //
    // Shows the copy text of the selected AAs in the detail box.  With no AA selected, the box
    // is emptied.
    //
    // sender:  The AA list.
    // e:       The selection change event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AAList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        DetailText.Text = BuildCopyText(false);
        DebugLog.Write(LogChannel.UI, "AABrowser.AAList_SelectionChanged: " + AAList.SelectedItems.Count
            + " AAs selected.", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AAList_CopyExecuted (Ctrl+C handler)
    //
    // Copies the text of the AAs selected in the list to the clipboard, in response to Ctrl+C.
    //
    // sender:  The AA list.
    // e:       The executed command event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AAList_CopyExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        DebugLog.Write(LogChannel.UI, "AABrowser.AAList_CopyExecuted: copy of the selected AAs requested.",
            defaultLoglevel);
        CopyToClipboard(false);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Button_CopyAll_Click
    //
    // Copies the text of all of the character's AAs, with the SPA totals, to the clipboard.
    //
    // sender:  The Copy All button.
    // e:       The routed event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void Button_CopyAll_Click(object sender, RoutedEventArgs e)
    {
        DebugLog.Write(LogChannel.UI, "AABrowser.Button_CopyAll_Click: copy of all AAs requested.",
            defaultLoglevel);
        CopyToClipboard(true);
    }
}

///////////////////////////////////////////////////////////////////////////////////////////////
// AABrowserRow
//
// One row of the AA Browser list: the column text for one AA a character owns, and the full
// text copied for it.  Rows are immutable snapshots built per refresh.
///////////////////////////////////////////////////////////////////////////////////////////////
public class AABrowserRow
{
    public AAId Id { get; }                         // AA id of the owned rank
    public string Name { get; }
    public string IdDisplay { get; }                // the AA id in decimal and hex
    public string Rank { get; }                     // owned rank of the total, with the current rank when it differs
    public AARecord? CurrentRecord { get; }         // record of the current rank, null when there is none
    public string Text { get; }                     // everything copied for this AA

    private const string NotKnown = "None";
    private const string Indent = "    ";           // prefix of each line under an AA's first line

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AABrowserRow (constructor)
    //
    // Builds the column text and the copy text for one owned AA at a character's level.
    //
    // ownedId:  The AA id the character owns.
    // level:    The character's level.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public AABrowserRow(AAId ownedId, uint level)
    {
        AARecord? owned = AARepository.Instance.LookupRecord(ownedId);
        AARepository.Instance.FindCurrentRank(ownedId, level, out AARecord? current, out bool exact);

        Id = ownedId;
        CurrentRecord = current;

        string name = NotKnown;
        string rank = NotKnown;
        if (owned != null)
        {
            name = owned.Name;
            rank = owned.Rank + " of " + owned.TotalRanks;

            string note = string.Empty;
            if (current == null)
            {
                note = "none current";
            }
            else if (current.Id != owned.Id)
            {
                note = current.Rank + " current";
            }

            if (current != null && exact == false)
            {
                if (note.Length > 0)
                {
                    note = note + ", ";
                }
                note = note + "estimate";
            }

            if (note.Length > 0)
            {
                rank = rank + " (" + note + ")";
            }
        }
        Name = name;
        Rank = rank;

        string idDisplay = FormatId(ownedId);
        if (current != null)
        {
            idDisplay = FormatId(current.Id);
        }
        IdDisplay = idDisplay;

        Text = BuildText(ownedId, owned, current, exact, level);

        DebugLog.Write(LogChannel.UI, "AABrowserRow: owned AA " + ownedId + " '" + Name + "', rank " + Rank
            + ", AA id shown " + IdDisplay + ".", AABrowser.defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // FormatId
    //
    // Builds the display text for an AA id: decimal, then hex in parentheses, or the not-known
    // text when there is no id.
    //
    // id:  The AA id to show.
    //
    // Returns the display text.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static string FormatId(AAId id)
    {
        if (id.Exists == false)
        {
            return NotKnown;
        }

        return id.Value + " (0x" + id.Value.ToString("X4") + ")";
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Matches
    //
    // Tests this row against filter text.  The row matches when the text is part of the AA
    // name, or part of the AA id of the rank in effect or of the owned rank, as displayed in
    // decimal and hex.  Letter case is ignored.  Empty text matches every row.
    //
    // filter:  The filter text.
    //
    // Returns true when the row matches.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public bool Matches(string filter)
    {
        return Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || IdDisplay.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || FormatId(Id).Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AppendRecordLines
    //
    // Adds the indented lines that describe one AA record: its rank and costs, the adjacent
    // rank ids, the spell it casts when it has one, each effect, and the description.
    //
    // lines:   The list the lines are added to.
    // record:  The AA record to describe.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static void AppendRecordLines(List<string> lines, AARecord record)
    {
        lines.Add(Indent + "Rank " + record.Rank + " of " + record.TotalRanks
            + ", requires level " + record.RequiredLevel
            + ", cost " + record.Cost + " AA points"
            + ", " + record.PointsSpent + " AA points spent through this rank");
        lines.Add(Indent + "Previous AA " + FormatId(record.PreviousRankId)
            + ", next AA " + FormatId(record.NextRankId));

        if (record.SpellId.Exists)
        {
            lines.Add(Indent + "Casts spell " + record.SpellId
                + " (" + SpellCatalog.Instance.GetSpellName(record.SpellId) + ")");
            lines.Add(Indent + "Alt Activate " + record.AltActivate
                + ", Timer " + record.Timer
                + ", Cooldown " + AARecord.FormatCooldown(record.Cooldown));
        }

        if (record.Effects.Count == 0)
        {
            lines.Add(Indent + "No effects");
        }

        foreach (AAEffect effect in record.Effects)
        {
            lines.Add(Indent + "Effect " + effect.Slot
                + ": SPA " + (uint)effect.Spa + " (" + effect.Spa + ")"
                + ", Base " + effect.Base
                + ", Unknown_1 " + effect.Unknown_1
                + ", Unknown_2 " + effect.Unknown_2
                + ", Unknown_3 " + effect.Unknown_3);
        }

        string description = record.FormatDescription().Replace("\n", Environment.NewLine + Indent);
        if (description.Length == 0)
        {
            description = NotKnown;
        }
        lines.Add(Indent + "Description: " + description);

        DebugLog.Write(LogChannel.UI, "AABrowserRow.AppendRecordLines: AA " + record.Id + " '" + record.Name
            + "' described with " + record.Effects.Count + " effects.", AABrowser.defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // BuildText
    //
    // Builds the full text for one owned AA: the record of the rank in effect at the
    // character's level, with a line naming the owned rank when that is a different record.
    // An AA with no record, or with no rank in effect, yields one line.
    //
    // ownedId:  The AA id the character owns.
    // owned:    The record of the owned rank, or null when there is none.
    // current:  The record of the current rank, or null when there is none.
    // exact:    False when the current rank is an estimate.
    // level:    The character's level.
    //
    // Returns the text, with its lines separated by line breaks.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static string BuildText(AAId ownedId, AARecord? owned, AARecord? current, bool exact, uint level)
    {
        if (owned == null)
        {
            DebugLog.Write(LogChannel.UI, "AABrowserRow.BuildText: owned AA " + ownedId + " has no record.",
                AABrowser.defaultLoglevel);
            return "AA " + FormatId(ownedId) + ": No record";
        }

        if (current == null)
        {
            DebugLog.Write(LogChannel.UI, "AABrowserRow.BuildText: owned AA " + ownedId + " '" + owned.Name
                + "' has no rank in effect at level " + level + ".", AABrowser.defaultLoglevel);
            return "AA " + FormatId(ownedId) + " " + owned.Name
                + ": No rank in effect at level " + level
                + ", owned rank " + owned.Rank + " requires level " + owned.RequiredLevel;
        }

        List<string> lines = new List<string>();
        lines.Add("AA " + FormatId(current.Id) + " " + current.Name);

        AppendRecordLines(lines, current);

        if (current.Id != owned.Id)
        {
            lines.Add(Indent + "Owned rank " + owned.Rank + ", AA " + FormatId(owned.Id)
                + ", requires level " + owned.RequiredLevel
                + ", not in effect at level " + level);
        }

        if (exact == false)
        {
            lines.Add(Indent + "Estimate: This rank requires level " + current.RequiredLevel
                + ", above level " + level + ", and no usable record of a lower rank was found");
        }

        DebugLog.Write(LogChannel.UI, "AABrowserRow.BuildText: owned AA " + ownedId + " '" + owned.Name
            + "' text built for current AA " + current.Id + ", " + lines.Count + " lines, exact " + exact
            + ".", AABrowser.defaultLoglevel);
        return string.Join(Environment.NewLine, lines);
    }
}
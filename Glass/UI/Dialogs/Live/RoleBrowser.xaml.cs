using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Network.Client;
using System.Windows;
using System.Windows.Controls;

namespace Glass;

///////////////////////////////////////////////////////////////////////////////////////////////
// RoleBrowser
//
// Modeless read-only browser over the characters that have a session.  Shows one row per
// character with the values that role decisions are made from: name, class, level, max HP,
// max mana, and mitigation.  Pressing Refresh rebuilds the rows from the session characters.
// The window never changes any character.
///////////////////////////////////////////////////////////////////////////////////////////////
public partial class RoleBrowser : Window
{
    internal const LogLevel defaultLoglevel = LogLevel.Trace;

    ///////////////////////////////////////////////////////////////////////////////////////////
    // RoleBrowser (constructor)
    //
    // Builds the window and fills the grid once.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public RoleBrowser()
    {
        InitializeComponent();
        RefreshRows();
        DebugLog.Write(LogChannel.UI, "RoleBrowser: window built.", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Button_Refresh_Click
    //
    // Rebuilds the grid from the session characters.
    //
    // sender:  The refresh button.
    // e:       The routed event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void Button_Refresh_Click(object sender, RoutedEventArgs e)
    {
        DebugLog.Write(LogChannel.UI, "RoleBrowser.Button_Refresh_Click: refresh requested.", defaultLoglevel);
        RefreshRows();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // CharacterList_SelectionChanged
    //
    // Shows the mitigation parts of the selected row in the detail box.  With no row selected,
    // which is the state after each refresh, the box is emptied.
    //
    // sender:  The character list.
    // e:       The selection change event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void CharacterList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RoleBrowserRow? row = CharacterList.SelectedItem as RoleBrowserRow;
        if (row == null)
        {
            DetailText.Text = string.Empty;
            DebugLog.Write(LogChannel.UI, "RoleBrowser.CharacterList_SelectionChanged: no row selected.",
                defaultLoglevel);
            return;
        }

        DetailText.Text = row.Detail;
        DebugLog.Write(LogChannel.UI, "RoleBrowser.CharacterList_SelectionChanged: showing detail for '"
            + row.Name + "'.", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // RefreshRows
    //
    // Rebuilds the grid: one row per character that has a session, sorted by name in ordinal
    // order.  The count line reports how many characters are shown.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void RefreshRows()
    {
        List<Character> characters = SessionStore.Instance.GetSessionCharacters();
        characters.Sort((Character first, Character second) => string.CompareOrdinal(first.Name, second.Name));

        List<RoleBrowserRow> rows = new List<RoleBrowserRow>(characters.Count);
        foreach (Character character in characters)
        {
            rows.Add(new RoleBrowserRow(character));
        }

        CharacterList.ItemsSource = rows;
        ResultCount.Text = rows.Count + " character(s) shown";

        DebugLog.Write(LogChannel.UI, "RoleBrowser.RefreshRows: " + rows.Count + " character(s) shown.",
            defaultLoglevel);
    }
}

///////////////////////////////////////////////////////////////////////////////////////////////
// RoleBrowserRow
//
// One row of the Role Browser grid: the display text for one character.  The max HP, max
// mana, and mitigation text carry their units.  A value that is not known reads None.  Rows
// are immutable snapshots built per refresh.
///////////////////////////////////////////////////////////////////////////////////////////////
public class RoleBrowserRow
{
    public string Name { get; }
    public string ClassName { get; }
    public string Level { get; }
    public string MaxHP { get; }
    public string MaxMana { get; }
    public string Mitigation { get; }
    public string Detail { get; }

    private const string NotKnown = "None";

    ///////////////////////////////////////////////////////////////////////////////////////////
    // RoleBrowserRow (constructor)
    //
    // Builds the display text for one character.  The level, max mana, and mitigation read as
    // not known when the character has no value for them.  The max HP reads as not known when
    // it is 0, the value held when no HP has been reported.
    //
    // character:  The character to present.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public RoleBrowserRow(Character character)
    {
        ulong? maxHP = null;
        if (character.MaxHP != 0)
        {
            maxHP = character.MaxHP;
        }

        Name = character.Name;
        ClassName = character.Class.ToDisplayString();
        Level = ValueText(character.Level, string.Empty);
        MaxHP = ValueText(maxHP, " HP");
        MaxMana = ValueText(character.MaxMana, " mana");
        Mitigation = ValueText(character.Mitigation, " AC");
        Detail = BuildDetail(character);

        DebugLog.Write(LogChannel.UI, "RoleBrowserRow: '" + Name + "' " + ClassName + ", level " + Level
            + ", max HP " + MaxHP + ", max mana " + MaxMana + ", mitigation " + Mitigation + ".",
            RoleBrowser.defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ValueText
    //
    // Builds the display text for one numeric value: the number followed by its unit, or the
    // not-known text when there is no value.
    //
    // value:  The value to show, or null when it is not known.
    // unit:   The unit text placed after the number, including its leading space.  Empty for
    //         a value that has no unit.
    //
    // Returns the display text.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static string ValueText(ulong? value, string unit)
    {
        if (value.HasValue == false)
        {
            return NotKnown;
        }

        return value.Value + unit;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // BuildDetail
    //
    // Builds the multi-line text that lists the parts of a character's mitigation calculation:
    // the inputs, the amounts added to make the total, the cap, and the result.  A character
    // with no stored parts yields one line saying so.
    //
    // character:  The character whose mitigation parts are listed.
    //
    // Returns the detail text.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private static string BuildDetail(Character character)
    {
        ACMitigation? parts = character.ACMitigation;
        if (parts == null)
        {
            DebugLog.Write(LogChannel.UI, "RoleBrowserRow.BuildDetail: '" + character.Name
                + "' has no mitigation parts.", RoleBrowser.defaultLoglevel);
            return "No mitigation parts: The level, agility, Defense skill, or AC mitigation row is missing.";
        }

        List<string> lines = new List<string>();
        lines.Add(character.Class.ToDisplayString() + ", level " + parts.Level + ", Defense skill "
            + parts.DefenseSkill + " points");
        lines.Add("Agility: base " + parts.BaseAgility + " + worn " + parts.WornAgility
            + " + worn heroic " + parts.WornHeroicAgility + " = " + parts.Agility);
        lines.Add("Item AC: unscaled " + parts.UnscaledItemAC + " AC, scaled " + parts.ScaledItemAC + " AC");
        lines.Add("Parts: item " + parts.ItemPart + " AC + Defense " + parts.DefensePart + " AC + agility "
            + parts.AgilityPart + " AC + class " + parts.ClassBonus + " AC + race " + parts.RaceBonus
            + " AC = total " + parts.Total + " AC");
        lines.Add("Cap: table " + parts.TableCap + " AC raised " + parts.CapPercent + "% by AAs + shield "
            + parts.ShieldAC + " AC = " + parts.Cap + " AC, multiplier " + parts.SoftCapMultiplier.ToString("0.00"));
        lines.Add("Mitigation: " + parts.Mitigation + " AC");

        DebugLog.Write(LogChannel.UI, "RoleBrowserRow.BuildDetail: '" + character.Name + "' detail built, "
            + lines.Count + " lines.", RoleBrowser.defaultLoglevel);
        return string.Join(Environment.NewLine, lines);
    }
}
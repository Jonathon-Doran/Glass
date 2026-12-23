using Glass.Agents.Roles;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Signals;
using Glass.Data.Models;
using Glass.Network.Client;
using Glass.World;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Glass;

///////////////////////////////////////////////////////////////////////////////////////////////
// RoleBrowser
//
// Modeless window over the characters that have a session, one row per character, sorted by
// name.  Each row shows the name, class, and level, two check boxes that set whether Glass
// may send the character input and whether other characters may act on it, and one cell per
// role holding its marks.  Clicking a role cell shows its state, values, and reason in the
// detail box, and the Assign, Unassign, and Clear decision buttons act on that cell as the
// user's decision.  Refresh assesses the roles again, and Reset clears every decision.  The
// window changes role plans and never changes a character.
///////////////////////////////////////////////////////////////////////////////////////////////
public partial class RoleBrowser : Window
{
    internal const LogLevel defaultLoglevel = LogLevel.Trace;

    // Width of one role column, in device independent pixels.
    private const double RoleColumnWidth = 110.0;

    // 1 while a rebuild of the rows is scheduled on the UI thread, 0 otherwise.
    // int needed to allow for Interlocked access
    private int _refreshPending = 0;


    // The role cell whose detail is shown: Its character and its role.  The role is null when no cell is selected.
    private EntityId _selectedCharacter = EntityId.None;
    private CharacterRole? _selectedRole = null;

    ///////////////////////////////////////////////////////////////////////////////////////////
    // RoleBrowser (constructor)
    //
    // Builds the window, adds the role columns, assesses the roles once to fill the grid, and
    // subscribes to plan changes.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public RoleBrowser()
    {
        InitializeComponent();
        BuildRoleColumns();
        AssessAndRefresh();

        GlassContext.SignalBus.Subscribe<SignalRolePlanChanged>(OnRolePlanChanged);

        DebugLog.Write(LogChannel.UI, "RoleBrowser: window built, subscribed to plan changes.", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // OnClosed
    //
    // Unsubscribes from plan changes when the window closes.
    //
    // e:  The event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    protected override void OnClosed(EventArgs e)
    {
        GlassContext.SignalBus.Unsubscribe<SignalRolePlanChanged>(OnRolePlanChanged);

        DebugLog.Write(LogChannel.UI, "RoleBrowser.OnClosed: unsubscribed from plan changes.", defaultLoglevel);
        base.OnClosed(e);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // BuildRoleColumns
    //
    // Adds one column per role to the grid.  Each cell of a role column is a button that
    // shows the row's cell text for the role and carries the role in its Tag.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void BuildRoleColumns()
    {
        GridView? grid = CharacterList.View as GridView;
        if (grid == null)
        {
            DebugLog.Write(LogChannel.UI, "RoleBrowser.BuildRoleColumns: the list has no grid view; no role "
                + "columns added.", LogLevel.Error);
            return;
        }

        foreach (CharacterRole role in Enum.GetValues<CharacterRole>())
        {
            FrameworkElementFactory buttonFactory = new FrameworkElementFactory(typeof(Button));
            buttonFactory.SetBinding(Button.ContentProperty, new Binding("Cells[" + (uint)role + "].Text"));
            buttonFactory.SetValue(Button.TagProperty, role);
            buttonFactory.SetValue(Button.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            buttonFactory.SetValue(Button.HorizontalContentAlignmentProperty, HorizontalAlignment.Left);
            buttonFactory.AddHandler(Button.ClickEvent, new RoutedEventHandler(RoleCell_Click));

            DataTemplate template = new DataTemplate();
            template.VisualTree = buttonFactory;

            GridViewColumn column = new GridViewColumn();
            column.Header = role.ToDisplayString();
            column.Width = RoleColumnWidth;
            column.CellTemplate = template;
            grid.Columns.Add(column);

            DebugLog.Write(LogChannel.UI, "RoleBrowser.BuildRoleColumns: added column '" + role.ToDisplayString()
                + "'.", defaultLoglevel);
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AssessAndRefresh
    //
    // Assesses the roles of the characters that have a session, then rebuilds the rows.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AssessAndRefresh()
    {
        List<Character> characters = SessionStore.Instance.GetSessionCharacters();

        DebugLog.Write(LogChannel.UI, "RoleBrowser.AssessAndRefresh: assessing " + characters.Count
            + " session character(s).", defaultLoglevel);

        RoleEstimator.AssessAllPlans(characters);
        RefreshRows();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // RefreshRows
    //
    // Rebuilds the grid: One row per character that has a session, sorted by name in ordinal
    // order.  The count line reports how many characters are shown.  The detail of the
    // selected role cell is then shown again.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void RefreshRows()
    {
        List<Character> characters = SessionStore.Instance.GetSessionCharacters();
        characters.Sort((Character first, Character second) => string.CompareOrdinal(first.Name, second.Name));

        List<RoleBrowserRow> rows = new List<RoleBrowserRow>(characters.Count);
        foreach (Character character in characters)
        {
            RolePlan plan = RolePlanDirectory.Instance.GetCharacterPlan(character.EntityId);
            rows.Add(new RoleBrowserRow(character, plan));
        }

        CharacterList.ItemsSource = rows;
        ResultCount.Text = rows.Count + " character(s) shown";

        DebugLog.Write(LogChannel.UI, "RoleBrowser.RefreshRows: " + rows.Count + " character(s) shown.",
            defaultLoglevel);

        ShowSelectedCell();
    }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // OnRolePlanChanged
    //
    // Schedules one rebuild of the rows on the UI thread for a plan change published on any
    // thread.  While a rebuild is already scheduled, further changes are folded into it.
    //
    // signal:  The plan change.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void OnRolePlanChanged(SignalRolePlanChanged signal)
    {
        if (Interlocked.Exchange(ref _refreshPending, 1) == 1)
        {
            DebugLog.Write(LogChannel.UI, "RoleBrowser.OnRolePlanChanged: plan changed, rebuild already "
                + "scheduled.", defaultLoglevel);
            return;
        }

        DebugLog.Write(LogChannel.UI, "RoleBrowser.OnRolePlanChanged: plan changed, rebuild scheduled.",
            defaultLoglevel);

        Dispatcher.BeginInvoke(new Action(() =>
        {
            Interlocked.Exchange(ref _refreshPending, 0);
            RefreshRows();
        }));
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ShowSelectedCell
    //
    // Shows the detail of the selected role cell in the detail box: The character's name,
    // then the cell's detail text.  Nothing is changed when no cell is selected.  When the
    // selected character has no row, the selection is dropped and the box is emptied.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void ShowSelectedCell()
    {
        if (_selectedRole == null)
        {
            DebugLog.Write(LogChannel.UI, "RoleBrowser.ShowSelectedCell: no cell selected.", defaultLoglevel);
            return;
        }

        RoleBrowserRow? selected = null;
        List<RoleBrowserRow>? rows = CharacterList.ItemsSource as List<RoleBrowserRow>;
        if (rows != null)
        {
            foreach (RoleBrowserRow row in rows)
            {
                if (row.EntityId.Equals(_selectedCharacter))
                {
                    selected = row;
                    break;
                }
            }
        }

        if (selected == null)
        {
            DebugLog.Write(LogChannel.UI, "RoleBrowser.ShowSelectedCell: character " + _selectedCharacter
                + " has no row; selection dropped.", defaultLoglevel);
            _selectedCharacter = EntityId.None;
            _selectedRole = null;
            DetailText.Text = string.Empty;
            return;
        }

        RoleBrowserCell cell = selected.Cells[(int)_selectedRole.Value];
        DetailText.Text = selected.Name + Environment.NewLine + cell.Detail;

        DebugLog.Write(LogChannel.UI, "RoleBrowser.ShowSelectedCell: showing '" + selected.Name + "', "
            + _selectedRole.Value.ToDisplayString() + ".", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ApplyDecision
    //
    // Sets the user's decision on the selected role cell, assesses the roles again, and
    // rebuilds the rows.  Nothing is done when no cell is selected.
    //
    // choice:  True to assign the character to the role, false to unassign it, null to clear
    //          the decision.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void ApplyDecision(bool? choice)
    {
        if (_selectedRole == null)
        {
            DebugLog.Write(LogChannel.UI, "RoleBrowser.ApplyDecision: no cell selected; nothing changed.",
                LogLevel.Warn);
            return;
        }

        string choiceText = choice.HasValue ? choice.Value.ToString() : "none";

        DebugLog.Write(LogChannel.UI, "RoleBrowser.ApplyDecision: character " + _selectedCharacter + ", "
            + _selectedRole.Value.ToDisplayString() + ": decision " + choiceText + ".", defaultLoglevel);

        RolePlan plan = RolePlanDirectory.Instance.GetCharacterPlan(_selectedCharacter);
        plan.SetOverride(_selectedCharacter, _selectedRole.Value, choice);
        AssessAndRefresh();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Button_Assign_Click
    //
    // Assigns the character of the selected cell to the cell's role, as the user's decision.
    //
    // sender:  The Assign button.
    // e:       The routed event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void Button_Assign_Click(object sender, RoutedEventArgs e)
    {
        DebugLog.Write(LogChannel.UI, "RoleBrowser.Button_Assign_Click: assign requested.", defaultLoglevel);
        ApplyDecision(true);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Button_Unassign_Click
    //
    // Removes the character of the selected cell from the cell's role, as the user's
    // decision.
    //
    // sender:  The Unassign button.
    // e:       The routed event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void Button_Unassign_Click(object sender, RoutedEventArgs e)
    {
        DebugLog.Write(LogChannel.UI, "RoleBrowser.Button_Unassign_Click: unassign requested.", defaultLoglevel);
        ApplyDecision(false);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Button_ClearDecision_Click
    //
    // Clears the user's decision on the selected cell, so the cell follows the proposal
    // again.
    //
    // sender:  The Clear decision button.
    // e:       The routed event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void Button_ClearDecision_Click(object sender, RoutedEventArgs e)
    {
        DebugLog.Write(LogChannel.UI, "RoleBrowser.Button_ClearDecision_Click: clear requested.", defaultLoglevel);
        ApplyDecision(null);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Button_Refresh_Click
    //
    // Assesses the roles of the session characters and rebuilds the grid.
    //
    // sender:  The refresh button.
    // e:       The routed event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void Button_Refresh_Click(object sender, RoutedEventArgs e)
    {
        DebugLog.Write(LogChannel.UI, "RoleBrowser.Button_Refresh_Click: refresh requested.", defaultLoglevel);
        AssessAndRefresh();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Button_Reset_Click
    //
    // Clears the user's decisions in every plan, assesses the roles again, and rebuilds the
    // grid.
    //
    // sender:  The reset button.
    // e:       The routed event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void Button_Reset_Click(object sender, RoutedEventArgs e)
    {
        List<RolePlan> plans = RolePlanDirectory.Instance.GetAllPlans();

        DebugLog.Write(LogChannel.UI, "RoleBrowser.Button_Reset_Click: reset requested for " + plans.Count
            + " plan(s).", defaultLoglevel);

        foreach (RolePlan plan in plans)
        {
            plan.ResetOverrides();
        }

        AssessAndRefresh();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // CharacterList_SelectionChanged
    //
    // Shows the mitigation parts of the selected row in the detail box, and drops the role
    // cell selection.  With no row selected, which is the state after each refresh, the box is
    // emptied unless a role cell is selected.
    //
    // sender:  The character list.
    // e:       The selection change event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void CharacterList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RoleBrowserRow? row = CharacterList.SelectedItem as RoleBrowserRow;
        if (row == null)
        {
            if (_selectedRole == null)
            {
                DetailText.Text = string.Empty;
            }

            DebugLog.Write(LogChannel.UI, "RoleBrowser.CharacterList_SelectionChanged: no row selected.",
                defaultLoglevel);
            return;
        }

        _selectedCharacter = EntityId.None;
        _selectedRole = null;
        DetailText.Text = row.Detail;

        DebugLog.Write(LogChannel.UI, "RoleBrowser.CharacterList_SelectionChanged: showing detail for '"
            + row.Name + "', role cell selection dropped.", defaultLoglevel);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // RoleCell_Click
    //
    // Selects the clicked role cell and shows its detail in the detail box.  No plan is
    // changed.
    //
    // sender:  The button of the clicked cell.  Its Tag is the role and its DataContext is
    //          the row.
    // e:       The routed event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void RoleCell_Click(object sender, RoutedEventArgs e)
    {
        Button? button = sender as Button;
        if (button == null)
        {
            DebugLog.Write(LogChannel.UI, "RoleBrowser.RoleCell_Click: sender is not a button; ignored.",
                LogLevel.Warn);
            return;
        }

        CharacterRole? role = button.Tag as CharacterRole?;
        RoleBrowserRow? row = button.DataContext as RoleBrowserRow;
        if (role == null || row == null)
        {
            DebugLog.Write(LogChannel.UI, "RoleBrowser.RoleCell_Click: button has no role or no row; ignored.",
                LogLevel.Warn);
            return;
        }

        _selectedCharacter = row.EntityId;
        _selectedRole = role;

        DebugLog.Write(LogChannel.UI, "RoleBrowser.RoleCell_Click: '" + row.Name + "', "
            + role.Value.ToDisplayString() + " selected.", defaultLoglevel);

        ShowSelectedCell();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // CheckBox_Managed_Click
    //
    // Sets whether Glass may send input to the character of the clicked row, from the new
    // state of the check box.  The roles are then assessed again and the rows rebuilt.
    //
    // sender:  The check box.  Its DataContext is the row.
    // e:       The routed event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void CheckBox_Managed_Click(object sender, RoutedEventArgs e)
    {
        CheckBox? box = sender as CheckBox;
        if (box == null)
        {
            DebugLog.Write(LogChannel.UI, "RoleBrowser.CheckBox_Managed_Click: sender is not a check box; "
                + "ignored.", LogLevel.Warn);
            return;
        }

        RoleBrowserRow? row = box.DataContext as RoleBrowserRow;
        if (row == null)
        {
            DebugLog.Write(LogChannel.UI, "RoleBrowser.CheckBox_Managed_Click: check box has no row; ignored.",
                LogLevel.Warn);
            return;
        }

        bool managed = box.IsChecked == true;

        DebugLog.Write(LogChannel.UI, "RoleBrowser.CheckBox_Managed_Click: '" + row.Name + "': setting managed "
            + managed + ".", defaultLoglevel);

        RolePlan plan = RolePlanDirectory.Instance.GetCharacterPlan(row.EntityId);
        plan.SetManaged(row.EntityId, managed);
        AssessAndRefresh();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // CheckBox_DoNotTouch_Click
    //
    // Sets whether the character of the clicked row is marked do not touch, from the new
    // state of the check box.  The roles are then assessed again and the rows rebuilt.
    //
    // sender:  The check box.  Its DataContext is the row.
    // e:       The routed event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void CheckBox_DoNotTouch_Click(object sender, RoutedEventArgs e)
    {
        CheckBox? box = sender as CheckBox;
        if (box == null)
        {
            DebugLog.Write(LogChannel.UI, "RoleBrowser.CheckBox_DoNotTouch_Click: sender is not a check box; "
                + "ignored.", LogLevel.Warn);
            return;
        }

        RoleBrowserRow? row = box.DataContext as RoleBrowserRow;
        if (row == null)
        {
            DebugLog.Write(LogChannel.UI, "RoleBrowser.CheckBox_DoNotTouch_Click: check box has no row; ignored.",
                LogLevel.Warn);
            return;
        }

        bool doNotTouch = box.IsChecked == true;

        DebugLog.Write(LogChannel.UI, "RoleBrowser.CheckBox_DoNotTouch_Click: '" + row.Name
            + "': setting do not touch " + doNotTouch + ".", defaultLoglevel);

        RolePlan plan = RolePlanDirectory.Instance.GetCharacterPlan(row.EntityId);
        plan.SetDoNotTouch(row.EntityId, doNotTouch);
        AssessAndRefresh();
    }
}

///////////////////////////////////////////////////////////////////////////////////////////////
// RoleBrowserRow
//
// One row of the Role Browser grid: The display text for one character, its two settings,
// and one cell per role.  A value that is not known reads None.  Rows are immutable
// snapshots built per refresh.
///////////////////////////////////////////////////////////////////////////////////////////////
public class RoleBrowserRow
{
    public EntityId EntityId { get; }
    public string Name { get; }
    public string ClassName { get; }
    public string Level { get; }
    public bool Managed { get; }                    // true when Glass may send input to the character
    public bool DoNotTouch { get; }                 // true when other characters may not act on the character
    public List<RoleBrowserCell> Cells { get; }     // one cell per role, indexed by the role's value
    public string Detail { get; }

    private const string NotKnown = "None";

    ///////////////////////////////////////////////////////////////////////////////////////////
    // RoleBrowserRow (constructor)
    //
    // Builds the row for one character.  The level reads as not known when the character has
    // no value for it.  The two settings and the role cells are read from the plan.
    //
    // character:  The character to present.
    // plan:       The plan the character belongs to.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public RoleBrowserRow(Character character, RolePlan plan)
    {
        EntityId = character.EntityId;
        Name = character.Name;
        ClassName = character.Class.ToDisplayString();
        Level = ValueText(character.Level, string.Empty);
        Managed = plan.IsManaged(character.EntityId);
        DoNotTouch = plan.IsDoNotTouch(character.EntityId);
        Detail = BuildDetail(character);

        Dictionary<CharacterRole, RoleEntry> entries = plan.GetEntries(character.EntityId);
        Cells = new List<RoleBrowserCell>();
        foreach (CharacterRole role in Enum.GetValues<CharacterRole>())
        {
            entries.TryGetValue(role, out RoleEntry? entry);
            Cells.Add(new RoleBrowserCell(role, entry));
        }

        DebugLog.Write(LogChannel.UI, "RoleBrowserRow: '" + Name + "' " + ClassName + ", level " + Level
            + ", managed " + Managed + ", do not touch " + DoNotTouch + ", " + Cells.Count + " role cells.",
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

///////////////////////////////////////////////////////////////////////////////////////////////
// RoleBrowserCell
//
// One role cell of a Role Browser row: The marks shown in the grid for one character in one
// role, whether the character is assigned to the role, and the detail text that explains the
// cell.  Cells are immutable snapshots built per refresh.
///////////////////////////////////////////////////////////////////////////////////////////////
public class RoleBrowserCell
{
    private const string AssignedMark = "X";
    private const string OverrideMark = "*";
    private const string OpenChoiceMark = "?";

    public CharacterRole Role { get; }
    public bool IsAssigned { get; }
    public bool HasDecision { get; }        // true when the user decided this cell
    public string Text { get; }             // the marks shown in the grid
    public string Detail { get; }           // the state, values and reason, one per line

    ///////////////////////////////////////////////////////////////////////////////////////////
    // RoleBrowserCell (constructor)
    //
    // Builds the marks and the detail text for one role cell.  The marks are the assigned
    // mark, the override mark for a cell the user decided, and the open choice mark.  The
    // detail text gives the role and its state, then the entry's values, its reason, and a
    // line for an open choice.  With no entry the cell is not assigned, has no marks, and the
    // detail says the character is not a candidate.
    //
    // role:   The role of the cell.
    // entry:  The plan's entry for the character in the role, or null when it has none.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public RoleBrowserCell(CharacterRole role, RoleEntry? entry)
    {
        Role = role;

        if (entry == null)
        {
            IsAssigned = false;
            HasDecision = false;
            Text = string.Empty;
            Detail = role.ToDisplayString() + ": Not a candidate";
            DebugLog.Write(LogChannel.UI, "RoleBrowserCell: " + role.ToDisplayString() + ": no entry.",
                RoleBrowser.defaultLoglevel);
            return;
        }

        IsAssigned = entry.IsAssigned;
        HasDecision = entry.Override.HasValue;

        string marks = string.Empty;
        string state = "Not assigned";
        if (entry.IsAssigned)
        {
            marks = AssignedMark;
            state = "Assigned";
        }

        if (entry.Override.HasValue)
        {
            marks += OverrideMark;
            state += ", your decision";
        }
        else if (entry.IsProposed)
        {
            state += ", proposed";
        }

        List<string> lines = new List<string>();
        lines.Add(role.ToDisplayString() + ": " + state);

        if (entry.ValueText.Length > 0)
        {
            lines.Add(entry.ValueText);
        }

        if (entry.Reason.Length > 0)
        {
            lines.Add(entry.Reason);
        }

        if (entry.IsOpenChoice)
        {
            marks += OpenChoiceMark;
            lines.Add("Open choice");
        }

        Text = marks;
        Detail = string.Join(Environment.NewLine, lines);

        DebugLog.Write(LogChannel.UI, "RoleBrowserCell: " + role.ToDisplayString() + ": marks '" + Text + "', "
            + state + ".", RoleBrowser.defaultLoglevel);
    }
}

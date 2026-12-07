using Glass.Core;
using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Data.Repositories;
using System;
using System.Windows;
using System.Windows.Controls;

namespace Glass.ClientUI;

///////////////////////////////////////////////////////////////////////////////////////////////
// NewCharacterDialog
//
// Modal dialog for creating a new character. The server is passed in from the
// profile dialog and cannot be changed. The operator provides the character
// name and class, and either selects an existing account or creates a new one
// with an account ID and account name.
///////////////////////////////////////////////////////////////////////////////////////////////
public partial class NewCharacterDialog : Window
{
    ///////////////////////////////////////////////////////////////////////////////////////////
    // CreatedCharacter
    //
    // The character created by this dialog. Valid after the dialog closes with OK.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public Character CreatedCharacter { get; private set; } = new Character();

    ///////////////////////////////////////////////////////////////////////////////////////////
    // CreatedAccount
    //
    // The new account created in this dialog, holding the account id and account name.  Null
    // when an existing account was selected.  Valid after the dialog closes with OK.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public Account? CreatedAccount { get; private set; } = null;

    ///////////////////////////////////////////////////////////////////////////////////////////
    // _accounts
    //
    // The existing accounts, read from the database when the dialog opens.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private List<Account> _accounts = new List<Account>();

    ///////////////////////////////////////////////////////////////////////////////////////////
    // _creatingAccount
    //
    // True while a new account is being entered in the Account ID and Account Name boxes;
    // false while an existing account is selected in the combo box.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private bool _creatingAccount = false;

    ///////////////////////////////////////////////////////////////////////////////////////////
    // _editedCharacter
    //
    // The existing character being edited, which OK updates in place.  Null when the dialog
    // creates a new character.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private Character? _editedCharacter = null;

    ///////////////////////////////////////////////////////////////////////////////////////////
    // RenamedAccount
    //
    // The selected existing account with the new name entered in this dialog.  Null when a
    // new account was created or the selected account's name was not changed.  Valid after
    // the dialog closes with OK.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public Account? RenamedAccount { get; private set; } = null;

    ///////////////////////////////////////////////////////////////////////////////////////////
    // NewCharacterDialog
    //
    // Constructs the dialog and initializes controls. The server field is set
    // from the caller and is read-only.
    //
    // server:  The server name for the new character.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public NewCharacterDialog(string server)
    {
        InitializeComponent();
        CharacterServer.Text = server;
        PopulateClassComboBox();
        PopulateAccountComboBox();

        CharacterName.TextChanged += (s, e) => ValidateOK();
        AccountIdBox.TextChanged += (s, e) => ValidateOK();
        AccountNameBox.TextChanged += (s, e) => ValidateOK();
        ClassComboBox.SelectionChanged += (s, e) => ValidateOK();
        AccountComboBox.SelectionChanged += AccountComboBox_SelectionChanged;
        ButtonNewAccount.Click += ButtonNewAccount_Click;

        DebugLog.Write(LogChannel.General, "NewCharacterDialog: opened for server='" + server + "'.", LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // NewCharacterDialog
    //
    // Constructs the dialog for editing an existing character.  The title reads Edit
    // Character, the name is shown read-only, and the character's class and account are
    // selected.  A character whose account id has no account row is shown with no account
    // selected.
    //
    // character:  The character to edit.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public NewCharacterDialog(Character character) : this(character.Server)
    {
        _editedCharacter = character;
        Title = "Edit Character";
        CharacterName.Text = character.Name;
        CharacterName.IsReadOnly = true;
        ClassComboBox.SelectedItem = character.Class;

        Account? account = _accounts.FirstOrDefault(a => a.AccountId.Value == (uint)character.AccountId);
        if (account != null)
        {
            AccountComboBox.SelectedItem = account;
            DebugLog.Write(LogChannel.General, "NewCharacterDialog: editing '" + character.Name + "', account "
                + account + ".", LogLevel.Trace);
        }
        else
        {
            DebugLog.Write(LogChannel.General, "NewCharacterDialog: editing '" + character.Name + "', accountId="
                + character.AccountId + " has no account row, no account selected.", LogLevel.Warn);
        }

        ValidateOK();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // PopulateClassComboBox
    //
    // Fills the class combo box with all EQClass enum values.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void PopulateClassComboBox()
    {
        foreach (EQClass eqClass in Enum.GetValues(typeof(EQClass)))
        {
            ClassComboBox.Items.Add(eqClass);
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // PopulateAccountComboBox
    //
    // Reads every existing account from the database, keeps them in _accounts, and fills the
    // account combo box with them in account id order.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void PopulateAccountComboBox()
    {
        AccountGateway gateway = new AccountGateway();
        _accounts = gateway.GetAllAccounts();

        AccountComboBox.Items.Clear();
        foreach (Account account in _accounts)
        {
            AccountComboBox.Items.Add(account);
        }

        DebugLog.Write(LogChannel.General, "NewCharacterDialog.PopulateAccountComboBox: " + _accounts.Count
            + " accounts listed.", LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AccountComboBox_SelectionChanged
    //
    // Handles a change of selection in the account combo box.  Selecting an existing account
    // ends new account entry: the Account ID and Account Name boxes show the selected
    // account, Account ID is disabled, and Account Name stays enabled so the account can be
    // renamed.  A cleared selection leaves the boxes as they are.  OK is revalidated either
    // way.
    //
    // sender:  The combo box that raised the event.
    // e:       Event arguments.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AccountComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        Account? selected = AccountComboBox.SelectedItem as Account;

        if (selected != null)
        {
            _creatingAccount = false;
            AccountIdBox.IsEnabled = false;
            AccountNameBox.IsEnabled = true;
            AccountIdBox.Text = selected.AccountId.ToString();
            AccountNameBox.Text = selected.AccountName;

            DebugLog.Write(LogChannel.General, "NewCharacterDialog.AccountComboBox_SelectionChanged: selected account "
                + selected + ".", LogLevel.Trace);
        }
        else
        {
            DebugLog.Write(LogChannel.General, "NewCharacterDialog.AccountComboBox_SelectionChanged: selection cleared.",
                LogLevel.Trace);
        }

        ValidateOK();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ButtonNewAccount_Click
    //
    // Handles the New Account button.  Starts new account entry: the account combo box
    // selection is cleared, the Account ID and Account Name boxes are enabled, Account ID is
    // filled with one more than the highest existing account id (1 when there are none), and
    // Account Name is emptied.
    //
    // sender:  The button that raised the event.
    // e:       Event arguments.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void ButtonNewAccount_Click(object sender, RoutedEventArgs e)
    {
        uint nextAccountId = 1;
        foreach (Account account in _accounts)
        {
            if (account.AccountId.Value >= nextAccountId)
            {
                nextAccountId = account.AccountId.Value + 1;
            }
        }

        _creatingAccount = true;
        AccountComboBox.SelectedItem = null;
        AccountIdBox.IsEnabled = true;
        AccountNameBox.IsEnabled = true;
        AccountIdBox.Text = nextAccountId.ToString();
        AccountNameBox.Text = string.Empty;

        DebugLog.Write(LogChannel.General, "NewCharacterDialog.ButtonNewAccount_Click: new account entry started, "
            + "suggested accountId=" + nextAccountId + ".", LogLevel.Trace);

        ValidateOK();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ValidateOK
    //
    // Enables the OK button only when the character name and class are filled in and an
    // account is chosen.  While a new account is being entered, the account ID must be a
    // number not used by an existing account and the account name must not be empty;
    // otherwise an existing account must be selected in the combo box.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void ValidateOK()
    {
        bool nameValid = !string.IsNullOrWhiteSpace(CharacterName.Text);
        bool classValid = ClassComboBox.SelectedItem != null;
        bool accountValid = false;

        if (_creatingAccount)
        {
            bool idParsed = uint.TryParse(AccountIdBox.Text.Trim(), out uint newAccountId);
            bool idUnused = idParsed && (_accounts.Any(a => a.AccountId.Value == newAccountId) == false);
            bool accountNameValid = !string.IsNullOrWhiteSpace(AccountNameBox.Text);
            accountValid = idUnused && accountNameValid;

            DebugLog.Write(LogChannel.General, "NewCharacterDialog.ValidateOK: new account, idParsed=" + idParsed
                + " idUnused=" + idUnused + " accountNameValid=" + accountNameValid + ".", LogLevel.Trace);
        }
        else
        {
            accountValid = AccountComboBox.SelectedItem != null;

            DebugLog.Write(LogChannel.General, "NewCharacterDialog.ValidateOK: existing account selected="
                + accountValid + ".", LogLevel.Trace);
        }

        ButtonOK.IsEnabled = nameValid && classValid && accountValid;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Button_OK_Click
    //
    // Handles the OK button click.  Takes the account id of the selected account or of the
    // new account entered.  A new account is placed in CreatedAccount; a selected account
    // whose name was changed is placed in RenamedAccount.  When editing, the edited
    // character's class and account id are updated in place; otherwise a new character is
    // created from the form values.  Closes the dialog with a positive result.
    //
    // sender:  The button that raised the event.
    // e:       Event arguments.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void Button_OK_Click(object sender, RoutedEventArgs e)
    {
        AccountId accountId;

        if (_creatingAccount)
        {
            CreatedAccount = new Account
            {
                AccountId = (AccountId)uint.Parse(AccountIdBox.Text.Trim()),
                AccountName = AccountNameBox.Text.Trim()
            };
            accountId = CreatedAccount.AccountId;

            DebugLog.Write(LogChannel.General, "NewCharacterDialog.Button_OK_Click: new account " + CreatedAccount
                + ".", LogLevel.Trace);
        }
        else
        {
            Account selected = (Account)AccountComboBox.SelectedItem;
            accountId = selected.AccountId;
            string enteredName = AccountNameBox.Text.Trim();

            if (enteredName != selected.AccountName)
            {
                RenamedAccount = new Account
                {
                    AccountId = selected.AccountId,
                    AccountName = enteredName
                };

                DebugLog.Write(LogChannel.General, "NewCharacterDialog.Button_OK_Click: existing account " + selected
                    + " renamed to '" + enteredName + "'.", LogLevel.Trace);
            }
            else
            {
                DebugLog.Write(LogChannel.General, "NewCharacterDialog.Button_OK_Click: existing account " + selected
                    + ", name unchanged.", LogLevel.Trace);
            }
        }

        if (_editedCharacter != null)
        {
            _editedCharacter.Class = (EQClass)ClassComboBox.SelectedItem;
            _editedCharacter.AccountId = (int)accountId.Value;

            DebugLog.Write(LogChannel.General, "NewCharacterDialog.Button_OK_Click: updated character="
                + _editedCharacter.Name
                + " class=" + _editedCharacter.Class
                + " accountId=" + _editedCharacter.AccountId, LogLevel.Trace);
        }
        else
        {
            CreatedCharacter = new Character
            {
                Name = CharacterName.Text.Trim(),
                Server = CharacterServer.Text,
                Class = (EQClass)ClassComboBox.SelectedItem,
                AccountId = (int)accountId.Value
            };

            DebugLog.Write(LogChannel.General, "NewCharacterDialog.Button_OK_Click: created character="
                + CreatedCharacter.Name
                + " server=" + CreatedCharacter.Server
                + " class=" + CreatedCharacter.Class
                + " accountId=" + CreatedCharacter.AccountId, LogLevel.Trace);
        }

        DialogResult = true;
        Close();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Button_Cancel_Click
    //
    // Handles the Cancel button click. Closes the dialog with a negative result.
    //
    // sender:  The button that raised the event.
    // e:       Event arguments.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void Button_Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}

using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Data.Repositories;
using System.Windows;

namespace Glass;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// AccountPasswordDialog
//
// Sets the stored login password of one account or of every account.  The password is shown as it is typed.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public partial class AccountPasswordDialog : Window
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private readonly AccountGateway _accountGateway = new AccountGateway();
    private readonly List<Account> _accounts = new List<Account>();      // the accounts offered in the account selector

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // AccountPasswordDialog (constructor)
    //
    // Creates the dialog from its XAML and fills the account selector with every account in the database.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public AccountPasswordDialog()
    {
        InitializeComponent();

        _accounts.AddRange(_accountGateway.GetAllAccounts());
        AccountComboBox.ItemsSource = _accounts;
        if (_accounts.Count > 0)
        {
            AccountComboBox.SelectedIndex = 0;
        }

        DebugLog.Write(LogChannel.UI, "AccountPasswordDialog: opened with " + _accounts.Count + " accounts.",
            defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // AllAccounts_Click
    //
    // Enables the account selector when "All accounts" is unchecked, and disables it when checked.
    //
    // sender:  The All accounts checkbox.
    // e:       Event data, unused.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void AllAccounts_Click(object sender, RoutedEventArgs e)
    {
        bool allAccounts = AllAccountsCheckBox.IsChecked == true;
        AccountComboBox.IsEnabled = !allAccounts;
        DebugLog.Write(LogChannel.UI, "AccountPasswordDialog.AllAccounts_Click: all accounts " + allAccounts
            + ", account selector enabled " + !allAccounts + ".", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Save_Click
    //
    // Stores the typed password for every account when "All accounts" is checked, otherwise for the selected account,
    // reports the result on the Glass console, and closes the dialog.  An empty password clears the stored one.
    // Nothing is stored when no account is selected.
    //
    // sender:  The Save button.
    // e:       Event data, unused.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void Save_Click(object sender, RoutedEventArgs e)
    {
        string password = PasswordTextBox.Text;

        List<Account> targets = new List<Account>();
        if (AllAccountsCheckBox.IsChecked == true)
        {
            targets.AddRange(_accounts);
        }
        else
        {
            Account? selected = AccountComboBox.SelectedItem as Account;
            if (selected != null)
            {
                targets.Add(selected);
            }
        }

        if (targets.Count == 0)
        {
            DebugLog.Write(LogChannel.Console, "Account password: No account to store it for.", LogLevel.Info);
            DebugLog.Write(LogChannel.UI, "AccountPasswordDialog.Save_Click: no account selected, nothing stored.",
                LogLevel.Warn);
            return;
        }

        uint stored = 0;
        foreach (Account account in targets)
        {
            if (_accountGateway.StorePassword(account.AccountId, password))
            {
                stored++;
            }
        }

        string action = "stored";
        if (password.Length == 0)
        {
            action = "cleared";
        }

        DebugLog.Write(LogChannel.Console, "Password " + action + " for " + stored + " of " + targets.Count
            + " accounts.", LogLevel.Info);
        DebugLog.Write(LogChannel.UI, "AccountPasswordDialog.Save_Click: password " + action + " for " + stored
            + " of " + targets.Count + " accounts.", defaultLoglevel);
        Close();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Cancel_Click
    //
    // Closes the dialog without storing anything.
    //
    // sender:  The Cancel button.
    // e:       Event data, unused.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DebugLog.Write(LogChannel.UI, "AccountPasswordDialog.Cancel_Click: closed without storing.", defaultLoglevel);
        Close();
    }
}
using Glass.Core.Logging;
using Glass.Data.Models;
using Microsoft.Data.Sqlite;

namespace Glass.Data.Repositories;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// AccountGateway
//
// Reads and writes EverQuest login accounts in the Accounts table.  Holds no storage of its own.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class AccountGateway
{
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // StoreAccount
    //
    // Writes the account to the Accounts table, inserting a row for a new account id or replacing the login name of
    // an existing one.  An account whose id is None is not written.
    //
    // account:  The account to write.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void StoreAccount(Account account)
    {
        if (account.AccountId.Exists == false)
        {
            DebugLog.Write(LogChannel.Database, "AccountGateway.StoreAccount: account id is None, name='"
                + account.AccountName + "' not written.", LogLevel.Error);
            return;
        }

        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO Accounts (account_id, account_name) VALUES (@accountId, @accountName)
            ON CONFLICT(account_id) DO UPDATE SET account_name = excluded.account_name";
        cmd.Parameters.AddWithValue("@accountId", account.AccountId.Value);
        cmd.Parameters.AddWithValue("@accountName", account.AccountName);
        cmd.ExecuteNonQuery();

        DebugLog.Write(LogChannel.Database, "AccountGateway.StoreAccount: accountId=" + account.AccountId
            + " name='" + account.AccountName + "' written.", LogLevel.Trace);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetAccount
    //
    // Reads the account with the given id from the Accounts table.
    //
    // accountId:  The account id to look up.
    //
    // Returns the account, or null when the table has no row with that id.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public Account? GetAccount(AccountId accountId)
    {
        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT account_name FROM Accounts WHERE account_id = @accountId";
        cmd.Parameters.AddWithValue("@accountId", accountId.Value);

        object? result = cmd.ExecuteScalar();
        if (result == null)
        {
            DebugLog.Write(LogChannel.Database, "AccountGateway.GetAccount: accountId=" + accountId
                + " has no row.", LogLevel.Trace);
            return null;
        }

        Account account = new Account
        {
            AccountId = accountId,
            AccountName = (string)result
        };

        DebugLog.Write(LogChannel.Database, "AccountGateway.GetAccount: accountId=" + accountId
            + " name='" + account.AccountName + "'.", LogLevel.Trace);
        return account;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetAllAccounts
    //
    // Reads every account in the Accounts table.
    //
    // Returns the accounts ordered by account id; an empty list when the table has no rows.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public List<Account> GetAllAccounts()
    {
        List<Account> accounts = new List<Account>();

        using SqliteConnection conn = Database.Instance.Connect();
        conn.Open();

        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT account_id, account_name FROM Accounts ORDER BY account_id";

        using SqliteDataReader reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            accounts.Add(new Account
            {
                AccountId = (AccountId)(uint)reader.GetInt64(0),
                AccountName = reader.GetString(1)
            });
        }

        DebugLog.Write(LogChannel.Database, "AccountGateway.GetAllAccounts: read " + accounts.Count
            + " accounts.", LogLevel.Trace);
        return accounts;
    }
}
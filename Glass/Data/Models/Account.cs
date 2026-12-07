namespace Glass.Data.Models;

///////////////////////////////////////////////////////////////////////////////////////////////
// Account
//
// One EverQuest login account: Glass's number for the account and the account's login name.
// An account with no login name recorded has an empty AccountName.
///////////////////////////////////////////////////////////////////////////////////////////////
public class Account : IComparable
{
    public AccountId AccountId { get; set; } = AccountId.None;
    public string AccountName { get; set; } = string.Empty;

    ///////////////////////////////////////////////////////////////////////////////////////////
    // CompareTo
    //
    // Orders accounts by account id.  An object that is not an Account sorts after every
    // account.
    //
    // other:  The object to compare with.
    //
    // Returns less than zero when this account's id is lower, zero when equal, greater than
    // zero when higher.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public int CompareTo(object? other)
    {
        Account? otherAccount = other as Account;
        if (otherAccount == null)
        {
            return -1;
        }

        return AccountId.Value.CompareTo(otherAccount.AccountId.Value);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // ToString
    //
    // Formats the account for display as its id and login name.
    //
    // Returns the text "id: name".
    ///////////////////////////////////////////////////////////////////////////////////////////
    public override string ToString()
    {
        return AccountId + ": " + AccountName;
    }
}
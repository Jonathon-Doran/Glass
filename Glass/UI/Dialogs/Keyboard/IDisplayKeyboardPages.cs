//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// IDisplayKeyboardPages
//
// A display that shows one keyboard device's page: its key labels, momentary pressed keys, and toggle states.  Members
// are called on the display's own UI thread.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
using Glass.Controls;

public interface IDisplayKeyboardPages
{
    // Shows the given page name and key display states.
    void SetPage(string pageName, Dictionary<string, KeyDisplay> keys);

    // Sets or clears the momentary pressed visual for one key.
    void SetKeyDown(string keyName, bool isDown);

    // Redraws one key with the given display state.
    void UpdateKey(KeyDisplay keyDisplay);

    // Shows the display if hidden and hides it if shown.  Returns true if the display is shown afterward.
    bool ToggleVisibility();

    // Hides the display.
    void Hide();

    // Ends the display's lifetime.
    void Close();
}

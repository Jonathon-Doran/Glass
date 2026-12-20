using Glass.Data.Models;

namespace Glass.Core.Signals;

///////////////////////////////////////////////////////////////////////////////////////////////
// SignalLoginStageChanged
//
// Raised by AutologinManager when the login stage of an Inner Space session changes.
// Published on the thread the change was learned on: the UI thread for a stage reported by
// GlassVideo, the capture thread for a session entering the world.
///////////////////////////////////////////////////////////////////////////////////////////////
public class SignalLoginStageChanged
{
    public string SessionName { get; }              // Inner Space session name, e.g. "is5"
    public LoginStage Stage { get; }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // SignalLoginStageChanged (constructor)
    //
    // sessionName:  The Inner Space session whose stage changed.
    // stage:        The stage the session is now in.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public SignalLoginStageChanged(string sessionName, LoginStage stage)
    {
        SessionName = sessionName;
        Stage = stage;
    }
}
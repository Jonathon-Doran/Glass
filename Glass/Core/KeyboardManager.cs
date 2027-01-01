using Glass.Agents;
using Glass.Controls;
using Glass.Core.Logging;
using Glass.Core.Signals;
using Glass.Data.Models;
using Glass.Data.Repositories;
using Glass.Input;
using System.Windows.Threading;

namespace Glass.Core;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// KeyboardManager
//
// Owns all keyboard activity for the active profile.
// Creates and manages HidKeyInput, routes key events to commands based on
// the active page per device instance, and publishes the signals that keyboard
// page displays draw from.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class KeyboardManager
{
    private const LogLevel defaultLoglevel = LogLevel.Info;

    private readonly HidManager _hidManager = new HidManager();

    // Active page per device instance
    private readonly Dictionary<HidDeviceInstance, KeyPage> _activePages = new();

    // All pages for the active profile, keyed by (device instance, page name)
    private readonly Dictionary<(HidDeviceInstance Instance, string PageName), KeyPage> _pageCache = new();

    // Bindings per page ID
    private readonly Dictionary<int, List<KeyBinding>> _bindingCache = new();

    // Commands keyed by command ID
    private readonly Dictionary<int, Command> _commandCache = new();

    // Raised for every key state change from any device, regardless of profile state.
    // Allows test/diagnostic UI to observe raw key activity.
    public event EventHandler<HidKeyEventArgs>? KeyEvent;

    // Chord detectors keyed by device instance — created lazily on first key event
    private readonly Dictionary<HidDeviceInstance, ChordDetector> _chordDetectors = new();

    // Deferral window for chord detection
    private const int ChordWindowMs = 75;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // KeyboardManager
    //
    // Subscribes to the HidManager's key events and to agent orders.  No device is started.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public KeyboardManager()
    {
        _hidManager.KeyStateChanged += OnKeyStateChanged;
        GlassContext.SignalBus.Subscribe<SignalAgentOrdered>(OnAgentOrdered);
        DebugLog.Write(LogChannel.Input, "KeyboardManager: initialized.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Shutdown
    //
    // Stops the device lifecycle.  This is the end of the manager's lifetime.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Shutdown()
    {
        DebugLog.Write(LogChannel.Input, "KeyboardManager.Shutdown: shutting down.", defaultLoglevel);

        Stop();

        DebugLog.Write(LogChannel.Input, "KeyboardManager.Shutdown: complete.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // LoadProfile
    //
    // Loads pages and bindings for the given profile.
    // Creates HidKeyInput, starts device readers, creates OSD windows.
    // Sets the start page as active for each device instance.
    //
    // profileId:  The profile to load
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void LoadProfile(ProfileId profileId)
    {
        UnloadProfile();

        if (! profileId.Exists)
        {
            DebugLog.Write(LogChannel.Profiles, $"KeyboardManager.LoadProfile: profile {profileId} not found.", LogLevel.Warn);
            return;
        }

        ProfilePageGateway profilePageGateway = new ProfilePageGateway();
        List<ProfilePage> profilePages = profilePageGateway.GetPagesForProfile(profileId);

        if (profilePages.Count == 0)
        {
            DebugLog.Write(LogChannel.Profiles, $"KeyboardManager.LoadProfile: no pages assigned to profile '{profileId}'.", LogLevel.Warn);
            return;
        }

        KeyPageGateway pageGateway = new KeyPageGateway();
        KeyBindingGateway bindingGateway = new KeyBindingGateway();
        CommandGateway commandGateway = new CommandGateway();

        foreach (Command command in commandGateway.GetAllCommands())
        {
            _commandCache[command.Id] = command;
        }

        foreach (ProfilePage profilePage in profilePages)
        {
            KeyPage? page = pageGateway.GetPage(profilePage.KeyPageId);
            if (page == null)
            {
                DebugLog.Write(LogChannel.Profiles, $"KeyboardManager.LoadProfile: page id={profilePage.KeyPageId} not found, skipping.", LogLevel.Warn);
                continue;
            }

            List<KeyBinding> bindings = bindingGateway.GetBindingsForPage(page.Id);
            _bindingCache[page.Id] = bindings;

            foreach (HidDeviceInstance instance in _hidManager.GetConnectedInstances())
            {
                if (instance.Type != page.Device)
                {
                    continue;
                }

                _pageCache[(instance, page.Name)] = page;

                if (profilePage.IsStartPage)
                {
                    _activePages[instance] = page;
                    DebugLog.Write(LogChannel.Profiles, $"KeyboardManager.LoadProfile: start page for {instance} is '{page.Name}'.", defaultLoglevel);

                    PushOsdData(instance, page);
                }
            }
        }

        DebugLog.Write(LogChannel.Profiles, $"KeyboardManager.LoadProfile: loaded {profilePages.Count} pages {_commandCache.Count} commands.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // UnloadProfile
    //
    // Clears all cached profile data and publishes SignalKeyboardPagesUnloaded, so every keyboard page display is
    // emptied and hidden.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void UnloadProfile()
    {
        DebugLog.Write(LogChannel.Profiles, "KeyboardManager.UnloadProfile: unloading.", defaultLoglevel);

        _activePages.Clear();
        _pageCache.Clear();
        _bindingCache.Clear();
        _commandCache.Clear();

        GlassContext.SignalBus.Publish(new SignalKeyboardPagesUnloaded());

        DebugLog.Write(LogChannel.Profiles, "KeyboardManager.UnloadProfile: complete, pages unloaded signal published.",
            defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetCommandByName
    //
    // Finds a command among the commands loaded for the profile.
    //
    // name:     The command's name, compared without regard to letter case.
    //
    // Returns:  The command, with its steps, or null when no loaded command has that name.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public Command? GetCommandByName(string name)
    {
        foreach (Command command in _commandCache.Values)
        {
            if (string.Equals(command.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                DebugLog.Write(LogChannel.Input, "KeyboardManager.GetCommandByName: '" + name + "' is command id "
                    + command.Id + ".", defaultLoglevel);
                return command;
            }
        }

        DebugLog.Write(LogChannel.Input, "KeyboardManager.GetCommandByName: no loaded command is named '" + name
            + "'.", defaultLoglevel);
        return null;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ToggleOsd
    //
    // Publishes the device instance's active page when a profile is loaded, then publishes SignalKeyboardOsdToggled,
    // so the instance's page display is shown with current content, or hidden.
    //
    // instance:  The device instance whose OSD chord was pressed
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void ToggleOsd(HidDeviceInstance instance)
    {
        DebugLog.Write(LogChannel.Input, $"KeyboardManager.ToggleOsd: {instance}.", defaultLoglevel);

        if (_activePages.TryGetValue(instance, out KeyPage? page))
        {
            PushOsdData(instance, page);
        }
        else
        {
            DebugLog.Write(LogChannel.Input, $"KeyboardManager.ToggleOsd: no active page for {instance}, toggling "
                + "without page data.", defaultLoglevel);
        }

        GlassContext.SignalBus.Publish(new SignalKeyboardOsdToggled(instance));
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // PushOsdData
    //
    // Builds a KeyDisplay dictionary for the given page and publishes it in SignalKeyboardPageChanged.  A page with no
    // cached bindings is not published.
    //
    // instance:  The device instance
    // page:      The page to display
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void PushOsdData(HidDeviceInstance instance, KeyPage page)
    {
        if (!_bindingCache.TryGetValue(page.Id, out List<KeyBinding>? bindings))
        {
            DebugLog.Write(LogChannel.Input, $"KeyboardManager.PushOsdData: no bindings cached for page='{page.Name}', "
                + "nothing published.", LogLevel.Warn);
            return;
        }

        Dictionary<string, KeyDisplay> keys = new Dictionary<string, KeyDisplay>();

        foreach (KeyBinding binding in bindings)
        {
            string label = "-";

            if (binding.CommandId.HasValue && _commandCache.TryGetValue(binding.CommandId.Value, out Command? command))
            {
                label = !string.IsNullOrWhiteSpace(binding.Label)
                    ? binding.Label
                    : string.IsNullOrWhiteSpace(command.Label) ? command.Name : command.Label;
            }

            keys[binding.Key] = new KeyDisplay
            {
                KeyName = binding.Key,
                Label = label,
                KeyType = binding.KeyType,
                IsPressed = IsKeyOn(binding)
            };
        }

        GlassContext.SignalBus.Publish(new SignalKeyboardPageChanged(instance, page.Name, keys));

        DebugLog.Write(LogChannel.Input, $"KeyboardManager.PushOsdData: published {keys.Count} keys for "
            + $"page='{page.Name}' on {instance}.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnKeyStateChanged
    //
    // Fires for every key state change from any device.  Raises the raw
    // KeyEvent for diagnostic observers, publishes SignalKeyboardKeyStateChanged
    // for the key-down visual, then routes the event through the instance's
    // chord detector, which either fires a chord or passes the event on to
    // DispatchKey for normal bind execution.
    //
    // sender:  The HidManager that raised the event
    // e:       The key event, carrying key name, press state, and device instance
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnKeyStateChanged(object? sender, HidKeyEventArgs e)
    {
        KeyEvent?.Invoke(this, e);

        if (!e.Device.HasValue)
        {
            DebugLog.Write(LogChannel.Input, $"KeyboardManager.OnKeyStateChanged: key='{e.KeyName}' has no device instance, ignoring.", LogLevel.Warn);
            return;
        }

        HidDeviceInstance instance = e.Device.Value;

        GlassContext.SignalBus.Publish(new SignalKeyboardKeyStateChanged(instance, e.KeyName, e.IsPressed));

        ChordDetector detector = GetOrCreateChordDetector(instance);
        detector.HandleKey(e);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetOrCreateChordDetector
    //
    // Returns the chord detector for the given device instance, creating and
    // registering it on first use.  Chord registration is per device type:
    // the Dominator gets the OSD chord and a swallow-only entry for the
    // firmware test-mode chord, the Logitech boards get an OSD chord on
    // their outer G-keys.  Device types with no chords still get a detector,
    // which passes all traffic through.
    //
    // instance:  The device instance whose detector to fetch
    // Returns:   The detector bound to that instance
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private ChordDetector GetOrCreateChordDetector(HidDeviceInstance instance)
    {
        if (_chordDetectors.TryGetValue(instance, out ChordDetector? existing))
        {
            return existing;
        }

        DebugLog.Write(LogChannel.Input, $"KeyboardManager.GetOrCreateChordDetector: creating detector for {instance}.", defaultLoglevel);

        ChordDetector detector = new ChordDetector(ChordWindowMs, DispatchKey);

        switch (instance.Type)
        {
            case KeyboardType.DominatorX36:
                detector.AddChord("X-1", "X-2", () => ToggleOsd(instance), "OSD");
                detector.AddChord("X-1", "X-6", null, "FirmwareTestMode");
                break;

            case KeyboardType.G15:
                detector.AddChord("G1", "G3", () => ToggleOsd(instance), "OSD");
                break;

            case KeyboardType.G13:
                detector.AddChord("G1", "G2", () => ToggleOsd(instance), "OSD");
                break;

            default:
                DebugLog.Write(LogChannel.Input, $"KeyboardManager.GetOrCreateChordDetector: no chords defined for {instance.Type}.", defaultLoglevel);
                break;
        }

        _chordDetectors[instance] = detector;
        return detector;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // DispatchKey
    //
    // Executes normal bind dispatch for one key event that has passed through
    // chord detection.  Looks up the active page for the event's device
    // instance, finds a binding matching the key and trigger condition, and
    // executes its command.  Events with no device instance, no active page,
    // or no matching binding are logged and dropped.
    //
    // e:  The key event to dispatch, carrying key name, press state, and device instance
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void DispatchKey(HidKeyEventArgs e)
    {
        if (!e.Device.HasValue)
        {
            DebugLog.Write(LogChannel.Input, $"DispatchKey: key='{e.KeyName}' has no device instance, ignoring.", LogLevel.Warn);
            return;
        }

        HidDeviceInstance instance = e.Device.Value;

        if (!_activePages.TryGetValue(instance, out KeyPage? activePage))
        {
            DebugLog.Write(LogChannel.Input, $"KeyboardManager.DispatchKey: no active page for {instance}.", LogLevel.Warn);
            return;
        }

        if (!_bindingCache.TryGetValue(activePage.Id, out List<KeyBinding>? bindings))
        {
            DebugLog.Write(LogChannel.Input, $"KeyboardManager.DispatchKey: no bindings for page='{activePage.Name}'.", defaultLoglevel);
            return;
        }

        KeyBinding? binding = bindings.FirstOrDefault(b =>
            b.Key == e.KeyName &&
            (b.TriggerOn == TriggerOn.Both ||
            (e.IsPressed && b.TriggerOn == TriggerOn.Press) ||
            (!e.IsPressed && b.TriggerOn == TriggerOn.Release)));

        DebugLog.Write(LogChannel.Input, $"KeyboardManager.DispatchKey: key='{e.KeyName}' isPressed={e.IsPressed}.", defaultLoglevel);

        ExecuteCommand(binding, instance);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ExecuteCommand
    //
    // Executes all steps of a command for the triggering device instance.
    // Relay steps (key/text) are sent to ISXGlass via cmd_execute.
    // Page load steps are handled locally, and agent steps are given to the agents.  When a
    // toggle binding is switched off, only its agent steps run.
    //
    // command:       The command to execute
    // instance:      The device instance that triggered the command
    // target:        The relay group ID to execute on
    // roundrobin     Whether to round-robin within the target
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void ExecuteCommand(KeyBinding? binding, HidDeviceInstance instance)
    {
        if (binding == null)
        {
            DebugLog.Write(LogChannel.Input, "KeyboardManager.ExecuteCommand: binding is null.", LogLevel.Warn);
            return;
        }
        if (!binding.CommandId.HasValue)
        {
            DebugLog.Write(LogChannel.Input, $"KeyboardManager.ExecuteCommand: binding key='{binding.Key}' has no command.", LogLevel.Warn);
            return;
        }

        if (!_commandCache.TryGetValue(binding.CommandId.Value, out Command? command))
        {
            DebugLog.Write(LogChannel.Input, $"KeyboardManager.ExecuteCommand: commandId={binding.CommandId.Value} not found in cache.", defaultLoglevel);
            return;
        }

        int target = binding.Target;
        bool roundrobin = binding.RoundRobin;

        DebugLog.Write(LogChannel.Input, $"KeyboardManager.ExecuteCommand: command='{command.Name}' instance={instance} target={target} roundrobin={roundrobin}.", defaultLoglevel);


        if ((command.Steps == null) || (command.Steps.Count == 0))
        {
            DebugLog.Write(LogChannel.Input, $"KeyboardManager.ExecuteCommand: command='{command.Name}' has no steps.", defaultLoglevel);
            return;
        }

        if (binding.KeyType == KeyType.Toggle)
        {
            binding.IsToggled = !binding.IsToggled;
            DebugLog.Write(LogChannel.Input, $"KeyboardManager.ExecuteCommand: toggle key='{binding.Key}' isToggled={binding.IsToggled}.", defaultLoglevel);
            UpdateKeyToggleState(instance, binding);

            if (binding.RepeatIntervalMs > 0)
            {
                if (binding.IsToggled)
                {
                    string repeatMessage = $"cmd_repeat_start {command.Id} {target} {binding.RepeatIntervalMs} {(roundrobin ? 1 : 0)}";
                    DebugLog.Write(LogChannel.Input, $"KeyboardManager.ExecuteCommand: sending: {repeatMessage}", defaultLoglevel);
                    GlassContext.ISXGlassPipe.Send(repeatMessage);
                }
                else
                {
                    string stopMessage = $"cmd_repeat_stop {command.Id} {target}";
                    DebugLog.Write(LogChannel.Input, $"KeyboardManager.ExecuteCommand: sending: {stopMessage}", defaultLoglevel);
                    GlassContext.ISXGlassPipe.Send(stopMessage);
                }

                return;
            }

            // Turn off toggle behavior
            if (!binding.IsToggled)
            {
                foreach (CommandStep step in command.Steps.OrderBy(s => s.Sequence))
                {
                    if (step.Type == "agent")
                    {
                        ExecuteAgentOrder(step.Value);
                    }
                }

                DebugLog.Write(LogChannel.Input, $"KeyboardManager.ExecuteCommand: toggle off, only agent steps run.", defaultLoglevel);
                return;
            }
        }

        if (target > 0)
        {
            string message = $"cmd_execute {command.Id} {target} {(roundrobin ? 1 : 0)}";
            DebugLog.Write(LogChannel.Input, $"KeyboardManager.ExecuteCommand: sending: {message}", defaultLoglevel);
            GlassContext.ISXGlassPipe.Send(message);
        }
        else
        {
            DebugLog.Write(LogChannel.Input, $"KeyboardManager.ExecuteCommand: target={target} is not a valid group, skipping pipe send.", defaultLoglevel);
        }

        foreach (CommandStep step in command.Steps.OrderBy(s => s.Sequence))
        {
            DebugLog.Write(LogChannel.Input, $"KeyboardManager.ExecuteCommand: step={step.Sequence} type='{step.Type}' value='{step.Value}'.", defaultLoglevel);

            if (step.Type == "pageload")
            {
                ExecutePageLoad(instance, step.Value);
            }
            else if (step.Type == "agent")
            {
                ExecuteAgentOrder(step.Value);
            }
            else

            {
                DebugLog.Write(LogChannel.Input, $"KeyboardManager.ExecuteCommand: step type='{step.Type}' handled by ISXGlass.", defaultLoglevel);
            }
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // IsKeyOn
    //
    // Tells whether a toggle key is on.  When the key's command has an agent step, the state of the first agent order is
    // used.  Otherwise the key's own toggle state is used.  A momentary key is never on.
    //
    // binding:  The binding of the key
    //
    // Returns true when the key is on, false otherwise.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private bool IsKeyOn(KeyBinding binding)
    {
        if (binding.KeyType != KeyType.Toggle)
        {
            return false;
        }

        if (binding.CommandId.HasValue && _commandCache.TryGetValue(binding.CommandId.Value, out Command? command))
        {
            foreach (CommandStep step in command.Steps.OrderBy(s => s.Sequence))
            {
                if ((step.Type == "agent") && AgentOrderExtensions.TryParse(step.Value, out AgentOrder order))
                {
                    bool orderOn = AgentOrderState.Instance.IsOn(order);
                    DebugLog.Write(LogChannel.Input, "KeyboardManager.IsKeyOn: key='" + binding.Key + "' follows order "
                        + order + ", on=" + orderOn + ".", LogLevel.Trace);
                    return orderOn;
                }
            }
        }

        DebugLog.Write(LogChannel.Input, "KeyboardManager.IsKeyOn: key='" + binding.Key + "' on="
            + binding.IsToggled + ".", LogLevel.Trace);
        return binding.IsToggled;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnAgentOrdered
    //
    // Handles a change to an agent order.  Publishes the state of every toggle key on the active page of each device
    // instance, so a key that follows the order is drawn with its new state on every keyboard that shows it.  An order
    // given once changes no state and is ignored.
    //
    // signal:  The order, and what is being done with it
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnAgentOrdered(SignalAgentOrdered signal)
    {
        if (signal.Action == AgentOrderAction.Once)
        {
            DebugLog.Write(LogChannel.Input, "KeyboardManager.OnAgentOrdered: " + signal.Order
                + " was given once, no key to redraw.", LogLevel.Trace);
            return;
        }

        foreach (KeyValuePair<HidDeviceInstance, KeyPage> active in _activePages.ToList())
        {
            if (!_bindingCache.TryGetValue(active.Value.Id, out List<KeyBinding>? bindings))
            {
                DebugLog.Write(LogChannel.Input, "KeyboardManager.OnAgentOrdered: no bindings cached for page='"
                    + active.Value.Name + "', not redrawn.", LogLevel.Warn);
                continue;
            }

            foreach (KeyBinding binding in bindings)
            {
                if (binding.KeyType == KeyType.Toggle)
                {
                    UpdateKeyToggleState(active.Key, binding);
                }
            }
        }

        DebugLog.Write(LogChannel.Input, "KeyboardManager.OnAgentOrdered: toggle keys redrawn after " + signal.Order
            + " " + signal.Action + ".", LogLevel.Trace);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // UpdateKeyToggleState
    //
    // Publishes the current toggle state of a binding in SignalKeyboardToggleChanged.
    //
    // instance:  The device instance
    // binding:   The binding whose toggle state has changed
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void UpdateKeyToggleState(HidDeviceInstance instance, KeyBinding binding)
    {
        DebugLog.Write(LogChannel.Input, $"KeyboardManager.UpdateKeyToggleState: key='{binding.Key}' isToggled={binding.IsToggled}.", defaultLoglevel);

        string label = string.Empty;
        if (binding.CommandId.HasValue && _commandCache.TryGetValue(binding.CommandId.Value, out Command? command))
        {
            label = !string.IsNullOrWhiteSpace(binding.Label) ? binding.Label : command.Label;
        }

        KeyDisplay keyDisplay = new KeyDisplay
        {
            KeyName = binding.Key,
            Label = label,
            KeyType = binding.KeyType,
            IsPressed = IsKeyOn(binding)
        };

        GlassContext.SignalBus.Publish(new SignalKeyboardToggleChanged(instance, keyDisplay));
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ExecutePageLoad
    //
    // Switches the active page for the given device instance to the named page.
    // If the page is not found in the cache, logs and returns without changing state.
    //
    // instance:  The device instance to switch
    // pageName:  The name of the page to load
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void ExecutePageLoad(HidDeviceInstance instance, string pageName)
    {
        DebugLog.Write(LogChannel.Input, $"KeyboardManager.ExecutePageLoad: instance={instance} pageName='{pageName}'.", defaultLoglevel);

        if (!_pageCache.TryGetValue((instance, pageName), out KeyPage? page))
        {
            DebugLog.Write(LogChannel.Input, $"KeyboardManager.ExecutePageLoad: page='{pageName}' not found in cache for {instance}, ignoring.", defaultLoglevel);
            return;
        }

        _activePages[instance] = page;
        DebugLog.Write(LogChannel.Input, $"KeyboardManager.ExecutePageLoad: active page for {instance} set to '{page.Name}'.", defaultLoglevel);

        PushOsdData(instance, page);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ExecuteAgentOrder
    //
    // Gives the named agent order.  An order that is carried out one time is given once.  Any other order is turned on
    // when it is off, and off when it is on.  A name that is not an agent order is logged and ignored.
    //
    // orderName:  The name of the order, compared without regard to letter case
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void ExecuteAgentOrder(string orderName)
    {
        if (!AgentOrderExtensions.TryParse(orderName, out AgentOrder order))
        {
            DebugLog.Write(LogChannel.Input, "KeyboardManager.ExecuteAgentOrder: '" + orderName
                + "' is not an agent order, ignored.", LogLevel.Error);
            return;
        }

        AgentOrderAction action;
        if (order.IsOneShot())
        {
            action = AgentOrderAction.Once;
        }
        else if (AgentOrderState.Instance.IsOn(order))
        {
            action = AgentOrderAction.Off;
        }
        else
        {
            action = AgentOrderAction.On;
        }

        DebugLog.Write(LogChannel.Input, "KeyboardManager.ExecuteAgentOrder: giving " + order + ", action " + action
            + ".", defaultLoglevel);
        AgentOrderState.Instance.Give(order, action);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Start
    //
    // Starts the HidManager's device lifecycle.  Note that the manager may be started/stopped without shutting down Glass.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Start()
    {
        DebugLog.Write(LogChannel.Input, "KeyboardManager.Start: starting HidManager.", defaultLoglevel);

        _hidManager.Start();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Stop
    //
    // Stops the HidManager's device lifecycle.  The manager, its event
    // subscription, and the OSD windows all survive so Start can run again.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void Stop()
    {
        DebugLog.Write(LogChannel.Input, "KeyboardManager.Stop: stopping HidManager.", defaultLoglevel);

        _hidManager.Stop();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // IsDeviceConnected
    //
    // Returns true if a reader is currently running for the given device type.
    //
    // type:  The keyboard type to check
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool IsDeviceConnected(KeyboardType type)
    {
        return _hidManager.IsDeviceConnected(type);
    }
}

using Glass.Agents.Healing;
using Glass.Agents.Loadout;
using Glass.ClientUI;
using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Memory;
using Glass.Core.Signals;
using Glass.Data;
using Glass.Data.Models;
using Glass.Data.Repositories;
using Glass.Input;
using Glass.Network.Capture;
using Glass.Network.Protocol;
using Glass.World;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Glass;

public partial class MainWindow : Window
{
    [DllImport("user32.dll")]
    static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
    private BarMonitorWindow? _barMonitorWindow = null;
    private KeyboardOsdHost? _keyboardOsdHost = null;

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MainWindow
    //
    // Initializes UI, database, pipe managers, keyboard manager, and logging.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public MainWindow()
    {
        InitializeComponent();
        InitializeLogging();

        SetDatabaseMenuState(false);
        AutoLoadDatabase();

        GlassContext.ProfileManager = new ProfileManager();

        if (Database.IsInitialized)
        {
            MachineGateway machineRepo = new MachineGateway();
            GlassContext.CurrentMachine = machineRepo.GetOrCreate(Environment.MachineName);
            DebugLog.Write(LogChannel.General, $"MainWindow: current machine id={GlassContext.CurrentMachine.Id} name='{GlassContext.CurrentMachine.Name}'.", LogLevel.Trace);
            if (GlassContext.CurrentMachine.Devices.Count == 0)
            {
                DebugLog.Write(LogChannel.General, "MainWindow: no devices configured for this machine.", LogLevel.Warn);
            }
        }

        GlassContext.ISXGlassPipe = new PipeManager("ISXGlass", "ISXGlass_Commands", "ISXGlass_Notify");
        GlassContext.ISXGlassPipe.Connected += () => Dispatcher.Invoke(() => SetISXGlassStatus(true));
        GlassContext.ISXGlassPipe.Disconnected += () => Dispatcher.Invoke(() => SetISXGlassStatus(false));
        GlassContext.ISXGlassPipe.MessageReceived += msg => Dispatcher.Invoke(() => GlassContext.ProfileManager.HandleISXGlassMessage(msg));
        GlassContext.ISXGlassPipe.Start();

        GlassContext.KeyboardManager = new KeyboardManager();
        GlassContext.KeyboardManager.Start();

        GlassContext.GlassVideoPipe = new PipeManager("GlassVideo", "GlassVideo_Cmd", "GlassVideo_Notify");
        GlassContext.GlassVideoPipe.Connected += () => Dispatcher.Invoke(() => SetGlassVideoStatus(true));
        GlassContext.GlassVideoPipe.Disconnected += () => Dispatcher.Invoke(() =>
        {
            SetGlassVideoStatus(false);
            DebugLog.Write(LogChannel.Sessions, "GlassVideo disconnected.", LogLevel.Trace);
        });
        GlassContext.GlassVideoPipe.Start();

        GlassContext.BufferPool = new BufferPool(
            new uint[] { 16, 64, 256, 512, 640, 768, 1024, 2048, 16384, 65536, 262144, 524288 },
            new uint[] { 1000, 10000, 10000, 8000, 8000, 8000, 2000, 2000, 2000, 30, 30, 20 });
        GcMonitor.Start(5);

        GlassContext.SignalBus = new SignalBus();
        GlassContext.PacketBus = new PacketBus();
        GlassContext.SignalBus.Subscribe<SignalUcsKeepaliveChanged>(OnUcsKeepaliveChanged);

        ProtocolStackBootstrap.Initialize();
        GlassContext.SessionRegistry.AllSessionsDisconnected += OnAllSessionsDisconnected;

        GlassContext.AutologinManager = new AutologinManager();
        GlassContext.GlassVideoPipe.MessageReceived += msg => Dispatcher.Invoke(() => GlassContext.AutologinManager.HandleGlassVideoMessage(msg));

        GcMonitor.Start(5);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Window_Loaded
    //
    // Brings up the display for keyboard OSDs and agent output.  When the BarMonitorPnpId setting holds a value, the bar
    // monitor window is opened; if it cannot be placed on the bar monitor, it is closed.  When there is no bar monitor
    // window, the keyboard OSDs are shown as standalone windows instead.
    //
    // sender:  The main window.
    // e:       Event data, unused.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        string pnpId = Properties.Settings.Default.BarMonitorPnpId;
        if (string.IsNullOrWhiteSpace(pnpId))
        {
            DebugLog.Write(LogChannel.UI, "MainWindow.Window_Loaded: BarMonitorPnpId is empty, no bar monitor on this "
                + "machine; keyboard OSDs shown as windows.", LogLevel.Trace);
            _keyboardOsdHost = new KeyboardOsdHost(device => new KeyboardOsdWindow(device.Type));
            return;
        }

        BarMonitorWindow barMonitor = new BarMonitorWindow();
        barMonitor.Show();
        if (!barMonitor.IsPlaced)
        {
            barMonitor.Close();
            DebugLog.Write(LogChannel.UI, "MainWindow.Window_Loaded: bar monitor window for PnP id '" + pnpId
                + "' could not be placed and was closed; keyboard OSDs shown as windows.", LogLevel.Warn);
            _keyboardOsdHost = new KeyboardOsdHost(device => new KeyboardOsdWindow(device.Type));
            return;
        }

        _barMonitorWindow = barMonitor;
        DebugLog.Write(LogChannel.UI, "MainWindow.Window_Loaded: bar monitor window opened for PnP id '" + pnpId
            + "'.", LogLevel.Trace);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // Window_Closing
    //
    // Stops the pipe manager and keyboard manager cleanly before the window closes.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        DebugLog.Write(LogChannel.General, "MainWindow.Window_Closing: shutting down.", LogLevel.Trace);
        if (_barMonitorWindow != null)
        {
            _barMonitorWindow.Close();
            _barMonitorWindow = null;
            DebugLog.Write(LogChannel.UI, "MainWindow.Window_Closing: bar monitor window closed.", LogLevel.Trace);
        }
        if (_keyboardOsdHost != null)
        {
            _keyboardOsdHost.Close();
            _keyboardOsdHost = null;
            DebugLog.Write(LogChannel.UI, "MainWindow.Window_Closing: keyboard OSD host closed.", LogLevel.Trace);
        }
        DebugLog.Shutdown();

        GlassContext.KeyboardManager.UnloadProfile();
        GlassContext.KeyboardManager.Shutdown();

        await GlassContext.ISXGlassPipe.StopAsync();
        GlassContext.ISXGlassPipe.Dispose();

        await GlassContext.GlassVideoPipe.StopAsync();
        GlassContext.GlassVideoPipe.Dispose();

        GlassContext.FocusTracker.Stop();
    }

    private void InitializeLogging()
    {
        GlassDebugLogHandler glassDebugLogHandler = new GlassDebugLogHandler("glass.log");
        DebugLog.AddHandler(LogSink.GlassDebugLogfile, glassDebugLogHandler);

        DebugLog.Route(LogChannel.General, LogSink.GlassDebugLogfile);
        DebugLog.Route(LogChannel.ISXGlass, LogSink.GlassDebugLogfile);
        DebugLog.Route(LogChannel.Pipes, LogSink.GlassDebugLogfile);
        DebugLog.Route(LogChannel.Video, LogSink.GlassDebugLogfile);
        DebugLog.Route(LogChannel.Sessions, LogSink.GlassDebugLogfile);
        DebugLog.Route(LogChannel.Database, LogSink.GlassDebugLogfile);
        DebugLog.Route(LogChannel.LowNetwork, LogSink.GlassDebugLogfile);
        DebugLog.Route(LogChannel.Network, LogSink.GlassDebugLogfile);
        DebugLog.Route(LogChannel.Fields, LogSink.GlassDebugLogfile);
        DebugLog.Route(LogChannel.Opcodes, LogSink.GlassDebugLogfile);
        DebugLog.Route(LogChannel.Inference, LogSink.GlassDebugLogfile);

        GlassDebugLogHandler aux1Handler = new GlassDebugLogHandler("datalog.log", false, GlassDebugLogHandler.DataLogCopies);
        DebugLog.AddHandler(LogSink.Aux1LogFile, aux1Handler);
        DebugLog.Route(LogChannel.DataLogging, LogSink.Aux1LogFile);

        GlassDebugLogHandler aux2Handler = new GlassDebugLogHandler("session.log");
        DebugLog.Route(LogChannel.Sessions, LogSink.Aux2LogFile);
        DebugLog.AddHandler(LogSink.Aux2LogFile, aux2Handler);

        GlassDebugLogHandler aux3Handler = new GlassDebugLogHandler("input.log");
        DebugLog.AddHandler(LogSink.Aux3LogFile, aux3Handler);

        GlassDebugLogHandler aux4Handler = new GlassDebugLogHandler("inference.log");
        DebugLog.AddHandler(LogSink.Aux4LogFile, aux4Handler);
        DebugLog.Route(LogChannel.InferenceDebug, LogSink.Aux4LogFile);

        GlassDebugLogHandler aux5Handler = new GlassDebugLogHandler("ui.log");
        DebugLog.AddHandler(LogSink.Aux5LogFile, aux5Handler);
        DebugLog.Route(LogChannel.UI, LogSink.Aux5LogFile);

        // Every Error message from any channel, routed or not; overwritten on each run
        GlassDebugLogHandler errorHandler = new GlassDebugLogHandler("errors.log");
        DebugLog.AddHandler(LogSink.ErrorLogfile, errorHandler);

        // This is the main window's console
        GlassConsoleLogHandler consoleHandler = new GlassConsoleLogHandler(ConsoleOutput, ConsoleScroller);
        DebugLog.AddHandler(LogSink.GlassConsole, consoleHandler);
        DebugLog.Route(LogChannel.Console, LogSink.GlassConsole);

        DebugLog.SetMinimumLevel(LogLevel.Info);        // restrict log entries to Info or above

        DebugLog.Write(LogChannel.General, "MainWindow: logging initialized", LogLevel.Trace);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetISXGlassStatus
    //
    // Updates the ISXGlass connection status indicator.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void SetISXGlassStatus(bool connected)
    {
        ISXGlassStatusIndicator.Fill = connected
            ? new SolidColorBrush(Colors.LimeGreen)
            : new SolidColorBrush(Colors.Red);
        ISXGlassStatusText.Text = connected ? "ISXGlass: Connected" : "ISXGlass: Not Connected";
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetGlassVideoStatus
    //
    // Updates the GlassVideo connection status indicator.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void SetGlassVideoStatus(bool connected)
    {
        GlassVideoStatusIndicator.Fill = connected
            ? new SolidColorBrush(Colors.LimeGreen)
            : new SolidColorBrush(Colors.Red);
        GlassVideoStatusText.Text = connected ? "GlassVideo: Connected" : "GlassVideo: Not Connected";
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnUcsKeepaliveChanged
    //
    // Handles SignalUcsKeepaliveChanged.  Queues an update of the UCS keepalive status indicator
    // to the UI thread: green with "UCS Keepalive: Running" when the keepalive is on, red with
    // "UCS Keepalive: Stopped" when it is off.
    //
    // signal:  The signal carrying the new keepalive state.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnUcsKeepaliveChanged(SignalUcsKeepaliveChanged signal)
    {
        bool running = signal.Running;
        DebugLog.Write(LogChannel.General, "MainWindow.OnUcsKeepaliveChanged: running=" + running
            + ", queueing indicator update.", LogLevel.Trace);

        Dispatcher.BeginInvoke(new Action(() =>
        {
            UcsKeepaliveStatusIndicator.Fill = running
                ? new SolidColorBrush(Colors.LimeGreen)
                : new SolidColorBrush(Colors.Red);
            UcsKeepaliveStatusText.Text = running ? "UCS Keepalive: Running" : "UCS Keepalive: Stopped";
        }));
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // UcsKeepaliveStatus_MouseLeftButtonUp
    //
    // Handles a click on the UCS keepalive status indicator.  Toggles the UCS keepalive.
    //
    // sender:  The status bar panel holding the indicator.
    // e:       Mouse event arguments; not inspected.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void UcsKeepaliveStatus_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        DebugLog.Write(LogChannel.General, "MainWindow.UcsKeepaliveStatus_MouseLeftButtonUp: toggling UCS keepalive.",
            LogLevel.Trace);
        GlassContext.ProfileManager.ToggleUcsKeepalive();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetDatabaseMenuState
    //
    // Enables or disables menu items that require an open database.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void SetDatabaseMenuState(bool isOpen)
    {
        MenuEdit.IsEnabled = isOpen;
        MenuSessions.IsEnabled = isOpen;
        MenuTools.IsEnabled = isOpen;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SaveLastDatabasePath
    //
    // Persists the last opened database path to user settings.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void SaveLastDatabasePath(string path)
    {
        Properties.Settings.Default.LastDatabasePath = path;
        Properties.Settings.Default.Save();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // AutoLoadDatabase
    //
    // Reopens the last database on startup if it still exists.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void AutoLoadDatabase()
    {
        var path = Properties.Settings.Default.LastDatabasePath;
        if (!string.IsNullOrEmpty(path) && File.Exists(path))
        {
            Database.Open(path);
            SetDatabaseMenuState(true);
            BuildRecentProfilesMenu();
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // BuildRecentProfilesMenu
    //
    // Rebuilds the recent profiles list.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void BuildRecentProfilesMenu()
    {
        var recent = RecentProfiles.Get();

        var editItemsToRemove = MenuEdit.Items.OfType<MenuItem>()
            .Where(i => i.Tag as string == "recent")
            .ToList();
        foreach (var item in editItemsToRemove)
        {
            MenuEdit.Items.Remove(item);
        }

        var sessionItemsToRemove = MenuSessions.Items.OfType<MenuItem>()
            .Where(i => i.Tag as string == "recent")
            .ToList();
        foreach (var item in sessionItemsToRemove)
        {
            MenuSessions.Items.Remove(item);
        }

        var firstSeparatorIndex = MenuEdit.Items.OfType<Separator>()
            .Select(s => MenuEdit.Items.IndexOf(s))
            .FirstOrDefault();

        foreach (var name in recent)
        {
            var editItem = new MenuItem { Header = name, Tag = "recent" };
            editItem.Click += (s, e) =>
            {
                var dialog = new ProfileDialog(name) { Owner = this };
                dialog.ShowDialog();
            };
            MenuEdit.Items.Insert(firstSeparatorIndex + 1, editItem);

            var sessionItem = new MenuItem { Header = name, Tag = "recent" };
            sessionItem.Click += async (s, e) =>
            {
                DebugLog.Write(LogChannel.Profiles, "MainWindow.BuildRecentProfilesMenu: recent item launching '"
                    + name + "'.", LogLevel.Trace);
                await LaunchNamedProfile(name);
            };
            MenuSessions.Items.Add(sessionItem);
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ToggleOsd_Click
    //
    // Toggles the OSD for the device type on the clicked menu item's Tag.
    //
    // sender:  The clicked MenuItem
    // e:       Unused
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void ToggleOsd_Click(object sender, RoutedEventArgs e)
    {
        if ((sender is not MenuItem menuItem) || (menuItem.Tag is not KeyboardType deviceType))
        {
            DebugLog.Write(LogChannel.Input, "MainWindow.ToggleOsd_Click: sender has no KeyboardType tag, ignoring.", LogLevel.Warn);
            return;
        }

        DebugLog.Write(LogChannel.Input, $"MainWindow.ToggleOsd_Click: toggling OSD for device={deviceType}.", LogLevel.Trace);
        GlassContext.KeyboardManager.ToggleOsd(new HidDeviceInstance(deviceType, 1, string.Empty));
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RefreshDeviceMenuItems
    //
    // Enables or disables each device-type item in a menu based on whether
    // a reader is currently running for that device type.
    //
    // items:  The MenuItem.Items collection to refresh
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void RefreshDeviceMenuItems(ItemCollection items)
    {
        foreach (object item in items)
        {
            if (item is not MenuItem menuItem || menuItem.Tag is not KeyboardType deviceType)
            {
                continue;
            }

            bool connected = GlassContext.KeyboardManager.IsDeviceConnected(deviceType);
            menuItem.IsEnabled = connected;

            DebugLog.Write(LogChannel.Input, $"MainWindow.RefreshDeviceMenuItems: device={deviceType} connected={connected}.", LogLevel.Trace);
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MenuKeyTest_SubmenuOpened
    //
    // Refreshes IsEnabled on each device-type item under the Key Test submenu.
    //
    // sender:  The Key Test MenuItem raising the event
    // e:       Unused
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void MenuKeyTest_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        RefreshDeviceMenuItems(MenuKeyTest.Items);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MenuToggleOsd_SubmenuOpened
    //
    // Refreshes IsEnabled on each device-type item under the Toggle OSD submenu.
    //
    // sender:  The Toggle OSD MenuItem raising the event
    // e:       Unused
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void MenuToggleOsd_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        RefreshDeviceMenuItems(MenuToggleOsd.Items);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ConsoleInput_KeyDown
    //
    // Sends console input to ISXGlass when Enter is pressed.
    // Lines prefixed with '/' are handled locally by Glass.
    //
    // sender:  The clicked MenuItem
    // e:       Unused
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////

    private void ConsoleInput_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter)
            return;

        var input = ConsoleInput.Text.Trim();
        if (string.IsNullOrEmpty(input))
            return;

        DebugLog.Write(LogChannel.Input, $"> {input}");

        if (input.StartsWith("/"))
        {
            HandleLocalCommand(input.Substring(1));
        }
        else
        {
            GlassContext.ISXGlassPipe.Send(input);
        }

        ConsoleInput.Clear();
        e.Handled = true;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // HandleLocalCommand
    //
    // Local command handler.  These are the "/" commands entered on the Glass console.
    //
    // cmd:  A command entered on the console
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void HandleLocalCommand(string cmd)
    {
        var parts = cmd.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            ShowLocalCommandUsage();
            return;
        }

        switch (parts[0].ToLower())
        {
            case "screenshot":
                {
                    if (parts.Length < 2)
                    {
                        DebugLog.Write(LogChannel.Console, "Usage: /screenshot <slotId>", LogLevel.Info);
                        break;
                    }
                    if (!int.TryParse(parts[1], out int slotId))
                    {
                        DebugLog.Write(LogChannel.Console, "screenshot: invalid slot id.", LogLevel.Warn);
                        break;
                    }
                    GlassContext.GlassVideoPipe.Send($"screenshot {slotId}");
                    DebugLog.Write(LogChannel.Console, $"Screenshot requested for slot {slotId}.", LogLevel.Trace);
                    break;
                }

            case "debugnextframe":
                GlassContext.GlassVideoPipe.Send($"debugnextframe");
                break;

            case "start":
                StartMovementExperiment();
                break;

            case "stop":
                StopMovementExperiment();
                break;

            case "ucs":
                {
                    if (parts.Length == 2)
                    {
                        if (parts[1].ToLower() == "on")
                        {
                            GlassContext.ProfileManager.StartUcsKeepalive();
                            return;
                        }
                        else if (parts[1].ToLower() == "off")
                        {
                            GlassContext.ProfileManager.StopUcsKeepalive();
                            return;
                        }

                    }

                    DebugLog.Write(LogChannel.Console, "usage: /ucs {on,off}", LogLevel.Info);

                    break;
                }
            case "rankheals":
                {
                    if (parts.Length < 2)
                    {
                        DebugLog.Write(LogChannel.Console, "Usage: /rankheals <character name>", LogLevel.Info);
                        break;
                    }
                    CharacterRepository.Instance.Load();
                    Character? character = CharacterRepository.Instance.GetByName(parts[1]);
                    if (character == null)
                    {
                        DebugLog.Write(LogChannel.Console, "No character named '" + parts[1] + "'", LogLevel.Info);
                        break;
                    }

                    LoadoutAdvisor.RankHeals(character);
                    break;
                }
            case "recommendheals":
                {
                    if (parts.Length < 2)
                    {
                        DebugLog.Write(LogChannel.Console, "Usage: /recommendheals <character name>", LogLevel.Info);
                        break;
                    }

                    CharacterRepository.Instance.Load();
                    Character? character = CharacterRepository.Instance.GetByName(parts[1]);
                    if (character == null)
                    {
                        DebugLog.Write(LogChannel.Console, "No character named '" + parts[1] + "'", LogLevel.Info);
                        break;
                    }

                    LoadoutAdvisor.RecommendHeals(character);
                    break;
                }
            case "ignore":
                {
                    if (parts.Length < 2)
                    {
                        DebugLog.Write(LogChannel.Console, "Usage: /ignore <character name>", LogLevel.Info);
                        break;
                    }

                    if (!HealingCoordinator.Instance.Ignore(parts[1]))
                    {
                        DebugLog.Write(LogChannel.Console, "No character named '" + parts[1] + "'.", LogLevel.Info);
                        break;
                    }

                    DebugLog.Write(LogChannel.Console, "Ignoring " + parts[1] + ".", LogLevel.Info);
                    break;
                }
            case "unignore":
                {
                    if (parts.Length < 2)
                    {
                        DebugLog.Write(LogChannel.Console, "Usage: /unignore <character name>", LogLevel.Info);
                        break;
                    }

                    if (!HealingCoordinator.Instance.Unignore(parts[1]))
                    {
                        DebugLog.Write(LogChannel.Console, "No character named '" + parts[1] + "'.", LogLevel.Info);
                        break;
                    }

                    DebugLog.Write(LogChannel.Console, parts[1] + " is no longer ignored.", LogLevel.Info);
                    break;
                }
            case "face":
                {
                    const uint DefaultHeadingWaitMilliseconds = 1500;   // heading wait used when the command gives none

                    if (parts.Length < 2)
                    {
                        DebugLog.Write(LogChannel.Console, "Usage: /face <character name> [heading wait ms]",
                            LogLevel.Info);
                        break;
                    }

                    Character? character = CharacterRepository.Instance.GetByName(parts[1]);
                    if (character == null)
                    {
                        DebugLog.Write(LogChannel.Console, "No character named '" + parts[1] + "'.", LogLevel.Info);
                        break;
                    }

                    uint headingWaitMilliseconds = DefaultHeadingWaitMilliseconds;
                    if (parts.Length >= 3)
                    {
                        if (uint.TryParse(parts[2], out headingWaitMilliseconds) == false)
                        {
                            DebugLog.Write(LogChannel.Console, "face: '" + parts[2]
                                + "' is not a heading wait in milliseconds.  Usage: /face <character name> [heading wait ms]",
                                LogLevel.Info);
                            break;
                        }
                    }

                    DebugLog.Write(LogChannel.General, "MainWindow.HandleLocalCommand: face for " + character.Name
                        + " with heading wait " + headingWaitMilliseconds + " ms.", LogLevel.Trace);
                    TurnToFaceTarget(character, headingWaitMilliseconds);
                    break;
                }
            case "loct":
                ReportTargetLocation();
                break;
            case "turntest":
                {
                    if (parts.Length < 2)
                    {
                        DebugLog.Write(LogChannel.Console, "Usage: /turntest <character name>", LogLevel.Info);
                        break;
                    }

                    Character? character = CharacterRepository.Instance.GetByName(parts[1]);
                    if (character == null)
                    {
                        DebugLog.Write(LogChannel.Console, "turntest: No character named '" + parts[1] + "'.",
                            LogLevel.Info);
                        break;
                    }

                    RunTurnTest(character);
                    break;
                }
            case "runtest":
                {
                    if (parts.Length < 3)
                    {
                        DebugLog.Write(LogChannel.Console, "Usage: /runtest <character name> <hold ms>",
                            LogLevel.Info);
                        break;
                    }

                    Character? character = CharacterRepository.Instance.GetByName(parts[1]);
                    if (character == null)
                    {
                        DebugLog.Write(LogChannel.Console, "runtest: No character named '" + parts[1] + "'.",
                            LogLevel.Info);
                        break;
                    }

                    uint holdMilliseconds;
                    if ((uint.TryParse(parts[2], out holdMilliseconds) == false) || (holdMilliseconds == 0))
                    {
                        DebugLog.Write(LogChannel.Console, "runtest: '" + parts[2]
                            + "' is not a hold length in milliseconds.  Usage: /runtest <character name> <hold ms>",
                            LogLevel.Info);
                        break;
                    }

                    DebugLog.Write(LogChannel.General, "MainWindow.HandleLocalCommand: runtest for " + character.Name
                        + " with hold " + holdMilliseconds + " ms.", LogLevel.Trace);
                    RunRunTest(character, holdMilliseconds);
                    break;
                }
            default:
                DebugLog.Write(LogChannel.Console, $"Unknown command: {parts[0]}", LogLevel.Info);
                ShowLocalCommandUsage();
                break;
        }
    }

    void ShowLocalCommandUsage()
    {
        DebugLog.Write(LogChannel.Console, "screenshot <slot>:  save a screenshot from the designated slot next frame", LogLevel.Info);
        DebugLog.Write(LogChannel.Console, "debugnextframe:  generic debug action for GlassVideo to occur next frame only", LogLevel.Info);
        DebugLog.Write(LogChannel.Console, "ucs {on,off}:   turn the UCS service on or off", LogLevel.Info);
        DebugLog.Write(LogChannel.Console, "rankheals <name>:  rank the heal spells in a character's spellbook", LogLevel.Info);
        DebugLog.Write(LogChannel.Console, "recommendheals <name>:  recommend heal spells for a character's loadout", LogLevel.Info);
        DebugLog.Write(LogChannel.Console, "ignore <name>:  the healing agent ignores a character (not a ward, not a healer)", LogLevel.Info);
        DebugLog.Write(LogChannel.Console, "unignore <name>:  the healing agent stops ignoring a character", LogLevel.Info);
        DebugLog.Write(LogChannel.Console, "face <name> [heading wait ms]:  turn a character to face its current target, waiting that long after each turn (default 1500)", LogLevel.Info);
        DebugLog.Write(LogChannel.Console, "loct:  print the position and heading stored for the current character's target", LogLevel.Info);
        DebugLog.Write(LogChannel.Console, "turntest <name>:  hold the turn-left key for a series of lengths and print the degrees turned", LogLevel.Info);
        DebugLog.Write(LogChannel.Console, "runtest <name> <hold ms>:  hold the forward key for that long and print the position updates and distance", LogLevel.Info);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // OnAllSessionsDisconnected
    //
    // Called when all EQ sessions have disconnected.  Queues the protocol stack teardown and the
    // tools menu update to the UI thread, so they run after the current packet has finished
    // dispatch.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void OnAllSessionsDisconnected()
    {
        DebugLog.Write(LogChannel.Sessions, "MainWindow.OnAllSessionsDisconnected: all sessions disconnected, "
            + "queueing teardown to the UI thread.", LogLevel.Trace);

        Dispatcher.BeginInvoke(new Action(() =>
        {
            DebugLog.Write(LogChannel.Sessions, "MainWindow.OnAllSessionsDisconnected: clearing active profile.",
                LogLevel.Trace);
            ProtocolStackBootstrap.Teardown();
            UpdateToolsMenuState();
        }));
    }


    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MenuItem_NewDatabase_Click
    //
    // Prompts the user to create a new database file.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void MenuItem_NewDatabase_Click(object sender, RoutedEventArgs e)
    {
        var defaultDir = System.IO.Path.GetDirectoryName(Database.DefaultPath)!;
        Directory.CreateDirectory(defaultDir);

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Create New Database",
            FileName = "glass.db",
            DefaultExt = ".db",
            Filter = "SQLite Database|*.db",
            InitialDirectory = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Glass")
        };

        if (dialog.ShowDialog() == true)
        {
            Database.Create(dialog.FileName);
            DebugLog.Write(LogChannel.Database, $"Database created: {dialog.FileName}", LogLevel.Trace);
        }

        SaveLastDatabasePath(dialog.FileName);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MenuItem_OpenDatabase_Click
    //
    // Prompts the user to open an existing database file.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void MenuItem_OpenDatabase_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Open Database",
            DefaultExt = ".db",
            Filter = "SQLite Database|*.db",
            InitialDirectory = System.IO.Path.GetDirectoryName(Database.DefaultPath)!
        };

        if (dialog.ShowDialog() == true)
        {
            Database.Open(dialog.FileName);
            SetDatabaseMenuState(true);
            DebugLog.Write(LogChannel.Database, $"Database opened: {dialog.FileName}", LogLevel.Trace);
        }

        SaveLastDatabasePath(dialog.FileName);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MenuItem_Exit_Click
    //
    // Shuts down the application.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void MenuItem_Exit_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();


    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MenuItem_ManageProfile_Click
    //
    // Opens the select profile dialog and launches the chosen profile for editing.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void MenuItem_ManageProfile_Click(object sender, RoutedEventArgs e)
    {
        var select = new SelectProfileDialog { Owner = this };
        if ((select.ShowDialog() == true) && (select.SelectedProfileName != null))
        {
            var dialog = new ProfileDialog(select.SelectedProfileName) { Owner = this };
            if (dialog.ShowDialog() == true)
            {
                BuildRecentProfilesMenu();
            }
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // MenuItem_Settings_Click
    //
    // Placeholder for settings dialog.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    ///////////////////////////////////////////////////////////////////////////////////////////

    private void MenuItem_Settings_Click(object sender, RoutedEventArgs e) 
    {
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // MenuItem_Launch_Click
    //
    // Opens the profile launch dialog and launches the chosen profile.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private async void MenuItem_Launch_Click(object sender, RoutedEventArgs e)
    {
        ProfileLaunchDialog select = new ProfileLaunchDialog { Owner = this };
        if ((select.ShowDialog() != true) || (select.SelectedProfileName == null))
        {
            DebugLog.Write(LogChannel.Profiles, "MainWindow.MenuItem_Launch_Click: no profile chosen.", LogLevel.Trace);
            return;
        }

        DebugLog.Write(LogChannel.Profiles, "MainWindow.MenuItem_Launch_Click: launching '"
            + select.SelectedProfileName + "'.", LogLevel.Trace);
        await LaunchNamedProfile(select.SelectedProfileName);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MenuItem_NewProfile_Click
    //
    // Opens the new profile dialog and rebuilds the recent profiles menu on save.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////

    private void MenuItem_NewProfile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ProfileDialog { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            BuildRecentProfilesMenu();
        }
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MenuItem_Status_Click
    //
    // Sends a status request to ISXGlass.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////

    private void MenuItem_Status_Click(object sender, RoutedEventArgs e)
    {
        GlassContext.ISXGlassPipe.Send("status");
        DebugLog.Write(LogChannel.ISXGlass, "Status requested.", LogLevel.Trace);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MenuItem_ManageCommands_Click
    //
    // Opens the Manage Commands dialog.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void MenuItem_ManageCommands_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ManageCommandsDialog { Owner = this };
        dialog.ShowDialog();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MenuItem_ManageKeyAliases_Click
    //
    // Opens the Manage Key Aliases dialog.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void MenuItem_ManageKeyAliases_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ManageKeyAliasesDialog { Owner = this };
        dialog.ShowDialog();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ManageMachines_Click
    //
    // Opens the Manage Machines dialog.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void ManageMachines_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ManageMachinesDialog { Owner = this };
        dialog.ShowDialog();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MenuItem_AccountPassword_Click
    //
    // Opens the Account Password dialog.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void MenuItem_AccountPassword_Click(object sender, RoutedEventArgs e)
    {
        AccountPasswordDialog dialog = new AccountPasswordDialog();
        dialog.Owner = this;
        dialog.ShowDialog();
        DebugLog.Write(LogChannel.General, "MainWindow.MenuItem_AccountPassword_Click: Account Password dialog closed.",
            LogLevel.Trace);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ManageVideoSources_Click
    //
    // Opens the Manage Video Sources dialog.
    // Passes a scaling factor if an active profile is loaded, enabling the position overlay feature.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void ManageVideoSources_Click(object sender, RoutedEventArgs e)
    {
        ManageVideoSourcesDialog dialog = new ManageVideoSourcesDialog() { Owner = this };
        dialog.ShowDialog();

        DebugLog.Write(LogChannel.Input, "MainWindow.ManageVideoSources_Click: dialog closed.", LogLevel.Trace);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ManageVideoDestinations_Click
    //
    // Opens the Manage Video Destinations dialog.
    // Passes the active layout ID so the dialog can convert overlay coordinates to slot-relative.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void ManageVideoDestinations_Click(object sender, RoutedEventArgs e)
    {
        int? layoutId = GlassContext.ProfileManager.ActiveProfile?.GetLayoutId();
        if (layoutId == null)
        {
            DebugLog.Write(LogChannel.Input, "ManageVideoDestinations_Click: no layout assigned", LogLevel.Warn);
            return;
        }
        ManageVideoDestinationsDialog dialog = new ManageVideoDestinationsDialog(layoutId.Value) { Owner = this };
        dialog.ShowDialog();
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // KeyTest_Click
    //
    // Opens the Key Test dialog for the device type on the clicked menu item's Tag.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void KeyTest_Click(object sender, RoutedEventArgs e)
    {
        if ((sender is not MenuItem menuItem) || (menuItem.Tag is not KeyboardType deviceType))
        {
            DebugLog.Write(LogChannel.Input, "MainWindow.KeyTest_Click: sender has no KeyboardType tag, ignoring.", LogLevel.Warn);
            return;
        }

        DebugLog.Write(LogChannel.Input, $"MainWindow.KeyTest_Click: opening Key Test dialog for device={deviceType}.", LogLevel.Info);

        KeyTestDialog dialog = new KeyTestDialog(deviceType) { Owner = this };
        dialog.Show();
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Pcap_Click
    //
    // Handles the Tools > Pcap Test menu item.  Opens a file dialog to select
    // a pcap file, sets the current patch level to the latest Live patch as a
    // placeholder (pcap files do not yet carry patch metadata), constructs
    // the demux and file reader, and processes the file.  Logs an opcode
    // summary per stream per connection after processing.
    //
    // sender:  The menu item that raised the event.
    // e:       Standard event args; not inspected.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private async void Pcap_Click(object sender, RoutedEventArgs e)
    {
        Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog();
        dialog.Filter = "Pcap files (*.pcap;*.pcapng)|*.pcap;*.pcapng|All files (*.*)|*.*";
        dialog.Title = "Select a packet capture file";

        bool? result = dialog.ShowDialog();
        if (result != true)
        {
            return;
        }


        PatchLevel patchLevel = GlassContext.PatchRegistry.LoadLatestPatchLevel("Test");
        GlassContext.CurrentPatchLevel = patchLevel;

        DebugLog.Write(LogChannel.General,
            "Pcap_Click: patch level set to latest Live (pcap metadata not yet supported)",  LogLevel.Trace);
        OpcodeDispatch.RebuildForCurrentPatchLevel();
        CharacterRepository.Instance.Load();
        DebugLog.Write(LogChannel.Console, "Character repository holds " +
            CharacterRepository.Instance.GetAll().Count + " characters", LogLevel.Info);

        // disable the menu item while this is running, so that we do not get concurrent reads
        MenuItem? menuItem = sender as MenuItem;
        if (menuItem != null)
        {
            menuItem.IsEnabled = false;
        }
        PcapProgressPanel.Visibility = Visibility.Visible;
        PcapProgressText.Text = "Scanning...";
        PcapProgressBar.Value = 0;

        string filePath = dialog.FileName;
        DebugLog.Write(LogChannel.General, "Pcap_Click: replaying capture '" + filePath + "'", LogLevel.Info);

        SessionDemux router = new SessionDemux();
        PcapFileReader reader = new PcapFileReader(router);

        Progress<int> progress = new Progress<int>(percent =>
        {
            PcapProgressBar.Value = percent;
            PcapProgressText.Text = "Loading " + percent + "%";
        });

        int routed = await Task.Run(() => reader.ProcessFile(filePath, null, progress));

        // Re-enable the menu
        PcapProgressPanel.Visibility = Visibility.Collapsed;

        if (menuItem != null)
        {
            menuItem.IsEnabled = true;
        }

        DebugLog.Write(LogChannel.Network, "Pcap_Click: " + routed + " packets routed", LogLevel.Info);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MenuItem_GenerateEQUI_Click
    //
    // Generates EQ client files for all characters in the database.
    // Writes to the "UI Files" folder next to the Glass executable.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void MenuItem_GenerateEQUI_Click(object sender, RoutedEventArgs e)
    {
        DebugLog.Write(LogChannel.General, "MainWindow.MenuItem_GenerateEQUI_Click: generating EQ UI files.", LogLevel.Trace);

        string outputDirectory = Glass.Properties.Settings.Default.ClientFilesPath;

        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            DebugLog.Write(LogChannel.General, "MainWindow.MenuItem_GenerateEQUI_Click: ClientFilesDirectory not configured.", LogLevel.Error);
            MessageBox.Show("Please configure the Client Files Directory in settings before generating.", "Not Configured", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!Directory.Exists(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
            DebugLog.Write(LogChannel.General, $"MainWindow.MenuItem_GenerateEQUI_Click: created output directory '{outputDirectory}'.", LogLevel.Trace);
        }

        CharacterRepository.Instance.Load();
        var characters = CharacterRepository.Instance.GetAll();

        DebugLog.Write(LogChannel.General, $"MainWindow.MenuItem_GenerateEQUI_Click: generating files for {characters.Count} characters.", LogLevel.Trace);

        var eqClientGenerator = new EqClientFileGenerator(outputDirectory);
        var hotbuttonGenerator = new HotbuttonFileGenerator(outputDirectory);
        var uiGenerator = new UiFileGenerator(outputDirectory);

        foreach (var character in characters)
        {
            DebugLog.Write(LogChannel.Console, $"generating for '{character.Name}.{character.Server}'.", LogLevel.Info);
            eqClientGenerator.Generate(character);
            hotbuttonGenerator.Generate(character);
            uiGenerator.Generate(character);
        }

        DebugLog.Write(LogChannel.Console, $"Done. {characters.Count} characters processed.", LogLevel.Info);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // MenuItem_GroupBrowser_Click
    //
    // Opens a modeless Group Browser owned by this window.
    //
    // sender:  The menu item.
    // e:       The routed event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void MenuItem_GroupBrowser_Click(object sender, RoutedEventArgs e)
    {
        GroupBrowser browser = new GroupBrowser();
        browser.Owner = this;
        browser.Show();
        DebugLog.Write(LogChannel.General, "MainWindow.MenuItem_GroupBrowser_Click: Group Browser opened",
            LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // MenuItem_RoleBrowser_Click
    //
    // Opens a modeless Role Browser owned by this window.
    //
    // sender:  The menu item.
    // e:       The routed event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void MenuItem_RoleBrowser_Click(object sender, RoutedEventArgs e)
    {
        RoleBrowser browser = new RoleBrowser();
        browser.Owner = this;
        browser.Show();
        DebugLog.Write(LogChannel.General, "MainWindow.MenuItem_RoleBrowser_Click: Role Browser opened",
            LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // MenuItem_AABrowser_Click
    //
    // Opens a modeless AA Browser owned by this window.
    //
    // sender:  The menu item.
    // e:       The routed event args.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void MenuItem_AABrowser_Click(object sender, RoutedEventArgs e)
    {
        AABrowser browser = new AABrowser();
        browser.Owner = this;
        browser.Show();
        DebugLog.Write(LogChannel.General, "MainWindow.MenuItem_AABrowser_Click: AA Browser opened",
            LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // LaunchNamedProfile
    //
    // Launches the named profile.  When no profile is active, loads the profile to read its
    // server type, sets the current patch level to the latest level for that server type, and
    // rebuilds opcode dispatch before launching.  When a profile is active, the launch request
    // is passed on without changing the patch level.
    //
    // profileName:  The name of the profile to launch.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private async Task LaunchNamedProfile(string profileName)
    {
        DebugLog.Write(LogChannel.Console, "Launching profile '" + profileName + "'.", LogLevel.Info);


        if (GlassContext.ProfileManager.HasActiveProfile)
        {
            DebugLog.Write(LogChannel.Profiles, "MainWindow.LaunchNamedProfile: a profile is active, passing '"
                + profileName + "' on without changing the patch level.", LogLevel.Trace);
            await GlassContext.ProfileManager.LaunchProfile(profileName);
            return;
        }

        ProfileRepository repo = ProfileRepository.Instance;
        repo.LoadProfile(profileName);
        string serverType = repo.GetServerType();

        GlassContext.CurrentPatchLevel = GlassContext.PatchRegistry.LoadLatestPatchLevel(serverType);
        DebugLog.Write(LogChannel.Profiles, "MainWindow.LaunchNamedProfile: patch level set for serverType="
            + serverType, LogLevel.Trace);
        OpcodeDispatch.RebuildForCurrentPatchLevel();

        DebugLog.Write(LogChannel.Console, "Patch level loaded.", LogLevel.Info);

        bool launched = await GlassContext.ProfileManager.LaunchProfile(profileName);
        if (!launched)
        {
            DebugLog.Write(LogChannel.Profiles, "MainWindow.LaunchNamedProfile: '" + profileName
                + "' was not launched.", LogLevel.Error);
            return;
        }

        DebugLog.Write(LogChannel.Profiles, "MainWindow.LaunchNamedProfile: '" + profileName + "' launched.",
            LogLevel.Trace);
        UpdateToolsMenuState();
    }

    private void UpdateToolsMenuState()
    {
        ManageVideoSourcesMenuItem.IsEnabled = GlassContext.ProfileManager.HasActiveProfile;
        ManageVideoDestinationsMenuItem.IsEnabled = GlassContext.ProfileManager.HasActiveProfile;
    }

    // =====================================================================
    // Movement experiment test harness
    //
    // Drives the leader character through randomized chord-based movement
    // for the purpose of recording human following behavior against it.
    //
    // Public interface:
    //   StartMovementExperiment() - spawns a background thread running the loop
    //   StopMovementExperiment()  - signals the thread to stop and waits for it
    //
    // Target group: 9 (hardcoded for test purposes)
    // Command IDs:
    //   35 = start running forward (hold)
    //   36 = stop running forward (release)
    //   37 = start turning left (hold)
    //   38 = stop turning left (release)
    //   39 = start turning right (hold)
    //   40 = stop turning right (release)
    //
    // All key holds are at least 100ms per the ISXGlass minimum.
    // =====================================================================

    private Thread? _movementExperimentThread;
    private ManualResetEventSlim? _movementExperimentStopSignal;
    private readonly object _movementExperimentLock = new object();

    private const int MovementTargetGroup = 21;

    private const int CommandStartRunning = 35;
    private const int CommandStopRunning = 36;
    private const int CommandStartTurnLeft = 37;
    private const int CommandStopTurnLeft = 38;
    private const int CommandStartTurnRight = 39;
    private const int CommandStopTurnRight = 40;


    // ---------------------------------------------------------------------
    // StartMovementExperiment
    //
    // Spawns a background thread that runs the movement loop.
    // Safe to call when the experiment is already running - second call
    // is ignored.
    // ---------------------------------------------------------------------
    public void StartMovementExperiment()
    {
        lock (_movementExperimentLock)
        {
            if (_movementExperimentThread != null)
            {
                DebugLog.Write(LogChannel.General, "Movement experiment already running, ignoring start request", LogLevel.Trace);
                return;
            }

            _movementExperimentStopSignal = new ManualResetEventSlim(false);

            ManualResetEventSlim stopSignal = _movementExperimentStopSignal;

            _movementExperimentThread = new Thread(() => RunMovementLoop(stopSignal));
            _movementExperimentThread.IsBackground = true;
            _movementExperimentThread.Name = "MovementExperiment";

            DebugLog.Write(LogChannel.General, "Movement experiment starting", LogLevel.Trace);

            _movementExperimentThread.Start();
        }
    }


    // ---------------------------------------------------------------------
    // StopMovementExperiment
    //
    // Signals the movement loop to stop, waits for the thread to exit,
    // and guarantees all movement keys are released.
    // Safe to call when no experiment is running.
    // ---------------------------------------------------------------------
    public void StopMovementExperiment()
    {
        Thread? threadToJoin = null;
        ManualResetEventSlim? signalToSet = null;

        lock (_movementExperimentLock)
        {
            if (_movementExperimentThread == null)
            {
                DebugLog.Write(LogChannel.General, "Movement experiment not running, ignoring stop request", LogLevel.Trace);
                return;
            }

            threadToJoin = _movementExperimentThread;
            signalToSet = _movementExperimentStopSignal;

            _movementExperimentThread = null;
            _movementExperimentStopSignal = null;
        }

        DebugLog.Write(LogChannel.General, "Movement experiment stop requested", LogLevel.Trace);

        signalToSet?.Set();

        bool joined = threadToJoin.Join(TimeSpan.FromSeconds(5));

        if (!joined)
        {
            DebugLog.Write(LogChannel.General, "Movement experiment thread did not exit within 5 seconds", LogLevel.Trace);
        }

        // Defensive release in case the thread didn't get a chance
        ReleaseAllMovementKeys();

        signalToSet?.Dispose();

        DebugLog.Write(LogChannel.General, "Movement experiment stopped", LogLevel.Trace);
    }


    // ---------------------------------------------------------------------
    // RunMovementLoop
    //
    // Runs on a dedicated background thread. Holds forward continuously,
    // periodically chords left/right or briefly stops. Exits when the stop
    // signal is set.
    // ---------------------------------------------------------------------
    private void RunMovementLoop(ManualResetEventSlim stopSignal)
    {
        Random rng = new Random();

        try
        {
            // Start running forward
            SendCommand(CommandStartRunning);

            if (stopSignal.Wait(150))
            {
                return;
            }

            while (!stopSignal.IsSet)
            {
                // Quiet period between actions (jittered 4-8 seconds)
                int quietMs = rng.Next(4000, 8001);

                if (stopSignal.Wait(quietMs))
                {
                    break;
                }

                // Pick an action
                int actionRoll = rng.Next(0, 100);

                if (actionRoll < 40)
                {
                    // Chord left
                    int durationMs = rng.Next(300, 1001);
                    SendCommand(CommandStartTurnLeft);

                    if (stopSignal.Wait(durationMs))
                    {
                        SendCommand(CommandStopTurnLeft);
                        break;
                    }

                    SendCommand(CommandStopTurnLeft);
                }
                else if (actionRoll < 80)
                {
                    // Chord right
                    int durationMs = rng.Next(300, 1001);
                    SendCommand(CommandStartTurnRight);

                    if (stopSignal.Wait(durationMs))
                    {
                        SendCommand(CommandStopTurnRight);
                        break;
                    }

                    SendCommand(CommandStopTurnRight);
                }
                else
                {
                    // Brief stop, then resume
                    SendCommand(CommandStopRunning);

                    int stopDurationMs = rng.Next(500, 5001);

                    if (stopSignal.Wait(stopDurationMs))
                    {
                        break;
                    }

                    SendCommand(CommandStartRunning);
                }
            }
        }
        finally
        {
            ReleaseAllMovementKeys();
        }
    }


    // ---------------------------------------------------------------------
    // ReleaseAllMovementKeys
    //
    // Sends release commands for forward, left, and right to ensure no key
    // is stuck down when the experiment ends.
    // ---------------------------------------------------------------------
    private void ReleaseAllMovementKeys()
    {
        SendCommand(CommandStopRunning);
        SendCommand(CommandStopTurnLeft);
        SendCommand(CommandStopTurnRight);
    }


    // ---------------------------------------------------------------------
    // SendCommand
    //
    // Sends a cmd_execute message to ISXGlass targeting the configured
    // movement group. Roundrobin is disabled.
    // ---------------------------------------------------------------------
    private void SendCommand(int commandId)
    {
        string message = $"cmd_execute {commandId} {MovementTargetGroup} 0";
        GlassContext.ISXGlassPipe.Send(message);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TurnSample
    //
    // One measured result of holding a turn key: the length of the hold and the mean number of degrees the
    // character turned.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private struct TurnSample
    {
        public uint HoldMilliseconds;   // how long the turn key was held
        public float Degrees;           // mean degrees turned for that hold
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // MeasuredTurns
    //
    // Mean degrees turned for each key hold length, measured over five runs on 2026-12-24.  Ordered from the
    // shortest hold to the longest.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static readonly TurnSample[] MeasuredTurns =
    {
        new TurnSample { HoldMilliseconds = 50, Degrees = 0.7f },
        new TurnSample { HoldMilliseconds = 100, Degrees = 3.3f },
        new TurnSample { HoldMilliseconds = 150, Degrees = 5.9f },
        new TurnSample { HoldMilliseconds = 200, Degrees = 8.3f },
        new TurnSample { HoldMilliseconds = 250, Degrees = 14.0f },
        new TurnSample { HoldMilliseconds = 300, Degrees = 17.4f },
        new TurnSample { HoldMilliseconds = 400, Degrees = 29.8f },
        new TurnSample { HoldMilliseconds = 500, Degrees = 46.8f },
        new TurnSample { HoldMilliseconds = 750, Degrees = 88.5f },
        new TurnSample { HoldMilliseconds = 1000, Degrees = 127.7f }
    };

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // HoldForTurn
    //
    // Returns how long a turn key must be held to turn a character by a number of degrees, from the measured
    // turns.  A turn no larger than the first measured row uses that row's hold, a turn between two rows is
    // interpolated between them, and a turn larger than the last row adds time at the full turn rate.
    //
    // degrees:  The size of the turn, in degrees.  Never negative.
    //
    // Returns:  The hold length in milliseconds.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private static uint HoldForTurn(float degrees)
    {
        const float FullRateDegreesPerSecond = 168.7f;      // measured turn rate once a turn is at full speed

        TurnSample first = MeasuredTurns[0];
        if (degrees <= first.Degrees)
        {
            DebugLog.Write(LogChannel.Console, "MainWindow.HoldForTurn: " + degrees.ToString("F1")
                + " degrees is no larger than the first measured row, hold " + first.HoldMilliseconds + " ms.",
                LogLevel.Trace);
            return first.HoldMilliseconds;
        }

        for (uint index = 1; index < MeasuredTurns.Length; index++)
        {
            TurnSample lower = MeasuredTurns[index - 1];
            TurnSample upper = MeasuredTurns[index];
            if (degrees <= upper.Degrees)
            {
                float fraction = (degrees - lower.Degrees) / (upper.Degrees - lower.Degrees);
                float holdBetween = lower.HoldMilliseconds
                    + (fraction * (upper.HoldMilliseconds - lower.HoldMilliseconds));
                uint interpolatedHold = (uint)Math.Round(holdBetween);
                DebugLog.Write(LogChannel.Console, "MainWindow.HoldForTurn: " + degrees.ToString("F1")
                    + " degrees lies between the " + lower.HoldMilliseconds + " ms and " + upper.HoldMilliseconds
                    + " ms rows, hold " + interpolatedHold + " ms.", LogLevel.Trace);
                return interpolatedHold;
            }
        }

        TurnSample last = MeasuredTurns[MeasuredTurns.Length - 1];
        float extraMilliseconds = ((degrees - last.Degrees) / FullRateDegreesPerSecond) * 1000.0f;
        uint extendedHold = (uint)Math.Round(last.HoldMilliseconds + extraMilliseconds);
        DebugLog.Write(LogChannel.Console, "MainWindow.HoldForTurn: " + degrees.ToString("F1")
            + " degrees is beyond the last measured row, hold " + extendedHold + " ms.", LogLevel.Trace);
        return extendedHold;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // TurnToFaceTarget
    //
    // Turns a character to face its target.  In a background task it works out the bearing from the character to
    // the target, holds a turn key for the time the size of the turn calls for, waits, and reads the character's
    // heading again.  It repeats until the heading is within tolerance of the bearing or the maximum number of
    // turns has been made.  Each turn takes the shorter direction.  Progress is written to the console.
    //
    // character:  The character to turn.
    // headingWaitMilliseconds:  Milliseconds to wait after a turn key is released before the heading is read.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void TurnToFaceTarget(Character character, uint headingWaitMilliseconds)
    {
        const float HeadingFacingPositiveY = 0.0f;      // heading of a character facing along positive y
        const float HeadingSignTowardPositiveX = 1.0f;  // +1 when heading rises as the facing swings toward positive x
        const float HeadingSignOfLeftTurn = 1.0f;       // +1 when a left turn raises the heading
        const float FacingToleranceDegrees = 2.0f;      // a heading this close to the bearing counts as facing
        const uint MaximumTurns = 6;                    // turns made before giving up
        const string TurnLeftKey = "Left";              // key that turns the character left
        const string TurnRightKey = "Right";            // key that turns the character right

        if (character.TargetId.Exists == false)
        {
            DebugLog.Write(LogChannel.Console, "face: " + character.Name + " has no target.", LogLevel.Info);
            return;
        }

        string sessionName = "is" + character.AccountId;
        DebugLog.Write(LogChannel.Console, "face: starting for " + character.Name + " in session " + sessionName
            + ", heading wait " + headingWaitMilliseconds + " ms.", LogLevel.Info);

        Task.Run(() =>
        {
            try
            {
                uint turnsMade = 0;
                while (true)
                {
                    if ((character.XPos.HasValue == false) || (character.YPos.HasValue == false)
                        || (character.Heading.HasValue == false))
                    {
                        DebugLog.Write(LogChannel.Console, "face: " + character.Name
                            + " has no position or heading stored.", LogLevel.Info);
                        return;
                    }

                    Entity? target = EntityRepository.Instance.Lookup(character.TargetId);
                    if (target == null)
                    {
                        DebugLog.Write(LogChannel.Console, "face: The target of " + character.Name
                            + " is not a known entity.", LogLevel.Info);
                        return;
                    }

                    float targetX;
                    float targetY;
                    if (target is Spawn spawn)
                    {
                        Position? position = spawn.CurrentPosition;
                        if (position == null)
                        {
                            DebugLog.Write(LogChannel.Console, "face: " + target.Name
                                + " has no position stored.", LogLevel.Info);
                            return;
                        }

                        targetX = position.X;
                        targetY = position.Y;
                    }
                    else if (target is Character targetCharacter)
                    {
                        if ((targetCharacter.XPos.HasValue == false) || (targetCharacter.YPos.HasValue == false))
                        {
                            DebugLog.Write(LogChannel.Console, "face: " + target.Name
                                + " has no position stored.", LogLevel.Info);
                            return;
                        }

                        targetX = targetCharacter.XPos.Value;
                        targetY = targetCharacter.YPos.Value;
                    }
                    else
                    {
                        DebugLog.Write(LogChannel.Console, "face: " + target.Name
                            + " is neither a mob nor a character, no position is available.", LogLevel.Warn);
                        return;
                    }

                    float heading = character.Heading.Value;
                    float deltaX = targetX - character.XPos.Value;
                    float deltaY = targetY - character.YPos.Value;
                    float bearing = HeadingFacingPositiveY + (HeadingSignTowardPositiveX
                        * (MathF.Atan2(deltaX, deltaY) * 180.0f / MathF.PI));
                    while (bearing < 0.0f)
                    {
                        bearing = bearing + 360.0f;
                    }
                    while (bearing >= 360.0f)
                    {
                        bearing = bearing - 360.0f;
                    }

                    float headingChange = bearing - heading;
                    while (headingChange > 180.0f)
                    {
                        headingChange = headingChange - 360.0f;
                    }
                    while (headingChange <= -180.0f)
                    {
                        headingChange = headingChange + 360.0f;
                    }

                    float turnSize = MathF.Abs(headingChange);
                    if (turnSize < FacingToleranceDegrees)
                    {
                        DebugLog.Write(LogChannel.Console, "face: " + character.Name + " heading "
                            + heading.ToString("F1") + " degrees, " + target.Name + " bears "
                            + bearing.ToString("F1") + " degrees, within " + FacingToleranceDegrees.ToString("F1")
                            + " degrees after " + turnsMade + " turns.", LogLevel.Info);
                        return;
                    }

                    if (turnsMade >= MaximumTurns)
                    {
                        DebugLog.Write(LogChannel.Console, "face: " + character.Name + " heading "
                            + heading.ToString("F1") + " degrees, " + target.Name + " bears "
                            + bearing.ToString("F1") + " degrees, still " + turnSize.ToString("F1")
                            + " degrees off after " + turnsMade + " turns, stopping.", LogLevel.Warn);
                        return;
                    }

                    string turnKey = TurnRightKey;
                    string direction = "right";
                    if ((headingChange * HeadingSignOfLeftTurn) > 0.0f)
                    {
                        turnKey = TurnLeftKey;
                        direction = "left";
                    }

                    uint holdMilliseconds = HoldForTurn(turnSize);
                    turnsMade = turnsMade + 1;
                    DebugLog.Write(LogChannel.Console, "face: " + character.Name + " heading "
                        + heading.ToString("F1") + " degrees, " + target.Name + " bears "
                        + bearing.ToString("F1") + " degrees, turning " + direction + " "
                        + turnSize.ToString("F1") + " degrees (" + holdMilliseconds + " ms), turn " + turnsMade
                        + ".", LogLevel.Info);

                    SessionKeyboard.Hold(sessionName, turnKey);
                    try
                    {
                        Thread.Sleep((int)holdMilliseconds);
                    }
                    finally
                    {
                        SessionKeyboard.Release(sessionName, turnKey);
                    }

                    DebugLog.Write(LogChannel.Console, "MainWindow.TurnToFaceTarget: " + turnKey + " released in "
                        + sessionName + " after " + holdMilliseconds + " ms, waiting " + headingWaitMilliseconds
                        + " ms.", LogLevel.Trace);
                    Thread.Sleep((int)headingWaitMilliseconds);
                }
            }
            catch (Exception exception)
            {
                DebugLog.Write(LogChannel.Console, "face: stopped for " + character.Name + ", "
                    + exception.GetType().Name + ": " + exception.Message, LogLevel.Error);
            }
        });
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ReportTargetLocation
    //
    // Temporary diagnostic.  Writes to the Glass console the position and heading stored for the target of the
    // current character, which is the character on the EverQuest session that last had focus.  When something is
    // missing, the console line says what.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void ReportTargetLocation()
    {
        string? sessionName = GlassContext.FocusTracker.ActiveSession;
        if (string.IsNullOrEmpty(sessionName))
        {
            DebugLog.Write(LogChannel.Console, "No current character.", LogLevel.Info);
            DebugLog.Write(LogChannel.General, "MainWindow.ReportTargetLocation: no active session; nothing reported",
                LogLevel.Trace);
            return;
        }

        SessionRegistry.SessionEntry? entry = GlassContext.SessionRegistry.GetSession(sessionName);
        if ((entry == null) || string.IsNullOrEmpty(entry.CharacterName))
        {
            DebugLog.Write(LogChannel.Console, "No character is known for session " + sessionName + ".",
                LogLevel.Info);
            DebugLog.Write(LogChannel.General, "MainWindow.ReportTargetLocation: session '" + sessionName
                + "' has no entry or no character name; nothing reported", LogLevel.Trace);
            return;
        }

        Character? character = CharacterRepository.Instance.GetByName(entry.CharacterName);
        if (character == null)
        {
            DebugLog.Write(LogChannel.Console, "No character named '" + entry.CharacterName + "'.", LogLevel.Info);
            DebugLog.Write(LogChannel.General, "MainWindow.ReportTargetLocation: session '" + sessionName
                + "' names '" + entry.CharacterName + "', which is not a loaded character; nothing reported",
                LogLevel.Warn);
            return;
        }

        if (character.TargetId.Exists == false)
        {
            DebugLog.Write(LogChannel.Console, character.Name + " has no target.", LogLevel.Info);
            DebugLog.Write(LogChannel.General, "MainWindow.ReportTargetLocation: '" + character.Name
                + "' has no target; nothing reported", LogLevel.Trace);
            return;
        }

        Entity? target = EntityRepository.Instance.Lookup(character.TargetId);
        if (target == null)
        {
            DebugLog.Write(LogChannel.Console, "The target of " + character.Name + " is not a known entity.",
                LogLevel.Info);
            DebugLog.Write(LogChannel.General, "MainWindow.ReportTargetLocation: '" + character.Name + "' targetId="
                + character.TargetId + " matches no entity; nothing reported", LogLevel.Warn);
            return;
        }

        string positionText = "no position stored";
        string headingText = "no heading stored";

        Spawn? targetSpawn = target as Spawn;
        Character? targetCharacter = target as Character;

        if (targetSpawn != null)
        {
            if (targetSpawn.CurrentPosition != null)
            {
                positionText = "x " + targetSpawn.CurrentPosition.X.ToString("F2") + ", y "
                    + targetSpawn.CurrentPosition.Y.ToString("F2") + ", z "
                    + targetSpawn.CurrentPosition.Z.ToString("F2") + " (game units)";
            }

            if (targetSpawn.Heading.HasValue)
            {
                headingText = "heading " + targetSpawn.Heading.Value.ToString("F1") + " degrees";
            }
        }
        else if (targetCharacter != null)
        {
            if (targetCharacter.XPos.HasValue && targetCharacter.YPos.HasValue && targetCharacter.ZPos.HasValue)
            {
                positionText = "x " + targetCharacter.XPos.Value.ToString("F2") + ", y "
                    + targetCharacter.YPos.Value.ToString("F2") + ", z "
                    + targetCharacter.ZPos.Value.ToString("F2") + " (game units)";
            }

            if (targetCharacter.Heading.HasValue)
            {
                headingText = "heading " + targetCharacter.Heading.Value.ToString("F1") + " degrees";
            }
        }

        DebugLog.Write(LogChannel.Console, character.Name + " targets " + target.Name + ": " + positionText + ", "
            + headingText + ".", LogLevel.Info);
        DebugLog.Write(LogChannel.General, "MainWindow.ReportTargetLocation: reported '" + target.Name
            + "' entityId=" + target.EntityId + " as the target of '" + character.Name + "'", LogLevel.Trace);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RunTurnTest
    //
    // Measures how far a character turns for a series of key hold lengths, longest first.  For each hold length
    // the turn-left key is held for that length and released, and after a fixed wait the change in the
    // character's stored heading is written to the console.  The holds run in a background task.
    //
    // character:  The character to turn.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void RunTurnTest(Character character)
    {
        const string TurnLeftKey = "Left";          // key that turns the character left
        const int HeadingWaitMs = 1500;             // time allowed after the release for the heading to arrive
        uint[] holdLengthsMs = { 1000, 750, 500, 400, 300, 250, 200, 150, 100, 50 };

        if (character.Heading.HasValue == false)
        {
            DebugLog.Write(LogChannel.Console, "turntest: " + character.Name + " has no heading stored.",
                LogLevel.Info);
            return;
        }

        string sessionName = "is" + character.AccountId;
        DebugLog.Write(LogChannel.Console, "turntest: starting for " + character.Name + " in session "
            + sessionName + ", " + holdLengthsMs.Length + " holds.", LogLevel.Info);

        Task.Run(() =>
        {
            try
            {
                foreach (uint holdLengthMs in holdLengthsMs)
                {
                    float? headingBefore = character.Heading;
                    if (headingBefore.HasValue == false)
                    {
                        DebugLog.Write(LogChannel.Console, "turntest: " + character.Name
                            + " has no heading stored before hold " + holdLengthMs + " ms, stopping.",
                            LogLevel.Warn);
                        return;
                    }

                    SessionKeyboard.Hold(sessionName, TurnLeftKey);
                    try
                    {
                        Thread.Sleep((int)holdLengthMs);
                    }
                    finally
                    {
                        SessionKeyboard.Release(sessionName, TurnLeftKey);
                    }

                    DebugLog.Write(LogChannel.Console, "MainWindow.RunTurnTest: " + TurnLeftKey + " released in "
                        + sessionName + " after " + holdLengthMs + " ms, waiting " + HeadingWaitMs + " ms.",
                        LogLevel.Trace);
                    Thread.Sleep(HeadingWaitMs);

                    float? headingAfter = character.Heading;
                    if (headingAfter.HasValue == false)
                    {
                        DebugLog.Write(LogChannel.Console, "turntest: " + character.Name
                            + " has no heading stored after hold " + holdLengthMs + " ms, stopping.",
                            LogLevel.Warn);
                        return;
                    }

                    float turnedDegrees = headingAfter.Value - headingBefore.Value;
                    while (turnedDegrees > 180.0f)
                    {
                        turnedDegrees = turnedDegrees - 360.0f;
                    }
                    while (turnedDegrees <= -180.0f)
                    {
                        turnedDegrees = turnedDegrees + 360.0f;
                    }

                    DebugLog.Write(LogChannel.Console, "turntest: " + character.Name + " hold " + holdLengthMs
                        + " ms, heading " + headingBefore.Value.ToString("F1") + " to "
                        + headingAfter.Value.ToString("F1") + ", turned " + turnedDegrees.ToString("F1")
                        + " degrees.", LogLevel.Info);
                }

                DebugLog.Write(LogChannel.Console, "turntest: finished for " + character.Name + ".",
                    LogLevel.Info);
            }
            catch (Exception exception)
            {
                DebugLog.Write(LogChannel.Console, "turntest: stopped for " + character.Name + ", "
                    + exception.GetType().Name + ": " + exception.Message, LogLevel.Error);
            }
        });
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RunSample
    //
    // One position update seen during a run test.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private struct RunSample
    {
        public uint ElapsedMilliseconds;    // time since the forward key was pressed
        public float X;                     // x coordinate reported
        public float Y;                     // y coordinate reported
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RunRunTest
    //
    // Holds the forward key for one length of time in a background task and writes each position update seen,
    // with its time, and a summary to the console.
    //
    // character:         The character to run.
    // holdMilliseconds:  How long the forward key is held.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private void RunRunTest(Character character, uint holdMilliseconds)
    {
        const string ForwardKey = "Up";         // key that runs the character forward
        const int PositionWaitMs = 1500;        // wait after the release for the last position update

        if ((character.XPos.HasValue == false) || (character.YPos.HasValue == false))
        {
            DebugLog.Write(LogChannel.Console, "runtest: " + character.Name + " has no position stored.",
                LogLevel.Info);
            return;
        }

        if (character.EntityId.Exists == false)
        {
            DebugLog.Write(LogChannel.Console, "runtest: " + character.Name
                + " has no entity id, its position updates cannot be followed.", LogLevel.Info);
            return;
        }

        string sessionName = "is" + character.AccountId;
        float startX = character.XPos.Value;
        float startY = character.YPos.Value;
        string runSpeedText = "not stored";
        if (character.RunSpeed.HasValue)
        {
            runSpeedText = character.RunSpeed.Value.ToString("F2");
        }

        DebugLog.Write(LogChannel.Console, "runtest: starting for " + character.Name + " in session " + sessionName
            + ", hold " + holdMilliseconds + " ms, run speed value " + runSpeedText + ".", LogLevel.Info);

        Task.Run(() =>
        {
            List<RunSample> samples = new List<RunSample>();
            object samplesLock = new object();
            Stopwatch stopwatch = new Stopwatch();
            Action<SignalPositionChanged> onPositionChanged = (SignalPositionChanged signal) =>
            {
                if (signal.EntityId.Equals(character.EntityId) == false)
                {
                    return;
                }

                RunSample sample = new RunSample();
                sample.ElapsedMilliseconds = (uint)stopwatch.ElapsedMilliseconds;
                sample.X = signal.Position.X;
                sample.Y = signal.Position.Y;
                lock (samplesLock)
                {
                    samples.Add(sample);
                }
            };

            try
            {
                GlassContext.SignalBus.Subscribe<SignalPositionChanged>(onPositionChanged);
                stopwatch.Start();
                SessionKeyboard.Hold(sessionName, ForwardKey);
                try
                {
                    Thread.Sleep((int)holdMilliseconds);
                }
                finally
                {
                    SessionKeyboard.Release(sessionName, ForwardKey);
                }

                uint releaseMilliseconds = (uint)stopwatch.ElapsedMilliseconds;
                DebugLog.Write(LogChannel.Console, "MainWindow.RunRunTest: " + ForwardKey + " released in "
                    + sessionName + " at +" + releaseMilliseconds + " ms, waiting " + PositionWaitMs + " ms.",
                    LogLevel.Trace);
                Thread.Sleep(PositionWaitMs);

                List<RunSample> collected;
                lock (samplesLock)
                {
                    collected = new List<RunSample>(samples);
                }

                float distance = 0.0f;
                for (int index = 0; index < collected.Count; index++)
                {
                    RunSample sample = collected[index];
                    float deltaX = sample.X - startX;
                    float deltaY = sample.Y - startY;
                    distance = MathF.Sqrt((deltaX * deltaX) + (deltaY * deltaY));
                    DebugLog.Write(LogChannel.Console, "runtest: " + character.Name + " update " + (index + 1)
                        + " at +" + sample.ElapsedMilliseconds + " ms, " + distance.ToString("F1")
                        + " units from the start.", LogLevel.Info);
                }

                if (collected.Count == 0)
                {
                    DebugLog.Write(LogChannel.Console, "runtest: " + character.Name + " hold " + holdMilliseconds
                        + " ms, no position updates seen.", LogLevel.Info);
                }
                else
                {
                    RunSample first = collected[0];
                    RunSample last = collected[collected.Count - 1];
                    float unitsPerSecond = distance / (holdMilliseconds / 1000.0f);
                    int lastAfterReleaseMs = (int)last.ElapsedMilliseconds - (int)releaseMilliseconds;
                    DebugLog.Write(LogChannel.Console, "runtest: " + character.Name + " hold " + holdMilliseconds
                        + " ms, moved " + distance.ToString("F1") + " units, " + unitsPerSecond.ToString("F1")
                        + " units per second, " + collected.Count + " updates, first at +"
                        + first.ElapsedMilliseconds + " ms, last at +" + last.ElapsedMilliseconds + " ms ("
                        + lastAfterReleaseMs + " ms after the release).", LogLevel.Info);
                }

                DebugLog.Write(LogChannel.Console, "runtest: finished for " + character.Name + ".", LogLevel.Info);
            }
            catch (Exception exception)
            {
                DebugLog.Write(LogChannel.Console, "runtest: stopped for " + character.Name + ", "
                    + exception.GetType().Name + ": " + exception.Message, LogLevel.Error);
            }
            finally
            {
                GlassContext.SignalBus.Unsubscribe<SignalPositionChanged>(onPositionChanged);
            }
        });
    }
}
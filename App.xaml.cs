using FocusDesk.Helpers;
using FocusDesk.Services;
using FocusDesk.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using ZeroZero.Diagnostics;

namespace FocusDesk;

/// <summary>
/// The application object. Starts the services a session depends on, in the order they depend on
/// each other, puts the icon in the notification area and holds the one off-screen window the XAML
/// runtime needs to own.
/// </summary>
/// <remarks>Nothing on screen but the icon: the status window and the Settings window are opened
/// from it and closing either leaves the application running. Only the menu's Exit and the update
/// flow's hand-over end the process, and neither while a focus session runs.</remarks>
public partial class App : Application
{
    /// <summary>The plain file every crash arm appends to, beside the log.</summary>
    internal const string CrashLineFileName = "crash.log";

    private Window? _hostWindow;
    private LocalControlServer? _localControl;

    // Held for the life of the process: the arms stay registered until it ends.
    private readonly CrashHandlers _crashHandlers;

    // Started by the watchdog task rather than by a person or the installer.
    private readonly bool _watchdogProbe;

    public App()
    {
        // A probe the hold marker keeps down has already ended in Program.Main.
        _watchdogProbe = Environment.GetCommandLineArgs().Contains(TaskDefinitions.WatchdogArg);

        // Before anything else touches the session state or the tray icon: a second instance —
        // most often the watchdog task's own probe firing while FocusDesk is already running —
        // must not get this far.
        if (!SingleInstanceGuard.TryAcquire())
            Environment.Exit(0);

        // The first line of every run, before anything that can throw and before the crash arms are
        // registered: a log read beside a source tree needs the whole revision to find the commit.
        StartupVersionLine.Write(new AppLogSink(), typeof(App).Assembly);

        InitializeComponent();

        // Before any window exists: without this the dispatcher stops with the last window closed,
        // which would end the process the moment the status window or the Settings window is shut.
        // Leaving is the tray menu's Exit and nothing else.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;

        // Before the crash arms, so the watchdog task brings back a start that fails.
        if (_watchdogProbe)
            AppLog.Info("Watchdog relaunch: no live instance found — restoring the tray app.");
        else
            WatchdogTask.TryClearHoldMarker();
        WatchdogTask.TryEnsureTask();

        // AppDomain and unobserved-task arms come from the shared library; the WinUI arm is the
        // application's own and reports through the same sink.
        // The crash line is a plain file beside the log, written with a flush to disk: the logging
        // framework's own buffers are not what a process falling over should depend on.
        // Empty cleanup: never the hold marker, which would keep the watchdog task from a restart.
        _crashHandlers = CrashHandlers.Register(new CrashHandlerOptions
        {
            Sink             = new AppLogSink(),
            CrashLine        = new CrashLineAppender(AppPaths.LogFile(CrashLineFileName)),
            OnStartupFailure = () => { },
        });
        UnhandledException += (_, e) =>
        {
            _crashHandlers.Report("Application.UnhandledException", e.Exception);
            // Leave e.Handled = false: crashing visibly beats running corrupt.
        };
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            // The accent keys, before any window is built: a control resolves one once, when it is
            // created. Not from the constructor — Microsoft.UI.Xaml.dll 3.2.3.0 fails
            // Application.Resources with E_UNEXPECTED while the initialisation callback is still
            // running, and the stowed exception ends the process at 0xC000027B before the crash arms
            // can report it.
            AppPalette.Apply(Resources);

            // First of the session services: Windows keeps a brightness across a restart, so a
            // level a run that died left displaced stays displaced until this puts it back. A
            // session that is resuming then dims it again and parks the level it found.
            ScreenBrightnessService.Start();

            // Before the session engine, which can ask for a cover the moment it resumes one.
            ScreenCoverService.Start(DispatcherQueue.GetForCurrentThread(),
                                     () => FocusSessionService.Current,
                                     () => SettingsService.Read(s => s.FocusCoverVisual));
            StartingWindow.Start(DispatcherQueue.GetForCurrentThread());

            // No window before the shell holds the icon; failing, the report ends without a hold marker so the watchdog probe retries.
            var started = await TrayIconHost.StartAsync(Shutdown);
            if (!started.IsCreated)
            {
                AppLog.Info($"Tray icon not created: {started.Outcome}, {started.Attempts} attempts in {started.Elapsed}. {started.Explanation} The process ends.");
                _crashHandlers.Report("tray", started.LastError);
            }

            // Before the session engine, whose network block is written against the broker this
            // connection is configured with. Its first announcement follows the engine's start
            // through the engine's own change event. Home Assistant is the only way a session is
            // ended early, so this is what makes the application's own description true.
            MqttService.Start();
            _localControl = LocalControlServer.Start();
            Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;

            FocusSessionService.Start();

            // Created but never activated: it is what the XAML runtime owns, not something to look
            // at. The icon is what a person sees.
            _hostWindow = new MainWindow();

            TrayIconHost.Follow();

            // After the session engine, whose snapshot refuses an unattended install. The sweep of leftover downloads
            // runs here, while no install can be in flight.
            AppUpdates.Start(Shutdown);
            AppUpdates.ReportLastUpdate();

            // After the icon is registered: the shell's entry for it is what gets written.
            // A preference about where the icon sits is not worth a failed start.
            try { AppearanceSettingsPanel.ApplyAtStartup(TrayIconHost.Placement); }
            catch (Exception ex) { AppLog.Error("OnLaunched.TrayIconPlacement", ex); }

            // Last: the icon exists and the host window is created. From here on a report only logs.
            _crashHandlers.MarkStartupComplete();

            // On a thread of its own, so the program picker opens on a list already read.
            _ = ProgramCatalogue.ReadStartMenuAsync();
        }
        catch (Exception ex)
        {
            AppLog.Error("OnLaunched", ex);
            throw;
        }
    }

    /// <summary>
    /// Leaving, as chosen from the tray menu or handed over to an installer. Refused while a focus
    /// session runs. Otherwise everything holding a resource is let go in order: the icon out of the
    /// shell, the session's own timer, cover, input block and firewall block, then the process.
    /// </summary>
    private void Shutdown()
    {
        // First, ahead of the hold marker: leaving mid-session would drop every lever with nothing
        // to start FocusDesk again. The menu greys Exit out too, but a menu opened before a session
        // started from Home Assistant still offers it, and the update flow has no menu at all.
        if (!DeliberateExit.Allows(FocusSessionService.Current))
        {
            AppLog.Info("Exit refused: a focus session is running. It ends by an MQTT command or by its own clock.");
            return;
        }

        // Before any teardown, so the watchdog task stays down whatever fails below. The update
        // flow ends through here too; the installer's relaunch is a deliberate start and clears it.
        WatchdogTask.WriteHoldMarker();
        AppLog.Info("Exit was chosen from the notification-area menu.");

        try { TrayIconHost.Stop(); }
        catch (Exception ex) { AppLog.Error("Shutdown.TrayIconHost", ex); }

        try { _localControl?.Dispose(); }
        catch (Exception ex) { AppLog.Error("Shutdown.LocalControlServer", ex); }

        try
        {
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            // Before the session engine: the last thing published is the state the session is
            // actually in, and then the device goes offline rather than timing out on its will.
            MqttService.Stop();
        }
        catch (Exception ex) { AppLog.Error("Shutdown.MqttService", ex); }

        try { FocusSessionService.Stop(); }
        catch (Exception ex) { AppLog.Error("Shutdown.FocusSessionService", ex); }

        try { _hostWindow?.Close(); }
        catch (Exception ex) { AppLog.Error("Shutdown.HostWindow", ex); }

        Exit();
    }

    /// <summary>A resume from standby. The broker connection is told so it stops waiting out a
    /// backoff the machine slept through and reconnects at once.</summary>
    /// <remarks>Raised on SystemEvents' own hidden-window thread, and nothing it reaches touches the
    /// UI, so it runs where it arrives.</remarks>
    private static void OnPowerModeChanged(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode != Microsoft.Win32.PowerModes.Resume) return;

        try { MqttService.OnPowerResume(); }
        catch (Exception ex) { AppLog.Error("App.OnPowerModeChanged", ex); }
    }
}

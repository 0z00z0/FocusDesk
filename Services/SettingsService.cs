namespace FocusDesk.Services;

/// <summary>Persisted application settings.</summary>
internal sealed class AppSettings
{
    /// <summary>The display brightness in force before the first change this application made, so it
    /// can be put back exactly — including after a run that ended without restoring it. Null means
    /// nothing is owed back. Written by the brightness park's own record alone.</summary>
    public int? ScreenSavedBrightness { get; set; }

    /// <summary>The duration the next focus session runs for, in minutes. A session carries one
    /// duration and there is no indefinite one: with no local way out, the duration is the whole
    /// backstop against a session that never ends.</summary>
    public int FocusSessionMinutes { get; set; } = FocusSessionEngine.DefaultMinutes;

    /// <summary>Seconds after a Program focus or Screen break session arms during which it can still
    /// be cancelled; one of <see cref="SettingsFile.FocusGraceChoices"/>.</summary>
    public int FocusGraceSeconds { get; set; } = SettingsFile.DefaultFocusGraceSeconds;

    /// <summary>The kind a session started from Home Assistant runs as. The status window offers both
    /// kinds every time and starting one there leaves this alone. A screen break for an installation
    /// that has never chosen.</summary>
    public FocusSessionKind FocusSessionKind { get; set; } = FocusSessionKind.ScreenBreak;

    /// <summary>Whether the next screen break blocks the network; off by default, as it rewrites the firewall.</summary>
    public bool FocusBlocksNetwork { get; set; }

    /// <summary>The programs that keep the network while a screen break blocks it.</summary>
    public List<NetworkException> ScreenBreakNetworkExceptions { get; set; } = [];

    /// <summary>The named sessions for Program focus, in the order they were created. Never empty.</summary>
    public List<NamedSession> NamedSessions { get; set; } = [NamedSession.Create(Services.NamedSessions.DefaultName())];

    /// <summary>The key of the session in use; one that names no session reads as the first.</summary>
    public string? SelectedNamedSession { get; set; }

    /// <summary>What happens to a program with no row while a session limits programs. Read as
    /// Minimise in this version, whatever it holds.</summary>
    public FocusProgramAction FocusProgramsDefaultAction { get; set; } = FocusProgramAction.Minimise;

    /// <summary>Whether the next screen break dims the screen. A default the session starts from,
    /// not a standing state. Program focus never dims.</summary>
    public bool FocusDimsScreen { get; set; } = true;

    /// <summary>Which visual the screen cover draws: the countdown dial, or the breathing focus
    /// point. A default the session starts from, read when the cover goes up. No control edits it
    /// yet: it is set in the settings document.</summary>
    public CoverVisual FocusCoverVisual { get; set; } = CoverVisual.Ring;

    /// <summary>Whether the next screen break blocks the mouse and keyboard. On by default: the cover
    /// lets clicks through, so without the block input reaches whatever window has focus beneath it.
    /// Where Windows refuses the block the session runs on without it. Program focus never blocks
    /// input.</summary>
    public bool FocusBlocksInput { get; set; } = true;

    /// <summary>Whether the status window's Start button opens the focus-point window first. Off, it
    /// arms the chosen session at once. Read when Start is pressed.</summary>
    public bool FocusPointShown { get; set; } = true;

    /// <summary>Whether the focus-point window arms the session itself when its time runs out,
    /// rather than showing a button. Closing the window before then still arms nothing.</summary>
    public bool FocusPointStartsSession { get; set; }

    /// <summary>How long the focus-point window runs, in seconds. A stored value outside the bounds in
    /// <see cref="FocusPointStart"/> reads as the default.</summary>
    public int FocusPointSeconds { get; set; } = FocusPointStart.DefaultSeconds;

    /// <summary>When the running focus session was armed. Only the cover's countdown ring reads it,
    /// to know what a full ring means; nothing about ending a session depends on it.</summary>
    public DateTimeOffset? FocusSessionStartedAt { get; set; }

    /// <summary>When the running focus session ends, or null when none is running. The session is
    /// defined by this instant rather than by a countdown, so a machine switched off mid-session
    /// still ends it — at the next start if the instant has already passed.</summary>
    public DateTimeOffset? FocusSessionEndsAt { get; set; }

    /// <summary>The kind the running focus session was started as. Meaningless without
    /// <see cref="FocusSessionEndsAt"/>; a document written before kinds existed reads as a screen
    /// break.</summary>
    public FocusSessionKind FocusSessionRunningKind { get; set; }

    /// <summary>Which levers the running session owns, so only what it displaced is put back.
    /// Meaningless without <see cref="FocusSessionEndsAt"/>.</summary>
    public bool FocusSessionDimmedScreen { get; set; }

    /// <inheritdoc cref="FocusSessionDimmedScreen"/>
    public bool FocusSessionCoveredScreen { get; set; }

    /// <inheritdoc cref="FocusSessionDimmedScreen"/>
    public bool FocusSessionBlockedInput { get; set; }

    /// <inheritdoc cref="FocusSessionDimmedScreen"/>
    public bool FocusSessionBlockedNetwork { get; set; }

    /// <inheritdoc cref="FocusSessionDimmedScreen"/>
    public bool FocusSessionLimitedPrograms { get; set; }

    /// <summary>The goal typed for the running session, so a session resumed after a restart keeps
    /// it. Null where none was set or none is running.</summary>
    public string? FocusSessionGoal { get; set; }

    /// <summary>The mode the running Program focus session runs in.</summary>
    public ProgramFocusMode FocusSessionMode { get; set; }

    /// <summary>The key of the named session the running Program focus session runs on.</summary>
    public string? FocusSessionNamedSession { get; set; }

    /// <summary>Whether the running session's named session was marked Test when it started.</summary>
    public bool FocusSessionTest { get; set; }

    /// <summary>The firewall profile settings displaced by a network block, saved before anything
    /// changes so a crash cannot lose them. Null means nothing is displaced.</summary>
    public List<FirewallProfileSetting>? FocusSavedFirewall { get; set; }

    /// <summary>Whether the notification-area icon is asked to sit in the main tray rather than in
    /// the overflow flyout. Windows offers no supported way to ask, so this is honoured by writing
    /// the shell's own undocumented setting, takes effect at the next sign-in and can silently do
    /// nothing.</summary>
    public bool PromoteTrayIcon { get; set; }

    /// <summary>Which icon the restore record below belongs to, as a GUID, or null where no record
    /// has been taken. A record made for a different icon is ignored rather than applied to this
    /// one.</summary>
    public string? TrayIconPromotionRestoreFor { get; set; }

    /// <summary>Where the icon was drawn before the row first moved it: true for the notification
    /// area, false or null for the overflow, which the shell reads alike.</summary>
    public bool? TrayIconPromotionRestoreValue { get; set; }

    /// <summary>Whether a found update installs with nobody asked, while the machine is locked or
    /// left alone and no focus session runs. Off by default: it closes FocusDesk for the installer.
    /// With it off nothing is checked in the background either.</summary>
    public bool InstallUpdatesUnattended { get; set; }

    /// <summary>Where the Settings window was left: X and Y the outer top-left in physical pixels,
    /// width and height in device-independent units, so the size looks the same on any scale. All
    /// four are set together or none is: a partial spot is treated as nothing saved.</summary>
    public int? SettingsWindowX { get; set; }

    /// <inheritdoc cref="SettingsWindowX"/>
    public int? SettingsWindowY { get; set; }

    /// <inheritdoc cref="SettingsWindowX"/>
    public int? SettingsWindowWidth { get; set; }

    /// <inheritdoc cref="SettingsWindowX"/>
    public int? SettingsWindowHeight { get; set; }
}

/// <summary>Loads and saves <see cref="AppSettings"/> to <c>%AppData%\FocusDesk\settings.json</c> —
/// roaming AppData, so the file follows the user between machines on one profile. The document
/// itself is held by <see cref="SettingsStore"/>; this class owns the in-memory copy, the lock and
/// the notifications.</summary>
internal static class SettingsService
{
    private static readonly string _path = AppPaths.DataFile("settings.json");

    private static readonly Lock _lock = new();
    private static AppSettings? _current;

    /// <summary>Latches the save-failure notice, so a document that stays unwritable reports once
    /// rather than on every keystroke. Cleared by the first save that lands.</summary>
    private static bool _saveFailureReported;

    public static AppSettings Current
    {
        get { lock (_lock) { return _current ??= ReadFrom(_path) ?? new AppSettings(); } }
    }

    public static string FilePath => _path;

    /// <summary>Projects a value out of <see cref="Current"/> under the lock. Needed for anything
    /// that enumerates a collection: <see cref="Update"/> mutates in place, so an unsynchronised
    /// reader can throw "collection was modified".</summary>
    public static T Read<T>(Func<AppSettings, T> project)
    {
        ArgumentNullException.ThrowIfNull(project);
        lock (_lock) { return project(_current ??= ReadFrom(_path) ?? new AppSettings()); }
    }

    /// <summary>Writes <see cref="Current"/> to disk. Safe to call from any thread. A write that
    /// cannot land raises <see cref="SaveFailed"/>, because a setting that never reached the file
    /// looks saved on screen and is gone at the next start. Returns whether it landed.</summary>
    public static bool Save()
    {
        bool report, saved;
        lock (_lock)
        {
            saved = WriteTo(_current ?? new AppSettings(), _path);
            report = !saved && !_saveFailureReported;
            _saveFailureReported = !saved;
        }
        // Outside the lock — a subscriber shows a notification, which is a synchronous WinRT call.
        if (report) SaveFailed?.Invoke();
        return saved;
    }

    /// <summary>Raised the first time a save does not reach disk, and not again until one does. A
    /// refused write is returned rather than thrown, so nothing else would say the settings on
    /// screen are not the settings on disk.</summary>
    public static event Action? SaveFailed;

    /// <summary>Writes one settings object to one document, and reports whether every section
    /// landed. Separated from <see cref="Save"/> so the write can be exercised against a real file
    /// without touching the installed <c>settings.json</c>.</summary>
    /// <remarks>Never throws: callers are settings handlers with nothing to unwind.</remarks>
    internal static bool WriteTo(AppSettings settings, string path) =>
        SettingsStore.For(path).Write(settings);

    /// <summary>Reads, mutates and saves under one lock acquisition. Prefer this over mutating
    /// <see cref="Current"/> and calling <see cref="Save"/> separately — a <see cref="Reload"/>
    /// between the two silently drops the write. Returns whether the document landed on disk.</summary>
    public static bool Update(Action<AppSettings> mutate)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        bool saved;
        lock (_lock)
        {
            mutate(_current ??= ReadFrom(_path) ?? new AppSettings());
            saved = Save();   // re-entrant on the same Lock, so nesting does not deadlock
        }
        // Outside the lock — a subscriber may do real work.
        Changed?.Invoke();
        return saved;
    }

    /// <summary>Raised after any committed change, whatever moved.</summary>
    public static event Action? Changed;

    /// <summary>The settings one document carries, or null when there is nothing usable: no file, a
    /// document from a newer build, or one whose section spelling this build cannot bind. A document
    /// that cannot be parsed is set aside by the store before defaults replace it.</summary>
    internal static AppSettings? ReadFrom(string path) => SettingsStore.For(path).Read();

    /// <summary>Re-reads settings.json into <see cref="Current"/>, discarding unsaved changes, so an
    /// out-of-band edit is picked up without a restart. Returns false and leaves
    /// <see cref="Current"/> untouched on a missing or invalid file; never writes back.</summary>
    public static bool Reload()
    {
        if (ReadFrom(_path) is not { } loaded) return false;

        lock (_lock) _current = loaded;

        // Outside the lock — a subscriber may do real work.
        Reloaded?.Invoke();
        return true;
    }

    /// <summary>Services holding their own copy of a setting must reconcile here, or they keep
    /// running on the pre-reload value.</summary>
    public static event Action? Reloaded;
}

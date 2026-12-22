namespace FocusDesk.Services;

/// <summary>
/// The settings and session values behind every published entity. Read on its own signal, so a
/// settings change does not have to wait for anything else.
/// </summary>
/// <remarks>The broker credentials are deliberately absent, and there is no field they could reach:
/// publishing them over the very broker they authenticate to would put them in plain text in the
/// receiver's log and in a retained topic.</remarks>
internal readonly record struct SurfaceState(
    int? ScreenBrightness,
    FocusSessionStage FocusStage,
    int? FocusRemainingMinutes,
    int FocusSessionMinutes,
    bool FocusBlocksNetwork,
    bool FocusDimsScreen,
    bool FocusBlocksInput,
    FocusSessionKind FocusKind = FocusSessionKind.ScreenBreak,
    IReadOnlyList<string>? NamedSessionOptions = null,
    string? NamedSession = null,
    ProgramFocusMode ProgramFocusMode = ProgramFocusMode.AllowListed,
    bool FocusTest = false,
    int? FocusStageSecondsLeft = null);

/// <summary>What this machine can actually do. Announcing a control the machine cannot honour would
/// leave the receiver with an entity that silently does nothing.</summary>
internal readonly record struct PublishCapabilities(bool ScreenBrightness)
{
    /// <summary>A machine with every gate open — the baseline the tests compare against.</summary>
    public static readonly PublishCapabilities Full = new(true);
}

/// <summary>
/// Gathers the current <see cref="SurfaceState"/> from the settings and the live services. The one
/// impure half of the published surface: the entity table it feeds is pure.
/// </summary>
/// <remarks>Runs on the MQTT threads, so it must not block on the UI.</remarks>
internal static class SurfaceReader
{
    public static SurfaceState Read()
    {
        var focus = FocusSessionService.Current;
        int? brightness = ReadBrightness(
            () => ScreenBrightnessService.IsSupported, () => ScreenBrightnessService.Current);
        var now = DateTimeOffset.Now;
        return SettingsService.Read(s => From(s, focus, brightness, now));
    }

    /// <summary>The brightness to publish: the live reading only when the machine can be asked, so a
    /// machine with no display Windows can read this from never pays for — or logs against — a query
    /// with no answer, every publish cycle, forever.</summary>
    internal static int? ReadBrightness(Func<bool> isSupported, Func<int?> current) =>
        isSupported() ? current() : null;

    /// <summary>What this machine can honour. Throws rather than answering when the display cannot be
    /// asked, so the announcement keeps the disposition already recorded instead of withdrawing the
    /// brightness entities on one unanswered query.</summary>
    public static PublishCapabilities Capabilities() =>
        new(ScreenBrightness: ScreenBrightnessService.IsSupported);

    /// <summary>
    /// The projection itself, over supplied state rather than the singletons, so what does and does
    /// not reach an entity is testable.
    /// </summary>
    internal static SurfaceState From(
        AppSettings s, FocusSnapshot focus, int? brightness, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(s);
        return new SurfaceState(
            ScreenBrightness:      brightness,
            FocusStage:            focus.Stage,
            FocusRemainingMinutes: focus.MinutesLeft(now),
            FocusSessionMinutes:   s.FocusSessionMinutes,
            // A running session reports the levers it actually holds — a refused block reads off —
            // and with none running these read the defaults the next session starts from.
            FocusBlocksNetwork:    focus.IsRunning ? focus.BlocksNetwork : s.FocusBlocksNetwork,
            FocusDimsScreen:      focus.IsRunning ? focus.DimsScreen : s.FocusDimsScreen,
            FocusBlocksInput:      focus.IsRunning ? focus.BlocksInput : s.FocusBlocksInput,
            // A running session reports the kind it was started as; the stored default is the kind
            // the next session from Home Assistant runs as.
            FocusKind:             focus.IsRunning ? focus.Kind : s.FocusSessionKind,
            NamedSessionOptions:   NamedSessions.Options(s.NamedSessions),
            // The running session's own named session while one runs on one, the one in use otherwise.
            NamedSession:          NamedSessions.OptionOf(s.NamedSessions,
                                       (focus.IsRunning ? NamedSessions.Find(s, focus.NamedSession) : null)?.Key
                                       ?? NamedSessions.InUse(s).Key),
            // A running Program focus session reports its own mode, which the grace period may have
            // changed; otherwise the saved mode of the session in use.
            ProgramFocusMode:      focus is { IsRunning: true, Kind: FocusSessionKind.ProgramFocus }
                                       ? focus.Mode : NamedSessions.InUse(s).Mode,
            FocusTest:             focus.IsRunning && focus.Test,
            FocusStageSecondsLeft: focus.StageSecondsLeft(now));
    }
}

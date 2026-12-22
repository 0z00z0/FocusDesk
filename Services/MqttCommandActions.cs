namespace FocusDesk.Services;

/// <summary>The settings an inbound MQTT command can write — the same writes the Settings window
/// makes. Behind an interface so the command seam is testable without touching settings.json or a
/// display.</summary>
/// <remarks>A method whose write reaches a service that records a cause takes the entity id the
/// command arrived on, so the trail names the entity rather than the receiver. A plain settings
/// write records nothing and needs none.</remarks>
internal interface ISettingsActions
{
    /// <summary>Sets the display brightness, remembering what it was on the first change.</summary>
    void SetScreenBrightness(int percent, string entityId);

    /// <summary>Puts back the brightness remembered before the first change.</summary>
    void RestoreScreenBrightness(string entityId);

    /// <summary>Arms a focus session, or asks to cancel the one running — which opens the staged
    /// wait rather than ending it.</summary>
    void SetFocusSession(bool on, string entityId);

    /// <summary>How long the next session runs. Changing it while one runs changes the next one
    /// only.</summary>
    void SetFocusSessionMinutes(int minutes);

    /// <summary>The kind the next session started from Home Assistant runs as. Refused while one
    /// runs.</summary>
    void SetFocusSessionKind(FocusSessionKind kind);

    /// <summary>Whether the next screen break blocks the network. Refused while one runs.</summary>
    void SetFocusBlocksNetwork(bool on);

    /// <summary>Which named session the next Program focus session from MQTT runs on, by its published
    /// option. Refused while one runs.</summary>
    void SetFocusNamedSession(string option);

    /// <summary>The mode of the named session in use. While a session runs it changes the running
    /// session's mode in the grace period and is refused at any other time.</summary>
    void SetProgramFocusMode(ProgramFocusMode mode, string entityId);

    /// <summary>Whether the next screen break dims the screen. Refused while one runs.</summary>
    void SetFocusDimsScreen(bool on);

    /// <summary>Whether the next screen break blocks the mouse and keyboard. Refused while one
    /// runs.</summary>
    void SetFocusBlocksInput(bool on);
}

/// <summary>The live settings writes behind every inbound command.</summary>
internal sealed class MqttCommandActions : ISettingsActions
{
    /// <summary>Raised after a command has changed something, so the surface is republished without
    /// waiting for the next pass.</summary>
    public event Action? Changed;

    private readonly Func<string, ActionCause> _cause;

    /// <param name="cause">The cause a write names, from the entity id it arrived on. Home Assistant
    /// by default; the local control pipe passes its own, so its starts name the pipe.</param>
    public MqttCommandActions(Func<string, ActionCause>? cause = null) =>
        _cause = cause ?? ActionCause.HomeAssistant;

    // Through the service rather than a plain write: the display is what changes, and the record of
    // what to put back is written inside it. A plain settings write would reach neither.
    public void SetScreenBrightness(int percent, string entityId)
    {
        ScreenBrightnessService.Set(percent, _cause(entityId));
        Raise();
    }

    public void RestoreScreenBrightness(string entityId)
    {
        ScreenBrightnessService.Restore(_cause(entityId));
        Raise();
    }

    // Through the service, like the two above: arming moves the display and writes the session down
    // before anything else happens.
    public void SetFocusSession(bool on, string entityId)
    {
        if (on) FocusSessionService.Arm(_cause(entityId));
        else FocusSessionService.RequestCancel(_cause(entityId));
        Raise();
    }

    public void SetFocusSessionMinutes(int minutes) => Write(s => s.FocusSessionMinutes = minutes);

    public void SetFocusSessionKind(FocusSessionKind kind) => WriteUnlessSessionRunning(
        s => s.FocusSessionKind = kind, "the kind of session");

    public void SetFocusBlocksNetwork(bool on) => WriteUnlessSessionRunning(
        s => s.FocusBlocksNetwork = on, "which lever blocks the network");

    public void SetFocusNamedSession(string option)
    {
        bool running = FocusSessionService.LeversAreLocked;
        var choice = NamedSessions.Choice.NotAnOption;
        SettingsService.Update(s => choice = NamedSessions.Choose(s, option, running));
        if (choice != NamedSessions.Choice.Chosen)
            AppLog.Info(choice == NamedSessions.Choice.SessionRunning
                ? "Focus: the named session cannot change while a session is running."
                : "Focus: the chosen named session is no longer in the list.");
        Raise();
    }

    // While a session runs the engine decides: it accepts a change only in the grace period.
    public void SetProgramFocusMode(ProgramFocusMode mode, string entityId)
    {
        if (FocusSessionService.LeversAreLocked)
        {
            var outcome = FocusSessionService.ChangeMode(mode, _cause(entityId));
            if (outcome is not (FocusGraceChange.Changed or FocusGraceChange.Unchanged))
                AppLog.Info($"Focus: the mode could not change while a session is running ({outcome}).");
        }
        else SettingsService.Update(s => NamedSessions.InUse(s).Mode = mode);
        Raise();
    }

    public void SetFocusDimsScreen(bool on) => WriteUnlessSessionRunning(
        s => s.FocusDimsScreen = on, "which lever dims the screen");

    public void SetFocusBlocksInput(bool on) => WriteUnlessSessionRunning(
        s => s.FocusBlocksInput = on, "which lever blocks the mouse and keyboard");

    /// <summary>A lever choice, refused while a session runs. Turning one off part-way through would
    /// either restore the screen while the session still claims to be running, or leave that lever's
    /// record parked with nothing owning it.</summary>
    /// <remarks>The refusal is a write that does not happen: the entity reflects its own value back
    /// after the debounce, so the receiver's switch returns to what the session is actually
    /// using.</remarks>
    private void WriteUnlessSessionRunning(Action<AppSettings> mutate, string what)
    {
        if (FocusSessionService.LeversAreLocked)
        {
            AppLog.Info($"Focus: {what} cannot change while a session is running.");
            Raise();
            return;
        }
        Write(mutate);
    }

    private void Write(Action<AppSettings> mutate)
    {
        SettingsService.Update(mutate);
        Raise();
    }

    private void Raise() => Changed?.Invoke();
}

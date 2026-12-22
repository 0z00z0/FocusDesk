using System.Globalization;

namespace FocusDesk.Services;

/// <summary>The local control pipe's requests, one line in, one line out; no request stops a session,
/// since the staged cancel from MQTT is the only early end.</summary>
internal sealed class LocalControlRequests(
    ISettingsActions settings, Func<SurfaceState?> surface, Func<string, string?> namedSessionOption)
{
    private const string Source = "local_control_pipe";

    public string Handle(string request)
    {
        string[] words = (request ?? "").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 1 && words[0] == "state") return State();
        if (words.Length is 2 or 3 && words[0] == "start") return Start(words[1], words.Length == 3 ? words[2] : null);
        return Refused("the request is not one of 'state', 'start <key> [minutes]' or 'start screen-break [minutes]'.");
    }

    private string State() =>
        surface() is { } v ? Ok(v) : Refused("the session state cannot be read.");

    // Refused before any write while a session runs, so the next session's length stays as it was.
    private string Start(string target, string? minutesWord)
    {
        int? minutes = null;
        if (minutesWord is not null)
        {
            if (!int.TryParse(minutesWord, NumberStyles.None, CultureInfo.InvariantCulture, out int m)
                || m < FocusSessionEngine.MinMinutes || m > FocusSessionEngine.MaxMinutes)
                return Refused($"the length is not a whole number of minutes from {FocusSessionEngine.MinMinutes} to {FocusSessionEngine.MaxMinutes}.");
            minutes = m;
        }

        string? option = null;
        if (target != FocusSessionKinds.ScreenBreakWord)
        {
            option = namedSessionOption(target);
            if (option is null) return Refused("the key names no named session.");
        }

        if (surface() is not { } before) return Refused("the session state cannot be read.");
        if (before.FocusStage != FocusSessionStage.Off) return Refused("a session is already running.");

        settings.SetFocusSessionKind(option is null ? FocusSessionKind.ScreenBreak : FocusSessionKind.ProgramFocus);
        if (option is not null) settings.SetFocusNamedSession(option);
        if (minutes is { } length) settings.SetFocusSessionMinutes(length);
        settings.SetFocusSession(true, Source);

        return surface() is { FocusStage: not FocusSessionStage.Off } after
            ? Ok(after)
            : Refused("the session could not start; the log says why.");
    }

    private static string Ok(SurfaceState v) =>
        v.FocusRemainingMinutes is { } left
            ? $"ok {FocusSessionStages.Label(v.FocusStage)} {left.ToString(CultureInfo.InvariantCulture)}"
            : $"ok {FocusSessionStages.Label(v.FocusStage)}";

    private static string Refused(string reason) => "refused " + reason;
}

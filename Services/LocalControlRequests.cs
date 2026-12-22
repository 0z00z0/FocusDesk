using System.Text.Json;
using System.Text.Json.Nodes;

namespace FocusDesk.Services;

/// <summary>The saved named sessions and the one in use, as the pipe reads them.</summary>
internal readonly record struct NamedSessionList(IReadOnlyList<NamedSession> Sessions, string InUseKey);

/// <summary>The local control pipe's requests, one JSON line in, one JSON line out; no request stops a
/// session, since the staged cancel from MQTT is the only early end.</summary>
internal sealed class LocalControlRequests(
    ISettingsActions settings, Func<SurfaceState?> surface, Func<NamedSessionList> sessions)
{
    public const string ScreenBreakWord = "screen";

    private const string Source = "local_control_pipe";

    public string Handle(string request)
    {
        JsonElement root;
        try { root = JsonDocument.Parse(request ?? "").RootElement.Clone(); }
        catch (JsonException) { return Refused("The request is not one line of JSON."); }

        string? cmd = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("cmd", out var c)
                      && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
        return cmd switch
        {
            "sessions" => Sessions(),
            "state"    => State(),
            "start"    => Start(root),
            _          => Refused("The request is not one of sessions, start or state."),
        };
    }

    private string Sessions()
    {
        var list = sessions();
        var array = new JsonArray();
        foreach (var n in list.Sessions)
            array.Add(new JsonObject
            {
                ["key"] = n.Key, ["name"] = n.Name, ["mode"] = ProgramFocusModes.Option(n.Mode),
                ["inUse"] = n.Key == list.InUseKey,
            });
        return new JsonObject { ["ok"] = true, ["sessions"] = array }.ToJsonString();
    }

    private string State()
    {
        if (surface() is not { } v) return Refused("The session state cannot be read.");
        bool running = v.FocusStage != FocusSessionStage.Off;
        return new JsonObject
        {
            ["ok"] = true,
            ["state"] = FocusSessionStages.Label(v.FocusStage),
            ["remainingMinutes"] = running ? v.FocusRemainingMinutes : null,
            ["kind"] = running ? FocusSessionKinds.Option(v.FocusKind) : null,
            ["session"] = running && v.FocusKind == FocusSessionKind.ProgramFocus ? NameOf(v.NamedSession) : null,
        }.ToJsonString();
    }

    // The surface names a session by its option; the option's place in the list is the session's.
    private string? NameOf(string? option)
    {
        var list = sessions().Sessions;
        int index = option is null ? -1 : NamedSessions.Options(list).ToList().IndexOf(option);
        return index < 0 ? null : list[index].Name;
    }

    // Refused before any write while a session runs, so the next session's length stays as it was.
    private string Start(JsonElement root)
    {
        if (!root.TryGetProperty("session", out var s) || s.ValueKind != JsonValueKind.String)
            return Refused("The start names no session.");
        string target = s.GetString()!;

        int? minutes = null;
        if (root.TryGetProperty("minutes", out var m) && m.ValueKind != JsonValueKind.Null)
        {
            if (m.ValueKind != JsonValueKind.Number || !m.TryGetInt32(out int length)
                || length < FocusSessionEngine.MinMinutes || length > FocusSessionEngine.MaxMinutes)
                return Refused($"The length is not a whole number of minutes from {FocusSessionEngine.MinMinutes} to {FocusSessionEngine.MaxMinutes}.");
            minutes = length;
        }

        string? option = null;
        if (target != ScreenBreakWord)
        {
            option = NamedSessions.OptionOf(sessions().Sessions, target);
            if (option is null) return Refused("The key names no saved session.");
        }

        if (surface() is not { } before) return Refused("The session state cannot be read.");
        if (before.FocusStage != FocusSessionStage.Off) return Refused("A session is already running.");

        settings.SetFocusSessionKind(option is null ? FocusSessionKind.ScreenBreak : FocusSessionKind.ProgramFocus);
        if (option is not null) settings.SetFocusNamedSession(option);
        if (minutes is { } value) settings.SetFocusSessionMinutes(value);
        settings.SetFocusSession(true, Source);

        return surface() is { FocusStage: not FocusSessionStage.Off }
            ? new JsonObject { ["ok"] = true }.ToJsonString()
            : Refused("FocusDesk could not start the session; its log says why.");
    }

    public static string Refused(string reason) =>
        new JsonObject { ["ok"] = false, ["reason"] = reason }.ToJsonString();
}

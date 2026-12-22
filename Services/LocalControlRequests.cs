using System.Text.Json;
using System.Text.Json.Nodes;
using FocusDesk.Helpers;

namespace FocusDesk.Services;

/// <summary>The saved named sessions and the one in use, as the pipe reads them.</summary>
internal readonly record struct NamedSessionList(IReadOnlyList<NamedSession> Sessions, string InUseKey);

/// <summary>One request the pipe answers: its name, the JSON Schema of the request and of the success
/// reply, and the handler. Declared together, so a request cannot exist without its description.</summary>
internal sealed record PipeCommand(string Name, JsonObject Request, JsonObject Reply, Func<JsonElement, string> Handle);

/// <summary>The local control pipe's requests, one JSON line in, one JSON line out. A stop is the same
/// cancel request as MQTT's session switch turned off: the staged cancel, or at once for a session
/// marked Test.</summary>
internal sealed class LocalControlRequests
{
    public const string ScreenBreakWord = "screen";

    /// <summary>Rises only on a change that breaks a caller; a new field or request leaves it.</summary>
    public const int Protocol = 1;

    private const string Source = "local_control_pipe";

    private readonly ISettingsActions _settings;
    private readonly Func<SurfaceState?> _surface;
    private readonly Func<NamedSessionList> _sessions;

    public LocalControlRequests(ISettingsActions settings, Func<SurfaceState?> surface, Func<NamedSessionList> sessions)
    {
        _settings = settings;
        _surface = surface;
        _sessions = sessions;
        Commands =
        [
            new("sessions", RequestSchema("sessions"), ReplySchema(new()
            {
                ["sessions"] = new JsonObject
                {
                    ["type"] = "array",
                    ["description"] = "Everything that can be started: the saved Program focus sessions, then the screen break.",
                    ["items"] = ObjectSchema(new()
                    {
                        ["key"]   = Typed("string", "What a caller stores and sends to start; the screen break's key is 'screen'."),
                        ["name"]  = Typed("string", "Text for display, in the interface language; a saved session's name can be changed by the user."),
                        ["kind"]  = Words(LocalControlCodes.Kinds, false, "The kind of session, as a code."),
                        ["kindName"] = Typed("string", "The kind as the interface names it, in the interface language; for display only."),
                        ["mode"]  = Words(LocalControlCodes.Modes, true, "The Program focus mode, as a code; null for the screen break."),
                        ["modeName"] = Typed(["string", "null"], "The mode as the interface names it, in the interface language; null for the screen break; for display only."),
                        ["inUse"] = Typed("boolean", "True for the session FocusDesk starts when no choice is made."),
                        ["test"]  = Typed("boolean", "True for a session marked Test, which a stop ends at once."),
                        ["stop"]  = StopSchema(),
                    }),
                },
            }), _ => Sessions()),

            new("start", RequestSchema("start", new()
            {
                ["session"] = Typed("string", "A key from sessions, or 'screen'."),
                ["minutes"] = Range(FocusSessionEngine.MinMinutes, FocusSessionEngine.MaxMinutes,
                                    "The length in whole minutes; the saved length when left out."),
            }, "session"), ReplySchema(new()
            {
                ["kind"]    = Words(LocalControlCodes.Kinds, false, "The kind of session started, as a code."),
                ["kindName"] = Typed("string", "The kind as the interface names it, in the interface language; for display only."),
                ["test"]    = Typed("boolean", "True for a session marked Test, which a stop ends at once."),
                ["minutes"] = Typed("integer", "The length the session was started for."),
                ["stop"]    = StopSchema(),
            }), Start),

            new("state", RequestSchema("state"), ReplySchema(new()
            {
                ["state"]              = Words(LocalControlCodes.States, false, "off, active, ending (the cancel wait) or confirm (a further stop ends the session)."),
                ["remainingMinutes"]   = Typed(["integer", "null"], "Whole minutes, rounded up, to the original end; null when off."),
                ["kind"]               = Words(LocalControlCodes.Kinds, true, "The running kind, as a code; null when off."),
                ["kindName"]           = Typed(["string", "null"], "The running kind as the interface names it, in the interface language; null when off; for display only."),
                ["session"]            = Typed(["string", "null"], "The running saved session's name; null for a screen break or when off."),
                ["test"]               = Typed("boolean", "True while a session marked Test runs."),
                ["stageEndsInSeconds"] = Typed(["integer", "null"], "Seconds left of the wait (Ending) or the window (Confirm); null otherwise."),
            }), _ => State()),

            new("stop", RequestSchema("stop"), ReplySchema(new()
            {
                ["state"]              = Words(LocalControlCodes.States, false, "The state straight after the stop: off when it ended the session, ending when it started the wait."),
                ["stageEndsInSeconds"] = Typed("integer", "0 when the session ended; otherwise the seconds until a further stop is accepted."),
                ["confirmSeconds"]     = Typed("integer", "Only when the wait started: how long the window stays open for the further stop."),
            }, "state", "stageEndsInSeconds"), _ => Stop()),

            new("version", RequestSchema("version"), ReplySchema(new()
            {
                ["protocol"] = Typed("integer", "Rises only on a change that breaks a caller."),
                ["app"]      = Typed("string", "The FocusDesk version."),
            }), _ => Version()),

            new("schema", RequestSchema("schema"), ReplySchema(new()
            {
                ["protocol"] = Typed("integer", "As in version."),
                ["kinds"]    = CodeNameList("The kind codes, each with its display name."),
                ["modes"]    = CodeNameList("The Program focus mode codes, each with its display name."),
                ["states"]   = WordList("The state codes."),
                ["requests"] = new JsonObject
                {
                    ["type"] = "array",
                    ["description"] = "Every request, with the JSON Schema of the request and of its success reply.",
                    ["items"] = ObjectSchema(new()
                    {
                        ["cmd"]     = Typed("string", "The request's name."),
                        ["request"] = Typed("object", "JSON Schema of the request line."),
                        ["reply"]   = Typed("object", "JSON Schema of the success reply."),
                    }),
                },
                ["refusal"] = Typed("object", "JSON Schema of every refused request's reply."),
            }), _ => Schema()),
        ];
    }

    /// <summary>The table the handler dispatches on and the schema reply describes.</summary>
    public IReadOnlyList<PipeCommand> Commands { get; }

    public string Handle(string request)
    {
        JsonElement root;
        try { root = JsonDocument.Parse(request ?? "").RootElement.Clone(); }
        catch (JsonException) { return Refused("The request is not one line of JSON."); }

        string? cmd = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("cmd", out var c)
                      && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
        return Commands.FirstOrDefault(x => x.Name == cmd) is { } command
            ? command.Handle(root)
            : Refused($"The request is not one of {string.Join(", ", Commands.Select(x => x.Name))}.");
    }

    private string Sessions()
    {
        var list = _sessions();
        var array = new JsonArray();
        foreach (var n in list.Sessions)
            array.Add(new JsonObject
            {
                ["key"] = n.Key, ["name"] = n.Name,
                ["kind"] = LocalControlCodes.Kind(FocusSessionKind.ProgramFocus),
                ["kindName"] = LocalControlCodes.KindName(FocusSessionKind.ProgramFocus),
                ["mode"] = LocalControlCodes.Mode(n.Mode),
                ["modeName"] = LocalControlCodes.ModeName(n.Mode),
                ["inUse"] = n.Key == list.InUseKey, ["test"] = n.Test, ["stop"] = StopCondition(n.Test),
            });
        array.Add(new JsonObject
        {
            ["key"] = ScreenBreakWord, ["name"] = AppText.Get("FocusKindScreenBreakOption"),
            ["kind"] = LocalControlCodes.Kind(FocusSessionKind.ScreenBreak),
            ["kindName"] = LocalControlCodes.KindName(FocusSessionKind.ScreenBreak),
            ["mode"] = null, ["modeName"] = null,
            ["inUse"] = false, ["test"] = false, ["stop"] = StopCondition(false),
        });
        return new JsonObject { ["ok"] = true, ["sessions"] = array }.ToJsonString();
    }

    /// <summary>How a running session can be ended, for the listing and the start reply alike: at once
    /// for a session marked Test, otherwise the staged cancel with the engine's own timings.</summary>
    private static JsonObject StopCondition(bool test) => test
        ? new JsonObject { ["immediate"] = true }
        : new JsonObject
        {
            ["immediate"] = false,
            ["waitSeconds"] = (int)FocusSessionStages.CancelWait.TotalSeconds,
            ["confirmSeconds"] = (int)FocusSessionStages.ConfirmWindow.TotalSeconds,
        };

    private string State()
    {
        if (_surface() is not { } v) return Refused("The session state cannot be read.");
        bool running = v.FocusStage != FocusSessionStage.Off;
        return new JsonObject
        {
            ["ok"] = true,
            ["state"] = LocalControlCodes.State(v.FocusStage),
            ["remainingMinutes"] = running ? v.FocusRemainingMinutes : null,
            ["kind"] = running ? LocalControlCodes.Kind(v.FocusKind) : null,
            ["kindName"] = running ? LocalControlCodes.KindName(v.FocusKind) : null,
            ["session"] = running && v.FocusKind == FocusSessionKind.ProgramFocus ? NameOf(v.NamedSession) : null,
            ["test"] = running && v.FocusTest,
            ["stageEndsInSeconds"] = v.FocusStageSecondsLeft,
        }.ToJsonString();
    }

    // The same call as MQTT's session switch turned off; the engine decides between the staged
    // cancel and the immediate end, and the reply reports the state read straight after.
    private string Stop()
    {
        if (_surface() is not { } before) return Refused("The session state cannot be read.");
        if (before.FocusStage == FocusSessionStage.Off) return Refused("No session is running.");

        _settings.SetFocusSession(false, Source);

        if (_surface() is not { } after) return Refused("The session state cannot be read.");
        if (after.FocusStage == FocusSessionStage.Off)
            return new JsonObject { ["ok"] = true, ["state"] = LocalControlCodes.State(FocusSessionStage.Off), ["stageEndsInSeconds"] = 0 }.ToJsonString();
        if (after.FocusStage == before.FocusStage)
            return new JsonObject
            {
                ["ok"] = false,
                ["reason"] = "The stop is refused: the wait after the first stop has not run out.",
                ["stageEndsInSeconds"] = after.FocusStageSecondsLeft,
            }.ToJsonString();
        return new JsonObject
        {
            ["ok"] = true,
            ["state"] = LocalControlCodes.State(after.FocusStage),
            ["stageEndsInSeconds"] = after.FocusStageSecondsLeft,
            ["confirmSeconds"] = (int)FocusSessionStages.ConfirmWindow.TotalSeconds,
        }.ToJsonString();
    }

    private static string Version() =>
        new JsonObject { ["ok"] = true, ["protocol"] = Protocol, ["app"] = AppInfo.Version }.ToJsonString();

    private string Schema()
    {
        var requests = new JsonArray();
        foreach (var command in Commands)
            requests.Add(new JsonObject
            {
                ["cmd"] = command.Name,
                ["request"] = command.Request.DeepClone(),
                ["reply"] = command.Reply.DeepClone(),
            });
        return new JsonObject
        {
            ["ok"] = true,
            ["protocol"] = Protocol,
            ["kinds"] = new JsonArray([.. Enum.GetValues<FocusSessionKind>().Select(k => (JsonNode?)new JsonObject
                { ["code"] = LocalControlCodes.Kind(k), ["name"] = LocalControlCodes.KindName(k) })]),
            ["modes"] = new JsonArray([.. Enum.GetValues<ProgramFocusMode>().Select(m => (JsonNode?)new JsonObject
                { ["code"] = LocalControlCodes.Mode(m), ["name"] = LocalControlCodes.ModeName(m) })]),
            ["states"] = new JsonArray([.. LocalControlCodes.States.Select(w => (JsonNode?)w)]),
            ["requests"] = requests,
            ["refusal"] = ObjectSchema(new()
            {
                ["ok"] = new JsonObject { ["type"] = "boolean", ["enum"] = new JsonArray(false) },
                ["reason"] = Typed("string", "One plain English sentence."),
                ["stageEndsInSeconds"] = Typed("integer", "Only on a stop refused during the wait: the seconds left of it."),
            }, "ok", "reason"),
        }.ToJsonString();
    }

    // The surface names a session by its option; the option's place in the list is the session's.
    private string? NameOf(string? option)
    {
        var list = _sessions().Sessions;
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
            option = NamedSessions.OptionOf(_sessions().Sessions, target);
            if (option is null) return Refused("The key names no saved session.");
        }

        if (_surface() is not { } before) return Refused("The session state cannot be read.");
        if (before.FocusStage != FocusSessionStage.Off) return Refused("A session is already running.");

        _settings.SetFocusSessionKind(option is null ? FocusSessionKind.ScreenBreak : FocusSessionKind.ProgramFocus);
        if (option is not null) _settings.SetFocusNamedSession(option);
        if (minutes is { } value) _settings.SetFocusSessionMinutes(value);
        _settings.SetFocusSession(true, Source);

        return _surface() is { FocusStage: not FocusSessionStage.Off } after
            ? new JsonObject
            {
                ["ok"] = true,
                ["kind"] = LocalControlCodes.Kind(after.FocusKind),
                ["kindName"] = LocalControlCodes.KindName(after.FocusKind),
                ["test"] = after.FocusTest,
                ["minutes"] = minutes ?? after.FocusSessionMinutes,
                ["stop"] = StopCondition(after.FocusTest),
            }.ToJsonString()
            : Refused("FocusDesk could not start the session; its log says why.");
    }

    public static string Refused(string reason) =>
        new JsonObject { ["ok"] = false, ["reason"] = reason }.ToJsonString();

    // ── JSON Schema (draft 2020-12 keywords only), as plain data ─────────────────────────────────

    private static JsonObject Typed(string type, string description) =>
        new() { ["type"] = type, ["description"] = description };

    private static JsonObject Typed(string[] types, string description) =>
        new() { ["type"] = new JsonArray([.. types.Select(t => (JsonNode?)t)]), ["description"] = description };

    private static JsonObject Range(int minimum, int maximum, string description) =>
        new() { ["type"] = "integer", ["minimum"] = minimum, ["maximum"] = maximum, ["description"] = description };

    /// <summary>A field holding one of a vocabulary's words, read from the vocabulary itself.</summary>
    private static JsonObject Words(IReadOnlyList<string> words, bool nullable, string description)
    {
        var values = new JsonArray([.. words.Select(w => (JsonNode?)w)]);
        if (nullable) values.Add(null);
        return new JsonObject
        {
            ["type"] = nullable ? new JsonArray("string", "null") : (JsonNode)"string",
            ["enum"] = values,
            ["description"] = description,
        };
    }

    private static JsonObject WordList(string description) => new()
    {
        ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = description,
    };

    private static JsonObject CodeNameList(string description) => new()
    {
        ["type"] = "array",
        ["items"] = ObjectSchema(new()
        {
            ["code"] = Typed("string", "The technical code; never changes with the language."),
            ["name"] = Typed("string", "The display name, in the interface language."),
        }),
        ["description"] = description,
    };

    private static JsonObject ObjectSchema(JsonObject properties, params string[] required) => new()
    {
        ["type"] = "object",
        ["properties"] = properties,
        ["required"] = new JsonArray([.. (required.Length > 0 ? required : properties.Select(p => p.Key)).Select(r => (JsonNode?)r)]),
    };

    private static JsonObject RequestSchema(string name, JsonObject? fields = null, params string[] required)
    {
        var properties = new JsonObject { ["cmd"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray(name) } };
        foreach (var (key, value) in fields ?? new JsonObject()) properties[key] = value?.DeepClone();
        return ObjectSchema(properties, ["cmd", .. required]);
    }

    /// <summary>A success reply: "ok" true and the fields given, all required unless named.</summary>
    private static JsonObject ReplySchema(JsonObject fields, params string[] required)
    {
        var properties = new JsonObject { ["ok"] = new JsonObject { ["type"] = "boolean", ["enum"] = new JsonArray(true) } };
        foreach (var (key, value) in fields) properties[key] = value?.DeepClone();
        return ObjectSchema(properties, required.Length > 0 ? ["ok", .. required] : []);
    }

    private static JsonObject StopSchema() => new()
    {
        ["type"] = "object",
        ["description"] = "How a running session of this entry ends early: at once for a session marked Test, otherwise a wait and then a window for a further stop.",
        ["properties"] = new JsonObject
        {
            ["immediate"]      = Typed("boolean", "True only for a session marked Test."),
            ["waitSeconds"]    = Typed("integer", "Only when not immediate: the wait after the first stop."),
            ["confirmSeconds"] = Typed("integer", "Only when not immediate: the window in which a further stop ends the session."),
        },
        ["required"] = new JsonArray("immediate"),
    };
}

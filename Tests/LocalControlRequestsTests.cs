using System.Collections.Generic;
using System.Linq;
using FocusDesk.Services;
using Xunit;

namespace FocusDesk.Tests;

public class LocalControlRequestsTests
{
    private const string Key = "0f8fad5bd9cb469fa16570867728950e";

    private static (LocalControlRequests Requests, FakeSettingsActions Spy) Compose(
        params FocusSessionStage[] stages)
    {
        var spy = new FakeSettingsActions();
        var queue = new Queue<FocusSessionStage>(stages);
        var writing = new NamedSession { Key = Key, Name = "Writing" };
        var requests = new LocalControlRequests(
            spy,
            () => MqttTestBed.Surface(focusStage: queue.Count > 1 ? queue.Dequeue() : queue.Peek(), focusRemaining: 25),
            () => new NamedSessionList([writing], Key));
        return (requests, spy);
    }

    [Fact]
    public void A_start_with_a_key_goes_through_the_seam_in_order()
    {
        var (requests, spy) = Compose(FocusSessionStage.Off, FocusSessionStage.Active);

        Assert.StartsWith("""{"ok":true,""", requests.Handle($$"""{"cmd":"start","session":"{{Key}}","minutes":25}"""));
        Assert.Equal(
            new[] { "FocusSessionKind=ProgramFocus", "FocusNamedSession=Writing", "FocusSessionMinutes=25", "FocusSession=True" },
            spy.Calls);
    }

    [Fact]
    public void Sessions_lists_key_name_mode_and_in_use()
    {
        var (requests, _) = Compose(FocusSessionStage.Off);

        Assert.Equal(
            $$$"""{"ok":true,"sessions":[{"key":"{{{Key}}}","name":"Writing","kind":"program_focus","kindName":"{{{AppText.Get("FocusKindProgramFocusOption")}}}","mode":"allow_listed_only","modeName":"{{{AppText.Get("ProgramFocusModeAllowListed")}}}","inUse":true,"test":false,"stop":{"immediate":false,"waitSeconds":300,"confirmSeconds":10}},{"key":"screen","name":"{{{AppText.Get("FocusKindScreenBreakOption")}}}","kind":"screen_break","kindName":"{{{AppText.Get("FocusKindScreenBreakOption")}}}","mode":null,"modeName":null,"inUse":false,"test":false,"stop":{"immediate":false,"waitSeconds":300,"confirmSeconds":10}}]}""",
            requests.Handle("""{"cmd":"sessions"}"""));
    }

    [Fact]
    public void State_reads_the_stage_word_and_minutes_left()
    {
        var (requests, _) = Compose(FocusSessionStage.Ending);

        Assert.Equal(
            $$"""{"ok":true,"state":"ending","remainingMinutes":25,"kind":"screen_break","kindName":"{{AppText.Get("FocusKindScreenBreakOption")}}","session":null,"test":false,"stageEndsInSeconds":null}""",
            requests.Handle("""{"cmd":"state"}"""));
    }

    [Theory]
    [InlineData("""{"cmd":"start","session":"Writing"}""")]   // a name, never a key
    [InlineData("""{"cmd":"start","session":"1f8fad5bd9cb469fa16570867728950e"}""")]
    [InlineData("""{"cmd":"start","session":"screen","minutes":0}""")]
    [InlineData("""{"cmd":"cancel"}""")]
    [InlineData("state")]
    public void An_unknown_key_or_request_is_refused_and_writes_nothing(string request)
    {
        var (requests, spy) = Compose(FocusSessionStage.Active);

        Assert.StartsWith("""{"ok":false,"reason":""", requests.Handle(request));
        Assert.Empty(spy.Calls);
    }

    [Fact]
    public void Schema_describes_every_dispatched_command_with_a_request_and_a_reply_schema()
    {
        var (requests, _) = Compose(FocusSessionStage.Off);

        using var schema = System.Text.Json.JsonDocument.Parse(requests.Handle("""{"cmd":"schema"}"""));
        var described = schema.RootElement.GetProperty("requests").EnumerateArray().ToList();

        Assert.Equal(requests.Commands.Select(c => c.Name), described.Select(d => d.GetProperty("cmd").GetString()));
        Assert.All(described, d =>
        {
            Assert.Equal("object", d.GetProperty("request").GetProperty("type").GetString());
            Assert.Equal("object", d.GetProperty("reply").GetProperty("type").GetString());
        });
        Assert.Contains("program_focus", schema.RootElement.GetProperty("kinds").EnumerateArray().Select(k => k.GetProperty("code").GetString()));
        Assert.Contains("off", schema.RootElement.GetProperty("states").EnumerateArray().Select(s => s.GetString()));
    }

    [Fact]
    public void Every_value_has_exactly_one_code_made_of_lower_case_letters_and_underscores()
    {
        var tables = new (int Values, string[] Codes)[]
        {
            (Enum.GetValues<FocusSessionKind>().Length,  [.. Enum.GetValues<FocusSessionKind>().Select(LocalControlCodes.Kind)]),
            (Enum.GetValues<ProgramFocusMode>().Length,  [.. Enum.GetValues<ProgramFocusMode>().Select(LocalControlCodes.Mode)]),
            (Enum.GetValues<FocusSessionStage>().Length, [.. Enum.GetValues<FocusSessionStage>().Select(LocalControlCodes.State)]),
        };

        Assert.All(tables, t =>
        {
            Assert.Equal(t.Values, t.Codes.Length);
            Assert.Equal(t.Codes.Length, t.Codes.Distinct().Count());
            Assert.All(t.Codes, code => Assert.Matches("^[a-z]+(_[a-z]+)*$", code));
        });
    }

    [Fact]
    public void Only_stop_turns_a_session_off()
    {
        var (requests, spy) = Compose(FocusSessionStage.Off, FocusSessionStage.Active);

        requests.Handle("""{"cmd":"start","session":"screen"}""");
        foreach (var cmd in new[] { "state", "sessions", "pause", "cancel" }) requests.Handle($$"""{"cmd":"{{cmd}}"}""");

        Assert.Contains("FocusSession=True", spy.Calls);
        Assert.DoesNotContain("FocusSession=False", spy.Calls);
    }
}

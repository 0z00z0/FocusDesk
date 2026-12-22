using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using FocusDesk.Services;
using Xunit;

namespace FocusDesk.Tests;

/// <summary>
/// The on-disk shape: that the key order is the one the Settings window presents, that no persisted
/// setting is left out of a group, and that a document this build must not touch is left alone.
/// </summary>
public class SettingsFileShapeTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), $"focusdesk-shape-test-{Guid.NewGuid():N}");

    private string File_ => Path.Combine(_dir, "settings.json");

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort cleanup */ }
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// The key order the file is written in, spelled out rather than read back from the shape: a
    /// test deriving the sequence from the writer's own source follows a reordering instead of
    /// catching it. Groups run in navigation order; rows run in the order they appear on the page.
    /// </summary>
    private static readonly string[] ExpectedKeyOrder =
    [
        // The store's own document key, written first. This application's Version key is not written
        // by this build; where a document already carries one it survives beside this.
        "ConfigVersion",
        "Focus",
        "Focus.FocusSessionMinutes",
        "Focus.FocusGraceSeconds",
        "Focus.FocusPointShown",
        "Focus.FocusPointStartsSession",
        "Focus.FocusPointSeconds",
        "Focus.FocusSessionKind",
        "Focus.FocusBlocksNetwork",
        "Focus.ScreenBreakNetworkExceptions",
        "Focus.FocusProgramsDefaultAction",
        "Focus.FocusDimsScreen",
        "Focus.FocusCoverVisual",
        "Focus.FocusBlocksInput",
        "Focus.FocusSessionStartedAt",
        "Focus.FocusSessionEndsAt",
        "Focus.FocusSessionRunningKind",
        "Focus.FocusSessionBlockedNetwork",
        "Focus.FocusSessionDimmedScreen",
        "Focus.FocusSessionCoveredScreen",
        "Focus.FocusSessionBlockedInput",
        "Focus.FocusSessionLimitedPrograms",
        "Focus.FocusSessionGoal",
        "Focus.FocusSessionMode",
        "Focus.FocusSessionNamedSession",
        "Focus.FocusSessionTest",
        "Focus.FocusSavedFirewall",
        "ProgramFocus",
        "ProgramFocus.NamedSessions",
        "ProgramFocus.SelectedNamedSession",
        "Screen",
        "Screen.ScreenSavedBrightness",
        "Appearance",
        "Appearance.PromoteTrayIcon",
        // State rather than a setting: what the shell held before the row above was first switched
        // on. It trails the row for that reason.
        "Appearance.TrayIconPromotionRestoreFor",
        "Appearance.TrayIconPromotionRestoreValue",
        "About",
        "About.InstallUpdatesUnattended",
        // Not a page: where the Settings window was last left. It trails the pages for that reason.
        "Window",
        "Window.SettingsWindowX",
        "Window.SettingsWindowY",
        "Window.SettingsWindowWidth",
        "Window.SettingsWindowHeight",
    ];

    /// <summary>Group name then each of its keys, in the order they appear in the written file.</summary>
    private static List<string> KeyOrderOf(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var order = new List<string>();
        foreach (var group in doc.RootElement.EnumerateObject())
        {
            order.Add(group.Name);
            if (group.Value.ValueKind != JsonValueKind.Object) continue;   // the version key
            foreach (var leaf in group.Value.EnumerateObject())
                order.Add($"{group.Name}.{leaf.Name}");
        }
        return order;
    }

    [Fact]
    public void TheFileIsWrittenInTheOrderTheSettingsWindowPresents()
    {
        Directory.CreateDirectory(_dir);
        Assert.True(SettingsService.WriteTo(new AppSettings(), File_));

        Assert.Equal(ExpectedKeyOrder, KeyOrderOf(System.IO.File.ReadAllText(File_)));
    }

    /// <summary>
    /// The loss guard. Reflects over <c>AppSettings</c> — a different source from the shape — so a
    /// persisted setting that never reached a group is named here rather than vanishing from the
    /// file. Sets, not counts: a count matches for the wrong reason.
    /// </summary>
    [Fact]
    public void EveryPersistedSettingLandsInExactlyOneGroup()
    {
        var persisted = typeof(AppSettings)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanWrite && p.GetCustomAttribute<JsonIgnoreAttribute>() is null)
            .Select(p => p.Name)
            .ToHashSet(StringComparer.Ordinal);

        var grouped = typeof(SettingsFile)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(g => g.PropertyType.IsNested)          // skips the version key, which groups nothing
            .SelectMany(g => g.PropertyType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Select(p => p.Name)
            // Read from an earlier document to migrate and never written, so no setting carries it.
            .Where(n => !SettingsFile.ReadOnlyKeys.Contains(n, StringComparer.Ordinal))
            .ToList();

        Assert.Empty(grouped.GroupBy(n => n, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key));

        string missing = string.Join(", ", persisted.Except(grouped, StringComparer.Ordinal).Order(StringComparer.Ordinal));
        string extra   = string.Join(", ", grouped.Except(persisted, StringComparer.Ordinal).Order(StringComparer.Ordinal));

        Assert.Equal("", $"not in any group: [{missing}]  in a group but not persisted: [{extra}]"
                             .Replace("not in any group: []  in a group but not persisted: []", "", StringComparison.Ordinal));
    }

    /// <summary>The firewall state a block displaced survives the document, profile by profile and by
    /// name. A record lost or misread here is a firewall nothing puts back.</summary>
    [Fact]
    public void TheSavedFirewallStateSurvivesARoundTrip()
    {
        Directory.CreateDirectory(_dir);
        FirewallProfileSetting[] saved =
        [
            new(FirewallProfile.Domain, BlockOutbound: false, BlockAllInbound: true),
            new(FirewallProfile.Private, BlockOutbound: false, BlockAllInbound: false),
            new(FirewallProfile.Public, BlockOutbound: true, BlockAllInbound: false),
        ];
        Assert.True(SettingsService.WriteTo(new AppSettings { FocusSavedFirewall = [.. saved] }, File_));

        Assert.Contains("\"Public\"", System.IO.File.ReadAllText(File_), StringComparison.Ordinal);
        Assert.Equal(saved, SettingsService.ReadFrom(File_)!.FocusSavedFirewall);
    }

    /// <summary>A round trip must not quietly lower a value. The defaults are what an installation
    /// that has opened nothing carries, so they are the reading that matters most.</summary>
    [Fact]
    public void TheDefaultsSurviveARoundTrip()
    {
        Directory.CreateDirectory(_dir);
        var before = new AppSettings
        {
            ScreenSavedBrightness     = 42,
            FocusSessionMinutes       = 90,
            FocusBlocksNetwork        = true,
            NamedSessions             = [NamedSession.Create("Writing", programs:
            [
                new() { Kind = FocusProgramKind.ProgramFile, Id = @"C:\Program Files\Example\editor.exe",
                        StartEntry = @"C:\ProgramData\Example\Editor.lnk", CanRun = true },
                new() { Kind = FocusProgramKind.StorePackage, Id = "Example.Notes_8wekyb3d8bbwe",
                        StartEntry = "Example.Notes_8wekyb3d8bbwe!App", CanRun = true,
                        WhenNotAllowed = FocusProgramAction.AskToClose },
                new() { Kind = FocusProgramKind.WebApp, Id = "Brave._crx_abcdefghijklmnopqrstuvwxyz",
                        BrowserPath = @"C:\Program Files\Example\browser.exe",
                        WhenNotAllowed = FocusProgramAction.ForceClose },
            ]), NamedSession.Create("Calls")],
            FocusProgramsDefaultAction = FocusProgramAction.AskToClose,
            FocusDimsScreen           = false,
            FocusCoverVisual          = CoverVisual.FocusPoint,
            FocusBlocksInput          = false,
            FocusSessionEndsAt        = new DateTimeOffset(2026, 9, 20, 13, 0, 0, TimeSpan.Zero),
            FocusSessionCoveredScreen = true,
            FocusSessionBlockedInput  = true,
            FocusSessionBlockedNetwork = true,
            FocusSessionKind          = FocusSessionKind.ProgramFocus,
            FocusSessionRunningKind   = FocusSessionKind.ProgramFocus,
            FocusSessionLimitedPrograms = true,
            FocusSessionGoal          = "Write the report",
            InstallUpdatesUnattended  = true,
            FocusPointShown           = false,
            FocusPointStartsSession   = true,
            FocusPointSeconds         = 120,
        };
        before.SelectedNamedSession = before.NamedSessions[1].Key;
        before.FocusSessionNamedSession = before.NamedSessions[0].Key;
        Assert.True(SettingsService.WriteTo(before, File_));

        var after = SettingsService.ReadFrom(File_);

        Assert.NotNull(after);
        Assert.Equal(Describe(before), Describe(after!));
        Assert.Equal(before.NamedSessions.Select(n => n.Key), after!.NamedSessions.Select(n => n.Key));
        Assert.Equal((before.SelectedNamedSession, before.FocusSessionNamedSession),
                     (after.SelectedNamedSession, after.FocusSessionNamedSession));
    }

    /// <summary>An earlier bare path list migrates once, with nothing ticked, or a removed program comes back.</summary>
    [Fact]
    public void AnEarlierPathListMigratesOnce_ToEveryTickOffAndMinimise()
    {
        Directory.CreateDirectory(_dir);
        System.IO.File.WriteAllText(File_,
            "{ \"ConfigVersion\": 1, \"Focus\": { \"FocusAllowedPrograms\": "
          + "[ \"C:\\\\Program Files\\\\Example\\\\editor.exe\" ] } }");

        var loaded = SettingsService.ReadFrom(File_);

        Assert.NotNull(loaded);
        var only = Assert.Single(loaded!.NamedSessions[0].Programs);
        Assert.Equal(new FocusProgramEntry
        {
            Kind = FocusProgramKind.ProgramFile, Id = @"C:\Program Files\Example\editor.exe",
            CanRun = false, WhenNotAllowed = FocusProgramAction.Minimise,
        }, only);

        Assert.True(SettingsService.WriteTo(loaded, File_));
        Assert.Contains("\"ProgramFile\"", System.IO.File.ReadAllText(File_), StringComparison.Ordinal);
        Assert.Single(SettingsService.ReadFrom(File_)!.NamedSessions[0].Programs);

        loaded.NamedSessions[0].Programs.Clear();
        Assert.True(SettingsService.WriteTo(loaded, File_));
        Assert.Empty(SettingsService.ReadFrom(File_)!.NamedSessions[0].Programs);
    }

    /// <summary>The two lever switches the kind replaced carry nothing over: a document that asked for
    /// the program limit and no cover still reads as a screen break, and this build never writes
    /// either key. The store never deletes a key, so what stood there stays unread.</summary>
    [Fact]
    public void TheTwoReplacedSwitchesAreNeitherReadNorWritten()
    {
        Directory.CreateDirectory(_dir);
        System.IO.File.WriteAllText(File_,
            "{ \"ConfigVersion\": 1, \"Focus\": { \"FocusLimitsPrograms\": true, \"FocusCoversScreen\": false } }");

        var loaded = SettingsService.ReadFrom(File_);

        Assert.NotNull(loaded);
        Assert.Equal(FocusSessionKind.ScreenBreak, loaded!.FocusSessionKind);
        Assert.Equal(FocusSessionKind.ScreenBreak, loaded.FocusSessionRunningKind);

        loaded.FocusSessionKind = FocusSessionKind.ProgramFocus;
        Assert.True(SettingsService.WriteTo(loaded, File_));
        string written = System.IO.File.ReadAllText(File_);
        Assert.Contains("\"FocusSessionKind\": \"ProgramFocus\"", written, StringComparison.Ordinal);
        Assert.Contains("FocusLimitsPrograms", written, StringComparison.Ordinal);
        Assert.Equal(FocusSessionKind.ProgramFocus, SettingsService.ReadFrom(File_)!.FocusSessionKind);

        string fresh = Path.Combine(_dir, "fresh.json");
        Assert.True(SettingsService.WriteTo(new AppSettings(), fresh));
        Assert.DoesNotContain("FocusLimitsPrograms", System.IO.File.ReadAllText(fresh), StringComparison.Ordinal);
        Assert.DoesNotContain("FocusCoversScreen", System.IO.File.ReadAllText(fresh), StringComparison.Ordinal);
    }

    private static string Describe(AppSettings s) => string.Join('|',
        s.ScreenSavedBrightness, s.FocusSessionMinutes, s.FocusBlocksNetwork,
        string.Join(';', s.NamedSessions.Select(n => $"{n.Name}/{string.Join(',', n.Programs)}")),
        s.FocusProgramsDefaultAction, s.FocusSessionBlockedNetwork,
        s.FocusDimsScreen, s.FocusCoverVisual, s.FocusSessionKind, s.FocusSessionRunningKind,
        s.FocusSessionLimitedPrograms,
        s.FocusBlocksInput, s.FocusSessionStartedAt, s.FocusSessionEndsAt,
        s.FocusSessionDimmedScreen, s.FocusSessionCoveredScreen, s.FocusSessionBlockedInput,
        s.InstallUpdatesUnattended, s.FocusPointShown, s.FocusPointStartsSession, s.FocusPointSeconds,
        s.FocusSessionGoal);

    /// <summary>An empty document reads as this application's defaults, not the section types'. The
    /// two differ: a section type declares no session length and no lever, so binding an empty
    /// document as sections would leave a session that could never be armed.</summary>
    [Fact]
    public void AnAbsentFileYieldsNothingAndAnEmptyOneYieldsDefaults()
    {
        Directory.CreateDirectory(_dir);
        Assert.Null(SettingsService.ReadFrom(File_));

        System.IO.File.WriteAllText(File_, "{}");
        var loaded = SettingsService.ReadFrom(File_);

        Assert.NotNull(loaded);
        Assert.Equal(Describe(new AppSettings()), Describe(loaded!));
        Assert.Empty(Directory.GetFiles(_dir, "settings.*.bad.json"));

        // The focus point shows, waits for its button, and runs a minute, as it did before the rows
        // existed.
        Assert.Equal((true, false, 60), (loaded!.FocusPointShown, loaded.FocusPointStartsSession, loaded.FocusPointSeconds));
    }

    /// <summary>A stored focus-point duration outside 10 to 300 seconds reads as the minute, never as
    /// a window that ends at once or runs for an hour.</summary>
    [Theory]
    [InlineData(9, 60)]
    [InlineData(10, 10)]
    [InlineData(300, 300)]
    [InlineData(301, 60)]
    public void AFocusPointDurationOutOfBoundsReadsAsTheDefault(int stored, int read)
    {
        Directory.CreateDirectory(_dir);
        System.IO.File.WriteAllText(File_, $"{{ \"ConfigVersion\": 1, \"Focus\": {{ \"FocusPointSeconds\": {stored} }} }}");

        Assert.Equal(read, SettingsService.ReadFrom(File_)!.FocusPointSeconds);
    }

    /// <summary>Genuinely broken JSON is set aside and yields nothing. Nothing is returned rather
    /// than the section types' own defaults, which are not this application's.</summary>
    [Fact]
    public void ABrokenFileIsSetAsideAndYieldsNothing()
    {
        Directory.CreateDirectory(_dir);
        System.IO.File.WriteAllText(File_, "{ not json");

        Assert.Null(SettingsService.ReadFrom(File_));
        Assert.Single(Directory.GetFiles(_dir, "settings.*.bad.json"));
    }

    /// <summary>A document from a newer build is neither read nor overwritten, on either version key.
    /// Setting it aside as unreadable would let the next save replace it with defaults.</summary>
    [Theory]
    [InlineData(SettingsFile.VersionKey)]
    [InlineData(SettingsStore.StoreVersionKey)]
    public void AFileFromANewerBuildIsLeftUntouched(string versionKey)
    {
        Directory.CreateDirectory(_dir);
        Assert.True(SettingsService.WriteTo(new AppSettings(), File_));

        string newer = System.IO.File.ReadAllText(File_)
            .Replace($"\"{SettingsStore.StoreVersionKey}\": {SettingsFile.CurrentVersion}",
                     $"\"{versionKey}\": {SettingsFile.CurrentVersion + 1}", StringComparison.Ordinal);
        Assert.Contains($"\"{versionKey}\": {SettingsFile.CurrentVersion + 1}", newer, StringComparison.Ordinal);
        System.IO.File.WriteAllText(File_, newer);

        Assert.Null(SettingsService.ReadFrom(File_));
        Assert.False(SettingsService.WriteTo(new AppSettings(), File_));

        Assert.Equal(newer, System.IO.File.ReadAllText(File_));
        Assert.Empty(Directory.GetFiles(_dir, "settings.*.bad.json"));
    }

    /// <summary>A version 1 document's list becomes "Default" unchanged, once, and its network switch
    /// stays the screen break's: the second start leaves the file byte for byte, and the old list is
    /// never written again.</summary>
    [Fact]
    public void TodaysListCarriesIntoDefaultOnce()
    {
        Directory.CreateDirectory(_dir);
        System.IO.File.WriteAllText(File_,
            "{ \"ConfigVersion\": 1, \"Focus\": { \"FocusBlocksNetwork\": true, \"FocusPrograms\": [ "
          + "{ \"Kind\": \"ProgramFile\", \"Id\": \"C:\\\\Tools\\\\editor.exe\",\"CanRun\": true, \"CanUseNetwork\": true }, "
          + "{ \"Kind\": \"StorePackage\", \"Id\": \"Example.Notes_8wekyb3d8bbwe\", \"CanRun\": true } ] } }");

        var first = SettingsService.ReadFrom(File_)!;
        var only = Assert.Single(first.NamedSessions);
        Assert.Equal(("Default", true), (only.Name, first.FocusBlocksNetwork));
        Assert.Equal([@"C:\Tools\editor.exe", "Example.Notes_8wekyb3d8bbwe"], only.Programs.Select(p => p.Id));
        Assert.True(only.Programs.All(p => p.CanRun));
        Assert.Equal(only.Key, first.SelectedNamedSession);

        string carried = System.IO.File.ReadAllText(File_);
        Assert.Contains("\"ConfigVersion\": 2", carried, StringComparison.Ordinal);
        var second = SettingsService.ReadFrom(File_)!;
        Assert.Equal(carried, System.IO.File.ReadAllText(File_));
        Assert.Equal(only.Key, Assert.Single(second.NamedSessions).Key);

        second.NamedSessions[0].Programs.Clear();
        Assert.True(SettingsService.WriteTo(second, File_));
        Assert.Contains("Example.Notes_8wekyb3d8bbwe", System.IO.File.ReadAllText(File_), StringComparison.Ordinal);
        Assert.Empty(Assert.Single(SettingsService.ReadFrom(File_)!.NamedSessions).Programs);
    }

    /// <summary>After an update nothing opens by itself, and a renamed mode word would reset every session.</summary>
    [Fact]
    public void A110DocumentOpensNothing_AndTheWrittenShapeKeepsItsVersionAndModeWords()
    {
        Directory.CreateDirectory(_dir);
        System.IO.File.WriteAllText(File_,
            "{ \"ConfigVersion\": 2, \"Focus\": { \"FocusBlocksNetwork\": true, \"FocusStartFromDashboard\": true }, "
          + "\"ProgramFocus\": { \"NamedSessions\": [ "
          + "{ \"Key\": \"k1\", \"Name\": \"Writing\", \"BlocksNetwork\": true, \"Programs\": [ "
          + "{ \"Kind\": \"ProgramFile\", \"Id\": \"C:\\\\Tools\\\\editor.exe\", \"CanRun\": true, \"CanUseNetwork\": true, \"WhenNotAllowed\": \"Minimise\" } ] }, "
          + "{ \"Key\": \"k2\", \"Name\": \"Calls\", \"BlocksNetwork\": false, \"Programs\": [] }, "
          + "{ \"Key\": \"k3\", \"Name\": \"Reading\", \"BlocksNetwork\": false, \"Programs\": [] } ], "
          + "\"SelectedNamedSession\": \"k1\" } }");

        var loaded = SettingsService.ReadFrom(File_)!;

        Assert.All(loaded.NamedSessions, n => Assert.Equal(ProgramFocusMode.AllowListed, n.Mode));
        Assert.False(Assert.Single(loaded.NamedSessions[0].Programs).StartWithSession);
        Assert.Empty(loaded.ScreenBreakNetworkExceptions);

        loaded.NamedSessions[1].Mode = ProgramFocusMode.OpenMarkedAllowListed;
        loaded.NamedSessions[2].Mode = ProgramFocusMode.OpenMarkedAllowAll;
        Assert.True(SettingsService.WriteTo(loaded, File_));
        string written = System.IO.File.ReadAllText(File_);

        Assert.Contains("\"ConfigVersion\": 2", written, StringComparison.Ordinal);
        Assert.Contains("\"Mode\": \"AllowListed\"", written, StringComparison.Ordinal);
        Assert.Contains("\"Mode\": \"OpenMarkedAllowListed\"", written, StringComparison.Ordinal);
        Assert.Contains("\"Mode\": \"OpenMarkedAllowAll\"", written, StringComparison.Ordinal);
        Assert.DoesNotContain("CanUseNetwork", written, StringComparison.Ordinal);
    }

    /// <summary>After a restart a running session reads its own named session's list, not the one in
    /// use, which may have moved since it started.</summary>
    [Fact]
    public void ARunningSessionReadsItsOwnListAfterARestart()
    {
        Directory.CreateDirectory(_dir);
        var editor = new FocusProgramEntry { Kind = FocusProgramKind.ProgramFile, Id = @"C:\Tools\editor.exe", CanRun = true };
        var notes  = new FocusProgramEntry { Kind = FocusProgramKind.StorePackage, Id = "Example.Notes_8wekyb3d8bbwe", CanRun = true };
        var running = NamedSession.Create("Writing", programs: [editor]);
        var inUse   = NamedSession.Create("Reading", programs: [notes]);
        Assert.True(SettingsService.WriteTo(new AppSettings
        {
            NamedSessions               = [running, inUse],
            SelectedNamedSession        = inUse.Key,
            FocusSessionEndsAt          = new DateTimeOffset(2026, 10, 25, 13, 0, 0, TimeSpan.Zero),
            FocusSessionRunningKind     = FocusSessionKind.ProgramFocus,
            FocusSessionLimitedPrograms = true,
            FocusSessionNamedSession    = running.Key,
        }, File_));

        var restarted = SettingsService.ReadFrom(File_)!;
        var read = NamedSessions.ForLevers(restarted, arming: null);

        Assert.Equal((running.Key, editor.Id), (read.Key, Assert.Single(read.Programs).Id));
        restarted.FocusSessionEndsAt = null;
        Assert.Equal(inUse.Key, NamedSessions.ForLevers(restarted, arming: null).Key);
    }
}

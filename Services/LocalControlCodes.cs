using FocusDesk.UI;

namespace FocusDesk.Services;

/// <summary>The pipe's technical codes, keyed by enum value and written nowhere else, and the display names beside them.</summary>
internal static class LocalControlCodes
{
    private static readonly IReadOnlyDictionary<FocusSessionKind, string> KindCodes =
        new Dictionary<FocusSessionKind, string>
        {
            [FocusSessionKind.ProgramFocus] = "program_focus",
            [FocusSessionKind.ScreenBreak]  = "screen_break",
        };

    private static readonly IReadOnlyDictionary<ProgramFocusMode, string> ModeCodes =
        new Dictionary<ProgramFocusMode, string>
        {
            [ProgramFocusMode.AllowListed]           = "allow_listed_only",
            [ProgramFocusMode.OpenMarkedAllowListed] = "open_marked_allow_listed_only",
            [ProgramFocusMode.OpenMarkedAllowAll]    = "open_marked_allow_all_others",
            [ProgramFocusMode.BlockListed]           = "block_listed_only",
        };

    private static readonly IReadOnlyDictionary<FocusSessionStage, string> StateCodes =
        new Dictionary<FocusSessionStage, string>
        {
            [FocusSessionStage.Off]     = "off",
            [FocusSessionStage.Active]  = "active",
            [FocusSessionStage.Ending]  = "ending",
            [FocusSessionStage.Confirm] = "confirm",
        };

    public static string Kind(FocusSessionKind kind) => KindCodes[kind];

    public static string Mode(ProgramFocusMode mode) => ModeCodes[mode];

    public static string State(FocusSessionStage stage) => StateCodes[stage];

    public static IReadOnlyList<string> Kinds { get; } = [.. Enum.GetValues<FocusSessionKind>().Select(Kind)];

    public static IReadOnlyList<string> Modes { get; } = [.. Enum.GetValues<ProgramFocusMode>().Select(Mode)];

    public static IReadOnlyList<string> States { get; } = [.. Enum.GetValues<FocusSessionStage>().Select(State)];

    /// <summary>The kind as the interface names it, in the interface language.</summary>
    public static string KindName(FocusSessionKind kind) => AppText.Get(kind == FocusSessionKind.ProgramFocus
        ? "FocusKindProgramFocusOption" : "FocusKindScreenBreakOption");

    /// <summary>The mode as the interface names it, in the interface language.</summary>
    public static string ModeName(ProgramFocusMode mode) => ProgramFocusText.ModeName(mode);
}

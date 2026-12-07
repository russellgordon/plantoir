namespace Plantoir.Core.Models;

/// <summary>
/// What a section window's Preview and Deploy buttons show: enabled or not,
/// their tooltip, and the help text a screen reader reads.
/// </summary>
public static class SectionButtons
{
    public const string PreviewOrdinaryHelp = "Preview this section's website";
    public const string StopPreviewHelp = "Stop previewing this section";
    public const string DeployOrdinaryHelp = "Deploy this section's website";

    public static string BuildingElsewhere(string courseCode) => $"Available in a moment — {courseCode} is being built";

    /// <summary>One button's state.</summary>
    public sealed record Look(bool Enabled, string Tip, string HelpText);

    public static string? GreyedReason(string? notReady, bool renamingAFolder) => notReady;

    public static Look Preview(bool running, bool busy, bool building, string? notReady, bool renamingAFolder, string courseCode)
    {
        if (running) return new Look(true, StopPreviewHelp, "");
        return new Look(!busy && !building && notReady is null,
            notReady ?? (building ? BuildingElsewhere(courseCode) : PreviewOrdinaryHelp), notReady ?? "");
    }

    public static Look Deploy(bool deployUnderWay, bool building, string? notReady, bool renamingAFolder, string courseCode) =>
        new(!deployUnderWay && !building && notReady is null,
            notReady ?? (building ? BuildingElsewhere(courseCode) : DeployOrdinaryHelp), notReady ?? "");
}

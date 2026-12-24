namespace Plantoir.Core.Models;

/// <summary>
/// What a section window's Preview and Deploy buttons show: enabled or not,
/// their tooltip, and the help text a screen reader reads (#473, #899 W8b-19b2).
/// One function per button; <c>SectionDetailView.RefreshChrome</c> applies them,
/// and the Section menu's Preview and Deploy… read the buttons.
/// </summary>
public static class SectionButtons
{
    public const string PreviewOrdinaryHelp = "Preview this section's website";
    public const string StopPreviewHelp = "Stop previewing this section";
    public const string DeployOrdinaryHelp = "Deploy this section's website";

    /// <summary>Why a button waits while another build of the course runs in this app.</summary>
    public static string BuildingElsewhere(string courseCode) => $"Available in a moment — {courseCode} is being built";

    /// <summary>One button's state.</summary>
    public sealed record Look(bool Enabled, string Tip, string HelpText);

    /// <summary>
    /// Why both buttons are greyed, or null: the folder's readiness first,
    /// then a long change of the course: <paramref name="heldReason"/>, the
    /// reason <c>CourseActivity.LongChangeMenuReason</c> chose by its kind (a
    /// Rename Course's, a restore's or a Rename folder's; #899 Win-37), or
    /// <c>undo.wording.renameFolderUnderWayMenuReason</c> when none is given.
    /// The mac's <c>SectionDetailView.greyedReason</c>.
    /// </summary>
    public static string? GreyedReason(string? notReady, bool renamingAFolder, string? heldReason = null)
    {
        if (notReady is not null) return notReady;
        if (renamingAFolder) return heldReason ?? SpecialNames.RenameFolderUnderWayMenuReason;
        return null;
    }

    /// <summary>
    /// The Preview button. Stopping a preview already under way is always
    /// allowed (the mac's <c>previewButtonIsEnabled</c>); otherwise it waits
    /// for the greyed reason, a build elsewhere, this section's own work, and a
    /// copy of the course this app is saving (<paramref name="copying"/>, 873-9d3,
    /// the mac's <c>isBeingCopied</c>), which adds no reason: the tip stays
    /// (Russell's ruling 7, the mac's <c>.help</c> 867). Another program's
    /// deploy (<paramref name="deployingElsewhere"/>, #1152) greys it with the
    /// reason every other place greyed by a deploy gives, said before the
    /// build that deploy also holds.
    /// </summary>
    public static Look Preview(bool running, bool busy, bool building, string? notReady, bool renamingAFolder, bool copying, string courseCode, string? heldReason = null, bool deployingElsewhere = false)
    {
        if (running) return new Look(true, StopPreviewHelp, "");
        string? greyed = GreyedReason(notReady, renamingAFolder, heldReason)
                         ?? (deployingElsewhere ? CourseActivity.AvailableOnceDeployCompleted : null);
        return new Look(!busy && !building && !copying && greyed is null,
            greyed ?? (building ? BuildingElsewhere(courseCode) : PreviewOrdinaryHelp),
            greyed ?? "");
    }

    /// <summary>
    /// Why Deploy is greyed while another program holds the course (#828):
    /// <c>shared-rules.json</c> → <c>returningToASectionMidDeploy.heldElsewhere.help</c>.
    /// </summary>
    public static string DeployIsHeldElsewhere(string courseCode) =>
        $"{courseCode} is being previewed or deployed somewhere else on this computer, "
        + "by an assistant working from another app, another copy of Plantoir, or a scheduled deploy that is running now. "
        + "Deploy will be available again once that preview is stopped or that deploy has finished.";

    /// <summary>The same when the other program holds this section and no other work is in the way: <c>heldElsewhere.helpForASection</c> (#868).</summary>
    public static string DeployIsHeldElsewhere(string courseCode, int section) =>
        $"{courseCode} Section {section} is being previewed or deployed somewhere else on this computer, "
        + "by an assistant working from another app, another copy of Plantoir, or a scheduled deploy that is running now. "
        + "Deploy will be available again once that preview is stopped or that deploy has finished.";

    /// <summary>
    /// The Deploy button: not while a deploy of the section is under way,
    /// another program holds the course so that a press would be refused
    /// (<paramref name="heldElsewhere"/>, #828), or the greyed reason holds (a
    /// rename counts as a copy being zipped, the mac's
    /// <c>deployButtonIsEnabled</c>), or while this app saves a copy of the
    /// course (<paramref name="copying"/>, 873-9d3, the mac's
    /// <c>deployIsAvailable</c> 588), which adds no reason (ruling 7), and nor
    /// does one another program saves. Nor while a folder the course deploys to
    /// cannot be used (<paramref name="deployFoldersAreUsable"/>, #986), then an
    /// account or a token (<paramref name="accountNeed"/>, #1129), said last, in
    /// the order of the mac's <c>deployHelp</c>. This app's own
    /// assistant is none of the programs the contract's sentence names, so its
    /// work keeps the sentence Preview gives.
    /// </summary>
    /// <param name="section">The section whose Deploy it is, said when only it is held.</param>
    public static Look Deploy(bool deployUnderWay, DeployHold heldElsewhere, string? notReady, bool renamingAFolder, bool copying, string courseCode, string? heldReason = null, bool deployFoldersAreUsable = true, DeployAccountNeed? accountNeed = null, int? section = null)
    {
        string? held = heldElsewhere switch
        {
            DeployHold.AnotherProgramOnThisSection when section is int number => DeployIsHeldElsewhere(courseCode, number),
            DeployHold.AnotherProgram or DeployHold.AnotherProgramOnThisSection => DeployIsHeldElsewhere(courseCode),
            DeployHold.ThisAppsAssistant => BuildingElsewhere(courseCode),
            _ => null,
        };
        string? reason = GreyedReason(notReady, renamingAFolder, heldReason)
                         ?? held
                         ?? (deployFoldersAreUsable ? accountNeed?.Title : CourseSettingsWording.DeployFolderGone);
        return new Look(!deployUnderWay && heldElsewhere == DeployHold.Nothing && !copying && reason is null,
            reason ?? DeployOrdinaryHelp,
            reason ?? "");
    }
}

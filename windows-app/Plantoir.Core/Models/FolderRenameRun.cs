namespace Plantoir.Core.Models;

/// <summary>
/// One Rename folder started from a Rename folder sheet (#899 W8b-20a2; the
/// mac's <c>FolderRenameRun</c>). Tests-first stub: halts nothing.
/// </summary>
public sealed class FolderRenameRun
{
    public static IReadOnlyList<FolderRenameRun> RunsUnderWay() => Array.Empty<FolderRenameRun>();

    public bool CancelIsEnabled => true;

    public bool WasHalted => false;

    public async Task<RenameOutcome?> Start(
        string workingFolder, string courseCode,
        Func<CourseActivity.FolderRenameClaim, CancellationToken, Task<RenameOutcome>> rename) =>
        await SpecialFolderRenamer.RenameHoldingTheCourse(workingFolder, courseCode, claim => rename(claim, CancellationToken.None));

    public bool HaltIfStillPlanning() => true;
}

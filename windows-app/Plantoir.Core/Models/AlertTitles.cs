namespace Plantoir.Core.Models;

/// <summary>
/// Titles of dialogs only Windows shows, each a whole sentence and so with its
/// full stop (ruling 211.F4). The words are the contract's
/// (<c>shared-rules.json</c>, <c>problemMessages.titlesOnWindowsAlone</c>).
/// </summary>
public static class AlertTitles
{
    public const string SectionNotDeployed = "This section can't be deployed.";
    public const string SectionNotDeployedYet = "This section can't be deployed yet.";
    public const string CourseBusy = "Course is busy.";
    public const string BackupKept = "This backup is kept.";
    public const string BackupsKept = "These backups are kept.";
    public const string NotScheduled = "That couldn't be scheduled.";
    public const string NotCancelled = "That couldn't be cancelled.";
    public const string SchoolYearNotChanged = "The school year was not changed.";
    public const string NoCopyMade = "No copy was made.";

    public static string BackedUp(string course) => $"{course} is backed up.";

    public static string CourseBusyNow(string course) => $"{course} is busy right now.";
}

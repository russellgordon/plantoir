using System.Globalization;

namespace Plantoir.Core.Assist;

/// <summary>
/// The first scheduled deploy after an update of Plantoir takes longer, because
/// the working folder gets the new version's tools first (#836). What the
/// teacher is told, afterwards and in the section's own notice only:
/// <c>shared-rules.json</c> → <c>firstScheduledDeployAfterAnUpdate</c>. The line
/// beforehand, the one while it runs and Get Ready Now are the Mac's, for good
/// (<c>onlyOnTheMac</c>, ruling 218.5).
/// </summary>
public static class LongerScheduledDeploy
{
    /// <summary>The contract's <c>wording.afterwards</c>.</summary>
    public const string Afterwards = "It took {time} longer because Plantoir had been updated.";

    /// <summary>Less than this is not worth telling anybody.</summary>
    public const double LeastSecondsWorthSaying = 10;

    /// <summary>
    /// The time in the sentence, rounded DOWN so it never says more than was
    /// measured, or null when it is too short to mention (<c>theTime.cases</c>).
    /// </summary>
    public static string? TimeWords(double seconds)
    {
        if (seconds < LeastSecondsWorthSaying) return null;
        int whole = (int)seconds;
        if (whole < 60) return whole.ToString(CultureInfo.InvariantCulture) + " seconds";
        int minutes = whole / 60;
        return minutes == 1 ? "1 minute" : minutes.ToString(CultureInfo.InvariantCulture) + " minutes";
    }

    /// <summary>The sentence a finished run's notice ends with, or null.</summary>
    public static string? AfterwardsSentence(ScheduledPublishOutcome.Result result) =>
        result is { Outcome: ScheduledPublishOutcome.Kind.Succeeded, SecondsLonger: { } seconds }
        && TimeWords(seconds) is { } time
            ? Afterwards.Replace("{time}", time, StringComparison.Ordinal)
            : null;
}

using System;
using System.Globalization;

namespace Plantoir.Core.Scripting;

/// <summary>
/// The address the "Add your GitHub token" window's link opens, with the form
/// filled in (#669: <c>contracts/shared-rules.json</c>,
/// <c>githubPages.token.link</c>). The mac's <c>GitHubTokenLink</c>.
/// </summary>
public static class GitHubTokenLink
{
    /// <summary>GitHub's page for a new token.</summary>
    public const string Base = "https://github.com/settings/personal-access-tokens/new";

    /// <summary>A token is made to last at least this many days.</summary>
    private const int FewestDays = 60;

    /// <summary>GitHub takes no more than this.</summary>
    private const int MostDays = 366;

    /// <summary>
    /// The days from today to the end date: the next 31 July at least 60 days
    /// away, never more than 366. A token made in June, July or August belongs
    /// to the school year about to start.
    /// </summary>
    public static int DaysUntilTheEndDate(DateOnly today)
    {
        int days = new DateOnly(today.Year, 7, 31).DayNumber - today.DayNumber;
        if (days < FewestDays) days = new DateOnly(today.Year + 1, 7, 31).DayNumber - today.DayNumber;
        return Math.Min(days, MostDays);
    }

    /// <summary>
    /// When the token ends, as the first step says it (ruling 304.6). One made
    /// in June ends the next June, before the last classes of that year.
    /// </summary>
    public static string EndDateInWords(DateOnly today) =>
        today.AddDays(DaysUntilTheEndDate(today)).Month == 6 ? "next June" : "after your school year";

    public static string Address(DateOnly today) =>
        Base + "?name=Class%20websites&expires_in=" + DaysUntilTheEndDate(today).ToString(CultureInfo.InvariantCulture)
        + "&administration=write&contents=write&pages=write";
}

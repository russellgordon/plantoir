using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>How the section's front page followed a change of its pages (#1175; the mac's <c>SectionIndexPointer.Following</c>).</summary>
internal abstract record FrontPageFollowing
{
    private FrontPageFollowing() { }

    /// <summary>It was written.</summary>
    internal sealed record Changed(string Path, string Before, string After) : FrontPageFollowing;

    /// <summary>It is right already, or there is nothing for it to follow.</summary>
    internal sealed record NothingToChange : FrontPageFollowing;

    /// <summary>It could not be written.</summary>
    /// <param name="IsReadOnly">The page itself has the Read-only attribute.</param>
    /// <param name="StillShows">The class its line names; null when that is the right one already and only its date is behind, or when no line names a class.</param>
    internal sealed record Refused(bool IsReadOnly, string? StillShows) : FrontPageFollowing;
}

/// <summary>
/// What a teacher reads when a change moved a section's pages and the front
/// page could not follow (#1175, rulings 222.3 and 223.5; the mac's
/// <c>FrontPageStillShows</c>): which class it still shows, why, and how to
/// put it right. The pages stay as the change left them, so this never says
/// that nothing was changed. In the contract as <c>class-planning.json</c> →
/// <c>sectionIndexPointer.whenItCannotFollow</c>.
/// </summary>
/// <param name="Change">The change that moved the pages.</param>
/// <param name="StillShows">The class the front page's own line names.</param>
/// <param name="IsReadOnly">The front page itself is read-only; otherwise the likely cause is said.</param>
/// <param name="CourseCode">The course, for Try Again.</param>
/// <param name="Section">The section, for Try Again.</param>
public sealed record FrontPageStillShows(FrontPageStillShows.After Change, string StillShows, bool IsReadOnly, string CourseCode, int Section)
{
    // ---- Types ---------------------------------------------------------------------

    /// <summary>What was done to the pages.</summary>
    /// <param name="Hidden">They were hidden, not published.</param>
    /// <param name="IsSeveral">Not one page alone, pages that links led to counted.</param>
    public readonly record struct After(bool Hidden, bool IsSeveral);

    // ---- The contract's words --------------------------------------------------------

    public const string TitleTemplate = "The section’s front page still shows “{class}”.";
    public const string OnePublishedReadOnly = "The page was published, but the front page is read-only.";
    public const string OnePublishedAnyOther = "The page was published, but the front page could not be changed.";
    public const string SeveralPublishedReadOnly = "The pages were published, but the front page is read-only.";
    public const string SeveralPublishedAnyOther = "The pages were published, but the front page could not be changed.";
    public const string OneHiddenReadOnly = "The page was hidden, but the front page is read-only.";
    public const string OneHiddenAnyOther = "The page was hidden, but the front page could not be changed.";
    public const string SeveralHiddenReadOnly = "The pages were hidden, but the front page is read-only.";
    public const string SeveralHiddenAnyOther = "The pages were hidden, but the front page could not be changed.";
    public const string ItIsReadOnly = "It is read-only.";
    public const string DoneButton = "Done";
    public const string TryAgainButton = "Try Again";

    public static string TitleFor(string shown) => TitleTemplate.Replace("{class}", shown, StringComparison.Ordinal);

    // ---- Computed properties ---------------------------------------------------------

    public string Title => TitleFor(StillShows);

    /// <summary>What was done, and why the front page did not follow.</summary>
    private string WhatWasDone => (Change.Hidden, Change.IsSeveral, IsReadOnly) switch
    {
        (false, false, true) => OnePublishedReadOnly,
        (false, false, false) => OnePublishedAnyOther,
        (false, true, true) => SeveralPublishedReadOnly,
        (false, true, false) => SeveralPublishedAnyOther,
        (true, false, true) => OneHiddenReadOnly,
        (true, false, false) => OneHiddenAnyOther,
        (true, true, true) => SeveralHiddenReadOnly,
        (true, true, false) => SeveralHiddenAnyOther,
    };

    private static FactsQuestionRow LikelyCause => new(TodaysClassOnTheFrontPage.LikelyCauseLabel, TodaysClassOnTheFrontPage.CouldNotSaveCause);

    /// <summary>The same as the standard sheet: Try Again, then Done, which Escape presses.</summary>
    public FactsQuestion AsQuestion => IsReadOnly
        ? new(Title, WhatWasDone + "\n\n" + SaveThatStopped.TheFrontPageIsReadOnlySteps, [], TryAgainButton, DoneButton)
        : new(Title, WhatWasDone, [LikelyCause], TryAgainButton, DoneButton);

    /// <summary>The same facts for an assistant, which has no Try Again.</summary>
    public string AsSentences => IsReadOnly
        ? $"{Title} {ItIsReadOnly} {SaveThatStopped.TheFrontPageIsReadOnlyStepsAskAgain}"
        : $"{Title} {LikelyCause.DrawnLabel} {LikelyCause.Value}.";

    // ---- Functions -------------------------------------------------------------------

    /// <summary>What to say for how the front page followed; null when it did, or when it shows the right class and only its date is behind.</summary>
    internal static FrontPageStillShows? For(FrontPageFollowing following, After change, string courseCode, int section) =>
        following is FrontPageFollowing.Refused { StillShows: { } shown } refused
            ? new FrontPageStillShows(change, shown, refused.IsReadOnly, courseCode, section)
            : null;

    /// <summary><paramref name="answer"/>, a blank line, then the front page: how an assistant says it.</summary>
    public static string Under(string answer, FrontPageStillShows? behind) =>
        behind is null ? answer : answer + "\n\n" + behind.AsSentences;

    // ---- From the menu's server to the window ------------------------------------------

    /// <summary>As it travels in <c>_meta</c> (<see cref="AssistToolAnswer.FrontPageStillShowsKey"/>).</summary>
    public JsonObject ToJson() => new()
    {
        ["hidden"] = Change.Hidden,
        ["isSeveral"] = Change.IsSeveral,
        ["stillShows"] = StillShows,
        ["isReadOnly"] = IsReadOnly,
        ["course"] = CourseCode,
        ["section"] = Section,
    };

    /// <summary>Back out of a <c>_meta</c> value; null when missing or not this shape.</summary>
    public static FrontPageStillShows? FromJson(JsonNode? node)
    {
        if (node is not JsonObject sent || !Read(sent["hidden"], out bool hidden) || !Read(sent["isSeveral"], out bool isSeveral)
            || !Read(sent["stillShows"], out string? shown) || !Read(sent["isReadOnly"], out bool isReadOnly)
            || !Read(sent["course"], out string? course) || !Read(sent["section"], out int section)) return null;
        return new FrontPageStillShows(new After(hidden, isSeveral), shown!, isReadOnly, course!, section);
    }

    private static bool Read<T>(JsonNode? node, out T? value)
    {
        value = default;
        return node is JsonValue held && held.TryGetValue(out value) && value is not null;
    }
}

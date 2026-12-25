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
/// page could not follow (#1175, rulings 222.3, 223.4 and 223.5; the mac's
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

    /// <summary>The changes that move a section's pages.</summary>
    public enum Act { PublishedOrHid, ReDated, RolledOver, MadeReady }

    /// <summary>What was done to the pages.</summary>
    /// <param name="Hidden">They were hidden, not published. False for the three changes of ruling 223.4.</param>
    /// <param name="IsSeveral">Not one page alone, pages that links led to counted. False for those three.</param>
    public readonly record struct After(bool Hidden, bool IsSeveral)
    {
        public Act Act { get; private init; }

        /// <summary>What the sentence names: the course's plural noun for Re-date Classes, the code as the sidebar shows it for the other two; null for a publish or a hide.</summary>
        public string? Named { get; private init; }

        public static After ReDated(ClassNoun noun) => ReDatedThe(ClassPageSchemes.Say(noun, "classes", "meetings"));

        /// <param name="shownCourse"><see cref="ReferenceCourse.ShownCode"/>.</param>
        public static After RolledOver(string shownCourse) => new() { Act = Act.RolledOver, Named = shownCourse };

        /// <param name="shownCourse"><see cref="ReferenceCourse.ShownCode"/>.</param>
        public static After MadeReady(string shownCourse) => new() { Act = Act.MadeReady, Named = shownCourse };

        private static After ReDatedThe(string nouns) => new() { Act = Act.ReDated, Named = nouns };

        /// <summary>As <see cref="FrontPageStillShows.FromJson"/> reads one; null when the act is not known or names nothing it should, never taken for a publish.</summary>
        internal static After? From(string act, string? named, bool hidden, bool isSeveral) => (act, named) switch
        {
            (nameof(FrontPageStillShows.Act.PublishedOrHid), _) => new After(hidden, isSeveral),
            (nameof(FrontPageStillShows.Act.ReDated), { } nouns) => ReDatedThe(nouns),
            (nameof(FrontPageStillShows.Act.RolledOver), { } shown) => RolledOver(shown),
            (nameof(FrontPageStillShows.Act.MadeReady), { } shown) => MadeReady(shown),
            _ => null,
        };
    }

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
    public const string ReDatedReadOnly = "The {nouns} were re-dated, but the front page is read-only.";
    public const string ReDatedAnyOther = "The {nouns} were re-dated, but the front page could not be changed.";
    public const string RolledOverReadOnly = "{course} Section {section} was rolled over, but the front page is read-only.";
    public const string RolledOverAnyOther = "{course} Section {section} was rolled over, but the front page could not be changed.";
    public const string MadeReadyReadOnly = "{course} Section {section} is ready for the start of the year, but the front page is read-only.";
    public const string MadeReadyAnyOther = "{course} Section {section} is ready for the start of the year, but the front page could not be changed.";
    public const string ItIsReadOnly = ""It is read-only.";
    public const string DoneButton = "Done";
    public const string TryAgainButton = "Try Again";

    public static string TitleFor(string shown) => TitleTemplate.Replace("{class}", shown, StringComparison.Ordinal);

    // ---- Computed properties ---------------------------------------------------------

    public string Title => TitleFor(StillShows);

    /// <summary>What was done, and why the front page did not follow.</summary>
    private string WhatWasDone => Change.Act switch
    {
        Act.ReDated => (IsReadOnly ? ReDatedReadOnly : ReDatedAnyOther).Replace("{nouns}", Change.Named, StringComparison.Ordinal),
        Act.RolledOver => NamingTheSection(IsReadOnly ? RolledOverReadOnly : RolledOverAnyOther),
        Act.MadeReady => NamingTheSection(IsReadOnly ? MadeReadyReadOnly : MadeReadyAnyOther),
        _ => PublishedOrHidden,
    };

    private string NamingTheSection(string template) => template
        .Replace("{section}", Section.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
        .Replace("{course}", Change.Named, StringComparison.Ordinal);

    private string PublishedOrHidden => (Change.Hidden, Change.IsSeveral, IsReadOnly) switch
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
        ["act"] = Change.Act.ToString(),
        ["named"] = Change.Named,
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
        if (node is not JsonObject sent || !Read(sent["act"], out string? act) || !Read(sent["hidden"], out bool hidden) || !Read(sent["isSeveral"], out bool isSeveral)
            || !Read(sent["stillShows"], out string? shown) || !Read(sent["isReadOnly"], out bool isReadOnly)
            || !Read(sent["course"], out string? course) || !Read(sent["section"], out int section)) return null;
        _ = Read(sent["named"], out string? named);   // null for a publish or a hide
        return After.From(act!, named, hidden, isSeveral) is { } change
            ? new FrontPageStillShows(change, shown!, isReadOnly, course!, section) : null;
    }

    private static bool Read<T>(JsonNode? node, out T? value)
    {
        value = default;
        return node is JsonValue held && held.TryGetValue(out value) && value is not null;
    }
}

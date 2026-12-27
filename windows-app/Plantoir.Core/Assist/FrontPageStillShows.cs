using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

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
/// What became of a front page that was tried by itself (#1175, ruling 227.3).
/// The default is one that was not tried, or needed nothing: it was put right
/// by hand meanwhile, so the ordinary answer is the answer.
/// </summary>
/// <param name="StillBehind">What is still so; null once it is right.</param>
/// <param name="NowShows">The class it shows now, where it showed another before; null when it was not changed, or only its date was.</param>
/// <param name="Written">The page was written.</param>
public readonly record struct FrontPageTry(FrontPageStillShows? StillBehind, string? NowShows, bool Written)
{
    /// <summary>What an assistant says of it, in place of "already"; null when there is nothing to say.</summary>
    public string? AsSentences => StillBehind?.AsSentences ?? (NowShows is { } shown ? FrontPageStillShows.NowShows(shown) : null);
}

/// <summary>
/// Whether a section's front page followed the classes hidden at Deploy (#1068,
/// ruling 227.2). As it is by default it did, and the deploy may go on.
/// </summary>
/// <param name="Behind">What to say, with Try Again and Cancel; null when there is nothing to say.</param>
/// <param name="CannotTell">It could not be read before the hide nor after it, so which class it shows is not known: nothing is deployed.</param>
public readonly record struct FrontPageAtDeploy(FrontPageStillShows? Behind, bool CannotTell = false)
{
    /// <summary>The deploy may go on as it is.</summary>
    public bool HasFollowed => Behind is null && !CannotTell;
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
    public readonly record struct After
    {
        public Act Act { get; private init; }

        /// <summary>They were hidden, not published. False for the three changes of ruling 223.4.</summary>
        public bool Hidden { get; private init; }

        /// <summary>Not one page alone, pages that links led to counted. False for those three.</summary>
        public bool IsSeveral { get; private init; }

        /// <summary>
        /// What the sentence names: the one page published (ruling 227.1), the
        /// course's plural noun for Re-date Classes, the code as the sidebar
        /// shows it for the other two; null for several pages, and for one
        /// hidden, which the title names already.
        /// </summary>
        public string? Named { get; private init; }

        /// <param name="pages">Every page whose place on the site changed, by title.</param>
        public static After PublishedOrHid(bool hidden, IReadOnlyCollection<string> pages) =>
            new() { Hidden = hidden, IsSeveral = pages.Count != 1, Named = !hidden && pages.Count == 1 ? pages.First() : null };

        /// <param name="pages">How many, pages that links led to counted.</param>
        public static After Hid(int pages) => new() { Hidden = true, IsSeveral = pages != 1 };

        public static After ReDated(ClassNoun noun) => ReDatedThe(ClassPageSchemes.Say(noun, "classes", "meetings"));

        /// <param name="shownCourse"><see cref="ReferenceCourse.ShownCode"/>.</param>
        public static After RolledOver(string shownCourse) => new() { Act = Act.RolledOver, Named = shownCourse };

        /// <param name="shownCourse"><see cref="ReferenceCourse.ShownCode"/>.</param>
        public static After MadeReady(string shownCourse) => new() { Act = Act.MadeReady, Named = shownCourse };

        private static After ReDatedThe(string nouns) => new() { Act = Act.ReDated, Named = nouns };

        /// <summary>As <see cref="FrontPageStillShows.FromJson"/> reads one; null when the act is not known or names nothing it should, never taken for a publish.</summary>
        internal static After? From(string act, string? named, bool hidden, bool isSeveral) => (act, named) switch
        {
            (nameof(FrontPageStillShows.Act.PublishedOrHid), _) when hidden || isSeveral => new After { Hidden = hidden, IsSeveral = isSeveral },
            (nameof(FrontPageStillShows.Act.PublishedOrHid), { } page) => PublishedOrHid(hidden: false, [page]),
            (nameof(FrontPageStillShows.Act.ReDated), { } nouns) => ReDatedThe(nouns),
            (nameof(FrontPageStillShows.Act.RolledOver), { } shown) => RolledOver(shown),
            (nameof(FrontPageStillShows.Act.MadeReady), { } shown) => MadeReady(shown),
            _ => null,
        };
    }

    // ---- The contract's words --------------------------------------------------------

    public const string TitleTemplate = "The section’s front page still shows “{class}”.";
    public const string OnePublishedReadOnly = "“{page}” was published, but the front page is read-only.";
    public const string OnePublishedAnyOther = "“{page}” was published, but the front page could not be changed.";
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
    public const string ItIsReadOnly = "It is read-only.";
    public const string NowShowsTemplate = "The section’s front page now shows “{class}”.";
    public const string WouldShowTemplate = "The section’s front page would show “{class}” instead of “{shown}”.";
    public const string DoneButton = "Done";
    public const string TryAgainButton = "Try Again";
    /// <summary>At Deploy, which waits for it, in place of Done (<c>atDeploy.cancelButton</c>, ruling 227.2).</summary>
    public const string CancelButton = "Cancel";

    public static string TitleFor(string shown) => TitleTemplate.Replace("{class}", shown, StringComparison.Ordinal);

    /// <summary>The whole answer once a front page left behind has followed (ruling 227.3).</summary>
    /// <param name="shown">The class it shows now.</param>
    public static string NowShows(string shown) => NowShowsTemplate.Replace("{class}", shown, StringComparison.Ordinal);

    /// <summary>The whole plan when only the front page is left to change (ruling 227.4).</summary>
    /// <param name="newest">The class the rule would put there.</param>
    /// <param name="shown">The class there now.</param>
    public static string WouldShow(string newest, string shown) => WouldShowTemplate
        .Replace("{shown}", shown, StringComparison.Ordinal).Replace("{class}", newest, StringComparison.Ordinal);

    // ---- Stored properties -----------------------------------------------------------

    /// <summary>
    /// Every page was as asked already, so the front page was all there was to
    /// change: the answer this comes over says "already", which gives way to
    /// the class shown once Try Again has worked (ruling 227.3).
    /// </summary>
    public bool IsAskedAgain { get; init; }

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

    private string NamingThePage(string template) => template.Replace("{page}", Change.Named, StringComparison.Ordinal);

    private string PublishedOrHidden => (Change.Hidden, Change.IsSeveral, IsReadOnly) switch
    {
        (false, false, true) => NamingThePage(OnePublishedReadOnly),
        (false, false, false) => NamingThePage(OnePublishedAnyOther),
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

    /// <summary>The same before a deploy: Try Again, then Cancel, which Escape presses; never one that deploys anyway.</summary>
    public FactsQuestion AsQuestionAtDeploy => AsQuestion with { Cancel = CancelButton };

    /// <summary>The same facts for an assistant, which has no Try Again.</summary>
    public string AsSentences => IsReadOnly
        ? $"{Title} {ItIsReadOnly} {SaveThatStopped.TheFrontPageIsReadOnlyStepsAskAgain}"
        : $"{Title} {LikelyCause.DrawnLabel} {LikelyCause.Value}.";

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The activity record's line, ruling 222.3's own sentence: written each time this is said, by a window or to an assistant.</summary>
    public void NoteThatItIsSaid() =>
        ActivityTrail.Note(ActivityTrail.Event.FrontPageStillShowsAnotherClass, $"the section’s front page still shows “{StillShows}”", CourseCode, Section);

    /// <summary>What to say for how the front page followed; null when it did, or when it shows the right class and only its date is behind.</summary>
    internal static FrontPageStillShows? For(FrontPageFollowing following, After change, string courseCode, int section) =>
        following is FrontPageFollowing.Refused { StillShows: { } shown } refused
            ? new FrontPageStillShows(change, shown, refused.IsReadOnly, courseCode, section)
            : null;

    /// <summary>What the window says once Try Again has put it right: the change's own <paramref name="answer"/>, or the class shown now where nothing else was changed.</summary>
    public string AnswerAfter(FrontPageTry tried, string answer) =>
        IsAskedAgain && tried.NowShows is { } shown ? NowShows(shown) : answer;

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
        ["isAskedAgain"] = IsAskedAgain,
    };

    /// <summary>Back out of a <c>_meta</c> value; null when missing or not this shape.</summary>
    public static FrontPageStillShows? FromJson(JsonNode? node)
    {
        if (node is not JsonObject sent || !Read(sent["act"], out string? act) || !Read(sent["hidden"], out bool hidden) || !Read(sent["isSeveral"], out bool isSeveral)
            || !Read(sent["stillShows"], out string? shown) || !Read(sent["isReadOnly"], out bool isReadOnly)
            || !Read(sent["course"], out string? course) || !Read(sent["section"], out int section)) return null;
        _ = Read(sent["named"], out string? named);   // null for a publish or a hide
        _ = Read(sent["isAskedAgain"], out bool isAskedAgain);
        return After.From(act!, named, hidden, isSeveral) is { } change
            ? new FrontPageStillShows(change, shown!, isReadOnly, course!, section) { IsAskedAgain = isAskedAgain } : null;
    }

    private static bool Read<T>(JsonNode? node, out T? value)
    {
        value = default;
        return node is JsonValue held && held.TryGetValue(out value) && value is not null;
    }
}

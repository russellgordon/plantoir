using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// A front page that could not follow a change of its section's pages (#1175,
/// <c>class-planning.json</c> → <c>sectionIndexPointer.whenItCannotFollow</c>):
/// told apart from one with nothing to change, and tried again by itself.
/// </summary>
public sealed partial class AssistWorkspace
{
    // ---- Stored properties -------------------------------------------------------------

    /// <summary>
    /// The sections whose front page was REFUSED after a change of the pages in
    /// this conversation, and the class each still showed. Showing a class
    /// other than the newest is ordinary by itself ("Show on Front Page" at
    /// Preview puts today's there while later ones are published), so a
    /// caller that asks again mends only one of these.
    /// </summary>
    private readonly ConcurrentDictionary<string, RefusedFrontPage> _refusedFrontPages = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="Shown">The class it still showed.</param>
    /// <param name="IsWrittenDown">Also in the course (<see cref="FrontPageLeftBehind"/>): gone from there, it is forgotten here too, since the app may have changed the front page, or undone the change, meanwhile.</param>
    private readonly record struct RefusedFrontPage(string Shown, bool IsWrittenDown);

    /// <summary>
    /// A sheet of the app's own, with a Done: what it is refused is remembered
    /// in the course at Done, not as it is said (ruling 230.1). The menu's
    /// sheets have one too (<see cref="SpeaksFromTheMenu"/>); an assistant has none.
    /// </summary>
    public bool AnswersASheet { get; init; }

    // ---- Functions: what it shows ------------------------------------------------------

    /// <summary>
    /// The class the front page still shows because it was refused earlier in
    /// this conversation; null when it was not, when it has been put right, or
    /// when it shows another class since, which somebody chose. A window's
    /// commands are one conversation too: its menu has one server.
    /// </summary>
    public string? ClassLeftOnTheFrontPage(string courseCode, int sectionNumber)
    {
        var course = Course(courseCode);
        return ChangeLeftToTheFrontPage(course, Section(course, sectionNumber))?.FromClass;
    }

    /// <summary>
    /// The whole plan when only the front page is left to change (ruling
    /// 227.4): which class the rule would put there now, instead of which. Null
    /// where <see cref="ClassLeftOnTheFrontPage"/> is. Whether the page can be
    /// written is not asked: the change finds that out.
    /// </summary>
    public string? PlanForTheFrontPageOnly(string courseCode, int sectionNumber)
    {
        var course = Course(courseCode);
        return ChangeLeftToTheFrontPage(course, Section(course, sectionNumber)) is { FromClass: { } shown } index
            ? FrontPageStillShows.WouldShow(index.ToClass, shown) : null;
    }

    private IndexChange? ChangeLeftToTheFrontPage(Course course, int section) =>
        _refusedFrontPages.TryGetValue(FrontPageKey(course.Code, section), out RefusedFrontPage left)
        && (!left.IsWrittenDown || FrontPageLeftBehind.IsRemembered(course.DirectoryPath, section))
        && IndexChangeFor(course, section, [], []) is { } index
        && ClassShownInstead(index) is { } shown
        && string.Equals(shown, left.Shown, StringComparison.OrdinalIgnoreCase) ? index : null;

    private static string FrontPageKey(string courseCode, int section) => $"{courseCode} Section {section}";

    /// <summary>The front page as it is before the classes unticked at Deploy are hidden, for <see cref="FrontPageAfterTheHideAtDeploy"/>. Null when there is none, or it cannot be read.</summary>
    public string? FrontPageBeforeTheHideAtDeploy(string courseCode, int sectionNumber)
    {
        try
        {
            var course = Course(courseCode);
            return LookAtTheFrontPage(course, Section(course, sectionNumber)).Text;
        }
        catch (Exception error) when (error is AssistRefusal or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Whether the front page has followed the classes hidden at Deploy
    /// (rulings 227.2 and 228.2): it is tried once more, as after any hide, and
    /// no Undo step is made. One that another program holds so that it cannot
    /// be read has not followed: it shows what it showed before.
    /// </summary>
    /// <param name="pagesHidden">How many pages that hide was of, pages that links led to counted.</param>
    /// <param name="before">What <see cref="FrontPageBeforeTheHideAtDeploy"/> gave.</param>
    public FrontPageAtDeploy FrontPageAfterTheHideAtDeploy(string courseCode, int sectionNumber, int pagesHidden, string? before)
    {
        try
        {
            var course = Course(courseCode);
            int section = Section(course, sectionNumber);
            FrontPageAsRead page = LookAtTheFrontPage(course, section);
            string? text = page.CouldNotBeRead ? before : page.Text;
            // None there, or not UTF-8 (#1187): there is nothing to follow.
            if (text is null) return new FrontPageAtDeploy(null, CannotTell: page.CouldNotBeRead);
            if (IndexChangeFor(course, section, [], [], text) is not { } index || ClassShownInstead(index) is not { } shown) return default;
            var change = FrontPageStillShows.After.Hid(pagesHidden);
            return new FrontPageAtDeploy(page.CouldNotBeRead
                ? new FrontPageStillShows(change, shown, IsReadOnly: false, course.Code, section)
                : FrontPageStillShows.For(FollowTheNewestClass(index, course, section), change, course.Code, section));
        }
        catch (Exception error) when (error is AssistRefusal or IOException or UnauthorizedAccessException)
        {
            return new FrontPageAtDeploy(null, CannotTell: true);
        }
    }

    /// <param name="Text">Null when there is none, when it is not UTF-8, or when it could not be read.</param>
    /// <param name="CouldNotBeRead">It is there, and another program or the system does not let it be read now.</param>
    private readonly record struct FrontPageAsRead(string? Text, bool CouldNotBeRead);

    private FrontPageAsRead LookAtTheFrontPage(Course course, int section)
    {
        try { return new FrontPageAsRead(ReadTheFrontPage(SectionIndex.PathFor(course, section)), CouldNotBeRead: false); }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return default; }
        catch (Exception error) when (CouldNotBeReadNow(error)) { return new FrontPageAsRead(null, CouldNotBeRead: true); }
    }

    private static bool CouldNotBeReadNow(Exception error) =>
        error is UnauthorizedAccessException or IOException and not (FileNotFoundException or DirectoryNotFoundException);

    private static string? ClassShownInstead(IndexChange? index) =>
        index is { FromClass: { } shown } && !string.Equals(shown, index.ToClass, StringComparison.OrdinalIgnoreCase) ? shown : null;

    /// <summary>
    /// After a step that keeps the front page true: what to say when it is
    /// still behind, null when it followed, and the class it shows. A page
    /// behind is tried once more, for the cause: the step's own try tells
    /// nobody (<c>recompute</c> never fails an action). Called while the change
    /// is still being recorded, so a page let go meanwhile is one of its files.
    /// Never throws for a file: the pages are in.
    /// </summary>
    /// <param name="change">What was done to the pages; null when none was moved, and nothing is then said or tried.</param>
    private (FrontPageStillShows? Behind, string? Shows) TheFrontPageAfterTheStep(FrontPageStillShows.After? change, Course course, int section)
    {
        try
        {
            IndexChange? index = IndexChangeFor(course, section, [], []);
            if (change is not { } moved) return (null, index?.FromClass);
            if (index is null || ClassShownInstead(index) is null)
            {
                // No index: there is no published class, or the page cannot be read now, so what the course remembers stands.
                if (index is null) _refusedFrontPages.TryRemove(FrontPageKey(course.Code, section), out _);
                else Remember(null, course, section);
                return (null, index?.FromClass);
            }
            FrontPageFollowing following = FollowTheNewestClass(index, course, section);
            FrontPageStillShows? behind = FrontPageStillShows.For(following, moved, course.Code, section);
            Remember(behind, course, section);
            if (behind is not null) _undo?.LeavesTheFrontPageBehind(new FrontPageLeftByAChange(course.Code, section, index.ToClass));
            return (behind, following is FrontPageFollowing.Changed ? index.ToClass : index.FromClass);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (null, null);
        }
    }

    /// <summary>
    /// Roll Over goes through the re-date's own path: which of the two the
    /// front page did not follow (the mac's <c>reDateForTheFrontPage</c>).
    /// </summary>
    public static FrontPageStillShows.After AReDateOf(Course course, bool isARollover) =>
        isARollover ? FrontPageStillShows.After.RolledOver(ReferenceCourse.ShownCode(course))
                    : FrontPageStillShows.After.ReDated(course.Configuration.ClassNoun);

    private void Remember(FrontPageStillShows? behind, Course course, int section)
    {
        string key = FrontPageKey(course.Code, section);
        if (behind is null)
        {
            _refusedFrontPages.TryRemove(key, out _);
            FrontPageLeftBehind.Forget(course.DirectoryPath, section);
            return;
        }
        // An assistant has no Done, so its refusal is remembered in the course as it is said (ruling 230.1).
        bool isWrittenDown = !SpeaksFromTheMenu && !AnswersASheet
                             && FrontPageLeftBehind.Remember(course.DirectoryPath, section, behind.StillShows);
        _refusedFrontPages[key] = new RefusedFrontPage(behind.StillShows, isWrittenDown);
    }

    // ---- Functions: left behind, and changed later ---------------------------------------

    /// <summary>
    /// The section is about to be previewed or deployed, because somebody asked
    /// (<c>whenItCannotFollow.afterDone</c>, rulings 227.5, 230.1 and 230.2): a
    /// front page left refused is changed now, as Try Again changes it, with no
    /// Undo step of its own and nothing said; the trail alone tells of it.
    /// Only while it still shows the class it was refused with: another one is
    /// the teacher's own choice. Refused again, or not to be read now, it is
    /// tried the time after. Never throws: the preview or the deploy goes on,
    /// whatever became of the front page.
    /// </summary>
    /// <returns>Whether the front page was written.</returns>
    public bool ChangeTheFrontPageLeftBehind(string courseCode, int sectionNumber)
    {
        try
        {
            var course = Course(courseCode);
            if (ReferenceCourse.IsKeptForReference(course)) return false;   // never written
            int section = Section(course, sectionNumber);
            if (FrontPageLeftBehind.RefusedWith(course.DirectoryPath, section) is not { } refusedWith) return false;
            FrontPageAsRead page = LookAtTheFrontPage(course, section);
            if (page.Text is not { } text || IndexChangeFor(course, section, [], [], text) is not { } index) return false;
            if (ClassShownInstead(index) is not { } shown || !string.Equals(shown, refusedWith, StringComparison.OrdinalIgnoreCase))
            {
                Remember(null, course, section);   // right by now, or the teacher's own choice
                return false;
            }
            if (FollowTheNewestClass(index, course, section) is not FrontPageFollowing.Changed written) return false;
            _undo?.AddToTheNewestChange(written.Path, written.Before, written.After, FrontPageKey(course.Code, section));
            Remember(null, course, section);
            ActivityTrail.Note(ActivityTrail.Event.ChangedAFrontPageLeftBehind,
                               $"changed a front page left behind — {index.ToClass} in place of {shown}", course.Code, section);
            return true;
        }
        catch { return false; }   // nothing here may stop the preview or the deploy it comes before
    }

    /// <summary>
    /// An assistant's "undo that" took back the change a front page was refused
    /// after: that is forgotten. Where the window has changed the front page
    /// since, which this conversation's list does not know, it goes back with
    /// its pages, as Edit ▸ Undo puts it back by its rule.
    /// </summary>
    public void TheFrontPageAfterAnUndo(UndoResult result)
    {
        if (result.FrontPageLeft is not { } left) return;
        try
        {
            var course = Course(left.CourseCode);
            Remember(null, course, left.Section);
            if (IndexChangeFor(course, left.Section, [], []) is { } index && ClassShownInstead(index) is { } shown
                && string.Equals(shown, left.WouldShow, StringComparison.OrdinalIgnoreCase))
                FollowTheNewestClass(index, course, left.Section);
        }
        catch (Exception error) when (error is AssistRefusal or IOException or UnauthorizedAccessException) { }
    }

    // ---- Functions: put right by the window --------------------------------------------

    /// <summary>
    /// The key in a tools/call request's <c>_meta</c> that names the front
    /// pages the window has put right itself: Try Again writes from the app, so
    /// the menu's server would go on remembering the refusal. And each one Get
    /// Ready's sheet was refused, which the app writes too: one window's
    /// commands are one conversation.
    /// </summary>
    public const string FrontPagesPutRightMetaKey = "plantoirFrontPagesPutRight";

    /// <summary>One front page, as <see cref="FrontPagesPutRightMetaKey"/> lists it.</summary>
    public static JsonNode FrontPagePutRight(string courseCode, int section) => new JsonObject { ["course"] = courseCode, ["section"] = section };

    /// <summary>One front page that was refused, with the class it still shows: outside the menu's server, or left so at Done.</summary>
    /// <param name="isWrittenDown">Done was pressed, so the course remembers it (<see cref="FrontPageLeftBehind"/>), and decides from then on whether it is still so.</param>
    public static JsonNode FrontPageRefused(string courseCode, int section, string stillShows, bool isWrittenDown = false) =>
        new JsonObject { ["course"] = courseCode, ["section"] = section, ["stillShows"] = stillShows, ["isWrittenDown"] = isWrittenDown };

    /// <summary>In the menu's server: forgets the refusal of each front page listed, or remembers it where a class is named. Anything not this shape is passed over.</summary>
    public void HearOfFrontPagesPutRight(JsonNode? listed)
    {
        if (listed is not JsonArray pages) return;
        foreach (JsonNode? page in pages)
        {
            if (page is JsonObject one && one["course"] is JsonValue course && course.TryGetValue(out string? code)
                && one["section"] is JsonValue number && number.TryGetValue(out int section))
            {
                if (one["stillShows"] is JsonValue named && named.TryGetValue(out string? shown))
                {
                    bool isWrittenDown = one["isWrittenDown"] is JsonValue left && left.TryGetValue(out bool isLeft) && isLeft;
                    _refusedFrontPages[FrontPageKey(code, section)] = new RefusedFrontPage(shown, isWrittenDown);
                }
                else _refusedFrontPages.TryRemove(FrontPageKey(code, section), out _);
            }
        }
    }

    private FrontPageFollowing FollowTheNewestClass(IndexChange index, Course course, int section) =>
        ApplyIndexChange(index, SiblingTimeAndOffset(course, section, ClassPages(course, section)));

    /// <summary>The front page's text: as the step being planned will leave it, else the disk's, a page held for a moment asked for again. Null when it is not UTF-8: it is never written back (#1187).</summary>
    private string? ReadTheFrontPage(string path)
    {
        if (PlanningThrough is { } step) return step.ReadTextIfUtf8(path);
        HeldFiles.FileBytes read = HeldFiles.ReadBytes(path);
        if (read.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow) throw HeldFiles.Refusal(path, read);
        return PageToRewrite.TextOf(read.Data ?? throw new FileNotFoundException(null, path));
    }

    /// <summary>Told by the system's error and the file as it now is, as <see cref="SaveThatStopped"/> tells it.</summary>
    private static bool IsStoppedByBeingReadOnly(Exception error, string path) =>
        error is UnauthorizedAccessException
        && UndoSwap.IsRefusedForBeingReadOnly(new UndoRefusal(UndoRefusalKind.CouldNotWrite, path), path);

    // ---- Functions: the front page only --------------------------------------------------

    /// <summary>
    /// Try Again on a front page left behind (the mac's
    /// <c>tryTheFrontPageAgain</c>): the class is decided again, nothing but
    /// the front page is written, and no Undo step is made. Undo of the change
    /// it follows puts it back, as that step says
    /// (<see cref="UndoActionStep.KeepsTheFrontPageTrue"/>).
    /// </summary>
    public FrontPageTry TryTheFrontPageAgain(FrontPageStillShows behind)
    {
        try
        {
            var course = Course(behind.CourseCode);
            int section = Section(course, behind.Section);
            FrontPageAsRead page = LookAtTheFrontPage(course, section);
            // Not to be read is not put right: the same message, with the cause it has now.
            if (page.CouldNotBeRead) return new FrontPageTry(behind with { IsReadOnly = false }, null, Written: false);
            return StillAskedAgain(ChangeTheFrontPageOnly(behind.Change, course, section, page.Text), behind.IsAskedAgain);
        }
        catch (Exception error) when (error is AssistRefusal or IOException or UnauthorizedAccessException)
        {
            return new FrontPageTry(behind, null, Written: false);
        }
    }

    /// <summary>
    /// Asked again when every page is already as asked, and the
    /// front page was refused earlier in this conversation: the course is
    /// backed up first, as before any change. Any other front page is left
    /// alone, whatever class it shows.
    /// </summary>
    public FrontPageTry TryTheFrontPageWhenAskedAgain(string courseCode, int sectionNumber, FrontPageStillShows.After change)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);
        if (ClassLeftOnTheFrontPage(course.Code, section) is null) return default;
        BackUpBeforeTheFrontPage(course, section);
        return StillAskedAgain(ChangeTheFrontPageOnly(change, course, section), isAskedAgain: true);
    }

    /// <summary>Refused as often as it may be, the message goes on knowing whether "already" is the answer under it.</summary>
    private static FrontPageTry StillAskedAgain(FrontPageTry tried, bool isAskedAgain) =>
        tried.StillBehind is { } behind ? tried with { StillBehind = behind with { IsAskedAgain = isAskedAgain } } : tried;

    private void BackUpBeforeTheFrontPage(Course course, int section)
    {
        try { BackUpOnceForThisConversation(course, section); }
        catch (Exception error)
        {
            throw RefusalForACopyThatStopped(course, BackupStopped.NotDone.NothingChanged, error);
        }
    }

    /// <summary>
    /// A front page left behind earlier in this conversation, once a rollover
    /// with the dates already right has made its step: what became of it. Never
    /// throws for a file, since the record and the website are in.
    /// </summary>
    private FrontPageTry TheFrontPageAfterARolloverOfTheRest(Course course, int section)
    {
        try { return ChangeTheFrontPageOnly(AReDateOf(course, isARollover: true), course, section); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return default; }
    }

    private FrontPageTry ChangeTheFrontPageOnly(FrontPageStillShows.After change, Course course, int section, string? frontPage = null)
    {
        if (IndexChangeFor(course, section, [], [], frontPage) is not { } index) return default;
        FrontPageFollowing following = FollowTheNewestClass(index, course, section);
        string? nowShows = null;
        if (following is FrontPageFollowing.Changed written)
        {
            NoteAChangeWithNoUndoEntry();
            _undo?.AddToTheNewestChange(written.Path, written.Before, written.After, $"{course.Code} Section {section}");
            // Put right by hand meanwhile, only its date was behind: the class is not what changed.
            if (ClassShownInstead(index) is not null) nowShows = index.ToClass;
        }
        FrontPageStillShows? behind = FrontPageStillShows.For(following, change, course.Code, section);
        Remember(behind, course, section);
        return new FrontPageTry(behind, nowShows, Written: following is FrontPageFollowing.Changed);
    }

    /// <summary>
    /// The preview of a section whose front page alone was written, built as a
    /// publish builds it for a caller with no window. Null when it was built,
    /// else the sentence a publish adds.
    /// </summary>
    public async Task<string?> BuildThePreviewAfterTheFrontPage(string courseCode, int sectionNumber, IProgress<string>? progress,
                                                                CancellationToken cancellation)
    {
        var course = Course(courseCode);
        int section = Section(course, sectionNumber);
        TurnOfTheCall?.TheEntryIsClosed();   // as in Apply (#1096)
        var (claim, note) = ClaimTheRebuildAfterAWrite(course, section);
        using var claimHeld = claim;
        if (claim is null) return note;
        progress?.Report($"Building a preview of Section {section} of {course.Code}…");
        var build = await RunAPreviewBuild(course, section, progress, cancellation);
        if (build.NeededAnAnswer)
            return AssistWording.PreviewBuildNeedsAnAnswer(course.Code, section.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return build.Succeeded ? null : PreviewDidNotBuildHere(course, section, build);
    }
}

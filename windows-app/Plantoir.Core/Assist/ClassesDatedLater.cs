using System.Text;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Assist;

/// <summary>
/// Class pages students can see that are dated after the NEXT class day
/// (#475, the mac's <c>ClassesDatedLater</c>): a lesson put up early by
/// mistake, caught at Deploy before it goes out.
/// </summary>
/// <remarks>
/// <para><b>The rule is the contract's</b>, <c>class-planning.json</c> →
/// <c>futureDatedClasses</c>, and <c>FutureDatedClassesContractTests</c> runs
/// its cases on real files through this reader. In short: a class page is a
/// page in the section's class folders (<see cref="ClassFolderRule"/>, folder
/// MEMBERSHIP, so a club's "Week 5" counts), never an <c>index.md</c>; the
/// next class day is the earliest date strictly after today among them,
/// hidden ones included — so tomorrow's class, published the evening before
/// on purpose, is never asked about, and a hidden 9th does not shelter a
/// published 14th; flagged is a class students can see (as the BUILT site
/// reads it, an unreadable flag counting as visible) dated after that day,
/// unless the teacher kept it at that same date (<see cref="LaterClassesKept"/>).</para>
///
/// <para><b>The date is the day as WRITTEN</b> — the first ten characters of
/// <c>created</c>, never converted to this computer's zone, and never
/// <c>AssistWorkspace.DateOf</c>, which parses a moment: the class on
/// <c>2026-10-09T00:30+1300</c> is the 9th's class wherever the computer is.</para>
///
/// <para><b>Today is the caller's</b>, decided once when the question is put:
/// an answer given after midnight acts on the list asked about. Nothing here
/// reads a clock, so the contract's cases and the scenarios pin it.</para>
/// </remarks>
public static class ClassesDatedLater
{
    /// <summary>One class page, as the rule sees it.</summary>
    /// <param name="Place">Its place in the course folder, without <c>.md</c>, precomposed: <c>section1/All Classes/Unit 2, Day 5</c>.</param>
    /// <param name="Title">Its file name without <c>.md</c>.</param>
    /// <param name="Date">The day its <c>created</c> names, as written; null when it has none.</param>
    /// <param name="Visible">Whether students meet it on the built site.</param>
    public sealed record Page(string Place, string Title, DateOnly? Date, bool Visible);

    /// <summary>How the hide of the classes unticked at Deploy ended.</summary>
    /// <param name="Answer">The last answer, null when there was none.</param>
    /// <param name="Cancelled">The teacher chose not to go on: nothing is deployed.</param>
    public sealed record HideAtDeploy(AssistToolAnswer? Answer, bool Cancelled)
    {
        /// <summary>The hide that was left part way and that Finish made whole; null for any other.</summary>
        public ChangeLeftPartWay? Finished { get; init; }

        /// <summary>The number of the hide's step on the Undo list; null when it made none.</summary>
        public long? Step => Finished?.Left.Seq ?? Answer?.StepMade;

        /// <summary>How many pages were hidden, pages that links led to counted.</summary>
        public int PagesHidden => Finished?.Left.PagesChanged.Count ?? Answer?.PagesMoved ?? 0;

        /// <summary>Whether the hide did its work.</summary>
        public bool WasDone => Finished is not null || TheHideWasDone(Answer);

        /// <summary>What it said of a class it left visible.</summary>
        public string Said => Answer?.Summary ?? SectionVerbs.CouldNotBeDone;
    }

    /// <summary>The earliest class date strictly after <paramref name="today"/>, hidden pages included; null when none is.</summary>
    public static DateOnly? NextClassDay(DateOnly today, IEnumerable<Page> classPages)
    {
        DateOnly? earliest = null;
        foreach (var page in classPages)
        {
            if (page.Date is not { } date || date <= today) continue;
            if (earliest is { } soFar && soFar <= date) continue;
            earliest = date;
        }
        return earliest;
    }

    /// <summary>
    /// The rule: the class pages students can see dated after the next class
    /// day, less any kept at that same date — by date, then title.
    /// </summary>
    public static IReadOnlyList<Page> Flagged(IReadOnlyList<Page> classPages, DateOnly today,
                                              IReadOnlyList<LaterClassesKept.Row> kept)
    {
        if (NextClassDay(today, classPages) is not { } next) return Array.Empty<Page>();
        return classPages
            .Where(page => page.Visible && page.Date is { } date && date > next)
            .Where(page => !kept.Any(row => row.Place == page.Place && row.Date == DateText.Iso(page.Date!.Value)))
            .OrderBy(page => page.Date)
            .ThenBy(page => page.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// What would be asked about for one section on <paramref name="today"/>,
    /// read from disk: its class pages and the kept record. Empty for a course
    /// kept for reference, which is never deployed.
    /// </summary>
    /// <param name="readPage">How a page is read; the disk by default. An action planning through an Undo step reads each page, and the kept record (<paramref name="readRecord"/>), as the step will leave it (#899 W7a).</param>
    public static IReadOnlyList<Page> FlaggedIn(Course course, int section, DateOnly today,
                                                Func<string, string>? readPage = null, Func<string, string?>? readRecord = null)
    {
        if (ReferenceCourse.IsKeptForReference(course)) return Array.Empty<Page>();
        return Flagged(ClassPages(course, section, readPage), today, LaterClassesKept.Read(course.DirectoryPath, section, readRecord));
    }

    /// <summary>
    /// The answer to the question at Deploy (#694 / #726, <c>shared-rules.json</c>
    /// → <c>classesDatedLater.answers</c>): a TICKED class goes out and is kept
    /// at its date; an UNTICKED one is hidden first. A ticked box always means
    /// included, in this sheet and every checklist in the app (Russell's ruling
    /// 1 on #694). <paramref name="ticked"/> is read row for row against
    /// <paramref name="flagged"/>; each list keeps the question's order.
    /// </summary>
    /// <remarks>
    /// Section ▸ Publish Pages… never asks (<c>classesDatedLater.neverAskedFrom</c>):
    /// publishing changes only the preview, where a teacher publishes next
    /// week's classes on purpose to check them. The reader it used,
    /// <c>FlaggedIfPublishing</c>, went with that question.
    /// </remarks>
    public static (IReadOnlyList<Page> Kept, IReadOnlyList<Page> Hidden) AnswerAtDeploy(
        IReadOnlyList<Page> flagged, IReadOnlyList<bool> ticked)
    {
        if (ticked.Count != flagged.Count)
            throw new ArgumentException("one tick per flagged class", nameof(ticked));
        var kept = new List<Page>();
        var hidden = new List<Page>();
        for (int index = 0; index < flagged.Count; index++)
            (ticked[index] ? kept : hidden).Add(flagged[index]);
        return (kept, hidden);
    }

    /// <summary>
    /// Hides the unticked classes, and while that was stopped with nothing
    /// changed (the backup, a page, or another change still being made) asks
    /// what to do: the deploy waits, and Try Again hides the same classes
    /// (ruling 225.10; <c>classesDatedLater.answers</c>). So it does while the
    /// working folder is away, which the window's door says (ruling 225.5).
    /// </summary>
    /// <remarks>
    /// One copy of the course belongs to the whole chain (<c>theCopyOfTheCourse</c>),
    /// as in Hide Pages' own dialog: after a page, the copy already saved; after
    /// another change, which that copy does not hold, a new one in its place,
    /// asked for until it is saved.
    /// </remarks>
    /// <param name="hide">The hide, told how it is a Try Again: <see cref="AssistWorkspace.TryingAgainWithItsCopy"/>, <see cref="AssistWorkspace.TryingAgainWithANewCopy"/>, or null when it is none, or no copy has been saved.</param>
    /// <param name="triesAgain">Says why it stopped. True for Try Again; anything else, its window closed among them, is Cancel.</param>
    /// <param name="askForTheFolder">The window's door, which says that the folder is away and offers Try Again itself. Null: a folder that is away ends it.</param>
    /// <param name="askAboutTheRest">Shows the table of a hide left part way and answers once it has gone (<c>classesDatedLater.leftPartWay</c>, ruling 228.2): Finish that worked goes on, and any other way out ends it. Null: such a hide is given back as it is.</param>
    public static async Task<HideAtDeploy> HideUntilAnswered(
        Func<string?, Task<AssistToolAnswer?>> hide, Func<FactsQuestion, Task<bool>> triesAgain,
        Func<Task<WhereTheFolderIs>>? askForTheFolder = null, Func<ChangeLeftPartWay, Task<TheRestAtDeploy>>? askAboutTheRest = null)
    {
        string? tryingAgain = null;
        bool hasSavedACopy = false;
        bool stoppedForAnotherChange = false;
        while (true)
        {
            AssistToolAnswer? answer = await hide(tryingAgain);
            if (answer?.FolderAway is not null)
            {
                // The same try again, with the copy it was told of.
                if (askForTheFolder is null || await askForTheFolder() == WhereTheFolderIs.Away) return new(answer, true);
                continue;
            }
            FactsQuestion? stopped = answer?.BackupStopped?.AsQuestion ?? answer?.SaveStopped?.AsQuestion;
            if (stopped is null)
            {
                if (answer?.LeftPartWay is not { } left || askAboutTheRest is null) return new(answer, false);
                TheRestAtDeploy rest = await askAboutTheRest(left);
                if (rest.IsFinished) return new(answer, false) { Finished = left };
                if (rest.PutBackElsewhere is not { } nothingHidden || !await triesAgain(nothingHidden.AsQuestion)) return new(answer, true);
                // The same classes again, with the copy saved before their first page.
                hasSavedACopy = true;
                tryingAgain = AssistWorkspace.TryingAgainWithItsCopy;
                continue;
            }
            if (!await triesAgain(stopped)) return new(answer, true);
            // The server names the copy it saved. A stopped backup saved none, and leaves the one there is waiting to be replaced.
            if (answer is { ConversationBackupPath: not null, BackupStopped: null }) hasSavedACopy = true;
            if (answer?.SaveStopped is { } save) stoppedForAnotherChange = save.IsForAnotherChange;
            tryingAgain = !hasSavedACopy ? null
                : stoppedForAnotherChange ? AssistWorkspace.TryingAgainWithANewCopy
                : answer?.SaveStopped is not null ? AssistWorkspace.TryingAgainWithItsCopy : null;
        }
    }

    /// <summary>
    /// Whether the front page has followed that hide: what the hide itself says
    /// of it, else it is looked at now. A hide that moved no page, since another
    /// window had hidden them all, leaves the front page alone, whatever class
    /// it shows. Where the look cannot tell, the working folder may be away,
    /// which is said (ruling 225.5), and it is looked at again once it is back.
    /// </summary>
    /// <param name="look">Given how many pages were hidden.</param>
    public static async Task<FrontPageAtDeploy> TheFrontPageAfterTheHide(HideAtDeploy hid, Func<int, Task<FrontPageAtDeploy>> look,
                                                                         Func<Task<WhereTheFolderIs>> askForTheFolder)
    {
        if (hid is { Finished: null, Answer.FrontPageStillShows: { } said }) return new FrontPageAtDeploy(said);
        if (hid.Step is null) return default;
        while (true)
        {
            FrontPageAtDeploy atDeploy = await look(hid.PagesHidden);
            if (!atDeploy.CannotTell || await askForTheFolder() != WhereTheFolderIs.BackAgain) return atDeploy;
        }
    }

    /// <summary>
    /// Every unticked class is hidden and the front page still shows one of
    /// them (<c>sectionIndexPointer.whenItCannotFollow.atDeploy</c>, ruling
    /// 227.2): asked before anything is deployed, and again for as long as Try
    /// Again is refused.
    /// </summary>
    /// <param name="triesAgain">Says it. True for Try Again; anything else, its window closed among them, is Cancel.</param>
    /// <param name="tryAgain">Changes the front page alone: what is still so, null once it has followed.</param>
    /// <returns>True once the front page has followed and the deploy goes on; false for Cancel.</returns>
    public static async Task<bool> TheFrontPageFollows(FrontPageAtDeploy atDeploy, Func<FrontPageStillShows, Task<bool>> triesAgain,
                                                       Func<FrontPageStillShows, Task<FrontPageStillShows?>> tryAgain)
    {
        if (atDeploy.CannotTell) return false;
        FrontPageStillShows? behind = atDeploy.Behind;
        while (behind is { } still)
        {
            if (!await triesAgain(still)) return false;
            behind = await tryAgain(still);
        }
        return true;
    }

    /// <summary>
    /// The one way to the deploy after a hide: another program's change is said
    /// first, no unticked class can be seen, and the front page has followed
    /// (<c>classesDatedLater.messagesInOrder</c>), each said once. A class the
    /// hide itself left visible is told in the hide's own words, and one that
    /// can be seen again later in <see cref="TitleWhenSeenAgain"/>'s, with Try
    /// Again.
    /// </summary>
    public static async Task<AfterTheHide> WhatComesAfterTheHide(HideAtDeploy hid, MessagesAtDeploy says)
    {
        bool isLater = hid.Finished is not null;
        if (hid.Answer?.AnotherProgramChangedAPage is { } raced)
        {
            await says.AnotherProgram(raced);
            isLater = true;
        }
        if (!isLater && (!hid.WasDone || says.ClassesSeen() > 0))
        {
            await says.WhatTheHideSaid();
            return AfterTheHide.IsCancelled;
        }
        int seen = says.ClassesSeen();
        if (seen == 0)
        {
            if (!await says.FrontPageFollows()) return AfterTheHide.IsCancelled;
            seen = says.ClassesSeen();   // published again while the message was up
        }
        if (seen == 0) return AfterTheHide.GoesOn;
        return await says.SeenAgain(seen) ? AfterTheHide.HidesAgain : AfterTheHide.IsCancelled;
    }

    /// <summary>
    /// What is asked when classes unticked at Deploy can be seen again
    /// (<c>classesDatedLater.seenAgain</c>, rulings 226.1 and 225.10): none of
    /// them is hidden, or only some. The title alone, since the pages have
    /// changed and somebody else changed them; Try Again, then Cancel.
    /// </summary>
    /// <param name="seen">How many of <paramref name="unticked"/> can be seen.</param>
    /// <param name="classPages">Every class page of the section, for a whole unit's name.</param>
    public static FactsQuestion AskWhenSeenAgain(IReadOnlyList<Page> unticked, int seen, IReadOnlyList<Page> classPages,
                                                 ClassPageNaming naming, string unitWord, ClassNoun noun) =>
        new(TitleWhenSeenAgain(unticked, seen, classPages, naming, unitWord, noun), "", [], SaveThatStopped.TryAgainButton, SaveThatStopped.CancelButton);

    private static string TitleWhenSeenAgain(IReadOnlyList<Page> unticked, int seen, IReadOnlyList<Page> classPages,
                                             ClassPageNaming naming, string unitWord, ClassNoun noun)
    {
        var asked = new List<string>();
        foreach (Page page in unticked) asked.Add(page.Place + ".md");
        var classes = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
        foreach (Page page in classPages) classes[page.Place + ".md"] = SaveThatStopped.UnitOf(naming, page.Title);
        var hidden = new SaveThatStopped.Change.Hidden(
            SaveThatStopped.WhatWasAskedFor(asked, classes, unitWord, fromASheet: true, untickedAtDeploy: true, noun: noun));
        return seen < unticked.Count ? ChangeLeftPartWay.TitleOf(hidden, noun, []) : hidden.TitleFor(noun);
    }

    /// <summary>How many of the classes the hide was asked for can be seen by students.</summary>
    /// <param name="pagesNow">The section's class pages, read again.</param>
    public static int StillSeen(IReadOnlyList<Page> asked, IReadOnlyList<Page> pagesNow)
    {
        int seen = 0;
        foreach (Page page in pagesNow)
        {
            if (!page.Visible) continue;
            foreach (Page one in asked)
            {
                if (one.Place == page.Place) seen++;
            }
        }
        return seen;
    }

    /// <summary>
    /// The counts the "ran from a menu" line of the hide at Deploy carries —
    /// the mac's words (<c>SectionDetailVerbs.swift</c>), not the contract's.
    /// </summary>
    public static string UntickedAtDeployCounts(int count, ClassNoun noun = ClassNoun.Class) =>
        AssistWording.UntickedAtDeployCounts(count, noun);

    /// <summary>
    /// The section's class pages, read from disk: the folders the shared
    /// membership rule counts, never an <c>index.md</c>, never what Undo kept — the walk
    /// <c>AssistWorkspace.ClassPages</c> makes — with each page's visibility
    /// as the built site reads it and its date as written.
    /// </summary>
    public static IReadOnlyList<Page> ClassPages(Course course, int section, Func<string, string>? readPage = null)
    {
        var found = new List<Page>();
        var folders = ClassFolderRule.Names(course.Configuration.ClassFolder, course.Configuration.PerSectionFolders);
        foreach (string folder in folders)
        {
            string root = Path.Combine(course.SectionDirectory(section), folder);
            if (!Directory.Exists(root)) continue;
            foreach (string path in PagePaths.MarkdownPages(root, section))
            {
                if (string.Equals(Path.GetFileName(path), "index.md", StringComparison.OrdinalIgnoreCase)) continue;
                if (PagePaths.IsKeptByUndo(course.DirectoryPath, path)) continue;   // #1068: never a class
                string? text;
                try { text = readPage is null ? PageToRewrite.TextAt(path) : readPage(path); }
                catch { continue; }
                if (text is null) continue; // not UTF-8 (#1187)
                bool sectionLocal = PagePaths.IsSectionLocal(course.DirectoryPath, path);
                found.Add(new Page(
                    PlaceOf(course.DirectoryPath, path),
                    Path.GetFileNameWithoutExtension(path),
                    DateWritten(text, section, sectionLocal),
                    !PageFrontmatter.IsDraft(text, section)));
            }
        }
        return found;
    }

    /// <summary>
    /// The first ten characters of the page's <c>created</c> (its section's
    /// key for a page shared between sections), as written; null when there
    /// is none or it does not start with a day.
    /// </summary>
    internal static DateOnly? DateWritten(string pageText, int section, bool sectionLocal)
    {
        string? raw = PageFrontmatter.StoredText(pageText, PageFrontmatter.CreatedKeyFor(section, sectionLocal))
                      ?? PageFrontmatter.StoredText(pageText, "created");
        if (raw is null) return null;
        string value = PageFrontmatter.ScalarText(raw);
        if (value.Length < 10) return null;
        return DateOnly.TryParseExact(value[..10], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                                      System.Globalization.DateTimeStyles.None, out var day)
            ? day : null;
    }

    /// <summary>
    /// A page's place in the course folder, without <c>.md</c>, folders joined
    /// by "/", in precomposed Unicode — spelled as the links checklist spells
    /// a place (<see cref="LinksChecklist.Key"/>), so a place one writes is a
    /// place the other finds.
    /// </summary>
    public static string PlaceOf(string courseDirectory, string pagePath) =>
        PlaceKey(SectionVerbs.PageName(courseDirectory, pagePath));

    /// <summary>A place as written anywhere, compared in composed form.</summary>
    public static string PlaceKey(string place) => place.Replace('\\', '/').Normalize(NormalizationForm.FormC);

    // ---- The trail's words ------------------------------------------------

    /// <summary><c>laterClassesAsked</c>: where it was asked, how many were flagged, and the answer — counts only.</summary>
    public static string AskedLine(string route, int flagged, int hidden, int kept, ClassNoun noun = ClassNoun.Class) =>
        $"asked about {ClassPageSchemes.Say(noun, "classes", "meetings")} dated after the next {ClassPageSchemes.Say(noun, "class", "meeting")} at {route} — {flagged} flagged, {hidden} hidden, {kept} kept published";

    /// <summary><c>laterClassesAsked</c>, cancelled: nothing written, nothing deployed.</summary>
    public static string CancelledLine(string route, int flagged, ClassNoun noun = ClassNoun.Class) =>
        $"asked about {ClassPageSchemes.Say(noun, "classes", "meetings")} dated after the next {ClassPageSchemes.Say(noun, "class", "meeting")} at {route} — {flagged} flagged, cancelled";

    /// <summary>Whether that hide was stopped before it hid anything, and said why itself (the mac's <c>isStoppedWithNothingChanged</c>).</summary>
    public static bool WasStoppedWithNothingHidden(AssistToolAnswer? hid) =>
        hid is not null && (hid.FolderAway is not null || hid.BackupStopped is not null || hid.SaveStopped is not null);

    /// <summary>
    /// Whether that hide did its work. Not when the folder was away, nor when
    /// the backup or the saving stopped it: every unticked class is still
    /// visible then, and a folder that has gone shows none of them, so reading
    /// the pages again cannot say so.
    /// </summary>
    public static bool TheHideWasDone(AssistToolAnswer? hid) => hid is not null && !WasStoppedWithNothingHidden(hid);

    /// <summary>
    /// <c>laterClassesHeldADeployBack</c>: an assistant's deploy refused while
    /// classes dated later wait on an answer. The contract's line, "{N} with
    /// no answer" — who asked is not part of it.
    /// </summary>
    public static string HeldBackLine(int count, ClassNoun noun = ClassNoun.Class) =>
        $"a deploy was held back for {ClassPageSchemes.Say(noun, "classes", "meetings")} dated after the next {ClassPageSchemes.Say(noun, "class", "meeting")} — {(count == 1 ? $"1 {ClassPageSchemes.Say(noun, "class", "meeting")}" : $"{count} {ClassPageSchemes.Say(noun, "classes", "meetings")}")} with no answer";

    /// <summary>
    /// <c>laterClassesWentOut</c>: a scheduled deploy went out with them —
    /// places, at most ten, the rest counted; names, never anything written
    /// on a page. Null when nothing was flagged.
    /// </summary>
    public static string? WentOutLine(IReadOnlyList<Page> flagged, ClassNoun noun = ClassNoun.Class)
    {
        if (flagged.Count == 0) return null;
        return $"deployed with {ClassPageSchemes.Say(noun, "classes", "meetings")} dated after the next {ClassPageSchemes.Say(noun, "class", "meeting")}: " + PlacesLine(flagged);
    }

    /// <summary>
    /// How the trail names classes, for a scheduled deploy and after Cancel at
    /// Deploy: places, at most ten, the rest counted (the mac's <c>placesLine</c>).
    /// </summary>
    private static string PlacesLine(IReadOnlyList<Page> pages)
    {
        string line = string.Join("; ", pages.Take(10).Select(page => page.Place));
        if (pages.Count > 10) line += $"; and {pages.Count - 10} more";
        return line;
    }

    /// <summary>The classes of <paramref name="unticked"/> that students cannot see. One that is not among the pages cannot be seen.</summary>
    /// <param name="pagesNow">The section's class pages, read again.</param>
    public static IReadOnlyList<Page> StillHidden(IReadOnlyList<Page> unticked, IReadOnlyList<Page> pagesNow)
    {
        var seen = new HashSet<string>();
        foreach (Page page in pagesNow)
        {
            if (page.Visible) seen.Add(page.Place);
        }
        var hidden = new List<Page>();
        foreach (Page page in unticked)
        {
            if (!seen.Contains(page.Place)) hidden.Add(page);
        }
        return hidden;
    }

    /// <summary>
    /// <c>untickedClassesAfterCancel</c> (ruling 240.3): Cancel at Deploy has
    /// taken back the hide of the classes unticked there, or could not. Null
    /// when no class was published again and none is hidden.
    /// </summary>
    public static string? AfterCancelLine(IReadOnlyList<Page> unticked, IReadOnlyList<Page> stillHidden, bool isTakenBack, ClassNoun noun = ClassNoun.Class)
    {
        if (isTakenBack)
        {
            int published = unticked.Count - stillHidden.Count;
            return published == 0 ? null : $"after Cancel at Deploy, published {Counted(published)} again";
        }
        if (stillHidden.Count == 0) return null;
        return $"after Cancel at Deploy, could not publish {Counted(stillHidden.Count)} again, "
             + $"so {(stillHidden.Count == 1 ? "it is" : "they are")} still hidden: " + PlacesLine(stillHidden);

        string Counted(int count) =>
            $"{count} {(count == 1 ? ClassPageSchemes.Say(noun, "class", "meeting") : ClassPageSchemes.Say(noun, "classes", "meetings"))}";
    }

    /// <summary>
    /// Writes that line, with the pages read again, since somebody else may
    /// have published one. Callable on any thread; where the pages cannot be
    /// read, none of them can be seen.
    /// </summary>
    public static void NoteAfterCancel(bool isTakenBack, IReadOnlyList<Page> unticked, Course course, int section)
    {
        IReadOnlyList<Page> pagesNow;
        try { pagesNow = ClassPages(course, section); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { pagesNow = []; }
        if (AfterCancelLine(unticked, StillHidden(unticked, pagesNow), isTakenBack, course.Configuration.ClassNoun) is { } line)
            ActivityTrail.Note(ActivityTrail.Event.UntickedClassesAfterCancel, line, course.Code, section);
    }
}

/// <summary>
/// What the teacher answered when asked about classes dated after the next
/// class (#475) — at Deploy, or at the in-app assistant's deploy.
/// </summary>
public enum LaterClassesAnswer
{
    /// <summary>Nothing to ask about: the deploy goes ahead.</summary>
    NothingToAsk,

    /// <summary>Answered: the ticked are hidden (or none was ticked), the rest kept; the deploy goes ahead.</summary>
    GoAhead,

    /// <summary>Cancel, Escape, or a hide that left a ticked class visible: nothing deployed.</summary>
    Cancelled,

    /// <summary>Something is already up on the window, so this could not be asked (never waited on).</summary>
    CannotAsk,

    /// <summary>
    /// The in-app assistant's deploy only: classes are flagged and no window
    /// could show the section to ask in. Refused with
    /// <c>deployHasClassesDatedLaterAndNoWindow</c>, naming
    /// <see cref="LaterClassesAtADeploy.Unasked"/>.
    /// </summary>
    NoWindow,
}

/// <summary>
/// What the in-app assistant's deploy met at the question (#475): the answer,
/// and — for <see cref="LaterClassesAnswer.NoWindow"/> — the classes nobody
/// could be asked about, by title, for the sentence that names them.
/// </summary>
/// <param name="WillBeRefused">
/// The window read that its own deploy will refuse (nothing was asked): the
/// runner must then leave the preview running and press Deploy only so the
/// window's refusal speaks — stopping the preview for a deploy that never
/// starts would cost the teacher the page they were reading for nothing (2C's
/// implementation review, L-1).
/// </param>
public readonly record struct LaterClassesAtADeploy(LaterClassesAnswer Answer, IReadOnlyList<string>? Unasked = null,
                                                    bool WillBeRefused = false)
{
    public static implicit operator LaterClassesAtADeploy(LaterClassesAnswer answer) => new(answer);
}

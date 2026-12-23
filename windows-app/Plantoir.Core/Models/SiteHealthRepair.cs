using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// Putting right the folder problems that CAN be put right.
///
/// <para>Only two of the six checks are repairable, and the line between them
/// is the whole design: <b>a fix must restore the FEATURE, not merely satisfy
/// the check.</b> Recreating an empty curriculum folder would silence "the
/// curriculum map could not be built" and leave the map missing, because that
/// folder only counts once it holds a page named for an expectation code. A
/// button that makes a warning go away without fixing anything is worse than no
/// button: the teacher then believes it is dealt with.</para>
///
/// <para>These two are different. An empty <c>Media</c> folder and a bare front
/// page are the correct starting state rather than a pretence — the pictures
/// are the teacher's and cannot be conjured back, and inventing content for a
/// front page would put words in their mouth.</para>
///
/// <para>Pinned by <c>contracts/shared-rules.json</c> -&gt;
/// <c>siteHealth.repair</c>.</para>
/// </summary>
public static class SiteHealthRepair
{
    // ---- What can be repaired -------------------------------------------

    /// <summary>
    /// Whether THIS app can put a finding right, as opposed to merely knowing
    /// that the toolchain called it fixable.
    ///
    /// <para>Asked of the NAME first — <see cref="SiteHealthFinding.CanBeRepaired"/>,
    /// which a contract test pins against <c>siteHealth.repair.offered.checks</c>
    /// — and of the payload's flag second. The flag arrives from outside and
    /// means "this kind of thing is repairable"; the name is what says this app
    /// has a repair for it. Requiring both is what the mac does, and it means a
    /// build that ever stopped setting the flag would stop offering a button
    /// rather than offering one that cannot work.</para>
    /// </summary>
    public static bool CanRepair(SiteHealthFinding finding) =>
        finding.CanBeRepaired && finding.Fixable;

    public static IReadOnlyList<SiteHealthFinding> Repairable(IEnumerable<SiteHealthFinding> findings) =>
        findings.Where(CanRepair).ToList();

    /// <summary>
    /// What the button says, or null when there is nothing to offer.
    ///
    /// <para>Plain, and about the teacher's course rather than about the check.
    /// A button naming the one thing it will do is worth more than a generic
    /// one, and with two problems there is no short way to name both.</para>
    /// </summary>
    /// <summary>
    /// The dismissing button's title (#491 item 9; the mac's HIG sweep): OK
    /// only when it is the ONLY answer. Beside a repair it is "Not Now" — the
    /// repair is the other answer, and OK would read as agreeing to it; beside
    /// Preview Again, after a repair, it is "Close".
    /// </summary>
    /// <param name="besideAnotherButton">The dialog also offers the repair, or Preview Again.</param>
    /// <param name="isARepair">The dialog says what a repair DID (rather than what the build found).</param>
    public static string CloseTitle(bool besideAnotherButton, bool isARepair) =>
        !besideAnotherButton ? "OK" : isARepair ? "Close" : "Not Now";

    public static string? ButtonTitle(IReadOnlyList<SiteHealthFinding> findings)
    {
        var repairable = Repairable(findings);
        if (repairable.Count == 0) return null;
        if (repairable.Count == 1 && repairable[0].Name == "mediaFolderMissing")
            return "Put the Media folder back";
        if (repairable.Count == 1) return "Add the missing page";
        return "Put them back";
    }

    // ---- What a repair did ----------------------------------------------

    /// <summary>How one repair went.</summary>
    ///
    /// <remarks>
    /// <see cref="AlreadyFine"/> is a THIRD answer, and leaving it out is a bug
    /// the mac shipped and corrected (row 364): both restores decline when the
    /// folder is already there, which is the documented idempotent path —
    /// pressing the button twice, or pressing it after putting the folder back
    /// in Obsidian. Folding that into "failed" tells a teacher whose course is
    /// perfectly all right to go and check whether their disk is read-only.
    /// </remarks>
    public enum Result
    {
        Restored,
        AlreadyFine,
        Failed,
        /// <summary>
        /// A repair that cannot go ahead until the TEACHER moves something.
        ///
        /// <para>Counted as a failure, because it is one — but it carries its
        /// own explanation, and that is the whole point of the case. A folder
        /// named <c>index.md</c> used to come back <see cref="Failed"/> here,
        /// which was honest, but the sentence that goes with it — "check the
        /// folder isn't locked or read-only" — sends a teacher looking for the
        /// wrong thing entirely. (On the mac it was worse still: a bare
        /// existence check reported it as already put right.)</para>
        ///
        /// <para>The section it names comes from the finding beside it in
        /// <see cref="Repair"/>'s result; this type only says how a repair
        /// went, and <see cref="OutcomeOfRepairing"/> chooses every word.
        /// Pinned by <c>contracts/shared-rules.json</c> -&gt;
        /// <c>siteHealth.repair.refusedWhenSomethingIsInTheWay</c>, whose
        /// vocabulary this is the "refused" of.</para>
        /// </summary>
        Refused,
    }

    /// <summary>Where the teacher met the problem.</summary>
    ///
    /// <remarks>
    /// It chooses the SENTENCE and nothing else — the preview is offered on
    /// both occasions — so do not reach for it expecting it to gate behaviour.
    /// </remarks>
    public enum Occasion
    {
        Building,
        Publishing,
    }

    /// <summary>
    /// What a repair did, ready to be shown.
    ///
    /// <para>It exists so that a repair which FAILED is reported too. Both
    /// restores can fail — a read-only volume, a permissions problem, a file
    /// sitting where the folder should be — and reporting only success made a
    /// failed repair indistinguishable from a successful one: the dialog simply
    /// closed either way. Silence on the failure path, in the feature written
    /// to end silence.</para>
    /// </summary>
    public sealed record Outcome(string Headline, string Detail, bool CanRebuild);

    // ---- The sentences ---------------------------------------------------

    public const string CouldNotExplanation =
        "You can make it yourself in Obsidian, or check that the folder holding " +
        "this course isn't locked or read-only.";

    /// <summary>
    /// What a teacher is told when a FOLDER is sitting where a section's front
    /// page belongs.
    ///
    /// <para>Pinned word for word to <c>contracts/shared-rules.json</c> -&gt;
    /// <c>siteHealth.repair.refusedWhenSomethingIsInTheWay</c>, so the two
    /// apps say one sentence about one problem rather than inventing two.</para>
    ///
    /// <para>It names the COURSE as well as the section folder because every
    /// course has a <c>section1</c>, and the dialog this appears in shows only
    /// a headline and this sentence — nothing else in it says which course is
    /// meant.</para>
    /// </summary>
    public static string FolderWhereTheFrontPageBelongs(string courseCode, int sectionNumber) =>
        $"There is a folder called index.md in the section{sectionNumber} folder " +
        $"of your {courseCode} course, where the front page should be. Plantoir " +
        "has left it exactly as it is, in case your own pages are inside it. Move " +
        "anything you want to keep somewhere else, then delete or rename that " +
        "folder, and Plantoir can put the front page back.";

    /// <summary>
    /// Why the preview does not show the repair yet.
    ///
    /// <para>The folder is back on disk and the preview still shows how things
    /// were. Left unsaid, "Put the Media folder back" reads as though
    /// everything is fixed — the same silent gap as a warning nobody sees.</para>
    ///
    /// <para><b>"Preview", not "build" — for CLARITY, not because "build" is
    /// forbidden.</b> This app says "build" in plenty of places a teacher reads
    /// ("Click Preview to build this section's website"), and that is fine. The
    /// problem with a button labelled "Build Again" was that it never said WHAT
    /// would be built, and the thing on offer already has a name the teacher
    /// knows.</para>
    /// </summary>
    public const string NotOnTheSiteYet =
        "Your preview still shows how things were before this. " +
        "Preview it again to see the change.";

    /// <summary>
    /// The same, for a teacher whose repair followed a PUBLISH.
    ///
    /// <para><b>The preview is still offered here</b>, which is a change of mind
    /// worth recording. It was withheld on the grounds that a preview does not
    /// change what students see — true, but it conflates two things. The teacher
    /// has just put a folder back and quite reasonably wants to SEE that it
    /// worked. What a preview does NOT do is update the published site, and that
    /// is a job for the sentence rather than for removing the button.</para>
    ///
    /// <para>Careful with the tense: this is ALSO shown when a deploy FAILED,
    /// and for a section publishing for the first time nothing has ever gone
    /// out. It says what publishing WILL do, never what it did.</para>
    /// </summary>
    public const string NotPublishedYet =
        "Deploying is what puts this in front of students, so it is not on " +
        "their site until you deploy again. You can preview it now to check " +
        "the change looks right.";

    /// <summary>
    /// What was put back, in words a teacher can check against their folder.
    ///
    /// <para>A repair whose outcome is invisible is a repair nobody trusts the
    /// second time — and the Media folder in particular is somewhere a teacher
    /// cannot see from this app at all, so silence after pressing the button is
    /// indistinguishable from nothing having happened.</para>
    /// </summary>
    public static string? WhatWasPutBack(IReadOnlyList<string> repairedNames)
    {
        var parts = new List<string>();
        foreach (string name in repairedNames)
        {
            if (name == "mediaFolderMissing") parts.Add("the Media folder");
            else if (name == "sectionIndexMissing") parts.Add("the front page");
        }
        if (parts.Count == 0) return null;
        if (parts.Count == 1) return $"Put {parts[0]} back.";
        return "Put " + string.Join(", ", parts.Take(parts.Count - 1)) +
               " and " + parts[^1] + " back.";
    }

    /// <summary>The same list, said the other way round — for a partial failure.</summary>
    public static string? WhatCouldNotBePutBack(IReadOnlyList<string> names)
    {
        if (WhatWasPutBack(names) is not { } described) return null;
        // "Put the front page back." -> "Could not put the front page back."
        return "Could not " + char.ToLowerInvariant(described[0]) + described[1..];
    }

    // ---- Doing it --------------------------------------------------------

    /// <summary>
    /// Repairs what can be repaired and describes the result, whatever it was.
    /// Null when there was nothing repairable to begin with — a teacher who was
    /// only told about a missing curriculum folder is never offered a button,
    /// so nothing is ever reported back to them either.
    /// </summary>
    public static Outcome? OutcomeOfRepairing(
        IReadOnlyList<SiteHealthFinding> findings, Course course,
        Occasion occasion = Occasion.Building) =>
        OutcomeOfRepairing(findings, course, occasion, null, null);

    /// <param name="undo">The list, mode and trail: this process's by default, a test's own in a test.</param>
    /// <param name="door">A test's door over <paramref name="undo"/>; the list's own by default.</param>
    internal static Outcome? OutcomeOfRepairing(
        IReadOnlyList<SiteHealthFinding> findings, Course course,
        Occasion occasion, UndoForThisProcess? undo, UndoDoor? door)
    {
        // Never on a course kept for reference (#241): the button is not
        // drawn there, and this is what any other caller meets.
        if (ReferenceCourse.IsKeptForReference(course)) return null;
        var wanted = Repairable(findings);
        if (wanted.Count == 0) return null;

        var results = Repair(wanted, course, undo, door);

        // Named once each, however many findings produced them: two sections
        // both missing a front page are two repairs and one sentence, and
        // "Put the front page and the front page back." is not a sentence.
        var restored = new List<string>();
        var failed = new List<string>();
        var reasonsItCouldNotGoAhead = new List<string>();
        bool somethingSimplyFailed = false;
        foreach (var (finding, result) in results)
        {
            switch (result)
            {
                case Result.Restored:
                    AddOnce(finding.Name, restored);
                    break;
                case Result.Failed:
                    AddOnce(finding.Name, failed);
                    somethingSimplyFailed = true;
                    break;
                case Result.Refused:
                    AddOnce(finding.Name, failed);
                    // Two refused sections are two DIFFERENT sentences — each
                    // names its own section folder — so both are wanted. What
                    // is filtered here is the same sentence twice, which is
                    // what the very same finding arriving twice would produce.
                    AddOnce(FolderWhereTheFrontPageBelongs(course.Code, finding.Section),
                            reasonsItCouldNotGoAhead);
                    break;
                case Result.AlreadyFine:
                    break;
            }
        }
        restored.Sort(StringComparer.Ordinal);
        failed.Sort(StringComparer.Ordinal);
        reasonsItCouldNotGoAhead.Sort(StringComparer.Ordinal);

        // Nothing to do: every one of them was already there. Pressing the
        // button twice must not read as a permissions problem.
        if (restored.Count == 0 && failed.Count == 0)
            return new Outcome("That is already put right.", "Nothing needed changing.", false);

        // Why it could not go ahead, in the order a teacher reads it.
        //
        // The generic explanation is added only when something failed for a
        // reason nobody has a better sentence for — and it goes FIRST, with
        // the specific refusals after it. Putting the refusal first would end
        // the paragraph on "You can make it yourself in Obsidian", straight
        // after "…and Plantoir can put the front page back", so "it" lands on
        // the one thing that cannot be made until the folder in the way has
        // been moved. This order ends on the step the teacher can take.
        //
        // Reachable only when a file sits where Media belongs AND a folder
        // sits where the front page belongs, in one course, at one moment.
        // Rare, and it still has to read properly.
        var whyNotInOrder = new List<string>();
        if (somethingSimplyFailed || reasonsItCouldNotGoAhead.Count == 0)
            whyNotInOrder.Add(CouldNotExplanation);
        whyNotInOrder.AddRange(reasonsItCouldNotGoAhead);
        string whyNot = string.Join(" ", whyNotInOrder);

        if (restored.Count == 0)
            return new Outcome("Plantoir could not put that back.", whyNot, false);

        string putBack = WhatWasPutBack(restored) ?? "";

        // A PARTIAL failure said nothing about the half that did not come back
        // — silence whenever anything else succeeded, in the type added so that
        // failure would not be silent.
        if (WhatCouldNotBePutBack(failed) is { } alsoFailed)
            return new Outcome(putBack, alsoFailed + " " + whyNot, false);

        return occasion == Occasion.Publishing
            ? new Outcome(putBack, NotPublishedYet, true)
            : new Outcome(putBack, NotOnTheSiteYet, true);
    }

    private static void AddOnce(string item, List<string> list)
    {
        if (!list.Contains(item)) list.Add(item);
    }

    /// <summary>
    /// Repairs what can be repaired, and reports what each one did.
    ///
    /// <para><b>Never overwrites.</b> Every repair checks first, so pressing the
    /// button twice — or pressing it after fixing the problem in Obsidian —
    /// changes nothing.</para>
    ///
    /// <para><b>One press is one Undo step</b> (#899 Win-22, the mac's
    /// U4d-10a): each finding is decided first, reading only, in the order
    /// given and against what this press has already planned; then ONE step
    /// (<c>repairSiteHealth</c>, made by the sheet, holding the course) makes
    /// every repair, or none of them. A press that repairs nothing makes no
    /// step. A step that cannot be made writes nothing, and every repair it
    /// planned is <see cref="Result.Failed"/>, so the sheet says so in
    /// today's words. The repaired trail lines come after the step, only for
    /// what landed.</para>
    /// </summary>
    /// <remarks>
    /// One entry per FINDING, not per check name. Two sections each missing a
    /// front page are two findings with one name: both get repaired either
    /// way, but keyed by name only the last result is reported, so "section 1
    /// restored, section 2 was already there" becomes "that is already put
    /// right" with no preview offered. Unreachable from the app today (a view
    /// owns one runner, and the checks announce per section), and cheaper to
    /// make impossible than to leave as a comment. This shape shipped here
    /// first; the mac's dictionary keyed by name followed it on 2026-09-07, and
    /// the rule is now contract data — <c>siteHealth.repair.reportedOncePerFinding</c>,
    /// whose cases <c>SiteHealthContractTests</c> runs.
    /// </remarks>
    public static IReadOnlyList<(SiteHealthFinding Finding, Result Result)> Repair(
        IReadOnlyList<SiteHealthFinding> findings, Course course) =>
        Repair(findings, course, null, null);

    /// <param name="undo">The list, mode and trail: this process's by default, a test's own in a test.</param>
    /// <param name="door">A test's door over <paramref name="undo"/>; the list's own by default.</param>
    internal static IReadOnlyList<(SiteHealthFinding Finding, Result Result)> Repair(
        IReadOnlyList<SiteHealthFinding> findings, Course course, UndoForThisProcess? undo, UndoDoor? door)
    {
        var press = new Press(course);
        var decided = new List<(SiteHealthFinding Finding, Result Result, Planned? Planned)>();
        foreach (var finding in findings)
        {
            if (!CanRepair(finding)) continue;
            if (finding.Name == "mediaFolderMissing")
                decided.Add(DecideMedia(finding, press));
            else if (finding.Name == "sectionIndexMissing")
                decided.Add(DecideIndex(finding, press));
        }
        return MakeThePress(decided, press, undo, door);
    }

    /// <summary>
    /// An empty <c>Media</c> folder beside the course, which is exactly what a
    /// new course gets. One repair as one step.
    /// </summary>
    public static Result RestoreMedia(Course course) =>
        Repair(new[] { new SiteHealthFinding("mediaFolderMissing", "", "", true, course.Code, 0) }, course)[0].Result;

    /// <summary>
    /// A section's front page, carrying a title and nothing else. One repair
    /// as one step.
    ///
    /// <para>Deliberately almost empty: this is the page a teacher will write,
    /// and inventing content for it would be putting words in their mouth. What
    /// it must have is a title, or the site shows the file name. A page carrying
    /// only <c>title:</c> is VISIBLE — <c>file-formats.json</c> -&gt;
    /// <c>pageVisibility.readingCases</c> — so the bare page restores the
    /// FEATURE rather than merely satisfying the check.</para>
    /// </summary>
    public static Result RestoreIndex(int sectionNumber, Course course) =>
        Repair(new[] { new SiteHealthFinding("sectionIndexMissing", "", "", true, course.Code, sectionNumber) }, course)[0].Result;

    /// <summary>A test's seam (#899 Win-22): called once a press has decided every finding and planned something, before its step is made.</summary>
    [ThreadStatic] internal static Action? AfterThePressHasDecided;

    /// <summary><c>undo-action-steps.json</c> → <c>repairSiteHealth</c>'s action key.</summary>
    internal const string RepairSiteHealthActionKey = "repairSiteHealth";

    /// <summary>What one press has planned so far: Media, and each section whose front page it puts back.</summary>
    private sealed class Press(Course course)
    {
        internal Course Course { get; } = course;
        internal bool MediaPlanned { get; set; }
        internal HashSet<int> FrontPagesPlanned { get; } = [];
    }

    /// <summary>One repair planned: Media, a front page in its folder, or a front page in a new section folder.</summary>
    private sealed record Planned(PlannedKind Kind, int Section);

    private enum PlannedKind { Media, FrontPage, SectionFolder }

    private static (SiteHealthFinding, Result, Planned?) DecideMedia(SiteHealthFinding finding, Press press)
    {
        string path = Path.Combine(press.Course.DirectoryPath, "Media");
        try
        {
            // A FILE where the folder belongs is not "already fine": the build
            // is looking for a directory, and a file there is a problem the
            // teacher has to resolve themselves.
            if (press.MediaPlanned || Directory.Exists(path)) return (finding, Result.AlreadyFine, null);
            if (File.Exists(path)) return (finding, Result.Failed, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return (finding, Result.Failed, null);
        }
        press.MediaPlanned = true;
        return (finding, Result.Restored, new Planned(PlannedKind.Media, 0));
    }

    private static (SiteHealthFinding, Result, Planned?) DecideIndex(SiteHealthFinding finding, Press press)
    {
        int sectionNumber = finding.Section;
        Course course = press.Course;
        // A finding's section number is parsed from the build's output and
        // falls back to 0 when it is missing or the wrong type. Creating a
        // `section0` folder because a line was malformed would be inventing
        // structure the course does not have.
        if (!course.Configuration.SectionNumbers.Contains(sectionNumber)) return (finding, Result.Failed, null);
        if (press.FrontPagesPlanned.Contains(sectionNumber)) return (finding, Result.AlreadyFine, null);

        string sectionDirectory = course.SectionDirectory(sectionNumber);
        string index = Path.Combine(sectionDirectory, "index.md");
        PlannedKind kind;
        try
        {
            // A FOLDER named index.md is not "already fine": the section still
            // has no front page, so the build still produces no site and the
            // publish still refuses. File.Exists answers false for a directory,
            // so without this check the write would fail and the teacher
            // would be sent to check whether their disk is read-only, which is
            // not the problem. (The mac's bare fileExists answered TRUE and
            // reported it as already put right — the worse answer; fixed there
            // 2026-09-07, and the two apps now share this refusal.)
            //
            // And it REFUSES rather than clearing the way. Moving the folder
            // aside and writing a proper front page was considered and
            // rejected: that relocates a folder which may hold the teacher's
            // own pages, without asking, and neither app can see what is
            // inside it. Refusing costs one more step by hand and nothing else.
            if (Directory.Exists(index))
            {
                ActivityTrail.Note(ActivityTrail.Event.FolderProblemNotRepaired,
                                   "found a folder called index.md where the front page belongs, " +
                                   "and left it alone", course.Code, sectionNumber);
                return (finding, Result.Refused, null);
            }
            if (File.Exists(index)) return (finding, Result.AlreadyFine, null);
            // A FILE where the section folder belongs: the folder cannot be
            // made (today's CreateDirectory threw, and that was a failure).
            if (File.Exists(sectionDirectory)) return (finding, Result.Failed, null);
            kind = Directory.Exists(sectionDirectory) ? PlannedKind.FrontPage : PlannedKind.SectionFolder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return (finding, Result.Failed, null);
        }
        press.FrontPagesPlanned.Add(sectionNumber);
        return (finding, Result.Restored, new Planned(kind, sectionNumber));
    }

    /// <summary>
    /// The front page's bytes: the name shown for the course, matching the mac
    /// character for character, UTF-8 with no BOM (the bytes the page was
    /// written with before #899 Win-22). The same button on the two platforms must
    /// not write differently titled pages into a teacher's vault. Quoted by
    /// #580's rule when YAML would misread it plain (#586): "Physics:
    /// Mechanics" put back unquoted is a front page the build still cannot read.
    /// </summary>
    private static byte[] FrontPageBytes(Course course) =>
        new UTF8Encoding(false).GetBytes($"---\ntitle: {FolderScaffold.FrontmatterTitle(course.Configuration.ShownCourseName)}\n---\n");

    /// <summary>Plans every decided repair as ONE step, makes it, then writes the repaired lines for what landed.</summary>
    private static IReadOnlyList<(SiteHealthFinding Finding, Result Result)> MakeThePress(
        List<(SiteHealthFinding Finding, Result Result, Planned? Planned)> decided, Press press,
        UndoForThisProcess? undo, UndoDoor? door)
    {
        var plannedRepairs = new List<Planned>();
        foreach (var (_, _, planned) in decided)
        {
            if (planned is not null) plannedRepairs.Add(planned);
        }

        bool landed = false;
        if (plannedRepairs.Count > 0)
        {
            Course course = press.Course;
            // The section is the front page's only when that is the press's
            // only repair; Media belongs to the whole course.
            long? section = plannedRepairs.Count == 1 && plannedRepairs[0].Kind != PlannedKind.Media
                ? plannedRepairs[0].Section
                : null;
            AfterThePressHasDecided?.Invoke();
            try
            {
                var step = new UndoActionStep(new UndoStepMaker("sheet", RepairSiteHealthActionKey),
                    HowITeachSettingsRow.WorkingFolderOf(course.DirectoryPath), course.Code,
                    section: section, holds: "course", undo: undo, door: door);
                byte[] frontPage = FrontPageBytes(course);
                foreach (Planned planned in plannedRepairs)
                {
                    if (planned.Kind == PlannedKind.Media)
                    {
                        step.MakeTree(Path.Combine(course.DirectoryPath, "Media"), new List<string>(), new Dictionary<string, byte[]>());
                    }
                    else if (planned.Kind == PlannedKind.FrontPage)
                    {
                        step.WriteNewFile(Path.Combine(course.SectionDirectory(planned.Section), "index.md"), frontPage);
                    }
                    else
                    {
                        step.MakeTree(course.SectionDirectory(planned.Section), new List<string>(),
                            new Dictionary<string, byte[]> { ["index.md"] = frontPage });
                    }
                }
                step.Make();
                landed = true;
            }
            catch (UndoStepStoppedByATestException)
            {
                throw;
            }
            catch (Exception)
            {
                // Refused, stopped part way or not finished: nothing of the
                // press landed, and every repair it planned reads as failed,
                // which the sheet tells the teacher in today's words.
                landed = false;
            }
        }

        var results = new List<(SiteHealthFinding Finding, Result Result)>();
        foreach (var (finding, result, planned) in decided)
        {
            if (planned is null)
            {
                results.Add((finding, result));
                continue;
            }
            if (!landed)
            {
                results.Add((finding, Result.Failed));
                continue;
            }
            if (planned.Kind == PlannedKind.Media)
            {
                // Not the course+section overload — Media belongs to the whole
                // course, and stamping a section number into the line would
                // name a section the finding may not even be about.
                ActivityTrail.Note(ActivityTrail.Event.FolderProblemRepaired,
                                   press.Course.Code + " · put the Media folder back");
            }
            else
            {
                ActivityTrail.Note(ActivityTrail.Event.FolderProblemRepaired,
                                   "put the front page back", press.Course.Code, planned.Section);
            }
            results.Add((finding, Result.Restored));
        }
        return results;
    }
}

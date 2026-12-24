using Newtonsoft.Json.Linq;
using Plantoir.Core.Catalogs;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// What the New Course wizard offers about keeping a new course for reference
/// (#823; <c>referenceCourses.creating.whenOffered</c>, the mac's
/// <c>ReferenceChoice</c>), as one rule with inputs and an answer.
/// </summary>
public enum ReferenceChoice
{
    /// <summary>Nothing is said: no code yet, a club, or a code with no ready-made pages nobody asked to keep.</summary>
    NotShown,
    /// <summary>The choice, with its caption, and the school year while it is on.</summary>
    Toggle,
    /// <summary>Under the taken-code refusal: a line offering to keep this one for reference, and its button.</summary>
    OfferUnderTheRefusal,
    /// <summary>The sentence that there are no ready-made pages to keep.</summary>
    NoReadyMadePages,
}

/// <summary>
/// Making a NEW course straight onto the Reference Courses shelf (#823, the
/// mac's #572; <c>shared-rules.json → referenceCourses.creating</c>), even when
/// a live course has its code. One path for three doors: the wizard's choice,
/// the offer under the taken-code refusal, and New Reference Course… on the
/// shelf's heading.
///
/// <para>The live course of the same code is never opened, written, backed up
/// or renamed: every write is under the claimed staging folder until one
/// rename puts the finished course at <c>courses/&lt;FOLDER&gt;</c>. Split in two
/// round the setup run, which is <see cref="NewCourseCreator"/>'s:
/// <see cref="Prepare"/> claims and writes the settings,
/// <see cref="Finish"/> decides from how the run ended. Each writes its own
/// failure line; <see cref="Finish"/> gives the claim back last, however it
/// ends.</para>
/// </summary>
public static class ReferenceCreation
{
    // ---- Types ----------------------------------------------------------------

    /// <summary>A course claimed and waiting for setup.</summary>
    public sealed record Prepared(string FolderName, string ShownCode, int? SchoolYear, string CoursesDirectory)
    {
        public string StagingName => ReferenceStaging.StagingName(FolderName);
        public string Staging => Path.Combine(CoursesDirectory, StagingName);

        /// <summary>The group the Group picker chose, still there when the course was begun (#827); null: its school year.</summary>
        public ReferenceShelf.MadeGroup? MadeGroup { get; init; }

        /// <summary>Whether it takes the place of the course already in <c>FolderName</c> (Replace, #826), rather than arriving in a folder of its own.</summary>
        public bool TakesAnothersPlace { get; init; }

        /// <summary>The very folder it takes the place of, when that is known.</summary>
        public ReferenceReplacer.VeryFolder? TakesThePlaceOf { get; init; }

        /// <summary>The number it is given when it is kept beside another of its code (Keep Both, #1002), or null.</summary>
        public int? CopyNumber { get; init; }
    }

    /// <summary>A course that was not made, with the sentence the teacher reads.</summary>
    public sealed class NotMade : Exception
    {
        public NotMade(string sentence) : base(sentence) { }
    }

    // ---- The sentences: referenceCourses.creating.wording -----------------------

    /// <summary>The templates of <c>referenceCourses.creating.wording</c>, by key; each compared with the contract.</summary>
    public static readonly IReadOnlyDictionary<string, string> Wording = new Dictionary<string, string>
    {
        ["toggleLabel"] = "Keep this course for reference",
        ["toggleCaption"] =
            "It goes on the Reference Courses shelf with the ready-made pages written for it, to read and copy from. It is never deployed, and its pages are locked.",
        ["noReadyMadePages"] = "There are no ready-made pages for {code} to keep for reference.",
        ["offerUnderTheRefusal"] = "To add another {code} to read and copy from, keep this one for reference.",
        ["offerButton"] = "Keep for Reference",
        ["createButton"] = "Create Reference Course",
        ["creatingTitle"] = "Creating your reference course",
        ["couldNotBeMade"] = "{code} could not be set up for reference, so nothing was added to the Reference Courses shelf.",
        ["pagesDidNotLand"] = "The ready-made pages for {code} could not be installed, so nothing was added to the Reference Courses shelf.",
        ["stopped"] = "Stopped. Nothing was added to the Reference Courses shelf.",
        ["newReferenceCourseMenuItem"] = "New Reference Course…",
        ["noCode"] = "Enter a course code.",
    };

    /// <summary>A sentence of <see cref="Wording"/> with the code a teacher reads filled in.</summary>
    public static string Say(string key, string code) => Wording[key].Replace("{code}", CourseCodeValidator.Normalize(code));

    // ---- What the wizard asks -----------------------------------------------------

    /// <summary>Which of the four the wizard shows.</summary>
    /// <param name="cameForReference">Whether the wizard was opened from New Reference Course… on the shelf.</param>
    public static ReferenceChoice Offered(string code, bool hasReadyMadePages, bool isClub, bool takenByACourseHere,
        bool keepsForReference, bool cameForReference)
    {
        if (CourseCodeValidator.Normalize(code).Length == 0 || isClub) return ReferenceChoice.NotShown;
        if (hasReadyMadePages)
            return takenByACourseHere && !keepsForReference ? ReferenceChoice.OfferUnderTheRefusal : ReferenceChoice.Toggle;
        return takenByACourseHere || cameForReference ? ReferenceChoice.NoReadyMadePages : ReferenceChoice.NotShown;
    }

    /// <summary>
    /// What the wizard checks of a typed code, live and again at Create
    /// (<c>creating.codeCheck</c>): for an ordinary course the code rule
    /// against every course folder here; for one kept for reference the code
    /// rule with NO existing codes, because a live course of that code is the
    /// point, and nothing of one of that code already on the shelf: the wizard
    /// asks Keep Both, Stop or Replace once its button is pressed (Russell,
    /// 2026-12-23, ruling 82).
    /// </summary>
    public static string? CourseCodeProblem(string typed, IEnumerable<string> existingFolderNames, bool keepsForReference) =>
        CourseCodeValidator.Problem(typed, keepsForReference ? Array.Empty<string>() : existingFolderNames);

    /// <summary>Where the course would go: the group the Group picker chose (#827), or its school year's when it chose none.</summary>
    public static ReferenceShelf.Place PlaceFor(int? schoolYear, ReferenceShelf.MadeGroup? madeGroup) =>
        madeGroup is null ? ReferenceShelf.Place.ForYear(schoolYear) : new ReferenceShelf.Place.Made(madeGroup.Id);

    /// <summary>Whether a course folder here has this code: the refusal the offer sits under.</summary>
    public static bool IsTakenByACourseHere(string typed, IEnumerable<string> existingFolderNames)
    {
        string code = CourseCodeValidator.Normalize(typed);
        return code.Length > 0
            && CourseCodeValidator.Problem(typed, existingFolderNames) == CourseCodeValidator.AlreadyExists(code);
    }

    // ---- The act --------------------------------------------------------------------

    /// <summary>
    /// The settings a course kept for reference is made with
    /// (<c>creating.settingsWritten</c>): the wizard's own, marked, filed and
    /// neutralised BEFORE setup runs, so the hidden folder is a reference
    /// course for the whole of the run.
    /// </summary>
    public static CourseConfiguration SettingsFor(JObject configuration, int? schoolYear)
    {
        var values = (JObject)configuration.DeepClone();
        values["prepopulate_example_content"] = true;
        values["use_skeleton"] = false;
        var settings = CourseConfiguration.FromDictionary(values);
        settings.MarkKeptForReference(schoolYear);
        return settings;
    }

    /// <summary>
    /// Claims the hidden folder and writes the settings into it. Throws
    /// <see cref="NotMade"/>, having written its failure line and left nothing
    /// behind. <paramref name="answer"/> is what the teacher answered when its
    /// name was taken: what lets it past the shelf rule, or null when nothing
    /// was asked, and then a clash is refused.
    /// </summary>
    public static Prepared Prepare(JObject configuration, int? schoolYear, string coursesDirectory,
        IReadOnlyCollection<string> existingFolderNames, IReadOnlyCollection<ReferenceCourse.Shelved> shelved, string? madeGroupId = null,
        ReferenceReplacer.Answer? answer = null)
    {
        string code = CourseCodeValidator.Normalize(configuration["course_code"]?.ToString() ?? "");
        if (code.Length == 0) throw new NotMade(Wording["noCode"]);

        // The group the picker chose, as the shelf says it NOW (#827): one
        // removed in another window since is no longer a choice, and the course
        // goes where its school year puts it.
        ReferenceShelf.MadeGroup? madeGroup = madeGroupId is null
            ? null : ReferenceShelfStore.Read(coursesDirectory).Arrangement.GroupWithId(madeGroupId);

        ReferenceShelf.Place place = PlaceFor(schoolYear, madeGroup);
        if (answer is ReferenceReplacer.Answer.Replace replace)
            return PrepareToReplace(replace, configuration, code, schoolYear, coursesDirectory, shelved, madeGroup);

        // The shelf rule again, at the act: Keep Both is the answer that lets
        // the course in past it, with a number of its own.
        int? copyNumber = null;
        if (answer is ReferenceReplacer.Answer.KeepBoth)
            copyNumber = ReferenceCourse.CopyNumberForAnArrival(code, place, shelved);
        else if (ReferenceCourse.ShelfTrouble(code, place, madeGroup?.Name ?? "", shelved) is { } trouble)
            throw Refused(code, null, trouble);

        string folderName = ReferenceCourse.ProposedFolderName(code, schoolYear, existingFolderNames);
        string destination = Path.Combine(coursesDirectory, folderName);
        if (Directory.Exists(destination) || File.Exists(destination))
            throw Refused(code, folderName, ReferenceCourse.FolderAlreadyThere(folderName));

        // Being made in another window is no refusal: the next free folder
        // name, the Finder's way; the code stays the code.
        var (claim, claimedName) = ReferenceStaging.ClaimTheNextFreeName(coursesDirectory, folderName);
        if (claim.Outcome != ReferenceStaging.Outcome.Claimed)
            throw Refused(code, folderName, Say("couldNotBeMade", code));

        return WithItsSettings(new Prepared(claimedName, code, schoolYear, coursesDirectory) { MadeGroup = madeGroup, CopyNumber = copyNumber }, configuration);
    }

    /// <summary>
    /// The same for a course that takes another's place (#826): claimed under
    /// THAT course's staging name or not at all, and only while it is still
    /// the course in the way (<c>replacing.twoAtOnce</c>).
    /// </summary>
    private static Prepared PrepareToReplace(ReferenceReplacer.Answer.Replace answer, JObject configuration, string code, int? schoolYear, string coursesDirectory,
        IReadOnlyCollection<ReferenceCourse.Shelved> shelved, ReferenceShelf.MadeGroup? madeGroup)
    {
        string folderName = answer.FolderName;
        if (!ReferenceReplacer.IsStillInTheWay(answer, ReferenceCourse.CourseInTheWay(code, PlaceFor(schoolYear, madeGroup), shelved)?.FolderName, coursesDirectory))
            throw Refused(code, folderName, ReferenceReplaceWording.NotTheCourseInTheWay(code));
        var claim = ReferenceStaging.TryClaim(coursesDirectory, folderName, ReferenceReplaceWording.AlreadyBeingReplaced(folderName));
        if (claim.Outcome == ReferenceStaging.Outcome.Refused) throw Refused(code, folderName, claim.Reason ?? "");
        if (claim.Outcome != ReferenceStaging.Outcome.Claimed) throw Refused(code, folderName, Say("couldNotBeMade", code));
        return WithItsSettings(new Prepared(folderName, code, schoolYear, coursesDirectory) { MadeGroup = madeGroup, TakesAnothersPlace = true, TakesThePlaceOf = answer.Folder }, configuration);
    }

    /// <summary>The settings written into the claimed folder; when they cannot be, the claim is given back and the course refused.</summary>
    private static Prepared WithItsSettings(Prepared prepared, JObject configuration)
    {
        string code = prepared.ShownCode;
        try
        {
            var withTheCode = (JObject)configuration.DeepClone();
            withTheCode["course_code"] = code;
            SettingsFor(withTheCode, prepared.SchoolYear).Write(Path.Combine(prepared.Staging, "course_config.json"));
            return prepared;
        }
        catch (Exception)
        {
            TakeAway(prepared);
            throw Refused(code, prepared.FolderName, Say("couldNotBeMade", code));
        }
    }

    /// <summary>
    /// Finishes once setup has ended, or takes everything away again
    /// (<c>creating.sequence</c>). Run it OFF the UI thread: locking a course
    /// is thousands of access rules. <paramref name="stopWasAsked"/> is asked
    /// again just before the course is put in place, so a Cancel pressed while
    /// it was being locked still adds nothing (<c>creating.rule</c> 7).
    /// A course that takes another's place is put there by
    /// <see cref="ReferenceReplacer.Replace"/>, asked of
    /// <paramref name="replaceWorld"/>, which carries its own Undo list.
    /// </summary>
    internal static ReferenceCopier.Made Finish(Prepared prepared, bool setupSucceeded, bool wasStopped, string transcript,
        UndoForThisProcess? undo = null, UndoDoor? door = null, Func<bool>? stopWasAsked = null,
        ReferenceReplacer.World? replaceWorld = null)
    {
        try
        {
            string? problem =
                wasStopped ? Wording["stopped"]
                : !setupSucceeded ? Say("couldNotBeMade", prepared.ShownCode)
                : !PagesLanded(prepared.Staging, transcript) ? Say("pagesDidNotLand", prepared.ShownCode)
                : null;
            if (problem is not null) throw Refused(prepared.ShownCode, prepared.FolderName, problem);

            ReferenceCopier.Made made;
            bool stoppedBeforeItLanded = false;
            try
            {
                var staged = ReferenceCopier.MakeIntoAReferenceCourse(prepared.Staging, prepared.SchoolYear, prepared.CopyNumber);
                stoppedBeforeItLanded = stopWasAsked?.Invoke() == true;
                if (!stoppedBeforeItLanded && !prepared.TakesAnothersPlace)
                {
                    // With its place on the shelf, in the one step (#827).
                    ReferenceShelfStore.LandAsOneStep(prepared.Staging, prepared.FolderName, prepared.MadeGroup?.Id, prepared.CoursesDirectory,
                        new UndoStepMaker("wizard", "newCourse"), undo, door);
                }
                made = staged with { FolderName = prepared.FolderName };
            }
            catch (Exception)
            {
                throw Refused(prepared.ShownCode, prepared.FolderName, Say("couldNotBeMade", prepared.ShownCode));
            }
            if (stoppedBeforeItLanded) throw Refused(prepared.ShownCode, prepared.FolderName, Wording["stopped"]);
            if (prepared.TakesAnothersPlace)
            {
                try
                {
                    ReferenceReplacer.Replace(new ReferenceReplacer.Asked(prepared.FolderName, prepared.ShownCode, ReplacementSource, MadeBy: "wizard", Folder: prepared.TakesThePlaceOf),
                        prepared.Staging, prepared.CoursesDirectory,
                        replaceWorld ?? throw new InvalidOperationException("a replace needs to know what Obsidian has open"), stopWasAsked);
                }
                catch (OperationCanceledException)
                {
                    throw Refused(prepared.ShownCode, prepared.FolderName, Wording["stopped"]);
                }
                catch (ReferenceReplacer.NotReplaced not)
                {
                    // Its own line is written; this one says no course was made, in the same sentence.
                    throw Refused(prepared.ShownCode, prepared.FolderName, not.Message, not.ForTheTrail);
                }
            }
            ActivityTrail.Note(ActivityTrail.Event.CourseCreatedForReference, TrailLine(made, prepared.MadeGroup?.Name));
            return made;
        }
        finally
        {
            // A landed course's staged name is already gone.
            TakeAway(prepared);
        }
    }

    /// <summary>Removes the hidden folder, then gives the claim back, last, so a sweep never lands in between.</summary>
    internal static void TakeAway(Prepared prepared)
    {
        ReferenceStaging.Remove(prepared.Staging);
        ReferenceStaging.GiveBack(prepared.CoursesDirectory, prepared.FolderName);
    }

    /// <summary>Where a course made from the wizard came from, as the replace's trail line says it (the mac's <c>replacementSource</c>).</summary>
    internal const string ReplacementSource = "a new course made from the ready-made pages";

    /// <summary>What setup prints once the ready-made pages are in (<c>setup_course.py</c>'s own line).</summary>
    public const string PagesInstalledMarker = "Example content installed";

    /// <summary>
    /// Whether the ready-made pages are really there: setup said it installed
    /// them, AND a page other than a folder's front page is in the hidden
    /// folder. A locked course without them is worth nothing.
    /// </summary>
    public static bool PagesLanded(string staging, string transcript)
    {
        if (!transcript.Contains(PagesInstalledMarker, StringComparison.Ordinal)) return false;
        try
        {
            foreach (string page in Directory.EnumerateFiles(staging, "*.md", SearchOption.AllDirectories))
            {
                if (string.Equals(Path.GetFileName(page), "index.md", StringComparison.OrdinalIgnoreCase)) continue;
                bool isInAHiddenFolder = Path.GetRelativePath(staging, page).Split('\\', '/').Any(part => part.StartsWith('.'));
                if (!isInAHiddenFolder) return true;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return false;
    }

    // ---- The trail --------------------------------------------------------------------

    /// <summary>The mac's <c>ReferenceCreation.trailLine</c>, word for word.</summary>
    public static string TrailLine(ReferenceCopier.Made made, string? inGroup = null) =>
        $"created {made.ShownCode} for reference as {made.FolderName} — {SchoolYear.Name(made.SchoolYear, ReferenceCourse.NoSchoolYear)}, " +
        $"{(made.SectionCount == 1 ? "1 section" : $"{made.SectionCount} sections")}, from the ready-made pages written for it" +
        (inGroup is null ? "" : $", in the group \"{inGroup}\"");

    /// <summary>The mac's <c>ReferenceCreation.failureTrailLine</c>, word for word: the reason is the sentence the teacher read.</summary>
    public static string FailureTrailLine(string code, string? folderName, string reason) =>
        $"could not create {code} for reference{(folderName is null ? "" : $" as {folderName}")} — {reason}";

    private static NotMade Refused(string code, string? folderName, string sentence, string? forTheTrail = null)
    {
        ActivityTrail.Note(ActivityTrail.Event.CourseCouldNotBeCreatedForReference, FailureTrailLine(code, folderName, forTheTrail ?? sentence));
        return new NotMade(sentence);
    }
}

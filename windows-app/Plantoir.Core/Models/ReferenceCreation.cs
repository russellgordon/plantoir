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
    /// point, and then the shelf rule for the chosen year.
    /// </summary>
    public static string? CourseCodeProblem(string typed, IEnumerable<string> existingFolderNames,
        bool keepsForReference, int? schoolYear, IEnumerable<ReferenceCourse.Shelved> shelved, ReferenceShelf.MadeGroup? madeGroup = null)
    {
        if (!keepsForReference) return CourseCodeValidator.Problem(typed, existingFolderNames);
        return CourseCodeValidator.Problem(typed, Array.Empty<string>())
            ?? ShelfTrouble(typed, schoolYear, shelved, madeGroup);
    }

    /// <summary>The shelf rule for the group the Group picker chose (#827), or for the school year when it chose none.</summary>
    private static string? ShelfTrouble(string code, int? schoolYear, IEnumerable<ReferenceCourse.Shelved> shelved, ReferenceShelf.MadeGroup? madeGroup) =>
        madeGroup is null
            ? ReferenceCourse.ShelfTrouble(code, schoolYear, shelved)
            : ReferenceCourse.ShelfTrouble(code, new ReferenceShelf.Place.Made(madeGroup.Id), madeGroup.Name, shelved);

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
    /// behind.
    /// </summary>
    public static Prepared Prepare(JObject configuration, int? schoolYear, string coursesDirectory,
        IReadOnlyCollection<string> existingFolderNames, IReadOnlyCollection<ReferenceCourse.Shelved> shelved, string? madeGroupId = null)
    {
        string code = CourseCodeValidator.Normalize(configuration["course_code"]?.ToString() ?? "");
        if (code.Length == 0) throw new NotMade(Wording["noCode"]);

        // The group the picker chose, as the shelf says it NOW (#827): one
        // removed in another window since is no longer a choice, and the course
        // goes where its school year puts it.
        ReferenceShelf.MadeGroup? madeGroup = madeGroupId is null
            ? null : ReferenceShelfStore.Read(coursesDirectory).Arrangement.GroupWithId(madeGroupId);

        // The shelf rule again, at the act, so the caption and the act agree.
        if (ShelfTrouble(code, schoolYear, shelved, madeGroup) is { } trouble)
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

        var prepared = new Prepared(claimedName, code, schoolYear, coursesDirectory) { MadeGroup = madeGroup };
        try
        {
            var withTheCode = (JObject)configuration.DeepClone();
            withTheCode["course_code"] = code;
            SettingsFor(withTheCode, schoolYear).Write(Path.Combine(prepared.Staging, "course_config.json"));
            return prepared;
        }
        catch (Exception)
        {
            TakeAway(prepared);
            throw Refused(code, claimedName, Say("couldNotBeMade", code));
        }
    }

    /// <summary>
    /// Finishes once setup has ended, or takes everything away again
    /// (<c>creating.sequence</c>). Run it OFF the UI thread: locking a course
    /// is thousands of access rules. <paramref name="stopWasAsked"/> is asked
    /// again just before the course is put in place, so a Cancel pressed while
    /// it was being locked still adds nothing (<c>creating.rule</c> 7).
    /// </summary>
    internal static ReferenceCopier.Made Finish(Prepared prepared, bool setupSucceeded, bool wasStopped, string transcript,
        UndoForThisProcess? undo = null, UndoDoor? door = null, Func<bool>? stopWasAsked = null)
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
                var staged = ReferenceCopier.MakeIntoAReferenceCourse(prepared.Staging, prepared.SchoolYear);
                stoppedBeforeItLanded = stopWasAsked?.Invoke() == true;
                if (!stoppedBeforeItLanded)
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

    private static NotMade Refused(string code, string? folderName, string sentence)
    {
        ActivityTrail.Note(ActivityTrail.Event.CourseCouldNotBeCreatedForReference, FailureTrailLine(code, folderName, sentence));
        return new NotMade(sentence);
    }
}

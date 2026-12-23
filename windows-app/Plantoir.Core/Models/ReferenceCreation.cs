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
/// Prepare claims and writes the settings,
/// Finish decides from how the run ended. Each writes its own
/// failure line; Finish gives the claim back last, however it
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
    };

    /// <summary>A sentence of <see cref="Wording"/> with the code a teacher reads filled in.</summary>
    public static string Say(string key, string code) => (Wording.TryGetValue(key, out string? said) ? said : "").Replace("{code}", CourseCodeValidator.Normalize(code));

    // ---- What the wizard asks -----------------------------------------------------

    /// <summary>Which of the four the wizard shows.</summary>
    /// <param name="cameForReference">Whether the wizard was opened from New Reference Course… on the shelf.</param>
    public static ReferenceChoice Offered(string code, bool hasReadyMadePages, bool isClub, bool takenByACourseHere,
        bool keepsForReference, bool cameForReference) => ReferenceChoice.NotShown;

    /// <summary>
    /// What the wizard checks of a typed code, live and again at Create
    /// (<c>creating.codeCheck</c>): for an ordinary course the code rule
    /// against every course folder here; for one kept for reference the code
    /// rule with NO existing codes, because a live course of that code is the
    /// point, and then the shelf rule for the chosen year.
    /// </summary>
    public static string? CourseCodeProblem(string typed, IEnumerable<string> existingFolderNames,
        bool keepsForReference, int? schoolYear, IEnumerable<ReferenceCourse.Shelved> shelved) => CourseCodeValidator.Problem(typed, existingFolderNames);

    /// <summary>Whether a course folder here has this code: the refusal the offer sits under.</summary>
    public static bool IsTakenByACourseHere(string typed, IEnumerable<string> existingFolderNames) => false;

    // ---- The act --------------------------------------------------------------------

    /// <summary>
    /// The settings a course kept for reference is made with
    /// (<c>creating.settingsWritten</c>): the wizard's own, marked, filed and
    /// neutralised BEFORE setup runs, so the hidden folder is a reference
    /// course for the whole of the run.
    /// </summary>
    public static CourseConfiguration SettingsFor(JObject configuration, int? schoolYear) => CourseConfiguration.FromDictionary(configuration);

    /// <summary>What setup prints once the ready-made pages are in (<c>setup_course.py</c>'s own line).</summary>
    public const string PagesInstalledMarker = "Example content installed";

    /// <summary>
    /// Whether the ready-made pages are really there: setup said it installed
    /// them, AND a page other than a folder's front page is in the hidden
    /// folder. A locked course without them is worth nothing.
    /// </summary>
    public static bool PagesLanded(string staging, string transcript) => false;
}

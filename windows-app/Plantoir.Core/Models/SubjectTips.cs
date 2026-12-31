using Plantoir.Core.Catalogs;

namespace Plantoir.Core.Models;

/// <summary>What a window has selected, as far as a subject tip's place asks (<c>tips.subjectTips.place.given</c>).</summary>
public enum SubjectTipSelection
{
    /// <summary>A section of the course.</summary>
    Section,
    /// <summary>The course itself, its settings shown.</summary>
    CourseSettings,
    /// <summary>The course itself, its Planning tab shown.</summary>
    CoursePlanning,
}

/// <summary>
/// What decides whether a subject tip's place is ready in a window
/// (<c>tips.subjectTips.place</c>). <paramref name="CourseCode"/> is
/// <c>course_code</c> in the course's settings, never the folder's name.
/// </summary>
public sealed record SubjectTipPlace(string CourseCode, ClassPageScheme Scheme, bool KeptForReference, string Locale,
                                     SubjectTipSelection Selected, bool ObsidianIsInstalled);

/// <summary>
/// The tips that suit the subject of a course (#1194, rulings 235.1 to 235.5):
/// their words, which course gets which, and when the place of one is ready.
/// Plain functions, the Windows reading of <c>contracts/shared-rules.json</c> →
/// <c>tips.subjectTips</c>. When one comes is <see cref="TipRules.ToShow"/>.
/// </summary>
public static class SubjectTips
{
    private const string ShowHow = "Show How in Help";

    /// <summary>The one tip at Language and region in the course's settings; the others are at Open in Obsidian.</summary>
    private const string AtLanguageAndRegion = "showDatesInFrench";

    /// <summary>Every subject tip, in the contract's order, those that wait for their feature included.</summary>
    public static readonly IReadOnlyList<Tip> All =
    [
        new("showAStatisticalPlot", TipAudience.Subject,
            "Show a statistical plot",
            "Type your data in a block in Obsidian, and the class website draws a histogram, a box plot or a dot plot.",
            Button: ShowHow, ButtonOpensHelpPage: "statistical-plots"),
        new("addAGeoGebraSketch", TipAudience.Subject,
            "Add a GeoGebra sketch",
            "Name a sketch in a block in Obsidian, and students can move it on the class website.",
            Button: ShowHow, ButtonOpensHelpPage: "geogebra"),
        new("writeChemicalFormulas", TipAudience.Subject,
            "Write chemical formulas",
            "Type $\\ce{H2O}$ in Obsidian, and students see H₂O.",
            Button: ShowHow, ButtonOpensHelpPage: "notation"),
        new("addAScienceSimulation", TipAudience.Subject,
            "Add a science simulation",
            "Name a PhET simulation in a block in Obsidian, and students can use it on the class website.",
            Button: ShowHow, ButtonOpensHelpPage: "phet"),
        new("letStudentsRunAProgram", TipAudience.Subject,
            "Let students run a program",
            "In Obsidian, add one setting to the page and the word run to a Python or Swift program. Students can then run it on the class website.",
            Button: ShowHow, ButtonOpensHelpPage: "code"),
        new("letStudentsChangeACircuit", TipAudience.Subject,
            "Let students change a circuit",
            "Put a circuit in a block in Obsidian, and students can change it on the class website.",
            Button: ShowHow, ButtonOpensHelpPage: "circuits", WaitsFor: "#487"),
        new("showA3DModel", TipAudience.Subject,
            "Show a 3D model",
            "Add the model’s file to the course and name it on a page. On the class website, students can turn it around.",
            Button: ShowHow, ButtonOpensHelpPage: "models-3d"),
        new("writeMusicStudentsCanHear", TipAudience.Subject,
            "Write music students can hear",
            "Type a tune in a block in Obsidian. On the class website, students see the notes and can press Play.",
            Button: ShowHow, ButtonOpensHelpPage: "music-notation", WaitsFor: "#679"),
        new("putAVideoOnAPage", TipAudience.Subject,
            "Put a video on a page",
            "In Obsidian, write a YouTube or Vimeo address the way you write a picture. Students see the video’s player.",
            Button: ShowHow, ButtonOpensHelpPage: "videos"),
        new("drawATimeline", TipAudience.Subject,
            "Draw a timeline",
            "Type dates and events in a block in Obsidian, and the class website draws the timeline.",
            Button: ShowHow, ButtonOpensHelpPage: "diagrams-from-text"),
        new("showDatesInFrench", TipAudience.Subject,
            "Show dates in French",
            "Choose French for Language and region. It is used for dates and the words on your website’s own pages.",
            Button: ShowHow, ButtonOpensHelpPage: "course-settings"),
    ];

    /// <summary>Which tip an Ontario course gets, by the first three letters of a code known whole.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Ontario =
        new Dictionary<string, IReadOnlyList<string>>
        {
            ["showAStatisticalPlot"] =
            [
                "MDM",
            ],
            ["addAGeoGebraSketch"] =
            [
                "MAP", "MBF", "MCF", "MCR", "MCT", "MCV", "MEL", "MFM", "MHF", "MPM",
                "MTH",
            ],
            ["writeChemicalFormulas"] =
            [
                "SCH",
            ],
            ["addAScienceSimulation"] =
            [
                "SBI", "SES", "SNC", "SPH", "SVN",
            ],
            ["letStudentsRunAProgram"] =
            [
                "ICD", "ICS",
            ],
            ["letStudentsChangeACircuit"] =
            [
                "TEI", "TEJ", "TEL", "TER",
            ],
            ["showA3DModel"] =
            [
                "TDA", "TDJ", "TDM", "TDP", "TDR", "TDV", "TMC", "TMI", "TMJ", "TMM",
                "TMO", "TMP", "TMR", "TMS", "TMT", "TMW", "TMY", "ZTP",
            ],
            ["writeMusicStudentsCanHear"] =
            [
                "AMB", "AMC", "AMD", "AME", "AMG", "AMH", "AMI", "AMJ", "AMK", "AMM",
                "AMO", "AMP", "AMQ", "AMR", "AMS", "AMT", "AMU", "AMV", "AMW", "AMX",
            ],
            ["putAVideoOnAPage"] =
            [
                "ADA", "ADB", "ADC", "ADD", "ADF", "ADG", "ADP", "ADT", "ADV", "ASM",
                "ATB", "ATC", "ATD", "ATE", "ATF", "ATG", "ATH", "ATI", "ATJ", "ATK",
                "ATL", "ATM", "ATN", "ATO", "ATP", "ATR", "ATS", "ATT", "ATU", "ATW",
                "ATX", "ATZ", "PAD", "PAF", "PAI", "PAL", "PAQ", "PAR", "PLF", "PPF",
                "PPL", "PPM", "PPZ", "PSK",
            ],
            ["drawATimeline"] =
            [
                "CHA", "CHC", "CHE", "CHF", "CHI", "CHM", "CHT", "CHW", "CHY",
            ],
            ["showDatesInFrench"] =
            [
                "CCL", "FAE", "FAF", "FCF", "FEF", "FFM", "FIF", "FLC", "FLO", "FRA",
                "FRL", "FSF",
            ],
        };

    /// <summary>Which tip a British Columbia course gets, by its whole code: those codes' letters mean other things.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> BritishColumbia =
        new Dictionary<string, IReadOnlyList<string>>
        {
            ["showAStatisticalPlot"] =
            [
                "MSTAT12",
            ],
            ["addAGeoGebraSketch"] =
            [
                "MMA--09", "MFMP-10", "MWPM-10", "MFOM-11", "MHOM-11", "MPREC11", "MWPM-11", "MAPM-12", "MCALC12", "MFOM-12",
                "MGEOM12", "MPREC12",
            ],
            ["writeChemicalFormulas"] =
            [
                "MCH--11", "MCH--12",
            ],
            ["addAScienceSimulation"] =
            [
                "MSC--09", "MSC--10", "MESC-11", "MLFSC11", "MPH--11", "MATSC12", "MGEOL12", "MPH--12",
            ],
            ["letStudentsRunAProgram"] =
            [
                "MADCS10", "MCST-10", "MCMPR11", "MMACS11", "MCMPR12", "MMACS12",
            ],
            ["letStudentsChangeACircuit"] =
            [
                "MADER09", "MTEAR10", "MTEK-11", "MTEL-11", "MTROB11", "MTEK-12", "MTEL-12", "MTMEC12", "MTROB12",
            ],
            ["showA3DModel"] =
            [
                "MADDR09", "MADM-09", "MTDRF10", "MTMET10", "MENR-11", "MTDRF11", "MTMET11", "MENR-12", "MTDRF12", "MTICD12",
                "MTMCW12", "MTMET12",
            ],
            ["drawATimeline"] =
            [
                "MWH-12",
            ],
        };

    /// <summary>
    /// The id of the tip for a course code; null for none
    /// (<c>whichCourse.rule</c>). The whole code has to be known: BAND begins
    /// like a business course, and a tip for the wrong subject is worse than none.
    /// </summary>
    public static string? IdFor(string courseCode)
    {
        string code = CourseCodeValidator.Normalize(courseCode);
        if (CourseCatalog.BritishColumbiaCodes.Contains(code)) return RowHolding(code, BritishColumbia);
        return IsOntarioCourse(code) ? RowHolding(code[..3], Ontario) : null;
    }

    /// <summary>
    /// The id of the subject tip whose place is ready in a window; null for
    /// none (<c>place.rule</c>). Never for a club or a course kept for
    /// reference, nor for a tip that waits for its feature.
    /// </summary>
    /// <param name="tips">The tips to choose from: <see cref="All"/>, unless a test says otherwise.</param>
    public static string? PlaceReady(SubjectTipPlace place, IReadOnlyList<Tip>? tips = null)
    {
        if (place.Scheme == ClassPageScheme.Numbered || place.KeptForReference) return null;
        if (IdFor(place.CourseCode) is not { } id) return null;
        if ((tips ?? All).Single(tip => tip.Id == id).WaitsFor is not null) return null;
        bool isReady = id == AtLanguageAndRegion
            ? place.Selected == SubjectTipSelection.CourseSettings && !IsFrench(place.Locale)
            : place.Selected == SubjectTipSelection.Section && place.ObsidianIsInstalled;
        return isReady ? id : null;
    }

    /// <summary>
    /// The id of the subject tip whose control is in this window, ready or not;
    /// null for none. Not asked: whether Obsidian is installed, and whether the
    /// course is in French already, since choosing French is using that tip's
    /// feature and does not take its place away.
    /// </summary>
    public static string? WithItsControlHere(SubjectTipPlace place, IReadOnlyList<Tip>? tips = null) =>
        PlaceReady(place with { ObsidianIsInstalled = true, Locale = "en-US" }, tips);

    /// <summary>What the course <paramref name="course"/> gives a window that has it selected so.</summary>
    public static SubjectTipPlace PlaceOf(Course course, SubjectTipSelection selected, bool obsidianIsInstalled) =>
        new(course.Configuration.CourseCode, course.Configuration.Naming.Scheme, ReferenceCourse.IsKeptForReference(course),
            course.Configuration.Locale, selected, obsidianIsInstalled);

    /// <summary>Whether this Language and region is French.</summary>
    public static bool IsFrench(string locale) => locale.StartsWith("fr", StringComparison.OrdinalIgnoreCase);

    /// <summary>A code of Ontario's list, or one with a school's ending: ONE letter or number after it (ruling 127).</summary>
    private static bool IsOntarioCourse(string code)
    {
        if (CourseCatalog.OntarioCodes.Contains(code)) return true;
        return code.Length > 1 && char.IsAsciiLetterOrDigit(code[^1]) && CourseCatalog.OntarioCodes.Contains(code[..^1]);
    }

    private static string? RowHolding(string code, IReadOnlyDictionary<string, IReadOnlyList<string>> table) =>
        table.Where(row => row.Value.Contains(code)).Select(row => row.Key).FirstOrDefault();
}

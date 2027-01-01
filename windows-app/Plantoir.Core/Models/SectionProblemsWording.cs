using System;
using System.Collections.Generic;
using Plantoir.Core.Assist;

namespace Plantoir.Core.Models;

/// <summary>
/// Every sentence the Problems tab, its marker and its line in the band say (#734).
/// </summary>
/// <remarks>
/// <para>Retyped from <c>contracts/shared-rules.json</c> →
/// <c>sectionProblems.words</c> and <c>sectionProblems.kinds</c> (each kind's
/// <c>label</c> and <c>scope</c>), and pinned against them key by key by
/// <c>SectionProblemsContractTests</c> — one constant per word, its name the
/// key with a capital, the arrangement <c>LinksChecklistWording</c> uses. A
/// word with a <c>{placeholder}</c> is kept as its template and filled by
/// <see cref="Fill"/>, in one pass. The ROWS' own words are not here: the
/// shared Python writes them into the record, worded by the folder problem's
/// own makers.</para>
///
/// <para>Close and Not Now are not here either: they are
/// <see cref="SiteHealthRepair.CloseTitle"/>'s, as on every folder-problem
/// dialog.</para>
/// </remarks>
public static class SectionProblemsWording
{
    // ---- The tabs

    public const string TabWebsite = "Website";
    public const string TabProblems = "Problems";

    // ---- The table

    public const string ColumnIncluded = "Include";
    public const string ColumnKind = "Kind";
    public const string ColumnPage = "Page";
    public const string ColumnProblem = "Problem";
    public const string ColumnFirstFound = "First found";
    public const string ColumnLastFound = "Last found";
    public const string WholeSection = "Whole section";
    public const string WholeCourse = "Whole course";
    public const string Intro = "What the last preview, deploy or check of {course} Section {section} found. A problem leaves this list when Plantoir no longer finds it.";
    public const string FixedInTheSource = "Fixed on the page — preview or deploy this section to update it.";

    // ---- The band (#991)

    public const string BandOne = "A new problem in {course} Section {section}.";
    public const string BandSeveral = "{count} new problems in {course} Section {section}.";
    public const string Show = "Show";
    public const string Dismiss = "Dismiss";

    /// <summary>What Narrator calls a line's Dismiss (#991): the button's word, then the line it answers, since two can show at once.</summary>
    public static string DismissNamed(string line) => $"{Dismiss}: {line}";

    // ---- The marker

    public const string MarkerHelp = "The last preview, deploy or check of this section found problems. Open its Problems tab to see them.";

    // ---- Kinds

    /// <summary><c>sectionProblems.kinds</c> → each kind's <c>label</c>.</summary>
    public static readonly IReadOnlyDictionary<string, string> KindLabels = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["curriculumCoverageFoundNothing"] = "Curriculum map",
        ["courseTeachesNothing"] = "Curriculum map",
        ["mediaFolderMissing"] = "Media folder",
        ["sectionIndexMissing"] = "Front page",
        ["handWrittenCoveragePage"] = "Curriculum map",
        ["noGradedFolders"] = "Curriculum map",
        ["pageSettingsUnreadable"] = "Page settings",
        ["linksIntoHiddenPages"] = "Link to a hidden page",
        ["printPdfNotFound"] = "Handout",
        ["figuresCouldNotBeDrawn"] = "Diagram, graph or plot",
        ["swiftCouldNotBePrepared"] = "Swift program",
        ["quizzesNotReady"] = "Self-check question",
        ["runnableCodeShownAsPlainCode"] = "Runnable code",
        ["quizzesReadDifferently"] = "Self-check question",
        ["geogebraSketchesNotReady"] = "GeoGebra sketch",
        ["phetSimulationsNotReady"] = "Science simulation",
        ["musicTunesNotRight"] = "Music",
        ["circuitsNotReady"] = "Circuit",
        ["filesTooLargeForCloudflare"] = "File too large",
        ["modelsNotReady"] = "3D model",
        ["sketchNotOpenOnTheWebsite"] = "GeoGebra sketch",
        ["sketchLineNotUnderstood"] = "GeoGebra sketch",
        ["simulationNotStartedOnTheWebsite"] = "Science simulation",
        ["codeNotStartedOnTheWebsite"] = "Runnable code",
        ["diagramNotDrawnOnTheWebsite"] = "Diagram, graph or plot",
        ["graphNotDrawnOnTheWebsite"] = "Diagram, graph or plot",
        ["questionNotAnsweredOnTheWebsite"] = "Self-check question",
        ["mathematicsNotShownOnTheWebsite"] = "Mathematics",
        ["pictureMissingOnTheWebsite"] = "Picture",
        ["videoNotLoadedOnTheWebsite"] = "Video",
        ["modelNotOpenOnTheWebsite"] = "3D model",
        ["tuneNotPlayedOnTheWebsite"] = "Music",
    };

    /// <summary><c>sectionProblems.kinds</c> → each kind's <c>scope</c>.</summary>
    public static readonly IReadOnlyDictionary<string, string> KindScopes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["curriculumCoverageFoundNothing"] = "section",
        ["courseTeachesNothing"] = "section",
        ["mediaFolderMissing"] = "course",
        ["sectionIndexMissing"] = "section",
        ["handWrittenCoveragePage"] = "section",
        ["noGradedFolders"] = "section",
        ["pageSettingsUnreadable"] = "page",
        ["linksIntoHiddenPages"] = "page",
        ["printPdfNotFound"] = "page",
        ["figuresCouldNotBeDrawn"] = "page",
        ["swiftCouldNotBePrepared"] = "page",
        ["quizzesNotReady"] = "page",
        ["runnableCodeShownAsPlainCode"] = "page",
        ["quizzesReadDifferently"] = "page",
        ["geogebraSketchesNotReady"] = "page",
        ["phetSimulationsNotReady"] = "page",
        ["musicTunesNotRight"] = "page",
        ["circuitsNotReady"] = "page",
        ["filesTooLargeForCloudflare"] = "section",
        ["modelsNotReady"] = "page",
        ["sketchNotOpenOnTheWebsite"] = "page",
        ["sketchLineNotUnderstood"] = "page",
        ["simulationNotStartedOnTheWebsite"] = "page",
        ["codeNotStartedOnTheWebsite"] = "page",
        ["diagramNotDrawnOnTheWebsite"] = "page",
        ["graphNotDrawnOnTheWebsite"] = "page",
        ["questionNotAnsweredOnTheWebsite"] = "page",
        ["mathematicsNotShownOnTheWebsite"] = "page",
        ["pictureMissingOnTheWebsite"] = "page",
        ["videoNotLoadedOnTheWebsite"] = "page",
        ["modelNotOpenOnTheWebsite"] = "page",
        ["tuneNotPlayedOnTheWebsite"] = "page",
    };

    /// <summary>
    /// Fills every <c>{name}</c> in ONE pass, so a value that itself holds a
    /// brace — a course name, a TeX error inside a row — is never read as a
    /// placeholder.
    /// </summary>
    public static string Fill(string template, IReadOnlyDictionary<string, string> values)
    {
        var made = new System.Text.StringBuilder();
        int i = 0;
        while (i < template.Length)
        {
            if (template[i] == '{')
            {
                int end = template.IndexOf('}', i + 1);
                if (end > i && values.TryGetValue(template[(i + 1)..end], out var value))
                {
                    made.Append(value);
                    i = end + 1;
                    continue;
                }
            }
            made.Append(template[i]);
            i++;
        }
        return made.ToString();
    }

    /// <summary>A kind's label; a kind this app does not know yet reads as its name rather than as nothing.</summary>
    public static string LabelOfKind(string kind) => KindLabels.TryGetValue(kind, out var label) ? label : kind;

    /// <summary>Whether a page is the front page of <paramref name="section"/> itself; an index inside another folder is not.</summary>
    private static bool IsTheFrontPage(string page, int section) =>
        page == $"section{section.ToString(System.Globalization.CultureInfo.InvariantCulture)}/index";

    /// <summary>
    /// What the Page column shows for a row of <paramref name="section"/>'s
    /// record: the section's own front page by its name
    /// (<c>sectionProblems.theFrontPage</c>, ruling 274.5), any other page by
    /// its place in the course folder.
    /// </summary>
    public static string PageColumn(SectionProblemRow row, int section)
    {
        if (IsTheFrontPage(row.Page, section)) return SaveThatStopped.FrontPage;
        if (row.Page.Length > 0) return row.Page;
        return KindScopes.TryGetValue(row.Kind, out var scope) && scope == "course" ? WholeCourse : WholeSection;
    }

    /// <summary>The words above the table.</summary>
    public static string IntroFor(string course, int section) =>
        Fill(Intro, new Dictionary<string, string> { ["course"] = course, ["section"] = section.ToString() });

    /// <summary>The band's line about new problems (<c>sectionProblems.band</c>, #991), or null for none.</summary>
    public static string? BandLine(int newCount, string course, int section) =>
        newCount <= 0 ? null
        : Fill(newCount == 1 ? BandOne : BandSeveral, new Dictionary<string, string>
        {
            ["count"] = newCount.ToString(), ["course"] = course, ["section"] = section.ToString(),
        });

    /// <summary>
    /// What the Problem column says: the contract's sentence for a row fixed
    /// in the source, else the row's item, else its sentence (a row with no
    /// page has no item).
    /// </summary>
    public static string ProblemColumn(SectionProblemRow row, SectionProblemsRules.RowState state) =>
        state == SectionProblemsRules.RowState.FixedInTheSource ? FixedInTheSource
        : row.Item.Length > 0 ? row.Item
        : row.Sentence;

    /// <summary>
    /// A row's name as Narrator reads it, in the order ruled on #777: the kind
    /// of problem, the page's title, what is wrong, and the page's path LAST,
    /// kept because two pages can share a title. The record holds the page's
    /// place and no title, so the title here is the last part of the place.
    /// The item's own words name the page by its whole path; here they name it
    /// by its title, and are left out when they say nothing else. The section's
    /// own front page has a name for a title, "Front page" (ruling 274.5), and
    /// its item begins with it, so there the title is not said before it.
    /// </summary>
    public static string SpokenName(SectionProblemRow row, SectionProblemsRules.RowState state, int section)
    {
        string kind = LabelOfKind(row.Kind);
        string said = ProblemColumn(row, state);
        if (row.Page.Length == 0) return $"{kind}, {PageColumn(row, section)}, {said}";
        bool isTheFrontPage = IsTheFrontPage(row.Page, section);
        if (isTheFrontPage && said.StartsWith(SaveThatStopped.FrontPage, StringComparison.Ordinal)) return $"{kind}, {said}, {row.Page}";
        string title = isTheFrontPage ? SaveThatStopped.FrontPage : row.Page[(row.Page.LastIndexOf('/') + 1)..];
        string wrong = said.Replace(row.Page, title, StringComparison.Ordinal);
        var parts = new List<string> { kind, title };
        if (wrong != title && wrong != $"“{title}”") parts.Add(wrong);
        if (title != row.Page) parts.Add(row.Page);
        return string.Join(", ", parts);
    }

    /// <summary>The whole of what the folder problem says — the row's tooltip and its help text.</summary>
    public static string Help(SectionProblemRow row) =>
        row.Detail.Length == 0 ? row.Sentence : row.Sentence + "\n\n" + row.Detail;
}

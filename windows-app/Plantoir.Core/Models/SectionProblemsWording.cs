using System;
using System.Collections.Generic;
using System.Linq;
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
/// shared Python writes them into the record, short name and explanation
/// alike (<c>problemParts</c>), and this app shows them as they are.</para>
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
    public const string WholeSection = "Whole section";
    public const string WholeCourse = "Whole course";
    public const string Intro = "What the last preview, deploy or check of {course} Section {section} found. A problem leaves this list when Plantoir no longer finds it.";
    public const string FixedInTheSource = "Fixed on the page — preview or deploy this section to update it.";

    // ---- A problem in parts (sectionProblems.problemParts, #1235)

    /// <summary><c>problemParts.lastFound</c>: the explanation's last line.</summary>
    public const string LastFound = "Last found {when}";

    /// <summary><c>problemParts.line.line</c>: a short name with its line. The shared Python adds it to its own rows; it is here for the website check's.</summary>
    public const string NameWithItsLine = "{name}, line {line}";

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
    /// in the source, else the row's short name with its line (ruling 306.1).
    /// A row an earlier Plantoir wrote has no name, and says its item, or its
    /// sentence when it has no page (<c>problemParts.note</c>).
    /// </summary>
    public static string ProblemColumn(SectionProblemRow row, SectionProblemsRules.RowState state) =>
        state == SectionProblemsRules.RowState.FixedInTheSource ? FixedInTheSource
        : row.Name.Length > 0 ? row.Name
        : row.Item.Length > 0 ? row.Item
        : row.Sentence;

    /// <summary>
    /// A row's name as Narrator reads it, in the order ruled on #777: the kind
    /// of problem, the page's title, what is wrong, and the page's path LAST,
    /// kept because two pages can share a title. The record holds the page's
    /// place and no title, so the title here is the last part of the place;
    /// the section's own front page has a name for a title, "Front page"
    /// (ruling 274.5). When another row has its kind's words and its page, the
    /// path is followed by where on the page it is (", sketch 2", #1271).
    /// </summary>
    public static string SpokenName(SectionProblemRow row, SectionProblemsRules.RowState state, int section, bool anotherHasItsKindAndPage = false)
    {
        string kind = LabelOfKind(row.Kind);
        string said = ProblemColumn(row, state);
        string where = anotherHasItsKindAndPage ? WhereOnThePage(row, section) : "";
        if (row.Page.Length == 0) return $"{kind}, {PageColumn(row, section)}, {said}{where}";
        string title = IsTheFrontPage(row.Page, section) ? SaveThatStopped.FrontPage : row.Page[(row.Page.LastIndexOf('/') + 1)..];
        return title == row.Page ? $"{kind}, {title}, {said}{where}" : $"{kind}, {title}, {said}, {row.Page}{where}";
    }

    /// <summary>What a row's place adds to its page (", sketch 2, line 9"): a place begins with the page as the Page column says it.</summary>
    private static string WhereOnThePage(SectionProblemRow row, int section)
    {
        string place = ExplanationOf(row, section).Place, page = PageColumn(row, section);
        return place.StartsWith(page, StringComparison.Ordinal) ? place[page.Length..] : ", " + place;
    }

    /// <summary>
    /// What a row's box and repair button call their row: its kind and page;
    /// and when another row has both the same, its kind, its whole place
    /// ("Unit 1/Circles, sketch 2") and what is wrong, because two rows can
    /// have the same short name.
    /// </summary>
    public static string NameOfTheRow(SectionProblemRow row, SectionProblemsRules.RowState state, int section, bool anotherHasItsKindAndPage) =>
        anotherHasItsKindAndPage
            ? $"{LabelOfKind(row.Kind)}, {ExplanationOf(row, section).Place}, {ProblemColumn(row, state)}"
            : $"{LabelOfKind(row.Kind)}, {PageColumn(row, section)}";

    /// <summary>What a screen reader is given of one row: the row's own name, and what its box and repair button call it.</summary>
    public sealed record RowNames(string Row, string Controls);

    /// <summary>
    /// The names of a list's rows, in the list's order, no two alike (#1271):
    /// rows are counted by their kind's WORDS and their page, as the Mac counts
    /// them (<c>ProblemsTableView.tableRows</c>), because several kinds have
    /// one label. Rows still alike (two files too large for Cloudflare Pages,
    /// which have no page) are followed by what went wrong, which names the
    /// thing at fault.
    /// </summary>
    public static IReadOnlyList<RowNames> NamesOfTheRows(
        IReadOnlyList<SectionProblemRow> rows, IReadOnlyList<SectionProblemsRules.RowState> states, int section)
    {
        var kindsAndPages = rows.Select(row => (LabelOfKind(row.Kind), PageColumn(row, section))).ToList();
        var shared = SaidMoreThanOnce(kindsAndPages);
        var names = rows.Select((row, index) => new RowNames(
            SpokenName(row, states[index], section, shared.Contains(kindsAndPages[index])),
            NameOfTheRow(row, states[index], section, shared.Contains(kindsAndPages[index])))).ToList();
        var rowsAlike = SaidMoreThanOnce(names.Select(name => name.Row));
        var controlsAlike = SaidMoreThanOnce(names.Select(name => name.Controls));
        return names.Select((name, index) =>
        {
            string wentWrong = ExplanationOf(rows[index], section).WhatWentWrong;
            return new RowNames(rowsAlike.Contains(name.Row) ? $"{name.Row}, {wentWrong}" : name.Row,
                                controlsAlike.Contains(name.Controls) ? $"{name.Controls}, {wentWrong}" : name.Controls);
        }).ToList();
    }

    private static HashSet<T> SaidMoreThanOnce<T>(IEnumerable<T> said) =>
        said.GroupBy(one => one).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();

    // ---- The explanation under the list (#1235, rulings 306 and 313.4)

    /// <summary>What stands under the list for the chosen row: a bold sentence, the grey line, then a paragraph each.</summary>
    public sealed record Explanation(string WhatWentWrong, string Place, IReadOnlyList<string> Paragraphs);

    /// <summary>
    /// A row's explanation: its parts as the record has them, the likely cause
    /// left out when there is none. A row an earlier Plantoir wrote has no
    /// parts, and is explained by its sentence and detail
    /// (<c>problemParts.note</c>).
    /// </summary>
    public static Explanation ExplanationOf(SectionProblemRow row, int section)
    {
        bool hasParts = row.WhatWentWrong.Length > 0;
        var paragraphs = hasParts ? new[] { row.LikelyCause, row.WhatToDo } : new[] { row.Detail };
        return new Explanation(hasParts ? row.WhatWentWrong : row.Sentence,
                               hasParts ? row.Place : PageColumn(row, section),
                               paragraphs.Where(paragraph => paragraph.Length > 0).ToList());
    }

    /// <summary>The explanation's last line (ruling 306.3), its date as the First found column writes one.</summary>
    public static string LastFoundOn(string when) => Fill(LastFound, new Dictionary<string, string> { ["when"] = when });

    /// <summary>The explanation as Narrator reads it: its lines in the order shown, the two that are no sentence closed with a full stop.</summary>
    public static string SpokenExplanation(Explanation explanation, string when)
    {
        var lines = new List<string> { explanation.WhatWentWrong, explanation.Place + "." };
        lines.AddRange(explanation.Paragraphs);
        if (when.Length > 0) lines.Add(LastFoundOn(when) + ".");
        return string.Join(" ", lines);
    }

    /// <summary>What Edit ▸ Copy copies of a row (<c>problemParts.copied</c>, ruling 306.4): the place, which begins with the page, then every paragraph, an empty line between them.</summary>
    public static string Copied(SectionProblemRow row, int section)
    {
        var explanation = ExplanationOf(row, section);
        return string.Join("\n\n", new[] { explanation.Place, explanation.WhatWentWrong }.Concat(explanation.Paragraphs));
    }
}

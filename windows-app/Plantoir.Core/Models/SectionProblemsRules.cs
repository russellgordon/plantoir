using System;
using System.Collections.Generic;
using System.Linq;

namespace Plantoir.Core.Models;

/// <summary>
/// What a row of a section's Problems record says, whether the section's
/// sidebar row is marked, and when the alert is raised — as pure functions
/// (#734, the mac's <c>SectionProblemsRules.swift</c>). Each is
/// <c>contracts/shared-rules.json</c> → <c>sectionProblems</c>
/// (<c>rowState</c>, <c>sectionMarker</c>, <c>alert</c>), whose cases
/// <c>SectionProblemsContractTests</c> runs here as the mac runs them.
/// </summary>
public static class SectionProblemsRules
{
    /// <summary>What a row is showing.</summary>
    public enum RowState
    {
        /// <summary>Found by this section's last build.</summary>
        Current,

        /// <summary>
        /// Shown gone by a later build of ANOTHER section that shares the page
        /// — still this section's problem until its own next build, because its
        /// deployed site still carries the page (#717 ruling 11).
        /// </summary>
        FixedInTheSource,
    }

    /// <summary>The contract's spelling of a state (<c>rowState.cases[].expect</c>).</summary>
    public static string ContractName(RowState state) =>
        state == RowState.FixedInTheSource ? "fixedInTheSource" : "current";

    /// <summary><c>rowState.clearsAcrossSections</c>: the kinds that depend on the page alone. Pinned by the contract tests.</summary>
    public static readonly IReadOnlySet<string> ClearsAcrossSections = new HashSet<string>(StringComparer.Ordinal)
    {
        "pageSettingsUnreadable",
        "printPdfNotFound",
        "figuresCouldNotBeDrawn",
        "swiftCouldNotBePrepared",
        "quizzesNotReady",
        "runnableCodeShownAsPlainCode",
        "quizzesReadDifferently",
        "geogebraSketchesNotReady",
        "phetSimulationsNotReady",
        "musicTunesNotRight",
        "modelsNotReady",
        "circuitsNotReady",
    };

    /// <summary><c>rowState.notAboutThePage</c>: reasons that say something about the machine, not the page.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> NotAboutThePage =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            ["figuresCouldNotBeDrawn"] = new HashSet<string>(StringComparer.Ordinal) { "tookTooLong", "engineMissing", "graphEngineMissing", "drawingEnded" },
            ["swiftCouldNotBePrepared"] = new HashSet<string>(StringComparer.Ordinal) { "notCompiled", "notDownloaded", "noRoom" },
            ["geogebraSketchesNotReady"] = new HashSet<string>(StringComparer.Ordinal) { "materialCouldNotBeFetched", "engineMissing" },
            ["musicTunesNotRight"] = new HashSet<string>(StringComparer.Ordinal) { "engineMissing", "drawingStopped" },
            ["modelsNotReady"] = new HashSet<string>(StringComparer.Ordinal) { "viewerMissing" },
            ["circuitsNotReady"] = new HashSet<string>(StringComparer.Ordinal) { "engineMissing" },
        };

    /// <summary>The kinds only the site says (<c>sectionProblems.kinds</c> → <c>from: site</c>).</summary>
    public static readonly IReadOnlySet<string> SaidByTheSite = new HashSet<string>(StringComparer.Ordinal)
    {
        "runnableCodeShownAsPlainCode",
        "quizzesReadDifferently",
    };

    /// <summary><c>hiddenSince.kinds</c>: the kinds that are no problem on a page students cannot see. Pinned by the contract tests.</summary>
    public static readonly IReadOnlySet<string> GoesWhenItsPageIsHidden = new HashSet<string>(StringComparer.Ordinal)
    {
        "linksIntoHiddenPages",
    };

    /// <summary>
    /// <c>sectionProblems.hiddenSince</c>: <paramref name="record"/> without the
    /// links on pages hidden from the section since the build (#1222), or the
    /// record itself when there are none. <paramref name="textOfPage"/> is
    /// asked for a page by its place in the course folder, once each, and only
    /// for a row that could go; null is a page that cannot be read, which keeps
    /// its row. The mac's <c>withoutPagesHiddenSince</c>.
    /// </summary>
    public static SectionProblemsRecord WithoutPagesHiddenSince(SectionProblemsRecord record, int section, Func<string, string?> textOfPage)
    {
        var hiddenByPage = new Dictionary<string, bool>(StringComparer.Ordinal);
        var listed = new List<SectionProblemRow>();
        foreach (var row in record.Rows)
        {
            bool isHidden = false;
            if (GoesWhenItsPageIsHidden.Contains(row.Kind) && row.Page.Length > 0 && !hiddenByPage.TryGetValue(row.Page, out isHidden))
            {
                isHidden = textOfPage(row.Page) is { } text && PageVisibilityReader.Answer(text, section) == PageVisibility.Hidden;
                hiddenByPage[row.Page] = isHidden;
            }
            if (!isHidden) listed.Add(row);
        }
        return listed.Count == record.Rows.Count ? record : record.Listing(listed);
    }

    /// <summary>
    /// A row of <paramref name="record"/>, given the records of the course's
    /// OTHER sections (<c>rowState.rule</c>).
    /// </summary>
    public static RowState State(SectionProblemRow row, SectionProblemsRecord record, IEnumerable<SectionProblemsRecord> others)
    {
        if (!ClearsAcrossSections.Contains(row.Kind)) return RowState.Current;
        if (NotAboutThePage.TryGetValue(row.Kind, out var machineReasons) && machineReasons.Contains(row.Reason))
            return RowState.Current;
        if (row.Page.Length == 0) return RowState.Current;
        if (record.BuiltAt is not { } builtHere) return RowState.Current;
        // The LATEST other record that shows the page decides, never any clean
        // one (implementation review L1 on #717): a section clean at ten proves
        // nothing once another has broken the page again at eleven.
        if (LatestShowing(row.Page, others) is not { } latest) return RowState.Current;
        return FixesThePage(latest, row, builtHere) ? RowState.FixedInTheSource : RowState.Current;
    }

    /// <summary>Of <paramref name="others"/>, the latest record whose pages include <paramref name="page"/>.</summary>
    public static SectionProblemsRecord? LatestShowing(string page, IEnumerable<SectionProblemsRecord> others)
    {
        SectionProblemsRecord? latest = null;
        foreach (var other in others)
        {
            if (other.BuiltAt is not { } builtThere || !other.PagesShown.Contains(page, StringComparer.Ordinal)) continue;
            if (latest?.BuiltAt is { } current && current >= builtThere) continue;
            latest = other;
        }
        return latest;
    }

    /// <summary>
    /// Whether <paramref name="other"/> shows the row's page with no problem of
    /// its KIND on it — not merely no row with this id, because the id of a
    /// renumbered fence is not the id of the fence it was (plan review, MED 5)
    /// — and is later than this record.
    /// </summary>
    public static bool FixesThePage(SectionProblemsRecord other, SectionProblemRow row, DateTimeOffset builtHere)
    {
        if (other.BuiltAt is not { } builtThere || builtThere <= builtHere) return false;
        if (!other.PagesShown.Contains(row.Page, StringComparer.Ordinal)) return false;
        if (SaidByTheSite.Contains(row.Kind) && !other.SiteSaidComplete) return false;
        return !other.Rows.Any(otherRow => otherRow.Kind == row.Kind && otherRow.Page == row.Page);
    }

    /// <summary><c>sectionMarker</c>: THIS section's own record has a row, in either state.</summary>
    public static bool HasMarker(SectionProblemsRecord? record) => record is { Rows.Count: > 0 };

    /// <summary>
    /// <c>sectionProblems.band</c> (#991): the problems nobody has answered, by
    /// id, in the record's order. An answered record has none. Otherwise a row
    /// counts until an answer covered it (<paramref name="seen"/>), whichever
    /// build found it, and a row this build found new counts whatever was
    /// answered before. The mac's <c>unansweredIDs</c>.
    /// </summary>
    public static IReadOnlyList<string> UnansweredIds(SectionProblemsRecord record, IReadOnlySet<string> answered, IReadOnlySet<string> seen)
    {
        var waiting = new List<string>();
        if (answered.Contains(record.AlertKey)) return waiting;
        foreach (var row in record.Rows)
            if (!seen.Contains(row.Id) || record.NewIds.Contains(row.Id, StringComparer.Ordinal)) waiting.Add(row.Id);
        return waiting;
    }

    /// <summary>
    /// What an answer covers once <paramref name="record"/> has been read:
    /// every row of an answered record; else what was covered before, without
    /// the rows that have gone and the ones this build found new. The mac's
    /// <c>seenIDs(afterReading:)</c>.
    /// </summary>
    public static IReadOnlySet<string> SeenIdsAfterReading(SectionProblemsRecord record, IReadOnlySet<string> answered, IReadOnlySet<string> seen)
    {
        bool isAnswered = answered.Contains(record.AlertKey);
        var kept = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in record.Rows)
            if (isAnswered || (seen.Contains(row.Id) && !record.NewIds.Contains(row.Id, StringComparer.Ordinal))) kept.Add(row.Id);
        return kept;
    }

    /// <summary>
    /// The trail's line for a record whose set changed
    /// (<c>activityTrail.mustRecord</c> → "problems changed"): counts and
    /// kinds, never a page. The mac's <c>trailLine(for:)</c> word for word;
    /// the <c>{course}/{section} · </c> in front is <c>ActivityTrail.Note</c>'s,
    /// as on every other line here.
    /// </summary>
    public static string TrailLine(SectionProblemsRecord record) =>
        $"the {(record.CameFromADeploy ? "deploy" : "preview")} found {record.NewIds.Count} new and {record.GoneIds.Count} fewer problems "
        + $"(new: {KindsNamed(record.NewIds)}; gone: {KindsNamed(record.GoneIds)})";

    /// <summary>The answers the band's line can be given, as the trail writes them (the mac's).</summary>
    public const string AnsweredShow = SectionProblemsWording.Show, AnsweredDismiss = SectionProblemsWording.Dismiss;

    /// <summary>The answer's line, beside it.</summary>
    public static string AnswerLine(string answer) => $"answered the line about new problems: {answer}";

    /// <summary>Each kind among <paramref name="ids"/> once, in the order first met; "none" for none.</summary>
    public static string KindsNamed(IEnumerable<string> ids)
    {
        var kinds = new List<string>();
        foreach (string id in ids)
        {
            string kind = SectionProblemsRecord.KindOfId(id);
            if (!kinds.Contains(kind)) kinds.Add(kind);
        }
        return kinds.Count == 0 ? "none" : string.Join(", ", kinds);
    }
}

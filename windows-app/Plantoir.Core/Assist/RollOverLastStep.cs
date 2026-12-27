using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// The last step of Classes ▸ Roll Over… (#957, #958; the mac's
/// <c>RollOverLastStep</c>): a row for each change besides the pages' dates,
/// and which record a rollover that could not finish stopped at. In the
/// contract as <c>shared-rules.json</c> → <c>subjectMenus.rollOverSheet</c>,
/// <c>lastStep</c> and <c>whenItCannotFinish</c>.
/// </summary>
public static class RollOverLastStep
{
    // ---- Types ------------------------------------------------------------------

    /// <summary>One change, as the last step shows it: a label and what happens.</summary>
    public sealed record Row(string Label, string Value);

    /// <summary>What the rows are decided from.</summary>
    public sealed record Facts
    {
        /// <summary>The website rule's answer for the section.</summary>
        public RollOverFromTheMenu.Website Website { get; init; } = RollOverFromTheMenu.Website.Asked;

        /// <summary>Whether the call carries "new".</summary>
        public bool StartsANewWebsite { get; init; }

        /// <summary>The custom domains asked about, each with what was chosen.</summary>
        public IReadOnlyList<RollOverCustomDomain.Question> Domains { get; init; } = [];

        /// <summary>A deploy is set for later, and the section has a website's record to leave: a new website turns the deploy off.</summary>
        public bool ADeployIsScheduled { get; init; }

        /// <summary>The section has a record of published pages.</summary>
        public bool HasARecordOfPublishedPages { get; init; }
    }

    /// <summary>What stops a rollover when another program holds it, each with a sentence of its own.</summary>
    public enum Record { TheOldWebsite, PublishedPages, AnswersAboutPublishing, ClassesKeptPublished, APage }

    /// <summary>What a rollover stopped at, with nothing changed.</summary>
    /// <param name="At">The record, or that it was a page; null when the disk was full, which stops a rollover wherever it filled and is no record's doing.</param>
    /// <param name="Page">The page's title, from the plan; null for every other record.</param>
    /// <param name="Why">Why the page could not be changed, when Windows said; not told for every other record.</param>
    public sealed record Stop(Record? At, string? Page = null, PageProblem Why = PageProblem.NotTold)
    {
        /// <summary>The disk was full (<c>whenItCannotFinish.aFullDisk</c>, ruling 222.1).</summary>
        public static readonly Stop AFullDisk = new((Record?)null);
    }

    /// <summary>What is wrong with the page itself (<c>whenItCannotFinish.aPageLockedOrReadOnly</c>, ruling 216).</summary>
    public enum PageProblem { NotTold, ReadOnly }

    /// <summary>The activity record's words about a rollover's website (<c>rollOverSheet.activityRecord</c>, ruling 209.24F).</summary>
    public static class TrailWords
    {
        public const string KeptTheWebsite = "kept the old website when rolling the section over";

        public const string PuttingTheRecordBack = "putting the old website's record back";

        public static string StartedANewWebsite(IEnumerable<string> keptAt) =>
            "rolled the section over onto a new website — the old website's details kept at " + string.Join(", ", keptAt);
    }

    // ---- The rows ----------------------------------------------------------------

    /// <summary>Every change besides the dates, in the order shown (<c>lastStep.cases</c>).</summary>
    public static IReadOnlyList<Row> Rows(Facts facts, ClassNoun noun)
    {
        bool asked = facts.Website == RollOverFromTheMenu.Website.Asked;
        var rows = new List<Row> { new(AssistWording.MenuRollOverWebsiteLabel, WebsiteValue(facts, noun)) };
        if (asked && facts.StartsANewWebsite)
        {
            foreach (var domain in facts.Domains)
            {
                string label = facts.Domains.Count > 1
                    ? AssistWording.RollOverDomainLabelOnAService(domain.Service) : AssistWording.RollOverDomainLabel;
                rows.Add(new Row(label, domain.LastStepValue));
            }
        }
        // Not on a website now can still have a deploy set for later: the
        // course moved to another web host after it was set.
        bool startsAWebsite = facts.StartsANewWebsite && (asked || facts.Website == RollOverFromTheMenu.Website.NotDeployedYet);
        if (startsAWebsite && facts.ADeployIsScheduled)
            rows.Add(new Row(AssistWording.MenuRollOverScheduledDeployLabel, AssistWording.MenuRollOverTurnedOff));
        if (facts.HasARecordOfPublishedPages)
            rows.Add(new Row(AssistWording.MenuRollOverPublishedPagesLabel, AssistWording.MenuRollOverRecordSetAside));
        return rows;
    }

    private static string WebsiteValue(Facts facts, ClassNoun noun) => facts.Website switch
    {
        RollOverFromTheMenu.Website.Asked when facts.StartsANewWebsite => AssistWording.MenuRollOverNewAddressValue,
        RollOverFromTheMenu.Website.NotDeployedYet => AssistWording.MenuRollOverNoWebsiteYetValue,
        RollOverFromTheMenu.Website.DeploysToAFolder => AssistWording.MenuRollOverFolderValue,
        _ => RollOverWords.SameAddressValue(noun),
    };

    // ---- Cloudflare's row (#723) ----------------------------------------------------

    /// <summary>The fewest websites the account has when its row is shown (<c>rollOverRow.leastWebsites</c>).</summary>
    public const int LeastWebsites = 90;

    public const string CloudflareLabel = "Cloudflare";

    /// <summary>
    /// The row under <see cref="Rows"/> for an account with little room, or
    /// null: only for a rollover that makes a new website on Cloudflare, and
    /// only when Cloudflare said how many there are. Never one of the plan's
    /// rows, so Try Again does not compare it.
    /// </summary>
    public static Row? CloudflareRow(int? websites, bool startsANewWebsite, bool deploysToCloudflare) =>
        startsANewWebsite && deploysToCloudflare && websites is { } known && known >= LeastWebsites
            ? new Row(CloudflareLabel, $"Your account has {known} websites. It may not have room for another. You can delete an old one on Cloudflare")
            : null;

    /// <summary>The rows as they travel in <c>_meta</c> (<see cref="AssistToolAnswer.OtherChangesKey"/>).</summary>
    public static JsonArray ToJson(IReadOnlyList<Row> rows)
    {
        var list = new JsonArray();
        foreach (var row in rows) list.Add(new JsonObject { ["label"] = row.Label, ["value"] = row.Value });
        return list;
    }

    /// <summary>The rows back out of a <c>_meta</c> value; empty when missing or not this shape.</summary>
    public static IReadOnlyList<Row> RowsFromJson(JsonNode? node)
    {
        if (node is not JsonArray list) return [];
        var rows = new List<Row>();
        foreach (var item in list)
        {
            if (item is not JsonObject row || TextOf(row["label"]) is not { } label || TextOf(row["value"]) is not { } value) return [];
            rows.Add(new Row(label, value));
        }
        return rows;
    }

    private static string? TextOf(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    // ---- Try Again ----------------------------------------------------------------

    /// <summary>
    /// Whether the plan made by Try Again is the one the teacher read, word
    /// for word and row for row: only then is it carried out unseen.
    /// </summary>
    public static bool IsThePlanThatWasRead(AssistToolAnswer read, AssistToolAnswer now) =>
        now.IsPlan && read.IsPlan && read.Summary == now.Summary && Equals(read.PlanTable, now.PlanTable)
        && Equals(read.ReDateTable, now.ReDateTable)
        && read.OtherChanges.SequenceEqual(now.OtherChanges);

    // ---- When it cannot finish ------------------------------------------------------

    /// <summary>What Plantoir could not update or change.</summary>
    public static string Sentence(Stop stop, ClassNoun noun) => stop.At switch
    {
        null => SaveThatStopped.TheDiskIsFull,
        Record.APage => AssistWording.RollOverStoppedAtAPage(stop.Page ?? ""),
        Record.TheOldWebsite => AssistWording.RollOverStoppedAtTheOldWebsite,
        Record.PublishedPages => AssistWording.RollOverStoppedAtPublishedPages,
        Record.AnswersAboutPublishing => AssistWording.RollOverStoppedAtTheAnswers,
        _ => RollOverWords.StoppedAtClassesKept(noun),
    };

    /// <summary>The likely cause, said after <see cref="Sentence"/>.</summary>
    public static string LikelyCause(Record record) =>
        record == Record.AnswersAboutPublishing ? AssistWording.RollOverMayBeUsingThem : AssistWording.RollOverMayBeUsingIt;

    /// <summary>
    /// What the sheet says under its title, a paragraph each: a full disk says
    /// so and what to do (ruling 222.1); a read-only page
    /// says so and how to put it right (ruling 216); anything else says what
    /// could not be changed and its likely cause, then to wait.
    /// </summary>
    public static IReadOnlyList<string> Paragraphs(Stop stop, ClassNoun noun)
    {
        if (stop.At is not { } record) return [SaveThatStopped.TheDiskIsFull];
        if (record == Record.APage && stop.Why == PageProblem.ReadOnly) return [AssistWording.RollOverPageReadOnlyOnWindows(stop.Page ?? "")];
        return [Sentence(stop, noun) + " " + LikelyCause(record), AssistWording.RollOverWaitAndTryAgain];
    }

    /// <summary>A record as <c>_meta</c> and the contract spell it.</summary>
    public static string Spelled(Record record)
    {
        string name = record.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    /// <summary>The record a <c>_meta</c> value names, or null.</summary>
    public static Record? RecordSpelled(JsonNode? node)
    {
        string? word = TextOf(node);
        foreach (Record record in Enum.GetValues<Record>())
        {
            if (Spelled(record) == word) return record;
        }
        return null;
    }

    /// <summary>What a rollover stopped at, as it travels in <c>_meta</c> (<see cref="AssistToolAnswer.RollOverStoppedAtKey"/>).</summary>
    public static JsonObject ToJson(Stop stop)
    {
        if (stop.At is not { } record) return new JsonObject { ["cause"] = DiskIsFullCause };
        var sent = new JsonObject { ["record"] = Spelled(record) };
        if (stop.Page is not null) sent["page"] = stop.Page;
        if (stop.Why == PageProblem.ReadOnly) sent["cause"] = ReadOnlyCause;
        return sent;
    }

    /// <summary>Back out of a <c>_meta</c> value; null when missing, not this shape, or a page with no title, and the text is then shown.</summary>
    public static Stop? StopFromJson(JsonNode? node)
    {
        if (node is not JsonObject sent) return null;
        if (sent["record"] is null && TextOf(sent["cause"]) == DiskIsFullCause) return Stop.AFullDisk;
        if (RecordSpelled(sent["record"]) is not { } record) return null;
        string? page = TextOf(sent["page"]);
        if (record == Record.APage && string.IsNullOrEmpty(page)) return null;
        bool isReadOnly = record == Record.APage && TextOf(sent["cause"]) == ReadOnlyCause;
        return new Stop(record, page, isReadOnly ? PageProblem.ReadOnly : PageProblem.NotTold);
    }

    /// <summary><see cref="PageProblem.ReadOnly"/> as <c>_meta</c> and the contract spell it.</summary>
    private const string ReadOnlyCause = "readOnly";

    /// <summary><see cref="Stop.AFullDisk"/> as <c>_meta</c> spells it.</summary>
    private const string DiskIsFullCause = "diskIsFull";

    /// <summary>
    /// What <paramref name="error"/> stopped at, when NOTHING was
    /// changed because a file of it could not be read or changed, or the disk
    /// was full; null for any other file, and a step left part way or a record
    /// not put back, which are never this sheet. A full disk is asked first,
    /// and only of the step: one at the copy of the course made first is said
    /// with the message for that (ruling 223.1). The step names a file in its
    /// refusal; the copy of the course made first names it in its own. A page
    /// is one of <paramref name="pages"/>, those the rollover would give a new
    /// date: any other page is not named, for it was not to be changed. A page
    /// is looked at in <paramref name="workingFolder"/>, to say when it is read-only.
    /// </summary>
    internal static Stop? WhatStopped(Exception error, int section, IEnumerable<PlannedDate> pages, string workingFolder)
    {
        if (error is UndoStepRefusedException { IsForAFullDisk: true }) return Stop.AFullDisk;
        if (error is AssistWorkspace.OlderRecordNotBroughtInException) return new Stop(Record.TheOldWebsite);
        if (PathThatStopped(error) is not { } path) return null;
        if (RecordAt(path, section) is { } record) return new Stop(record);
        string stoppedAt = path.Replace('\\', '/');
        foreach (PlannedDate page in pages)
        {
            if (stoppedAt.Equals(page.RelativePath, StringComparison.OrdinalIgnoreCase)
                || stoppedAt.EndsWith("/" + page.RelativePath, StringComparison.OrdinalIgnoreCase))
                return new Stop(Record.APage, page.Title, ProblemOf(error, Path.Combine(workingFolder, page.RelativePath)));
        }
        return null;
    }

    /// <summary>
    /// Read-only only when the write was refused, not as in use, and the page
    /// has the attribute now. A page another program holds is refused as in
    /// use, or by the copy of the course, and is never called read-only.
    /// </summary>
    private static PageProblem ProblemOf(Exception error, string page)
    {
        if (error is UndoStepRefusedException refused && UndoSwap.IsRefusedForBeingReadOnly(refused.Refusal, page)) return PageProblem.ReadOnly;
        return PageProblem.NotTold;
    }

    /// <summary>The file nothing could be done with, from the working folder or whole; null for a failure that is never this sheet.</summary>
    private static string? PathThatStopped(Exception error) => error switch
    {
        UndoStepRefusedException
        {
            Refusal: { DiskIsFull: false, Path: { } path, Kind: UndoRefusalKind.FileIsInUse or UndoRefusalKind.CouldNotWrite
                                                             or UndoRefusalKind.CannotTellNow or UndoRefusalKind.ChangedSince }
        } => path,
        FileHeldOpenException held => held.FilePath,
        SharedMediaProblem { InnerException: FileHeldOpenException held } => held.FilePath,
        _ => null,
    };

    /// <summary>The section's record a path is in, or is the folder of; null for another section's, and any other file.</summary>
    internal static Record? RecordAt(string path, int section)
    {
        string[] parts = path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        for (int index = 0; index < parts.Length; index++)
        {
            string part = parts[index];
            bool Is(string name) => part.StartsWith($"section{section}.{name}", StringComparison.OrdinalIgnoreCase);
            if (Is("published-pages")) return Record.PublishedPages;
            if (Is("links-checklist-answered")) return Record.AnswersAboutPublishing;
            if (Is("later-classes-kept")) return Record.ClassesKeptPublished;
            if (!part.Equals(".netlify_sites", StringComparison.OrdinalIgnoreCase)
                && !part.Equals(".cloudflare_sites", StringComparison.OrdinalIgnoreCase)) continue;
            // The folder itself, or this section's file in it: the copy of the
            // course reads every section's.
            if (index == parts.Length - 1
                || parts[index + 1].StartsWith($"section{section}.", StringComparison.OrdinalIgnoreCase)) return Record.TheOldWebsite;
        }
        return null;
    }
}

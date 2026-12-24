using System;
using System.Collections.Generic;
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

    /// <summary>A record whose file, held by another program, stops a rollover with a sentence of its own.</summary>
    public enum Record { TheOldWebsite, PublishedPages, AnswersAboutPublishing, ClassesKeptPublished }

    // ---- The rows ----------------------------------------------------------------

    /// <summary>Every change besides the dates, in the order shown (<c>lastStep.cases</c>).</summary>
    public static IReadOnlyList<Row> Rows(Facts facts, ClassNoun noun)
    {
        bool asked = facts.Website == RollOverFromTheMenu.Website.Asked;
        var rows = new List<Row> { new(AssistWording.MenuRollOverWebsiteLabel, WebsiteValue(facts, noun)) };
        if (asked && facts.StartsANewWebsite)
        {
            foreach (var domain in facts.Domains) rows.Add(new Row(AssistWording.RollOverDomainLabel, domain.LastStepValue));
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
        now.IsPlan && read.IsPlan && read.Summary == now.Summary && Equals(read.ReDateTable, now.ReDateTable)
        && read.OtherChanges.SequenceEqual(now.OtherChanges);

    // ---- When it cannot finish ------------------------------------------------------

    /// <summary>What Plantoir could not update.</summary>
    public static string Sentence(Record record, ClassNoun noun) => record switch
    {
        Record.TheOldWebsite => AssistWording.RollOverStoppedAtTheOldWebsite,
        Record.PublishedPages => AssistWording.RollOverStoppedAtPublishedPages,
        Record.AnswersAboutPublishing => AssistWording.RollOverStoppedAtTheAnswers,
        _ => RollOverWords.StoppedAtClassesKept(noun),
    };

    /// <summary>The likely cause, said after <see cref="Sentence"/>.</summary>
    public static string LikelyCause(Record record) =>
        record == Record.AnswersAboutPublishing ? AssistWording.RollOverMayBeUsingThem : AssistWording.RollOverMayBeUsingIt;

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

    /// <summary>
    /// The record <paramref name="error"/> stopped at, when NOTHING was
    /// changed because a file of it could not be read or changed; null for
    /// any other file, a full disk, and a step left part way or a record not
    /// put back, which are never this sheet. The step names a file in its
    /// refusal; the copy of the course made first names it in its own.
    /// </summary>
    internal static Record? RecordThatStopped(Exception error, int section) => error switch
    {
        AssistWorkspace.OlderRecordNotBroughtInException => Record.TheOldWebsite,
        UndoStepRefusedException
        {
            Refusal: { DiskIsFull: false, Path: { } path, Kind: UndoRefusalKind.FileIsInUse or UndoRefusalKind.CouldNotWrite
                                                             or UndoRefusalKind.CannotTellNow or UndoRefusalKind.ChangedSince }
        } => RecordAt(path, section),
        FileHeldOpenException held => RecordAt(held.FilePath, section),
        SharedMediaProblem { InnerException: FileHeldOpenException held } => RecordAt(held.FilePath, section),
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

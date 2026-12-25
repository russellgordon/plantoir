using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// What a teacher reads, once, when another program saved a page at the moment
/// Plantoir did (#1068; rulings 223.7, 223.9, 224.G1 and 224.G2; the mac's
/// <c>AnotherProgramChangedAPage</c>): the page's name, and a button that shows
/// it in File Explorer. <c>shared-rules.json</c> →
/// <c>undo.savesOfSeveralPages.whenAnotherProgramChangedAPage</c>.
/// </summary>
public sealed record AnotherProgramChangedAPage
{
    // ---- The contract's words --------------------------------------------------------

    public const string ReachedAsPublished = "Another change reached “{page}” as it was published.";
    public const string ReachedAsHidden = "Another change reached “{page}” as it was hidden.";
    public const string OpenItInObsidian = "Open it in Obsidian to check it.";
    public const string ChangedAtTheSameMoment = "Another program changed “{page}” at the same moment.";
    /// <summary><c>onWindows.showButton</c>.</summary>
    public const string ShowButton = "Show in File Explorer";
    public const string OkButton = "OK";
    /// <summary><c>severalVersionsKept.title</c> (ruling 224.G1).</summary>
    public const string SeveralChanged = "Another program changed {count} pages at the same moment.";
    /// <summary><c>severalVersionsKept.sentence</c>.</summary>
    public const string KeptBesideYours = "The pages as the other program saved them are kept beside yours.";
    /// <summary><c>severalVersionsKept.column</c>.</summary>
    public const string AlsoKeptColumn = "Also kept";

    // ---- Types -----------------------------------------------------------------------

    public enum Moment
    {
        /// <summary>One page alone was published, and holds what Plantoir wrote.</summary>
        AsItWasPublished,
        /// <summary>One page alone was hidden, and holds what Plantoir wrote.</summary>
        AsItWasHidden,
        /// <summary>Put Everything Back or Finish has worked, and the other program's version was kept.</summary>
        AfterAButton,
    }

    // ---- Stored properties -----------------------------------------------------------

    public Moment When { get; private init; }

    /// <summary>The page as Obsidian shows it.</summary>
    public string Page { get; private init; } = "";

    /// <summary>The page, whole path.</summary>
    public string PageFile { get; private init; } = "";

    /// <summary>The other program's versions, whole paths, under names the teacher can see. Empty when both programs saved the same thing.</summary>
    public IReadOnlyList<string> VersionsKept { get; private init; } = [];

    /// <summary>How many pages they are versions of: one page may have two.</summary>
    private int PagesChanged { get; init; } = 1;

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>Versions of two or more pages: a table, a page to a row (ruling 224.G1).</summary>
    public bool IsSaidInATable => When == Moment.AfterAButton && PagesChanged > 1;

    public string Title => IsSaidInATable
        ? SeveralChanged.Replace("{count}", PagesChanged.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
        : (When switch
        {
            Moment.AsItWasPublished => ReachedAsPublished,
            Moment.AsItWasHidden => ReachedAsHidden,
            _ => ChangedAtTheSameMoment,
        }).Replace("{page}", Page, StringComparison.Ordinal);

    /// <summary>The one sentence under the title; empty when there is none.</summary>
    public string Message => IsSaidInATable ? KeptBesideYours : When == Moment.AfterAButton ? "" : OpenItInObsidian;

    /// <summary>The facts, a row each; none beside a table.</summary>
    public IReadOnlyList<FactsQuestionRow> Rows
    {
        get
        {
            var rows = new List<FactsQuestionRow>();
            if (IsSaidInATable) return rows;
            if (When != Moment.AfterAButton)
                rows.Add(new FactsQuestionRow(TodaysClassOnTheFrontPage.LikelyCauseLabel, TodaysClassOnTheFrontPage.LikelyCauseValue));
            foreach (string kept in VersionsKept)
                rows.Add(new FactsQuestionRow(TodaysClassOnTheFrontPage.AlsoKeptLabel, TodaysClassOnTheFrontPage.AlsoKeptValue(NameOf(kept))));
            return rows;
        }
    }

    /// <summary>The table's rows, in File Explorer's order: each kept page's own name. Empty when it is no table.</summary>
    public IReadOnlyList<string> TableRows
    {
        get
        {
            if (!IsSaidInATable) return [];
            List<string> names = VersionsKept.Select(NameOf).ToList();
            names.Sort(ChangeLeftPartWay.InFileExplorersOrder);
            return names;
        }
    }

    /// <summary>The same as the standard dialog: Show in File Explorer first, OK last (ruling 224.G2).</summary>
    public FactsQuestion AsQuestion => new(Title, Message, Rows, ShowButton, OkButton);

    /// <summary>The same facts for an assistant, which has no message.</summary>
    public string AsSentences
    {
        get
        {
            string said = Message.Length == 0 ? Title : Title + " " + Message;
            foreach (FactsQuestionRow row in Rows) said += $" {row.Label}: {row.Value}.";
            return said;
        }
    }

    /// <summary>What Show in File Explorer selects: the page published or hidden with the version kept beside it, or after a button the versions alone.</summary>
    public IReadOnlyList<string> FilesToShow => When == Moment.AfterAButton ? VersionsKept : [PageFile, .. VersionsKept];

    // ---- Initializer -----------------------------------------------------------------

    private AnotherProgramChangedAPage() { }

    /// <summary>One page alone, published or hidden while another program saved it.</summary>
    internal static AnotherProgramChangedAPage AsItWasMade(UndoRaceOnOnePage race, bool publishes) => new()
    {
        When = publishes ? Moment.AsItWasPublished : Moment.AsItWasHidden,
        Page = SaveThatStopped.PageName(race.Page) ?? NameOf(race.PageFile), PageFile = race.PageFile, VersionsKept = race.VersionsKept,
    };

    /// <summary>What a button that worked has to tell; null when no version of a page was kept.</summary>
    internal static AnotherProgramChangedAPage? AfterAButton(IReadOnlyList<UndoKeptVersion> kept) => kept.Count == 0 ? null : new()
    {
        When = Moment.AfterAButton,
        Page = SaveThatStopped.PageName(kept[0].Page) ?? NameOf(kept[0].PageFile), PageFile = kept[0].PageFile,
        VersionsKept = kept.Select(version => version.KeptFile).ToList(),
        PagesChanged = kept.Select(version => version.Page).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
    };

    // ---- Functions -------------------------------------------------------------------

    private static string NameOf(string file) => Path.GetFileNameWithoutExtension(file);

    /// <summary>
    /// What Show in File Explorer does now (<c>whenItIsGone</c>): for one page,
    /// what to say of a file that is no longer there, and then nothing is
    /// shown, as the sentence says; for several, those still there. Reads the
    /// disk, so never on the window's thread.
    /// </summary>
    public (IReadOnlyList<string> Files, string? Gone) WhatToShowNow()
    {
        List<string> there = FilesToShow.Where(File.Exists).ToList();
        if (IsSaidInATable || there.Count == FilesToShow.Count) return (there, null);
        return ([], string.Join(" ", FilesToShow.Where(file => !there.Contains(file)).Select(file => TodaysClassOnTheFrontPage.KeptGoneSentence(NameOf(file)))));
    }

    // ---- From the menu's server to the window ------------------------------------------

    /// <summary>As it travels in <c>_meta</c> (<see cref="AssistToolAnswer.AnotherProgramChangedAPageKey"/>).</summary>
    public JsonObject ToJson() => new()
    {
        ["when"] = When.ToString(), ["page"] = Page, ["pageFile"] = PageFile, ["pagesChanged"] = PagesChanged,
        ["versionsKept"] = new JsonArray(VersionsKept.Select(kept => (JsonNode?)kept).ToArray()),
    };

    /// <summary>Back out of a <c>_meta</c> value; null when missing or not this shape.</summary>
    public static AnotherProgramChangedAPage? FromJson(JsonNode? node)
    {
        if (node is not JsonObject sent || !Enum.TryParse(TextOf(sent["when"]), out Moment when)
            || TextOf(sent["page"]) is not { } page || TextOf(sent["pageFile"]) is not { } pageFile) return null;
        List<string> kept = sent["versionsKept"] is JsonArray listed ? listed.Select(TextOf).OfType<string>().ToList() : [];
        int pages = sent["pagesChanged"] is JsonValue many && many.TryGetValue(out int count) ? count : 1;
        return new AnotherProgramChangedAPage { When = when, Page = page, PageFile = pageFile, VersionsKept = kept, PagesChanged = pages };
    }

    private static string? TextOf(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;
}

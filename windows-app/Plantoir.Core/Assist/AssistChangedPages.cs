using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Plantoir.Core.Assist;

/// <summary>
/// The pages an assistant's publish or hide changed, for the table under its
/// answer (#1001, ruling 304.11): every page is named, one in the sentence and
/// more than one in the table. <c>class-planning.json</c> →
/// <c>pagesAnAssistantChanged</c>; the Mac's is <c>AssistChangedPages.swift</c>.
/// </summary>
/// <remarks>Never changed once made. Made by the server and drawn by the window, in <c>_meta</c>, as <see cref="PlanTable"/> is.</remarks>
public sealed class AssistChangedPages
{
    // MARK: - Types

    /// <summary>One row of the table.</summary>
    public sealed record Row(string Title, string Folder);

    /// <summary>A page as the change found it.</summary>
    /// <param name="BecauseLinked">It changed because a page asked for links to it.</param>
    public sealed record Page(string Title, string Folder, bool BecauseLinked);

    // MARK: - Stored properties

    /// <summary>The most rows before the table scrolls inside itself.</summary>
    public const int MostRowsShown = PageTableLayout.MostListRows;

    /// <summary>Every page, one or more.</summary>
    public IReadOnlyList<Row> Rows { get; }

    // MARK: - Computed properties

    /// <summary>The rows to draw: none for one page, which the sentence names.</summary>
    public IReadOnlyList<Row> RowsToShow => Rows.Count > 1 ? Rows : [];

    // MARK: - Initializer

    /// <summary>
    /// The pages asked for, then the ones links led to; each by name in File
    /// Explorer's order, and two of one name by folder.
    /// </summary>
    public AssistChangedPages(IEnumerable<Page> pages) => Rows = pages
        .OrderBy(page => page.BecauseLinked)
        .ThenBy(page => page.Title, ExplorersOrder)
        .ThenBy(page => page.Folder, ExplorersOrder)
        .Select(page => new Row(page.Title, page.Folder))
        .ToList();

    // MARK: - Functions

    /// <summary>The answer's sentence: the one page by name, or how many.</summary>
    public string Sentence(bool publishing) => (publishing, Rows.Count) switch
    {
        (true, 1) => AssistWording.PublishedThePage(Rows[0].Title),
        (false, 1) => AssistWording.ThePageIsNowHidden(Rows[0].Title),
        (true, _) => AssistWording.PagesArePublished(Rows.Count),
        (false, _) => AssistWording.PagesAreNowHidden(Rows.Count),
    };

    /// <summary>
    /// The answer when a whole unit or a day's class was asked for: the one page
    /// by name, else that request's own sentence (ruling 321.1).
    /// </summary>
    public string Sentence(bool publishing, string whenSeveral) => Rows.Count == 1 ? Sentence(publishing) : whenSeveral;

    /// <summary>The rows to draw as they travel in <c>_meta</c> (<see cref="AssistToolAnswer.ChangedPagesKey"/>).</summary>
    public JsonArray ToJson()
    {
        var sent = new JsonArray();
        foreach (Row row in RowsToShow) sent.Add(new JsonObject { ["title"] = row.Title, ["folder"] = row.Folder });
        return sent;
    }

    /// <summary>The rows back out of <c>_meta</c>, or none when they are missing or not this shape: the sentence still says how many.</summary>
    public static IReadOnlyList<Row> RowsFromJson(JsonNode? node)
    {
        if (node is not JsonArray sent) return [];
        var rows = new List<Row>();
        foreach (JsonNode? item in sent)
        {
            if (item is not JsonObject row
                || row["title"] is not JsonValue title || !title.TryGetValue(out string? titleText)
                || row["folder"] is not JsonValue folder || !folder.TryGetValue(out string? folderText)) return [];
            rows.Add(new Row(titleText, folderText));
        }
        return rows;
    }

    private static readonly IComparer<string> ExplorersOrder =
        Comparer<string>.Create((one, other) => ChangeLeftPartWay.InFileExplorersOrder(one, other));
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Plantoir.Core.Assist;

/// <summary>
/// A re-dating as Re-date Classes… and the last step of Roll Over… show it
/// (#957, #1118; the mac's <c>ReDateTable</c>): the sentences above, one row
/// for EVERY page that would move, and the grey sentence under it. In the
/// contract as <c>shared-rules.json</c> →
/// <c>subjectMenus.rollOverSheet.lastStep.reDateTable</c>.
/// </summary>
/// <remarks>
/// Made by the server from the plan (<see cref="ReDatePlan.Tabulate"/>) and
/// sent beside the card, under <see cref="AssistToolAnswer.ReDateTableKey"/>,
/// from the menu's server only, as <see cref="PlanTable"/> is: the window
/// never reads it back out of the card's text.
/// <para>Make Room for Classes… is the same table (#1151, <see cref="InsertPlan.Tabulate"/>;
/// <c>class-planning.json</c> → <c>insertion.table</c>) with
/// <paramref name="SaysWhatChanges"/>: its last column is headed What changes, not Why.</para>
/// </remarks>
/// <param name="Note">The grey sentence under the table, or empty for none.</param>
public sealed record ReDateTable(IReadOnlyList<string> Sentences, IReadOnlyList<ReDateTable.Row> Rows, string Note,
                                 bool SaysWhatChanges = false)
{
    /// <summary>One page. <paramref name="Position"/> is its place in the order the table opens in, which sorting falls back on.</summary>
    /// <param name="DateNow">Its date, or <see cref="AssistWording.MenuNoDateNow"/>.</param>
    /// <param name="Why">The last column's cell: empty for a class with a date of its own, and for a page Make Room only moves.</param>
    public sealed record Row(int Position, string Title, string DateNow, string NewDate, string Why);

    /// <summary>The heading of the last column.</summary>
    public string LastHeading => SaysWhatChanges ? AssistWording.MenuPlanChangeColumn : AssistWording.MenuWhyColumn;

    /// <summary>The table as it travels in <c>_meta</c>, its rows in the order it opens in.</summary>
    public JsonObject ToJson()
    {
        var sentences = new JsonArray();
        foreach (string sentence in Sentences) sentences.Add(sentence);
        var rows = new JsonArray();
        foreach (var row in Rows)
        {
            rows.Add(new JsonObject
            {
                ["title"] = row.Title, ["dateNow"] = row.DateNow, ["newDate"] = row.NewDate, ["why"] = row.Why,
            });
        }
        return new JsonObject { ["sentences"] = sentences, ["rows"] = rows, ["note"] = Note, ["saysWhatChanges"] = SaysWhatChanges };
    }

    /// <summary>The table back out of a <c>_meta</c> value, or null when it is missing or not this shape: the dialog then shows the text card.</summary>
    public static ReDateTable? FromJson(JsonNode? node)
    {
        if (node is not JsonObject value) return null;
        try
        {
            if (value["note"]?.GetValue<string>() is not { } note) return null;
            if (value["sentences"] is not JsonArray sentenceArray || value["rows"] is not JsonArray rowArray) return null;
            var sentences = new List<string>();
            foreach (var item in sentenceArray)
            {
                if (item?.GetValue<string>() is not { } sentence) return null;
                sentences.Add(sentence);
            }
            var rows = new List<Row>();
            foreach (var item in rowArray)
            {
                if (item is not JsonObject row) return null;
                if (row["title"]?.GetValue<string>() is not { } title || row["dateNow"]?.GetValue<string>() is not { } dateNow
                    || row["newDate"]?.GetValue<string>() is not { } newDate || row["why"]?.GetValue<string>() is not { } why)
                    return null;
                rows.Add(new Row(rows.Count, title, dateNow, newDate, why));
            }
            return new ReDateTable(sentences, rows, note, value["saysWhatChanges"]?.GetValue<bool>() == true);
        }
        catch (Exception error) when (error is InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    // Records compare lists by reference; Try Again compares two plans by content.
    public bool Equals(ReDateTable? other) =>
        other is not null && Note == other.Note && SaysWhatChanges == other.SaysWhatChanges
        && Sentences.SequenceEqual(other.Sentences) && Rows.SequenceEqual(other.Rows);

    public override int GetHashCode() => HashCode.Combine(Note, Sentences.Count, Rows.Count);
}

/// <summary>
/// The order of a <see cref="ReDateTable"/>: it opens by the new date, and
/// each header sorts, as <see cref="PlanTableOrder"/>'s do. Ties fall back to
/// the row's place in the table as it opened.
/// </summary>
public static class ReDateTableOrder
{
    public enum Column { Page, DateNow, NewDate, Why }

    /// <summary>What the dialog opens on: the new date, the earliest first.</summary>
    public static readonly (Column Column, bool Ascending) Opening = (Column.NewDate, true);

    /// <summary>The next order after a header is pressed: a new column ascending, the same one flipped.</summary>
    public static (Column Column, bool Ascending) AfterPressing(Column pressed, (Column Column, bool Ascending) now) =>
        pressed == now.Column ? (pressed, !now.Ascending) : (pressed, true);

    /// <summary>The rows in order, by the cells' text, numbers in it compared as numbers.</summary>
    public static IReadOnlyList<ReDateTable.Row> Sorted(IReadOnlyList<ReDateTable.Row> rows, Column column, bool ascending)
    {
        static string Cell(ReDateTable.Row row, Column column) => column switch
        {
            Column.Page => row.Title,
            Column.DateNow => row.DateNow,
            Column.NewDate => row.NewDate,
            _ => row.Why,
        };
        var sorted = rows.ToList();
        sorted.Sort((a, b) =>
        {
            int byColumn = PlanTableOrder.Natural(Cell(a, column), Cell(b, column));
            if (!ascending) byColumn = -byColumn;
            return byColumn != 0 ? byColumn : a.Position.CompareTo(b.Position);
        });
        return sorted;
    }

    /// <summary>"▲" or "▼" after the header of the column the rows are sorted by.</summary>
    public static string Header(string title, Column column, (Column Column, bool Ascending) now) =>
        column == now.Column ? $"{title} {(now.Ascending ? "▲" : "▼")}" : title;
}

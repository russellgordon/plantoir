using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;

namespace Plantoir.Core.Models;

/// <summary>The two tables of a share's files.</summary>
public enum PlanShareTable { Shared, NotShared }

public enum PlanShareColumn { Name, Unit, Folder, Kind, Note }

/// <summary>One document of a unit plan, as the launcher listed it (<c>openShareLists.markers.documentKeys</c>).</summary>
/// <param name="AnswerKey">"folder", "hint" or null.</param>
public sealed record PlanShareDocument(string Place, string Name, string Unit, int UnitOrder, string Folder, string Kind,
                                       string? AnswerKey, bool Movable, PlanShareTable Start)
{
    public bool IsAnswerKey => AnswerKey is not null;

    /// <summary>The document in one JSON line; null when it is not a whole row.</summary>
    public static PlanShareDocument? From(string json)
    {
        if (PlanSharing.ObjectIn(Encoding.UTF8.GetBytes(json)) is not { } row) return null;
        string? Text(string key) => row[key] is JsonValue value && value.TryGetValue(out string? text) ? text : null;
        if (Text("place") is not { Length: > 0 } place || Text("name") is not { } name) return null;
        if (TableNamed(Text("start")) is not { } start) return null;
        int order = row["unitOrder"] is JsonValue number && number.TryGetValue(out int found) ? found : 0;
        bool movable = row["movable"] is JsonValue answer && answer.TryGetValue(out bool may) && may;
        return new PlanShareDocument(place, name, Text("unit") ?? "", order, Text("folder") ?? "", Text("kind") ?? "",
                                     Text("answerKey"), movable, start);
    }

    /// <summary>The Note column's order: what cannot go, then the kinds of answer key.</summary>
    internal string Mark => !Movable ? "cannotShare" : AnswerKey switch { "folder" => "answerKey", "hint" => "mayBeAnswerKey", _ => "" };

    public static PlanShareTable? TableNamed(string? name) => name switch
    {
        "shared" => PlanShareTable.Shared,
        "notShared" => PlanShareTable.NotShared,
        _ => null,
    };

    public static string NameOf(PlanShareTable table) => table == PlanShareTable.Shared ? "shared" : "notShared";
}

/// <summary>
/// What a share prints before it asks, read only from the launcher's machine
/// lines (<c>openShareLists.markers</c>), so the teacher answers about exactly
/// what the share holds. Told each whole line, on one thread.
/// </summary>
public sealed class PlanShareLists
{
    // MARK: - Stored properties

    public const string BeginMarker = "PLANTOIR_PLAN_LISTS_BEGIN:";
    public const string DocumentMarker = "PLANTOIR_PLAN_LISTS_DOCUMENT:";
    public const string EndMarker = "PLANTOIR_PLAN_LISTS_END:";

    /// <summary>The questions the lists come before, without their [y/N].</summary>
    public const string Question = "Share these files with anyone who has the address?";
    public const string QuestionProtected = "Share these files with anyone who has the address and the password?";

    private readonly List<PlanShareDocument> _documents = new();

    public int Year { get; private set; }
    public bool IsProtected { get; private set; }

    /// <summary>The plan's own pages, pictures, stylesheets and fonts, which always go.</summary>
    public int OwnFiles { get; private set; }

    public bool IsComplete { get; private set; }
    public IReadOnlyList<PlanShareDocument> Documents => _documents;

    // MARK: - Functions

    /// <summary>The lists after one more line: new ones at a begin line, the same ones otherwise.</summary>
    public static PlanShareLists? Read(string line, PlanShareLists? lists)
    {
        string text = line.Trim();
        if (text.StartsWith(BeginMarker, StringComparison.Ordinal)) return Begun(text[BeginMarker.Length..]);
        if (lists is null || lists.IsComplete) return lists;
        if (text == EndMarker)
            lists.IsComplete = true;
        else if (text.StartsWith(DocumentMarker + " ", StringComparison.Ordinal)
                 && PlanShareDocument.From(text[(DocumentMarker.Length + 1)..]) is { } document)
            lists._documents.Add(document);
        return lists;
    }

    private static PlanShareLists Begun(string rest)
    {
        var lists = new PlanShareLists();
        foreach (string word in rest.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = word.Split(':', 2);
            if (parts.Length == 1)
            {
                if (int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int year)) lists.Year = year;
            }
            else if (parts[0] == "protected") lists.IsProtected = parts[1] == "yes";
            else if (parts[0] == "ownFiles" && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int count))
                lists.OwnFiles = count;
        }
        return lists;
    }

    /// <summary>Whether a question is the share's own, which only the two tables answer.</summary>
    public static bool IsTheListsQuestion(string question)
    {
        string asked = question.Trim();
        return asked.StartsWith(Question, StringComparison.Ordinal) || asked.StartsWith(QuestionProtected, StringComparison.Ordinal);
    }
}

/// <summary>
/// The two tables: where each document is, what the filters show, the sorting,
/// the moves and the counts (#833, the mac's <c>PlanShareTablesModel</c>). A
/// filter changes what is shown, never what is shared, and a move acts only on
/// rows that are showing. Used from one thread, the window's.
/// </summary>
public sealed class PlanShareTables
{
    // MARK: - Stored properties

    private readonly Dictionary<string, PlanShareTable> _places = new(StringComparer.Ordinal);
    private readonly Dictionary<PlanShareTable, (PlanShareColumn Column, bool Ascending)[]> _sorts = new()
    {
        [PlanShareTable.Shared] = new[] { (PlanShareColumn.Unit, true), (PlanShareColumn.Name, true) },
        [PlanShareTable.NotShared] = new[] { (PlanShareColumn.Unit, true), (PlanShareColumn.Name, true) },
    };

    public PlanShareLists Lists { get; }

    public string Query { get; set; } = "";

    /// <summary>The Unit popup: null for every unit, "" for what is in none.</summary>
    public string? Unit { get; set; }

    public bool KeysOnly { get; set; }

    // MARK: - Computed properties

    /// <summary>The units there are, in the plans' own order.</summary>
    public IReadOnlyList<string> Units
    {
        get
        {
            var first = new List<PlanShareDocument>();
            foreach (PlanShareDocument document in Lists.Documents)
            {
                if (first.All(other => other.Unit != document.Unit)) first.Add(document);
            }
            return first.OrderBy(document => document.UnitOrder).ThenBy(document => document.Unit, StringComparer.Ordinal)
                        .Select(document => document.Unit).ToList();
        }
    }

    public int SharedCount => All(PlanShareTable.Shared).Count;
    public int HeldBackCount => All(PlanShareTable.NotShared).Count;
    public int AnswerKeysInShared => All(PlanShareTable.Shared).Count(document => document.IsAnswerKey);
    public string CountsSentence => ShareCounts(SharedCount, HeldBackCount);

    // MARK: - Initializer

    public PlanShareTables(PlanShareLists lists)
    {
        Lists = lists;
        foreach (PlanShareDocument document in lists.Documents) _places[document.Place] = document.Start;
    }

    /// <summary>
    /// The tables of a Try Again (<c>oneSheet.failed</c>): what the teacher had
    /// moved in <paramref name="earlier"/> is moved in these too. A share that
    /// was put back took its choices out of the year's marker again.
    /// </summary>
    public PlanShareTables(PlanShareLists lists, PlanShareTables? earlier) : this(lists)
    {
        if (earlier is null) return;
        foreach (PlanShareDocument moved in earlier.Lists.Documents)
        {
            PlanShareTable place = earlier.PlaceOf(moved);
            if (place == moved.Start) continue;
            if (lists.Documents.Any(document => document.Place == moved.Place && document.Movable)) _places[moved.Place] = place;
        }
    }

    // MARK: - Functions

    public PlanShareTable PlaceOf(PlanShareDocument document) => _places[document.Place];

    private List<PlanShareDocument> All(PlanShareTable table) =>
        Lists.Documents.Where(document => _places[document.Place] == table).ToList();

    /// <summary>The rows a table shows, filtered and sorted.</summary>
    public IReadOnlyList<PlanShareDocument> Showing(PlanShareTable table)
    {
        List<PlanShareDocument> rows = All(table).Where(document => Matches(document, Query, Unit, KeysOnly)).ToList();
        rows.Sort((one, other) =>
        {
            foreach (var (column, ascending) in _sorts[table])
            {
                int order = Compare(one, other, column);
                if (order != 0) return ascending ? order : -order;
            }
            return string.CompareOrdinal(one.Place, other.Place);
        });
        return rows;
    }

    public string Header(PlanShareTable table) => Header(table, Showing(table).Count, All(table).Count);

    /// <summary>The column a table is sorted by first, and which way.</summary>
    public (PlanShareColumn Column, bool Ascending) SortOf(PlanShareTable table) => _sorts[table][0];

    /// <summary>A click on a column's heading: that column first, turned round when it already was; the ones before it break its ties.</summary>
    public void SortBy(PlanShareTable table, PlanShareColumn column)
    {
        var before = _sorts[table];
        bool ascending = before[0].Column != column || !before[0].Ascending;
        _sorts[table] = before.Where(key => key.Column != column).Prepend((column, ascending)).ToArray();
    }

    /// <summary>
    /// Moves the chosen documents that show in the other table and can be
    /// moved. What Narrator says of it, or null when nothing moved.
    /// </summary>
    public string? Move(IEnumerable<string> chosen, PlanShareTable to)
    {
        PlanShareTable from = to == PlanShareTable.Shared ? PlanShareTable.NotShared : PlanShareTable.Shared;
        var places = new HashSet<string>(chosen, StringComparer.Ordinal);
        int moved = 0;
        foreach (PlanShareDocument document in Showing(from))
        {
            if (!document.Movable || !places.Contains(document.Place)) continue;
            _places[document.Place] = to;
            moved++;
        }
        if (moved == 0) return null;
        string words = to == PlanShareTable.Shared ? PlanShareTableWording.MovedToShared : PlanShareTableWording.MovedToNotShared;
        return words.Replace("{n}", PlanSharing.Written(moved));
    }

    /// <summary><c>rememberedChoices</c>: what was moved now, and what was remembered before for a document still listed.</summary>
    public IReadOnlyDictionary<string, string> ChoicesToWrite(IReadOnlyDictionary<string, string> previous)
    {
        var choices = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (PlanShareDocument document in Lists.Documents)
        {
            if (!document.Movable) continue;
            if (previous.TryGetValue(document.Place, out string? earlier) && PlanShareDocument.TableNamed(earlier) is not null)
                choices[document.Place] = earlier;
            if (_places[document.Place] != document.Start)
                choices[document.Place] = PlanShareDocument.NameOf(_places[document.Place]);
        }
        return choices;
    }

    public static string UnitShown(string unit) => unit.Length == 0 ? PlanShareTableWording.NoUnit : unit;

    /// <summary>Whether an answer key would go to anyone with the address.</summary>
    public bool Warns(PlanShareDocument document) =>
        document.Movable && document.IsAnswerKey && !Lists.IsProtected && PlaceOf(document) == PlanShareTable.Shared;

    public string Note(PlanShareDocument document)
    {
        if (!document.Movable) return PlanShareTableWording.NoteCannotShare;
        if (Warns(document)) return PlanShareTableWording.NoteOpenKey;
        return document.AnswerKey switch
        {
            "folder" => PlanShareTableWording.NoteAnswerKey,
            "hint" => PlanShareTableWording.NoteMayBe,
            _ => "",
        };
    }

    // MARK: - The contract's rules

    /// <summary><c>filterCases</c>: every word typed is in the name, the unit or the kind, letter case and accents aside.</summary>
    public static bool Matches(PlanShareDocument document, string query, string? unit, bool keysOnly)
    {
        if (unit is not null && document.Unit != unit) return false;
        if (keysOnly && !document.IsAnswerKey) return false;
        string searched = Folded(document.Name + "\n" + document.Unit + "\n" + document.Kind);
        return query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                    .All(word => searched.Contains(Folded(word), StringComparison.Ordinal));
    }

    private static string Folded(string text)
    {
        var folded = new StringBuilder(text.Length);
        foreach (char character in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark) folded.Append(char.ToLowerInvariant(character));
        }
        return folded.ToString();
    }

    /// <summary><c>countCases</c>: the total, and how many of it show while a filter hides any.</summary>
    public static string Header(PlanShareTable table, int shown, int total)
    {
        string count = shown == total
            ? PlanShareTableWording.CountAll.Replace("{n}", PlanSharing.Written(total))
            : PlanShareTableWording.CountFiltered.Replace("{shown}", PlanSharing.Written(shown)).Replace("{total}", PlanSharing.Written(total));
        string title = table == PlanShareTable.Shared ? PlanShareTableWording.SharedTable : PlanShareTableWording.NotSharedTable;
        return title.Replace("{count}", count);
    }

    public static string ShareCounts(int shared, int heldBack) =>
        (shared == 1 ? PlanShareTableWording.ShareCountsOne : PlanShareTableWording.ShareCounts).Replace("{shared}", PlanSharing.Written(shared)).Replace("{heldBack}", PlanSharing.Written(heldBack));

    private static int Compare(PlanShareDocument one, PlanShareDocument other, PlanShareColumn column) => column switch
    {
        PlanShareColumn.Unit when one.UnitOrder != other.UnitOrder => one.UnitOrder.CompareTo(other.UnitOrder),
        PlanShareColumn.Unit => InFileExplorersOrder(one.Unit, other.Unit),
        PlanShareColumn.Folder => InFileExplorersOrder(one.Folder, other.Folder),
        PlanShareColumn.Kind => InFileExplorersOrder(one.Kind, other.Kind),
        PlanShareColumn.Note => string.CompareOrdinal(one.Mark, other.Mark),
        _ => InFileExplorersOrder(one.Name, other.Name),
    };

    /// <summary>"Quiz 2" before "Quiz 10", as File Explorer sorts names.</summary>
    private static int InFileExplorersOrder(string one, string other) => StrCmpLogicalW(one, other);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int StrCmpLogicalW(string one, string other);
}

/// <summary>What is wrong with a unit plan's password as it is typed (<c>credential.passwordCheck</c>).</summary>
public static class PlanPasswordCheck
{
    public enum Problem { LineBreak, OtherCharacter, TooLong }

    private const int Shortest = 8;
    private const int Longest = 64;

    /// <summary>The first that fits; null while nothing is wrong, one still too short included.</summary>
    public static Problem? ProblemIn(string typed)
    {
        bool holdsAnother = false;
        foreach (char character in typed)
        {
            if (character is >= '\n' and <= '\r' or '\u0085' or '\u2028' or '\u2029') return Problem.LineBreak;
            if (character is < ' ' or > '~') holdsAnother = true;
        }
        if (holdsAnother) return Problem.OtherCharacter;
        return typed.Length > Longest ? Problem.TooLong : null;
    }

    public static bool CanBeUsed(string typed) => ProblemIn(typed) is null && typed.Length >= Shortest;

    /// <summary>A paragraph each, under the box.</summary>
    public static IReadOnlyList<string> Words(Problem problem) => problem switch
    {
        Problem.LineBreak => new[]
        {
            "This password has a line break in it, probably picked up when it was copied.",
            "Type the password instead.",
        },
        Problem.OtherCharacter => new[] { "Type a password of 8 to 64 letters, digits, spaces or symbols." },
        _ => new[] { "This password is too long. Use 8 to 64 characters." },
    };
}

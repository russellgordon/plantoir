using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// How the Reference Courses shelf is arranged (#827; the mac's
/// <c>ReferenceShelf</c>): the groups a teacher makes, which course is in
/// which, and the file that holds it, <c>courses/.internal/reference-shelf.json</c>
/// (<c>file-formats.json → referenceShelf</c>,
/// <c>shared-rules.json → referenceCourses.groups</c>). Pure: no disk here;
/// <see cref="ReferenceShelfStore"/> reads and writes.
///
/// <para>A course's group is never kept in the course's own settings: the
/// shelf's pages are locked, and a move writes nothing inside the course.</para>
/// </summary>
public static class ReferenceShelf
{
    // ---- The shapes ----------------------------------------------------------------

    /// <summary>One place a course can sit: a school year's group, the group for courses with none, or a made group.</summary>
    public abstract record Place
    {
        private Place() { }

        public sealed record Year(int StartingYear) : Place;

        public sealed record NoYear : Place;

        public sealed record Made(string Id) : Place;

        /// <summary>Where a course's own school year puts it.</summary>
        public static Place ForYear(int? schoolYear) => schoolYear is int year ? new Year(year) : new NoYear();
    }

    /// <summary>A group the teacher made: an id that never changes, and the name.</summary>
    public sealed record MadeGroup(string Id, string Name);

    /// <summary>One reference course, as the shelf arranges it.</summary>
    public sealed record Entry(string FolderName, string ShownCode, int? SchoolYear);

    /// <summary>One group as the sidebar draws it, with its courses in <see cref="CoursesInOrder"/>'s order.</summary>
    public sealed record Group(Place Place, string Title, IReadOnlyList<string> FolderNames);

    /// <summary>
    /// What the file says. The <c>Kept</c> members are what this version does
    /// not understand, written back as they were.
    /// </summary>
    public sealed class Arrangement
    {
        /// <summary>The teacher's name for the group of courses with no school year; null until it is renamed.</summary>
        public string? NoYearGroupName { get; internal set; }

        public List<MadeGroup> Groups { get; internal init; } = [];

        /// <summary>A course's folder name to its made group's id.</summary>
        public Dictionary<string, string> Placements { get; internal init; } = new(StringComparer.Ordinal);

        /// <summary>An archive's file name to the group its course was removed with (#1002).</summary>
        public Dictionary<string, MadeGroup> ArchivedGroups { get; internal init; } = new(StringComparer.Ordinal);

        internal Dictionary<string, UndoJson> KeptTopLevel { get; init; } = new(StringComparer.Ordinal);
        internal List<UndoJson> KeptGroupEntries { get; init; } = [];
        internal Dictionary<string, UndoJson> KeptPlacementEntries { get; init; } = new(StringComparer.Ordinal);
        internal Dictionary<string, UndoJson> KeptArchivedGroupEntries { get; init; } = new(StringComparer.Ordinal);

        public string NoYearTitle => string.IsNullOrEmpty(NoYearGroupName) ? SchoolYear.OtherGroupName : NoYearGroupName;

        /// <summary>True when there is nothing in it to keep a file for.</summary>
        internal bool IsEmpty =>
            NoYearGroupName is null && Groups.Count == 0 && Placements.Count == 0 && ArchivedGroups.Count == 0
            && KeptGroupEntries.Count == 0 && KeptPlacementEntries.Count == 0 && KeptArchivedGroupEntries.Count == 0;

        public MadeGroup? GroupWithId(string id)
        {
            foreach (MadeGroup group in Groups)
            {
                if (group.Id == id) return group;
            }
            return null;
        }

        /// <summary>A copy whose lists can be changed without changing this one.</summary>
        internal Arrangement Copy() => new()
        {
            NoYearGroupName = NoYearGroupName,
            Groups = new List<MadeGroup>(Groups),
            Placements = new Dictionary<string, string>(Placements, StringComparer.Ordinal),
            ArchivedGroups = new Dictionary<string, MadeGroup>(ArchivedGroups, StringComparer.Ordinal),
            KeptTopLevel = new Dictionary<string, UndoJson>(KeptTopLevel, StringComparer.Ordinal),
            KeptGroupEntries = new List<UndoJson>(KeptGroupEntries),
            KeptPlacementEntries = new Dictionary<string, UndoJson>(KeptPlacementEntries, StringComparer.Ordinal),
            KeptArchivedGroupEntries = new Dictionary<string, UndoJson>(KeptArchivedGroupEntries, StringComparer.Ordinal),
        };
    }

    public enum ReadingKind
    {
        /// <summary>No file: the shelf by school year alone.</summary>
        Absent,

        Read,

        /// <summary>A file is there and cannot be read: shown as no file, and never written.</summary>
        Unreadable,

        /// <summary>Written by a newer version: shown as far as it is understood, and never written.</summary>
        Newer,
    }

    /// <summary>What reading the file gave.</summary>
    public sealed record Reading(ReadingKind Kind, Arrangement Arrangement)
    {
        internal static Reading Of(ReadingKind kind) => new(kind, new Arrangement());

        /// <summary>Whether Start the Groups Again applies.</summary>
        public bool MayStartAgain => Kind == ReadingKind.Unreadable;

        /// <summary>The sentence refusing every change to this file, or null when it may be changed.</summary>
        public string? Refusal => Kind switch
        {
            ReadingKind.Unreadable => ReferenceGroupWording.CouldNotReadGroups,
            ReadingKind.Newer => ReferenceGroupWording.ArrangedByANewerPlantoir,
            _ => null,
        };
    }

    public enum NameProblemKind { Empty, TooLong, IsAYear, Taken }

    /// <summary>Why a name cannot be a group's; <see cref="TakenBy"/> is the name in the way, as the shelf spells it.</summary>
    public sealed record NameProblem(NameProblemKind Kind, string? TakenBy = null)
    {
        public string Sentence => Kind switch
        {
            NameProblemKind.Empty => ReferenceGroupWording.Wording["nameIsEmpty"],
            NameProblemKind.TooLong => ReferenceGroupWording.Wording["nameIsTooLong"],
            NameProblemKind.IsAYear => ReferenceGroupWording.Wording["nameIsAYear"],
            _ => ReferenceGroupWording.NameIsTaken(TakenBy ?? ""),
        };
    }

    // ---- Stored properties ---------------------------------------------------------

    public const int CurrentVersion = 1;
    public const int MostCharacters = 40;

    // ---- Where a course sits -------------------------------------------------------

    public static Place PlaceOf(string folderName, int? schoolYear, Arrangement arrangement)
    {
        if (arrangement.Placements.TryGetValue(folderName, out string? id) && arrangement.GroupWithId(id) is not null)
            return new Place.Made(id);
        return Place.ForYear(schoolYear);
    }

    public static string TitleOf(Place place, Arrangement arrangement) => place switch
    {
        Place.Year year => SchoolYear.Label(year.StartingYear),
        Place.Made made => arrangement.GroupWithId(made.Id)?.Name ?? arrangement.NoYearTitle,
        _ => arrangement.NoYearTitle,
    };

    /// <summary>
    /// The shelf's groups in order (<c>groups.order</c>): school years newest
    /// first, the made groups A to Z, then the courses with no school year. A
    /// year's group is drawn only while it holds a course; a made one always,
    /// but for <paramref name="drawsEmptyMadeGroups"/> false (the sidebar's filter).
    /// Within a group, by the name a teacher reads, whatever order they are given in.
    /// </summary>
    public static List<Group> GroupsOf(IEnumerable<Entry> entries, Arrangement arrangement, bool drawsEmptyMadeGroups = true)
    {
        var byYear = new Dictionary<int, List<string>>();
        var byMadeGroup = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var withNoYear = new List<string>();
        foreach (Entry entry in CoursesInOrder(entries))
        {
            switch (PlaceOf(entry.FolderName, entry.SchoolYear, arrangement))
            {
                case Place.Year year:
                    if (!byYear.TryGetValue(year.StartingYear, out List<string>? inThatYear)) byYear[year.StartingYear] = inThatYear = [];
                    inThatYear.Add(entry.FolderName);
                    break;
                case Place.Made made:
                    if (!byMadeGroup.TryGetValue(made.Id, out List<string>? inThatGroup)) byMadeGroup[made.Id] = inThatGroup = [];
                    inThatGroup.Add(entry.FolderName);
                    break;
                default:
                    withNoYear.Add(entry.FolderName);
                    break;
            }
        }

        var result = new List<Group>();
        var years = new List<int>(byYear.Keys);
        years.Sort();
        years.Reverse();
        foreach (int year in years) result.Add(new Group(new Place.Year(year), SchoolYear.Label(year), byYear[year]));
        foreach (MadeGroup made in MadeGroupsInOrder(arrangement.Groups))
        {
            bool holdsCourses = byMadeGroup.TryGetValue(made.Id, out List<string>? folders);
            if (!holdsCourses && !drawsEmptyMadeGroups) continue;
            result.Add(new Group(new Place.Made(made.Id), made.Name, folders ?? []));
        }
        if (withNoYear.Count > 0) result.Add(new Group(new Place.NoYear(), arrangement.NoYearTitle, withNoYear));
        return result;
    }

    /// <summary>
    /// Courses by the name a teacher reads, so ICS3U 2 follows ICS3U and
    /// ICS3U 10 follows ICS3U 9 (#1002); two of one name, by folder.
    /// </summary>
    public static List<Entry> CoursesInOrder(IEnumerable<Entry> entries)
    {
        var sorted = new List<Entry>(entries);
        sorted.Sort((first, second) =>
        {
            int order = CompareNames(first.ShownCode, second.ShownCode);
            return order != 0 ? order : string.CompareOrdinal(first.FolderName, second.FolderName);
        });
        return sorted;
    }

    /// <summary>
    /// A to Z as File Explorer sorts names (<c>StrCmpLogicalW</c>: letters
    /// without case, numbers by value), the mac's being the Finder's own
    /// order; two names it cannot tell apart, by id.
    /// </summary>
    public static List<MadeGroup> MadeGroupsInOrder(IEnumerable<MadeGroup> groups)
    {
        var sorted = new List<MadeGroup>(groups);
        sorted.Sort((first, second) =>
        {
            int order = CompareNames(first.Name, second.Name);
            return order != 0 ? order : string.CompareOrdinal(first.Id, second.Id);
        });
        return sorted;
    }

    /// <summary>Two names in File Explorer's own order; <see cref="ReferenceCourse.InOrder"/> asks it too.</summary>
    internal static int CompareNames(string first, string second) => StrCmpLogicalW(first, second);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int StrCmpLogicalW(string first, string second);

    // ---- The name rule -------------------------------------------------------------

    /// <summary>A typed name as it is kept: cleaned as a course's name is, every run of white space one space, the ends trimmed.</summary>
    public static string NormalizedName(string typed)
    {
        var result = new StringBuilder();
        bool pendingSpace = false;
        foreach (char unit in OneLineText.CourseName(typed))
        {
            if (char.IsWhiteSpace(unit))
            {
                pendingSpace = true;
                continue;
            }
            if (pendingSpace && result.Length > 0) result.Append(' ');
            pendingSpace = false;
            result.Append(unit);
        }
        return result.ToString();
    }

    /// <summary>A name as two names are compared: case, accents and width folded, every dash an en dash.</summary>
    internal static string Comparable(string name)
    {
        var narrowed = new StringBuilder();
        foreach (char unit in name)
        {
            // The full-width and half-width forms, and the wide space.
            bool isAWidthForm = unit is '\u3000' or (>= '\uFF00' and <= '\uFFEF');
            narrowed.Append(isAWidthForm ? unit.ToString().Normalize(NormalizationForm.FormKC) : unit.ToString());
        }
        var result = new StringBuilder();
        foreach (char unit in WellFormed(narrowed.ToString()).Normalize(NormalizationForm.FormD).ToLowerInvariant())
        {
            if (CharUnicodeInfo.GetUnicodeCategory(unit) == UnicodeCategory.NonSpacingMark) continue;
            result.Append(unit is '-' or '\u2014' or '\u2012' or '\u2212' ? '\u2013' : unit);
        }
        return result.ToString();
    }

    /// <summary>Half of a surrogate pair on its own, which cannot be normalised, as the replacement character.</summary>
    private static string WellFormed(string text) => Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text));

    /// <summary>Why <paramref name="typed"/> cannot name a group, or null; <paramref name="renaming"/> is never in its own way.</summary>
    public static NameProblem? NameProblemFor(string typed, Place? renaming, Arrangement arrangement)
    {
        string name = NormalizedName(typed);
        if (name.Length == 0) return new NameProblem(NameProblemKind.Empty);
        if (new StringInfo(name).LengthInTextElements > MostCharacters) return new NameProblem(NameProblemKind.TooLong);
        string wanted = Comparable(name);
        if (ReadsAsASchoolYear(wanted)) return new NameProblem(NameProblemKind.IsAYear);
        if (renaming is not Place.NoYear && Comparable(arrangement.NoYearTitle) == wanted)
            return new NameProblem(NameProblemKind.Taken, arrangement.NoYearTitle);
        foreach (MadeGroup group in arrangement.Groups)
        {
            if (renaming is Place.Made made && made.Id == group.Id) continue;
            if (Comparable(group.Name) == wanted) return new NameProblem(NameProblemKind.Taken, group.Name);
        }
        return null;
    }

    /// <summary>Four digits, a dash, and the last two digits of the next year, for any year at all.</summary>
    private static bool ReadsAsASchoolYear(string comparable)
    {
        if (comparable.Length != 7 || comparable[4] != '\u2013') return false;
        for (int index = 0; index < comparable.Length; index++)
        {
            if (index != 4 && !char.IsAsciiDigit(comparable[index])) return false;
        }
        int startingYear = int.Parse(comparable[..4], CultureInfo.InvariantCulture);
        int endsIn = int.Parse(comparable[5..], CultureInfo.InvariantCulture);
        return endsIn == (startingYear + 1) % 100;
    }

    /// <summary>A new group's id: <c>g-</c> and eight lower-case hex digits, never one the file holds.</summary>
    internal static string NewGroupId(Arrangement arrangement)
    {
        while (true)
        {
            string candidate = "g-" + Guid.NewGuid().ToString("N")[..8];
            if (arrangement.GroupWithId(candidate) is null && !IsKeptGroupId(candidate, arrangement)) return candidate;
        }
    }

    internal static bool IsKeptGroupId(string id, Arrangement arrangement)
    {
        foreach (UndoJson entry in arrangement.KeptGroupEntries)
        {
            if (TextIn(entry, "id") == id) return true;
        }
        return false;
    }

    // ---- The file ------------------------------------------------------------------

    /// <summary>What <paramref name="bytes"/> say; null is no file (<c>referenceShelf.readingCases</c>).</summary>
    public static Reading Read(byte[]? bytes)
    {
        if (bytes is null) return Reading.Of(ReadingKind.Absent);
        if (UndoJsonMember.TopLevel(bytes) is not { } file) return Reading.Of(ReadingKind.Unreadable);
        // true is not the number 1: UndoJson keeps the two apart.
        if (!file.Items.TryGetValue("version", out UndoJson? stored) || stored is not UndoJson.Number number
            || number.Value < 1 || number.Value != Math.Floor(number.Value) || double.IsInfinity(number.Value))
            return Reading.Of(ReadingKind.Unreadable);

        var arrangement = new Arrangement();
        foreach (KeyValuePair<string, UndoJson> member in file.Items) arrangement.KeptTopLevel[member.Key] = member.Value;

        if (TextIn(file, "noYearGroupName") is { } rawName && NormalizedName(rawName) is { Length: > 0 } noYearName)
            arrangement.NoYearGroupName = noYearName;

        if (file.Items.TryGetValue("groups", out UndoJson? groups))
        {
            if (groups is not UndoJson.List list) return Reading.Of(ReadingKind.Unreadable);
            foreach (UndoJson entry in list.Items)
            {
                if (GroupIn(entry) is { } group && arrangement.GroupWithId(group.Id) is null) arrangement.Groups.Add(group);
                else arrangement.KeptGroupEntries.Add(entry);
            }
        }

        if (file.Items.TryGetValue("placements", out UndoJson? placements))
        {
            if (placements is not UndoJson.Members map) return Reading.Of(ReadingKind.Unreadable);
            foreach (KeyValuePair<string, UndoJson> placement in map.Items)
            {
                if (placement.Value is UndoJson.Text id) arrangement.Placements[placement.Key] = id.Value;
                else arrangement.KeptPlacementEntries[placement.Key] = placement.Value;
            }
        }

        if (file.Items.TryGetValue("archivedGroups", out UndoJson? archived))
        {
            if (archived is not UndoJson.Members map) return Reading.Of(ReadingKind.Unreadable);
            foreach (KeyValuePair<string, UndoJson> archive in map.Items)
            {
                if (GroupIn(archive.Value) is { } group) arrangement.ArchivedGroups[archive.Key] = group;
                else arrangement.KeptArchivedGroupEntries[archive.Key] = archive.Value;
            }
        }
        return new Reading(number.Value > CurrentVersion ? ReadingKind.Newer : ReadingKind.Read, arrangement);
    }

    private static string? TextIn(UndoJson value, string key) =>
        value is UndoJson.Members members && members.Items.TryGetValue(key, out UndoJson? found) && found is UndoJson.Text text ? text.Value : null;

    /// <summary>An entry with a non-empty id and a name that is non-empty once normalised, or null.</summary>
    private static MadeGroup? GroupIn(UndoJson entry)
    {
        if (TextIn(entry, "id") is not { Length: > 0 } id || TextIn(entry, "name") is not { } rawName) return null;
        string name = NormalizedName(rawName);
        return name.Length == 0 ? null : new MadeGroup(id, name);
    }

    /// <summary>The whole file as one value: what this version knows, over everything it kept.</summary>
    internal static UndoJson.Members Written(Arrangement arrangement)
    {
        var file = new Dictionary<string, UndoJson>(arrangement.KeptTopLevel, StringComparer.Ordinal)
        {
            ["version"] = new UndoJson.Number(CurrentVersion),
        };
        if (string.IsNullOrEmpty(arrangement.NoYearGroupName)) file.Remove("noYearGroupName");
        else file["noYearGroupName"] = new UndoJson.Text(arrangement.NoYearGroupName);

        var groups = new List<UndoJson>();
        foreach (MadeGroup group in arrangement.Groups) groups.Add(Spelled(group));
        groups.AddRange(arrangement.KeptGroupEntries);
        file["groups"] = new UndoJson.List(groups);

        var placements = new Dictionary<string, UndoJson>(arrangement.KeptPlacementEntries, StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> placement in arrangement.Placements) placements[placement.Key] = new UndoJson.Text(placement.Value);
        file["placements"] = new UndoJson.Members(placements);

        var archived = new Dictionary<string, UndoJson>(arrangement.KeptArchivedGroupEntries, StringComparer.Ordinal);
        foreach (KeyValuePair<string, MadeGroup> archive in arrangement.ArchivedGroups) archived[archive.Key] = Spelled(archive.Value);
        if (archived.Count == 0) file.Remove("archivedGroups");
        else file["archivedGroups"] = new UndoJson.Members(archived);
        return new UndoJson.Members(file);
    }

    private static UndoJson Spelled(MadeGroup group) => new UndoJson.Members(new Dictionary<string, UndoJson>(StringComparer.Ordinal)
    {
        ["id"] = new UndoJson.Text(group.Id), ["name"] = new UndoJson.Text(group.Name),
    });

    /// <summary>The whole file laid out to be read, keys sorted; null when it keeps a number that cannot be written exactly.</summary>
    internal static byte[]? Encoded(UndoJson.Members file)
    {
        if (file.Spelled(onlyAsTheMacIsMeasuredToWrite: false) is not { } spelled) return null;
        string text = JsonNode.Parse(spelled)!.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
        return new UTF8Encoding(false).GetBytes(text.Replace("\r\n", "\n"));
    }

    /// <summary>
    /// Leaves out a placement whose group or folder is not there, and an
    /// archive's entry whose archive has gone (<c>referenceShelf.writing</c>).
    /// </summary>
    internal static void Prune(Arrangement arrangement, Func<string, bool> folderIsThere, Func<string, bool> archiveIsThere)
    {
        foreach (string folderName in new List<string>(arrangement.Placements.Keys))
        {
            string id = arrangement.Placements[folderName];
            bool groupIsThere = arrangement.GroupWithId(id) is not null || IsKeptGroupId(id, arrangement);
            if (!groupIsThere || !folderIsThere(folderName)) arrangement.Placements.Remove(folderName);
        }
        foreach (string archiveName in new List<string>(arrangement.ArchivedGroups.Keys))
        {
            if (!archiveIsThere(archiveName)) arrangement.ArchivedGroups.Remove(archiveName);
        }
    }
}

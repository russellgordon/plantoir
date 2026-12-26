using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Plantoir.Core.Models.SetUp;

/// <summary>What the record holds a set-up to be.</summary>
public enum SetUpRecordState
{
    /// <summary>Written before anything runs: a quit or a crash leaves it so, and the next launch settles it.</summary>
    Installing,
    Installed,
}

/// <summary>Which of the watched paths, and of the recipe's search path entries, were there at one moment.</summary>
public sealed record SetUpSnapshot
{
    public required IReadOnlyList<string> Existing { get; init; }
    public required IReadOnlyList<string> PathEntries { get; init; }
}

/// <summary>
/// What one set-up changed (<c>outsideAgents.setUp.record.carries</c>), every
/// path relative to the home folder so that no home folder's name is written.
/// </summary>
public sealed record SetUpRecordEntry
{
    public required string Key { get; init; }

    /// <summary>What kind of thing was set up ("assistant"), so that another kind can share the record.</summary>
    public required string Kind { get; init; }

    public required SetUpRecordState State { get; init; }
    public required DateTimeOffset Started { get; init; }
    public DateTimeOffset? Finished { get; init; }

    /// <summary>Kept while <see cref="SetUpRecordState.Installing"/>, for whoever settles it.</summary>
    public SetUpSnapshot? Before { get; init; }

    /// <summary>The recipe's <see cref="SetUpRecipe.Removes"/> this set-up made.</summary>
    public required IReadOnlyList<string> Created { get; init; }

    /// <summary>The folders above those that it made: taken away only when empty.</summary>
    public required IReadOnlyList<string> CreatedFolders { get; init; }

    /// <summary>The recipe's <see cref="SetUpRecipe.PathEntries"/> it added to the teacher's search path.</summary>
    public required IReadOnlyList<string> PathEntries { get; init; }
}

/// <summary>What Remove managed to take away. Counts only.</summary>
public sealed record SetUpRemoval
{
    public int RemovedPaths { get; init; }
    public int RemovedFolders { get; init; }
    public int StartUpLinesRemoved { get; init; }

    /// <summary>No longer there: the teacher took them away.</summary>
    public int StartUpLinesNotFound { get; init; }

    /// <summary>Recorded by another set-up too, and left for that one's Remove.</summary>
    public int StartUpLinesShared { get; init; }

    public int Failures { get; init; }

    /// <summary>Recorded, but not the recipe's to take away: a damaged record never deletes anything else.</summary>
    public int Refused { get; init; }

    public bool FinishedCleanly => Failures == 0 && Refused == 0;
}

/// <summary>The record is there and cannot be read, so it is not written over.</summary>
public sealed class SetUpRecordUnreadableException : IOException
{
    public SetUpRecordUnreadableException() : base("the record of set-ups could not be read") { }
}

/// <summary>
/// The record of what the makers' set-ups changed (#903; the mac's
/// <c>SetUpRecord</c>), so that Remove takes away exactly what Plantoir's
/// set-up added. Measured on the disk before and after, never read from what a
/// set-up says.
/// </summary>
public sealed class SetUpRecord
{
    private const string FileName = "record.json";
    private const string FoundFileName = "found-when-set-aside.json";

    /// <summary>
    /// One reader or writer at a time in this copy of Plantoir, so that two
    /// changes which finish together cannot lose one another's.
    /// </summary>
    private static readonly object Gate = new();

    private static readonly JsonSerializerOptions Form = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        // A state this version does not know, or a list that is null, makes the whole record unreadable.
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private readonly SetUpPlaces _places;
    private readonly ISetUpWorld _world;

    public SetUpRecord(SetUpPlaces places, ISetUpWorld world)
    {
        _places = places;
        _world = world;
    }

    private string FilePath => Path.Combine(_places.State, FileName);
    private string FoundPath => Path.Combine(_places.State, FoundFileName);

    // ---- Reading and writing it -----------------------------------------------

    /// <summary>Every entry; none when there is no record; null when it is there and cannot be read.</summary>
    public IReadOnlyList<SetUpRecordEntry>? Read()
    {
        lock (Gate) return ReadHeld();
    }

    private List<SetUpRecordEntry>? ReadHeld()
    {
        try
        {
            byte[] written = [];
            HeldFiles.WhileHeld(() => written = File.ReadAllBytes(FilePath), FilePath);
            var entries = JsonSerializer.Deserialize<List<SetUpRecordEntry>>(written, Form);
            return entries is null || entries.Contains(null!) ? null : entries;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return [];
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public SetUpRecordEntry? EntryFor(string key) => Read()?.FirstOrDefault(entry => entry.Key == key);

    /// <summary>Puts <paramref name="entry"/> in place of any with its key.</summary>
    public void Store(SetUpRecordEntry entry) => Change(entry.Key, entry);

    public void Forget(string key) => Change(key, null);

    private void Change(string key, SetUpRecordEntry? entry)
    {
        lock (Gate)
        {
            List<SetUpRecordEntry> entries = ReadHeld() ?? throw new SetUpRecordUnreadableException();
            entries.RemoveAll(existing => existing.Key == key);
            if (entry is not null) entries.Add(entry);
            Directory.CreateDirectory(_places.State);
            AgentGuidance.WriteAtomically(FilePath, JsonSerializer.Serialize(entries, Form));
        }
    }

    /// <summary>
    /// Moves a record that cannot be read aside, beside itself, and answers the
    /// name it was given; null when there was nothing to move, or it would not go.
    /// </summary>
    public string? SetAsideUnreadable()
    {
        lock (Gate)
        {
            if (ReadHeld() is not null) return null;
            string name = $"record-unreadable-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}-{Guid.NewGuid().ToString("N")[..8]}.json";
            try
            {
                HeldFiles.WhileHeld(() => File.Move(FilePath, Path.Combine(_places.State, name)), FilePath);
                return name;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Adds to the programs found when a record was set aside: only those may be
    /// ones Plantoir set up. One the teacher sets up later is theirs.
    /// </summary>
    public void NoteFoundWhenSetAside(IEnumerable<string> keys)
    {
        lock (Gate)
        {
            var all = new SortedSet<string>(FoundHeld(), StringComparer.Ordinal);
            all.UnionWith(keys);
            try
            {
                AgentGuidance.WriteAtomically(FoundPath, JsonSerializer.Serialize(all, Form));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // They then read as the teacher's own, which are left alone too.
            }
        }
    }

    public IReadOnlyList<string> FoundWhenSetAside()
    {
        lock (Gate) return FoundHeld();
    }

    private List<string> FoundHeld()
    {
        try
        {
            return JsonSerializer.Deserialize<List<string>>(File.ReadAllBytes(FoundPath), Form) ?? [];
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // ---- Looking --------------------------------------------------------------

    /// <summary>The recipe's removes and every folder above them, each folder before what is in it.</summary>
    internal static IReadOnlyList<string> WatchedPaths(SetUpRecipe recipe)
    {
        var watched = new List<string>();
        foreach (string path in recipe.Removes)
        {
            for (int slash = path.IndexOf('/'); slash >= 0; slash = path.IndexOf('/', slash + 1))
                if (!watched.Contains(path[..slash])) watched.Add(path[..slash]);
            if (!watched.Contains(path)) watched.Add(path);
        }
        return watched;
    }

    public SetUpSnapshot Look(SetUpRecipe recipe) => new()
    {
        Existing = WatchedPaths(recipe).Where(path => SomethingIsAt(_places.InHome(path))).ToList(),
        PathEntries = EntriesThere(recipe),
    };

    /// <summary>What a run changed since <paramref name="before"/>, as the entry of a finished set-up.</summary>
    public SetUpRecordEntry ChangesSince(SetUpSnapshot before, SetUpRecipe recipe, string kind, DateTimeOffset started)
    {
        SetUpSnapshot now = Look(recipe);
        List<string> appeared = now.Existing.Except(before.Existing).ToList();
        return new SetUpRecordEntry
        {
            Key = recipe.Key,
            Kind = kind,
            State = SetUpRecordState.Installed,
            Started = started,
            Finished = DateTimeOffset.UtcNow,
            Created = appeared.Where(recipe.Removes.Contains).ToList(),
            CreatedFolders = appeared.Where(path => !recipe.Removes.Contains(path)).ToList(),
            PathEntries = now.PathEntries.Except(before.PathEntries).ToList(),
        };
    }

    private static bool SomethingIsAt(string path)
    {
        try
        {
            File.GetAttributes(path);
            return true;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    // ---- The teacher's search path --------------------------------------------

    private List<string> EntriesThere(SetUpRecipe recipe)
    {
        string[] written = Split(_world.ReadUserPath());
        return recipe.PathEntries.Where(entry => written.Any(one => IsEntry(one, entry))).ToList();
    }

    private static string[] Split(string? path) => path is null ? [] : path.Split(';');

    /// <summary>Whether one part of the search path, as it is written, names the recipe's folder.</summary>
    private bool IsEntry(string written, string entry) =>
        string.Equals(
            Environment.ExpandEnvironmentVariables(written.Trim().Trim('"')).TrimEnd('\\', '/'),
            _places.InHome(entry), StringComparison.OrdinalIgnoreCase);

    // ---- Taking away ----------------------------------------------------------

    /// <summary>
    /// Takes away what <paramref name="entry"/> says its set-up added, and
    /// nothing else (<c>record.removeRule</c>): what it made, then its part of
    /// the search path, then the folders it made that are empty, deepest first.
    /// </summary>
    public SetUpRemoval TakeAway(SetUpRecordEntry entry, SetUpRecipe recipe)
    {
        int paths = 0, folders = 0, lines = 0, notFound = 0, shared = 0, failures = 0, refused = 0;
        foreach (string path in entry.Created)
        {
            if (!recipe.Removes.Contains(path)) { refused++; continue; }
            string full = _places.InHome(path);
            try
            {
                if (SomethingIsAt(full))
                {
                    HeldFiles.RemoveAskingAgain(() => Remove(full));
                    paths++;
                }
                foreach (string older in LeftByUpdates(path, full, recipe))
                {
                    HeldFiles.RemoveAskingAgain(() => Remove(older));
                    paths++;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { failures++; }
        }

        IReadOnlyList<SetUpRecordEntry> all = Read() ?? [];
        foreach (string line in entry.PathEntries)
        {
            if (!recipe.PathEntries.Contains(line)) { refused++; continue; }
            if (all.Any(other => other.Key != entry.Key && other.PathEntries.Contains(line))) { shared++; continue; }
            try
            {
                if (TakeOffTheSearchPath(line)) lines++; else notFound++;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { failures++; }
        }

        IReadOnlyList<string> watched = WatchedPaths(recipe);
        foreach (string folder in entry.CreatedFolders.OrderByDescending(folder => folder.Length))
        {
            if (!watched.Contains(folder) || recipe.Removes.Contains(folder)) { refused++; continue; }
            string full = _places.InHome(folder);
            try
            {
                if (!Directory.Exists(full) || Directory.EnumerateFileSystemEntries(full).Any()) continue;
                HeldFiles.RemoveAskingAgain(() => Directory.Delete(full));
                folders++;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { failures++; }
        }
        return new SetUpRemoval
        {
            RemovedPaths = paths, RemovedFolders = folders, StartUpLinesRemoved = lines, StartUpLinesNotFound = notFound,
            StartUpLinesShared = shared, Failures = failures, Refused = refused,
        };
    }

    /// <summary>
    /// The older programs its own updates left beside a program this set-up made
    /// (<c>programs[].updatesLeave</c>). They come after the set-up, so the
    /// record cannot name them; beside a program it does not name, they are the teacher's.
    /// </summary>
    private static string[] LeftByUpdates(string path, string full, SetUpRecipe recipe)
    {
        string? named = recipe.Programs.FirstOrDefault(program => program.Path == path)?.UpdatesLeave;
        string? folder = Path.GetDirectoryName(full);
        if (named is null || !Directory.Exists(folder)) return [];
        // The whole name, so that one a teacher gave a copy of their own is never it.
        var name = new Regex("^" + Regex.Escape(named).Replace("<number>", "[0-9]+") + "\\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return Directory.GetFiles(folder).Where(file => name.IsMatch(Path.GetFileName(file))).ToArray();
    }

    /// <summary>
    /// A link inside a folder goes and what it leads to stays. On .NET 9 a folder
    /// that holds a junction (Codex's package does) is refused once the junction
    /// has gone (dotnet/runtime 86249), so its caller must ask again.
    /// </summary>
    private static void Remove(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.Directory) != 0) Directory.Delete(path, recursive: true);
        else File.Delete(path);
    }

    /// <summary>Leaves every other part exactly as it is written. False when it is not there any more.</summary>
    private bool TakeOffTheSearchPath(string entry)
    {
        string[] written = Split(_world.ReadUserPath());
        string[] kept = written.Where(one => !IsEntry(one, entry)).ToArray();
        if (kept.Length == written.Length) return false;
        string rest = string.Join(';', kept);
        _world.WriteUserPath(rest.Length == 0 ? null : rest);
        return true;
    }
}

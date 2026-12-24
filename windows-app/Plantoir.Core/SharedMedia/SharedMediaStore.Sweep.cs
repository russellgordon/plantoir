using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.SharedMedia;

/// <summary>
/// The sweep (#912 W7a): the mac's <c>sweep</c>, <c>kept</c>, <c>leftover</c>,
/// <c>gatherSweepInputs</c>, <c>SweepRecord</c>, <c>readSweepRecord</c> and
/// <c>encodeSweepRecord</c> (<c>SharedMediaStore.swift</c> 1014 to 1379). It deletes in
/// the store only what <see cref="SharedMediaSweepRule.Decide"/> decides from what it
/// gathers, and nothing when it cannot be sure.
/// </summary>
public sealed partial class SharedMediaStore
{
    // ---- Types ---------------------------------------------------------------------

    /// <summary>
    /// What a sweep did: the mac's <c>SweepResult</c> without <c>bytesFreed</c>, since
    /// nothing on Windows shows a size and nothing reads it.
    /// </summary>
    public sealed record SweepResult(SharedMediaSweepRule.KeptEverything? KeptEverything, int FilesDeleted,
                                     int ListsRemoved, int FilesFoundUnneededForTheFirstTime, int LeftoversRemoved);

    /// <summary>
    /// This computer's sweep record, <c>file-formats.json</c> → <c>sharedMediaStore.layout</c>
    /// → <c>sweep-&lt;computer&gt;.json</c>: the mac's <c>SweepRecord</c>.
    /// </summary>
    public sealed record SweepRecord
    {
        // ---- Stored properties -----------------------------------------------------

        public IReadOnlyDictionary<string, DateTimeOffset> UnneededSince { get; init; } =
            new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);

        public bool Shared { get; init; }

        public IReadOnlyDictionary<string, DateTimeOffset> ListsFirstSeen { get; init; } =
            new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);

        // ---- Functions -------------------------------------------------------------

        /// <summary>
        /// A record's bytes read as the mac's <c>readSweepRecord</c> reads them. A record
        /// that cannot be read (no bytes, not JSON, another format) is an empty one: every
        /// file starts its wait again, which only ever keeps files longer.
        /// </summary>
        public static SweepRecord Read(byte[]? data)
        {
            try
            {
                return ReadOrThrow(data);
            }
            catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException)
            {
                // A repeated key, or a value of a kind the record does not hold: as the
                // mac's readSweepRecord, a record that cannot be read is an empty one.
                return new SweepRecord();
            }
        }

        private static SweepRecord ReadOrThrow(byte[]? data)
        {
            if (data is null)
            {
                return new SweepRecord();
            }
            JsonObject? record;
            try
            {
                record = JsonNode.Parse(data) as JsonObject;
            }
            catch (JsonException)
            {
                return new SweepRecord();
            }
            if (record is null || !IsFormatOne(record["format"]))
            {
                return new SweepRecord();
            }
            bool shared = false;
            if (record["sharedWithAnotherComputer"] is JsonValue sharedValue
                && sharedValue.GetValueKind() is JsonValueKind.True or JsonValueKind.False)
            {
                shared = sharedValue.GetValue<bool>();
            }
            return new SweepRecord
            {
                UnneededSince = MomentsIn(record["unneededSince"]),
                Shared = shared,
                ListsFirstSeen = MomentsIn(record["listsFirstSeen"]),
            };
        }

        /// <summary>The record a decision leaves, as the format spells it: keys in ordinal order, moments by <see cref="SharedMediaMoments.Text"/>.</summary>
        public static byte[] Encode(SharedMediaSweepRule.Decision decision, string computer)
        {
            JsonObject record = new()
            {
                ["computer"] = computer,
                ["format"] = SharedMediaList.FormatNumber,
                ["listsFirstSeen"] = MomentsObject(decision.ListsFirstSeen),
                ["sharedWithAnotherComputer"] = decision.SharedWithAnotherComputer,
                ["unneededSince"] = MomentsObject(decision.UnneededSince),
            };
            return JsonSerializer.SerializeToUtf8Bytes(record);
        }

        private static bool IsFormatOne(JsonNode? node)
        {
            if (node is not JsonValue value || value.GetValueKind() != JsonValueKind.Number)
            {
                return false;
            }
            return value.TryGetValue(out long number) && number == SharedMediaList.FormatNumber;
        }

        /// <summary>
        /// A <c>{name: moment}</c> object, or nothing at all when it is not one whose every
        /// value is text (the mac's <c>as? [String: String]</c>); a text that is not a
        /// moment is passed over.
        /// </summary>
        private static Dictionary<string, DateTimeOffset> MomentsIn(JsonNode? node)
        {
            Dictionary<string, DateTimeOffset> moments = new(StringComparer.Ordinal);
            if (node is not JsonObject entries)
            {
                return moments;
            }
            foreach (KeyValuePair<string, JsonNode?> entry in entries)
            {
                if (entry.Value is not JsonValue value || value.GetValueKind() != JsonValueKind.String)
                {
                    return new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
                }
            }
            foreach (KeyValuePair<string, JsonNode?> entry in entries)
            {
                DateTimeOffset? moment = SharedMediaMoments.Read(entry.Value!.GetValue<string>());
                if (moment is DateTimeOffset found)
                {
                    moments[entry.Key] = found;
                }
            }
            return moments;
        }

        private static JsonObject MomentsObject(IReadOnlyDictionary<string, DateTimeOffset> moments)
        {
            List<string> names = [];
            foreach (string name in moments.Keys)
            {
                names.Add(name);
            }
            names.Sort(StringComparer.Ordinal);
            JsonObject result = new();
            foreach (string name in names)
            {
                result[name] = SharedMediaMoments.Text(moments[name]);
            }
            return result;
        }
    }

    /// <summary>A folder the sweep must list and cannot: the mac's <c>SweepGatherProblem.couldNotRead</c>.</summary>
    private sealed class SweepGatherProblem(string what) : Exception(what)
    {
        public string What { get; } = what;
    }

    // ---- Stored properties ---------------------------------------------------------

    /// <summary>Which kept-everything lines this run of the process has written, by the store's folder and the line's words.</summary>
    private static readonly HashSet<string> s_keptLinesWritten = new(StringComparer.Ordinal);

    private static readonly object s_keptLinesGate = new();

    // ---- Computed properties -------------------------------------------------------

    /// <summary>This computer's own sweep record.</summary>
    public string SweepRecordPath => Path.Combine(StoreFolder, SharedMediaNames.SweepRecordOf(_computer));

    // ---- Functions: sweeping -------------------------------------------------------

    /// <summary>
    /// Deletes the store files nothing needs any more, by <see cref="SharedMediaSweepRule"/>.
    /// Never waits: when a backup or a restore holds the lock, it deletes nothing. No store
    /// folder is no sweep. Any folder or list it cannot read stops it with nothing deleted.
    /// The order is the mac's: store files, then this computer's record, then lists and
    /// pending lists, then a crash's leftovers. Writes its own trail line, as the mac's
    /// <c>sweep</c> does (#912 W14): <c>shared backup Media swept</c> with the removals when
    /// pictures or leftovers went; a kept-everything line by <see cref="Kept"/>'s bounds.
    /// </summary>
    public SweepResult Sweep()
    {
        if (!Directory.Exists(StoreFolder) && !File.Exists(StoreFolder))
        {
            return new SweepResult(null, 0, 0, 0, 0);
        }
        using SharedMediaLock? storeLock = SharedMediaLock.ExclusiveIfFree(LockPath);
        if (storeLock is null)
        {
            return Kept(new SharedMediaSweepRule.KeptEverything(SharedMediaSweepRule.KeptEverythingReason.TheStoreIsBusy, null));
        }

        SharedMediaSweepRule.Inputs inputs;
        try
        {
            inputs = GatherSweepInputs();
        }
        catch (SweepGatherProblem problem)
        {
            return Kept(new SharedMediaSweepRule.KeptEverything(SharedMediaSweepRule.KeptEverythingReason.TheStoreCouldNotBeRead, problem.What));
        }
        catch (Exception error)
        {
            // Every other error keeps everything, as the mac's catch-all in sweep().
            return Kept(new SharedMediaSweepRule.KeptEverything(SharedMediaSweepRule.KeptEverythingReason.TheStoreCouldNotBeRead, error.Message));
        }
        SharedMediaSweepRule.Decision decision = SharedMediaSweepRule.Decide(inputs);
        if (decision.KeptEverything is SharedMediaSweepRule.KeptEverything why)
        {
            return Kept(why);
        }

        int deleted = 0;
        foreach (string relativePath in decision.EntriesToDelete)
        {
            if (RemoveDecidedFile(Path.Combine(FilesFolder, relativePath.Replace('/', Path.DirectorySeparatorChar))))
            {
                deleted += 1;
            }
        }
        int firstTime = 0;
        foreach (string relativePath in decision.UnneededSince.Keys)
        {
            if (!inputs.UnneededSince.ContainsKey(relativePath))
            {
                firstTime += 1;
            }
        }
        try
        {
            WriteWhole(SweepRecord.Encode(decision, _computer), SweepRecordPath);
        }
        catch (SharedMediaProblem) { }   // the mac's try?: the next sweep starts these waits again
        int removed = 0;
        foreach (string fileName in decision.ListFilesToRemove)
        {
            // "lists/…" or "pending/…", inside the store.
            if (RemoveDecidedFile(Path.Combine(StoreFolder, fileName.Replace('/', Path.DirectorySeparatorChar))))
            {
                removed += 1;
            }
        }
        int leftoversRemoved = 0;
        foreach (string path in decision.LeftoversToRemove)
        {
            if (RemoveDecidedLeftover(Path.Combine(CoursesFolder, path.Replace('/', Path.DirectorySeparatorChar))))
            {
                leftoversRemoved += 1;
            }
        }
        SweepResult result = new SweepResult(null, deleted, removed, firstTime, leftoversRemoved);
        if (ActivityTrail.SweptLineIsWritten(deleted, leftoversRemoved))
        {
            ActivityTrail.Note(ActivityTrail.Event.SharedMediaSwept, ActivityTrail.SharedMediaSweptLine(result));
        }
        return result;
    }

    /// <summary>
    /// A sweep that kept everything. The trail stays bounded now that a sweep follows every
    /// delete, every saved copy and every opening of a folder (#912 W14, the mac's 785b-8):
    /// a busy store writes NO line (a backup or a restore was running, and the next sweep
    /// runs), and any other reason writes its line once per store per line of text per run
    /// of the process.
    /// </summary>
    private SweepResult Kept(SharedMediaSweepRule.KeptEverything why)
    {
        SweepResult result = new SweepResult(why, 0, 0, 0, 0);
        if (why.Reason == SharedMediaSweepRule.KeptEverythingReason.TheStoreIsBusy)
        {
            return result;
        }
        string line = ActivityTrail.SharedMediaSweptLine(result);
        string key = StoreFolder + "\n" + line;
        bool isNew;
        lock (s_keptLinesGate)
        {
            isNew = s_keptLinesWritten.Add(key);
        }
        if (isNew)
        {
            ActivityTrail.Note(ActivityTrail.Event.SharedMediaSwept, line);
        }
        return result;
    }

    /// <summary>
    /// A crash's leftover in <paramref name="folder"/>, by its path from <c>courses</c>,
    /// when its name is one only this store writes for a moment; null otherwise.
    /// </summary>
    private static SharedMediaSweepRule.Leftover? Leftover(string name, string folder, string prefix)
    {
        if (!name.StartsWith(".writing-", StringComparison.Ordinal)
            && !name.StartsWith(SharedMediaFiles.IncomingPrefix, StringComparison.Ordinal))
        {
            return null;
        }
        string path = Path.Combine(folder, name);
        FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
        if (!info.Exists)
        {
            return null;
        }
        DateTimeOffset modified = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
        return new SharedMediaSweepRule.Leftover(prefix + "/" + name, modified);
    }

    /// <summary>Everything the rule needs, read from disk under the exclusive lock: the mac's <c>gatherSweepInputs</c>.</summary>
    private SharedMediaSweepRule.Inputs GatherSweepInputs()
    {
        DateTimeOffset now = _clock();
        string storePrefix = SharedMediaNames.BackupsFolder + "/" + SharedMediaNames.StoreFolder;
        List<SharedMediaSweepRule.Leftover> leftovers = [];

        // files/<aa>/<entry>
        List<SharedMediaSweepRule.StoreEntry> entries = [];
        if (Directory.Exists(FilesFolder))
        {
            foreach (string group in NamesIn(FilesFolder, SharedMediaNames.FilesFolder))
            {
                string groupFolder = Path.Combine(FilesFolder, group);
                if (!Directory.Exists(groupFolder))
                {
                    continue;
                }
                foreach (string name in NamesIn(groupFolder, SharedMediaNames.FilesFolder + "/" + group))
                {
                    string? checksum = null;
                    if (SharedMediaList.IsChecksum(name) && name.StartsWith(group, StringComparison.Ordinal) && group.Length == 2)
                    {
                        checksum = name;
                    }
                    entries.Add(new SharedMediaSweepRule.StoreEntry(
                        group + "/" + name, checksum, name.StartsWith(SharedMediaFiles.IncomingPrefix, StringComparison.Ordinal)));
                }
            }
        }

        // The store's own root: temporary records and other computers' sweep records.
        bool anotherSweepRecord = false;
        string ownRecordName = SharedMediaNames.SweepRecordOf(_computer);
        foreach (string name in NamesInOrNone(StoreFolder))
        {
            SharedMediaSweepRule.Leftover? found = Leftover(name, StoreFolder, storePrefix);
            if (found is not null)
            {
                leftovers.Add(found);
            }
            if (SharedMediaNames.IsSweepRecordName(name) && !string.Equals(name, ownRecordName, StringComparison.Ordinal))
            {
                anotherSweepRecord = true;
            }
        }

        // Every small backup zip in _backups\<any folder>\, placeholders too.
        List<SharedMediaSweepRule.BackupSeen> backups = [];
        HashSet<string> zipsPresent = new(StringComparer.Ordinal);
        foreach (string folder in NamesIn(BackupsFolder, SharedMediaNames.BackupsFolder))
        {
            if (folder.StartsWith('.'))
            {
                continue;
            }
            string courseBackups = Path.Combine(BackupsFolder, folder);
            if (!Directory.Exists(courseBackups))
            {
                continue;
            }
            string folderPrefix = SharedMediaNames.BackupsFolder + "/" + folder;
            foreach (string name in NamesIn(courseBackups, folderPrefix))
            {
                if (name.StartsWith(".writing-", StringComparison.Ordinal) && name.EndsWith(".zip", StringComparison.Ordinal))
                {
                    SharedMediaSweepRule.Leftover? found = Leftover(name, courseBackups, folderPrefix);
                    if (found is not null)
                    {
                        leftovers.Add(found);
                        continue;
                    }
                }
                string? zipName = null;
                string? zipPath = null;
                if (SharedMediaNames.IsSmallBackupName(name))
                {
                    zipName = name;
                    zipPath = Path.Combine(courseBackups, name);
                }
                else
                {
                    zipName = SharedMediaNames.SmallBackupNameBehindPlaceholder(name);
                }
                if (zipName is null)
                {
                    continue;
                }
                zipsPresent.Add(zipName);
                SharedMediaList? list = null;
                try
                {
                    list = ListOfBackupNamed(zipName, zipPath);
                }
                catch (Exception) { }   // the mac's try?: a backup that cannot be read stops the sweep in the rule
                backups.Add(new SharedMediaSweepRule.BackupSeen(zipName, list?.Checksums, list?.Host));
            }
        }

        // lists/
        List<SharedMediaSweepRule.ListWithoutItsZip> withoutZips = [];
        List<SharedMediaSweepRule.HoldSeen> holds = [];
        List<string> unreadable = [];
        string listsPrefix = SharedMediaNames.ListsFolder + "/";
        if (Directory.Exists(ListsFolder))
        {
            foreach (string name in NamesIn(ListsFolder, SharedMediaNames.ListsFolder))
            {
                SharedMediaSweepRule.Leftover? found = Leftover(name, ListsFolder, storePrefix + "/" + SharedMediaNames.ListsFolder);
                if (found is not null)
                {
                    leftovers.Add(found);
                    continue;
                }
                if (name.StartsWith('.') || !name.EndsWith(".json", StringComparison.Ordinal))
                {
                    continue;
                }
                string path = Path.Combine(ListsFolder, name);
                string? backupZip = SharedMediaNames.ZipNameOfBackupList(name);
                if (backupZip is not null)
                {
                    if (zipsPresent.Contains(backupZip))
                    {
                        continue;
                    }
                    SharedMediaList? list = ReadListOrNull(path);
                    if (list is null)
                    {
                        unreadable.Add(listsPrefix + name);
                        continue;
                    }
                    withoutZips.Add(new SharedMediaSweepRule.ListWithoutItsZip(listsPrefix + name, list.WrittenAt, list.Checksums, list.Host));
                }
                else if (SharedMediaNames.StepIdOfUndoList(name) is not null)
                {
                    SharedMediaHold? hold = ReadHoldOrNull(path);
                    if (hold is null || hold.Kind != SharedMediaHoldKind.Undo)
                    {
                        unreadable.Add(listsPrefix + name);
                        continue;
                    }
                    holds.Add(new SharedMediaSweepRule.HoldSeen(listsPrefix + name, hold, WriterIsRunningHere: false));
                }
                else
                {
                    // A list this version does not know: it may protect anything.
                    unreadable.Add(listsPrefix + name);
                }
            }
        }

        // pending/
        string pendingPrefix = SharedMediaNames.PendingFolder + "/";
        if (Directory.Exists(PendingFolder))
        {
            foreach (string name in NamesIn(PendingFolder, SharedMediaNames.PendingFolder))
            {
                SharedMediaSweepRule.Leftover? found = Leftover(name, PendingFolder, storePrefix + "/" + SharedMediaNames.PendingFolder);
                if (found is not null)
                {
                    leftovers.Add(found);
                    continue;
                }
                if (name.StartsWith('.') || !name.EndsWith(".json", StringComparison.Ordinal))
                {
                    continue;
                }
                SharedMediaHold? hold = ReadHoldOrNull(Path.Combine(PendingFolder, name));
                if (hold is null || hold.Kind != SharedMediaHoldKind.Pending)
                {
                    unreadable.Add(pendingPrefix + name);
                    continue;
                }
                bool running = false;
                if (string.Equals(hold.Host, _computer, StringComparison.Ordinal))
                {
                    running = _processIsRunning(hold.Pid);
                }
                holds.Add(new SharedMediaSweepRule.HoldSeen(pendingPrefix + name, hold, running));
            }
        }

        // The sweep writes this record again whole, so one that is there and will not be
        // read stops it (#1037): read as empty, it would forget the store is shared.
        Plantoir.Core.Models.HeldFiles.FileBytes recordRead = Plantoir.Core.Models.HeldFiles.ReadBytes(SweepRecordPath);
        if (recordRead.Outcome == Plantoir.Core.Models.HeldFiles.ReadOutcome.CouldNotReadNow)
        {
            throw new SweepGatherProblem(SweepRecordPath);
        }
        SweepRecord record = SweepRecord.Read(recordRead.Data);
        return new SharedMediaSweepRule.Inputs
        {
            StoreEntries = entries,
            Backups = backups,
            ListsWithoutTheirZips = withoutZips,
            Holds = holds,
            UnreadableListFiles = unreadable,
            UnneededSince = record.UnneededSince,
            Now = now,
            ThisComputer = _computer,
            SharedWithAnotherComputer = record.Shared,
            AnotherComputersSweepRecordIsThere = anotherSweepRecord,
            ListsFirstSeen = record.ListsFirstSeen,
            Leftovers = leftovers,
        };
    }

    /// <summary>The names in a folder, in ordinal order; a folder that cannot be listed stops the sweep, naming <paramref name="what"/>.</summary>
    private static List<string> NamesIn(string folder, string what)
    {
        List<string> names = [];
        try
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(folder))
            {
                names.Add(Path.GetFileName(path));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            throw new SweepGatherProblem(what);
        }
        names.Sort(StringComparer.Ordinal);
        return names;
    }

    /// <summary>The names in a folder, or none when it cannot be listed (the store's own root, as the mac's <c>?? []</c>).</summary>
    private static List<string> NamesInOrNone(string folder)
    {
        try
        {
            return NamesIn(folder, folder);
        }
        catch (SweepGatherProblem)
        {
            return [];
        }
    }

    private static byte[]? ReadBytesOrNull(string path)
    {
        try
        {
            return File.ReadAllBytes(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static SharedMediaList? ReadListOrNull(string path)
    {
        byte[]? data = ReadBytesOrNull(path);
        if (data is null)
        {
            return null;
        }
        try
        {
            return SharedMediaList.Decode(data);
        }
        catch (SharedMediaListException)
        {
            return null;
        }
    }

    private static SharedMediaHold? ReadHoldOrNull(string path)
    {
        byte[]? data = ReadBytesOrNull(path);
        if (data is null)
        {
            return null;
        }
        try
        {
            return SharedMediaHold.Decode(data);
        }
        catch (SharedMediaListException)
        {
            return null;
        }
    }

    /// <summary>
    /// Deletes one file the rule decided, clearing a read-only attribute first only when
    /// one is set; true when it is gone. A delete that fails is not counted and stops nothing.
    /// </summary>
    private static bool RemoveDecidedFile(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return false;
            }
            FileAttributes attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
            }
            File.Delete(path);
            return !File.Exists(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>A crash's leftover the rule decided: a file, or a folder another computer's writer left (the mac's <c>removeItem</c>).</summary>
    private static bool RemoveDecidedLeftover(string path)
    {
        if (!Directory.Exists(path))
        {
            return RemoveDecidedFile(path);
        }
        try
        {
            Directory.Delete(path, recursive: true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

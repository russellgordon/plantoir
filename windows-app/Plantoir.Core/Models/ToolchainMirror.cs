namespace Plantoir.Core.Models;

/// <summary>
/// Keeps a working folder's launchers and .toolchain/ recipe mirrored from
/// the app's bundled copies. The launchers hash .toolchain to name the
/// image, so a changed recipe rebuilds the image and recreates the
/// container — one updater (the app) drives every layer. Extraneous files
/// are REMOVED from the mirror: they would change the hash and force
/// rebuilds for nothing.
///
/// <para><b>This class only copies; it decides nothing about WHEN.</b> Since
/// #473 the once-per-folder-per-process rule, the background thread the copy
/// runs on and the question "may this folder be built from yet?" all belong
/// to <see cref="ToolchainReadiness"/>. The launchers (six small files) are
/// still refreshed synchronously on every <c>WorkspaceViewModel.Reload()</c>
/// by <see cref="RefreshLaunchers"/>; the recipe (thousands of files, about
/// two minutes on the first launch after an update on an i5-8365U) is not.</para>
/// </summary>
public static class ToolchainMirror
{
    /// <summary>The launchers the Windows app installs and refreshes.</summary>
    public static readonly IReadOnlyList<string> Launchers = new[]
    {
        "setup.ps1", "preview.ps1", "deploy.ps1",
        "setup.bat", "preview.bat", "deploy.bat",
    };

    /// <summary>Root files of the recipe (beyond the launchers).</summary>
    public static readonly IReadOnlyList<string> RecipeRootFiles = new[]
    {
        "Dockerfile",
        "setup.sh", "preview.sh", "deploy.sh",
        "setup.bat", "preview.bat", "deploy.bat",
        "setup.ps1", "preview.ps1", "deploy.ps1",
    };

    public static readonly IReadOnlyList<string> RecipeFolders = new[] { "patches", "scripts", "support", "contracts" };

    /// <summary>
    /// What one mirror pass did: files copied or removed, and files it could
    /// NOT copy or remove — with the FIRST of those and why, which is what
    /// the trail line names. A pass with any failure leaves the folder not
    /// ready (#473): before, every failure was swallowed and returned 0, so a
    /// half-copied recipe was taken for a fresh one for the rest of the run.
    /// <para><see cref="Compared"/> counts the files that already had a copy
    /// and were compared with it; <see cref="ReadInFull"/> the ones among them
    /// that had to be READ to answer (#559). The second is the number a slow
    /// pass is explained by: 1.7.1 → 1.7.2 changed 14 files and read about
    /// 12,700 of them twice, in 131.6 s, and the old line said only "14".</para>
    /// </summary>
    public readonly record struct CopyResult(int Changed, int Failed,
                                             string? FirstFailedPath = null, string? FirstProblem = null,
                                             Exception? FirstError = null)
    {
        /// <summary>Files that already had a copy, compared with it.</summary>
        public int Compared { get; init; }

        /// <summary>Of <see cref="Compared"/>, the files read in full to compare them.</summary>
        public int ReadInFull { get; init; }

        /// <summary>
        /// The seconds an UPDATE of Plantoir added to this pass (#836), or 0
        /// when no update changed the tools (<see cref="MirrorPass.AnUpdateChangedATool"/>).
        /// Never read off <see cref="Changed"/>: an ordinary pass changes
        /// files too (27 of them as measured, 2026-12-24; most likely compiled
        /// Python a build left, a deduction and not listed on disk). And
        /// never the whole pass: it took about 9 s there with nothing to do,
        /// update or not (<see cref="MirrorPass.Working"/> says what is counted).
        /// </summary>
        public double SecondsForAnUpdate { get; init; }

        public static CopyResult operator +(CopyResult a, CopyResult b) =>
            new(a.Changed + b.Changed, a.Failed + b.Failed,
                a.FirstFailedPath ?? b.FirstFailedPath,
                a.FirstFailedPath is not null ? a.FirstProblem : b.FirstProblem,
                a.FirstFailedPath is not null ? a.FirstError : b.FirstError)
            {
                Compared = a.Compared + b.Compared,
                ReadInFull = a.ReadInFull + b.ReadInFull,
                SecondsForAnUpdate = a.SecondsForAnUpdate + b.SecondsForAnUpdate,
            };

        /// <summary>One file that could not be copied or removed, and why.
        /// The exception itself is kept for a reader that must say the reason
        /// WITHOUT the path .NET puts in its message (the guidance notice,
        /// <see cref="AgentGuidance.SystemReason"/>).</summary>
        public static CopyResult OneFailure(string path, Exception error) => new(0, 1, path, error.Message, error);
    }

    /// <summary>
    /// Refreshes any launcher that ALREADY exists in the folder and differs
    /// byte for byte from the bundled copy. A folder with no launchers has
    /// never been initialized — that is the picker's business. Returns the
    /// refreshed names, sorted.
    /// </summary>
    public static List<string> RefreshLaunchers(string workspacePath, string bundledRoot)
    {
        var refreshed = new List<string>();
        foreach (string name in Launchers)
        {
            string destination = Path.Combine(workspacePath, name);
            string source = Path.Combine(bundledRoot, name);
            var srcInfo = new FileInfo(source);
            var dstInfo = new FileInfo(destination);
            if (!srcInfo.Exists || !dstInfo.Exists) continue;
            try
            {
                if (srcInfo.Length == dstInfo.Length)
                {
                    byte[] srcBytes = File.ReadAllBytes(source);
                    if (srcBytes.AsSpan().SequenceEqual(File.ReadAllBytes(destination)))
                    {
                        CopyModificationDate(srcInfo, dstInfo);
                        continue;
                    }
                }
                File.Copy(source, destination, overwrite: true);
                CopyModificationDate(srcInfo, new FileInfo(destination));
                refreshed.Add(name);
            }
            catch { }   // a read-only folder is unusual but not fatal
        }
        refreshed.Sort(StringComparer.Ordinal);
        return refreshed;
    }

    /// <summary>Whether a folder is a working folder, and so gets a .toolchain at all.</summary>
    public static bool IsAWorkingFolder(string workspacePath) =>
        File.Exists(Path.Combine(workspacePath, Workspace.MarkerLauncher));

    // ---- The fingerprints that let a pass compare without reading (#559) ----

    /// <summary>
    /// The manifest the build writes beside the bundled recipe
    /// (<c>Toolchain\.hashes</c>, Plantoir.csproj → <c>WriteToolchainHashes</c>):
    /// one line per file, relative path, length, last-write time in UTC ticks
    /// and SHA-256. It sits at the recipe's root, which is neither a
    /// <see cref="RecipeRootFiles"/> entry nor in a <see cref="RecipeFolders"/>
    /// folder, so it is never mirrored into a working folder.
    /// </summary>
    public const string ManifestName = ".hashes";

    /// <summary>One file's length, last-write time (UTC ticks) and SHA-256 (lower-case hex).</summary>
    internal readonly record struct Fingerprint(long Length, long WriteTicksUtc, string Sha256)
    {
        /// <summary>
        /// Whether this fingerprint is still the file's: same length, same
        /// last-write time within the 2 ms <see cref="FilesLookIdentical"/>
        /// allows. A fingerprint whose file has moved on is not used at all —
        /// the pass reads the file instead, as it did before #559.
        /// </summary>
        public bool StillDescribes(FileInfo file) =>
            file.Exists && file.Length == Length
            && Math.Abs(file.LastWriteTimeUtc.Ticks - WriteTicksUtc) < TimeSpan.TicksPerMillisecond * 2;

        /// <summary>
        /// Whether this MANIFEST entry still describes an INSTALLED bundled
        /// file: same length, and a time no later than the manifest's and less
        /// than 2 s earlier. The installer rounds every file's time DOWN to
        /// 2 s (Inno's TimeStampRounding default; measured 3,000 of 3,000
        /// installed files on a 2 s boundary) and a zip stores DOS times,
        /// rounded down the same way, while the manifest holds the build
        /// tree's exact ticks — so the 2 ms check would never trust an
        /// installed bundle, the one case #559 exists for. One-sided and
        /// under 2 s: a time LATER than the manifest's, or 2 s or more
        /// earlier, is a file that moved on. Nobody edits the bundle in
        /// place; the index side keeps the 2 ms check, because that time is
        /// the copy's own exact stamp.
        /// </summary>
        public bool StillDescribesInstalled(FileInfo file)
        {
            if (!file.Exists || file.Length != Length) return false;
            long roundedDownBy = WriteTicksUtc - file.LastWriteTimeUtc.Ticks;
            return roundedDownBy >= 0 && roundedDownBy < InstallerRounding.Ticks;
        }
    }

    /// <summary>How far an installer or a zip may round a bundled file's time down (#559).</summary>
    internal static readonly TimeSpan InstallerRounding = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Where a working folder's index lives: the manifest last applied to its
    /// <c>.toolchain</c>, with each copy's OWN time recorded. Under
    /// <see cref="AppDataRoot"/> rather than beside <c>.toolchain</c>, so the
    /// teacher never sees it, it does not travel with a copied folder, and a
    /// <c>--state-dir</c> run keeps its own.
    /// </summary>
    internal static string IndexPathFor(string workspacePath) =>
        Path.Combine(IndexFolder, FolderContainers.FolderIdentifier(workspacePath) + ManifestName);

    /// <summary>The name of the folder the indexes are kept in, beside <c>builds</c>.</summary>
    public const string IndexFolderName = "toolchain-index";

    /// <summary>
    /// The folder every index lives in, and the one the app prunes once a
    /// launch (#735). Public so the suite can compare it with the REAL folder:
    /// under <c>dotnet test</c> <see cref="AppDataRoot"/> is redirected to a
    /// scratch folder, and the test that proves a prune there never reaches
    /// the teacher's own indexes has to be able to fail.
    /// </summary>
    public static string IndexFolder => AppDataRoot.Combine(IndexFolderName);

    /// <summary>How long an index may go unused before the prune removes it (#735, mac #683).</summary>
    public static readonly TimeSpan UnusedIndexLimit = TimeSpan.FromDays(90);

    /// <summary>How old a leftover temporary index must be before the prune removes it.</summary>
    public static readonly TimeSpan LeftoverTemporaryLimit = TimeSpan.FromDays(1);

    /// <summary>
    /// Marks an index USED (#735, the Windows half of mac #683): its write time
    /// set to now. Called by every pass right after it READS the index,
    /// whether or not the pass then rewrites it, because a pass with nothing
    /// to change never rewrites it, and a folder opened every day would
    /// otherwise look unused after ninety. NTFS last-access times are not a
    /// substitute: Windows updates them lazily, or not at all where they are
    /// turned off. Best effort; it never creates a file that is not there.
    /// </summary>
    internal static void MarkIndexUsed(string indexPath, DateTime nowUtc)
    {
        try
        {
            if (File.Exists(indexPath)) File.SetLastWriteTimeUtc(indexPath, nowUtc);
        }
        catch { }
    }

    /// <summary>
    /// Removes, from <paramref name="indexFolder"/> and nothing below it,
    /// every <c>*.hashes</c> unused for more than <see cref="UnusedIndexLimit"/>
    /// and every leftover <c>*.hashes.&lt;pid&gt;.tmp</c> (the shape
    /// <see cref="WriteFingerprints"/> uses, left only by an interrupted write)
    /// older than <see cref="LeftoverTemporaryLimit"/>. Plain files only: a
    /// folder, a link or any other name is left alone. The folder is an
    /// argument with NO default, so a caller has to say which one it means;
    /// the app passes <see cref="IndexFolder"/> once a launch. Best effort;
    /// answers how many files it removed.
    ///
    /// <para><b>An index the app still knows is never removed by age</b>
    /// (<paramref name="keep"/>: the ids of the folders the settings name, see
    /// <see cref="IndexIdsToKeep"/>). Before 1.9.3 nothing marked an index
    /// used, and a pass with nothing to change never rewrote it, so on the
    /// first 1.9.3 launch an index's write time is the date of its folder's
    /// last toolchain CHANGE, not of its last use. A folder opened every day
    /// and last changed more than ninety days ago would otherwise lose its
    /// index to a prune racing the window's first pass, and pay a full read
    /// of every copy (about 100 s cold on the i5-8365U) the morning after the
    /// update. Null means the known folders could not be read: nothing is
    /// removed by age that launch. A known folder that is GONE is the builds
    /// sweep's to remove. Leftover temporary files go by age whatever their
    /// name.</para>
    ///
    /// <para>A wrongly removed index costs one pass that reads every copy
    /// once; a dead one costs up to the manifest's size. The race with a pass
    /// reading the same index (removed between its read and its mark) ends
    /// the same way: the next pass reads in full and writes it again.</para>
    /// </summary>
    public static int PruneIndexes(string indexFolder, DateTime nowUtc, IReadOnlySet<string>? keep)
    {
        int removed = 0;
        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(indexFolder, "*", SearchOption.TopDirectoryOnly).ToList(); }
        catch { return 0; }
        foreach (string file in files)
        {
            try
            {
                string name = Path.GetFileName(file);
                TimeSpan limit;
                if (name.EndsWith(ManifestName, StringComparison.OrdinalIgnoreCase))
                {
                    if (keep is null || keep.Contains(name[..^ManifestName.Length])) continue;
                    limit = UnusedIndexLimit;
                }
                else if (IsLeftoverTemporary(name)) limit = LeftoverTemporaryLimit;
                else continue;
                var info = new FileInfo(file);
                if ((info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) continue;
                if (nowUtc - info.LastWriteTimeUtc <= limit) continue;
                info.Delete();
                removed++;
            }
            catch { }
        }
        return removed;
    }

    /// <summary>
    /// The index ids (<see cref="FolderContainers.FolderIdentifier"/>) of every
    /// working folder the settings at <paramref name="settingsPath"/> name:
    /// the last working folder, the remembered windows and Open Recent, the
    /// same folders <see cref="Assist.MachineWork.KnownFolders"/> reads plus
    /// the recent list, and WITHOUT dropping one that is not there just now
    /// (a USB stick that is out; a folder truly gone is the builds sweep's).
    /// Read here rather than through <see cref="AppSettings.Load"/>, which
    /// answers fresh defaults for a file it cannot read, so that "cannot be
    /// read" is told apart from "names nothing": null when the file is
    /// missing or cannot be read or parsed. Case-insensitive.
    /// </summary>
    public static IReadOnlySet<string>? IndexIdsToKeep(string settingsPath)
    {
        AppSettings? settings;
        try
        {
            if (!File.Exists(settingsPath)) return null;
            settings = Newtonsoft.Json.JsonConvert.DeserializeObject<AppSettings>(File.ReadAllText(settingsPath));
        }
        catch { return null; }
        if (settings is null) return null;

        var folders = new List<string?> { settings.WorkspacePath };
        foreach (var window in settings.RememberedWindows ?? new()) folders.Add(window?.Path);
        foreach (string folder in settings.RecentWorkingFolders ?? new()) folders.Add(folder);

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string? folder in folders)
        {
            if (string.IsNullOrWhiteSpace(folder)) continue;
            try { ids.Add(FolderContainers.FolderIdentifier(folder)); }
            catch { }
        }
        return ids;
    }

    /// <summary><c>&lt;id&gt;.hashes.&lt;pid&gt;.tmp</c>: what <see cref="WriteFingerprints"/> writes first.</summary>
    private static bool IsLeftoverTemporary(string name)
    {
        if (!name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) return false;
        string withoutTmp = name[..^".tmp".Length];
        int dot = withoutTmp.LastIndexOf('.');
        if (dot <= 0) return false;
        string pid = withoutTmp[(dot + 1)..];
        return pid.Length > 0 && pid.All(char.IsAsciiDigit)
            && withoutTmp[..dot].EndsWith(ManifestName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reads a manifest or index; null when there is none or it cannot be read.
    /// A line that does not parse is skipped: that file is simply read, as before #559.</summary>
    internal static Dictionary<string, Fingerprint>? ReadFingerprints(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var entries = new Dictionary<string, Fingerprint>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadLines(path))
            {
                string[] parts = line.Split('\t');
                if (parts.Length != 4) continue;
                if (!long.TryParse(parts[1], System.Globalization.NumberStyles.None,
                                   System.Globalization.CultureInfo.InvariantCulture, out long length)) continue;
                if (!long.TryParse(parts[2], System.Globalization.NumberStyles.None,
                                   System.Globalization.CultureInfo.InvariantCulture, out long ticks)) continue;
                if (parts[3].Length != 64) continue;
                entries[parts[0]] = new Fingerprint(length, ticks, parts[3].ToLowerInvariant());
            }
            return entries;
        }
        catch { return null; }
    }

    /// <summary>Writes an index whole or not at all: a temporary file beside it, then a rename over it.</summary>
    internal static void WriteFingerprints(string path, IReadOnlyDictionary<string, Fingerprint> entries)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        string temporary = path + "." + Environment.ProcessId + ".tmp";
        var lines = entries
            .OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase)
            .Select(e => string.Create(System.Globalization.CultureInfo.InvariantCulture,
                                       $"{e.Key}\t{e.Value.Length}\t{e.Value.WriteTicksUtc}\t{e.Value.Sha256}"));
        try
        {
            File.WriteAllLines(temporary, lines);
            HeldFiles.Replace(temporary, path, () => File.Move(temporary, path, overwrite: true));
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
        }
    }

    /// <summary>
    /// What one <see cref="RefreshToolchain"/> pass knows without reading: the
    /// bundle's manifest, the folder's index from the last pass, and the index
    /// this pass is building. A file is compared WITHOUT reading only when
    /// both fingerprints still describe their files; anything else is read,
    /// exactly as before #559.
    /// </summary>
    internal sealed class MirrorPass
    {
        private readonly Dictionary<string, Fingerprint>? _bundled;
        private readonly Dictionary<string, Fingerprint>? _applied;

        public MirrorPass(Dictionary<string, Fingerprint>? bundled, Dictionary<string, Fingerprint>? applied)
        {
            _bundled = bundled;
            _applied = applied;
        }

        /// <summary>The index this pass leaves: every copy whose content is known, with its own time.</summary>
        public Dictionary<string, Fingerprint> Next { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The bundled file's hash, if the manifest still describes it.</summary>
        public string? BundledHash(string relative, FileInfo source) =>
            _bundled is not null && _bundled.TryGetValue(relative, out var entry) && entry.StillDescribesInstalled(source)
                ? entry.Sha256 : null;

        /// <summary>The copy's hash, if the last pass's index still describes it.</summary>
        public string? AppliedHash(string relative, FileInfo copy) =>
            _applied is not null && _applied.TryGetValue(relative, out var entry) && entry.StillDescribes(copy)
                ? entry.Sha256 : null;

        /// <summary>
        /// Records the copy as holding <paramref name="sha256"/>, with the time
        /// <paramref name="copy"/> holds. After a stamp the caller passes a
        /// FRESH FileInfo, so the time is read back from the disk rather than
        /// assumed: <see cref="CopyModificationDate"/> swallows a failure, and
        /// a copy whose stamp did not take is recorded with the time it has.
        /// </summary>
        public void Remember(string relative, FileInfo copy, string sha256)
        {
            try
            {
                if (copy.Exists) Next[relative] = new Fingerprint(copy.Length, copy.LastWriteTimeUtc.Ticks, sha256);
            }
            catch { }
        }

        /// <summary>
        /// The time spent on work a pass with nothing to do never does (#836).
        /// How the two are told apart: EVERY pass lists both folders, looks once
        /// at each file and its copy (<see cref="SyncDirectory"/>, and
        /// <see cref="SyncFile"/> for the root files, that finds them
        /// identical), and removes what a build left behind; none of that is
        /// here. A file NOT identical in that look is here from its second
        /// look on, whether it is then hashed, read, stamped or copied: an
        /// update gives nearly every tool a new time, so thousands come this
        /// way. So are the removal of a file an earlier pass put there, and
        /// writing the index.
        /// </summary>
        public TimeSpan Working { get; private set; }

        /// <summary>Counts the time since <paramref name="started"/> (a <c>Stopwatch</c> timestamp) as <see cref="Working"/>.</summary>
        public void WorkedSince(long started) => Working += System.Diagnostics.Stopwatch.GetElapsedTime(started);

        /// <summary>
        /// Whether this pass changed a tool because Plantoir was updated
        /// (#836): the tools this Plantoir carries against those the folder
        /// had, file by file, from the manifest and the index.
        /// </summary>
        public bool AnUpdateChangedATool { get; private set; }

        /// <summary>
        /// A tool was copied. An update's when the last pass put other content
        /// there, or when the folder never had the file. NOT when the index
        /// holds the very content now copied (the copy was edited or deleted
        /// by hand), and not when either side is unknown: then nothing is claimed.
        /// </summary>
        public void Copied(string relative, string? bundledHash, bool thereWasACopy)
        {
            if (_applied is null || bundledHash is null) return;
            if (_applied.TryGetValue(relative, out var had) ? had.Sha256 != bundledHash : !thereWasACopy)
                AnUpdateChangedATool = true;
        }

        /// <summary>
        /// A file the bundle does not carry was removed. An update's only when
        /// an earlier pass had put it there; a build's own leftovers never were.
        /// </summary>
        /// <param name="started">When the removal began: an update's is timed.</param>
        public void Removed(string relative, long started)
        {
            if (_applied is null || !_applied.ContainsKey(relative)) return;
            AnUpdateChangedATool = true;
            WorkedSince(started);
        }

        /// <summary>Whether <see cref="Next"/> says anything the index on disk does not.</summary>
        public bool IndexChanged()
        {
            if (_applied is null) return Next.Count > 0;   // nothing known before, and nothing known now: no file
            if (_applied.Count != Next.Count) return true;
            foreach (var (key, value) in Next)
            {
                if (!_applied.TryGetValue(key, out var old) || old != value) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Mirrors the full recipe into &lt;workspace&gt;/.toolchain — but only for a
    /// folder that already IS a workspace — in place, file by file (only what
    /// differs is written). Synchronous and unguarded: call it through
    /// <see cref="ToolchainReadiness.Ensure"/>, which runs it off the UI
    /// thread, once per folder per process, and says when it is done.
    /// <para>Since #559 it compares by fingerprint where it can (<see cref="MirrorPass"/>),
    /// and writes the folder's index once, whole, when the pass failed nothing.</para>
    /// </summary>
    public static CopyResult RefreshToolchain(string workspacePath, string bundledRoot)
    {
        if (!IsAWorkingFolder(workspacePath)) return default;

        string toolchainRoot = Path.Combine(workspacePath, ".toolchain");
        string? indexPath = null;
        try { indexPath = IndexPathFor(workspacePath); } catch { }
        var applied = indexPath is null ? null : ReadFingerprints(indexPath);
        // #735: marked used at READ time, whether or not this pass rewrites it,
        // so the launch prune never takes the index of a folder still opened.
        if (applied is not null) MarkIndexUsed(indexPath!, DateTime.UtcNow);
        var pass = new MirrorPass(ReadFingerprints(Path.Combine(bundledRoot, ManifestName)), applied);
        var result = default(CopyResult);
        foreach (string name in RecipeRootFiles)
            result += SyncFile(Path.Combine(bundledRoot, name), Path.Combine(toolchainRoot, name), null, pass, name);
        foreach (string folder in RecipeFolders)
            result += SyncDirectory(Path.Combine(bundledRoot, folder), Path.Combine(toolchainRoot, folder), pass, folder);
        if (result.Failed == 0 && indexPath is not null && pass.IndexChanged())
        {
            // Best effort: a missing index costs the next pass reads, never correctness.
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            try { WriteFingerprints(indexPath, pass.Next); } catch { }
            pass.WorkedSince(started);
        }
        if (pass.AnUpdateChangedATool)
            result = result with { SecondsForAnUpdate = pass.Working.TotalSeconds };
        // Named from the working folder down (".toolchain\scripts\x.py"): the
        // part worth reading, and no user name to redact.
        if (result.FirstFailedPath is { } failed)
        {
            try { result = result with { FirstFailedPath = Path.GetRelativePath(workspacePath, failed) }; }
            catch { }
        }
        return result;
    }

    /// <summary>Whether two files can be taken for the same file without reading them.</summary>
    internal static bool FilesLookIdentical(FileInfo srcInfo, FileInfo dstInfo)
    {
        if (!srcInfo.Exists || !dstInfo.Exists) return false;
        if (srcInfo.Length != dstInfo.Length) return false;
        return Math.Abs((srcInfo.LastWriteTimeUtc - dstInfo.LastWriteTimeUtc).TotalSeconds) < 0.002;
    }

    /// <summary>
    /// Copy when missing or byte-different; never touch an identical file.
    /// A copy that throws is COUNTED as a failure rather than swallowed.
    /// <para>With a <paramref name="pass"/> (<see cref="RefreshToolchain"/>
    /// only, since #559), a same-length copy whose time differs is compared by
    /// hash when the manifest and the index both still describe their files;
    /// by hashing the copy alone when only the manifest does; and otherwise by
    /// reading both, as it always was. Without one — the agent guidance's
    /// skills, which have no manifest — this is exactly the pre-#559 code.</para>
    /// </summary>
    internal static CopyResult SyncFile(string source, string destination, HashSet<string>? createdDirs = null,
                                        MirrorPass? pass = null, string? relative = null)
    {
        // From the top, the second look included: SyncDirectory sends only
        // files that are not identical (#836, MirrorPass.Working).
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        bool nothingToDo = false;
        try
        {
            var srcInfo = new FileInfo(source);
            if (!srcInfo.Exists) { nothingToDo = true; return default; }
            string? bundledHash = pass is not null && relative is not null ? pass.BundledHash(relative, srcInfo) : null;
            var dstInfo = new FileInfo(destination);
            bool compared = dstInfo.Exists;
            bool read = false;
            if (dstInfo.Exists)
            {
                if (FilesLookIdentical(srcInfo, dstInfo))
                {
                    nothingToDo = true;   // a root file, as on every pass
                    if (bundledHash is not null) pass!.Remember(relative!, dstInfo, bundledHash);
                    return new CopyResult(0, 0) { Compared = 1 };
                }
                if (srcInfo.Length == dstInfo.Length)
                {
                    bool? same = null;
                    if (bundledHash is not null)
                    {
                        string? appliedHash = pass!.AppliedHash(relative!, dstInfo);
                        if (appliedHash is null)
                        {
                            read = true;
                            appliedHash = Sha256Of(destination);
                        }
                        same = appliedHash == bundledHash;
                    }
                    else
                    {
                        read = true;
                        byte[] sourceBytes = File.ReadAllBytes(source);
                        same = sourceBytes.AsSpan().SequenceEqual(File.ReadAllBytes(destination));
                    }
                    if (same == true)
                    {
                        CopyModificationDate(srcInfo, dstInfo);
                        if (bundledHash is not null) pass!.Remember(relative!, new FileInfo(destination), bundledHash);
                        return new CopyResult(0, 0) { Compared = 1, ReadInFull = read ? 1 : 0 };
                    }
                }
            }
            string? dir = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(dir))
            {
                if (createdDirs is null || createdDirs.Add(dir))
                    Directory.CreateDirectory(dir);
            }
            File.Copy(source, destination, overwrite: true);
            CopyModificationDate(srcInfo, new FileInfo(destination));
            if (bundledHash is not null) pass!.Remember(relative!, new FileInfo(destination), bundledHash);
            if (relative is not null) pass?.Copied(relative, bundledHash, thereWasACopy: compared);
            return new CopyResult(1, 0) { Compared = compared ? 1 : 0, ReadInFull = read ? 1 : 0 };
        }
        catch (Exception error) { return CopyResult.OneFailure(destination, error); }
        finally { if (!nothingToDo) pass?.WorkedSince(started); }
    }

    private static string Sha256Of(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16,
                                          FileOptions.SequentialScan);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static void CopyModificationDate(FileInfo src, FileInfo dst)
    {
        try { File.SetLastWriteTimeUtc(dst.FullName, src.LastWriteTimeUtc); } catch { }
    }

    /// <summary>
    /// A true mirror: copy what differs AND delete what should not be there.
    /// Copies and deletes that fail are counted in <see cref="CopyResult.Failed"/>.
    /// <paramref name="pass"/> and <paramref name="relativeRoot"/> (the folder's
    /// name inside the recipe) are given by <see cref="RefreshToolchain"/> only.
    /// </summary>
    internal static CopyResult SyncDirectory(string sourceRoot, string destinationRoot,
                                             MirrorPass? pass = null, string? relativeRoot = null)
    {
        var result = default(CopyResult);
        var sourceRelatives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var createdDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(sourceRoot))
        {
            var srcDir = new DirectoryInfo(sourceRoot);
            foreach (var fileInfo in srcDir.EnumerateFiles("*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(sourceRoot, fileInfo.FullName);
                sourceRelatives.Add(relative);
                string destFile = Path.Combine(destinationRoot, relative);
                string? key = pass is not null && relativeRoot is not null ? Path.Combine(relativeRoot, relative) : null;
                var dstInfo = new FileInfo(destFile);
                if (dstInfo.Exists && FilesLookIdentical(fileInfo, dstInfo))
                {
                    if (key is not null && pass!.BundledHash(key, fileInfo) is { } hash) pass.Remember(key, dstInfo, hash);
                    result += new CopyResult(0, 0) { Compared = 1 };
                    continue;
                }
                result += SyncFile(fileInfo.FullName, destFile, createdDirs, pass, key);
            }
        }
        if (Directory.Exists(destinationRoot))
        {
            var dstDir = new DirectoryInfo(destinationRoot);
            foreach (var fileInfo in dstDir.EnumerateFiles("*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(destinationRoot, fileInfo.FullName);
                if (sourceRelatives.Contains(relative)) continue;
                try
                {
                    long started = System.Diagnostics.Stopwatch.GetTimestamp();
                    fileInfo.Delete();
                    if (relativeRoot is not null) pass?.Removed(Path.Combine(relativeRoot, relative), started);
                    result += new CopyResult(1, 0);
                }
                catch (Exception error) { result += CopyResult.OneFailure(fileInfo.FullName, error); }
            }
        }
        return result;
    }


    /// <summary>
    /// Sets an empty folder up as a working folder: launchers copied in,
    /// courses/ created, and .toolchain/ populated. Throws with teacher-facing
    /// wording on failure. The recipe is copied through
    /// <see cref="ToolchainReadiness.Ensure"/> and WAITED for, so a window
    /// already copying into the same folder is joined rather than raced, and
    /// a copy that failed earlier is tried again. Call it off the UI thread
    /// (the picker does).
    /// </summary>
    public static void InitializeWorkspace(string workspacePath, string bundledRoot)
    {
        foreach (string name in Launchers)
        {
            string source = Path.Combine(bundledRoot, name);
            if (!File.Exists(source))
                throw new InvalidOperationException(
                    $"Part of the app’s built-in setup files is missing ({name}) — please reinstall the app.");
            File.Copy(source, Path.Combine(workspacePath, name), overwrite: true);
        }
        Directory.CreateDirectory(Workspace.CoursesDirectory(workspacePath));
        ToolchainReadiness.Ensure(workspacePath, bundledRoot, retryAFailedCopy: true).GetAwaiter().GetResult();
    }
}

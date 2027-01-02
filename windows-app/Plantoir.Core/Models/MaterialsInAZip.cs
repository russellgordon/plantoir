using System.IO.Compression;
using System.Security.Cryptography;

namespace Plantoir.Core.Models;

/// <summary>
/// A course's materials in an archive or a backup of it (#1257;
/// <c>course-management.json</c> → <c>backups.materials</c>; the mac's
/// <c>MaterialsInAZip</c>): a folder of their own beside the course's at the
/// top of the zip.
/// </summary>
internal static class MaterialsInAZip
{
    /// <summary>No course's folder can have this name: a code has no underscore.</summary>
    internal const string NameInTheZip = "_Materials";

    /// <summary>Whether an entry of a zip, named with /, is the materials' folder or in it.</summary>
    internal static bool IsAmongThem(string entryName) =>
        entryName == NameInTheZip || entryName.StartsWith(NameInTheZip + "/", StringComparison.Ordinal);

    /// <summary>Each file of the materials in an open zip, by its place in their folder, with / between names.</summary>
    internal static IEnumerable<(string Place, ZipArchiveEntry Entry)> FilesOf(ZipArchive zip)
    {
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            string name = entry.FullName.Replace('\\', '/');
            if (IsAmongThem(name) && !name.EndsWith('/') && name.Length > NameInTheZip.Length) yield return (name[(NameInTheZip.Length + 1)..], entry);
        }
    }

    /// <summary>What the course in an open zip records of its materials folder; null when it records nothing.</summary>
    internal static string? RecordIn(ZipArchive zip)
    {
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            string name = entry.FullName.Replace('\\', '/');
            if (IsAmongThem(name) || !name.EndsWith("/.internal/handouts/handouts.json", StringComparison.Ordinal) || name.Count(letter => letter == '/') != 3) continue;
            using var reader = new StreamReader(entry.Open());
            return reader.ReadToEnd();
        }
        return null;
    }

    /// <summary>Whether a zip holds the folder for materials, an empty one too. False for a file that is no zip, or cannot be read.</summary>
    internal static bool AreIn(string zipPath)
    {
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(zipPath);
            return zip.Entries.Any(entry => IsAmongThem(entry.FullName.Replace('\\', '/')));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { return false; }
    }

    /// <summary>
    /// Whether a zip holds a file of materials that is not in the course's
    /// folder for them, so that deleting the zip would lose it. By name alone:
    /// neither the zip's files nor the folder's are read. True when it cannot
    /// be told; false for a file that is gone, or is no zip.
    /// </summary>
    /// <param name="courseDirectory">The course's own record says where the folder is; with the course gone, the one in the zip does.</param>
    internal static bool AreOnlyIn(string zipPath, string courseDirectory)
    {
        if (!File.Exists(zipPath)) return false;
        try
        {
            using ZipArchive? zip = OpenIfAZip(zipPath);
            if (zip is null) return false;
            List<(string Place, ZipArchiveEntry Entry)> files = FilesOf(zip).ToList();
            if (files.Count == 0) return false;
            string folder = FolderOf(RecordIn(zip), courseDirectory);
            foreach ((string place, _) in files)
                if (!File.Exists(FileIn(folder, place))) return true;
            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException) { return true; }
    }

    /// <summary>The course's folder for materials: as the course records it, or, with the course gone, as the one in the zip does.</summary>
    internal static string FolderOf(string? recordInTheZip, string courseDirectory) =>
        (Directory.Exists(courseDirectory)
            ? MaterialsFolder.LocationOf(courseDirectory)
            : MaterialsFolder.LocationRecordedAs(recordInTheZip, courseDirectory)).Path;

    private static string FileIn(string folder, string place) => Path.Combine(folder, place.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Whether a zip holds any file of materials, read from its list of names. True when it cannot be told; false for a file that is gone, or is no zip.</summary>
    internal static bool MayHoldAny(string zipPath)
    {
        if (!File.Exists(zipPath)) return false;
        try
        {
            using ZipArchive? zip = OpenIfAZip(zipPath);
            return zip is not null && FilesOf(zip).Any();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException) { return true; }
    }

    /// <summary>
    /// Compares every file of a zip's materials with the one in the course's
    /// folder for them, and returns what was seen there; null when one is not
    /// there, is another version, or cannot be read. It reads them all, so it
    /// is never called while the Undo list is locked:
    /// <see cref="MaterialsSeen.AreStillThere"/> is what is asked there.
    /// </summary>
    internal static MaterialsSeen? SeenWhole(string zipPath, string courseDirectory)
    {
        try
        {
            using ZipArchive? zip = OpenIfAZip(zipPath);
            if (zip is null) return null;
            string? record = RecordIn(zip);
            string folder = FolderOf(record, courseDirectory);
            var files = new List<MaterialsSeen.OneFile>();
            foreach ((string place, ZipArchiveEntry entry) in FilesOf(zip))
            {
                // Its length and time first: one saved while it is being
                // compared then shows as changed afterwards.
                if (MaterialsSeen.OneFile.At(FileIn(folder, place)) is not { } file || !IsTheSame(entry, file.Path)) return null;
                files.Add(file);
            }
            return new MaterialsSeen(record, folder, files);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException) { return null; }
    }

    private static ZipArchive? OpenIfAZip(string path)
    {
        try { return ZipFile.OpenRead(path); }
        catch (InvalidDataException) { return null; }
    }

    private static bool IsTheSame(ZipArchiveEntry entry, string file)
    {
        using var there = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (there.Length != entry.Length) return false;
        using Stream held = entry.Open();
        return MaterialsComingBack.HoldTheSame(held, there);
    }

    /// <summary>
    /// Compares one file unpacked from a zip with the checksum the zip has for
    /// it, which .NET's own unpacking never looks at: a damaged backup or
    /// archive is refused, as the mac's unpacker refuses it, and never put in a
    /// course's folder as its work.
    /// </summary>
    internal static void CheckItIsWhole(ZipArchiveEntry entry, string unpacked)
    {
        using var file = new FileStream(unpacked, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length != entry.Length || ChecksumOf(file) != entry.Crc32) throw new InvalidDataException("a file is not whole in the zip");
    }

    /// <summary>The checksum a zip keeps of each file (CRC-32).</summary>
    internal static uint ChecksumOf(Stream file)
    {
        uint[] table = new uint[256];
        for (uint number = 0; number < 256; number++)
        {
            uint value = number;
            for (int bit = 0; bit < 8; bit++) value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;
            table[number] = value;
        }
        uint sum = 0xFFFFFFFFu;
        byte[] block = new byte[1_048_576];
        for (int read = file.Read(block, 0, block.Length); read > 0; read = file.Read(block, 0, block.Length))
            for (int at = 0; at < read; at++) sum = table[(sum ^ block[at]) & 0xFF] ^ (sum >> 8);
        return ~sum;
    }

    // ---- What goes in ------------------------------------------------------------------

    /// <summary>
    /// The folder a zip of the course takes in, or null: none is there, or it
    /// is inside the course and so in the zip already. Throws when its work
    /// would be left out: what <see cref="MaterialsHolds.OnDisk(string)"/>
    /// says, asked again here because a drive can go between the two, or a
    /// folder that cannot be read.
    /// </summary>
    internal static string? FolderFor(string courseDirectory) => FolderFor(courseDirectory, LastWorkingFolder.DriveIsNotConnected);

    internal static string? FolderFor(string courseDirectory, Func<string, bool> driveIsNotConnected)
    {
        string folder = MaterialsFolder.LocationOf(courseDirectory).Path;
        switch (MaterialsHolds.OnDisk(courseDirectory, driveIsNotConnected))
        {
            case MaterialsHold.DriveIsNotConnected:
                throw new MaterialsNotCopiedException(MaterialsNotCopiedException.Cause.DriveIsNotConnected, folder);
            case MaterialsHold.HoldsTheCourses:
                throw new MaterialsNotCopiedException(MaterialsNotCopiedException.Cause.HoldsTheCourses, folder,
                                                      course: ReferenceCourse.KeptOnDisk(courseDirectory) ?? Path.GetFileName(courseDirectory));
        }
        if (MaterialsFolder.PartsUnder(courseDirectory, folder) is not null) return null;
        try
        {
            return (File.GetAttributes(folder) & FileAttributes.Directory) != 0 ? folder : null;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new MaterialsNotCopiedException(MaterialsNotCopiedException.Cause.CouldNotBeRead, folder);
        }
    }

    /// <summary>
    /// The bytes the materials add to an archive of the course. They go
    /// straight into the zip, so they need no other room on the working
    /// folder's disk.
    /// </summary>
    internal static long Bytes(string courseDirectory)
    {
        try { return FolderFor(courseDirectory) is { } folder ? BytesIn(folder) : 0; }
        catch (MaterialsNotCopiedException) { return 0; }   // the copy itself says so
    }

    private static long BytesIn(string folder)
    {
        long total = 0;
        try
        {
            foreach (string file in FilesIn(folder)) total += new FileInfo(file).Length;
            foreach (string sub in FoldersIn(folder)) total += BytesIn(sub);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }   // the copy itself says so
        return total;
    }

    private static IEnumerable<string> FilesIn(string folder) =>
        Directory.EnumerateFiles(folder).Where(file => Path.GetFileName(file) != ".DS_Store");

    /// <summary>
    /// A link is <see cref="FileSystemInfo.LinkTarget"/> not null, never the
    /// reparse-point attribute alone: a folder OneDrive keeps can carry that
    /// attribute and is not a link, and its work would be left out of the copy
    /// with nothing said.
    /// </summary>
    private static IEnumerable<string> FoldersIn(string folder) =>
        Directory.EnumerateDirectories(folder).Where(sub => new DirectoryInfo(sub).LinkTarget is null);

    /// <summary>
    /// Puts a copy of <paramref name="folder"/> in the zip being written, whole
    /// but for <c>.DS_Store</c>. Returns what was read of each file, for
    /// <see cref="ReadBack"/>. A full disk keeps its own error; anything that
    /// cannot be read is a <see cref="MaterialsNotCopiedException"/>, and the
    /// caller then has no zip at all.
    /// </summary>
    internal static IReadOnlyDictionary<string, string> Add(ZipArchive zip, string folder)
    {
        var copied = new Dictionary<string, string>(StringComparer.Ordinal);
        try { AddFolder(zip, folder, NameInTheZip, folder, copied); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException && !RestoreSwap.SaysTheDiskIsFull(error))
        {
            throw new MaterialsNotCopiedException(MaterialsNotCopiedException.Cause.CouldNotBeRead, folder, inner: error);
        }
        return copied;
    }

    private static void AddFolder(ZipArchive zip, string folder, string name, string materials, Dictionary<string, string> copied)
    {
        // Its own entry, so that an empty folder comes back too.
        zip.CreateEntry(name + "/");
        foreach (string file in FilesIn(folder))
        {
            string entryName = name + "/" + Path.GetFileName(file);
            copied[entryName] = AddFile(zip, file, entryName, materials);
        }
        foreach (string sub in FoldersIn(folder)) AddFolder(zip, sub, name + "/" + Path.GetFileName(sub), materials, copied);
    }

    /// <summary>One file, and the SHA-256 of what was read of it. Only a failure to read names the file.</summary>
    private static string AddFile(ZipArchive zip, string file, string entryName, string materials)
    {
        using FileStream from = OpenToRead(file, materials);
        ZipArchiveEntry entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        DateTime changed = File.GetLastWriteTime(file);
        // The years a zip can write.
        if (changed.Year is >= 1980 and <= 2107) entry.LastWriteTime = changed;
        using Stream to = entry.Open();
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] block = new byte[1_048_576];
        while (true)
        {
            int read;
            try { read = from.Read(block, 0, block.Length); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw CouldNotBeRead(file, materials, error); }
            if (read == 0) return Convert.ToHexStringLower(hash.GetHashAndReset());
            hash.AppendData(block, 0, read);
            to.Write(block, 0, read);
        }
    }

    /// <summary>A file open in Word is read all the same. One held against every reader is asked again for a moment (#1043).</summary>
    private static FileStream OpenToRead(string file, string materials)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
            catch (IOException error) when (HeldFiles.IsSharingViolation(error) && HeldFiles.WaitBeforeTryingAgain(attempt)) { }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw CouldNotBeRead(file, materials, error); }
        }
    }

    private static MaterialsNotCopiedException CouldNotBeRead(string file, string materials, Exception error) =>
        new(MaterialsNotCopiedException.Cause.CouldNotBeRead, materials, Path.GetFileName(file), error);

    /// <summary>
    /// Reads the copy back, each file against what was read of it, before the
    /// zip counts as made: nothing is ever removed on the strength of a copy
    /// that is not whole.
    /// </summary>
    internal static void ReadBack(string zipPath, string folder, IReadOnlyDictionary<string, string> copied)
    {
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(zipPath);
            foreach ((string name, string hash) in copied)
            {
                ZipArchiveEntry entry = zip.GetEntry(name) ?? throw new InvalidDataException("a file is not in the zip");
                using Stream stream = entry.Open();
                if (Convert.ToHexStringLower(SHA256.HashData(stream)) != hash) throw new InvalidDataException("a file is not whole in the zip");
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new MaterialsNotCopiedException(MaterialsNotCopiedException.Cause.CouldNotBeRead, folder, inner: error);
        }
    }
}

/// <summary>
/// A course's materials as they were when a zip of them was compared with the
/// folder, file by file (<see cref="MaterialsInAZip.SeenWhole"/>): the folder,
/// and each file's length and time. It never changes, so any thread may read it.
/// </summary>
internal sealed class MaterialsSeen(string? recordInTheZip, string folder, IReadOnlyList<MaterialsSeen.OneFile> files)
{
    internal sealed record OneFile(string Path, long Length, DateTime Changed)
    {
        /// <summary>The file as it is now; null when there is none.</summary>
        internal static OneFile? At(string path)
        {
            var file = new FileInfo(path);
            return file.Exists ? new OneFile(path, file.Length, file.LastWriteTimeUtc) : null;
        }
    }

    /// <summary>
    /// Whether the course still has the same folder, with every one of those
    /// files in it unchanged since. No file is opened, so it may be asked while
    /// the Undo list is locked. False when it cannot be told.
    /// </summary>
    internal bool AreStillThere(string courseDirectory)
    {
        try
        {
            return string.Equals(MaterialsInAZip.FolderOf(recordInTheZip, courseDirectory), folder, StringComparison.OrdinalIgnoreCase)
                   && files.All(file => OneFile.At(file.Path) == file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }
}

/// <summary>
/// No zip was made and nothing was changed, because the course's materials
/// could not go into it (rulings 376 to 378 and 384; <c>course-management.json</c>
/// → <c>backups.materials.wording.notCopied</c>; the mac's <c>MaterialsNotCopied</c>).
/// </summary>
/// <remarks>
/// Its message is the first paragraph, for the activity record. A teacher
/// reads <see cref="Paragraphs"/>. An assistant never meets it: its own copy
/// takes in no materials.
/// </remarks>
public sealed class MaterialsNotCopiedException : Exception
{
    public enum Cause { DriveIsNotConnected, CouldNotBeRead, HoldsTheCourses }

    public Cause Why { get; }

    /// <summary>The materials folder's own name.</summary>
    public string FolderName { get; }

    /// <summary>The name of the file that could not be read, when it is known.</summary>
    public string? FileName { get; }

    /// <summary>The course as a teacher reads it: named only for a folder that holds the courses.</summary>
    private readonly string _course;

    internal MaterialsNotCopiedException(Cause why, string folder, string? fileName = null, Exception? inner = null, string course = "")
        : base(Said(why, NameOf(folder), fileName, course)[0], inner)
    {
        Why = why;
        _course = course;
        FolderName = NameOf(folder);
        FileName = fileName;
    }

    /// <summary>Under the title, which says that nothing was done.</summary>
    public IReadOnlyList<string> Paragraphs => Said(Why, FolderName, FileName, _course);

    private static string NameOf(string folder) => Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));

    // course-management.json → backups.materials.wording.notCopied
    private static readonly string[] DriveIsNotConnectedTemplates =
    [
        "Its materials folder, “{FOLDER}”, is on a drive that is not connected.",
        "Connect the drive, then choose Try Again.",
    ];
    private static readonly string[] FileCouldNotBeReadTemplates =
    [
        "Plantoir could not read “{FILE}” in its materials folder, “{FOLDER}”.",
        "Check that the file opens, then choose Try Again.",
    ];
    private static readonly string[] AFileCouldNotBeReadTemplates =
    [
        "Plantoir could not read a file in its materials folder, “{FOLDER}”.",
        "Check that every file in the folder opens, then choose Try Again.",
    ];

    /// <summary>One found to hold the courses only at the copy is never said in an alert: the command greys, and the reason shows in place. The activity record has that same reason.</summary>
    private static string[] Said(Cause why, string folder, string? file, string course)
    {
        if (why == Cause.HoldsTheCourses) return [MaterialsHolds.RemoveButtonHelp(MaterialsHold.HoldsTheCourses, course)!];
        string[] templates = why switch
        {
            Cause.DriveIsNotConnected => DriveIsNotConnectedTemplates,
            _ => file is null ? AFileCouldNotBeReadTemplates : FileCouldNotBeReadTemplates,
        };
        return [.. templates.Select(template => template.Replace("{FOLDER}", folder).Replace("{FILE}", file ?? ""))];
    }

    // wording.notCopied.titles; a restore's is RestoreWholeCourseWording.NotRestoredTitle.
    public static string NotRemovedTitle(string course) => "{CODE} was not removed.".Replace("{CODE}", course);
    public static string NotBackedUpTitle(string course) => "{CODE} was not backed up.".Replace("{CODE}", course);
    public static string GroupNotRemovedTitle(string group) => "The group “{GROUP}” was not removed.".Replace("{GROUP}", group);
}

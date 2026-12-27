using System.IO.Compression;

namespace Plantoir.Core.Models;

/// <summary>
/// The sections of the courses in Archived, as one window shows them (#1002 d,
/// ruling 79; <c>shared-rules.json → referenceCourses.groups.archived.theCoursesRow</c>,
/// the mac's <c>ArchivedCourseSections</c>). An archive's name says its course
/// and its moment, never its sections; the settings inside the zip name them.
/// Asked on the window's own thread; only the zip is read off it.
/// </summary>
public sealed class ArchivedCourseSections
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>By the archive's path. An archive does not change, so what was read is kept.</summary>
    private readonly Dictionary<string, IReadOnlyList<int>> _read = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _beingRead = new(StringComparer.OrdinalIgnoreCase);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The section numbers under an archived course, in order: none until they are read.</summary>
    public IReadOnlyList<int> Of(ArchivedItem item) => _read.GetValueOrDefault(item.FilePath) ?? [];

    /// <summary>
    /// The course has been opened: its sections are read, once. A zip that
    /// could not be read is not kept, so the next opening tries again.
    /// </summary>
    /// <returns>Whether there is something new to draw.</returns>
    public async Task<bool> ReadWhenOpened(ArchivedItem item)
    {
        if (!item.IsCourse || _read.ContainsKey(item.FilePath) || !_beingRead.Add(item.FilePath)) return false;
        try
        {
            if (await Task.Run(() => InsideTheZip(item)) is not { } numbers) return false;
            _read[item.FilePath] = numbers;
            return true;
        }
        finally { _beingRead.Remove(item.FilePath); }
    }

    /// <summary>What the course's own settings in the zip name, or null when they could not be read. Nothing is unpacked, and the zip can be moved or deleted meanwhile.</summary>
    private static List<int>? InsideTheZip(ArchivedItem item)
    {
        try
        {
            using var file = new FileStream(item.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            string settingsName = item.CourseCode + "/" + RestoreSwap.SettingsFileName;
            ZipArchiveEntry? settings = zip.Entries.FirstOrDefault(
                entry => string.Equals(entry.FullName.Replace('\\', '/'), settingsName, StringComparison.OrdinalIgnoreCase));
            if (settings is null) return null;
            using Stream stream = settings.Open();
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return CourseConfiguration.FromBytes(bytes.ToArray()).SectionNumbers;
        }
        catch (Exception) { return null; }   // nothing is said: the course opens on nothing
    }
}

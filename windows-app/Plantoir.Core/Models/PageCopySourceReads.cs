using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// Which courses a Copy a Page pass is reading from right now, in this app
/// (#826, the mac's <c>PageCopySourceReads</c>). A copy that only reads must
/// not make its source busy for its own previews, so it takes no
/// <see cref="CourseActivity"/> record; a replace swaps the source's folder,
/// so it asks this as well.
/// </summary>
public static class PageCopySourceReads
{
    // ---- Stored properties ---------------------------------------------------------

    private static readonly object Gate = new();

    /// <summary>How many passes are reading each course folder, by its real path. Only under <see cref="Gate"/>.</summary>
    private static readonly Dictionary<string, int> Readers = new(StringComparer.OrdinalIgnoreCase);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>A pass reads from the course until the result is disposed, however it ends.</summary>
    public static IDisposable Begin(string courseDirectory)
    {
        string key = KeyOf(courseDirectory);
        lock (Gate) Readers[key] = Readers.GetValueOrDefault(key) + 1;
        return new Reading(key);
    }

    /// <summary>Whether a pass is reading from the course.</summary>
    public static bool IsReading(string courseDirectory)
    {
        string key = KeyOf(courseDirectory);
        lock (Gate) return Readers.ContainsKey(key);
    }

    private static string KeyOf(string courseDirectory) =>
        Path.TrimEndingDirectorySeparator(FolderContainers.PhysicalPath(courseDirectory));

    private sealed class Reading(string key) : IDisposable
    {
        private string? _key = key;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _key, null) is not { } ended) return;
            lock (Gate)
            {
                int left = Readers.GetValueOrDefault(ended) - 1;
                if (left > 0) Readers[ended] = left;
                else Readers.Remove(ended);
            }
        }
    }
}

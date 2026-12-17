using System.Collections.Concurrent;
using Plantoir.Core.Models;

namespace Plantoir.Core.Undo;

/// <summary>
/// #949 E8 (the mac's <c>UndoReach.root(for:recents:)</c>, u7-18;
/// <c>shared-rules.json</c> → <c>undo.reachCasesHow</c>): where a step's
/// working folder is looked for. First at the path the step was made at,
/// taken only when the folder there carries the step's id
/// (<c>courses\.internal\folder-id</c>); otherwise at the ONE folder in
/// File ▸ Open Recent (<see cref="AppSettings.RecentFolders"/>, newest first)
/// that carries it, never one inside a Recycle Bin and never on a drive not
/// connected. None, or two or more (a duplicated folder), is not reached:
/// Undo is greyed plain (ruling 10), and nothing is asked.
/// </summary>
/// <remarks>
/// Windows keeps a path for each entry, not a bookmark: a folder moved after it
/// was last opened is found once the teacher opens it at its new place, which
/// puts it in Open Recent (<c>NamedGapLedger</c>, Reason949E8). Only the app
/// reads this: <c>plantoir-mcp</c> keeps its own conversation's undo and never
/// reads a working folder's Undo list.
/// </remarks>
public static class UndoReach
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>The Open Recent list, newest first (the app's settings; a test sets its own).</summary>
    internal static Func<IReadOnlyList<string>> Recents { get; set; } = () => AppSettings.Current.RecentFolders.ToArray();

    /// <summary>Where the support-log line goes (the app sets it to <c>App.LogDiagnostic</c>); null: said nowhere.</summary>
    public static Action<string>? Diagnostic { get; set; }

    /// <summary>The last count said for each folder id not reached, so the line is said once, not on every look.</summary>
    private static readonly ConcurrentDictionary<string, int> SaidNotReached = new(StringComparer.Ordinal);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The step's folder as reached now, through the app's Open Recent list; null: not reached.</summary>
    internal static string? Root(UndoWorkingFolder folder, TimeProvider clock) => Root(folder, Recents(), clock);

    /// <summary>The step's own path, then <paramref name="recents"/>, newest first; null: not reached.</summary>
    internal static string? Root(UndoWorkingFolder folder, IReadOnlyList<string> recents, TimeProvider clock)
    {
        string? own = folder.PathAtTheTime;
        if (folder.Id is null)
        {
            // No id to look for: the step's own path, as before (a step written without one).
            return !string.IsNullOrEmpty(own) && Directory.Exists(own) ? own : null;
        }
        string wanted = folder.Id.ToLowerInvariant();
        if (!string.IsNullOrEmpty(own) && Carries(own, wanted, clock))
        {
            SaidNotReached.TryRemove(wanted, out _);
            return own;
        }
        var matching = new List<string>();
        foreach (string entry in recents)
        {
            if (string.IsNullOrWhiteSpace(entry) || IsInARecycleBin(entry) || !DriveIsConnected(entry)) continue;
            if (!Carries(entry, wanted, clock)) continue;
            if (!matching.Any(path => IsSameFolder(path, entry))) matching.Add(entry);
        }
        if (matching.Count == 1)
        {
            SaidNotReached.TryRemove(wanted, out _);
            return matching[0];
        }
        // Round 30: one support-log line, said again only when the count changes.
        if (!SaidNotReached.TryGetValue(wanted, out int said) || said != matching.Count)
        {
            SaidNotReached[wanted] = matching.Count;
            Diagnostic?.Invoke($"undo could not reach the working folder of a step: not at its own path; {matching.Count} recent folders carry its id");
        }
        return null;
    }

    /// <summary>Whether the folder at <paramref name="path"/> carries <paramref name="wanted"/> in its folder-id (unreadable: no).</summary>
    private static bool Carries(string path, string wanted, TimeProvider clock)
    {
        if (!Directory.Exists(path)) return false;
        var file = new FolderIdentityFile(Path.Combine(path, "courses", ".internal", "folder-id"), clock);
        FolderIdentityFile.Answer answer = file.Read();
        return answer.Outcome == FolderIdentityFile.Outcome.Identifier
            && string.Equals(answer.Identifier, wanted, StringComparison.Ordinal);
    }

    /// <summary>A path inside a drive's Recycle Bin (<c>$Recycle.Bin</c>).</summary>
    internal static bool IsInARecycleBin(string path)
    {
        foreach (string part in path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (string.Equals(part, "$Recycle.Bin", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>The path's drive (or share) is there now.</summary>
    private static bool DriveIsConnected(string path)
    {
        string? root = Path.GetPathRoot(path);
        return !string.IsNullOrEmpty(root) && Directory.Exists(root);
    }

    private static bool IsSameFolder(string one, string other) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(one)),
                      Path.TrimEndingDirectorySeparator(Path.GetFullPath(other)), StringComparison.OrdinalIgnoreCase);
}

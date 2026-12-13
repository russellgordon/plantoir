using System.Text;

namespace Plantoir.Core.Undo;

/// <summary>
/// #899 Win-13 (the Windows copy of the mac's U4c-8a; <c>shared-rules.json</c>
/// → <c>undo.obsidianFirstOpen</c>): whether a folder still counts as made,
/// for a take-out. A course's own folder (<c>courses/&lt;name&gt;</c>, read by
/// <see cref="UndoListingRule.CourseFolder"/>) is as made when its only
/// differences from the made listing are what Obsidian writes on its own at
/// a first open: the window layout rewritten with any content, and, in each
/// settings file the table names, every made member still there at an equal
/// value plus only the table's members at exactly the table's values. Any
/// other folder is judged by its listing alone.
///
/// <para>Every take-out of a tree is judged by this one function: the plan's
/// whole-op state for a tree present (<see cref="UndoCheck.WholeStateOf"/>,
/// with the list's blobs at hand), and both of the swap's checks of a
/// take-out (<see cref="UndoSwapChange.TakeTree"/>, the made side carried).
/// The take-in, the make-tree, the listing, the blobs and Redo stay exact: a
/// Redo makes the course as it was made, byte for byte, and a take-out takes
/// Obsidian's versions of these files with the folder.</para>
/// </summary>
internal static class UndoAsMade
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary><c>shared-rules.json</c> → <c>undo.obsidianFirstOpen.layoutFile</c>: any content passes.</summary>
    internal const string LayoutFile = ".obsidian/workspace.json";

    /// <summary>
    /// <c>shared-rules.json</c> → <c>undo.obsidianFirstOpen.addsOnItsOwn</c>,
    /// each settings file's members as JSON text, read as editJSON reads a
    /// file. <c>UndoObsidianFirstOpenTests.TheTableIsTheContracts</c> holds it
    /// equal to the contract's, member for member.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> AddsOnItsOwn = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [".obsidian/core-plugins.json"] = "{\"footnotes\": false, \"bases\": true}",
        [".obsidian/appearance.json"] = "{\"showRibbon\": true}",
    };

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// Whether the folder read now (<paramref name="now"/>, at
    /// <paramref name="folderFull"/>, by <paramref name="rule"/>) counts as
    /// made: its listing is <paramref name="made"/>, or, for a course's own
    /// folder only, it differs only as Obsidian's first open does.
    /// <paramref name="madeBytes"/> holds the made bytes of the files in
    /// <see cref="AddsOnItsOwn"/> (more is fine); a settings file whose made
    /// bytes are missing is a change.
    /// </summary>
    internal static bool IsAsMade(UndoTreeListing made, IReadOnlyDictionary<string, byte[]> madeBytes, UndoTreeReading now,
                                  string folderFull, UndoListingRule rule)
    {
        // 1. Not a folder that can be listed.
        if (now is not UndoTreeReading.Tree tree) return false;
        // 2. Its listing is the made one.
        if (string.Equals(tree.Listing.Sha, made.Sha, StringComparison.Ordinal)) return true;
        // 3. The tolerance is for a course's own folder only.
        if (rule != UndoListingRule.CourseFolder) return false;
        // 4. The same folders and the same file paths.
        if (!SameFolders(made.Folders, tree.Listing.Folders)) return false;
        var madeFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string path, string sha) in made.Files) madeFiles[path] = sha;
        if (madeFiles.Count != tree.Listing.Files.Count) return false;
        // 5. Each file that differs is the layout, or a settings file Obsidian added to on its own.
        foreach ((string path, string sha) in tree.Listing.Files)
        {
            if (!madeFiles.TryGetValue(path, out string? madeSha)) return false;
            if (string.Equals(sha, madeSha, StringComparison.Ordinal)) continue;
            if (path == LayoutFile) continue;
            if (!AddsOnItsOwn.TryGetValue(path, out string? tableText)) return false;
            if (!madeBytes.TryGetValue(path, out byte[]? before)) return false;
            if (UndoLinks.ReadAll(UndoTreeReading.Under(folderFull, path)) is not { } after) return false;
            if (!OnlyObsidiansOwnAdded(before, after, tableText)) return false;
        }
        return true;
    }

    /// <summary>
    /// Whether a take-out still finds the folder it is to take out: its
    /// listing is the op's, or, with the made side carried, it is as made.
    /// Without a made side it is exact.
    /// </summary>
    internal static bool IsStillToTakeOut(UndoSwapChange.TakeTree take, UndoTreeReading now, string folderFull, UndoListingRule rule)
    {
        if (now.ListingSha == take.ListingSha) return true;
        if (take.Made is not { } made || take.MadeBytes is not { } madeBytes) return false;
        return IsAsMade(made, madeBytes, now, folderFull, rule);
    }

    /// <summary>
    /// The plan's and recovery's question for a tree present at its place,
    /// with the list's content store at hand: the made listing and the made
    /// bytes of the settings files are read from <paramref name="blob"/>,
    /// each checked against its hash. Anything missing is a change.
    /// </summary>
    internal static bool IsAsMadeFromTheList(string listingSha, Func<string, byte[]?> blob, UndoTreeReading now,
                                             string folderFull, UndoListingRule rule)
    {
        if (blob(listingSha) is not { } listingBytes || UndoTreeListing.Parse(listingBytes) is not { } made
            || !string.Equals(made.Sha, listingSha, StringComparison.Ordinal))
            return false;
        return IsAsMade(made, MadeSettingsBytes(made, blob), now, folderFull, rule);
    }

    /// <summary>The made bytes of each file of <see cref="AddsOnItsOwn"/> the listing holds, from the store, those whose hash checks.</summary>
    internal static Dictionary<string, byte[]> MadeSettingsBytes(UndoTreeListing made, Func<string, byte[]?> blob)
    {
        var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach ((string path, string sha) in made.Files)
        {
            if (!AddsOnItsOwn.ContainsKey(path)) continue;
            if (blob(sha) is { } bytes && string.Equals(UndoCheck.Sha(bytes), sha, StringComparison.Ordinal)) found[path] = bytes;
        }
        return found;
    }

    private static bool SameFolders(IReadOnlyList<string> made, IReadOnlyList<string> now)
    {
        if (made.Count != now.Count) return false;
        var madeFolders = new HashSet<string>(StringComparer.Ordinal);
        foreach (string folder in made) madeFolders.Add(folder);
        foreach (string folder in now)
        {
            if (!madeFolders.Contains(folder)) return false;
        }
        return true;
    }

    /// <summary>
    /// Both as JSON objects (as editJSON parses a file); every made member at
    /// an equal value (as editJSON compares); every other member one of the
    /// table's, at exactly the table's value.
    /// </summary>
    private static bool OnlyObsidiansOwnAdded(byte[] before, byte[] after, string tableText)
    {
        if (UndoJsonMember.TopLevel(before) is not { } madeObject) return false;
        if (UndoJsonMember.TopLevel(after) is not { } nowObject) return false;
        if (UndoJsonMember.TopLevel(Encoding.UTF8.GetBytes(tableText)) is not { } table) return false;
        foreach ((string key, UndoJson value) in madeObject.Items)
        {
            if (!nowObject.Items.TryGetValue(key, out UndoJson? nowValue)) return false;
            if (!UndoJson.Same(value, nowValue)) return false;
        }
        foreach ((string key, UndoJson value) in nowObject.Items)
        {
            if (madeObject.Items.ContainsKey(key)) continue;
            if (!table.Items.TryGetValue(key, out UndoJson? tableValue)) return false;
            if (!UndoJson.Same(value, tableValue)) return false;
        }
        return true;
    }
}

using System.Text;

namespace Plantoir.Core.Undo;

/// <summary>
/// #899 Win-13 (the Windows copy of the mac's U4c-8a): whether a folder still
/// counts as made, for a take-out. Tests first: judged by its listing alone.
/// </summary>
internal static class UndoAsMade
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary><c>shared-rules.json</c> → <c>undo.obsidianFirstOpen.layoutFile</c>.</summary>
    internal const string LayoutFile = ".obsidian/workspace.json";

    /// <summary><c>shared-rules.json</c> → <c>undo.obsidianFirstOpen.addsOnItsOwn</c>, each file's members as JSON text.</summary>
    internal static readonly IReadOnlyDictionary<string, string> AddsOnItsOwn = new Dictionary<string, string>(StringComparer.Ordinal);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>Whether the folder read now counts as made.</summary>
    internal static bool IsAsMade(UndoTreeListing made, IReadOnlyDictionary<string, byte[]> madeBytes, UndoTreeReading now,
                                  string folderFull, UndoListingRule rule)
    {
        if (now is not UndoTreeReading.Tree tree) return false;
        return string.Equals(tree.Listing.Sha, made.Sha, StringComparison.Ordinal);
    }

    /// <summary>Whether a take-out still finds the folder it is to take out.</summary>
    internal static bool IsStillToTakeOut(UndoSwapChange.TakeTree take, UndoTreeReading now, string folderFull, UndoListingRule rule) =>
        now.ListingSha == take.ListingSha;
}

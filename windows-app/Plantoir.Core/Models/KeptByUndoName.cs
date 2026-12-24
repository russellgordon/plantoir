using System.Text.RegularExpressions;

namespace Plantoir.Core.Models;

/// <summary>
/// Whether a name is one Undo gives to something it keeps where a teacher can
/// see it: "Unit 1, Day 3 (kept by Undo).md", "Unit 1 (kept by Undo) 2"
/// (<c>UndoSwap.VisibleName</c>). The rule is <c>shared-rules.json</c>,
/// <c>keptByUndoOffTheWebsite</c> (<c>matching</c>, <c>nameCases</c>): none of
/// it is ever on a class website, so none of it makes a section say
/// "— Edited" (#1068, ruling 218.4). The build's copy is
/// <c>scripts/how_i_teach.py</c>; these are its two expressions.
/// </summary>
public static class KeptByUndoName
{
    /// <summary>Matched against a FOLDED name. The words come before a file's extension, whatever it is.</summary>
    private static readonly Regex FilePattern = new(
        @"\A.+ \(kept by undo\)(?: (?:[2-9]|[1-9][0-9]+))?(?:\.[^. ]+)?\z",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>A folder has no extension: the words are at the very end of its name.</summary>
    private static readonly Regex FolderPattern = new(
        @"\A.+ \(kept by undo\)(?: (?:[2-9]|[1-9][0-9]+))?\z",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>Whether one FILE name is a file kept by Undo.</summary>
    public static bool IsAFileKeptByUndo(string name) =>
        MayCarryTheWords(name) && FilePattern.IsMatch(SectionPublishState.FoldedName(name));

    /// <summary>Whether one FOLDER name is a folder kept by Undo.</summary>
    public static bool IsAFolderKeptByUndo(string name) =>
        MayCarryTheWords(name) && FolderPattern.IsMatch(SectionPublishState.FoldedName(name));

    /// <summary>
    /// Whether a FILE's path, relative to the course folder, is a file kept by
    /// Undo or is anywhere inside a folder kept by Undo.
    /// </summary>
    public static bool IsInWhatUndoKeeps(string relativePath)
    {
        string[] parts = relativePath.Replace('\\', '/').Split('/');
        for (int index = 0; index < parts.Length - 1; index++)
        {
            if (IsAFolderKeptByUndo(parts[index])) return true;
        }
        return IsAFileKeptByUndo(parts[^1]);
    }

    /// <summary>
    /// A quick no for nearly every name in a course: the fingerprint asks
    /// about every file each time a window comes to the front.
    /// </summary>
    private static bool MayCarryTheWords(string name) => name.Contains('(');
}

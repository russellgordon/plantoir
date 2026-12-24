using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>
/// A file whose Read-only attribute stops an Undo or a Redo (rulings 220.4
/// and 220.5, <c>shared-rules.json</c> → <c>undo.lockedFiles</c>; the mac's
/// <c>UndoLockedFile</c>): the teacher's own is never changed and the message
/// names it; one Plantoir keeps for itself is made writable, and read-only
/// again if the Undo is put back.
/// </summary>
internal static class UndoLockedFile
{
    /// <summary>
    /// The visible files that are Plantoir's own, by name
    /// (<c>lockedFiles.plantoirsOwnFiles</c>). Besides these only what a
    /// leading dot hides is: a file's ending never decides, so a teacher's
    /// own script or stylesheet is theirs.
    /// </summary>
    internal static readonly IReadOnlyList<string> PlantoirsOwnFileNames = [RestoreSwap.SettingsFileName];

    /// <summary>
    /// Whether a path is one the teacher can see and knows by its name
    /// (<c>lockedFiles.whoseFileCases</c>): a page, a folder, a picture, a
    /// script or any other file of theirs, with no part hidden by a leading
    /// dot. A place that is not a file (a setting, a website) and a file
    /// Plantoir keeps for itself are never named.
    /// </summary>
    internal static bool IsTheTeachersOwn(string path)
    {
        string[] parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        // A setting or a website has its colon before the first slash.
        if (parts.Length == 0 || parts[0].Contains(':')) return false;
        foreach (string part in parts)
        {
            if (part.StartsWith('.')) return false;
        }
        foreach (string name in PlantoirsOwnFileNames)
        {
            if (string.Equals(parts[^1], name, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    /// <summary>
    /// Makes the one file writable when it is Plantoir's own and its
    /// Read-only attribute is what refused its change. True only when it was
    /// read-only and no longer is; never in a course kept for reference.
    /// </summary>
    internal static bool Unlock(UndoSwapTarget target, UndoRefusal refusal, string root)
    {
        if (!UndoSwap.IsRefusedForBeingReadOnly(refusal, target.FullPath)) return false;
        if (IsTheTeachersOwn(target.RelativePath) || IsInACourseKeptForReference(target.RelativePath, root)) return false;
        return SetReadOnly(target.FullPath, false);
    }

    /// <summary>Makes the file read-only again, as it was before <see cref="Unlock"/>. One that could not be is given to <paramref name="note"/>, for the trail.</summary>
    internal static void LockAgain(UndoSwapTarget target, Action<string>? note)
    {
        if (SetReadOnly(target.FullPath, true)) return;
        try
        {
            if (File.GetAttributes(target.FullPath).HasFlag(FileAttributes.ReadOnly)) return;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        note?.Invoke(ActivityTrail.ActionMetAnErrorWords("Undo", "making a file read-only again", target.RelativePath, null, "The file is left writable."));
    }

    /// <summary>Whether any folder the path is in is a course kept for reference, asked of the settings file on the disk.</summary>
    private static bool IsInACourseKeptForReference(string relativePath, string root)
    {
        string folder = root;
        string[] parts = relativePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (int index = 0; index < parts.Length - 1; index++)
        {
            folder = Path.Combine(folder, parts[index]);
            string settings = Path.Combine(folder, RestoreSwap.SettingsFileName);
            try
            {
                if (File.Exists(settings) && JsonNode.Parse(File.ReadAllText(settings)) is JsonObject values
                    && values["kept_for_reference"] is JsonValue marker && marker.TryGetValue(out bool kept) && kept) return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { }
        }
        return false;
    }

    /// <summary>True when the attribute was changed. Every other attribute stays as it is.</summary>
    private static bool SetReadOnly(string fullPath, bool readOnly)
    {
        try
        {
            FileAttributes attributes = File.GetAttributes(fullPath);
            if (attributes.HasFlag(FileAttributes.Directory) || attributes.HasFlag(FileAttributes.ReadOnly) == readOnly) return false;
            File.SetAttributes(fullPath, readOnly ? attributes | FileAttributes.ReadOnly : attributes & ~FileAttributes.ReadOnly);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }
}

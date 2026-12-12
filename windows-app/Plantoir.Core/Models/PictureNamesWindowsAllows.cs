using System.Text;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// A picture a restore on Windows puts into a course's Media folder lands under a
/// name Windows allows (#912 night-4w, Russell's ruling of 2026-12-12, pm round 3):
/// each character Windows does not allow becomes a hyphen, a full stop or space at
/// the very end is dropped, a reserved name gains "-picture" before its extension,
/// and a name already taken goes the Finder's way ("graph- unit 2 2.png"). The rule
/// applies to every folder name inside Media on the path too. Every link to a
/// renamed picture or folder in the course's pages is changed to match in the same
/// restore, nothing is shown, and the restore writes one activity record line
/// (pm round 5, Q-N3). The contract's words: <c>course-management.json</c> →
/// <c>backups.picturesWindowsDoesNotAllow</c>.
/// </summary>
public sealed class PictureNamesWindowsAllows
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The characters Windows does not allow in a file or folder name (control characters are tested apart).</summary>
    private const string DisallowedCharacters = "\\/:*?\"<>|";

    /// <summary>Names Windows keeps for devices, compared without the extension and case ignored.</summary>
    private static readonly string[] ReservedNames =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];

    /// <summary>Each renamed folder inside Media, by its path as the backup spells it, to its path as it landed.</summary>
    private readonly Dictionary<string, string> _landedFolders = new(StringComparer.Ordinal);

    /// <summary>Every rename made, in the order made: the old name and the new, one part of a path each.</summary>
    private readonly List<(string OldName, string NewName, bool IsFolder)> _renames = [];

    // ---- Computed properties -------------------------------------------------------

    /// <summary>Whether this restore renamed anything.</summary>
    public bool RenamedAny => _renames.Count > 0;

    // ---- Functions -----------------------------------------------------------------

    /// <summary>
    /// <paramref name="name"/> (one file or folder name) as Windows allows it, before
    /// any taken-name check: disallowed and control characters become hyphens, a full
    /// stop or space at the very end is dropped, a reserved name gains "-picture"
    /// before its extension. A name Windows already allows comes back unchanged.
    /// </summary>
    public static string NameWindowsAllows(string name)
    {
        StringBuilder replaced = new();
        foreach (char character in name)
        {
            if (DisallowedCharacters.Contains(character) || char.IsControl(character))
            {
                replaced.Append('-');
            }
            else
            {
                replaced.Append(character);
            }
        }
        string result = replaced.ToString().TrimEnd('.', ' ');
        int firstDot = result.IndexOf('.');
        string stem = firstDot < 0 ? result : result.Substring(0, firstDot);
        string extension = firstDot < 0 ? "" : result.Substring(firstDot);
        foreach (string reserved in ReservedNames)
        {
            if (stem.Equals(reserved, StringComparison.OrdinalIgnoreCase))
            {
                return stem + "-picture" + extension;
            }
        }
        return result;
    }

    /// <summary>
    /// <paramref name="name"/> if <paramref name="isTaken"/> says it is free; otherwise
    /// the Finder's way: " 2", " 3", … before the last extension (a folder has none).
    /// </summary>
    public static string Untaken(string name, bool isFolder, Func<string, bool> isTaken)
    {
        if (!isTaken(name))
        {
            return name;
        }
        int lastDot = isFolder ? -1 : name.LastIndexOf('.');
        string stem = lastDot <= 0 ? name : name.Substring(0, lastDot);
        string extension = lastDot <= 0 ? "" : name.Substring(lastDot);
        int number = 2;
        while (true)
        {
            string candidate = stem + " " + number + extension;
            if (!isTaken(candidate))
            {
                return candidate;
            }
            number += 1;
        }
    }

    /// <summary>
    /// Where a file of the course lands, as a path from the course folder with
    /// <c>/</c> between parts (<c>Media/unit: 2/graph?.png</c>): unchanged unless it
    /// is inside Media and a part of its path inside Media is a name Windows does not
    /// allow. <paramref name="courseFolder"/> is where the course is being put
    /// together on this disk, read for names already taken.
    /// </summary>
    public string Landed(string pathInCourse, string courseFolder, bool isFolder)
    {
        string[] parts = pathInCourse.Split('/');
        if (parts.Length < 2 || !parts[0].Equals("Media", StringComparison.OrdinalIgnoreCase))
        {
            return pathInCourse;
        }
        string spelled = parts[0];
        string landed = parts[0];
        int lastPart = parts.Length - 1;
        while (lastPart > 0 && parts[lastPart].Length == 0)
        {
            lastPart -= 1;
        }
        for (int index = 1; index <= lastPart; index++)
        {
            string part = parts[index];
            spelled = spelled + "/" + part;
            bool partIsFolder = index < lastPart || isFolder;
            if (partIsFolder && _landedFolders.TryGetValue(spelled, out string? landedFolder))
            {
                landed = landedFolder;
                continue;
            }
            string allowed = NameWindowsAllows(part);
            if (!allowed.Equals(part, StringComparison.Ordinal))
            {
                string parent = Path.Combine(courseFolder, landed.Replace('/', Path.DirectorySeparatorChar));
                allowed = Untaken(allowed, partIsFolder, candidate =>
                    File.Exists(Path.Combine(parent, candidate)) || Directory.Exists(Path.Combine(parent, candidate)));
                _renames.Add((part, allowed, partIsFolder));
            }
            landed = landed + "/" + allowed;
            if (partIsFolder)
            {
                _landedFolders[spelled] = landed;
            }
        }
        return landed;
    }

    /// <summary>
    /// When anything was renamed: every page (<c>.md</c>) of the course at
    /// <paramref name="courseFolder"/> has its links to each renamed picture and
    /// folder pointed at the new name (the one link rewriter,
    /// <see cref="FolderPathRewriter"/>), and the one activity record line is written.
    /// Called before the restore swaps the course in, so the restore stays whole.
    /// </summary>
    public void ChangeThePagesAndNote(string courseFolder, string courseCode)
    {
        if (!RenamedAny)
        {
            return;
        }
        foreach (string page in Directory.EnumerateFiles(courseFolder, "*.md", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(page);
            string changed = text;
            foreach ((string oldName, string newName, bool isFolder) in _renames)
            {
                if (isFolder)
                {
                    changed = FolderPathRewriter.Rewritten(changed, oldName, newName);
                }
                else
                {
                    changed = FolderPathRewriter.RewrittenFileName(changed, oldName, newName);
                }
            }
            if (!changed.Equals(text, StringComparison.Ordinal))
            {
                File.WriteAllText(page, changed);
            }
        }
        ActivityTrail.Note(ActivityTrail.Event.PicturesRenamedForWindows,
            RenamedLine(courseCode), courseCode, 0);
    }

    /// <summary>
    /// The activity record line, Russell's words (pm round 5, Q-N3), every renamed
    /// picture listed: "renamed pictures whose names Windows does not allow while
    /// restoring ICS3U — “graph: unit 2.png” is now “graph- unit 2.png”; the pages
    /// that show them were changed to match".
    /// </summary>
    public string RenamedLine(string courseCode)
    {
        StringBuilder listed = new();
        foreach ((string oldName, string newName, bool _) in _renames)
        {
            if (listed.Length > 0)
            {
                listed.Append(", ");
            }
            listed.Append('“').Append(oldName).Append("” is now “").Append(newName).Append('”');
        }
        return "renamed pictures whose names Windows does not allow while restoring " + courseCode
            + " — " + listed + "; the pages that show them were changed to match";
    }
}

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Plantoir.Core.Models;

/// <summary>
/// How a deploy folder's row reads (#986; <c>app-rules.json</c> →
/// <c>configurationRules.deployFolderRow</c>; the mac's <c>DeployFolderRow</c>).
/// </summary>
/// <param name="Path">The folder, without spaces around it: what a deploy is handed.</param>
/// <param name="Shown">How its location is drawn.</param>
/// <param name="Line">What is said under the trail, or null for the row's usual caption.</param>
public sealed record DeployFolderRow(string Path, DeployFolderRow.Trail Shown, string? Line)
{
    public enum Trail
    {
        /// <summary>No location to draw: nothing chosen, or a partial location typed into an older Plantoir.</summary>
        None,
        Plain,
        /// <summary>The last crumb is a folder with a question mark.</summary>
        Questioned,
    }

    /// <summary>
    /// The row by the last look's answer, null before the first one. The disk
    /// is never asked here. A folder not yet answered for counts as usable:
    /// the press on Deploy asks for itself.
    /// </summary>
    public static DeployFolderRow For(string rawPath, bool? isUsable)
    {
        string path = rawPath.Trim();
        if (CourseConfiguration.DeployFolderLocationProblem(rawPath) is { } problem) return new(path, Trail.None, problem);
        if (isUsable == false) return new(path, Trail.Questioned, CourseSettingsWording.DeployFolderGone);
        return new(path, Trail.Plain, null);
    }
}

/// <summary>
/// Whether the folders courses deploy into can be used, as last looked at:
/// Course Settings' row, the new-course window, a section's Deploy and the
/// offer after an Undo all read it here (#986).
/// </summary>
public static class DeployFolders
{
    /// <summary>The app's one set of answers.</summary>
    public static readonly FolderLooks Looks = new(TakesFiles);

    public static DeployFolderRow Row(string rawPath, FolderLooks? looks = null) =>
        DeployFolderRow.For(rawPath, (looks ?? Looks).Answer(rawPath.Trim()));

    /// <summary>Has every folder among <paramref name="destinations"/> looked at again; returns at once.</summary>
    public static void LookAt(IEnumerable<CourseConfiguration.DeployDestination> destinations, FolderLooks? looks = null)
    {
        foreach (var destination in destinations)
            if (destination.Type == "local_folder") LookAt(destination.Path, looks);
    }

    /// <summary>Has one folder looked at again; returns at once. Nothing for a path that names no place on the disk.</summary>
    public static void LookAt(string rawPath, FolderLooks? looks = null)
    {
        if (CourseConfiguration.DeployFolderLocationProblem(rawPath) is null) _ = (looks ?? Looks).Look(rawPath.Trim());
    }

    /// <summary>
    /// Whether every folder among <paramref name="destinations"/> can be
    /// deployed into. A missing Cloudflare Account ID is not a folder and is
    /// not asked about here.
    /// </summary>
    public static bool AllUsable(IEnumerable<CourseConfiguration.DeployDestination> destinations, FolderLooks? looks = null) =>
        destinations.All(destination => destination.Type != "local_folder"
                                        || Row(destination.Path, looks).Shown == DeployFolderRow.Trail.Plain);

    // ---- The disk's answer ---------------------------------------------------------

    private const uint FileAddFile = 0x2;
    private const uint FileAddSubdirectory = 0x4;
    private const uint ShareAll = 0x7;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security,
                                                    uint disposition, uint flags, IntPtr template);

    /// <summary>
    /// Whether <paramref name="path"/> is a folder that takes new files and
    /// folders. Windows is asked for the right to add them and nothing is
    /// written: this runs each time a window comes to the front, and a file
    /// made and deleted there would set a synced folder working every time.
    /// </summary>
    internal static bool TakesFiles(string path)
    {
        if (!Directory.Exists(path)) return false;
        using SafeFileHandle folder = CreateFile(path, FileAddFile | FileAddSubdirectory, ShareAll, IntPtr.Zero,
                                                 OpenExisting, BackupSemantics, IntPtr.Zero);
        return !folder.IsInvalid;
    }
}

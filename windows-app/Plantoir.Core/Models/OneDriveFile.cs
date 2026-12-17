using System.IO;
using Microsoft.Win32;

namespace Plantoir.Core.Models;

/// <summary>
/// Whether a file is one OneDrive keeps online only (a placeholder whose
/// contents are not on this PC). Deleting such a file sends it to OneDrive's
/// online recycle bin, not this PC's Recycle Bin (#899 Win-38 item 6, Round 22
/// number 4).
/// </summary>
public static class OneDriveFile
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS: the contents are fetched when read.</summary>
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;

    /// <summary>FILE_ATTRIBUTE_RECALL_ON_OPEN: the file is fetched when opened.</summary>
    private const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;

    // ---- Functions -----------------------------------------------------------------

    /// <summary>True when these attributes mark a file whose contents are kept online only.</summary>
    public static bool IsOnlineOnly(FileAttributes attributes) =>
        (attributes & (RecallOnDataAccess | RecallOnOpen | FileAttributes.Offline)) != 0;

    /// <summary>
    /// The folders OneDrive keeps: the OneDrive, OneDriveConsumer and
    /// OneDriveCommercial variables OneDrive sets, and every folder OneDrive's
    /// own list of synced folders names (<paramref name="syncedFolders"/>: a
    /// synced SharePoint or Teams library sits beside the OneDrive folder, under
    /// none of the variables; Win-38b review MEDIUM 1). An unset or empty one
    /// names none.
    /// </summary>
    public static List<string> Roots(Func<string, string?> environmentVariable, Func<List<string>> syncedFolders)
    {
        var roots = new List<string>();
        foreach (string name in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
        {
            string? value = environmentVariable(name);
            if (!string.IsNullOrWhiteSpace(value)) roots.Add(value);
        }
        foreach (string folder in syncedFolders())
        {
            if (!string.IsNullOrWhiteSpace(folder)) roots.Add(folder);
        }
        return roots;
    }

    /// <summary>
    /// The MountPoint value of each key under
    /// HKCU\Software\SyncEngines\Providers\OneDrive: one per account root and one
    /// per synced library. Measured on a PC with a personal account (2026-12-16):
    /// each key holds string values MountPoint, LibraryType, UrlNamespace, CID and
    /// others. A missing key or value is simply no folder.
    /// </summary>
    public static List<string> SyncedFoldersFromTheRegistry()
    {
        var folders = new List<string>();
        if (!OperatingSystem.IsWindows()) return folders;
        try
        {
            using RegistryKey? providers = Registry.CurrentUser.OpenSubKey(@"Software\SyncEngines\Providers\OneDrive");
            if (providers is null) return folders;
            foreach (string name in providers.GetSubKeyNames())
            {
                using RegistryKey? library = providers.OpenSubKey(name);
                if (library?.GetValue("MountPoint") is string mountPoint) folders.Add(mountPoint);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // OneDrive's list could not be read: the three variables still name its folders.
        }
        return folders;
    }

    /// <summary>
    /// True when the file is kept online only AND sits under one of OneDrive's
    /// folders. Dropbox, iCloud and Box mark their placeholders the same way, so
    /// the attributes alone do not make a file OneDrive's (Win-38 review MEDIUM 1).
    /// Folders are compared as working folders are: whole folders, case ignored.
    /// </summary>
    public static bool IsOneDrivesOnlineOnly(string path, FileAttributes attributes, IEnumerable<string> roots)
    {
        if (!IsOnlineOnly(attributes)) return false;
        foreach (string root in roots)
        {
            if (IsInside(path, root)) return true;
        }
        return false;
    }

    /// <summary>
    /// True when the file is kept online only and sits under none of OneDrive's
    /// folders: Dropbox, iCloud, Box or another service keeps it (Round 28 number 3).
    /// </summary>
    public static bool IsAnotherServicesOnlineOnly(string path, FileAttributes attributes, IEnumerable<string> roots) =>
        IsOnlineOnly(attributes) && !IsOneDrivesOnlineOnly(path, attributes, roots);

    /// <summary>True when the file at <paramref name="path"/> is kept online only by a service other than OneDrive; false when it cannot be read.</summary>
    public static bool IsKeptOnlineOnlyByAnotherService(string path)
    {
        try
        {
            return File.Exists(path) && IsAnotherServicesOnlineOnly(path, File.GetAttributes(path), Roots(Environment.GetEnvironmentVariable, SyncedFoldersFromTheRegistry));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>True when <paramref name="path"/> is <paramref name="folder"/> itself or sits anywhere under it.</summary>
    private static bool IsInside(string path, string folder)
    {
        string? place = path;
        while (!string.IsNullOrEmpty(place))
        {
            if (WorkingFolder.IsTheSame(place, folder)) return true;
            place = Path.GetDirectoryName(place);
        }
        return false;
    }

    /// <summary>True when the file at <paramref name="path"/> is one OneDrive keeps online only; false when it cannot be read.</summary>
    public static bool IsKeptOnlineOnly(string path)
    {
        try
        {
            return File.Exists(path) && IsOneDrivesOnlineOnly(path, File.GetAttributes(path), Roots(Environment.GetEnvironmentVariable, SyncedFoldersFromTheRegistry));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

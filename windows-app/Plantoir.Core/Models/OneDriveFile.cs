using System.IO;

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

    /// <summary>True when the file at <paramref name="path"/> is kept online only; false when it cannot be read.</summary>
    public static bool IsKeptOnlineOnly(string path)
    {
        try
        {
            return File.Exists(path) && IsOnlineOnly(File.GetAttributes(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

namespace Plantoir.Core.Models;

/// <summary>
/// Whether the drive each window's working folder is on is connected
/// (<c>shared-rules.json</c> → <c>subjectMenus.whileTheFolderIsAway</c>; #1068,
/// ruling 225.5; the mac's <c>DeployFolderLooks.workingFolderDrives</c>). While
/// it is not, every command that needs the folder is greyed.
/// </summary>
/// <remarks>
/// The disk is asked on a thread of its own (<see cref="FolderLooks"/>), and
/// the last answer stands until the next. Answers are kept by folder, so one
/// that arrives late says nothing about the folder a window has by then. Any
/// thread may call any member.
/// </remarks>
public static class WorkingFolderDrive
{
    /// <summary>What was last found, one answer for every window. True: the drive is connected.</summary>
    public static FolderLooks Looks { get; } = new(IsConnected);

    /// <summary>The question put to the disk. A folder gone for any other reason still answers true.</summary>
    public static bool IsConnected(string folder) => !LastWorkingFolder.DriveIsNotConnected(folder);

    /// <summary>Whether the last look found the folder's drive not connected; false before the first has answered.</summary>
    public static bool IsAway(string? folder) => IsAway(folder, Looks);

    /// <inheritdoc cref="IsAway(string?)"/>
    public static bool IsAway(string? folder, FolderLooks looks) =>
        folder is { Length: > 0 } && looks.Answer(folder) == false;

    /// <summary>Has the folder's drive looked at again, and returns at once.</summary>
    public static void LookAt(string? folder)
    {
        if (folder is { Length: > 0 }) _ = Looks.Look(folder);
    }
}

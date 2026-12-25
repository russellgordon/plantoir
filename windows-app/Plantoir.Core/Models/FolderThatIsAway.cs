using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// A working folder that cannot be opened now, found when a command asked
/// (#1068, ruling 225.5; <c>contracts/shared-rules.json</c> →
/// <c>aCommandWhileTheFolderIsAway</c>; the mac's <c>FolderThatIsAway</c>). The
/// greying is the other half (<see cref="WorkingFolderDrive"/>): this is for a
/// command chosen before the drive was seen to have gone, or when the folder
/// was moved.
/// </summary>
/// <param name="Reason"><see cref="LastWorkingFolder.DriveNotConnected"/> or <see cref="LastWorkingFolder.Gone"/>, the contract's keys.</param>
/// <param name="Folder">The working folder's path.</param>
public sealed record FolderThatIsAway(string Reason, string Folder)
{
    // ---- The contract's words (CommandWhileTheFolderIsAwayTests) ----------------------

    public const string DriveWhat = "It is on a drive that isn’t connected.";
    public const string DriveWhatToDo = "Connect the drive, then choose Try Again.";
    public const string GoneWhat = "It can’t be found.";
    public const string GoneWhatToDo = "If you moved it, choose File ▸ Open Working Folder…, then choose it again.";
    public const string TryAgainButton = "Try Again";
    public const string CancelButton = "Cancel";
    public const string OkButton = "OK";

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>Open Recent's title, naming the folder.</summary>
    public string Title => OpenRecentWording.Title(Folder);

    /// <summary>What is wrong, then what to do: a paragraph each.</summary>
    public IReadOnlyList<string> Paragraphs => OffersTryAgain ? [DriveWhat, DriveWhatToDo] : [GoneWhat, GoneWhatToDo];

    /// <summary>Only for a drive: trying again would not help a folder that was moved, so that message has OK alone.</summary>
    public bool OffersTryAgain => Reason == LastWorkingFolder.DriveNotConnected;

    /// <summary>The buttons from the left, as they stand on Windows.</summary>
    public IReadOnlyList<string> Buttons => OffersTryAgain ? [TryAgainButton, CancelButton] : [OkButton];

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// Asks the disk about <paramref name="folder"/>; null when it is there. One
    /// that may not be read is there: the command goes on as it did. Can take
    /// half a minute for a drive that has stopped answering, so a window asks
    /// through <see cref="LookAsync"/>.
    /// </summary>
    public static FolderThatIsAway? Look(string folder) => For(LastWorkingFolder.WhyItCannotBeReopened(folder), folder);

    /// <summary><see cref="Look"/>, never on the caller's thread.</summary>
    public static Task<FolderThatIsAway?> LookAsync(string folder) => Task.Run(() => Look(folder));

    /// <summary>The pure half: why the folder could not be reopened, or null.</summary>
    internal static FolderThatIsAway? For(string? why, string folder) =>
        why is LastWorkingFolder.DriveNotConnected or LastWorkingFolder.Gone ? new FolderThatIsAway(why, folder) : null;

    /// <summary>One line each time it is said, as Open Recent's (<c>trail</c>).</summary>
    public void NoteThatItWasSaid() =>
        ActivityTrail.Note(ActivityTrail.Event.WorkingFolderNotReopened,
            $"working folder not reopened ({Reason}) — a command that needs it, {Folder}");
}

/// <summary>What a command that needs the working folder was told (<see cref="WorkingFolderDoor"/>).</summary>
public enum WhereTheFolderIs
{
    /// <summary>The folder was there: nothing was said.</summary>
    Here,

    /// <summary>It was away, the teacher chose Try Again, and it is there: read it again.</summary>
    BackAgain,

    /// <summary>It is away, the teacher was told and chose Cancel or OK, or the window no longer shows it: do nothing more.</summary>
    Away,
}

/// <summary>
/// The one door every command that needs the working folder goes through before
/// its own work (#1068, ruling 225.5): asks the disk, says that the folder is
/// away, and on Try Again asks again.
/// </summary>
/// <param name="folderNow">The working folder of the window now; null when it has none, or has closed.</param>
/// <param name="look">Asks the disk (<see cref="FolderThatIsAway.LookAsync"/>).</param>
/// <param name="say">Shows the message; true for Try Again, once the message has left the window.</param>
/// <param name="letTheGreyingSeeIt">The folder is there: the last look at its drive, which greys every command, may be older.</param>
public sealed class WorkingFolderDoor(Func<string?> folderNow, Func<string, Task<FolderThatIsAway?>> look,
                                      Func<FolderThatIsAway, Task<bool>> say, Func<string, Task> letTheGreyingSeeIt)
{
    /// <summary>Asks, and answers only once the folder is there or the teacher has left it.</summary>
    public async Task<WhereTheFolderIs> AskAsync()
    {
        // No folder: nothing to ask about, and the command's own rule decides.
        if (folderNow() is not { } folder) return WhereTheFolderIs.Here;
        bool wasAway = false;
        while (true)
        {
            FolderThatIsAway? away = await look(folder);
            // The window shows another folder by now, or has closed.
            if (!WorkingFolder.IsTheSame(folderNow(), folder)) return WhereTheFolderIs.Away;
            if (away is null)
            {
                await letTheGreyingSeeIt(folder);
                return wasAway ? WhereTheFolderIs.BackAgain : WhereTheFolderIs.Here;
            }
            wasAway = true;
            if (!await say(away)) return WhereTheFolderIs.Away;
        }
    }
}

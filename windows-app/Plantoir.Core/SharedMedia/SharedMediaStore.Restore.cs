namespace Plantoir.Core.SharedMedia;

/// <summary>Restoring a small backup's Media (#912 W6). Stub: the tests come first.</summary>
public sealed partial class SharedMediaStore
{
    public static SharedMediaList ListInsideZip(string zipPath) => throw new NotImplementedException();

    public static SharedMediaList? ListInUnpackedBackup(string unpacked, string backupFileName) => throw new NotImplementedException();

    public static void RefuseUnlessItsMediaWasPutBack(string unpacked, string backupFileName) => throw new NotImplementedException();

    public SharedMediaList ListOfBackupNamed(string zipName, string? zipPath) => throw new NotImplementedException();

    public static SharedMediaStore ForBackup(string zipPath) => throw new NotImplementedException();

    public IReadOnlyList<string> PutPicturesBack(string unpacked, string payload, string? currentCourseFolder,
                                                 string backupFileName, Action<SharedMediaRestore> holding) =>
        throw new NotImplementedException();

    public SharedMediaRestore BeginRestore(SharedMediaList list, string? currentCourseFolder) => throw new NotImplementedException();

    public IReadOnlyList<string> PathsNotHeld(SharedMediaList list) => throw new NotImplementedException();
}

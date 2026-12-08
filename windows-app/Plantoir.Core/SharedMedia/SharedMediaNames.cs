namespace Plantoir.Core.SharedMedia;

/// <summary>Stub for the tests-first commit (#912 W2).</summary>
public static class SharedMediaNames
{
    public const string StoreFolder = "";

    public const string Marker = "";

    public const string SmallBackupEnding = "";

    public const string Lock = "";

    public static bool IsSmallBackupName(string name) => throw new NotImplementedException();

    public static string? SmallBackupNameBehindPlaceholder(string name) => throw new NotImplementedException();

    public static string StoreFileOf(string checksum) => throw new NotImplementedException();

    public static string BackupListOf(string zipName) => throw new NotImplementedException();

    public static string UndoListOf(string stepId) => throw new NotImplementedException();

    public static string PendingListOf(string id) => throw new NotImplementedException();

    public static string SweepRecordOf(string computer) => throw new NotImplementedException();

    public static string? ZipNameOfBackupList(string fileName) => throw new NotImplementedException();

    public static string? StepIdOfUndoList(string fileName) => throw new NotImplementedException();

    public static bool IsSweepRecordName(string fileName) => throw new NotImplementedException();
}

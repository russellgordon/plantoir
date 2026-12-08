namespace Plantoir.Core.SharedMedia;

/// <summary>The store's file steps (#912 W4, stub for the tests-first commit).</summary>
public static class SharedMediaFiles
{
    public const string IncomingPrefix = "";

    public static string? Checksum(string path) => throw new NotImplementedException();

    public static bool KeepCopy(string sourcePath, string folder, string finalName, string expectedChecksum,
                                Action<string>? copied = null) => throw new NotImplementedException();

    public static void MoveRefusingAnExistingName(string source, string destination) =>
        throw new NotImplementedException();
}

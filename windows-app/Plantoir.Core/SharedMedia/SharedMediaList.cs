namespace Plantoir.Core.SharedMedia;

/// <summary>Why a list in the store could not be read (#912 W2): the mac's <c>SharedMediaList.Problem</c>.</summary>
public enum SharedMediaListProblem
{
    NotJson,
    WrongFormat,
    MissingField,
    UnsafePath,
    BadChecksum,
}

/// <summary>A list that could not be read, with the mac's case and what it names. Program words, never a teacher's.</summary>
public sealed class SharedMediaListException : Exception
{
    public SharedMediaListException(SharedMediaListProblem problem, string detail)
        : base(problem + ": " + detail)
    {
        Problem = problem;
        Detail = detail;
    }

    public SharedMediaListProblem Problem { get; }

    public string Detail { get; }
}

/// <summary>Stub for the tests-first commit (#912 W2).</summary>
public sealed record SharedMediaList
{
    public sealed record MediaFile(string Path, string Sha256, long Size, DateTimeOffset Modified);

    public sealed record MediaFolder(string Path);

    public const int FormatNumber = 1;

    public const string MediaFolderName = "Media";

    public required string Course { get; init; }

    public required string BackupName { get; init; }

    public required DateTimeOffset WrittenAt { get; init; }

    public required string Host { get; init; }

    public required IReadOnlyList<MediaFile> Media { get; init; }

    public required IReadOnlyList<MediaFolder> Folders { get; init; }

    public IReadOnlySet<string> Checksums => throw new NotImplementedException();

    public byte[] Encode() => throw new NotImplementedException();

    public static SharedMediaList Decode(byte[] data) => throw new NotImplementedException();

    public static bool IsSafeMediaPath(string path) => throw new NotImplementedException();

    public static List<string> PathParts(string path) => throw new NotImplementedException();

    public static bool IsChecksum(string text) => throw new NotImplementedException();
}

namespace Plantoir.Core.SharedMedia;

/// <summary>One file found in Media (#912 W4, stub for the tests-first commit).</summary>
public sealed record SharedMediaWalkedFile(string Path, string SourcePath, long Size, DateTimeOffset Modified);

/// <summary>Everything in a course's Media folder (#912 W4, stub).</summary>
public sealed record SharedMediaWalked(IReadOnlyList<SharedMediaWalkedFile> Files, IReadOnlyList<SharedMediaList.MediaFolder> Folders);

/// <summary>The small backup's walk of Media (#912 W4, stub for the tests-first commit).</summary>
public static class SharedMediaWalk
{
    public const int MostMediaEntries = 0;

    public static SharedMediaWalked? Media(string courseFolder, bool refusingNamesTheListCannotCarry) =>
        throw new NotImplementedException();

    internal static SharedMediaWalked? Media(string courseFolder, bool refusingNamesTheListCannotCarry, int mostEntries) =>
        throw new NotImplementedException();
}

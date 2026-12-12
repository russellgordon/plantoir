namespace Plantoir.Core.SharedMedia;

/// <summary>A restore of a small backup's Media under way (#912 W6). Stub: the tests come first.</summary>
public sealed class SharedMediaRestore : IDisposable
{
    public sealed record Filled(int FilesPutBack, int FilesTakenFromTheCourse, IReadOnlyList<string> Missing);

    public SharedMediaList List => throw new NotImplementedException();

    public IReadOnlyList<string> Missing => throw new NotImplementedException();

    public bool CanBeRestored => throw new NotImplementedException();

    public Filled Fill(string payload, string backupFileName) => throw new NotImplementedException();

    public static string FolderPart(string path) => throw new NotImplementedException();

    public void End() { }

    public void Dispose() => End();
}

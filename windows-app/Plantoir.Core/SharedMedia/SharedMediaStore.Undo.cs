namespace Plantoir.Core.SharedMedia;

/// <summary>Undo's seam (#912 W7b): stubs for the tests-first commit.</summary>
public sealed partial class SharedMediaStore
{
    // ---- Functions: Undo's seam ----------------------------------------------------

    public void KeepForUndo(string stepId, IReadOnlySet<string> checksums, DateTimeOffset writtenAt) =>
        throw new NotImplementedException();

    public void ReleaseForUndo(string stepId) => throw new NotImplementedException();

    public static bool IsUsableStepId(string id) => throw new NotImplementedException();
}

namespace Plantoir.Core.Undo;

/// <summary>The seam a Recycle Bin call goes through (#899 W9a): tests first, the door still to come.</summary>
internal interface IUndoRecycleBin
{
    long? LimitFor(string fullPath);

    string Recycle(string fullPath);
}

internal sealed partial class UndoDoor
{
    /// <summary>Tests first (#899 W9a): not built yet, so every trash is refused.</summary>
    internal UndoOutcome PerformTrashing(string path, UndoOpsDraft draft, IUndoRecycleBin bin) =>
        new(UndoOutcomeKind.Refused, Refusal: new UndoRefusal(UndoRefusalKind.NotReadable));
}

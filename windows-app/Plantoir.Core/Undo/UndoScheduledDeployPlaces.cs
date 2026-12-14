namespace Plantoir.Core.Undo;

// #899 Win-25: tests first. Stubs only, so the new class builds and fails.

internal sealed class UndoScheduledDeployPlaces : IUndoExternalPlaces
{
    internal string? LastRefusal { get; private set; }

    internal static bool MomentHasGoneBy(UndoJson value, DateTimeOffset now) => false;

    public UndoExternalReading Read(string target) => UndoExternalReading.Unknown;

    public bool Write(string target, UndoJson? value) => false;
}

internal sealed class UndoAppExternalPlaces : IUndoExternalPlaces
{
    internal UndoAppExternalPlaces(IUndoExternalPlaces preferences, IUndoExternalPlaces scheduledDeploys) { }

    public UndoExternalReading Read(string target) => UndoExternalReading.Unknown;

    public bool Write(string target, UndoJson? value) => false;
}

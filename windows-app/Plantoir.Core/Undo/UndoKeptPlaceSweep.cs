namespace Plantoir.Core.Undo;

/// <summary>Tests first (#1071 eve batch 7): the sweep is not written yet.</summary>
internal static class UndoKeptPlaceSweep
{
    internal enum NameReading { NoProcess, Process, NotPlantoirs }

    internal static void SweepOnce(UndoJournal journal, UndoFolded folded) { }

    internal static (NameReading Reading, int Pid) Reading(string name) => (NameReading.NotPlantoirs, 0);

    internal static IReadOnlySet<string> KeptFolderNames(UndoFolded folded) => new HashSet<string>();

    internal static void Sweep(string root, IReadOnlySet<string> namedByAStep, Func<int, bool> mayBeRunning) { }

    internal static bool ProcessMayBeRunning(int pid) => true;
}

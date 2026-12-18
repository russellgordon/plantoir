using System.Runtime.InteropServices;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The kill test of a section restore that is one step, for either route
/// (#949 S5c fix round; the mac's <c>testAKillAtEveryMomentIsAllOrNone</c>).
/// The restore runs once, uninterrupted; at every hook moment the working
/// folder and the list are copied as a kill would leave them (the zips hard
/// linked, so each keeps the file number its step names). Each copy is then
/// put in place, every owner made a gone process, recovery run, and the
/// course judged: nothing on the list and the course as it was, or one step
/// and the course as the restore leaves it, whose Undo gives it as it was.
/// </summary>
internal static class SectionRestoreStepKills
{
    private const string GoneOwner = "2147483000\nPlantoir\n2026-12-01T10:00:00.0000000Z\n2026-12-01T09:59:00.000Z\n";

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string newFile, string existingFile, IntPtr security);

    private static UndoJournal Journal(string listFolder, bool everyProcessIsGone) =>
        new(listFolder, TimeProvider.System,
            process => !everyProcessIsGone && process is not null && process.Pid == Environment.ProcessId,
            step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System), memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero);

    private static void Snapshot(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from))
        {
            string target = Path.Combine(to, Path.GetFileName(file));
            if (file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                Assert.True(CreateHardLink(target, file, IntPtr.Zero), "a hard link to " + file);
                continue;
            }
            try { File.Copy(file, target); }
            catch (IOException) { }     // a lock file held open: a kill leaves no holder either
        }
        foreach (string folder in Directory.GetDirectories(from))
            Snapshot(folder, Path.Combine(to, Path.GetFileName(folder)));
    }

    private static List<string> Records(string courses)
    {
        string restoring = Path.Combine(courses, ".internal", RestoreSwap.RestoringName);
        return Directory.Exists(restoring)
            ? Directory.EnumerateFiles(restoring, RestoreRecord.FileName, SearchOption.AllDirectories).ToList() : [];
    }

    /// <summary>Runs the kill test. <paramref name="restore"/> runs the route's restore with the hooks given.</summary>
    internal static void AKillAtEveryMomentIsAllOrNone(string root, string workingFolder, string listFolder, int plannedPages,
        Action<CourseRestorer.SectionSwapHooks> restore, Func<Dictionary<string, string>> contentsOfTheCourse, string heldPlace)
    {
        string courses = Path.Combine(workingFolder, "courses");
        string kills = Path.Combine(root, "kills");
        Dictionary<string, string> before = contentsOfTheCourse();
        var moments = new List<string>();
        var stepsNamedAtTheMoves = new List<string?>();
        int pageMoments = 0;
        void Kill(string moment)
        {
            string snapshot = Path.Combine(kills, moments.Count.ToString());
            Snapshot(workingFolder, Path.Combine(snapshot, "wf"));
            Snapshot(listFolder, Path.Combine(snapshot, "list"));
            moments.Add(moment);
        }
        var hooks = new CourseRestorer.SectionSwapHooks
        {
            Move = (from, to) =>
            {
                string? named = null;
                foreach (string recordPath in Records(courses)) named = RestoreRecord.Read(recordPath)?.JournalStep;
                stepsNamedAtTheMoves.Add(named);
                Kill("before a move");
                CourseRestorer.MoveEntry(from, to);
            },
            Reached = point =>
            {
                if (point == CourseRestorer.SwapPoint.ASharedPageWritten) pageMoments++;
                if (point != CourseRestorer.SwapPoint.Staged) Kill(point.ToString());
            },
        };
        restore(hooks);
        Dictionary<string, string> after = contentsOfTheCourse();
        UndoJournal theListNow = Journal(listFolder, everyProcessIsGone: false);
        long seq = theList.Read().Folded.Steps.Keys.Max();
        string stepId = $"{theList.ComputerId()}-{seq}";

        Assert.True(moments.Count > 8, "kill moments seen: " + moments.Count);
        Assert.Equal(plannedPages, pageMoments);
        Assert.Contains(nameof(CourseRestorer.SwapPoint.StepBegun), moments);
        Assert.NotEmpty(stepsNamedAtTheMoves);
        foreach (string? named in stepsNamedAtTheMoves) Assert.Equal(stepId, named);

        for (int index = 0; index < moments.Count; index++)
        {
            string label = $"kill {index} ({moments[index]})";
            Directory.Delete(workingFolder, recursive: true);
            Directory.Delete(listFolder, recursive: true);
            Directory.Move(Path.Combine(kills, index.ToString(), "wf"), workingFolder);
            Directory.Move(Path.Combine(kills, index.ToString(), "list"), listFolder);
            foreach (string recordPath in Records(courses))
            {
                RestoreRecord record = RestoreRecord.Read(recordPath)!;
                record.Owner = GoneOwner;
                RestoreRecord.WriteTo(record, recordPath);
            }
            UndoJournal afterTheKill = Journal(listFolder, everyProcessIsGone: true);
            // As the door recovers (RecoverThenPrune): the prune in the same hold releases what a step closed with nothing done held.
            afterTheKill.WithLock(writer => { UndoRecovery.Run(writer, afterTheKill, true, false, null, null, null); afterTheKill.Prune(writer, null); });

            Assert.True(Records(courses).Count == 0, "no record left: " + label);
            UndoJournal theListNow = Journal(listFolder, everyProcessIsGone: false);
            // One step or none is told by what is on the list, as the Mac counts stepsOnTheList: a step left on the list but greyed is neither.
            int stepsOnTheList = 0;
            foreach (UndoFoldedStep onTheList in theListNow.Read().Folded.OnTheList) stepsOnTheList++;
            Assert.True(stepsOnTheList <= 1, "at most one step on the list: " + label + ": " + stepsOnTheList);
            var door = new UndoDoor(theListNow);
            Dictionary<string, string> now = contentsOfTheCourse();
            if (stepsOnTheList == 1)
            {
                Assert.True(door.JudgeForTheMenu(true).IsEnabled, "the one step's Undo is offered: " + label);
                Assert.True(SameFiles(now, after), "one step, and the course as the restore leaves it: " + label);
                Assert.True(door.Undo().Kind == UndoOutcomeKind.Undone, "its Undo: " + label);
                Assert.True(SameFiles(contentsOfTheCourse(), before), "undone whole: " + label);
            }
            else
            {
                Assert.True(SameFiles(now, before), "no step, and the course as it was: " + label);
                List<string> held = Directory.Exists(heldPlace) ? Directory.EnumerateFiles(heldPlace).ToList() : [];
                Assert.True(held.Count == 0, "no zip left in the held place: " + label + ": " + string.Join(", ", held));
            }
        }
    }

    private static bool SameFiles(Dictionary<string, string> now, Dictionary<string, string> expected)
    {
        if (now.Count != expected.Count) return false;
        foreach ((string path, string text) in expected)
        {
            if (!now.TryGetValue(path, out string? found) || found != text) return false;
        }
        return true;
    }
}

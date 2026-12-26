using System.Text.Json.Nodes;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>
/// The steps made with no working folder open join the first folder opened
/// (#949 W5, the mac's M5; Round 27 number 4: "When no working folder is
/// opened the undo stack must be maintained and usable. It can then be
/// appended to the next working folder opened.").
///
/// Every applied step of the no-folder list (<c>undo\no-folder\</c>) is moved,
/// in order, newest last, onto the folder's list: a <c>begin</c> (the step with
/// the folder's <c>workingFolder</c>, the folder list's next number, and a
/// <c>movedFrom</c> naming where it came from) and an <c>applied</c>, as a new
/// change is written, so the folder's own Redo is dropped. Then one
/// <c>cleared</c> line (reason <c>handedOver</c>) on the no-folder list. Both
/// lists' locks are held, the no-folder list's first, always, so two windows
/// opening at once give the steps to one folder only. A hand-over stopped
/// between the two is settled by the next: a step whose <c>movedFrom</c> is
/// already on the folder's list is passed over. An undone (Redo-only)
/// no-folder step is not moved: the clearing drops it, as a new change drops
/// Redo.
/// </summary>
internal static class UndoNoFolderHandOver
{
    // MARK: - Functions

    /// <summary>
    /// Moves the no-folder list's applied steps onto the list of the working
    /// folder at <paramref name="workingFolder"/>, and answers how many were
    /// moved. Touches nothing, and never asks for the folder's list (so makes
    /// no folder identifier), when the no-folder list holds no step.
    /// </summary>
    /// <param name="folderList">The folder's own list, asked for only when there is a step to move.</param>
    /// <param name="stopsAfterTheAppend">A test's kill point between the append and the clearing.</param>
    internal static int HandOver(UndoJournal noFolder, Func<UndoJournal> folderList, string workingFolder,
                                 Action<UndoTrailLine>? trail, Func<bool>? stopsAfterTheAppend = null)
    {
        if (!Directory.Exists(noFolder.Folder)) return 0;
        if (!HoldsAStep(noFolder.Read().Folded)) return 0;
        string computerId = noFolder.ComputerId();
        return noFolder.WithLock(noFolderWriter =>
        {
            if (!HoldsAStep(noFolderWriter.Folded)) return 0;
            var applied = new List<UndoFoldedStep>();
            foreach (UndoFoldedStep record in noFolderWriter.Folded.OnTheList)
            {
                if (record.State == UndoStepState.Done && record.Readable) applied.Add(record);
            }
            int moved = 0;
            if (applied.Count > 0)
            {
                moved = Append(applied, noFolder, computerId, folderList(), workingFolder);
            }
            if (moved > 0)
            {
                var actionKeys = new List<string>();
                foreach (UndoFoldedStep record in applied) actionKeys.Add(record.Step.ActionKey ?? "no action");
                trail?.Invoke(new UndoTrailLine(ActivityTrail.Event.UndoMovedChangesMadeWithNoFolderOpen, null, null, HandedOverWords(actionKeys)));
            }
            if (stopsAfterTheAppend?.Invoke() == true) throw new UndoStepStoppedByATestException();
            noFolderWriter.Append(new JsonObject { ["seq"] = noFolderWriter.Folded.Highest, ["event"] = "cleared", ["reason"] = "handedOver" });
            return moved;
        });
    }

    /// <summary>
    /// The trail line of a hand-over that moved steps (the mac's M6, Round
    /// 30): how many, and their action keys in order. Never page text.
    /// </summary>
    internal static string HandedOverWords(IReadOnlyList<string> actionKeys)
    {
        string keys = "";
        foreach (string key in actionKeys)
        {
            if (keys.Length > 0) keys += ", ";
            keys += key;
        }
        string noun = actionKeys.Count == 1 ? "change" : "changes";
        return "the undo list moved " + actionKeys.Count + " " + noun + " made with no working folder open onto the list of the folder just opened (" + keys + ")";
    }

    private static bool HoldsAStep(UndoFolded folded)
    {
        foreach (UndoFoldedStep _ in folded.OnTheList) return true;
        return false;
    }

    /// <summary>
    /// Appends each step of <paramref name="applied"/> to the folder's list
    /// under its lock, passing over any already moved there, and makes the
    /// lines durable before the lock is let go.
    /// </summary>
    private static int Append(List<UndoFoldedStep> applied, UndoJournal noFolder, string computerId, UndoJournal folderList, string workingFolder)
    {
        string folderId = new FolderIdentityFile(Path.Combine(workingFolder, "courses", ".internal", "folder-id"), folderList.Clock).ReadOrMake()
            ?? throw new UndoJournalException(UndoJournalFailure.CouldNotWrite, "The working folder's identifier could not be read or made.");
        Dictionary<long, JsonObject> written = StepsAsWritten(noFolder);
        JsonObject process = UndoDoor.ThisProcess();
        return folderList.WithLock(folderWriter =>
        {
            var alreadyMoved = new HashSet<string>(StringComparer.Ordinal);
            foreach (UndoFoldedStep record in folderWriter.Folded.Steps.Values)
            {
                if (record.MovedFrom is { } mark) alreadyMoved.Add(mark);
            }
            int moved = 0;
            foreach (UndoFoldedStep record in applied)
            {
                string mark = computerId + "/" + record.Seq;
                if (alreadyMoved.Contains(mark)) continue;
                if (!written.TryGetValue(record.Seq, out JsonObject? stepAsWritten)) continue;
                foreach (string blob in record.Step.Blobs)
                {
                    if (noFolder.Blob(blob) is { } content) folderWriter.WriteBlob(content);
                }
                long seq = folderWriter.Folded.NextSeq;
                var step = (JsonObject)stepAsWritten.DeepClone();
                step["seq"] = seq;
                step["workingFolder"] = new JsonObject { ["id"] = folderId, ["pathAtTheTime"] = workingFolder };
                folderWriter.Append(new JsonObject
                {
                    ["seq"] = seq, ["event"] = "begin", ["step"] = step, ["process"] = process.DeepClone(), ["movedFrom"] = mark,
                });
                folderWriter.DropTheRedoBranch(below: seq);
                folderWriter.Append(new JsonObject { ["seq"] = seq, ["event"] = "applied" });
                moved++;
            }
            folderWriter.Sync();
            return moved;
        });
    }

    /// <summary>Each begin line's <c>step</c> on the no-folder list, as written, by its seq.</summary>
    private static Dictionary<long, JsonObject> StepsAsWritten(UndoJournal noFolder)
    {
        var steps = new Dictionary<long, JsonObject>();
        foreach ((int _, string path) in noFolder.Segments())
        {
            foreach (string line in File.ReadAllLines(path))
            {
                JsonNode? read;
                try { read = JsonNode.Parse(line); }
                catch (System.Text.Json.JsonException) { continue; }
                if (read is not JsonObject begin || (string?)begin["event"] != "begin") continue;
                if (begin["step"] is not JsonObject step || begin["seq"] is not JsonValue seqValue || !seqValue.TryGetValue(out long seq)) continue;
                steps[seq] = step;
            }
        }
        return steps;
    }
}

/// <summary>
/// The app's one call when a window opens a working folder (#949 W5): the
/// hand-over of <see cref="UndoNoFolderHandOver"/>, on a thread of its own,
/// since it takes two lists' locks. Never throws.
/// </summary>
public static class UndoFolderOpening
{
    // MARK: - Functions

    /// <summary>
    /// Starts, for the working folder at <paramref name="workingFolder"/> just
    /// opened in a window: the settling of a whole-course change a killed
    /// Plantoir left part way in it (#1070), then the hand-over.
    /// </summary>
    /// <param name="whenAChangeWasSettled">Called off the UI thread when a change of this folder was settled by this
    /// process, now or at its launch, so the window reads the folder again: it may have read it half changed.</param>
    public static void Start(string workingFolder, Action? whenAChangeWasSettled = null) =>
        _ = Task.Run(() =>
        {
            if (UndoLists.Current.OutsideUndo.SettleAtOpening(workingFolder)) whenAChangeWasSettled?.Invoke();
            UndoLists.Current.HandOverTheNoFolderSteps(workingFolder);
        });
}

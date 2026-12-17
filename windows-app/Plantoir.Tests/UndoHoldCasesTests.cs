using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E2 (the mac's u7-12, u7-12b and M4): <c>shared-rules.json</c> →
/// <c>undo.holdCases</c>, every row replayed through the Windows rule: the
/// Edit menu's answer for a step while each holder holds what it names, and
/// an Undo or Redo taking its step's lease while it runs and letting it go
/// however it ends. Another program is a live child process with a lease
/// file of the row's kind; a Windows lease file names no sections (#868), so
/// it holds its whole course.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoHoldCasesTests : IDisposable
{
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-holds-");

    private readonly List<Process> _children = new();

    public UndoHoldCasesTests()
    {
        CourseActivity.Reset();
        AssistActivity.Reset();
    }

    public void Dispose()
    {
        UndoLeaseTaking.AfterTheJudging = null;
        UndoLeaseTaking.AfterTheTake = null;
        CourseActivity.Reset();
        AssistActivity.Reset();
        foreach (Process child in _children)
        {
            try { child.Kill(); child.WaitForExit(5000); } catch { }
            child.Dispose();
        }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public async Task EveryHoldCaseIsTheWindowsAnswer()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["holdCases"]!.AsArray();
        Assert.True(cases.Count >= 22);
        int replayed = 0;
        foreach (JsonNode? row in cases)
        {
            string name = row!["name"]!.ToString();
            CourseActivity.Reset();
            AssistActivity.Reset();
            if (row["move"] is null) await Availability(row, name);
            else await Move(row, name);
            replayed++;
        }
        Assert.Equal(cases.Count, replayed);
    }

    // ---- The availability rows -------------------------------------------------------

    private async Task Availability(JsonNode row, string name)
    {
        var folder = new EditUndoFolder(_root, "F" + Guid.NewGuid().ToString("N")[..8]);
        MakeTheStep(folder, row["step"]!);
        var holders = new List<IDisposable>();
        try
        {
            foreach (JsonNode? held in row["held"]!.AsArray()) Hold(folder.Folder, held!, holders);
            EditUndoMenu menu = MenuOf(folder);
            await menu.Refresh();
            UndoMenuItem shown = menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo;
            bool available = (bool)row["available"]!;
            Assert.True(available == shown.IsEnabled, name + ": " + (shown.IsEnabled ? "enabled" : "greyed"));
            // Greyed or not, the title still names the step.
            Assert.True(shown.Title.StartsWith("Undo Add Section", StringComparison.Ordinal), name + ": " + shown.Title);
        }
        finally
        {
            foreach (IDisposable holder in holders) holder.Dispose();
        }
    }

    // ---- The move rows ---------------------------------------------------------------

    private async Task Move(JsonNode row, string name)
    {
        var folder = new EditUndoFolder(_root, "M" + Guid.NewGuid().ToString("N")[..8]);
        string page = MakeTheStep(folder, row["step"]!);
        bool backward = row["move"]!.ToString() == "undo";
        EditUndoMenu menu = MenuOf(folder);
        if (!backward)
        {
            await menu.Refresh();
            EditUndoChoice undone = await menu.Choose(true, menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo, trail: null);
            Assert.True(undone.Outcome.Kind == UndoOutcomeKind.Undone, name + ": the undo before the redo " + undone.Outcome.Kind);
        }
        if (row["changedByHand"] is JsonNode changed && (bool)changed!) File.WriteAllText(page, "# Changed by hand\n");
        await menu.Refresh();
        UndoMenuItem shown = backward ? menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo
                                      : menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Redo;
        var holders = new List<IDisposable>();
        bool afterTheMenu = row["heldOnlyAfterTheMenu"] is JsonNode menuFlag && (bool)menuFlag!;
        bool afterTheJudging = row["heldAfterTheJudging"] is JsonNode judgingFlag && (bool)judgingFlag!;
        if (afterTheMenu)
        {
            foreach (JsonNode? held in row["held"]!.AsArray()) Hold(folder.Folder, held!, holders);
        }
        if (afterTheJudging)
        {
            UndoLeaseTaking.AfterTheJudging = () =>
            {
                foreach (JsonNode? held in row["held"]!.AsArray()) Hold(folder.Folder, held!, holders);
            };
        }
        // What another program and this copy saw while the move ran: read at each hold begun.
        bool seenHeldWhileItRan = false;
        void Look()
        {
            if (OwnLeaseFileIsThere(folder.Folder) && UndoHoldsInThisCopy.Now().Held.Count > 0) seenHeldWhileItRan = true;
        }
        CourseActivity.UndoHoldsChanged += Look;
        EditUndoChoice choice;
        try
        {
            // The changed-by-hand Undo is greyed in the menu: the move is chosen through the lease taking itself.
            if (shown.IsEnabled) choice = await menu.Choose(backward, shown, trail: null);
            else choice = new EditUndoChoice(await Task.Run(() => UndoLeaseTaking.Move(folder.List, backward, menu.Last.Undo.Seq!.Value)), null, folder.Folder);
        }
        finally
        {
            CourseActivity.UndoHoldsChanged -= Look;
            UndoLeaseTaking.AfterTheJudging = null;
        }
        try
        {
            string ends = row["ends"]!.ToString();
            UndoOutcomeKind expected = ends switch
            {
                "undone" => UndoOutcomeKind.Undone,
                "redone" => UndoOutcomeKind.Redone,
                "refused" => UndoOutcomeKind.Refused,
                "anotherChangeIsUnderWay" => UndoOutcomeKind.AnotherChangeIsUnderWay,
                _ => throw new ArgumentException(name + ": an end this replay does not know: " + ends),
            };
            Assert.True(expected == choice.Outcome.Kind, name + ": ended " + choice.Outcome.Kind);
            if (row["whileItRuns"] is JsonNode whileItRuns)
                Assert.True((whileItRuns.ToString() == "held") == seenHeldWhileItRan, name + ": while it ran another program saw " + seenHeldWhileItRan);
            // Afterwards: nothing of the move's lease is left, here or on disk.
            Assert.True(row["afterwards"]!.ToString() == "free", name);
            Assert.False(OwnLeaseFileIsThere(folder.Folder), name + ": the build lease file was left");
            Assert.True(UndoHoldsInThisCopy.Now().Held.Count == 0, name + ": this copy still holds it");
        }
        finally
        {
            foreach (IDisposable holder in holders) holder.Dispose();
        }
    }

    // ---- Helpers ------------------------------------------------------------------------

    private static EditUndoMenu MenuOf(EditUndoFolder folder) =>
        new(() => folder.Folder, _ => folder.List);

    /// <summary>The row's step, made through the door: a new page in section 1 of its course, or a step with no course.</summary>
    private static string MakeTheStep(EditUndoFolder folder, JsonNode step)
    {
        string? course = step["course"]?.ToString();
        long? section = step["section"] is JsonNode number ? (long)number : (long?)null;
        string? holds = step["holds"]?.ToString();
        string relative = "courses/TST1O/section1/Held.md";
        UndoOutcome outcome = folder.List.Door().Perform(new UndoStepDraft
        {
            ActionKey = "addSection", MadeBy = "menu", WorkingFolder = folder.Folder, Course = course, Section = section, Holds = holds,
            Changes = [new UndoFileChange(relative, null, Encoding.UTF8.GetBytes("# Held\n"))],
        });
        Assert.Equal(UndoOutcomeKind.Applied, outcome.Kind);
        return folder.Full(relative);
    }

    /// <summary>One holder of the row, begun; its end added to <paramref name="holders"/>.</summary>
    private void Hold(string folder, JsonNode held, List<IDisposable> holders)
    {
        string by = held["by"]!.ToString();
        if (by == "anotherProgram")
        {
            holders.Add(AnotherProgramsLease(folder, held["kind"]!.ToString()));
            return;
        }
        int section = held["section"] is JsonNode number ? (int)number : 1;
        string what = held["what"]!.ToString();
        switch (what)
        {
            case "preview":
                PreviewLeases.Lease lease = PreviewLeases.Take(folder, "TST1O", section);
                holders.Add(new Ending(() => PreviewLeases.Release(lease)));
                break;
            case "previewBuild":
                holders.Add(CourseActivity.BeginPreviewBuild(folder, "TST1O", section));
                break;
            case "deploy":
                holders.Add(CourseActivity.BeginPublish(folder, "TST1O", section));
                break;
            case "assistantWorking":
                AssistActivity.ReportWork(folder, "TST1O", section, working: true);
                holders.Add(new Ending(() => AssistActivity.ReportWork(folder, "TST1O", section, working: false)));
                break;
            case "renameCourse":
                holders.Add(CourseActivity.BeginCourseRename(folder, "TST1O", "TST2O")!);
                break;
            case "restoreCourse":
                holders.Add(CourseActivity.BeginRestore(folder, "TST1O"));
                break;
            case "backup":
                holders.Add(CourseActivity.BeginCopy(folder, "TST1O"));
                break;
            case "renameUnitWord":
                holders.Add(CourseActivity.BeginUnitWordRename(folder, "TST1O"));
                break;
            default:
                throw new ArgumentException("a holder this replay does not know: " + what);
        }
    }

    /// <summary>A live child process's lease file of <paramref name="kind"/> on TST1O.</summary>
    private IDisposable AnotherProgramsLease(string folder, string kind)
    {
        var child = Process.Start(new ProcessStartInfo("cmd.exe", "/c pause")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true })!;
        _children.Add(child);
        string activity = Path.Combine(folder, "courses", ".internal", "activity");
        Directory.CreateDirectory(activity);
        string path = Path.Combine(activity, $"TST1O.{kind}.{child.Id}.lease");
        File.WriteAllText(path, $"{child.Id}\n{child.ProcessName}\n2026-12-17T00:00:00Z\n");
        return new Ending(() => { try { File.Delete(path); } catch { } });
    }

    private static bool OwnLeaseFileIsThere(string folder)
    {
        string activity = Path.Combine(folder, "courses", ".internal", "activity");
        return File.Exists(Path.Combine(activity, $"TST1O.{WorkLease.Building}.{Environment.ProcessId}.lease"));
    }

    private sealed class Ending(Action end) : IDisposable
    {
        private Action? _end = end;

        public void Dispose()
        {
            _end?.Invoke();
            _end = null;
        }
    }
}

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
/// file of the row's kind, naming the sections the row names (#868); one that
/// names none holds its whole course.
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
        Assert.True(cases.Count >= 46);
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
        // asked: the item the row asks about, Undo when it does not say.
        string asked = row["asked"]?.ToString() ?? "undo";
        Assert.True(asked is "undo" or "redo", name + ": an item this replay does not know: " + asked);
        bool redo = asked == "redo";
        if (redo) Assert.Equal(UndoOutcomeKind.Undone, folder.List.Door().Undo().Kind);
        var holders = new List<IDisposable>();
        try
        {
            foreach (JsonNode? held in row["held"]!.AsArray()) Hold(folder.Folder, held!, holders);
            EditUndoMenu menu = MenuOf(folder);
            await menu.Refresh();
            (UndoMenuItem Undo, UndoMenuItem Redo) items = menu.Shown(new UndoMenuFront(folder.Folder, "TST1O"));
            UndoMenuItem shown = redo ? items.Redo : items.Undo;
            bool available = (bool)row["available"]!;
            Assert.True(available == shown.IsEnabled, name + ": " + (shown.IsEnabled ? "enabled" : "greyed"));
            // Greyed or not, the title still names the step.
            Assert.True(shown.Title.StartsWith((redo ? "Redo " : "Undo ") + TitleName(row["step"]!), StringComparison.Ordinal), name + ": " + shown.Title);
        }
        finally
        {
            foreach (IDisposable holder in holders) holder.Dispose();
        }
    }

    /// <summary>
    /// #868: another program building Section 2 holds no step of Section 1, and
    /// holds one of Section 2 and one of the whole course; and an Undo of a
    /// step of Section 1 tells other programs that it holds that section alone.
    /// </summary>
    [Fact]
    public void ASectionsStepIsHeldOnlyByWorkOnThatSectionAndHoldsOnlyIt()
    {
        string folder = Path.Combine(_root, "S");
        UndoStepLease Step(long? section) => new(folder, "TST1O", section);
        using (AnotherProgramsLease(folder, "TST1O", WorkLease.Building, JsonNode.Parse("[2]")!.AsArray()))
        {
            Assert.False(UndoLeaseCheck.IsHeld(Step(1), UndoHoldsInThisCopy.Nothing), "a build of Section 2 holds Section 1's step");
            Assert.True(UndoLeaseCheck.IsHeld(Step(2), UndoHoldsInThisCopy.Nothing));
            Assert.True(UndoLeaseCheck.IsHeld(Step(null), UndoHoldsInThisCopy.Nothing));
        }

        string own = Path.Combine(folder, "courses", ".internal", "activity", $"TST1O.{WorkLease.Building}.{Environment.ProcessId}.lease");
        foreach (long? section in new long?[] { 1, null })
        {
            CourseActivity.BeginUndoMove(Step(section));
            IReadOnlyList<WorkLease.SectionEntry>? named = WorkLease.ReadSections(File.ReadAllText(own));
            CourseActivity.EndUndoMove(Step(section));
            if (section is null) Assert.Null(named);
            else Assert.Equal(1, Assert.Single(named!).Section);
            Assert.False(File.Exists(own));
        }
    }

    // ---- The move rows ---------------------------------------------------------------

    private async Task Move(JsonNode row, string name)
    {
        var folder = new EditUndoFolder(_root, "M" + Guid.NewGuid().ToString("N")[..8]);
        string page = MakeTheStep(folder, row["step"]!);
        IReadOnlyList<string> courses = CoursesHeld(row["step"]!);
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
            // Every course the step names at once, on disk and here (#1127).
            foreach (string course in courses)
            {
                if (!OwnLeaseFileIsThere(folder.Folder, course) || !CourseActivity.CourseIsBeingUndone(folder.Folder, course)) return;
            }
            seenHeldWhileItRan = true;
        }
        CourseActivity.UndoHoldsChanged += Look;
        EditUndoChoice choice;
        try
        {
            // The changed-by-hand Undo is greyed in the menu: the move is chosen through the lease taking itself.
            if (shown.IsEnabled) choice = await menu.Choose(backward, shown, trail: null);
            else choice = new EditUndoChoice(await Task.Run(() => UndoLeaseTaking.Move(folder.List, backward, (backward ? menu.Last.Undo : menu.Last.Redo).Seq!.Value)), null, folder.Folder);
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
            foreach (string course in courses)
                Assert.False(OwnLeaseFileIsThere(folder.Folder, course), name + ": the build lease file of " + course + " was left");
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

    /// <summary>The courses a step with no course removes (#1127); none when the row does not say.</summary>
    private static IReadOnlyList<string> Removes(JsonNode step)
    {
        var codes = new List<string>();
        if (step["removes"] is JsonArray removes)
        {
            foreach (JsonNode? code in removes) codes.Add(code!.ToString());
        }
        return codes;
    }

    /// <summary>Every course a move of the step holds while it runs.</summary>
    private static IReadOnlyList<string> CoursesHeld(JsonNode step)
    {
        if (Removes(step) is { Count: > 0 } removed) return removed;
        return RenamedFrom(step) is { } oldCode ? [oldCode, step["course"]!.ToString()] : ["TST1O"];
    }

    /// <summary>The old code of a Rename Course step, whose course is the new one (#1193); null when the row does not say.</summary>
    private static string? RenamedFrom(JsonNode step) => step["renamedFrom"]?.ToString();

    private static bool ChangesTheShelf(JsonNode step) => step["shelf"] is JsonNode shelf && (bool)shelf!;

    /// <summary>What the step is called after "Undo " or "Redo ".</summary>
    private static string TitleName(JsonNode step)
    {
        if (Removes(step).Count > 0) return "Remove Group";
        if (RenamedFrom(step) is not null) return "Rename Course";
        return ChangesTheShelf(step) ? "New Group" : "Add Section";
    }

    /// <summary>
    /// The row's step, made through the door: a new page in section 1 of its
    /// course, or a step with no course; <c>removes</c>, those course folders
    /// taken out; <c>renamedFrom</c>, that course's folder moved to the
    /// step's course; <c>shelf</c>, the working folder's own file. Answers the
    /// page a row changes by hand: the LAST removed course's, with <c>removes</c>.
    /// </summary>
    private static string MakeTheStep(EditUndoFolder folder, JsonNode step)
    {
        string? course = step["course"]?.ToString();
        long? section = step["section"] is JsonNode number ? (long)number : (long?)null;
        string? holds = step["holds"]?.ToString();
        if (Removes(step) is { Count: > 0 } removed)
        {
            foreach (string code in removed) UndoRemovalOfCourses.WriteCourse(folder.Folder, code);
            UndoOutcome made = folder.List.Door().Perform(UndoRemovalOfCourses.Draft(folder.Folder, [.. removed]));
            Assert.Equal(UndoOutcomeKind.Applied, made.Kind);
            return UndoRemovalOfCourses.Page(folder.Folder, removed[^1]);
        }
        if (RenamedFrom(step) is { } oldCode)
        {
            UndoRemovalOfCourses.WriteCourse(folder.Folder, oldCode);
            string from = "courses/" + oldCode;
            var tree = (UndoTreeReading.Tree)UndoTreeReading.Read(UndoRemovalOfCourses.CourseFolder(folder.Folder, oldCode), UndoListingRules.ForPlace(from), keepingContents: false);
            UndoOutcome renamed = folder.List.Door().Perform(new UndoOpsDraft
            {
                ActionKey = "renameCourse", MadeBy = "menu", WorkingFolder = folder.Folder, Course = course, Class = "A", Holds = holds,
                Ops = new JsonArray(new JsonObject { ["kind"] = "move", ["from"] = from, ["to"] = "courses/" + course, ["listingSha"] = tree.Listing.Sha }), Blobs = [],
            });
            Assert.Equal(UndoOutcomeKind.Applied, renamed.Kind);
            return UndoRemovalOfCourses.Page(folder.Folder, course!);
        }
        bool shelf = ChangesTheShelf(step);
        string relative = shelf ? "courses/.internal/reference-shelf.json" : "courses/TST1O/section1/Held.md";
        UndoOutcome outcome = folder.List.Door().Perform(new UndoStepDraft
        {
            ActionKey = shelf ? "newReferenceGroup" : "addSection", MadeBy = "menu", WorkingFolder = folder.Folder, Course = course, Section = section, Holds = holds,
            Changes = [new UndoFileChange(relative, null, Encoding.UTF8.GetBytes(shelf ? "{}\n" : "# Held\n"))],
        });
        Assert.Equal(UndoOutcomeKind.Applied, outcome.Kind);
        return folder.Full(relative);
    }

    /// <summary>One holder of the row, begun; its end added to <paramref name="holders"/>.</summary>
    private void Hold(string folder, JsonNode held, List<IDisposable> holders)
    {
        string by = held["by"]!.ToString();
        string course = held["course"]?.ToString() ?? "TST1O";
        if (by == "anotherProgram")
        {
            holders.Add(AnotherProgramsLease(folder, course, held["kind"]!.ToString(), held["sections"] as JsonArray));
            return;
        }
        int section = held["section"] is JsonNode number ? (int)number : 1;
        string what = held["what"]!.ToString();
        switch (what)
        {
            case "preview":
                PreviewLeases.Lease lease = PreviewLeases.Take(folder, course, section);
                holders.Add(new Ending(() => PreviewLeases.Release(lease)));
                break;
            case "previewBuild":
                holders.Add(CourseActivity.BeginPreviewBuild(folder, course, section));
                break;
            case "deploy":
                holders.Add(CourseActivity.BeginPublish(folder, course, section));
                break;
            case "assistantWorking":
                AssistActivity.ReportWork(folder, course, section, working: true);
                holders.Add(new Ending(() => AssistActivity.ReportWork(folder, course, section, working: false)));
                break;
            case "renameCourse":
                holders.Add(CourseActivity.BeginCourseRename(folder, course, "TST2O")!);
                break;
            case "restoreCourse":
                holders.Add(CourseActivity.BeginRestore(folder, course));
                break;
            case "backup":
                holders.Add(CourseActivity.BeginCopy(folder, course));
                break;
            case "renameUnitWord":
                holders.Add(CourseActivity.BeginUnitWordRename(folder, course));
                break;
            default:
                throw new ArgumentException("a holder this replay does not know: " + what);
        }
    }

    /// <summary>A live child process's lease file of <paramref name="kind"/> on <paramref name="course"/>, or on <paramref name="sections"/> of it.</summary>
    private IDisposable AnotherProgramsLease(string folder, string course, string kind, JsonArray? sections)
    {
        var child = StrangerProcess.Start();
        _children.Add(child);
        string activity = Path.Combine(folder, "courses", ".internal", "activity");
        Directory.CreateDirectory(activity);
        string path = Path.Combine(activity, $"{course}.{kind}.{child.Id}.lease");
        const string moment = "2026-12-17T00:00:00.0000000Z";
        string named = sections is null ? "" : $"\n\nsections {string.Join(" ", sections.Select(number => $"{number}={moment}"))}\n";
        File.WriteAllText(path, $"{child.Id}\n{child.ProcessName}\n{moment}\n{named}");
        return new Ending(() => { try { File.Delete(path); } catch { } });
    }

    private static bool OwnLeaseFileIsThere(string folder, string course)
    {
        string activity = Path.Combine(folder, "courses", ".internal", "activity");
        return File.Exists(Path.Combine(activity, $"{course}.{WorkLease.Building}.{Environment.ProcessId}.lease"));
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

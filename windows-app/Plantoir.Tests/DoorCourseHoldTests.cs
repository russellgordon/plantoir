using System.Diagnostics;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// Both doors hold their course (#468, mac #458): <c>shared-rules.json →
/// doorCourseHold</c> and <c>file-formats.json → heldBackupRecord</c>, read as
/// data — and the one thing Windows decides for itself, that its OWN
/// assistant window's lease keeps every hold and is only worded as the window.
/// The twin of the mac's <c>DoorCourseHoldTests.swift</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class DoorCourseHoldTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("door-course-hold").FullName;
    private readonly List<Process> _children = new();

    public DoorCourseHoldTests()
    {
        foreach (string code in new[] { "ICS3U", "MPM2D" })
        {
            string course = Path.Combine(_folder, "courses", code);
            Directory.CreateDirectory(Path.Combine(course, "section1"));
            File.WriteAllText(Path.Combine(course, "course_config.json"), $$"""
                {
                  "course_code": "{{code}}",
                  "course_name": "{{code}} course",
                  "section_numbers": [1],
                  "num_sections": 1,
                  "per_section_folders": ["All Classes"],
                  "per_section_files": []
                }
                """);
        }
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        WindowServers.Reset();
        HeldBackups.Reset();
    }

    public void Dispose()
    {
        WindowServers.Reset();
        HeldBackups.Reset();
        foreach (var child in _children)
        {
            try { child.Kill(entireProcessTree: true); } catch { }
            child.Dispose();
        }
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private static System.Text.Json.Nodes.JsonNode Contract() => ContractLoader.LoadJson("shared-rules.json")["doorCourseHold"]!;

    // ---- Which course a door's server holds -------------------------------

    /// <summary>Every <c>courseToHold</c> case, in a folder with the contract's two courses; and both doors hold.</summary>
    [Fact]
    public void TheCourseToHoldIsTheContracts()
    {
        var hold = Contract();
        Assert.True(hold["whichDoors"]!["claude"]!.GetValue<bool>());
        Assert.True(hold["whichDoors"]!["codex"]!.GetValue<bool>());
        Assert.Equal(new[] { "ICS3U", "MPM2D" }, hold["courseToHold"]!["courses"]!.AsArray().Select(c => c!.ToString()));

        var workspace = new AssistWorkspace(_folder, new FakeLauncher());
        var cases = hold["courseToHold"]!["cases"]!.AsArray();
        Assert.Equal(8, cases.Count);
        foreach (var c in cases)
            Assert.True(c!["expect"]?.ToString() == workspace.CourseToHoldForTheConversation(c["doorCourse"]?.ToString()),
                        c["name"]!.ToString());
    }

    /// <summary>The trail's line is the contract's, word for word, with the course and the assistant only.</summary>
    [Fact]
    public void TheTrailLineIsTheContracts()
    {
        var entry = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(e => e!["event"]!.ToString() == "outside session held a course")!;
        Assert.Null(entry["appliesOn"]);
        Assert.Equal(entry["line"]!.ToString(), AssistWorkspace.HoldingTrailLine("{course}", "{assistant}"));
        Assert.Equal("outside session held a course",
                     Plantoir.Core.Scripting.ActivityTrail.KeyFor(Plantoir.Core.Scripting.ActivityTrail.Event.OutsideSessionHeldACourse));
    }

    /// <summary>
    /// The line is written for a DOOR's server only (review L1): this app's own
    /// window's server holds its locked course too, and must never be written
    /// up as an outside session; a server holding nothing writes nothing.
    /// </summary>
    [Fact]
    public void OnlyADoorsServerWritesTheHoldingLine()
    {
        Assert.True(AssistWorkspace.NotesAnOutsideHold("ICS3U", servesTheLocalWindow: false));
        Assert.False(AssistWorkspace.NotesAnOutsideHold("ICS3U", servesTheLocalWindow: true));
        Assert.False(AssistWorkspace.NotesAnOutsideHold(null, servesTheLocalWindow: false));
        Assert.False(AssistWorkspace.NotesAnOutsideHold(null, servesTheLocalWindow: true));
    }

    // ---- Which assistant a hold names (#884, the mac's #783) --------------

    /// <summary>Every <c>naming.cases</c> case, and the names themselves, in the menus' order.</summary>
    [Fact]
    public void TheNamingCasesAreTheContracts()
    {
        var naming = Contract()["naming"]!;
        Assert.Equal(naming["names"]!.AsObject().Select(pair => (pair.Key, pair.Value!.ToString())),
                     OutsideAssistantNaming.Names.Select(door => (door.Key, door.Name)));
        Assert.Equal(naming["anyAssistant"]!.ToString(), OutsideAssistantNaming.AnyAssistant);
        var cases = naming["cases"]!.AsArray();
        Assert.Equal(16, cases.Count);
        foreach (var c in cases)
        {
            var keys = c!["keys"]!.AsArray().Select(key => key?.ToString()).ToList();
            string named = OutsideAssistantNaming.Named(keys);
            Assert.True(c["expect"]!.ToString() == named, $"{c["name"]}: {named}");
        }
    }

    /// <summary>
    /// Every <c>naming.leaseCases</c> case through the lease as it is written:
    /// the key is the FIFTH line and the owner's start is still the fourth, so
    /// the hold never reads as gone.
    /// </summary>
    [Fact]
    public void TheLeaseCasesAreTheContracts_AndLineFourIsAlwaysWritten()
    {
        var cases = Contract()["naming"]!["leaseCases"]!.AsArray();
        Assert.Equal(3, cases.Count);
        foreach (var c in cases)
        {
            string name = c!["name"]!.ToString(), kind = c["kind"]!.ToString();
            using var lease = WorkLease.Take(_folder, "ICS3U", kind, assistant: c["assistant"]?.ToString());
            string body = File.ReadAllText(LeasePath("ICS3U", kind, Environment.ProcessId));
            string[] lines = body.Split('\n');
            Assert.Matches(@"^\d+\.\d{6}$", lines[3]);
            Assert.True((c["fifthLine"]?.ToString() ?? "") == lines[4], $"{name}: \"{lines[4]}\"");
            Assert.True(lines[3] == WorkLease.ReadBody(body).Start, name);
            Assert.True(c["fifthLine"]?.ToString() == WorkLease.ReadAssistant(body), name);
        }
    }

    /// <summary>
    /// A door's server takes its hold with the door's key on it, however the
    /// key is spelt; a key no door has writes no fifth line; and
    /// <c>plantoir-mcp</c> passes both variables, read once at its start.
    /// </summary>
    [Fact]
    public void ADoorsServerWritesItsKeyOnItsHold()
    {
        var workspace = new AssistWorkspace(_folder, new FakeLauncher());
        string path = LeasePath("ICS3U", WorkLease.Assisting, Environment.ProcessId);
        using (workspace.HoldForTheConversation(" ics3u ", " Copilot "))
            Assert.Equal("copilot", File.ReadAllText(path).Split('\n')[4]);
        Assert.False(File.Exists(path));
        using (workspace.HoldForTheConversation("ICS3U", "gemini"))
            Assert.Null(WorkLease.ReadAssistant(File.ReadAllText(path)));
        Assert.Null(workspace.HoldForTheConversation(null, "copilot"));

        string program = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Mcp", "Program.cs")).Replace("\r", "");
        Assert.Contains("""
            workspace.HoldForTheConversation(
                Environment.GetEnvironmentVariable(AssistWorkspace.DoorCourseVariable),
                Environment.GetEnvironmentVariable(AssistWorkspace.DoorAssistantVariable));
            """.Replace("\r", ""), program);
    }

    /// <summary>
    /// A GitHub Copilot session is named, in every sentence the hold gives; a
    /// second one from another door is named beside it; and one that names no
    /// door makes it all three.
    /// </summary>
    [Fact]
    public void TheBusySentencesNameTheAssistantAtWork()
    {
        var copilot = LongRunningChild();
        WriteLease("ICS3U", WorkLease.Assisting, copilot, "copilot");
        Assert.Equal("Available once you finish revising with GitHub Copilot", CourseActivity.BusyReason(_folder, "ICS3U"));
        Assert.Equal("A GitHub Copilot session is working on ICS3U right now. Finish that session, then rename.",
                     CourseActivity.AssistHoldRefusal(_folder, "ICS3U", CourseActivity.StructuralWork.Rename));
        Assert.Equal(AssistWording.ClaudeIsRevisingTheCourseRestore("ICS3U", "GitHub Copilot"),
                     CourseActivity.AssistHoldRefusal(_folder, "ICS3U", CourseActivity.StructuralWork.Restore));
        Assert.Equal(AssistWording.ClaudeIsRevisingTheCourseAddSection("ICS3U", "GitHub Copilot"),
                     CourseActivity.AssistHoldRefusal(_folder, "ICS3U", CourseActivity.StructuralWork.AddSection));
        Assert.Equal(AssistWording.FinishTheClaudeSessionFirst("GitHub Copilot"),
                     OutsideDoorWording.RefusedWhileRevised(_folder, "ICS3U")!.Value.Message);

        var claude = LongRunningChild();
        WriteLease("ICS3U", WorkLease.Assisting, claude, "claude");
        Assert.Equal("Claude or GitHub Copilot", CourseActivity.RevisingAssistant(_folder, "ICS3U"));

        // This app's own window is never one of them.
        var window = LongRunningChild();
        WriteLease("ICS3U", WorkLease.Assisting, window);
        using (WindowServers.Register(window.Id, "ICS3U", 1))
            Assert.Equal("Claude or GitHub Copilot", CourseActivity.RevisingAssistant(_folder, "ICS3U"));
        Assert.Equal(OutsideAssistantNaming.AnyAssistant, CourseActivity.RevisingAssistant(_folder, "ICS3U"));
        Assert.Null(CourseActivity.RevisingAssistant(_folder, "MPM2D"));
    }

    // ---- What a hold greys, and what it says ------------------------------

    /// <summary>
    /// Every <c>reviseCases</c> case Windows runs through the pure rule; each
    /// mac-only case (the mac's lease-less, one-at-a-time window) says what
    /// Windows does instead.
    /// </summary>
    [Fact]
    public void TheReviseCasesAreTheContracts()
    {
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!;
        var cases = Contract()["reviseCases"]!.AsArray();
        Assert.Equal(11, cases.Count);
        // A door this app does not have yet (none since #884) is held
        // open by name: its case is not run here, and has no item to run.
        var heldDoors = NamedGapLedger.OutsideDoorsHeld(
            ContractLoader.LoadJson("app-rules.json")["outsideAgents"]!["agents"]!.AsArray().Select(a => a!["key"]!.ToString()));
        int ran = 0, windowNotes = 0, heldCases = 0;
        foreach (var c in cases)
        {
            string name = c!["name"]!.ToString();
            if (c["appliesOn"] is null && heldDoors.Contains(c["item"]!.ToString()))
            {
                Assert.False(Enum.GetNames<CourseActivity.ReviseItem>().Any(n => n.Equals(c["item"]!.ToString(), StringComparison.OrdinalIgnoreCase)), name);
                heldCases++;
                continue;
            }
            if (c["appliesOn"] is { } only)
            {
                Assert.Equal(new[] { "mac" }, only.AsArray().Select(p => p!.ToString()));
                string note = c["onWindows"]?.ToString() ?? "";
                Assert.False(string.IsNullOrWhiteSpace(note), $"{name} says nothing of Windows");
                // A case about the window open on THIS course (ICS3U) must say
                // what Windows says there since #468 — the window's own words —
                // not leave it to Windows or name an outside session's sentence.
                if (c["active"]?["course"]?.ToString() == "ICS3U" && heldDoors.Contains(c["item"]!.ToString()))
                {
                    // A door held open by name: its note
                    // must name the window's own member, and is read in full
                    // with the other window notes once the door is built here.
                    Assert.Contains("WindowHoldWording.AvailableOnceTheAssistantCloses", note);
                    heldCases++;
                }
                else if (c["active"]?["course"]?.ToString() == "ICS3U")
                {
                    Assert.Contains("WindowHoldWording.AvailableOnceTheAssistantCloses", note);
                    Assert.Contains(WindowHoldWording.AvailableOnceTheAssistantCloses("{course}", 1).Replace("Section 1", "Section {section}"), note);
                    Assert.DoesNotContain("its decision", note);
                    windowNotes++;
                }
                continue;
            }
            var item = c["item"]!.ToString() switch
            {
                "claude" => CourseActivity.ReviseItem.Claude,
                "codex" => CourseActivity.ReviseItem.Codex,
                "copilot" => CourseActivity.ReviseItem.Copilot,
                "local" => CourseActivity.ReviseItem.Local,
                var other => throw new InvalidOperationException($"an item this app does not know: {other}"),
            };
            string? said = CourseActivity.ReviseUnavailableReason(item, c["revisedElsewhere"]!.GetValue<bool>()
                ? OutsideAssistantNaming.Named(new[] { c["revisingAssistant"]?.ToString() }) : null);
            if (c["expect"]?.ToString() is { } key)
            {
                string named = OutsideAssistantNaming.Named(new[] { c["revisingAssistant"]?.ToString() });
                Assert.True(wording[key]!.ToString().Replace("{assistant}", named) == said, $"{name}: {said}");
            }
            else
                Assert.True(said is null, name);
            ran++;
        }
        Assert.Equal(heldDoors.Count == 0 ? 6 : 5, ran);
        Assert.Equal(heldDoors.Count == 0 ? 0 : 2, heldCases);
        Assert.Equal(heldDoors.Count == 0 ? 4 : 3, windowNotes);
    }

    /// <summary>
    /// A live outside session's lease (a process that is NOT one of this app's
    /// window servers) holds the course, greys it, and is said in the
    /// contract's words — for the Revise items, Rename,
    /// restore and Add Section — and nothing on the other course.
    /// </summary>
    [Fact]
    public void AnOutsideSessionHoldsTheCourseInTheContractsWords()
    {
        var session = LongRunningChild();
        WriteLease("ICS3U", WorkLease.Assisting, session);

        Assert.True(CourseActivity.IsAssisting(_folder, "ICS3U"));
        Assert.True(CourseActivity.IsRevisedElsewhere(_folder, "ICS3U"));
        Assert.Null(CourseActivity.WindowRevising(_folder, "ICS3U"));
        const string any = OutsideAssistantNaming.AnyAssistant;   // its lease names no door
        Assert.Equal(AssistWording.AvailableOnceYouFinishRevisingWithClaude(any), CourseActivity.BusyReason(_folder, "ICS3U"));
        Assert.Equal(AssistWording.AvailableOnceYouFinishRevisingWithClaude(any), CourseActivity.ReviseHoldReason(_folder, "ICS3U"));
        Assert.Equal(AssistWording.ClaudeIsRevisingTheCourseRename("ICS3U", any),
                     CourseActivity.AssistHoldRefusal(_folder, "ICS3U", CourseActivity.StructuralWork.Rename));
        Assert.Equal(AssistWording.ClaudeIsRevisingTheCourseRestore("ICS3U", any),
                     CourseActivity.AssistHoldRefusal(_folder, "ICS3U", CourseActivity.StructuralWork.Restore));
        Assert.Equal(AssistWording.ClaudeIsRevisingTheCourseAddSection("ICS3U", any),
                     CourseActivity.AssistHoldRefusal(_folder, "ICS3U", CourseActivity.StructuralWork.AddSection));
        Assert.False(CourseActivity.IsPreviewingOrPublishing(_folder, "ICS3U"));

        Assert.False(CourseActivity.IsAssisting(_folder, "MPM2D"));
        Assert.Null(CourseActivity.BusyReason(_folder, "MPM2D"));
        Assert.Null(CourseActivity.AssistHoldRefusal(_folder, "MPM2D", CourseActivity.StructuralWork.Rename));
    }

    /// <summary>
    /// This app's OWN window's server holds the course too, and keeps EVERY
    /// hold it had (stack-2 ruling F, review H1) — only its words differ: the
    /// window, never an outside session. Once it is forgotten (its
    /// server gone from the registry), the same lease reads as an outside one.
    /// </summary>
    [Fact]
    public void TheWindowsOwnLeaseKeepsEveryHoldInTheWindowsWords()
    {
        var server = LongRunningChild();
        WriteLease("ICS3U", WorkLease.Assisting, server);
        var registered = WindowServers.Register(server.Id, "ICS3U", 2);

        Assert.True(CourseActivity.IsAssisting(_folder, "ICS3U"));
        Assert.False(CourseActivity.IsRevisedElsewhere(_folder, "ICS3U"));
        Assert.Equal(2, CourseActivity.WindowRevising(_folder, "ICS3U")!.SectionNumber);
        string greyed = WindowHoldWording.AvailableOnceTheAssistantCloses("ICS3U", 2);
        Assert.Equal(greyed, CourseActivity.BusyReason(_folder, "ICS3U"));
        Assert.Equal(greyed, CourseActivity.ReviseHoldReason(_folder, "ICS3U"));
        Assert.Equal(WindowHoldWording.CloseTheAssistantThenRename("ICS3U", 2),
                     CourseActivity.AssistHoldRefusal(_folder, "ICS3U", CourseActivity.StructuralWork.Rename));
        Assert.Equal(WindowHoldWording.CloseTheAssistantThenRestore("ICS3U", 2),
                     CourseActivity.AssistHoldRefusal(_folder, "ICS3U", CourseActivity.StructuralWork.Restore));
        Assert.Equal(WindowHoldWording.CloseTheAssistantThenAddSection("ICS3U", 2),
                     CourseActivity.AssistHoldRefusal(_folder, "ICS3U", CourseActivity.StructuralWork.AddSection));
        foreach (string sentence in new[] { greyed, CourseActivity.AssistHoldRefusal(_folder, "ICS3U", CourseActivity.StructuralWork.Rename)! })
            Assert.DoesNotContain("Claude", sentence);

        // An outside session on the same course as well: its words come first.
        var session = LongRunningChild();
        WriteLease("ICS3U", WorkLease.Assisting, session);
        Assert.True(CourseActivity.IsRevisedElsewhere(_folder, "ICS3U"));
        Assert.Equal(AssistWording.AvailableOnceYouFinishRevisingWithClaude(OutsideAssistantNaming.AnyAssistant), CourseActivity.ReviseHoldReason(_folder, "ICS3U"));
        File.Delete(LeasePath("ICS3U", WorkLease.Assisting, session.Id));

        registered.Dispose();
        Assert.Null(WindowServers.Find(server.Id));
        Assert.True(CourseActivity.IsRevisedElsewhere(_folder, "ICS3U"));
    }

    // ---- The record a session's backup is kept by --------------------------

    /// <summary>Every <c>heldBackupRecord.nameCases</c> case through the record-name reader.</summary>
    [Fact]
    public void TheRecordNamesAreTheContracts()
    {
        var cases = ContractLoader.LoadJson("file-formats.json")["heldBackupRecord"]!["nameCases"]!.AsArray();
        Assert.Equal(4, cases.Count);
        foreach (var c in cases)
            Assert.True(c!["expectPid"]?.GetValue<int>() == HeldBackups.PidOfRecord(c["file"]!.ToString()), c["name"]!.ToString());
        // And what the writer writes, the reader reads.
        Assert.Equal(4321, HeldBackups.PidOfRecord(Path.GetFileName(HeldBackups.RecordFor(_folder, "ICS3U", 4321))));
    }

    /// <summary>
    /// Every <c>heldBackupRecord.cases</c> case through <see cref="HeldBackups.For"/>
    /// with REAL lease files and a REAL process, so the kind and liveness half
    /// is exercised, not a stubbed list of pids.
    /// </summary>
    [Fact]
    public void TheRecordCasesAreTheContracts()
    {
        var cases = ContractLoader.LoadJson("file-formats.json")["heldBackupRecord"]!["cases"]!.AsArray();
        Assert.Equal(3, cases.Count);
        foreach (var c in cases)
        {
            string name = c!["name"]!.ToString();
            ClearActivity();
            var holder = c["holder"]!;
            var process = holder["alive"]!.GetValue<bool>() ? LongRunningChild() : ExitedChild();
            foreach (var kind in holder["leases"]!.AsArray())
                WriteLease("ICS3U", kind!.ToString(), process);
            string zip = Path.Combine(_folder, "courses", "_backups", "ICS3U", "ICS3U_backup_2026-10-07_120000_assistant-section1.zip");
            // The contract's record is named for pid 4321; the real one is this process's.
            Assert.Equal(4321, HeldBackups.PidOfRecord(c["record"]!.ToString()));
            string record = HeldBackups.RecordFor(_folder, "ICS3U", process.Id);
            Directory.CreateDirectory(Path.GetDirectoryName(record)!);
            File.WriteAllText(record, zip);

            bool held = HeldBackups.For(_folder, Array.Empty<BackupItem>()).Contains(Path.GetFullPath(zip));
            Assert.True(c["expectHeld"]!.GetValue<bool>() == held, name);
            Assert.True(held == HeldBackups.ByOtherSessions(_folder).Contains(Path.GetFullPath(zip)), name);
        }
    }

    /// <summary>
    /// The backups an outside session holds are told apart from the
    /// window's (#468): a record by this app's own window server, and a zip
    /// this app's window holds, are held, but never "made by a session".
    /// </summary>
    [Fact]
    public void ASessionsBackupIsToldApartFromTheWindows()
    {
        var session = LongRunningChild();
        var windowServer = LongRunningChild();
        WriteLease("ICS3U", WorkLease.Assisting, session, "copilot");
        WriteLease("MPM2D", WorkLease.Assisting, windowServer);
        using var registered = WindowServers.Register(windowServer.Id, "MPM2D", 1);
        string backups = Path.Combine(_folder, "courses", "_backups");
        string sessions = Path.Combine(backups, "ICS3U", "ICS3U_backup_2026-10-07_120000_assistant-section1.zip");
        string windows = Path.Combine(backups, "MPM2D", "MPM2D_backup_2026-10-07_120000_assistant-section1.zip");
        Record("ICS3U", session.Id, sessions);
        Record("MPM2D", windowServer.Id, windows);
        using var open = HeldBackups.HoldWhileOpen(windows);

        var held = HeldBackups.For(_folder, Array.Empty<BackupItem>());
        Assert.Contains(Path.GetFullPath(sessions), held);
        Assert.Contains(Path.GetFullPath(windows), held);
        var bySessions = HeldBackups.ByOtherSessions(_folder);
        Assert.Equal(new[] { Path.GetFullPath(sessions) }, bySessions);

        var a = BackupItem.From(sessions, "ICS3U")!;
        var b = BackupItem.From(windows, "MPM2D")!;
        // One backup went, as in every delete that writes a line
        // (BackupDeleter.WritesATrailLine; since #1083 a delete that deleted
        // nothing says only what failed or was already gone).
        var gone = BackupItem.From(Path.Combine(backups, "ICS3U", "ICS3U_backup_2026-10-06_120000_assistant-section1.zip"), "ICS3U")!;
        var outcome = new BackupDeleter.Outcome(new[] { gone }, new[] { a, b }, Array.Empty<BackupDeleter.Failure>());
        Assert.True(BackupDeleter.WritesATrailLine(outcome));
        string line = BackupDeleter.TrailLine(outcome, bySessions);
        Assert.Contains("; kept because an open assistant conversation can restore from it: " + Path.GetFileName(windows), line);
        Assert.Contains("; kept " + Path.GetFileName(sessions) + ", which a GitHub Copilot session still open made", line);
        Assert.Equal("GitHub Copilot", bySessions.AssistantNamed(new[] { a }));
    }

    // ---- Helpers ------------------------------------------------------------

    private string Activity => Path.Combine(_folder, "courses", ".internal", "activity");

    private string LeasePath(string course, string kind, int pid) => Path.Combine(Activity, $"{course}.{kind}.{pid}.lease");

    /// <summary>Another program's lease: three lines, or with a door's key five, the fourth empty (<c>workLease.bodyCases</c>).</summary>
    private void WriteLease(string course, string kind, Process owner, string? assistant = null)
    {
        Directory.CreateDirectory(Activity);
        File.WriteAllText(LeasePath(course, kind, owner.Id), $"{owner.Id}\n{OwnerName(owner)}\n2026-10-07T00:00:00Z\n" + (assistant is null ? "" : $"\n{assistant}\n"));
    }

    private void Record(string course, int pid, string zip)
    {
        string record = HeldBackups.RecordFor(_folder, course, pid);
        Directory.CreateDirectory(Path.GetDirectoryName(record)!);
        File.WriteAllText(record, zip);
    }

    private void ClearActivity()
    {
        if (Directory.Exists(Activity)) Directory.Delete(Activity, recursive: true);
    }

    /// <summary>The name a lease records: a live process's own, and "cmd" for one that has exited (it will not say any more).</summary>
    private static string OwnerName(Process owner)
    {
        try { return owner.ProcessName; } catch (InvalidOperationException) { return "cmd"; }
    }

    private Process LongRunningChild()
    {
        var child = StrangerProcess.Start();
        _children.Add(child);
        return child;
    }

    private static Process ExitedChild()
    {
        var child = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit") { CreateNoWindow = true, UseShellExecute = false })!;
        child.WaitForExit();
        return child;
    }
}

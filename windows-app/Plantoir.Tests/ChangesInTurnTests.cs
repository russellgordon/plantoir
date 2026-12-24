using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// #1096: two changes an outside assistant sends at the same moment are
/// carried out one at a time, each with its own Undo entry, and a question
/// waits for neither (<see cref="ChangesInTurn"/>, as Program.cs's filter runs
/// every call through it).
/// </summary>
/// <remarks>
/// No timing: the second call is sent from INSIDE the first change, as it
/// says "Editing …" with its entry open, and without the turn it would run to
/// its end there and then.
/// </remarks>
[Collection(SharedActivityState.Name)]
public sealed class ChangesInTurnTests : IDisposable
{
    private const string Course = "ICS3U";
    private static readonly TimeSpan LongEnough = TimeSpan.FromSeconds(30);
    private static readonly IProgress<ProgressNotificationValue> NoProgress = new Progress<ProgressNotificationValue>(_ => { });

    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-in-turn").FullName;
    private readonly UndoHistory _history = new();
    private readonly ChangesInTurn _turns = new();
    private readonly AssistWorkspace _workspace;
    private readonly PlantoirTools _tools;

    public ChangesInTurnTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_folder, "trail.txt"));
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        string classes = Path.Combine(_folder, "courses", Course, "section1", "All Classes");
        Directory.CreateDirectory(classes);
        File.WriteAllText(Path.Combine(_folder, "courses", Course, "course_config.json"), """
            { "course_code": "ICS3U", "course_name": "A course", "deploy_target": "netlify",
              "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [],
              "section_numbers": [1] }
            """);
        for (int day = 1; day <= 4; day++)
        {
            string seen = day <= 3 ? "true" : "false";
            File.WriteAllText(PageOf(day), $"---\npublish: {seen}\ncreated: 2026-09-{day + 7:00}T07:00:00.000-0400\n---\nBody.\n");
        }
        _workspace = new AssistWorkspace(_folder, new FakeLauncher(), undo: _history);
        _tools = new PlantoirTools(_workspace);
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private string PageOf(int day) =>
        Path.Combine(_folder, "courses", Course, "section1", "All Classes", $"Unit 1, Day {day}.md");

    private bool StudentsSee(int day) => File.ReadAllText(PageOf(day)).Contains("publish: true", StringComparison.Ordinal);

    /// <summary>Hears each line as it is said, on the thread that says it.</summary>
    private sealed class HeardAtOnce(Action<string> heard) : IProgress<string>
    {
        public void Report(string value) => heard(value);
    }

    /// <summary>A call as the library starts it: beside the one under way, sharing nothing of its flow.</summary>
    private static void Beside(ExecutionContext apart, Action call) => ExecutionContext.Run(apart, _ => call(), null);

    /// <summary>"Hide Day 3", with <paramref name="meanwhile"/> run once while the change is part way.</summary>
    private Task<CallToolResult> HideDayThree(Action meanwhile)
    {
        bool sent = false;
        var hears = new HeardAtOnce(line =>
        {
            if (sent || !line.StartsWith("Editing ", StringComparison.Ordinal)) return;
            sent = true;
            meanwhile();
        });
        return _turns.Answer("unpublish_pages", async () =>
        {
            var plan = _workspace.PlanPublish(Course, 1, new[] { "Unit 1, Day 3" }, draft: true, publishes: false);
            AssistResult done = await _workspace.Apply(plan, preview: false, hears);
            return Said(done.Message);
        }, default);
    }

    private static CallToolResult Said(string text) => new() { Content = [new TextContentBlock { Text = text }] };

    // ---- One at a time ---------------------------------------------------------------

    [Fact]
    public async Task TwoChangesSentTogetherAreTwoEntriesAndUndoTakesBackOnlyTheLast()
    {
        ExecutionContext apart = ExecutionContext.Capture()!;
        Task<CallToolResult>? second = null;
        bool finishedInsideTheFirst = true;

        await HideDayThree(() =>
        {
            Beside(apart, () => second = _turns.Answer("publish_pages",
                () => _tools.PublishPages(Course, 1, NoProgress, default, new[] { "Unit 1, Day 4" }, preview: false), default));
            finishedInsideTheFirst = second!.IsCompleted;
        });
        Assert.NotNull(second);
        await second.WaitAsync(LongEnough);

        Assert.False(StudentsSee(3));
        Assert.True(StudentsSee(4));
        IReadOnlyList<UndoHistory.Entry> entries = _history.Entries;
        Assert.Equal(2, entries.Count);
        Assert.StartsWith("unpublished ", entries[0].Description);
        Assert.Contains("Unit 1, Day 3", entries[0].Description);
        Assert.StartsWith("published ", entries[1].Description);
        Assert.Contains("Unit 1, Day 4", entries[1].Description);
        Assert.False(finishedInsideTheFirst, "the second change was carried out inside the first");

        await _turns.Answer("undo_last_change", () => Task.FromResult(_tools.UndoLastChange()), default);
        Assert.False(StudentsSee(4), "the last change was not taken back");
        Assert.False(StudentsSee(3), "the change before it was taken back too");
        Assert.Contains("Unit 1, Day 3", Assert.Single(_history.Entries).Description);

        await _turns.Answer("undo_last_change", () => Task.FromResult(_tools.UndoLastChange()), default);
        Assert.True(StudentsSee(3));
        Assert.Empty(_history.Entries);
    }

    [Fact]
    public async Task AQuestionIsAnsweredWhileAChangeIsUnderWay()
    {
        ExecutionContext apart = ExecutionContext.Capture()!;
        var questions = new List<Task<CallToolResult>>();
        bool answeredAtOnce = false;

        await HideDayThree(() =>
        {
            Beside(apart, () =>
            {
                questions.Add(_turns.Answer("list_recent_changes", () => Task.FromResult(Said(_tools.ListRecentChanges())), default));
                questions.Add(_turns.Answer("list_pages", () => Task.FromResult(_tools.ListPages(Course, 1)), default));
                questions.Add(_turns.Answer("explain_publishing", () => Task.FromResult(Said(_tools.ExplainPublishing(Course, 1))), default));
            });
            answeredAtOnce = questions.TrueForAll(question => question.IsCompletedSuccessfully);
        });

        Assert.True(answeredAtOnce, "a question waited for the change");
        // The change under way is not on the list until it is finished.
        Assert.Contains("hasn’t changed anything yet", (await questions[0]).Detail());
        Assert.Contains("Unit 1, Day 4", (await questions[1]).Detail());
        Assert.Single(_history.Entries);
    }

    [Fact]
    public async Task ACancelledChangeLeavesTheQueueWithNothingDone()
    {
        var deploying = new TaskCompletionSource<CallToolResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<CallToolResult> deploy = _turns.Answer("deploy_section", () => deploying.Task, default);
        using var cancel = new CancellationTokenSource();
        Task<CallToolResult> waiting = _turns.Answer("publish_pages",
            () => _tools.PublishPages(Course, 1, NoProgress, default, new[] { "Unit 1, Day 4" }, preview: false), cancel.Token);
        Assert.False(waiting.IsCompleted);

        cancel.Cancel();
        // It leaves while the deploy is still going.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(LongEnough));
        Assert.False(deploy.IsCompleted);
        Assert.False(StudentsSee(4));
        Assert.Empty(_history.Entries);

        deploying.SetResult(Said("Deployed."));
        await deploy.WaitAsync(LongEnough);
        // The turn is free for the next change.
        CallToolResult next = await _turns.Answer("back_up_course", () => Task.FromResult(Said("Saved.")), default).WaitAsync(LongEnough);
        Assert.Equal("Saved.", next.Detail());
        Assert.False(StudentsSee(4));
    }

    [Fact]
    public async Task AChangeThatFailsLetsTheNextOneGo()
    {
        await Assert.ThrowsAsync<IOException>(() => _turns.Answer("publish_pages", () => throw new IOException("It failed."), default));
        CallToolResult next = await _turns.Answer("publish_pages", () => Task.FromResult(Said("Done.")), default).WaitAsync(LongEnough);
        Assert.Equal("Done.", next.Detail());
    }

    // ---- Which tools wait ------------------------------------------------------------

    [Fact]
    public void EveryToolThatIsNotReadOnlyWaitsItsTurnButTheOneQuestion()
    {
        var asked = new List<string>();
        foreach (var (tool, readOnly) in ReferenceWriteGate.ServedTools())
        {
            if (readOnly) Assert.False(ChangesInTurn.IsAChange(tool), $"{tool} only reads, and waits");
            else if (!ChangesInTurn.IsAChange(tool)) asked.Add(tool);
        }
        Assert.Equal("explain_publishing", Assert.Single(asked));
        Assert.True(ChangesInTurn.IsAChange("undo_last_change"));
        Assert.True(ChangesInTurn.IsAChange("deploy_section"));
        Assert.True(ChangesInTurn.IsAChange("a_tool_nobody_marked"));
    }

    /// <summary>The server has one queue, and everything asked of a call is asked in its turn. Read from source.</summary>
    [Fact]
    public void TheServerSendsEveryCallThroughTheOneQueue()
    {
        string server = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Mcp", "Program.cs"));
        int made = server.IndexOf("var changesInTurn = new ChangesInTurn();", StringComparison.Ordinal);
        int waits = server.IndexOf("await changesInTurn.Answer(context.Params?.Name, async () =>", StringComparison.Ordinal);
        int front = server.IndexOf("MissingArguments.InFrontOfTheTool(", StringComparison.Ordinal);
        int runs = server.IndexOf("await next(context, cancellation)", StringComparison.Ordinal);
        int after = server.IndexOf("PlantoirTools.AfterCall(workspace, topBefore, result, ChangesInTurn.IsAChange(context.Params?.Name));", StringComparison.Ordinal);
        Assert.True(made > 0 && waits > made && front > waits && runs > front && after > runs,
                    "Program.cs: one queue, then the checks, the tool and what follows it, all in turn");
        Assert.Equal(made, server.LastIndexOf("new ChangesInTurn()", StringComparison.Ordinal) - "var changesInTurn = ".Length);
    }

    // ---- What calls side by side share -----------------------------------------------

    [Fact]
    public void AListBeingReadIsNotAlteredByAChange()
    {
        Record("one");
        int read = 0;
        foreach (UndoHistory.Entry entry in _history.Entries)
        {
            Assert.Equal("one", entry.Description);
            Record("two");
            read++;
        }
        Assert.Equal(1, read);
        Assert.Equal(2, _history.Entries.Count);
    }

    private void Record(string description)
    {
        using UndoHistory.Recording recording = UndoHistory.Record(_history, description);
        _history.Touch(PageOf(1), "before");
        _history.Wrote(PageOf(1), "after");
        recording.Done();
    }

    [Fact]
    public async Task WhatOneCallNamesIsNotReadByAnother()
    {
        ExecutionContext apart = ExecutionContext.Capture()!;
        _workspace.MenuOfTheChange = SubjectMenuLayout.Menu.Classes;
        _workspace.MenuCourseOfTheCall = "MPM2D";
        _workspace.IsTryingAgain = true;
        _workspace.MenuDomainsOfTheCall = new System.Text.Json.Nodes.JsonObject();

        Beside(apart, () =>
        {
            Assert.Equal(SubjectMenuLayout.Menu.Section, _workspace.MenuOfTheChange);
            Assert.Null(_workspace.MenuCourseOfTheCall);
            Assert.False(_workspace.IsTryingAgain);
            Assert.Null(_workspace.MenuDomainsOfTheCall);
        });

        // Its own work reads them, on whichever thread it goes on.
        await Task.Run(() =>
        {
            Assert.Equal(SubjectMenuLayout.Menu.Classes, _workspace.MenuOfTheChange);
            Assert.Equal("MPM2D", _workspace.MenuCourseOfTheCall);
            Assert.True(_workspace.IsTryingAgain);
            Assert.NotNull(_workspace.MenuDomainsOfTheCall);
        });
    }

    [Fact]
    public void AQuestionLeavesWhatAChangeNotedAlone()
    {
        var menu = new AssistWorkspace(_folder, new FakeLauncher(), undo: _history) { Surface = AssistSurface.Menu };
        menu.NoteAChangeWithNoUndoEntry();
        CallToolResult question = PlantoirTools.AfterCall(menu, menu.TopOfTheUndoList, Said("A page."), isAChange: false);
        CallToolResult change = PlantoirTools.AfterCall(menu, menu.TopOfTheUndoList, Said("Room made."));
        Assert.False(question.Meta![AssistWorkspace.ChangedKey]!.GetValue<bool>());
        Assert.True(change.Meta![AssistWorkspace.ChangedKey]!.GetValue<bool>());
    }
}

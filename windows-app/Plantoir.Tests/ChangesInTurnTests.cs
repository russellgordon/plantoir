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
/// its end there and then. The thirty seconds are only for a test that fails.
/// </remarks>
[Collection(SharedActivityState.Name)]
public sealed class ChangesInTurnTests : IDisposable
{
    private const string Course = "ICS3U";
    private static readonly TimeSpan LongEnough = TimeSpan.FromSeconds(30);
    private static readonly IProgress<ProgressNotificationValue> NoProgress = new Progress<ProgressNotificationValue>(_ => { });

    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-in-turn").FullName;
    private readonly UndoHistory _history = new();
    private readonly ChangesInTurn _turns;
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
        _turns = new ChangesInTurn(_workspace);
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
        var saving = new TaskCompletionSource<CallToolResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<CallToolResult> copy = _turns.Answer("back_up_course", () => saving.Task, default);
        using var cancel = new CancellationTokenSource();
        Task<CallToolResult> waiting = _turns.Answer("publish_pages",
            () => _tools.PublishPages(Course, 1, NoProgress, default, new[] { "Unit 1, Day 4" }, preview: false), cancel.Token);
        Assert.False(waiting.IsCompleted);

        cancel.Cancel();
        // It leaves while the change before it is still going.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(LongEnough));
        Assert.False(copy.IsCompleted);
        Assert.False(StudentsSee(4));
        Assert.Empty(_history.Entries);

        saving.SetResult(Said("Saved."));
        await copy.WaitAsync(LongEnough);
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

    /// <summary>Cancelled between its turn coming and its first step: nothing is done, and the turn is given on.</summary>
    [Fact]
    public async Task AChangeCancelledAsItsTurnComesIsNotMade()
    {
        using var cancel = new CancellationTokenSource();
        Action? comes = () => cancel.Cancel();
        var turns = new ChangesInTurn(_workspace) { AsItsTurnComes = () => comes?.Invoke() };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => turns.Answer("publish_pages",
            () => _tools.PublishPages(Course, 1, NoProgress, default, new[] { "Unit 1, Day 4" }, preview: false), cancel.Token));
        Assert.False(StudentsSee(4));
        Assert.Empty(_history.Entries);

        comes = null;
        CallToolResult next = await turns.Answer("back_up_course", () => Task.FromResult(Said("Saved.")), default).WaitAsync(LongEnough);
        Assert.Equal("Saved.", next.Detail());
    }

    [Fact]
    public async Task AChangeStillWaitingWhenTheAssistantGoesIsNotMade()
    {
        using var gone = new CancellationTokenSource();
        var turns = new ChangesInTurn(_workspace, gone.Token);
        var saving = new TaskCompletionSource<CallToolResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<CallToolResult> copy = turns.Answer("back_up_course", () => saving.Task, default);
        Task<CallToolResult> waiting = turns.Answer("publish_pages",
            () => _tools.PublishPages(Course, 1, NoProgress, default, new[] { "Unit 1, Day 4" }, preview: false), default);

        gone.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(LongEnough));
        saving.SetResult(Said("Saved."));
        Assert.Equal("Saved.", (await copy.WaitAsync(LongEnough)).Detail());
        Assert.False(StudentsSee(4));
        Assert.Empty(_history.Entries);
    }

    // ---- Not held through a deploy or a build ----------------------------------------

    [Theory]
    [InlineData("deploy_section")]
    [InlineData("rebuild_preview")]
    public async Task AChangeIsMadeAndTakenBackWhileADeployOrARebuildRuns(string running)
    {
        var going = new TaskCompletionSource<CallToolResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<CallToolResult> run = _turns.Answer(running, () => going.Task, default);

        await _turns.Answer("publish_pages",
            () => _tools.PublishPages(Course, 1, NoProgress, default, new[] { "Unit 1, Day 4" }, preview: false), default).WaitAsync(LongEnough);
        Assert.True(StudentsSee(4));
        await _turns.Answer("undo_last_change", () => Task.FromResult(_tools.UndoLastChange()), default).WaitAsync(LongEnough);
        Assert.False(StudentsSee(4));
        Assert.False(run.IsCompleted);

        going.SetResult(Said("Done."));
        Assert.Equal("Done.", (await run.WaitAsync(LongEnough)).Detail());
    }

    /// <summary>A launcher whose preview build goes on until the test ends it.</summary>
    private sealed class BuildsUntilTold : ILauncherRunner
    {
        public TaskCompletionSource Began { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<LaunchOutcome> Ends { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<LaunchOutcome> Run(string launcher, IReadOnlyList<string> arguments, string workingFolder,
                                       IProgress<string>? progress, CancellationToken cancellation)
        {
            Began.TrySetResult();
            return Ends.Task;
        }
    }

    /// <summary>
    /// On the menu's surface, whose answers say whether the call changed
    /// anything: the first change is taken back while its preview builds, so
    /// asked only at the end it would read as having changed nothing.
    /// </summary>
    [Theory]
    [InlineData("section1/All Classes/Unit 1, Day 3", 3)]
    [InlineData("Unit 1", 1)]
    public async Task AChangeIsMadeWhileTheOneBeforeItBuildsItsPreview(string hidden, int day)
    {
        var launcher = new BuildsUntilTold();
        var workspace = new AssistWorkspace(_folder, launcher, undo: _history) { Surface = AssistSurface.Menu };
        var tools = new PlantoirTools(workspace);
        var turns = new ChangesInTurn(workspace);
        Task<CallToolResult> InTurn(string tool, Func<Task<CallToolResult>> work) => turns.Answer(tool, async () =>
        {
            UndoHistory.Entry? topBefore = workspace.TopOfTheUndoList;
            return PlantoirTools.AfterCall(workspace, topBefore, await work(), ChangesInTurn.WaitsItsTurn(tool));
        }, default);

        Task<CallToolResult> first = InTurn("unpublish_pages",
            () => tools.UnpublishPages(Course, 1, NoProgress, default, new[] { hidden }));
        await Task.WhenAny(launcher.Began.Task, first).WaitAsync(LongEnough);
        Assert.False(first.IsCompleted, "no preview was built");
        Assert.False(StudentsSee(day));

        await InTurn("publish_pages", () => tools.PublishPages(Course, 1, NoProgress, default,
            new[] { "section1/All Classes/Unit 1, Day 4" }, preview: false)).WaitAsync(LongEnough);
        IReadOnlyList<UndoHistory.Entry> entries = _history.Entries;
        Assert.Equal(2, entries.Count);
        Assert.StartsWith("unpublished ", entries[0].Description);
        Assert.StartsWith("published ", entries[1].Description);

        for (int press = 0; press < 2; press++)
            await InTurn("undo_last_change", () => Task.FromResult(tools.UndoLastChange())).WaitAsync(LongEnough);
        Assert.Empty(_history.Entries);
        Assert.True(StudentsSee(day));
        Assert.False(StudentsSee(4));
        Assert.False(first.IsCompleted);

        launcher.Ends.SetResult(new LaunchOutcome(true, "Done."));
        CallToolResult answer = await first.WaitAsync(LongEnough);
        Assert.True(answer.Meta![AssistWorkspace.ChangedKey]!.GetValue<bool>(), "the first change read as having changed nothing");
        // Its turn was given back once: one change at a time still.
        var saving = new TaskCompletionSource<CallToolResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<CallToolResult> copy = turns.Answer("back_up_course", () => saving.Task, default);
        Task<CallToolResult> next = turns.Answer("back_up_course", () => Task.FromResult(Said("Saved.")), default);
        Assert.False(next.IsCompleted);
        saving.SetResult(Said("Saved."));
        await copy.WaitAsync(LongEnough);
        await next.WaitAsync(LongEnough);
    }

    /// <summary>A question reads a page at the moment an undo writes it: the undo asks again.</summary>
    [Fact]
    public async Task AnUndoWaitsAMomentForAPageBeingRead()
    {
        await _tools.PublishPages(Course, 1, NoProgress, default, new[] { "Unit 1, Day 4" }, preview: false);
        var reading = new FileStream(PageOf(4), FileMode.Open, FileAccess.Read, FileShare.Read);
        UndoResult result;
        using (reading)
        using (HeldFiles.PausingWith(_ => reading.Dispose()))
            result = _history.Undo();
        Assert.Equal(UndoAnswer.Undid, result.Answer);
        Assert.False(StudentsSee(4));
        Assert.Empty(_history.Entries);
    }

    // ---- Which tools wait ------------------------------------------------------------

    [Fact]
    public void EveryToolThatIsNotReadOnlyWaitsItsTurnButThree()
    {
        var never = new List<string>();
        foreach (var (tool, readOnly) in ReferenceWriteGate.ServedTools())
        {
            if (readOnly) Assert.False(ChangesInTurn.WaitsItsTurn(tool), $"{tool} only reads, and waits");
            else if (!ChangesInTurn.WaitsItsTurn(tool)) never.Add(tool);
        }
        never.Sort(StringComparer.Ordinal);
        Assert.Equal(new[] { "deploy_section", "explain_publishing", "rebuild_preview" }, never);
        Assert.True(ChangesInTurn.WaitsItsTurn("undo_last_change"));
        Assert.True(ChangesInTurn.WaitsItsTurn("a_tool_nobody_marked"));
    }

    /// <summary>The server has one queue, and everything asked of a call is asked in its turn. Read from source.</summary>
    [Fact]
    public void TheServerSendsEveryCallThroughTheOneQueue()
    {
        string server = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Mcp", "Program.cs")).Replace("\r", "");
        int made = server.IndexOf("var changesInTurn = new ChangesInTurn(workspace, assistantHasGone.Token);", StringComparison.Ordinal);
        int waits = server.IndexOf("await changesInTurn.Answer(context.Params?.Name, async () =>", StringComparison.Ordinal);
        int front = server.IndexOf("MissingArguments.InFrontOfTheTool(", StringComparison.Ordinal);
        int runs = server.IndexOf("await next(context, cancellation)", StringComparison.Ordinal);
        int after = server.IndexOf("PlantoirTools.AfterCall(workspace, topBefore, result, ChangesInTurn.WaitsItsTurn(context.Params?.Name));", StringComparison.Ordinal);
        Assert.True(made > 0 && waits > made && front > waits && runs > front && after > runs,
                    "Program.cs: one queue, then the checks, the tool and what follows it, all in turn");
        Assert.Equal(made, server.LastIndexOf("new ChangesInTurn(", StringComparison.Ordinal) - "var changesInTurn = ".Length);
        int gone = server.IndexOf("MessageReader.Completion.ContinueWith(\n    _ => assistantHasGone.Cancel()", StringComparison.Ordinal);
        Assert.True(gone > after, "Program.cs: the queue is not told that the assistant has gone");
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
        _workspace.HidesWhatWasUntickedAtDeploy = true;
        _workspace.MenuDomainsOfTheCall = new System.Text.Json.Nodes.JsonObject();

        Beside(apart, () =>
        {
            Assert.Equal(SubjectMenuLayout.Menu.Section, _workspace.MenuOfTheChange);
            Assert.Null(_workspace.MenuCourseOfTheCall);
            Assert.False(_workspace.IsTryingAgain);
            Assert.False(_workspace.HidesWhatWasUntickedAtDeploy);
            Assert.Null(_workspace.MenuDomainsOfTheCall);
        });

        // Its own work reads them, on whichever thread it goes on.
        await Task.Run(() =>
        {
            Assert.Equal(SubjectMenuLayout.Menu.Classes, _workspace.MenuOfTheChange);
            Assert.Equal("MPM2D", _workspace.MenuCourseOfTheCall);
            Assert.True(_workspace.IsTryingAgain);
            Assert.True(_workspace.HidesWhatWasUntickedAtDeploy);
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

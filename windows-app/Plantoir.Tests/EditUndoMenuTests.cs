using System.Text;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>A working folder of a test with its own list, and steps made in it through the door (#949 E1).</summary>
internal sealed class EditUndoFolder
{
    internal EditUndoFolder(string root, string name)
    {
        Folder = Path.Combine(root, name);
        Directory.CreateDirectory(Path.Combine(Folder, "courses"));
        State = Path.Combine(root, "state-" + name);
        List = new UndoForThisProcess(State, null);
    }

    internal string State { get; }

    internal string Folder { get; }
    internal UndoForThisProcess List { get; }

    internal string Full(string relative) => UndoDoor.FullPath(Folder, relative);

    /// <summary>One step under the key: a new page in the course's section 1.</summary>
    internal string Make(string actionKey, string course, string page)
    {
        string relative = "courses/" + course + "/section1/" + page + ".md";
        UndoOutcome outcome = List.Door().Perform(new UndoStepDraft
        {
            ActionKey = actionKey, MadeBy = "menu", WorkingFolder = Folder, Course = course, Section = 1, Holds = "section",
            Changes = [new UndoFileChange(relative, null, Encoding.UTF8.GetBytes("# " + page + "\n"))],
        });
        Assert.Equal(UndoOutcomeKind.Applied, outcome.Kind);
        return Full(relative);
    }
}

/// <summary>
/// #949 E1: Edit ▸ Undo and Edit ▸ Redo read the front window's folder (the
/// app's FrontmostWorkingFolder), name the step, and add " (CODE)" only for a
/// step of another course; the answer is judged off the UI thread.
/// </summary>
public sealed class EditUndoMenuTests : IDisposable
{
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-edit-undo-menu-");

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static EditUndoMenu Menu(Func<string?> front, params EditUndoFolder[] folders) =>
        new(front, folder =>
        {
            foreach (EditUndoFolder candidate in folders)
                if (candidate.Folder == folder) return candidate.List;
            throw new InvalidOperationException("no list for " + (folder ?? "no folder"));
        });

    [Fact]
    public async Task TheSecondFolderInFrontIsTheOneRead()
    {
        var first = new EditUndoFolder(_root, "A");
        var second = new EditUndoFolder(_root, "B");
        first.Make("addSection", "TST1O", "One");
        second.Make("copyAPage", "TST1O", "Two");
        // The app's own rule: the main window most recently in front with a folder open.
        string? front = AppSettings.FolderInFront([(first.Folder, 1), (second.Folder, 2)]);
        EditUndoMenu menu = Menu(() => front, first, second);

        await menu.Refresh();

        Assert.Equal(second.Folder, menu.JudgedFolder);
        Assert.Equal("Undo Copy a Page", menu.Shown(new UndoMenuFront(second.Folder, "TST1O")).Undo.Title);
    }

    [Fact]
    public async Task WithSettingsInFrontTheFolderWindowBehindIsRead()
    {
        var first = new EditUndoFolder(_root, "A");
        var second = new EditUndoFolder(_root, "B");
        first.Make("addSection", "TST1O", "One");
        // Settings (no folder) is the newest in front; the folder window behind it is A.
        string? front = AppSettings.FolderInFront([(second.Folder, 1), (null, 3), (first.Folder, 2)]);
        EditUndoMenu menu = Menu(() => front, first, second);

        await menu.Refresh();

        Assert.Equal(first.Folder, menu.JudgedFolder);
        Assert.True(menu.Last.Undo.IsEnabled);
    }

    [Fact]
    public async Task WithNoFolderWindowTheNoFolderListIsRead()
    {
        string? asked = "unset";
        var noFolder = new UndoForThisProcess(Path.Combine(_root, "state-none"), null);
        var menu = new EditUndoMenu(() => AppSettings.FolderInFront([(null, 1)]), folder => { asked = folder; return noFolder; });

        await menu.Refresh();

        Assert.Null(asked);
        Assert.Equal(new UndoMenuItem("Undo", false, null), menu.Shown(new UndoMenuFront(null, null)).Undo);
    }

    [Fact]
    public async Task TheCourseIsNamedOnlyForAnotherCourseOfTheSameFolder()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(() => folder.Folder, folder);

        await menu.Refresh();

        Assert.Equal("Undo Add Section", menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo.Title);
        Assert.Equal("Undo Add Section (TST1O)", menu.Shown(new UndoMenuFront(folder.Folder, "ICS3U")).Undo.Title);
    }

    [Fact]
    public async Task TheAnswerIsJudgedOffTheCallingThread()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(() => folder.Folder, folder);
        int caller = Environment.CurrentManagedThreadId;
        var judgedOn = new List<int>();
        UndoMenuReading.ThreadSeam = id => { lock (judgedOn) judgedOn.Add(id); };
        try { await menu.Refresh(); }
        finally { UndoMenuReading.ThreadSeam = null; }

        Assert.NotEmpty(judgedOn);
        Assert.DoesNotContain(caller, judgedOn);
    }

    [Fact]
    public async Task APageChangedSinceGreysTheItemStillNamingTheStep()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        File.WriteAllText(page, "# changed outside Plantoir\n");
        EditUndoMenu menu = Menu(() => folder.Folder, folder);

        await menu.Refresh();

        Assert.Equal(new UndoMenuItem("Undo Add Section", false, null), menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo);
    }

    /// <summary>#949 E1e: menuAnswerCases' "a working folder that cannot be reached", judged over a real list (E1a's review, MEDIUM 2).</summary>
    [Fact]
    public async Task AWorkingFolderThatCannotBeReachedGreysUndoPlain()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        Directory.Delete(folder.Folder, recursive: true);
        EditUndoMenu menu = Menu(() => folder.Folder, folder);

        await menu.Refresh();

        Assert.Equal(new UndoMenuItem("Undo", false, null), menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo);
    }

    /// <summary>#949 E1f: menuAnswerCases' "a step this version cannot read at the head", judged over a real list (E1a's review, MEDIUM 2).</summary>
    [Fact]
    public async Task AStepThisVersionCannotReadAtTheHeadGreysUndoPlain()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        // The newest step's op becomes a kind no version of this app defines,
        // as a later version's step reads here.
        foreach (string segment in Directory.EnumerateFiles(folder.State, "journal-*.jsonl", SearchOption.AllDirectories))
        {
            var lines = new List<string>();
            foreach (string line in File.ReadAllLines(segment))
            {
                var read = System.Text.Json.Nodes.JsonNode.Parse(line)!.AsObject();
                if ((string?)read["event"] == "begin")
                    foreach (var op in read["step"]!["ops"]!.AsArray()) op!["kind"] = "notAKind";
                lines.Add(read.ToJsonString());
            }
            File.WriteAllLines(segment, lines);
        }
        var reread = new EditUndoFolder(_root, "A");
        EditUndoMenu menu = Menu(() => reread.Folder, reread);

        await menu.Refresh();

        Assert.Equal(new UndoMenuItem("Undo", false, null), menu.Shown(new UndoMenuFront(reread.Folder, "TST1O")).Undo);
    }

    /// <summary>#949 E1f: menuAnswerCases' "a redo refused and dropped" (ruling 20), judged over a real list: the page made again by hand, Redo refused, and Redo greyed and plain after.</summary>
    [Fact]
    public async Task ARedoRefusedAndDroppedGreysRedoPlain()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(() => folder.Folder, folder);
        await menu.Refresh();
        EditUndoChoice undone = await menu.Choose(true, menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo, null);
        Assert.True(undone.MovedTheStep);
        long redoSeq = menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Redo.Seq!.Value;
        File.WriteAllText(page, "# made again by hand\n");

        UndoOutcome refused = folder.List.Door().Redo(redoSeq);
        await menu.Refresh();

        Assert.NotEqual(UndoOutcomeKind.Redone, refused.Kind);
        Assert.Equal(new UndoMenuItem("Redo", false, null), menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Redo);
    }

    [Fact]
    public async Task NothingUndoneLeavesRedoGreyedAndPlain()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(() => folder.Folder, folder);

        await menu.Refresh();

        Assert.Equal(new UndoMenuItem("Redo", false, null), menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Redo);
    }
}

/// <summary>
/// #949 E1e (Win-35's question): Edit ▸ Undo or Redo of a step that moves or
/// takes away a course's folder open in Obsidian asks first, through
/// <see cref="UndoObsidianHold"/>, as the mac's Edit menu does: Cancel moves
/// nothing; yes quits Obsidian, and Obsidian still running moves nothing and
/// says so (Round 28 number 4); closed, the named step moves and the vaults reopen.
/// </summary>
public sealed class EditUndoMenuObsidianTests : IDisposable
{
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-edit-undo-obsidian-");

    private readonly List<string> _said = [];

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private EditUndoMenu Menu(EditUndoFolder folder, bool asksAnything, bool answer, bool stillRunning)
    {
        var obsidian = new EditUndoObsidian(
            (list, seq, direction) =>
            {
                _said.Add("checked " + seq);
                if (!asksAnything) return null;
                return new UndoObsidianHold.Request(seq, UndoObsidianHold.Question.UndoRenameCourse,
                    folder.Full("courses/ICS4U"), folder.Full("courses/ICS3U"), [folder.Full("courses/ICS4U")]);
            },
            (request, direction) => { _said.Add("asked " + request.Question); return Task.FromResult(answer); },
            new UndoObsidianHold.ObsidianCalls(
                () => { _said.Add("quit"); return Task.CompletedTask; },
                () => stillRunning,
                (from, to) => _said.Add("repointed"),
                vaults => { _said.Add("reopened " + vaults.Count); return Task.CompletedTask; }));
        return new EditUndoMenu(() => folder.Folder, candidate => folder.List, obsidian);
    }

    [Fact]
    public async Task CancelMovesNothingAndQuitsNothing()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(folder, asksAnything: true, answer: false, stillRunning: false);
        await menu.Refresh();

        EditUndoChoice choice = await menu.Choose(true, menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo, null);

        Assert.False(choice.MovedTheStep);
        Assert.True(File.Exists(page));
        Assert.DoesNotContain("quit", _said);
        Assert.Contains("asked " + UndoObsidianHold.Question.UndoRenameCourse, _said);
        Assert.Null(choice.ObsidianDidNotClose);
    }

    [Fact]
    public async Task ObsidianStillRunningAfterTheYesMovesNothingAndSaysWhich()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(folder, asksAnything: true, answer: true, stillRunning: true);
        await menu.Refresh();

        EditUndoChoice choice = await menu.Choose(true, menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo, null);

        Assert.False(choice.MovedTheStep);
        Assert.True(File.Exists(page));
        Assert.Contains("quit", _said);
        Assert.Equal(UndoObsidianHold.Question.UndoRenameCourse, choice.ObsidianDidNotClose);
        Assert.Equal("Plantoir did not undo Rename Course, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again.",
                     UndoObsidianHold.DidNotCloseText(choice.ObsidianDidNotClose!.Value));
    }

    [Fact]
    public async Task ObsidianClosedMovesTheNamedStepAndReopensTheVaults()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(folder, asksAnything: true, answer: true, stillRunning: false);
        await menu.Refresh();

        EditUndoChoice choice = await menu.Choose(true, menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo, null);

        Assert.True(choice.MovedTheStep);
        Assert.False(File.Exists(page));
        Assert.Contains("quit", _said);
        Assert.Contains("repointed", _said);
        Assert.Contains("reopened 1", _said);
    }

    [Fact]
    public async Task NoQuestionMovesTheStepAndAsksNothing()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(folder, asksAnything: false, answer: false, stillRunning: false);
        await menu.Refresh();

        EditUndoChoice choice = await menu.Choose(true, menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo, null);

        Assert.True(choice.MovedTheStep);
        Assert.False(File.Exists(page));
        Assert.DoesNotContain("quit", _said);
        Assert.Equal(1, CountAsked());
    }

    /// <summary>
    /// E1e's review, MEDIUM 1: after the yes, the check that the named step is
    /// still next opens the list (the journal's lock, its files) off the
    /// window's thread. Run as the window runs it, on one thread with its own
    /// context: the list is never opened on that thread.
    /// </summary>
    [Fact]
    public void AfterTheYesTheNamedStepIsJudgedOffTheWindowsThread()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        var openedOn = new List<int>();
        var obsidian = new EditUndoObsidian(
            (list, seq, direction) => new UndoObsidianHold.Request(seq, UndoObsidianHold.Question.UndoRenameCourse,
                folder.Full("courses/ICS4U"), folder.Full("courses/ICS3U"), [folder.Full("courses/ICS4U")]),
            (request, direction) => Task.FromResult(true),
            new UndoObsidianHold.ObsidianCalls(() => Task.CompletedTask, () => false, (from, to) => { }, vaults => Task.CompletedTask));
        var menu = new EditUndoMenu(() => folder.Folder, candidate =>
        {
            lock (openedOn) openedOn.Add(Environment.CurrentManagedThreadId);
            return folder.List;
        }, obsidian);

        using var window = new OneThreadContext();
        Task<EditUndoChoice> chosen = window.Start(async () =>
        {
            await menu.Refresh();
            return await menu.Choose(true, menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo, null);
        });
        Assert.True(((IAsyncResult)chosen).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(60)), "the choice never ended");
        EditUndoChoice choice = chosen.GetAwaiter().GetResult();

        Assert.True(choice.MovedTheStep);
        Assert.False(File.Exists(page));
        lock (openedOn)
        {
            Assert.NotEmpty(openedOn);
            Assert.DoesNotContain(window.ThreadId, openedOn);
        }
    }

    /// <summary>One thread that runs everything posted to it, in order, as the window's interface thread does.</summary>
    private sealed class OneThreadContext : SynchronizationContext, IDisposable
    {
        private readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback Callback, object? State)> _work = new();
        private readonly Thread _thread;

        public OneThreadContext()
        {
            _thread = new Thread(Pump) { IsBackground = true, Name = "the test's window thread" };
            _thread.Start();
        }

        public int ThreadId => _thread.ManagedThreadId;

        public override void Post(SendOrPostCallback d, object? state) => _work.Add((d, state));

        public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException("the window's thread is never waited on");

        public Task<T> Start<T>(Func<Task<T>> work)
        {
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task Run()
            {
                try { done.SetResult(await work()); }
                catch (Exception error) { done.SetException(error); }
            }
            Post(_ => _ = Run(), null);
            return done.Task;
        }

        public void Dispose() => _work.CompleteAdding();

        private void Pump()
        {
            SetSynchronizationContext(this);
            foreach (var (callback, state) in _work.GetConsumingEnumerable())
                callback(state);
        }
    }

    private int CountAsked()
    {
        int asked = 0;
        foreach (string line in _said)
        {
            if (line.StartsWith("checked ", StringComparison.Ordinal)) asked++;
        }
        return asked;
    }
}

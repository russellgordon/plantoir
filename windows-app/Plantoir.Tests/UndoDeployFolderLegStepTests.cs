using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1071 D2b (the folder half of the mac's D3a): a deploy's folder leg runs
/// <c>deploy.ps1 … --keep-replaced-in &lt;dir&gt;</c> with <c>&lt;dir&gt;</c> a new
/// <c>deploy-&lt;id&gt;</c> folder directly in the held place; the deploy's one
/// step gains one <c>folderDeploy</c> op for it (<c>file-formats.json</c> →
/// <c>undoJournal.opKinds.folderDeploy</c>), and the folder goes when its step
/// leaves the list, as a held zip does. <c>"kept": null</c>: no op, and the
/// folder made for it removed. A fake launcher prints the line; every folder
/// deploy goes only to a folder this test makes; no test reaches a host.
/// </summary>
// Process-wide: the activity trail's path (SharedActivityState, CLAUDE.md "Tests").
[Collection(SharedActivityState.Name)]
public sealed class UndoDeployFolderLegStepTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-d2b-");

    // The folder deploy's destination: a temporary folder of its own, outside the working folder.
    private readonly string _site = RunOwnedTempFolders.Create("plantoir-d2b-site-");
    private readonly List<string> _errors = new();

    // MARK: - Initializer

    public UndoDeployFolderLegStepTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_folder, "trail.txt"));
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        Directory.CreateDirectory(CourseDirectory);
        File.WriteAllText(Path.Combine(CourseDirectory, "course_config.json"), """
            { "course_code": "ICS3U", "course_name": "A course", "deploy_target": "local_folder",
              "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [],
              "section_numbers": [1] }
            """);
        Directory.CreateDirectory(Path.Combine(CourseDirectory, "section1", "All Classes"));
        File.WriteAllText(Path.Combine(CourseDirectory, "section1", "All Classes", "Day 1.md"), "---\npublish: true\n---\nBody.\n");
        // The folder the deploy copies into: the test's own, inside its own temporary folder.
        Directory.CreateDirectory(SectionFolder);
        File.WriteAllText(Path.Combine(SectionFolder, "Day 1.html"), "new page");
        File.WriteAllText(Path.Combine(SectionFolder, "Day 2.html"), "added page");
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_folder, recursive: true); } catch { }
        try { Directory.Delete(_site, recursive: true); } catch { }
    }

    // MARK: - Computed properties

    private string CourseDirectory => Path.Combine(_folder, "courses", "ICS3U");

    private string DeployFolder => Path.Combine(_site, "site out");

    private string SectionFolder => Path.Combine(DeployFolder, "section1");

    private string HeldPlace => Path.Combine(_folder, UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar));

    // MARK: - Functions

    private UndoForThisProcess List() => new(Path.Combine(_folder, "list"), null);

    private UndoActionStep NewStep(UndoForThisProcess list) =>
        new(new UndoStepMaker("sheet", UndoDeployOffer.DeployActionKey), _folder, "ICS3U", 1, undo: list);

    private UndoDeployStepAnswer Record(UndoActionStep step, IReadOnlyList<UndoDeployLeg> legs) =>
        UndoDeployRecord.RecordTheDeploysStep(step, "ICS3U", CourseDirectory, 1, legs, new HashSet<string>(), "fp-1", _errors.Add);

    private static string LineFor(string? kept)
    {
        var line = new JsonObject
        {
            ["destination"] = "local_folder", ["before"] = null, ["after"] = null,
            ["kept"] = kept, ["added"] = new JsonArray("Day 2.html"),
        };
        return UndoDeployRecord.MarkerPrefix + " " + line.ToJsonString();
    }

    /// <summary>A kept folder as deploy.ps1 leaves it: the replaced page inside.</summary>
    private string KeptPlaceHoldingTheOldPage()
    {
        string keptPlace = UndoDeployRecord.NewKeptPlace(_folder);
        Directory.CreateDirectory(keptPlace);
        File.WriteAllText(Path.Combine(keptPlace, "Day 1.html"), "old page");
        return keptPlace;
    }

    private UndoDeployLeg FolderLeg(string? line, string? keptPlace, bool succeeded = true) =>
        new("local_folder", "a folder", succeeded, line, keptPlace, SectionFolder);

    private static List<UndoOp> FolderOps(UndoForThisProcess list)
    {
        var ops = new List<UndoOp>();
        foreach (UndoFoldedStep step in list.Journal.Read().Folded.Steps.Values)
        {
            foreach (UndoOp op in step.Step.Ops)
            {
                if (op.Kind == UndoOp.FolderDeploy) ops.Add(op);
            }
        }
        return ops;
    }

    private static string Sha(string text) => UndoCheck.Sha(System.Text.Encoding.UTF8.GetBytes(text));

    // ---- The kept place --------------------------------------------------------

    /// <summary>(1) A new kept place is a deploy-&lt;id&gt; folder directly in the held place, a new one each time.</summary>
    [Fact]
    public void ANewKeptPlaceIsItsOwnFolderDirectlyInTheHeldPlace()
    {
        string first = UndoDeployRecord.NewKeptPlace(_folder);
        string second = UndoDeployRecord.NewKeptPlace(_folder);
        Assert.Equal(Path.GetFullPath(HeldPlace), Path.GetFullPath(Path.GetDirectoryName(first)!));
        Assert.StartsWith("deploy-", Path.GetFileName(first), StringComparison.Ordinal);
        Assert.NotEqual(first, second);
        Assert.False(Directory.Exists(first), "the launcher makes the folder, not the app");
    }

    /// <summary>(2) The folder leg's arguments carry the flag and the place; a web leg's never do.</summary>
    [Fact]
    public void TheFolderLegPassesTheFlagAndAWebLegDoesNot()
    {
        string keptPlace = UndoDeployRecord.NewKeptPlace(_folder);
        IReadOnlyList<string> folder = DeployCommand.Arguments("ICS3U", 1, new CourseConfiguration.DeployDestination("local_folder", DeployFolder),
                                                               keepReplacedIn: keptPlace);
        Assert.Equal(["ICS3U", "1", "--to-folder", DeployFolder, "--keep-replaced-in", keptPlace], folder);
        IReadOnlyList<string> web = DeployCommand.Arguments("ICS3U", 1, new CourseConfiguration.DeployDestination("netlify", ""),
                                                            keepReplacedIn: keptPlace);
        Assert.DoesNotContain("--keep-replaced-in", web);
    }

    // ---- The op ----------------------------------------------------------------

    /// <summary>(3) A folder leg's line names its kept folder: one folderDeploy op, readable, as the contract shapes it.</summary>
    [Fact]
    public void AFolderLegIsOneFolderDeployOpWithItsKeptFolder()
    {
        UndoForThisProcess list = List();
        string keptPlace = KeptPlaceHoldingTheOldPage();
        Assert.Equal(UndoDeployStepAnswer.Made, Record(NewStep(list), [FolderLeg(LineFor(keptPlace), keptPlace)]));
        UndoOp op = Assert.Single(FolderOps(list));
        Assert.True(op.Readable);
        Assert.True(UndoDeployStep.FolderShapeIsKnown(op));
        Assert.Equal(UndoHeldByZip.HeldPlace + "/" + Path.GetFileName(keptPlace), op.KeptIn);
        Assert.Equal(Path.GetFullPath(SectionFolder), op.Destination);
        Assert.Equal(Sha("old page"), Assert.Single(op.KeptFiles!, kept => kept.Key == "Day 1.html").Value);
        Assert.Equal(Sha("new page"), op.Written!["Day 1.html"]);
        Assert.Equal(Sha("added page"), op.Written!["Day 2.html"]);
        Assert.Equal(["Day 2.html"], op.Added);
        Assert.True(Directory.Exists(keptPlace), "the step names the kept folder, so it stays");
        Assert.Empty(_errors);
    }

    /// <summary>(4) "kept": null: no folderDeploy op, and the folder made for the leg is removed.</summary>
    [Fact]
    public void KeptNullRecordsNoOpAndLeavesNoFolder()
    {
        UndoForThisProcess list = List();
        string keptPlace = KeptPlaceHoldingTheOldPage();
        Record(NewStep(list), [FolderLeg(LineFor(null), keptPlace)]);
        Assert.Empty(FolderOps(list));
        Assert.False(Directory.Exists(keptPlace), "a kept folder no op names is left behind");
    }

    /// <summary>(5) A failed folder leg records nothing and its kept folder goes.</summary>
    [Fact]
    public void AFailedFolderLegLeavesNoFolder()
    {
        UndoForThisProcess list = List();
        string keptPlace = KeptPlaceHoldingTheOldPage();
        Assert.Equal(UndoDeployStepAnswer.NoStep, Record(NewStep(list), [FolderLeg(LineFor(keptPlace), keptPlace, succeeded: false)]));
        Assert.Empty(FolderOps(list));
        Assert.False(Directory.Exists(keptPlace));
    }

    // ---- The prune -------------------------------------------------------------

    /// <summary>(6) The step leaving the list (Undo, then a new change clears the Redo) takes its kept folder with it.</summary>
    [Fact]
    public void TheStepLeavingTheListPrunesItsKeptFolder()
    {
        UndoForThisProcess list = List();
        string keptPlace = KeptPlaceHoldingTheOldPage();
        Assert.Equal(UndoDeployStepAnswer.Made, Record(NewStep(list), [FolderLeg(LineFor(keptPlace), keptPlace)]));
        Assert.True(Directory.Exists(keptPlace));
        UndoStep made = Assert.Single(list.Journal.Read().Folded.Steps.Values).Step;
        UndoHeldByZip.ReleaseZipsInTheHeldPlace(made, _folder);
        Assert.False(Directory.Exists(keptPlace), "the list's prune leaves the kept folder behind");
        Assert.True(Directory.Exists(HeldPlace), "the held place itself stays");
    }

    /// <summary>(7) The journal's own prune reaches a folderDeploy step: it names something held.</summary>
    [Fact]
    public void AFolderDeployStepNamesWhatTheListsPruneReleases()
    {
        UndoForThisProcess list = List();
        string keptPlace = KeptPlaceHoldingTheOldPage();
        Record(NewStep(list), [FolderLeg(LineFor(keptPlace), keptPlace)]);
        UndoStep made = Assert.Single(list.Journal.Read().Folded.Steps.Values).Step;
        Assert.True(UndoHeldByZip.NamesHeldZips(made));
    }

    // ---- The Deploy button's run -----------------------------------------------

    /// <summary>
    /// (8) The Deploy button's run, end to end with a fake deploy.ps1 that
    /// keeps the old page where it is told to: the step's folderDeploy op
    /// names a folder that is really there, directly in the held place.
    /// </summary>
    [Fact]
    public async Task TheDeployButtonsFolderLegKeepsWhatItReplacedInTheHeldPlace()
    {
        // The fake launcher: finds --keep-replaced-in, keeps the old page there, prints the line.
        File.WriteAllText(Path.Combine(_folder, DeployCommand.ScriptName), """
            $i = [array]::IndexOf($args, '--keep-replaced-in')
            if ($i -lt 0) { Write-Output 'PLANTOIR_DEPLOY_REPLACED: {"destination":"local_folder","before":null,"after":null,"kept":null,"added":[]}'; exit 0 }
            $k = [string]$args[$i + 1]
            $null = [IO.Directory]::CreateDirectory($k)
            [IO.File]::WriteAllText([IO.Path]::Combine($k, 'Day 1.html'), 'old page')
            $t = [string]$args[[array]::IndexOf($args, '--to-folder') + 1]
            [IO.File]::WriteAllText([IO.Path]::Combine($t, 'section1', 'Day 1.html'), 'deployed page')
            $j = ConvertTo-Json -InputObject $k -Compress
            Write-Output ('PLANTOIR_DEPLOY_REPLACED: {"destination":"local_folder","before":null,"after":null,"kept":' + $j + ',"added":["Day 2.html"]}')
            exit 0
            """);
        Course? course = null;
        foreach (Course found in Plantoir.Core.Models.Workspace.DiscoverCourses(_folder))
        {
            if (found.Code == "ICS3U") course = found;
        }
        Assert.NotNull(course);
        var lists = new UndoLists(Path.Combine(_folder, "lists"), null);
        using var context = new SingleThreadContext();
        var run = new MultiDestinationDeployRunner(context) { UndoListsOfATest = lists };
        await RunOn(context, () => run.RunAsync(course!, 1, [new CourseConfiguration.DeployDestination("local_folder", DeployFolder)], "",
                                                _folder, buildReason: null));

        Assert.True(run.CurrentOutcome.AllSucceeded);
        var ops = new List<UndoOp>();
        foreach (UndoFoldedStep step in lists.ForWorkingFolder(_folder).Journal.Read().Folded.Steps.Values)
        {
            foreach (UndoOp op in step.Step.Ops)
            {
                if (op.Kind == UndoOp.FolderDeploy) ops.Add(op);
            }
        }
        UndoOp folderOp = Assert.Single(ops);
        Assert.True(UndoHeldByZip.IsInTheHeldPlace(folderOp.KeptIn!));
        string keptOnDisk = Path.Combine(_folder, folderOp.KeptIn!.Replace('/', Path.DirectorySeparatorChar));
        Assert.Equal(Path.GetFullPath(HeldPlace), Path.GetFullPath(Path.GetDirectoryName(keptOnDisk)!));
        Assert.Equal("old page", File.ReadAllText(Path.Combine(keptOnDisk, "Day 1.html")));
        Assert.Equal(Sha("old page"), folderOp.KeptFiles!["Day 1.html"]);
        // The destination recorded is the section folder deploy.ps1 copied into, fully qualified (review LOW 4).
        Assert.Equal(Path.GetFullPath(SectionFolder), folderOp.Destination);
        Assert.True(Path.IsPathFullyQualified(folderOp.Destination!));
        Assert.Equal(Sha("deployed page"), folderOp.Written!["Day 1.html"]);
    }

    // ---- The assistant window's loop (review MEDIUM 1) --------------------------

    /// <summary>A launcher that keeps the old page where --keep-replaced-in says, as deploy.ps1 does, and prints the line.</summary>
    private sealed class KeepingLauncher : ILauncherRunner
    {
        internal List<IReadOnlyList<string>> DeployArguments { get; } = new();

        Task<LaunchOutcome> ILauncherRunner.Run(string launcher, IReadOnlyList<string> arguments, string workingFolder,
                                                IProgress<string>? progress, CancellationToken cancellation)
        {
            if (launcher != "deploy") return Task.FromResult(new LaunchOutcome(true, "built"));
            DeployArguments.Add(arguments);
            string? kept = null;
            int flag = -1;
            for (int index = 0; index < arguments.Count; index++)
            {
                if (arguments[index] == "--keep-replaced-in") flag = index;
            }
            if (flag >= 0)
            {
                kept = arguments[flag + 1];
                Directory.CreateDirectory(kept);
                File.WriteAllText(Path.Combine(kept, "Day 1.html"), "old page");
            }
            return Task.FromResult(new LaunchOutcome(true, "deployed", DeployReplacedLines: [LineFor(kept)]));
        }
    }

    private void DeploysToTheFolder()
    {
        var config = new JsonObject
        {
            ["course_code"] = "ICS3U", ["course_name"] = "A course", ["deploy_target"] = "local_folder",
            ["deploy_folder_path"] = DeployFolder, ["num_sections"] = 1, ["per_section_folders"] = new JsonArray("All Classes"),
            ["per_section_files"] = new JsonArray(), ["section_numbers"] = new JsonArray(1),
        };
        File.WriteAllText(Path.Combine(CourseDirectory, "course_config.json"), config.ToJsonString());
    }

    /// <summary>(9) The assistant window's deploy to a folder passes the flag and its step holds the folderDeploy op.</summary>
    [Fact]
    public async Task TheAssistantWindowsFolderLegIsAFolderDeployOp()
    {
        DeploysToTheFolder();
        UndoForThisProcess list = List();
        var launcher = new KeepingLauncher();
        await new AssistWorkspace(_folder, launcher, undo: new UndoHistory()) { Surface = AssistSurface.LocalWindow, UndoList = list }
            .Deploy("ICS3U", 1);
        Assert.Contains("--keep-replaced-in", Assert.Single(launcher.DeployArguments));
        UndoOp op = Assert.Single(FolderOps(list));
        Assert.Equal(Path.GetFullPath(SectionFolder), op.Destination);
        Assert.True(UndoHeldByZip.IsInTheHeldPlace(op.KeptIn!));
        string keptOnDisk = Path.Combine(_folder, op.KeptIn!.Replace('/', Path.DirectorySeparatorChar));
        Assert.Equal("old page", File.ReadAllText(Path.Combine(keptOnDisk, "Day 1.html")));
        Assert.Equal(Sha("old page"), op.KeptFiles!["Day 1.html"]);
    }

    /// <summary>(10) An outside assistant's deploy to a folder keeps nothing: no flag, nothing in the held place.</summary>
    [Fact]
    public async Task AnOutsideAssistantsFolderLegKeepsNothing()
    {
        DeploysToTheFolder();
        var launcher = new KeepingLauncher();
        await new AssistWorkspace(_folder, launcher, undo: new UndoHistory()) { Surface = AssistSurface.Outside, UndoList = List() }
            .Deploy("ICS3U", 1);
        Assert.DoesNotContain("--keep-replaced-in", Assert.Single(launcher.DeployArguments));
        Assert.False(Directory.Exists(HeldPlace) && Directory.EnumerateDirectories(HeldPlace).Any());
    }

    // ---- What the op holds -----------------------------------------------------

    /// <summary>(11) A kept folder that cannot be listed whole records no op and says so; never a short keptFiles (review LOW 3).</summary>
    [Fact]
    public void AKeptFolderThatCannotBeReadWholeRecordsNoOp()
    {
        UndoForThisProcess list = List();
        string keptPlace = KeptPlaceHoldingTheOldPage();
        string held = Path.Combine(keptPlace, "Day 3.html");
        File.WriteAllText(held, "another old page");
        using (new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Record(NewStep(list), [FolderLeg(LineFor(keptPlace), keptPlace)]);
        }
        Assert.Empty(FolderOps(list));
        Assert.Contains(_errors, error => error.Contains("reading what the deploy replaced", StringComparison.Ordinal)
                                          && error.Contains("Edit ▸ Undo does not take back the deploy to a folder.", StringComparison.Ordinal));
    }

    /// <summary>(12) A folder leg listed before a web leg: the website op still comes first, as undo.deployStep.step orders them (review LOW 1).</summary>
    [Fact]
    public void TheWebsiteOpComesBeforeTheFolderOp()
    {
        UndoForThisProcess list = List();
        string keptPlace = KeptPlaceHoldingTheOldPage();
        const string netlify = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"3f1c\",\"before\":null,\"after\":\"d-new\"}";
        Assert.Equal(UndoDeployStepAnswer.Made,
                     Record(NewStep(list), [FolderLeg(LineFor(keptPlace), keptPlace), new UndoDeployLeg("netlify", "Netlify", true, netlify)]));
        var kinds = new List<string>();
        foreach (UndoFoldedStep step in list.Journal.Read().Folded.Steps.Values)
        {
            foreach (UndoOp op in step.Step.Ops) kinds.Add(op.Kind);
        }
        int website = kinds.IndexOf(UndoOp.External);
        int folder = kinds.IndexOf(UndoOp.FolderDeploy);
        Assert.True(website >= 0 && folder >= 0, string.Join(",", kinds));
        Assert.True(website < folder, string.Join(",", kinds));
    }

    /// <summary>Runs <see cref="MultiDestinationDeployRunner.RunAsync"/> on a one-thread context, as the window's thread runs it.</summary>
    private static async Task RunOn(SingleThreadContext context, Func<Task> run)
    {
        var finished = new TaskCompletionSource();
        context.Post(async _ =>
        {
            try { await run(); finished.SetResult(); }
            catch (Exception error) { finished.SetException(error); }
        }, null);
        await finished.Task.WaitAsync(TimeSpan.FromMinutes(2));
    }

    /// <summary>One thread, one queue (UndoDeployStepRecordTests' own): the window's thread to RunAsync.</summary>
    private sealed class SingleThreadContext : SynchronizationContext, IDisposable
    {
        // MARK: - Stored properties

        private readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();

        // MARK: - Initializer

        public SingleThreadContext()
        {
            var thread = new Thread(() =>
            {
                SetSynchronizationContext(this);
                foreach (var (callback, state) in _queue.GetConsumingEnumerable()) callback(state);
            }) { IsBackground = true };
            thread.Start();
        }

        // MARK: - Functions

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public override void Send(SendOrPostCallback d, object? state)
        {
            using var done = new ManualResetEventSlim();
            _queue.Add((_ => { try { d(state); } finally { done.Set(); } }, null));
            done.Wait();
        }

        public void Dispose() => _queue.CompleteAdding();
    }
}

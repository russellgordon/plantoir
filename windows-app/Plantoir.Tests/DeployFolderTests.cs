using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #986: a deploy folder is chosen, never typed; its row; and Deploy greyed
/// while it cannot be used. The cases are <c>app-rules.json</c> →
/// <c>configurationRules.deployFolderRow</c> (the mac's <c>DeployFolderTests</c>).
/// </summary>
public sealed class DeployFolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-deploy-folder").FullName;
    private readonly string _folder;
    private readonly string _missing;
    private readonly string _file;
    private readonly string _locked;

    public DeployFolderTests()
    {
        _folder = Directory.CreateDirectory(Path.Combine(_root, "site")).FullName;
        _missing = Path.Combine(_root, "gone");
        _file = Path.Combine(_root, "a-file.txt");
        File.WriteAllText(_file, "x");
        _locked = Directory.CreateDirectory(Path.Combine(_root, "locked")).FullName;
        SetLock(_locked, locked: true);
    }

    public void Dispose()
    {
        SetLock(_locked, locked: false);
        Directory.Delete(_root, recursive: true);
    }

    private static void SetLock(string folder, bool locked)
    {
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,
            FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories, AccessControlType.Deny);
        var info = new DirectoryInfo(folder);
        DirectorySecurity security = info.GetAccessControl();
        if (locked) security.AddAccessRule(rule); else security.RemoveAccessRule(rule);
        info.SetAccessControl(security);
    }

    private static JsonNode Rules => ContractLoader.LoadJson("app-rules.json")["configurationRules"]!;
    private static string Gone => ContractLoader.LoadJson("shared-rules.json")["courseSettingsWording"]!["deployFolderGone"]!.ToString();

    private static CourseConfiguration Course(string target, string path, params CourseConfiguration.AdditionalDeployTarget[] additional)
    {
        var config = CourseConfiguration.FromDictionary(new JObject());
        config.DeployTarget = target;
        config.DeployFolderPath = path;
        config.AdditionalDeployTargets = additional.ToList();
        return CourseConfiguration.FromDictionary(config.Values);
    }

    private static CourseConfiguration.AdditionalDeployTarget FolderCopy(string path) => new("local_folder", path);

    // ---- The row ---------------------------------------------------------------------

    [Fact]
    public async Task EveryContractCaseHoldsForThePrimaryFolderAndTheAdditionalOne()
    {
        var cases = Rules["deployFolderRow"]!["cases"]!.AsArray();
        Assert.Equal(6, cases.Count);
        foreach (var c in cases)
        {
            string input = c!["input"]!.ToString();
            string path = input.Replace("@FOLDER@", _folder).Replace("@MISSING@", _missing)
                               .Replace("@FILE@", _file).Replace("@LOCKED@", _locked);
            string? line = c["line"]?.ToString() switch
            {
                null => null,
                "deployFolderGone" => Gone,
                "expectProblem" => Rules["deployFolder"]!.AsArray()
                    .Single(problem => problem!["input"]!.ToString() == input)!["expectProblem"]!.ToString(),
                var other => throw new Xunit.Sdk.XunitException($"a line nobody knows: {other}"),
            };
            var looks = new FolderLooks(DeployFolders.TakesFiles);
            DeployFolders.LookAt(path, looks);
            if (CourseConfiguration.DeployFolderLocationProblem(path) is null) await looks.Look(path);

            DeployFolderRow row = DeployFolders.Row(path, looks);
            Assert.True(line == row.Line, $"{input}: said \"{row.Line}\"");
            Assert.True(c["trail"]!.ToString() == row.Shown.ToString().ToLowerInvariant(), $"{input}: the trail is {row.Shown}");
            bool available = c["deployAvailable"]!.GetValue<bool>();
            foreach (var course in new[] { Course("local_folder", path), Course("netlify", "", FolderCopy(path)) })
                Assert.True(available == DeployFolders.AllUsable(course.SavedDeployDestinations, looks), $"{input}: Deploy");
        }
    }

    [Fact]
    public void TheSentenceIsTheContractsAndTheGreyedButtonsHelp()
    {
        Assert.Equal("Select a new folder to make it possible to deploy your site.", Gone);
        Assert.Equal(Gone, CourseSettingsWording.DeployFolderGone);
        var greyed = SectionButtons.Deploy(deployUnderWay: false, building: false, notReady: null, renamingAFolder: false,
                                           copying: false, courseCode: "ICS3U", deployFoldersAreUsable: false);
        Assert.Equal(new SectionButtons.Look(false, Gone, Gone), greyed);
        var usable = SectionButtons.Deploy(deployUnderWay: false, building: false, notReady: null, renamingAFolder: false,
                                           copying: false, courseCode: "ICS3U", deployFoldersAreUsable: true);
        Assert.Equal(new SectionButtons.Look(true, SectionButtons.DeployOrdinaryHelp, ""), usable);
        // The folder's readiness is said first, as on the mac.
        var notReady = SectionButtons.Deploy(deployUnderWay: false, building: false, notReady: "not ready", renamingAFolder: false,
                                             copying: false, courseCode: "ICS3U", deployFoldersAreUsable: false);
        Assert.Equal("not ready", notReady.Tip);
    }

    [Fact]
    public void OnlyAFolderDestinationHoldsDeployAndOnlyByTheSavedSettings()
    {
        var looks = new FolderLooks(_ => false);
        var course = Course("cloudflare_pages", "", new CourseConfiguration.AdditionalDeployTarget("netlify", ""));
        Assert.True(DeployFolders.AllUsable(course.SavedDeployDestinations, looks));
        course.DeployTarget = "local_folder";   // edited, not saved
        Assert.True(DeployFolders.AllUsable(course.SavedDeployDestinations, looks));
        Assert.False(DeployFolders.AllUsable(course.AllDeployDestinations, looks));
    }

    [Fact]
    public void LookingAtAFolderWritesNothingInIt()
    {
        var before = new DateTime(2026, 1, 5, 8, 0, 0, DateTimeKind.Utc);
        Directory.SetLastWriteTimeUtc(_folder, before);
        Assert.True(DeployFolders.TakesFiles(_folder));
        Assert.Equal(before, Directory.GetLastWriteTimeUtc(_folder));
        Assert.Empty(Directory.GetFileSystemEntries(_folder));
    }

    // ---- Looking off the window's thread ------------------------------------------------

    [Fact]
    public async Task AFolderThatNeverAnswersHoldsNothingUpAndTheLastAnswerStands()
    {
        using var mayAnswer = new ManualResetEventSlim(true);
        int asked = 0, atOnce = 0, mostAtOnce = 0;
        bool answer = false;
        var looks = new FolderLooks(_ =>
        {
            int now = Interlocked.Increment(ref atOnce);
            mostAtOnce = Math.Max(mostAtOnce, now);
            Interlocked.Increment(ref asked);
            mayAnswer.Wait();
            Interlocked.Decrement(ref atOnce);
            return Volatile.Read(ref answer);
        });
        Assert.Null(looks.Answer(_folder));
        Assert.Equal(DeployFolderRow.Trail.Plain, DeployFolders.Row(_folder, looks).Shown);   // nothing found wrong yet
        Assert.False(await looks.Look(_folder));
        Assert.Equal(DeployFolderRow.Trail.Questioned, DeployFolders.Row(_folder, looks).Shown);

        int news = 0;
        looks.Changed += () => Interlocked.Increment(ref news);
        mayAnswer.Reset();
        Volatile.Write(ref answer, true);
        Task<bool> first = looks.Look(_folder);
        Task<bool> second = looks.Look(_folder);   // the window came to the front again meanwhile
        Assert.False(first.IsCompleted);
        Assert.False(looks.Answer(_folder));       // the last answer stands
        mayAnswer.Set();
        Assert.True(await first);
        Assert.True(await second);
        Assert.True(looks.Answer(_folder));
        Assert.Equal(1, mostAtOnce);
        Assert.InRange(asked, 2, 3);
        Assert.Equal(1, news);
    }

    [Fact]
    public async Task AskedAgainDuringALookLooksOnceMore()
    {
        using var asking = new ManualResetEventSlim();
        using var mayAnswer = new ManualResetEventSlim();
        int asked = 0;
        var looks = new FolderLooks(_ =>
        {
            int turn = Interlocked.Increment(ref asked);
            asking.Set();
            mayAnswer.Wait();
            return turn == 2;   // the drive came back during the first look
        });
        Task<bool> look = looks.Look(_folder);
        asking.Wait();
        _ = looks.Look(_folder);
        mayAnswer.Set();
        Assert.True(await look);
        Assert.Equal(2, asked);
    }

    [Fact]
    public async Task DeployComesBackWithTheFolder()
    {
        var course = Course("local_folder", _missing);
        var looks = new FolderLooks(DeployFolders.TakesFiles);
        await looks.Look(_missing);
        Assert.False(DeployFolders.AllUsable(course.SavedDeployDestinations, looks));
        Directory.CreateDirectory(_missing);
        await looks.Look(_missing);
        Assert.True(DeployFolders.AllUsable(course.SavedDeployDestinations, looks));
    }

    // ---- Choosing ----------------------------------------------------------------------

    [Fact]
    public async Task CancelPutsTheControlsBackAndChangesNothing()
    {
        var course = Course("netlify", "");
        string before = course.Values.ToString();
        int putBack = 0;
        var choice = new DeployFolderChoice(() => Task.FromResult<string?>(null));
        foreach (var slot in new[] { DeployFolderSlot.Primary, DeployFolderSlot.Additional })
            await choice.Choose(slot, (_, path) => course.DeployFolderPath = path, () => putBack++);
        Assert.Equal(2, putBack);
        Assert.Null(choice.Asking);
        Assert.Equal(before, course.Values.ToString());
        Assert.False(course.HasUnsavedChanges);
    }

    /// <summary>The course is read again by an Undo while the picker is open: the answer goes to the course on screen then, never the one that opened it.</summary>
    [Fact]
    public async Task TheFolderChosenGoesToTheCourseReadAgainMeanwhile()
    {
        var opened = Course("netlify", "");
        CourseConfiguration onScreen = opened;
        var answer = new TaskCompletionSource<string?>();
        var choice = new DeployFolderChoice(() => answer.Task);
        int taken = 0;
        Task choosing = choice.Choose(DeployFolderSlot.Primary, (_, path) =>
        {
            taken++;
            onScreen.DeployFolderPath = path;
            onScreen.DeployTarget = "local_folder";
        }, () => Assert.Fail("a folder was chosen"));
        Assert.Equal(DeployFolderSlot.Primary, choice.Asking);
        onScreen = Course("netlify", "");
        answer.SetResult(_folder);
        await choosing;
        Assert.Equal(1, taken);
        Assert.Null(choice.Asking);
        Assert.False(opened.HasUnsavedChanges);
        Assert.Equal(new[] { new CourseConfiguration.DeployDestination("local_folder", _folder) }, onScreen.AllDeployDestinations);
    }

    [Fact]
    public async Task OnlyOnePickerIsOpenAtATime()
    {
        var answer = new TaskCompletionSource<string?>();
        int opened = 0, putBack = 0;
        var choice = new DeployFolderChoice(() => { opened++; return answer.Task; });
        Task first = choice.Choose(DeployFolderSlot.Primary, (_, _) => { }, () => { });
        Task second = choice.Choose(DeployFolderSlot.Additional, (_, _) => { }, () => putBack++);
        Assert.Equal((1, 1), (opened, putBack));
        answer.SetResult(null);
        await Task.WhenAll(first, second);
    }

    [Fact]
    public void AFolderIsAskedForOnlyWhenNoneIsKept()
    {
        Assert.True(DeployFolderChoice.NeedsAFolder("local_folder", "  "));
        Assert.False(DeployFolderChoice.NeedsAFolder("local_folder", _folder));
        Assert.False(DeployFolderChoice.NeedsAFolder("netlify", ""));
    }

    [Fact]
    public void TheAdditionalCopyIsSwitchedOnWithItsFolderAndChosenAgain()
    {
        var netlify = new CourseConfiguration.AdditionalDeployTarget("netlify", "");
        var on = DeployFolderChoice.WithFolder(new[] { netlify }, _folder);
        Assert.Equal(new[] { netlify, FolderCopy(_folder) }, on);
        Assert.Equal(new[] { netlify, FolderCopy(_root) }, DeployFolderChoice.WithFolder(on, _root));
    }

    // ---- The Account ID ------------------------------------------------------------------

    [Fact]
    public void AMissingAccountIdIsSaidOnlyInTheNewCourseWindow()
    {
        string missing = CourseConfiguration.CloudflareAccountProblem("")!;
        string malformed = CourseConfiguration.CloudflareAccountProblem("abc")!;
        static List<string> Said(string id, bool wizard) =>
            PublishingDestinations.CloudflareNotice(id, wizard).Select(part => part.Text.TrimEnd()).ToList();
        Assert.Equal(new[] { PublishingDestinations.CloudflareSizeNote }, Said("", wizard: false));
        Assert.Equal(missing, Said("", wizard: true)[0]);
        Assert.Equal(malformed, Said("abc", wizard: false)[0]);
        Assert.Equal(malformed, Said("abc", wizard: true)[0]);
    }

    // ---- What a view cannot be built here to show ---------------------------------------

    private static string App(params string[] path) => File.ReadAllText(Path.Combine(
        new[] { ContractLoader.RepositoryRoot, "windows-app", "Plantoir" }.Concat(path).ToArray())).Replace("\r\n", "\n");

    [Fact]
    public void NoTextBoxTakesAFolderAndNothingElseChoosesOne()
    {
        string view = App("Views", "PublishingChoiceView.cs");
        Assert.DoesNotContain("TextBox", view);
        Assert.DoesNotContain("Pickers.FolderPicker", view);
        Assert.Contains("Services.DeployFolderPicker.Ask(", view);
        foreach (string file in new[] { "CourseSettingsView.xaml.cs", "NewCourseDialog.cs" })
            Assert.DoesNotContain("Pickers.FolderPicker", App("Views", file));
    }

    [Fact]
    public void ThereIsOneTrailInTheApp()
    {
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
        var trails = new List<string>();
        foreach (string file in Directory.EnumerateFiles(app, "*.*", SearchOption.AllDirectories))
        {
            string inside = Path.GetRelativePath(app, file);
            if (inside.StartsWith("bin") || inside.StartsWith("obj") || !(file.EndsWith(".xaml") || file.EndsWith(".cs"))) continue;
            string text = File.ReadAllText(file);
            if (text.Contains("<BreadcrumbBar ") || text.Contains("new BreadcrumbBar")) trails.Add(inside);
        }
        Assert.Equal(new[] { Path.Combine("Views", "FolderTrail.xaml") }, trails);
        Assert.Contains("<views:FolderTrail x:Name=\"WorkingFolderTrail\"", App("MainWindow.xaml"));
        Assert.Contains("new FolderTrail {", App("Views", "PublishingChoiceView.cs"));
    }

    [Fact]
    public void TheFolderAndItsDestinationAreOneChange()
    {
        string view = App("Views", "PublishingChoiceView.cs");
        int start = view.IndexOf("private void Take(DeployFolderSlot slot, string path)", StringComparison.Ordinal);
        Assert.True(start >= 0, "nothing takes the folder chosen");
        string take = view[start..view.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        Assert.Equal(2, take.Split("Changed?.Invoke()").Length);
        Assert.True(take.IndexOf("_setPath(path)", StringComparison.Ordinal) < take.IndexOf("Changed?.Invoke()", StringComparison.Ordinal));
        Assert.True(take.IndexOf("_setTarget(\"local_folder\")", StringComparison.Ordinal) < take.IndexOf("Changed?.Invoke()", StringComparison.Ordinal));
        Assert.Contains("_onScreen()?.Take(", view);
    }

    [Fact]
    public void TheSectionPageLooksWhenItShowsWhenItsWindowComesForwardWhenADriveChangesAndAfterAnUndo()
    {
        string page = App("Views", "SectionDetailView.xaml.cs");
        foreach (string method in new[] { "private void OnLoaded(", "private void OnWindowActivated(", "internal void ShowTheUndoResult(" })
        {
            int start = page.IndexOf(method, StringComparison.Ordinal);
            string body = page[start..page.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
            Assert.True(body.Contains("LookAtTheDeployFolders();"), $"{method} does not look");
        }
        Assert.Contains("Services.DriveChanges.Changed += LookAtTheDeployFolders;", page);
        // The button, and the greying the offer after an Undo reads.
        Assert.Equal(3, page.Split("DeployFolders.AllUsable(").Length);
        Assert.DoesNotContain("DeployFolderProblem(", page);
        Assert.DoesNotContain("DeployFolderProblem(", App("Views", "PublishingChoiceView.cs"));
    }

    [Fact]
    public void ThePickerRefusesWithTheFoldersOwnSentenceAndStaysOpen()
    {
        string picker = App("Services", "DeployFolderPicker.cs");
        Assert.Contains("CourseConfiguration.DeployFolderProblem(PathOf(dialog)) is not { } problem) return Accept;", picker);
        Assert.Contains("private const int Refuse = 1;", picker);
        Assert.Contains("return Refuse;", picker);
    }
}

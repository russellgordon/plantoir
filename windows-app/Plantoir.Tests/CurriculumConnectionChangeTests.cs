using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Win32.SafeHandles;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// Course Settings' Curriculum connections (#1070, rulings 93, 107 and 231;
/// the mac's <c>CurriculumConnectionChangeTests</c>): after a press on either
/// button every page with a connection and the setting are in the chosen form,
/// or nothing has changed. Real courses on the disk, from
/// <c>shared-rules.json</c> → <c>curriculumRules.connectionForms.courseChange</c>.
/// That a killed change is whole or absent is <see cref="ChangeOutsideUndoTests"/>'.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class CurriculumConnectionChangeTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string Code = "TST1O";
    private const string Program = "Microsoft Word";
    private const string Listed = "Words.\n\n## Curriculum connection\n\n![[A1.1]]\n";
    private const string Folded = "Words.\n\n> [!INFO]- Curriculum connection\n>\n> ![[A1.1]]\n";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-connection-change-");
    private readonly string _trail;
    private readonly UndoLists _lists;
    /// <summary>The test's own changes left part way, whose tries are as good as never made by themselves.</summary>
    private readonly ChangesLeftPartWay _changes = new() { KeepsTryingEvery = TimeSpan.FromHours(1) };
    private readonly List<Process> _children = [];

    /// <summary>The working folder in use: each contract case has one of its own.</summary>
    private string _folder = "";

    // ---- Computed properties ---------------------------------------------------------

    private static JsonNode Contract => ContractLoader.LoadJson("shared-rules.json")["curriculumRules"]!["connectionForms"]!["courseChange"]!;

    private string CourseFolder => Path.Combine(_folder, "courses", Code);

    private string SettingsFile => Path.Combine(CourseFolder, "course_config.json");

    // ---- Initializer -----------------------------------------------------------------

    public CurriculumConnectionChangeTests()
    {
        CourseActivity.Reset();
        AssistActivity.Reset();
        _trail = Path.Combine(_root, "trail.txt");
        ActivityTrail.SetCustomLogPathForTesting(_trail);
        _lists = new UndoLists(Path.Combine(_root, "state", "undo"), _ => { });
    }

    public void Dispose()
    {
        CourseActivity.Reset();
        AssistActivity.Reset();
        _changes.ForgetAll();
        ActivityTrail.SetCustomLogPathForTesting(null);
        foreach (Process child in _children)
        {
            try { child.Kill(); child.WaitForExit(5000); } catch { }
            child.Dispose();
        }
        foreach (string path in Directory.EnumerateFiles(_root, "*.md", SearchOption.AllDirectories)) File.SetAttributes(path, FileAttributes.Normal);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions: the course ---------------------------------------------------------

    private static CurriculumConnectionForm FormNamed(JsonNode? value) => CurriculumConnectionForms.Named(value!.ToString());

    private string FileOf(string page) => Path.Combine(CourseFolder, page.Replace('/', Path.DirectorySeparatorChar));

    private Course ACourse(string name, IReadOnlyDictionary<string, byte[]> pages, string? setting, params string[] classFolders)
    {
        _folder = Path.Combine(_root, name);
        Directory.CreateDirectory(CourseFolder);
        File.WriteAllText(Path.Combine(_folder, Workspace.MarkerLauncher), "");
        foreach ((string page, byte[] bytes) in pages)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FileOf(page))!);
            File.WriteAllBytes(FileOf(page), bytes);
        }
        var settings = new JObject
        {
            ["course_code"] = Code, ["course_name"] = "A course", ["section_numbers"] = new JArray(1),
            ["shared_folders"] = new JArray("Concepts", "Tasks"), ["per_section_folders"] = new JArray(classFolders),
        };
        if (setting is not null) settings["curriculum_connections"] = setting;
        File.WriteAllText(SettingsFile, settings.ToString());
        _lists.IdentityMadeFor(_folder);
        return new Course(Code, CourseFolder, CourseConfiguration.Load(SettingsFile));
    }

    /// <summary>Two pages listed in full, in a course that has recorded nothing.</summary>
    private Course AnOrdinaryCourse(string name = "Folder") => ACourse(name, new Dictionary<string, byte[]>
    {
        ["Concepts/Loops.md"] = Encoding.UTF8.GetBytes(Listed),
        ["Tasks/Testing Conductivity.md"] = Encoding.UTF8.GetBytes(Listed),
    }, null, "All Classes");

    private string? SettingOnDisk => (string?)JObject.Parse(File.ReadAllText(SettingsFile))["curriculum_connections"];

    /// <summary>Every page and the settings, as the disk holds them.</summary>
    private SortedDictionary<string, string> Files()
    {
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFiles(CourseFolder, "*", SearchOption.AllDirectories))
            found[Path.GetRelativePath(CourseFolder, path).Replace('\\', '/')] = Convert.ToBase64String(File.ReadAllBytes(path));
        return found;
    }

    private void AssertPagesAre(string text)
    {
        Assert.Equal(text, File.ReadAllText(FileOf("Concepts/Loops.md")));
        Assert.Equal(text, File.ReadAllText(FileOf("Tasks/Testing Conductivity.md")));
    }

    private CurriculumConnectionsChoice Choice(Course course, Func<Task>? whenTheSettingsAreWritten = null, SavePatience? patience = null) =>
        new(course, whenTheSettingsAreWritten ?? (() => Task.CompletedTask))
        {
            Lists = _lists, Patience = patience ?? EverythingStaysInUse.Brief, Programs = new Says(Program), Changes = _changes,
        };

    /// <summary>The lists of changes outside Undo on the disk now.</summary>
    private List<string> ChangesLeft()
    {
        string place = Path.Combine(_root, "state", "undo", "outside-undo", _lists.ExistingIdentityOf(_folder)!);
        return Directory.Exists(place) ? Directory.EnumerateDirectories(place).ToList() : [];
    }

    private sealed class Says(string? program) : IProgramUsingAFile
    {
        public FileHolders WhoHolds(string fullPath) =>
            program is null ? FileHolders.NoneOrCannotTell : new FileHolders(FileHoldersKind.OneName, program);
    }

    // ---- Tests: the contract's courses -------------------------------------------------

    /// <summary>
    /// Every row of <c>courseChange.cases</c> that Windows can meet: the pages
    /// written, every other file as it was to the byte, the setting, and the
    /// button. One that is stopped says the contract's message, and the same
    /// button pressed again once nothing is in the way changes the course.
    /// </summary>
    [Fact]
    public async Task EveryCourseChangeCase()
    {
        int run = 0, stoppedHere = 0;
        foreach (JsonNode? one in Contract["cases"]!.AsArray())
        {
            string name = one!["name"]!.ToString();
            JsonNode? stoppedBy = one["stoppedBy"];
            if (stoppedBy?["platform"]?.ToString() == "mac") continue;
            string because = stoppedBy?["because"]?.ToString() ?? "";
            // An administrator reads past a deny rule, as over SSH; APageThatCannotBeReadStopsTheChange says so where it is skipped.
            if (because == "cannotBeRead" && !DenyBitesFactAttribute.Bites) continue;
            run++;
            var notUtf8 = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonNode? page in one["notUTF8"]?.AsArray() ?? new JsonArray()) notUtf8.Add(page!.ToString());
            var pages = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach ((string page, JsonNode? text) in one["pages"]!.AsObject())
                pages[page] = (notUtf8.Contains(page) ? Encoding.Latin1 : Encoding.UTF8).GetBytes(text!.ToString());
            var classFolders = new List<string>();
            foreach (JsonNode? folder in one["classFolders"]!.AsArray()) classFolders.Add(folder!.ToString());

            Course course = ACourse("Case " + run, pages, one["setting"]?.ToString(), classFolders.ToArray());
            SortedDictionary<string, string> before = Files();
            CurriculumConnectionForm chosen = FormNamed(one["chosen"]);
            CurriculumConnectionsChoice choice = Choice(course);

            SaveThatStopped? said = null;
            using (InTheWay(stoppedBy)) said = await choice.ChooseAsync(chosen);

            var expected = new SortedDictionary<string, string>(before, StringComparer.Ordinal);
            foreach ((string page, JsonNode? text) in one["written"]!.AsObject())
                expected[page] = Convert.ToBase64String(Encoding.UTF8.GetBytes(text!.ToString()));
            SortedDictionary<string, string> after = Files();
            if (stoppedBy is null)
            {
                expected.Remove("course_config.json");
                after.Remove("course_config.json");
            }
            Assert.True(expected.SequenceEqual(after), name + ": the files are not the contract's");
            Assert.True(one["settingAfter"]?.ToString() == SettingOnDisk, $"{name}: the setting is {SettingOnDisk ?? "absent"}");
            Assert.True(FormNamed(one["buttonAfter"]) == choice.Form, $"{name}: the button is {choice.Form}");
            Assert.True(choice.MayChoose, name + ": still greyed");
            Assert.Empty(ChangesLeft());
            if (stoppedBy is null)
            {
                Assert.True(said is null, name + ": something was said");
                continue;
            }

            stoppedHere++;
            Assert.True(said is not null, name + ": nothing was said");
            Assert.Equal(Contract["message"]!["titles"]![one["chosen"]!.ToString()]!.ToString(), said!.Title);
            if (because == "cannotBeRead") Assert.Equal(PageNotRead(stoppedBy["path"]!.ToString()), said.HowToPutItRight);
            else if (because == "cannotBeOpened") Assert.Equal(FolderNotOpened(stoppedBy["folder"]!.ToString()), said.HowToPutItRight);
            else
            {
                Assert.Equal(Path.GetFileNameWithoutExtension(stoppedBy["path"]!.ToString()), said.Row?.Value.Replace(", by " + Program, ""));
                Assert.Equal(because == "readOnly", said.PageIsReadOnly);
            }
            Assert.Null(await choice.ChooseAsync(chosen));
            Assert.Equal(chosen, choice.Form);
            Assert.Equal(one["chosen"]!.ToString(), SettingOnDisk);
        }
        Assert.True(run >= 12, $"only {run} of the contract's courses were run");
        Assert.Equal(DenyBitesFactAttribute.Bites ? 5 : 4, stoppedHere);
    }

    private static string PageNotRead(string page) =>
        Contract["message"]!["wording"]!["pageCouldNotBeRead"]!.ToString().Replace("{page}", Path.GetFileNameWithoutExtension(page));

    private static string FolderNotOpened(string folder) =>
        Contract["message"]!["wording"]!["folderCouldNotBeOpened"]!.ToString().Replace("{folder}", folder.Split('/')[^1]);

    private sealed class Ending(Action end) : IDisposable
    {
        public void Dispose() => end();
    }

    /// <summary>What a row's <c>stoppedBy</c> describes, made really so until it is let go.</summary>
    private IDisposable? InTheWay(JsonNode? stoppedBy)
    {
        if (stoppedBy is null) return null;
        if (stoppedBy["because"]!.ToString() == "cannotBeOpened") return AFolderHeld(FileOf(stoppedBy["folder"]!.ToString()));
        string page = FileOf(stoppedBy["path"]!.ToString());
        switch (stoppedBy["because"]!.ToString())
        {
            case "readOnly":
                File.SetAttributes(page, FileAttributes.ReadOnly);
                return new Ending(() => File.SetAttributes(page, FileAttributes.Normal));
            case "inUse":
                // Shared for reading it can be read and never replaced; shared for nothing it cannot be read either.
                FileShare share = stoppedBy["at"]?.ToString() == "read" ? FileShare.None : FileShare.ReadWrite;
                return new FileStream(page, FileMode.Open, FileAccess.Read, share);
            case "cannotBeRead":
                return Denied(new FileInfo(page));
            default:
                throw new InvalidOperationException("a cause this test does not know: " + stoppedBy);
        }
    }

    /// <summary>This account may not read the page until it is let go, though no program holds it. Only where a deny rule bites (<see cref="DenyBitesFactAttribute"/>).</summary>
    private static Ending Denied(FileInfo page)
    {
        var deny = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ReadData, AccessControlType.Deny);
        FileSecurity rights = page.GetAccessControl();
        rights.AddAccessRule(deny);
        page.SetAccessControl(rights);
        return new Ending(() =>
        {
            rights.RemoveAccessRule(deny);
            page.SetAccessControl(rights);
        });
    }

    /// <summary>A folder that cannot be opened until it is let go: held, and shared with nobody, which stops an administrator too.</summary>
    private static SafeFileHandle AFolderHeld(string folder)
    {
        const uint listDirectory = 1, openExisting = 3, backupSemantics = 0x02000000;
        SafeFileHandle handle = CreateFileW(folder, listDirectory, 0, IntPtr.Zero, openExisting, backupSemantics, IntPtr.Zero);
        Assert.False(handle.IsInvalid, $"{folder} could not be held: error {Marshal.GetLastPInvokeError()}");
        return handle;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    // ---- Tests: what is said -----------------------------------------------------------

    /// <summary>Every row of <c>message.cases</c> for Windows: the title, then what is under it, in its order.</summary>
    [Fact]
    public void EveryMessageCase()
    {
        AnOrdinaryCourse();
        const string page = "Testing Conductivity";
        string path = $"courses/{Code}/Tasks/{page}.md";
        int run = 0;
        foreach (JsonNode? one in Contract["message"]!["cases"]!.AsArray())
        {
            if (one!["platform"]!.ToString() != "windows") continue;
            run++;
            string because = one["because"]!.ToString();
            if (one["page"] is { } named) Assert.Equal(page, named.ToString());
            Exception error = because switch
            {
                "readOnly" => Refused(new UndoRefusal(UndoRefusalKind.CouldNotWrite, path)),
                "inUse" => Refused(new UndoRefusal(UndoRefusalKind.FileIsInUse, path)),
                "diskIsFull" => Refused(new UndoRefusal(UndoRefusalKind.CouldNotWrite, path) { DiskIsFull = true }),
                "cannotBeRead" => new CurriculumPageNotReadException(FileOf($"Tasks/{page}.md"), "Access is denied."),
                "cannotBeOpened" => new CurriculumFolderNotOpenedException(FileOf(one["folder"]!.ToString()), "Access is denied."),
                _ => throw new InvalidOperationException("a cause this test does not know: " + because),
            };
            File.SetAttributes(FileOf($"Tasks/{page}.md"), because == "readOnly" ? FileAttributes.ReadOnly : FileAttributes.Normal);
            SaveThatStopped said = SaveThatStopped.For(error,
                new SaveThatStopped.Change.CurriculumConnections(FormNamed(one["chosen"])), ClassNoun.Class, Code, _folder,
                new Says(one["program"]?.ToString()))!;

            FactsQuestion shown = said.AsQuestion;
            var under = new List<string>(shown.Message.Split("\n\n"));
            foreach (FactsQuestionRow row in shown.Rows) under.Add(row.Label + "|" + row.Value);
            var expected = new List<string>();
            foreach (JsonNode? line in one["under"]!.AsArray())
                expected.Add(line is JsonArray row ? row[0]! + "|" + row[1]! : line!.ToString());
            Assert.Equal(one["title"]!.ToString(), shown.Title);
            Assert.Equal(expected, under);
            JsonArray buttons = Contract["message"]!["buttons"]!.AsArray();
            Assert.Equal((buttons[0]!.ToString(), buttons[1]!.ToString()), (shown.Cancel, shown.Action));
        }
        Assert.True(run >= 6, $"only {run} of the contract's messages were run");

        static Exception Refused(UndoRefusal refusal) => new UndoStepRefusedException(refusal, "refused");
    }

    /// <summary>A section's own front page that cannot be read is named as everywhere else, never "index".</summary>
    [Fact]
    public void AFrontPageThatCannotBeReadIsCalledTheFrontPage()
    {
        AnOrdinaryCourse();
        SaveThatStopped? said = SaveThatStopped.For(new CurriculumPageNotReadException(FileOf("section1/index.md"), "Access is denied."),
            new SaveThatStopped.Change.CurriculumConnections(CurriculumConnectionForm.Folded), ClassNoun.Class, Code, _folder);
        Assert.Equal(PageNotRead(SaveThatStopped.FrontPage), said?.HowToPutItRight);
    }

    /// <summary>Another change of the course began after the buttons were drawn: Course Settings' own sentence, and no page is read.</summary>
    [Fact]
    public async Task AnotherChangeOfTheCourseSaysCourseSettingsOwnSentence()
    {
        Course course = AnOrdinaryCourse();
        SortedDictionary<string, string> before = Files();
        CurriculumConnectionsChoice choice = Choice(course);
        SaveThatStopped? said;
        using (CourseActivity.BeginCopy(_folder, Code)) said = await choice.ChooseAsync(CurriculumConnectionForm.Folded);

        Assert.NotNull(said);
        Assert.True(said!.IsForAnotherChange);
        FactsQuestion shown = said.AsQuestion;
        Assert.Equal(RefusedForAnotherChange.SaveCourseSettings(Code, listIsBusy: false), shown.Title);
        Assert.Equal(RefusedForAnotherChange.WaitAMoment, shown.Message);
        Assert.Empty(shown.Rows);
        Assert.Equal(before, Files());
        Assert.Equal(CurriculumConnectionForm.Listed, choice.Form);
    }

    /// <summary>What <paramref name="inUse"/> does, with <paramref name="asOneIsPutBack"/> called each time something left part way begins to be put back.</summary>
    private static UndoSeams Watching(EverythingStaysInUse inUse, Action asOneIsPutBack) => new()
    {
        BeforeEachSwap = inUse.Seams.BeforeEachSwap, RenameAnswers = inUse.Seams.RenameAnswers, PutBackFailsAt = inUse.Seams.PutBackFailsAt,
        StopsHere = (point, _) =>
        {
            if (point == "afterRecoveryTidied") asOneIsPutBack();
            return false;
        },
    };

    /// <summary>Folded into a box pressed, with one page that can be neither saved nor put back until <paramref name="inUse"/> lets go.</summary>
    private async Task<ChangeLeftPartWay> StopsPartWay(CurriculumConnectionsChoice choice, EverythingStaysInUse inUse)
    {
        _lists.OutsideUndo.Seams = inUse.Seams;
        return (await Assert.ThrowsAsync<CurriculumConnectionsLeftPartWayException>(() => choice.ChooseAsync(CurriculumConnectionForm.Folded))).Left;
    }

    /// <summary>
    /// The message of a change left part way (<c>courseChange.leftPartWay</c>):
    /// the title of the button chosen, how many pages are done and are not,
    /// the likely cause, and Finish, Put Everything Back and Not Now.
    /// </summary>
    [Fact]
    public async Task AChangeLeftPartWayIsSaidWithItsThreeButtons()
    {
        JsonNode titles = Contract["leftPartWay"]!["titles"]!;
        Assert.Equal(2, titles.AsObject().Count);
        foreach (CurriculumConnectionForm form in new[] { CurriculumConnectionForm.Folded, CurriculumConnectionForm.Listed })
            Assert.Equal(titles[form.Stored()]!.ToString(), ChangeLeftPartWay.TitleOf(new SaveThatStopped.Change.CurriculumConnections(form), ClassNoun.Class, []));

        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse());
        using var inUse = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0);
        ChangeLeftPartWay left = await StopsPartWay(choice, inUse);
        FactsQuestion said = left.AsQuestion;
        Assert.Equal(titles["folded"]!.ToString(), said.Title);
        Assert.Equal(ChangeLeftPartWay.CanPutBackOrFinish, said.Message);
        Assert.Equal(new[] { "Done: 1 page", "Still to do: 1 page", "Likely cause: " + ChangeLeftPartWay.DriveOrAnotherProgram }, left.Rows.Select(row => row.Label + ": " + row.Value));
        Assert.Equal((ChangeLeftPartWay.FinishButton, ChangeLeftPartWay.PutEverythingBackButton, ChangeLeftPartWay.NotNowButton), (said.Action, said.OtherAction, said.Cancel));
        Assert.True(left.IsOfTheWholeCourse);
        Assert.False(left.IsSaidInATable);
        Assert.Null(choice.LeftPartWay);   // the message is up: no line yet
        Assert.Equal(CurriculumConnectionForm.Listed, choice.Form);
    }

    /// <summary>
    /// Ruling 240.1: after Not Now the line stands on the course's page and on
    /// no section's, the choices are not greyed for it, and it goes once Finish
    /// or Put Everything Back has worked, with every page and the setting in
    /// one form.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AfterNotNowTheLineStandsUntilAButtonHasWorked(bool finishing)
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse());
        using var inUse = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0);
        _changes.NotNow(await StopsPartWay(choice, inUse));
        ChangeLeftPartWay line = Assert.IsType<ChangeLeftPartWay>(choice.LeftPartWay);
        Assert.Equal(ChangeLeftPartWay.OnlySomeConnectionsFolded, line.Title);
        Assert.Null(_changes.ChangeOf(_folder, Code, 1));
        Assert.Null(_changes.ChangeOf(_folder, "TST2O", null));
        Assert.True(choice.MayChoose);
        Assert.Null(choice.WhyGreyed);

        ChangeLeftPartWay? shown = null;
        _changes.ShowTheSectionAsItIsNow = change => { shown = change; return Task.CompletedTask; };
        inUse.LetGo();
        Assert.Null(finishing ? await _changes.Finish(line) : await _changes.PutEverythingBack(line));
        Assert.Null(choice.LeftPartWay);
        AssertPagesAre(finishing ? Folded : Listed);
        Assert.Equal(finishing ? "folded" : null, SettingOnDisk);
        Assert.True(shown is { IsOfTheWholeCourse: true }, "the windows are not told to read the settings again");
        Assert.Empty(ChangesLeft());
    }

    /// <summary>The other button pressed again while the line stands: the same message while the pages cannot be put back; once they can, the whole change is made and the line goes.</summary>
    [Fact]
    public async Task PressedAgainWhileTheLineStands()
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse());
        using var inUse = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0);
        ChangeLeftPartWay left = await StopsPartWay(choice, inUse);
        _changes.NotNow(left);

        ChangeLeftPartWay again = await StopsPartWay(choice, inUse);
        Assert.Equal((left.Id, left.Title), (again.Id, again.Title));
        Assert.NotNull(choice.LeftPartWay);

        inUse.LetGo();
        Assert.Null(await choice.ChooseAsync(CurriculumConnectionForm.Folded));
        Assert.Null(choice.LeftPartWay);
        AssertPagesAre(Folded);
        Assert.Equal("folded", SettingOnDisk);
        Assert.Empty(ChangesLeft());
    }

    /// <summary>Pressed again, the pages put back on the way, and then an ordinary stop: nothing is changed, so the line goes too.</summary>
    [Fact]
    public async Task AnOrdinaryStopAfterTheChangeWasPutBackTakesTheLineAway()
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse());
        using var inUse = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0);
        _changes.NotNow(await StopsPartWay(choice, inUse));
        Assert.NotNull(choice.LeftPartWay);
        inUse.LetGo();

        string held = FileOf("Tasks/Held.md");
        File.WriteAllText(held, Listed);
        using (new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.NotNull(await choice.ChooseAsync(CurriculumConnectionForm.Folded));
        AssertPagesAre(Listed);
        Assert.Null(SettingOnDisk);
        Assert.Null(choice.LeftPartWay);
        Assert.Empty(ChangesLeft());
    }

    /// <summary>
    /// The second press puts the first change back and stops part way itself:
    /// the two are not taken for one another, only the second is left, and
    /// Finish finishes it.
    /// </summary>
    [Fact]
    public async Task ASecondChangeLeftPartWayIsTheOneFinished()
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse());
        using var first = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0);
        ChangeLeftPartWay before = await StopsPartWay(choice, first);
        _changes.NotNow(before);
        first.LetGo();
        using var second = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0);
        ChangeLeftPartWay left = await StopsPartWay(choice, second);
        Assert.NotEqual(before.Id, left.Id);
        Assert.Null(choice.LeftPartWay);   // the message is up, and the first change is settled
        second.LetGo();
        Assert.Null(await _changes.Finish(left));
        AssertPagesAre(Folded);
        Assert.Equal("folded", SettingOnDisk);
        Assert.Null(choice.LeftPartWay);
    }

    /// <summary>
    /// A page that could not be put back either: the course is half changed,
    /// so nothing says "Nothing was changed.", at this press and at the next. A
    /// press during which the page is let go puts the course back first, then
    /// changes all of it.
    /// </summary>
    [Fact]
    public async Task AChangeThatCannotBePutBackIsSaidUntilThePageIsLetGo()
    {
        Course course = AnOrdinaryCourse();
        CurriculumConnectionsChoice choice = Choice(course);
        using var inUse = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0);
        _lists.OutsideUndo.Seams = inUse.Seams;
        for (int press = 1; press <= 2; press++)
        {
            if (press == 1) _changes.NotNow((await Assert.ThrowsAsync<CurriculumConnectionsLeftPartWayException>(() => choice.ChooseAsync(CurriculumConnectionForm.Folded))).Left);
            else await Assert.ThrowsAsync<CurriculumConnectionsLeftPartWayException>(() => choice.ChooseAsync(CurriculumConnectionForm.Folded));
            Assert.Equal(CurriculumConnectionForm.Listed, choice.Form);
            Assert.Equal(Folded, File.ReadAllText(FileOf("Concepts/Loops.md")));
            Assert.Null(SettingOnDisk);
            Assert.Single(ChangesLeft());
        }

        // Asked again by itself: held at this press's first try, let go at its second.
        int tries = 0;
        _lists.OutsideUndo.Seams = Watching(inUse, () => { if (++tries == 2) inUse.LetGo(); });
        CurriculumConnectionsChoice patient = Choice(course, patience: new SavePatience(TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(10)));
        Assert.Null(await patient.ChooseAsync(CurriculumConnectionForm.Folded));
        Assert.Equal(2, tries);
        AssertPagesAre(Folded);
        Assert.Equal("folded", SettingOnDisk);
        Assert.Empty(ChangesLeft());
    }

    /// <summary>What a try left part way is put back only while the course is held, so no preview or deploy begins on a course being put back.</summary>
    [Fact]
    public async Task WhatATryLeftPartWayIsPutBackWithTheCourseHeld()
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse());
        using var inUse = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0);
        var wasHeld = new List<bool>();
        _lists.OutsideUndo.Seams = Watching(inUse, () =>
        {
            wasHeld.Add(CourseActivity.CourseIsChangingOutsideUndo(_folder, Code));
            // The first is the stopped try's own; the second is the next try's.
            if (wasHeld.Count == 2) inUse.LetGo();
        });
        Assert.Null(await choice.ChooseAsync(CurriculumConnectionForm.Folded));
        Assert.Equal(new[] { true, true }, wasHeld);
        AssertPagesAre(Folded);
        Assert.Equal("folded", SettingOnDisk);
        Assert.Empty(ChangesLeft());
    }

    // ---- Tests: on the disk --------------------------------------------------------------

    /// <summary>A page with a byte-order mark and one with Windows line ends keep them on the disk, folded and listed in full again to the byte.</summary>
    [Fact]
    public async Task AByteOrderMarkAndWindowsLineEndsAreKeptOnTheDisk()
    {
        static byte[] Marked(string text) => [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(text)];
        static byte[] Windows(string text) => Encoding.UTF8.GetBytes(text.Replace("\n", "\r\n"));
        Course course = ACourse("Folder", new Dictionary<string, byte[]>
        {
            ["Concepts/Loops.md"] = Marked(Listed), ["Tasks/Testing Conductivity.md"] = Windows(Listed),
        }, null, "All Classes");
        CurriculumConnectionsChoice choice = Choice(course);

        Assert.Null(await choice.ChooseAsync(CurriculumConnectionForm.Folded));
        Assert.Equal(Marked(Folded), File.ReadAllBytes(FileOf("Concepts/Loops.md")));
        Assert.Equal(Windows(Folded), File.ReadAllBytes(FileOf("Tasks/Testing Conductivity.md")));

        Assert.Null(await choice.ChooseAsync(CurriculumConnectionForm.Listed));
        Assert.Equal(Marked(Listed), File.ReadAllBytes(FileOf("Concepts/Loops.md")));
        Assert.Equal(Windows(Listed), File.ReadAllBytes(FileOf("Tasks/Testing Conductivity.md")));
    }

    /// <summary>The pages and the setting are one change: Plantoir killed once every page is written and before the setting is, the next launch puts every page back.</summary>
    [Fact]
    public async Task KilledBetweenTheLastPageAndTheSettingTheNextLaunchPutsEveryPageBack()
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse());
        SortedDictionary<string, string> before = Files();
        _lists.OutsideUndo.ActingProcess = new JsonObject
        {
            ["host"] = Environment.MachineName, ["pid"] = UndoScribe.AProcessThatIsGone, ["name"] = "Plantoir", ["started"] = "2026-12-17T00:00:00.0000000Z",
        };
        _lists.OutsideUndo.Seams = new UndoSeams { StopsHere = (point, index) => point == "beforeSwap" && index == 2 };
        await Assert.ThrowsAsync<UndoStepStoppedByATestException>(() => choice.ChooseAsync(CurriculumConnectionForm.Folded));
        AssertPagesAre(Folded);
        Assert.Null(SettingOnDisk);
        Assert.Single(ChangesLeft());

        new UndoLists(Path.Combine(_root, "state", "undo"), _ => { }).RecoverEveryListAtLaunch();
        Assert.Equal(before, Files());
        Assert.Empty(ChangesLeft());
    }

    /// <summary>
    /// A page that cannot be read though no program holds it: nothing is
    /// changed, and the page is named (ruling 234.6).
    /// </summary>
    [DenyBitesFact]
    public async Task APageThatCannotBeReadStopsTheChange()
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse());
        SortedDictionary<string, string> before = Files();
        var page = new FileInfo(FileOf("Tasks/Testing Conductivity.md"));
        using (Denied(page))
        {
            Assert.Equal(PageNotRead("Testing Conductivity.md"), (await choice.ChooseAsync(CurriculumConnectionForm.Folded))?.HowToPutItRight);
        }
        Assert.Equal(before, Files());
        Assert.Equal(CurriculumConnectionForm.Listed, choice.Form);
    }

    /// <summary>
    /// A page that cannot be read just now, as a synced one that has not come
    /// yet, is asked for again: once it can be, the same press changes the
    /// whole course and nothing is said.
    /// </summary>
    [DenyBitesFact]
    public async Task APageThatCanBeReadAMomentLaterStopsNothing()
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse(), patience: new SavePatience(TimeSpan.FromMinutes(1), TimeSpan.FromMilliseconds(10)));
        Task<SaveThatStopped?> press;
        using (Denied(new FileInfo(FileOf("Tasks/Testing Conductivity.md"))))
        {
            press = choice.ChooseAsync(CurriculumConnectionForm.Folded);
            // One reading of the page gives up in under a second.
            Assert.NotSame(press, await Task.WhenAny(press, Task.Delay(TimeSpan.FromSeconds(3))));
        }
        Assert.Null(await press);
        AssertPagesAre(Folded);
        Assert.Equal("folded", SettingOnDisk);
        Assert.Empty(ChangesLeft());
    }

    /// <summary>The same of a folder.</summary>
    [Fact]
    public async Task AFolderThatCanBeOpenedAMomentLaterStopsNothing()
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse(), patience: new SavePatience(TimeSpan.FromMinutes(1), TimeSpan.FromMilliseconds(10)));
        Task<SaveThatStopped?> press;
        using (AFolderHeld(FileOf("Tasks")))
        {
            press = choice.ChooseAsync(CurriculumConnectionForm.Folded);
            Assert.NotSame(press, await Task.WhenAny(press, Task.Delay(TimeSpan.FromSeconds(1))));
        }
        Assert.Null(await press);
        AssertPagesAre(Folded);
        Assert.Equal("folded", SettingOnDisk);
    }

    /// <summary>A folder this account may not open, by its permissions: nothing is changed, and the folder is named (ruling 238).</summary>
    [DenyBitesFact]
    public async Task AFolderThatMayNotBeOpenedStopsTheChange()
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse());
        SortedDictionary<string, string> before = Files();
        var folder = new DirectoryInfo(FileOf("Tasks"));
        var deny = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        DirectorySecurity rights = folder.GetAccessControl();
        rights.AddAccessRule(deny);
        folder.SetAccessControl(rights);
        try
        {
            Assert.Equal(FolderNotOpened("Tasks"), (await choice.ChooseAsync(CurriculumConnectionForm.Folded))?.HowToPutItRight);
        }
        finally
        {
            rights.RemoveAccessRule(deny);
            folder.SetAccessControl(rights);
        }
        Assert.Equal(before, Files());
        Assert.Equal(CurriculumConnectionForm.Listed, choice.Form);
        Assert.Empty(ChangesLeft());
    }

    /// <summary>A folder whose pages are never read stops nothing, though it cannot be opened.</summary>
    [Theory]
    [InlineData(".obsidian")]
    [InlineData("_backups")]
    [InlineData("node_modules")]
    public async Task AFolderThatIsNeverReadStopsNothing(string name)
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse());
        Directory.CreateDirectory(FileOf(name));
        using (AFolderHeld(FileOf(name))) Assert.Null(await choice.ChooseAsync(CurriculumConnectionForm.Folded));
        AssertPagesAre(Folded);
        Assert.Equal("folded", SettingOnDisk);
    }

    /// <summary>Every other walk of a course's pages passes over a folder that cannot be opened, and finds the rest.</summary>
    [Fact]
    public void AnyOtherWalkPassesOverAFolderThatCannotBeOpened()
    {
        AnOrdinaryCourse();
        using (AFolderHeld(FileOf("Tasks")))
        {
            Assert.Equal(new[] { FileOf("Concepts/Loops.md") }, PagePaths.MarkdownPages(CourseFolder));
            Assert.Equal(new[] { FileOf("Concepts/Loops.md") }, PagePaths.MarkdownPages(CourseFolder, descendsIntoLinks: false));
        }
    }

    // ---- Tests: the choice -------------------------------------------------------------

    /// <summary>
    /// While the course is being changed the pressed button is on and both are
    /// greyed, from the press itself, and the page's own unwritten settings
    /// are waited for before the course is claimed.
    /// </summary>
    [Fact]
    public async Task FromThePressToTheEndTheButtonsAreGreyedWithThePressedOneOn()
    {
        Course course = AnOrdinaryCourse();
        var written = new TaskCompletionSource();
        bool wasWaitedFor = false;
        CurriculumConnectionsChoice choice = Choice(course, () =>
        {
            wasWaitedFor = true;
            return written.Task;
        });
        var seen = new List<(CurriculumConnectionForm Form, bool MayChoose)>();
        choice.Changed += () => seen.Add((choice.Form, choice.MayChoose));

        Task<SaveThatStopped?> pressed = choice.ChooseAsync(CurriculumConnectionForm.Folded);
        Assert.Equal((CurriculumConnectionForm.Folded, false), (choice.Form, choice.MayChoose));
        Assert.True(wasWaitedFor);
        Assert.False(CourseActivity.CourseIsChangingOutsideUndo(_folder, Code), "the course is claimed while a setting is still being written");
        Assert.Null(await choice.ChooseAsync(CurriculumConnectionForm.Listed));
        AssertPagesAre(Listed);
        written.SetResult();
        Assert.Null(await pressed);

        Assert.Equal(new[] { (CurriculumConnectionForm.Folded, false), (CurriculumConnectionForm.Folded, true) }, seen);
        AssertPagesAre(Folded);
        // The window's own copy has it, and nothing is left for it to save.
        Assert.Equal(CurriculumConnectionForm.Folded, course.Configuration.CurriculumConnections);
        Assert.True(JToken.DeepEquals(course.Configuration.Values, course.Configuration.LastReadOrWritten()));
    }

    /// <summary>Greyed while a preview or a deploy of the course is up, or another change of it is being made, here or in another program; never for another course.</summary>
    [Fact]
    public void TheButtonsAreGreyedWhileTheCourseIsBusy()
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse());
        Assert.True(choice.MayChoose);
        using (CourseActivity.BeginPublish(_folder, Code, 1)) Assert.False(choice.MayChoose, "a deploy");
        using (CourseActivity.BeginPreviewBuild(_folder, Code, 1)) Assert.False(choice.MayChoose, "a preview being built");
        using (CourseActivity.BeginUnitWordRename(_folder, Code)) Assert.False(choice.MayChoose, "the word for a unit");
        using (CourseActivity.BeginChangeOutsideUndo(_folder, Code)) Assert.False(choice.MayChoose, "another window's own press");
        using (CourseActivity.BeginPublish(_folder, "TST2O", 1)) Assert.True(choice.MayChoose, "another course's deploy");

        using (AnotherPrograms(WorkLease.Previewing)) Assert.False(choice.MayChoose, "another program's preview");
        Assert.True(choice.MayChoose);
    }

    /// <summary>What another program on this computer does in the course, by its lease, until it is let go.</summary>
    private Ending AnotherPrograms(string kind)
    {
        Process owner = StrangerProcess.Start();
        _children.Add(owner);
        string activity = Path.Combine(_folder, "courses", ".internal", "activity");
        Directory.CreateDirectory(activity);
        string lease = Path.Combine(activity, $"{Code}.{kind}.{owner.Id}.lease");
        File.WriteAllText(lease, $"{owner.Id}\n{owner.ProcessName}\n2026-12-17T00:00:00.0000000Z\n");
        return new Ending(() => File.Delete(lease));
    }

    // ---- Tests: the line under the buttons (ruling 238.5) ----------------------------------

    /// <summary>What a row's <c>inTheWay</c> names, really under way until it is let go.</summary>
    private IDisposable UnderWay(string what)
    {
        switch (what)
        {
            case "preview":
                PreviewLeases.Lease lease = PreviewLeases.Take(_folder, Code, 1);
                return new Ending(() => PreviewLeases.Release(lease));
            case "deploy": return CourseActivity.BeginPublish(_folder, Code, 1);
            case "copy": return CourseActivity.BeginCopy(_folder, Code);
            case "renameUnitWord": return CourseActivity.BeginUnitWordRename(_folder, Code);
            case "renameFolder": return CourseActivity.BeginFolderRename(_folder, Code)!;
            case "renameCourse": return CourseActivity.BeginCourseRename(_folder, Code, "TST3O")!;
            case "restoreCourse": return CourseActivity.BeginRestore(_folder, Code);
            case "anotherProgram": return AnotherPrograms(WorkLease.Building);
            case "undo":
                var step = new UndoStepLease(_folder, Code, null);
                CourseActivity.BeginUndoMove(step);
                return new Ending(() => CourseActivity.EndUndoMove(step));
            default: throw new InvalidOperationException("something in the way this test does not know: " + what);
        }
    }

    /// <summary>
    /// Every row of <c>courseSettings.whyGreyed.cases</c> for Windows: the one
    /// line, or none, and the buttons greyed by all of them but nothing at all.
    /// </summary>
    [Fact]
    public async Task EveryLineUnderTheGreyedButtons()
    {
        Course course = AnOrdinaryCourse();
        int run = 0;
        foreach (JsonNode? one in ContractLoader.LoadJson("shared-rules.json")["curriculumRules"]!["connectionForms"]!["courseSettings"]!["whyGreyed"]!["cases"]!.AsArray())
        {
            string name = one!["name"]!.ToString();
            if (one["platform"]?.ToString() == "mac") continue;
            run++;
            var written = new TaskCompletionSource();
            CurriculumConnectionsChoice choice = Choice(course, () => written.Task);
            var inTheWay = new List<IDisposable>();
            Task<SaveThatStopped?>? press = null;
            try
            {
                foreach (JsonNode? what in one["inTheWay"]!.AsArray())
                {
                    if (what!.ToString() == "thisChange") press = choice.ChooseAsync(CurriculumConnectionForm.Folded);
                    else if (what.ToString() == "keptForReference") choice = Choice(KeptForReference(course));
                    else inTheWay.Add(UnderWay(what.ToString()));
                }
                Assert.True(one["line"]?.ToString() == choice.WhyGreyed, $"{name}: the line is {choice.WhyGreyed ?? "absent"}");
                Assert.True(choice.MayChoose == (one["inTheWay"]!.AsArray().Count == 0), $"{name}: the buttons are {(choice.MayChoose ? "" : "not ")}enabled");
            }
            finally
            {
                foreach (IDisposable thing in inTheWay) thing.Dispose();
                written.SetResult();
                if (press is not null) await press;
            }
        }
        Assert.True(run >= 16, $"only {run} of the contract's lines were run");
    }

    /// <summary>Greyed by its own press, and by nothing else: only then does the keyboard come back to it (#1215).</summary>
    [Fact]
    public async Task OnlyItsOwnPressIsAChangeBeingMade()
    {
        var written = new TaskCompletionSource();
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse(), () => written.Task);
        using (UnderWay("preview")) Assert.False(choice.MayChoose || choice.IsBeingChanged);
        Task<SaveThatStopped?> press = choice.ChooseAsync(CurriculumConnectionForm.Folded);
        try { Assert.True(choice.IsBeingChanged && !choice.MayChoose); }
        finally { written.SetResult(); }
        Assert.Null(await press);
        Assert.True(choice.MayChoose && !choice.IsBeingChanged);
    }

    /// <summary>The same course, read again after it was kept for reference.</summary>
    private Course KeptForReference(Course course)
    {
        JObject settings = JObject.Parse(File.ReadAllText(SettingsFile));
        settings["kept_for_reference"] = true;
        string copy = Path.Combine(_root, "kept.json");
        File.WriteAllText(copy, settings.ToString());
        return new Course(Code, course.DirectoryPath, CourseConfiguration.Load(copy));
    }

    /// <summary>A preview, a deploy or a copy counts whichever program makes it; any other work of another program has the line of its own (ruling 240.2); an assistant's open session greys nothing.</summary>
    [Fact]
    public void AnotherProgramsWorkIsSaidAsThisOnes()
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse());
        foreach ((string kind, string? line, bool mayChoose) in new (string, string?, bool)[]
        {
            (WorkLease.Copying, CourseActivity.AvailableOnceTheCopyIsSaved, false),
            (WorkLease.Previewing, CourseActivity.AvailableOncePreviewCompleted, false),
            (WorkLease.Publishing, CourseActivity.AvailableOnceDeployCompleted, false),
            (WorkLease.Building, CourseActivity.AvailableOnceAnotherProgramHasFinished, false),
            (WorkLease.Assisting, null, true),
        })
        {
            using (AnotherPrograms(kind))
            {
                Assert.True(line == choice.WhyGreyed, $"{kind}: the line is {choice.WhyGreyed ?? "absent"}");
                Assert.True(mayChoose == choice.MayChoose, $"{kind}: the buttons are {(choice.MayChoose ? "" : "not ")}enabled");
            }
        }
        Assert.True(choice.MayChoose);
        // A preview being built here is a preview.
        using (CourseActivity.BeginPreviewBuild(_folder, Code, 1)) Assert.Equal(CourseActivity.AvailableOncePreviewCompleted, choice.WhyGreyed);
    }

    // ---- Tests: Undo -------------------------------------------------------------------

    /// <summary>Makes a step on the working folder's own Undo list, as an action a teacher can undo.</summary>
    private void MakeAStep(string action, string page, string text)
    {
        UndoForThisProcess list = _lists.ForWorkingFolder(_folder);
        var step = new UndoActionStep(new UndoStepMaker("sheet", action), _folder, Code, section: null, holds: "course",
                                      undo: list, door: new UndoDoor(list.Journal, list.Maintainers), lists: _lists);
        step.Write(FileOf(page), text);
        step.Make();
    }

    private Dictionary<string, string> BytesOfTheFoldersList()
    {
        string list = _lists.ForWorkingFolder(_folder).Folder;
        return Directory.EnumerateFiles(list, "*", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(list, path), path => Convert.ToBase64String(File.ReadAllBytes(path)));
    }

    /// <summary>Rulings 88 and 93: the change adds nothing to the folder's Undo list and drops no Redo, made or refused.</summary>
    [Fact]
    public async Task TheUndoListAndRedoAreUntouched()
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse());
        MakeAStep("publishPages", "Concepts/Other.md", "One.\n");
        MakeAStep("publishPages", "Concepts/Other.md", "Two.\n");
        UndoDoor door = _lists.ForWorkingFolder(_folder).Door(new UndoMemoryPlaces());
        Assert.Equal(UndoOutcomeKind.Undone, door.Undo().Kind);
        Dictionary<string, string> before = BytesOfTheFoldersList();
        Assert.NotEmpty(before);

        Assert.Null(await choice.ChooseAsync(CurriculumConnectionForm.Folded));
        Assert.Equal(before, BytesOfTheFoldersList());
        using (InTheWay(JsonNode.Parse("""{"path": "Concepts/Loops.md", "because": "readOnly"}""")))
            Assert.NotNull(await choice.ChooseAsync(CurriculumConnectionForm.Listed));
        Assert.Equal(before, BytesOfTheFoldersList());

        Assert.Equal(UndoOutcomeKind.Redone, door.Redo().Kind);
        Assert.Equal("Two.\n", File.ReadAllText(FileOf("Concepts/Other.md")));
    }

    /// <summary>
    /// <c>courseChange.undo</c>: Add Curriculum Connections is greyed, still
    /// named, once its page is folded, and can be undone again after Listed in
    /// full, which gives the page back byte for byte. The built rule of the
    /// menu, by the page's content; nothing here is told of the change.
    /// </summary>
    [Fact]
    public async Task AddCurriculumConnectionsIsGreyedAfterFoldingAndOfferedAgainAfterListedInFull()
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse());
        const string page = "Concepts/Variables.md";
        File.WriteAllText(FileOf(page), "Words.\n");
        MakeAStep("addCurriculumMentions", page, "Words.\n\n%%curriculum-start%%\n## Curriculum connection\n\n![[A1.1]]\n%%curriculum-end%%\n");
        (bool, string?) Undo()
        {
            UndoMenuJudged judged = _lists.ForWorkingFolder(_folder).Door(new UndoMemoryPlaces()).JudgeForTheMenu(backward: true);
            return (judged.IsEnabled, judged.Name);
        }
        Assert.Equal((true, "Add Curriculum Connections"), Undo());

        Assert.Null(await choice.ChooseAsync(CurriculumConnectionForm.Folded));
        Assert.Equal((false, "Add Curriculum Connections"), Undo());

        Assert.Null(await choice.ChooseAsync(CurriculumConnectionForm.Listed));
        Assert.Equal((true, "Add Curriculum Connections"), Undo());
    }

    // ---- Tests: the support log --------------------------------------------------------

    /// <summary>A change made, and one that stopped, each leave a line naming the course and the form (CLAUDE.md rule 5).</summary>
    [Fact]
    public async Task TheActivityRecordSaysWhatChangedAndWhatStopped()
    {
        CurriculumConnectionsChoice choice = Choice(AnOrdinaryCourse());
        Assert.Null(await choice.ChooseAsync(CurriculumConnectionForm.Folded));
        Assert.Contains($"saved the settings for {Code}; changed: curriculum_connections to folded, with 2 pages rewritten", File.ReadAllText(_trail));

        using (InTheWay(JsonNode.Parse("""{"path": "Concepts/Loops.md", "because": "readOnly"}""")))
            Assert.NotNull(await choice.ChooseAsync(CurriculumConnectionForm.Listed));
        Assert.Contains($"could not save the settings for {Code} (curriculum_connections to listed) — ", File.ReadAllText(_trail));
    }
}

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1070, piece K (ruling 231; the mac's <c>ChangeOutsideUndoTests</c>): a
/// change of a whole course made outside Undo is whole or absent, also when
/// Plantoir is killed at any moment of it; it is on no Undo list and never
/// touches the folder's own; and no other change of the course runs beside it.
///
/// <para>Proven with a made-up change of three pages and a setting. A death is
/// a kill point, which stops the work with nothing tidied, on a list that
/// names a process that is gone, so every settling runs the app's own question
/// about whether that process is alive. A launch is a new <see cref="UndoLists"/>
/// over the same folder, with none of the killed one's memory.</para>
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ChangeOutsideUndoTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string One = "TST1O";
    private const string Two = "TST2O";
    private const string Settings = "course_config.json";
    private static readonly string[] Pages = ["Concepts/Loops.md", "Tasks/Testing.md", "section1/All Classes/index.md"];

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-outside-undo-");
    private readonly ConcurrentQueue<UndoTrailLine> _trail = new();
    private readonly List<Process> _children = [];
    private readonly UndoLists _lists;
    private string _folder;

    /// <summary>The computer's clock, moved on.</summary>
    private sealed class ClockMovedOn(TimeSpan by) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + by;
    }

    // ---- Initializer -----------------------------------------------------------------

    public ChangeOutsideUndoTests()
    {
        CourseActivity.Reset();
        AssistActivity.Reset();
        _folder = AWorkingFolder("Folder");
        _lists = Lists();
        _lists.IdentityMadeFor(_folder);
    }

    public void Dispose()
    {
        CourseActivity.Reset();
        AssistActivity.Reset();
        foreach (Process child in _children)
        {
            try { child.Kill(); child.WaitForExit(5000); } catch { }
            child.Dispose();
        }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions: the course ---------------------------------------------------------

    private UndoLists Lists(TimeProvider? clock = null) => new(Path.Combine(_root, "state", "undo"), _trail.Enqueue, clock);

    private string AWorkingFolder(string name)
    {
        string folder = Path.Combine(_root, name);
        foreach (string course in new[] { One, Two }) BuildCourse(folder, course);
        File.WriteAllText(Path.Combine(folder, Workspace.MarkerLauncher), "");
        return folder;
    }

    private static string CourseFolder(string folder, string course) => Path.Combine(folder, "courses", course);

    private static string FileOf(string folder, string course, string name) =>
        Path.Combine(CourseFolder(folder, course), name.Replace('/', Path.DirectorySeparatorChar));

    private static void BuildCourse(string folder, string course)
    {
        foreach (string page in Pages)
        {
            string path = FileOf(folder, course, page);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, $"{course} {page}, as it was.\n");
        }
        var configuration = new JObject
        {
            ["course_code"] = course, ["course_name"] = "A course", ["section_numbers"] = new JArray(1),
            ["shared_folders"] = new JArray("Concepts", "Tasks"), ["per_section_folders"] = new JArray("All Classes"),
            ["form"] = "one",
        };
        File.WriteAllText(FileOf(folder, course, Settings), configuration.ToString());
    }

    private Course TheCourse(string course) =>
        new(course, CourseFolder(_folder, course), CourseConfiguration.Load(FileOf(_folder, course, Settings)));

    /// <summary>Every file of the change, as the disk holds it.</summary>
    private SortedDictionary<string, string> Files(string course, string? folder = null)
    {
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string name in Pages.Append(Settings)) found[name] = File.ReadAllText(FileOf(folder ?? _folder, course, name));
        return found;
    }

    private bool IsWhole(string course) =>
        Files(course).All(file => file.Key == Settings ? (string?)JObject.Parse(file.Value)["form"] == "two" : file.Value.Contains("as it is now."));

    /// <summary>The hidden files a change stages or keeps beside its pages.</summary>
    private IEnumerable<string> HiddenFiles(string course) =>
        Directory.EnumerateFiles(CourseFolder(_folder, course), "*", SearchOption.AllDirectories)
            .Where(path => Path.GetFileName(path).Contains(".plantoir-undo-", StringComparison.Ordinal));

    // ---- Functions: the change ---------------------------------------------------------

    /// <summary>The made-up change: three pages and a setting.</summary>
    private static bool Plan(string folder, string course, UndoActionStep step)
    {
        foreach (string page in Pages)
        {
            string path = FileOf(folder, course, page);
            step.WriteBytes(path, System.Text.Encoding.UTF8.GetBytes($"{course} {page}, as it is now.\n"), plannedFrom: File.ReadAllBytes(path));
        }
        string settings = FileOf(folder, course, Settings);
        CourseConfiguration.Load(settings).PlanRecordOnDisk(values =>
        {
            var changed = (JObject)values.DeepClone();
            changed["form"] = "two";
            return changed;
        }, settings, step);
        return true;
    }

    private void Change(string course, Action? meanwhile = null, UndoLists? lists = null, string? folder = null) =>
        ChangeOutsideUndo.Make(course, folder ?? _folder, "changeTheForm", step =>
        {
            Plan(folder ?? _folder, course, step);
            meanwhile?.Invoke();
            return true;
        }, lists ?? _lists);

    private static JsonObject AProcess(long pid, string name, string started) =>
        new() { ["host"] = Environment.MachineName, ["pid"] = pid, ["name"] = name, ["started"] = started };

    private static JsonObject AProcessThatIsGone() => AProcess(UndoScribe.AProcessThatIsGone, "Plantoir", "2026-12-17T00:00:00.0000000Z");

    private Process AnotherProgram()
    {
        Process child = StrangerProcess.Start();
        _children.Add(child);
        return child;
    }

    private JsonObject ALiveProcess()
    {
        Process child = AnotherProgram();
        return AProcess(child.Id, child.ProcessName, WorkLease.StartMoment(child.StartTime));
    }

    /// <summary>The change killed at a point, by a process that is then gone, or by <paramref name="process"/>.</summary>
    private void Kill(string course, string point, int index = -1, JsonObject? process = null, string? folder = null)
    {
        const string onceMade = "beforeAnOutsideUndoListGoes";
        _lists.OutsideUndo.ActingProcess = process ?? AProcessThatIsGone();
        _lists.OutsideUndo.Seams = new UndoSeams { StopsHere = (reached, at) => reached == point && (index < 0 || at == index) };
        try
        {
            Change(course, folder: folder);
            Assert.True(point == onceMade, $"{point} {index}: the kill was never reached");
        }
        catch (UndoStepStoppedByATestException) { Assert.NotEqual(onceMade, point); }
        finally
        {
            _lists.OutsideUndo.ActingProcess = null;
            _lists.OutsideUndo.Seams = null;
        }
    }

    private string FolderId => _lists.ExistingIdentityOf(_folder)!;

    private string PlaceOfTheChanges => Path.Combine(_root, "state", "undo", "outside-undo", FolderId);

    /// <summary>The changes' folders of this working folder on the disk now.</summary>
    private List<string> ChangesLeft() =>
        Directory.Exists(PlaceOfTheChanges) ? Directory.EnumerateDirectories(PlaceOfTheChanges).ToList() : [];

    /// <summary>The whole of what a launch does with this computer's lists.</summary>
    private void Launch(TimeProvider? clock = null) => Lists(clock).RecoverEveryListAtLaunch();

    // ---- Tests: made -------------------------------------------------------------------

    [Fact]
    public void AChangeIsMadeWholeAndLeavesNoList()
    {
        Change(One);
        Assert.True(IsWhole(One));
        Assert.Empty(ChangesLeft());
        Assert.Empty(HiddenFiles(One));
        Assert.Empty(_trail);
    }

    /// <summary>A GUID in lower case under the folder's id, beside <c>folders\</c> and not in it, holding one step a sheet made that holds its course.</summary>
    [Fact]
    public void TheListIsWhereTheContractSays()
    {
        Kill(One, "afterBegin");
        string change = Assert.Single(ChangesLeft());
        string id = Path.GetFileName(change);
        Assert.True(Guid.TryParseExact(id, "D", out _), id);
        Assert.Equal(id.ToLowerInvariant(), id);
        Assert.Equal(FolderId.ToLowerInvariant(), Path.GetFileName(Path.GetDirectoryName(change)));
        Assert.DoesNotContain(_lists.EveryList(), list => list.Folder.Contains("outside-undo", StringComparison.Ordinal));

        JsonNode begin = JsonNode.Parse(File.ReadLines(Path.Combine(change, "journal-000001.jsonl")).First())!;
        Assert.Equal(1, (long)begin["seq"]!);
        UndoStep step = Assert.Single(_lists.OutsideUndo.ListsFor(FolderId)).Journal.Read().Folded.Steps[1].Step;
        Assert.Equal("sheet", step.MadeBy);
        Assert.Equal("course", step.Holds);
        Assert.Equal(One, step.Course);

        const string place = "undo/outside-undo/<folder id>/<change id>/";
        Assert.Contains(place, UndoContract.Journal.GetProperty("directory").GetString());
        Assert.Contains(place, UndoContract.Journal.GetProperty("files").GetProperty(".lock").GetString());
    }

    // ---- Tests: killed, then launched ----------------------------------------------------

    public static TheoryData<string, int, bool> EveryKillPoint => new()
    {
        { "afterBegin", -1, false }, { "beforeSwap", 0, false }, { "beforeSwap", 1, false }, { "beforeSwap", 2, false }, { "beforeSwap", 3, false },
        { "afterTheLastSwap", -1, true }, { "beforeApplied", -1, true }, { "beforeAnOutsideUndoListGoes", -1, true },
    };

    [Theory]
    [MemberData(nameof(EveryKillPoint))]
    public void KilledAtAnyPointThenLaunchedItIsWholeOrAbsent(string point, int index, bool endsWhole)
    {
        SortedDictionary<string, string> before = Files(One);
        Kill(One, point, index);
        Assert.Single(ChangesLeft());

        Launch();

        if (endsWhole) Assert.True(IsWhole(One));
        else Assert.Equal(before, Files(One));
        Assert.Empty(ChangesLeft());
        Assert.Empty(HiddenFiles(One));
    }

    /// <summary>A Plantoir killed while it settles what an earlier one left: the next launch settles it all the same.</summary>
    [Theory]
    [InlineData("afterRecoveryTidied", -1)]
    [InlineData("recoveryBeforeSwap", 0)]
    [InlineData("recoveryBeforeSwap", 1)]
    [InlineData("recoveryBeforeWriting", -1)]
    public void KilledWhileSettlingTheNextLaunchSettlesIt(string point, int index)
    {
        SortedDictionary<string, string> before = Files(One);
        Kill(One, "beforeSwap", 2);
        bool wasReached = false;
        UndoLists killed = Lists();
        killed.OutsideUndo.Seams = new UndoSeams
        {
            StopsHere = (reached, at) =>
            {
                if (reached != point || (index >= 0 && at != index)) return false;
                wasReached = true;
                return true;
            },
        };
        killed.RecoverEveryListAtLaunch();
        Assert.True(wasReached, point + ": the kill was never reached");
        Assert.Single(ChangesLeft());

        Launch();

        Assert.Equal(before, Files(One));
        Assert.Empty(ChangesLeft());
        Assert.Empty(HiddenFiles(One));
    }

    /// <summary>
    /// The removal of the list cut before each of its parts, the empty folder
    /// the last: the pages stay as made, and the next launch takes the rest.
    /// With its events gone it reads as a folder in which nothing began, so
    /// it goes after a day.
    /// </summary>
    [Fact]
    public void ARemovalCutBeforeEachPartIsFinishedByALaterLaunch()
    {
        var cutBefore = new List<string>();
        for (int part = 0; part < 10; part++)
        {
            BuildCourse(_folder, One);
            Kill(One, "beforeAnOutsideUndoListGoes");
            string change = Assert.Single(ChangesLeft());
            int cutHere = part;
            bool wasCut = false;
            UndoLists killed = Lists();
            killed.OutsideUndo.Seams = new UndoSeams
            {
                StopsHere = (reached, gone) =>
                {
                    if (reached != "whileAnOutsideUndoListGoes" || gone != cutHere) return false;
                    wasCut = true;
                    return true;
                },
            };
            killed.RecoverEveryListAtLaunch();
            Assert.True(IsWhole(One), $"cut before part {part}");
            if (!wasCut)
            {
                Assert.Empty(ChangesLeft());
                break;
            }
            Assert.Equal(change, Assert.Single(ChangesLeft()));
            List<string> left = Directory.EnumerateFileSystemEntries(change).Select(path => Path.GetFileName(path)).ToList();
            cutBefore.Add(string.Join(" ", left.Order(StringComparer.Ordinal)));
            bool itsEventsAreLeft = left.Any(name => name.EndsWith(".jsonl", StringComparison.Ordinal));

            Launch();
            Assert.Equal(itsEventsAreLeft ? 0 : 1, ChangesLeft().Count);
            Launch(new ClockMovedOn(TimeSpan.FromDays(2)));
            Assert.Empty(ChangesLeft());
            Assert.True(IsWhole(One), $"finished after a cut before part {part}");
        }
        Assert.InRange(cutBefore.Count, 4, 9);
        Assert.Contains(".lock", cutBefore);   // the content, computer-id and the events gone
        Assert.Equal("", cutBefore[^1]);       // only the folder left
        // What was left never stops the course's next change.
        BuildCourse(_folder, One);
        Change(One);
        Assert.True(IsWhole(One));
    }

    // ---- Tests: the folder away at the launch, then opened -----------------------------------

    /// <summary>Opened at another place than it was changed at, and in no Open Recent list: it is looked for where it is open.</summary>
    [Fact]
    public void WithTheFolderAwayAtTheLaunchOpeningItSettlesTheChange()
    {
        SortedDictionary<string, string> before = Files(One);
        Kill(One, "beforeSwap", 2);
        string elsewhere = Path.Combine(_root, "Moved");
        Directory.Move(_folder, elsewhere);
        UndoLists launched = Lists();
        launched.RecoverEveryListAtLaunch();
        _folder = elsewhere;
        Assert.Single(ChangesLeft());
        Assert.NotEqual(before, Files(One));

        Assert.True(launched.OutsideUndo.SettleAtOpening(_folder), "the window would not read the folder again");

        Assert.Equal(before, Files(One));
        Assert.Empty(ChangesLeft());
    }

    /// <summary>A window opened as the launch settled the folder reads it again too; one on a folder with nothing left does not.</summary>
    [Fact]
    public void AnOpeningSaysWhetherTheFolderIsToBeReadAgain()
    {
        Assert.False(_lists.OutsideUndo.SettleAtOpening(_folder));
        Kill(One, "beforeSwap", 2);
        UndoLists launched = Lists();
        launched.RecoverEveryListAtLaunch();
        Assert.Empty(ChangesLeft());
        Assert.True(launched.OutsideUndo.SettleAtOpening(_folder));
        Assert.False(launched.OutsideUndo.SettleAtOpening(AWorkingFolder("Never opened")));
    }

    /// <summary>
    /// A second folder opened while the first is being settled settles its own
    /// at once; a second window on the first waits for that one.
    /// </summary>
    [Fact]
    public async Task ASecondFolderOpenedMeanwhileIsSettledWithoutWaitingForTheFirst()
    {
        string second = AWorkingFolder("Second");
        _lists.IdentityMadeFor(second);
        SortedDictionary<string, string> before = Files(One, second);
        Kill(One, "beforeSwap", 2);
        Kill(One, "beforeSwap", 2, folder: second);
        Assert.NotEqual(before, Files(One, second));

        UndoLists opened = Lists();
        using var goOn = new ManualResetEventSlim();
        var firstIsSettling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int asked = 0;
        opened.OutsideUndo.Seams = new UndoSeams
        {
            StopsHere = (reached, at) =>
            {
                if (reached == "recoveryBeforeSwap" && Interlocked.Increment(ref asked) == 1)
                {
                    firstIsSettling.SetResult();
                    goOn.Wait(TimeSpan.FromSeconds(60));
                }
                return false;
            },
        };
        Task<bool> first = Task.Run(() => opened.OutsideUndo.SettleAtOpening(_folder));
        Task<bool>? firstAgain = null;
        try
        {
            await firstIsSettling.Task.WaitAsync(TimeSpan.FromSeconds(30));
            firstAgain = Task.Run(() => opened.OutsideUndo.SettleAtOpening(_folder));
            Assert.True(await Task.Run(() => opened.OutsideUndo.SettleAtOpening(second)).WaitAsync(TimeSpan.FromSeconds(30)));
            Assert.Equal(before, Files(One, second));
            Assert.False(first.IsCompleted);
            Assert.False(firstAgain.IsCompleted, "a second window on the folder went ahead of its settling");
        }
        finally { goOn.Set(); }
        Assert.True(await first);
        Assert.True(await firstAgain!);
    }

    // ---- Tests: two courses, two programs ------------------------------------------------------

    [Fact]
    public void TwoCoursesAtOnceTheFirstEndingLeavesTheSecondsWayBack()
    {
        SortedDictionary<string, string> before = Files(Two);
        Change(One, meanwhile: () => Kill(Two, "beforeSwap", 2));
        Assert.True(IsWhole(One));
        Assert.NotEqual(before, Files(Two));
        Assert.Single(ChangesLeft());

        Launch();

        Assert.Equal(before, Files(Two));
        Assert.True(IsWhole(One));
        Assert.Empty(ChangesLeft());
    }

    [Fact]
    public void ALiveProgramsListIsLeftToItAndADeadOnesGoes()
    {
        Kill(One, "beforeAnOutsideUndoListGoes", process: ALiveProcess());
        Launch();
        Assert.True(IsWhole(One));
        string its = Assert.Single(ChangesLeft());

        Kill(Two, "beforeAnOutsideUndoListGoes");
        Assert.Equal(2, ChangesLeft().Count);
        Launch();
        Assert.True(IsWhole(Two));
        Assert.Equal(its, Assert.Single(ChangesLeft()));
    }

    /// <summary>A live program's change part way is its own to finish: no launch, no opening and no other change of the course touches it.</summary>
    [Fact]
    public void ALiveProgramsChangePartWayIsLeftToIt()
    {
        Kill(One, "beforeSwap", 2, ALiveProcess());
        SortedDictionary<string, string> partWay = Files(One);
        Launch();
        Assert.False(_lists.OutsideUndo.SettleAtOpening(_folder));
        Assert.Equal(partWay, Files(One));
        Assert.Single(ChangesLeft());
        AssertRefused("a live program's change of the course");
        Change(Two);
        Assert.True(IsWhole(Two), "another course waits for it");
    }

    // ---- Tests: what stops it, and what it never touches -------------------------------------------

    [Fact]
    public void APageEditedByHandIsLeftAndTheRestArePutBack()
    {
        SortedDictionary<string, string> expected = Files(One);
        Kill(One, "beforeSwap", 3);
        File.WriteAllText(FileOf(_folder, One, Pages[0]), "My own words.\n");
        expected[Pages[0]] = "My own words.\n";

        Launch();

        Assert.Equal(expected, Files(One));
        Assert.Empty(ChangesLeft());
    }

    private Dictionary<string, string> BytesOfTheFoldersList()
    {
        string list = _lists.ForWorkingFolder(_folder).Folder;
        return Directory.EnumerateFiles(list, "*", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(list, path), path => Convert.ToBase64String(File.ReadAllBytes(path)));
    }

    private void MakeAnOrdinaryStep(string text, UndoSeams? seams = null)
    {
        UndoForThisProcess list = _lists.ForWorkingFolder(_folder);
        var step = new UndoActionStep(new UndoStepMaker("sheet", "publishPages"), _folder, One, section: null, holds: "course",
                                      undo: list, door: new UndoDoor(list.Journal, list.Maintainers, seams), lists: _lists);
        step.Write(FileOf(_folder, One, "Concepts/Other.md"), text);
        step.Make();
    }

    [Fact]
    public void TheFoldersOwnListIsNeverTouched()
    {
        MakeAnOrdinaryStep("One.\n");
        MakeAnOrdinaryStep("Two.\n");
        UndoDoor door = _lists.ForWorkingFolder(_folder).Door(new UndoMemoryPlaces());
        Assert.Equal(UndoOutcomeKind.Undone, door.Undo().Kind);
        Dictionary<string, string> before = BytesOfTheFoldersList();
        Assert.NotEmpty(before);

        Change(One);
        Assert.Equal(before, BytesOfTheFoldersList());
        // Refused at the door: a page changed since it was read.
        BuildCourse(_folder, One);
        var refused = Assert.Throws<UndoStepRefusedException>(
            () => Change(One, meanwhile: () => File.WriteAllText(FileOf(_folder, One, Pages[1]), "Changed.\n")));
        Assert.Equal(UndoRefusalKind.ChangedSince, refused.Refusal.Kind);
        Assert.Empty(ChangesLeft());
        Assert.Equal(before, BytesOfTheFoldersList());
        // Settled after a kill.
        Kill(One, "beforeSwap", 2);
        Lists().OutsideUndo.SettleEveryList();
        Assert.Empty(ChangesLeft());
        Assert.Equal(before, BytesOfTheFoldersList());

        Assert.Equal(UndoOutcomeKind.Redone, door.Redo().Kind);
    }

    /// <summary>A page another program holds: the others are put back and the list goes; when one cannot be put back either, the way back is kept and used.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APageThatStopsItLeavesNothingChanged(bool onePutBackFailsToo)
    {
        SortedDictionary<string, string> before = Files(One);
        FileStream? held = null;
        _lists.OutsideUndo.Seams = new UndoSeams
        {
            BeforeEachSwap = (index, path) =>
            {
                if (index == 2) held ??= new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            },
            PutBackFailsAt = index => onePutBackFailsToo && index == 0,
        };
        Exception? stopped;
        try { stopped = Record.Exception(() => Change(One)); }
        finally
        {
            held?.Dispose();
            _lists.OutsideUndo.Seams = null;
        }
        Assert.NotNull(held);
        Assert.True(stopped is UndoStepRefusedException and not UndoStepAnotherChangeException || (onePutBackFailsToo && stopped is UndoStepLeftPartWayException), stopped?.ToString());
        Assert.False(CourseActivity.CourseIsChangingOutsideUndo(_folder, One));
        if (stopped is UndoStepLeftPartWayException)
        {
            Assert.Single(ChangesLeft());
            _lists.OutsideUndo.SettleAtOpening(_folder);
        }
        Assert.Equal(before, Files(One));
        Assert.Empty(ChangesLeft());
    }

    /// <summary>
    /// What a dead Plantoir left still cannot be put back: its own answer,
    /// naming the page, never "another change is under way" (review 7, 22);
    /// and every press tries again.
    /// </summary>
    [Fact]
    public void AChangeThatStillCannotBePutBackSaysWhatIsInTheWay()
    {
        Kill(One, "beforeSwap", 2);
        bool wasPlanned = false;
        using (new FileStream(FileOf(_folder, One, Pages[0]), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var stopped = Assert.Throws<ChangeOutsideUndoNotPutBackException>(() => Change(One, meanwhile: () => wasPlanned = true));
            Assert.Equal(FileOf(_folder, One, Pages[0]), stopped.WhatIsInTheWay, ignoreCase: true);
            Assert.NotNull(stopped.Refusal);
        }
        Assert.False(wasPlanned);
        Assert.False(CourseActivity.CourseIsChangingOutsideUndo(_folder, One));
        Assert.Single(ChangesLeft());

        Change(One);
        Assert.True(IsWhole(One));
        Assert.Empty(ChangesLeft());
    }

    /// <summary>With no page named, what is in the way is the course's folder.</summary>
    [Fact]
    public void WithNothingNamedTheCoursesFolderIsInTheWay()
    {
        Assert.Equal(CourseFolder(_folder, One), new ChangeOutsideUndoNotPutBackException(null, _folder, One).WhatIsInTheWay);
        Assert.Equal(CourseFolder(_folder, One),
            new ChangeOutsideUndoNotPutBackException(new UndoRefusal(UndoRefusalKind.CouldNotWrite), _folder, One).WhatIsInTheWay);
    }

    /// <summary>A list another program holds was not looked at, so nothing says the change stopped for good: it stays another change.</summary>
    [Fact]
    public void AChangeWhoseListIsHeldIsStillAnotherChange()
    {
        Kill(One, "beforeSwap", 2);
        string change = Assert.Single(ChangesLeft());
        using (new FileStream(Path.Combine(change, ".lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) AssertRefused("a held list");
        Assert.Single(ChangesLeft());
        Change(One);
        Assert.True(IsWhole(One));
    }

    /// <summary>The course's next change settles what a dead Plantoir left first, then is planned from the course put back.</summary>
    [Fact]
    public void TheNextChangeSettlesWhatADeadPlantoirLeftFirst()
    {
        Kill(One, "beforeSwap", 2);
        string? pageAtThePlan = null;
        ChangeOutsideUndo.Make(One, _folder, "changeTheForm", step =>
        {
            pageAtThePlan = File.ReadAllText(FileOf(_folder, One, Pages[0]));
            return Plan(_folder, One, step);
        }, _lists);
        Assert.Equal("TST1O Concepts/Loops.md, as it was.\n", pageAtThePlan);
        Assert.True(IsWhole(One));
        Assert.Empty(ChangesLeft());
    }

    // ---- Tests: refused beside anything else --------------------------------------------------------

    /// <summary>Refused as another change, with no page read, nothing written, and the claim let go.</summary>
    private void AssertRefused(string what)
    {
        SortedDictionary<string, string> before = Files(One);
        bool heldBefore = CourseActivity.CourseIsChangingOutsideUndo(_folder, One);
        bool wasPlanned = false;
        Exception? refused = Record.Exception(() => Change(One, meanwhile: () => wasPlanned = true));
        Assert.True(refused is UndoStepAnotherChangeException, $"{what}: {refused?.ToString() ?? "the change went ahead"}");
        Assert.True(CourseConfiguration.IsRefusedForAnotherChange(refused));
        Assert.False(wasPlanned, what + ": a page was read");
        Assert.Equal(before, Files(One));
        Assert.Equal(heldBefore, CourseActivity.CourseIsChangingOutsideUndo(_folder, One));
    }

    private sealed class Ending(Action end) : IDisposable
    {
        public void Dispose() => end();
    }

    public static TheoryData<string> EveryHolder => new()
    {
        "a folder being renamed", "the course being renamed", "the word for a unit", "a whole restore", "a preview", "a deploy",
        "a backup copy", "a preview being built", "an Undo", "a second change",
    };

    private IDisposable? Hold(string what)
    {
        switch (what)
        {
            case "a folder being renamed": return CourseActivity.BeginFolderRename(_folder, One);
            case "the course being renamed": return CourseActivity.BeginCourseRename(_folder, One, "TST3O");
            case "the word for a unit": return CourseActivity.BeginUnitWordRename(_folder, One);
            case "a whole restore": return CourseActivity.BeginRestore(_folder, One);
            case "a preview":
                PreviewLeases.Lease lease = PreviewLeases.Take(_folder, One, 1);
                return new Ending(() => PreviewLeases.Release(lease));
            case "a deploy": return CourseActivity.BeginPublish(_folder, One, 1);
            case "a backup copy": return CourseActivity.BeginCopy(_folder, One);
            case "a preview being built": return CourseActivity.BeginPreviewBuild(_folder, One, 1);
            case "an Undo":
                var step = new UndoStepLease(_folder, One, 1);
                CourseActivity.BeginUndoMove(step);
                return new Ending(() => CourseActivity.EndUndoMove(step));
            case "a second change": return CourseActivity.BeginChangeOutsideUndo(_folder, One.ToLowerInvariant());
            default: return null;
        }
    }

    [Theory]
    [MemberData(nameof(EveryHolder))]
    public void ItIsRefusedBesideEachThingItAsksAbout(string what)
    {
        using (IDisposable? held = Hold(what))
        {
            Assert.NotNull(held);
            AssertRefused(what);
        }
        Change(One);
        Assert.True(IsWhole(One), what + ": still refused once it had ended");
    }

    private string ALeaseOfAnotherProgram(string kind)
    {
        Process owner = AnotherProgram();
        string activity = Path.Combine(_folder, "courses", ".internal", "activity");
        Directory.CreateDirectory(activity);
        string path = Path.Combine(activity, $"{One}.{kind}.{owner.Id}.lease");
        File.WriteAllText(path, $"{owner.Id}\n{owner.ProcessName}\n2026-12-17T00:00:00.0000000Z\n");
        return path;
    }

    [Theory]
    [InlineData(WorkLease.Building)]
    [InlineData(WorkLease.Publishing)]
    [InlineData(WorkLease.Previewing)]
    [InlineData(WorkLease.Copying)]
    public void ItIsRefusedBesideAnotherProgramsWork(string kind)
    {
        string lease = ALeaseOfAnotherProgram(kind);
        AssertRefused("another program's " + kind);
        File.Delete(lease);
        Change(One);
        Assert.True(IsWhole(One));
    }

    [Fact]
    public void AnAssistantsSessionThatIsOnlyOpenDoesNotRefuse()
    {
        ALeaseOfAnotherProgram(WorkLease.Assisting);
        Change(One);
        Assert.True(IsWhole(One));
    }

    [Fact]
    public void AStepOfTheCourseInFlightOnTheFoldersListRefusesAndAnotherCoursesDoesNot()
    {
        Assert.Throws<UndoStepStoppedByATestException>(
            () => MakeAnOrdinaryStep("In flight.\n", new UndoSeams { StopsHere = (point, _) => point == "afterBegin" }));
        AssertRefused("a step in flight");
        Change(Two);
        Assert.True(IsWhole(Two));
    }

    // ---- Tests: while it runs --------------------------------------------------------------------------

    [Fact]
    public void WhileItRunsTheCourseIsHeldAndAnotherProgramSeesIt()
    {
        var course = new UndoStepLease(_folder, One, null);
        string lease = Path.Combine(_folder, "courses", ".internal", "activity", $"{One}.{WorkLease.Building}.{Environment.ProcessId}.lease");
        int changes = 0;
        void count() => Interlocked.Increment(ref changes);
        Task? settingsWait = null;
        CourseActivity.UndoHoldsChanged += count;
        try
        {
            Change(One, meanwhile: () =>
            {
                Assert.True(UndoLeaseCheck.IsHeld(course, UndoHoldsInThisCopy.Now()), "Undo is offered while it runs");
                Assert.True(File.Exists(lease), "no other program is told");
                Assert.Null(WorkLease.ReadSections(File.ReadAllText(lease)));   // the whole course
                Assert.True(CourseActivity.CourseIsBeingUndone(_folder, One), "greyed as for an Undo");
                Assert.True(CourseActivity.SectionIsBeingUndone(_folder, One, 1));
                Assert.False(CourseActivity.CourseIsBeingUndone(_folder, Two));
                AssertRefused("a second change");
                settingsWait = CourseActivity.UntilNothingElseChangesTheCourse(_folder, One);
                Assert.NotNull(settingsWait);
                Assert.False(settingsWait!.IsCompleted);
            });
        }
        finally { CourseActivity.UndoHoldsChanged -= count; }
        Assert.True(changes >= 2, "a window is not told as it begins and ends");
        Assert.True(settingsWait!.Wait(TimeSpan.FromSeconds(30)));
        Assert.False(File.Exists(lease));
        Assert.False(UndoLeaseCheck.IsHeld(course, UndoHoldsInThisCopy.Now()));
        Assert.True(IsWhole(One));
    }

    /// <summary>Every act that would change the course is refused at its press, each in its own sentence.</summary>
    [Fact]
    public void WhileItRunsEveryOtherActOnTheCourseIsRefused()
    {
        Course course = TheCourse(One);
        Course other = TheCourse(Two);
        string courses = Path.Combine(_folder, "courses");
        SortedDictionary<string, string> before = Files(One);
        using IDisposable? claim = CourseActivity.BeginChangeOutsideUndo(_folder, One);
        Assert.NotNull(claim);

        string removeCourse = RefusedForAnotherChange.Said(RefusedForAnotherChange.RemoveCourse(One, false));
        Assert.Equal(removeCourse, CourseArchiver.RemovalWaits(_folder, One, null));
        Assert.Equal(removeCourse, Assert.Throws<CourseArchiver.RemovalRefusedForAnotherChange>(() => CourseArchiver.ArchiveAndRemoveCourse(course, courses)).Message);
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.RemoveSection(1, One, false)),
            Assert.Throws<CourseArchiver.RemovalRefusedForAnotherChange>(() => CourseArchiver.ArchiveAndRemoveSection(course, 1, courses, undo: null)).Message);
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.RemoveGroup("", false)),
            CourseArchiver.RemoveReferenceGroup("none", [course], courses).Refusal);
        Assert.False(Directory.Exists(Path.Combine(courses, "_backups")), "a copy was made for a removal that was refused");

        string copyPage = RefusedForAnotherChange.Said(RefusedForAnotherChange.CopyPage("Loops", One, false));
        Assert.Equal(copyPage, CoursePageCopy.WhyAnotherChangeWaits(_folder, course, other, Pages[0]));
        Assert.Equal(copyPage, CoursePageCopy.WhyAnotherChangeWaits(_folder, other, course, Pages[0]));

        Assert.NotNull(SectionAdder.WaitsForTheUnitWord(_folder, course));
        Assert.Throws<SectionAdder.SectionAddException>(() => SectionAdder.AddSection(2, course));
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.RenameCourse(One, false)), CourseRenamer.UnitWordRenameRefusal(_folder, One)!.Message);
        Assert.Equal(CourseRestorer.WholeCourseRefusal.AnotherChangeUnderWay,
            CourseRestorer.FirstWholeCourseRefusal(CourseRestorer.WholeCourseRefusalFactsNow(_folder, One)));
        Assert.True(AssistSectionRestore.WaitsForARename(One, courses));
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.RenameFolder("Concepts", One, false)),
            Assert.Throws<SpecialFolderRenamer.RenameException>(() => SpecialFolderRenamer.Rename("Concepts", "Ideas", FolderScope.Shared, course.DirectoryPath, [1])).Message);
        var plan = UnitWordRenamer.Plan("Unit", "Module", UnitWordRenamer.Facts(course));
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.UnitWord(One, false)),
            Assert.Throws<UnitWordRenameProblem>(() => UnitWordRenamer.Rename(plan, course, courses)).Message);
        Assert.Equal(before, Files(One));
    }

    /// <summary>The presses in the app ask it: Remove at its click, and Copy at the press and again before the write.</summary>
    [Fact]
    public void ThePressesInTheAppAskIt()
    {
        string views = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views");
        Assert.Contains("CourseArchiver.RemovalWaits(askedIn, course.Code, sectionNumber)", File.ReadAllText(Path.Combine(views, "SidebarPane.xaml.cs")));
        string copy = File.ReadAllText(Path.Combine(views, "CopyAPageDialog.cs"));
        Assert.Equal(3, copy.Split("if (CoursePageCopy.WhyAnotherChangeWaits(_workspacePath, _source, destination, ").Length);
        Assert.Contains("if (outcome.RefusedForAChange is { } changing)", copy);
        // The button, in both stages it is offered in, and judged again as a change begins and ends.
        Assert.Contains("&& !CoursePageCopy.AnotherChangeGreysCopy(_workspacePath, _source, Destination));", copy);
        Assert.Contains("&& !CoursePageCopy.AnotherChangeGreysCopy(_workspacePath, _source, _request!.Destination));", copy);
        Assert.Contains("CourseActivity.UndoHoldsChanged += AnotherChangeMoved;", copy);
        Assert.Contains("CourseActivity.UndoHoldsChanged -= AnotherChangeMoved;", copy);
    }

    /// <summary>Copy is greyed while either course is changing, page chosen or not, and with no line of its own.</summary>
    [Fact]
    public void CopyIsGreyedWithNoLineWhileEitherCourseIsChanging()
    {
        Course changing = TheCourse(One);
        Course other = TheCourse(Two);
        Assert.False(CoursePageCopy.AnotherChangeGreysCopy(_folder, changing, other));
        using (CourseActivity.BeginChangeOutsideUndo(_folder, One))
        {
            Assert.True(CoursePageCopy.AnotherChangeGreysCopy(_folder, changing, null));
            Assert.True(CoursePageCopy.AnotherChangeGreysCopy(_folder, changing, other));
            Assert.True(CoursePageCopy.AnotherChangeGreysCopy(_folder, other, changing));
            Assert.False(CoursePageCopy.AnotherChangeGreysCopy(_folder, other, null));
            Assert.Null(CoursePageCopy.WhyCopyWaits(_folder, changing, 1, 1, other));
            Assert.Null(CoursePageCopy.WhyCopyWaits(_folder, other, 1, 1, changing));
        }
        Assert.False(CoursePageCopy.AnotherChangeGreysCopy(_folder, changing, other));
    }

    // ---- Tests: a change that begins during the zip or the backup ---------------------------------------------

    private List<string> Archives()
    {
        string backups = Path.Combine(_folder, "courses", "_backups");
        return Directory.Exists(backups) ? Directory.EnumerateFiles(backups, "*.zip", SearchOption.AllDirectories).ToList() : [];
    }

    /// <summary>Asked again after the zip, of a section or (0) the whole course: nothing is removed, the archive stays, and the settings in memory are as they were.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AChangeThatBeganDuringTheZipStopsARemoval(int section)
    {
        Course course = TheCourse(One);
        string courses = Path.Combine(_folder, "courses");
        SortedDictionary<string, string> before = Files(One);
        IDisposable? claim = null;
        // Raised as the zip's hold begins, when there is no archive yet, and as it ends.
        void BeginOnceZipped()
        {
            if (claim is null && Archives().Count > 0) claim = CourseActivity.BeginChangeOutsideUndo(_folder, One);
        }
        CourseActivity.UndoHoldsChanged += BeginOnceZipped;
        Exception? refused;
        try
        {
            UndoForThisProcess undo = _lists.ForWorkingFolder(_folder);
            refused = Record.Exception(() => section > 0
                ? CourseArchiver.ArchiveAndRemoveSection(course, section, courses, undo)
                : CourseArchiver.ArchiveAndRemoveCourse(course, courses, undo));
        }
        finally
        {
            CourseActivity.UndoHoldsChanged -= BeginOnceZipped;
            claim?.Dispose();
        }
        Assert.NotNull(claim);
        string sentence = RefusedForAnotherChange.Said(section > 0
            ? RefusedForAnotherChange.RemoveSection(section, One, false)
            : RefusedForAnotherChange.RemoveCourse(One, false));
        Assert.Equal(sentence, Assert.IsType<CourseArchiver.RemovalRefusedForAnotherChange>(refused).Message);
        Assert.Equal(before, Files(One));
        Assert.Equal([1], course.SectionNumbers);
        Assert.Single(Archives());
    }

    /// <summary>Asked again after the backup, of both courses: nothing is copied, and the next try, on the same backup, copies.</summary>
    [Theory]
    [InlineData(One)]
    [InlineData(Two)]
    public void AChangeThatBeganDuringTheBackupStopsACopy(string changing)
    {
        File.WriteAllText(FileOf(_folder, One, "Concepts/Fresh.md"), "---\ntitle: Fresh\n---\nWords.\n");
        string copied = FileOf(_folder, Two, "Concepts/Fresh.md");
        var request = new CoursePageCopy.Request(TheCourse(One), TheCourse(Two), "Concepts/Fresh.md", "Concepts", AlsoCopiesLinkedPages: false);
        CoursePageCopy.Plan plan = CoursePageCopy.MakePlan(request);
        IDisposable? claim = null;
        var session = new CoursePageCopy.Session(_ =>
        {
            claim = CourseActivity.BeginChangeOutsideUndo(_folder, changing);
            return "backup.zip";
        });
        UndoForThisProcess undo = _lists.ForWorkingFolder(_folder);
        CoursePageCopy.Outcome refused;
        try { refused = CoursePageCopy.Copy(plan, request, session, isDeploying: null, undo, door: null); }
        finally { claim?.Dispose(); }
        Assert.NotNull(claim);
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.CopyPage("Fresh", changing, false)), refused.RefusedForAChange);
        Assert.Empty(refused.PagesCreated);
        Assert.False(File.Exists(copied));

        CoursePageCopy.Outcome made = CoursePageCopy.Copy(plan, request, session, isDeploying: null, undo, door: null);
        Assert.Null(made.RefusedForAChange);
        Assert.Single(made.PagesCreated);
        Assert.True(File.Exists(copied));
        Assert.Equal(1, session.BackupsTaken);
    }

    // ---- Tests: the list's own folder ---------------------------------------------------------------------

    /// <summary>A folder in which no change ever began is left for a day, then goes.</summary>
    [Fact]
    public void AFolderWithNoChangeInItGoesAfterADay()
    {
        string change = Path.Combine(PlaceOfTheChanges, Guid.NewGuid().ToString("D"));
        Directory.CreateDirectory(change);
        File.WriteAllText(Path.Combine(change, ".lock"), "");
        Launch();
        Assert.Single(ChangesLeft());
        Launch(new ClockMovedOn(TimeSpan.FromDays(2)));
        Assert.Empty(ChangesLeft());
    }

    /// <summary>Whoever comes once the lock has gone makes nothing again, although the folder is still there, as a removal cut short leaves it.</summary>
    [Fact]
    public void WhoeverComesOnceTheLockHasGoneMakesNothingAgain()
    {
        string change = Path.Combine(PlaceOfTheChanges, Guid.NewGuid().ToString("D"));
        Directory.CreateDirectory(change);
        UndoForThisProcess late = Assert.Single(_lists.OutsideUndo.ListsFor(FolderId));
        bool worked = false;
        var refused = Assert.Throws<UndoJournalException>(() => late.Journal.WithLock(_ => { worked = true; }));
        Assert.Equal(UndoJournalFailure.ListIsGone, refused.Failure);
        Assert.False(worked);
        Assert.Empty(Directory.EnumerateFileSystemEntries(change));
        Assert.Empty(late.Door().Recover().Settled);
        Assert.Empty(_trail);
    }

    /// <summary>One that waited for the lock while the list was taken away is granted a deleted file's, and works on nothing.</summary>
    [Fact]
    public async Task WhoeverWaitedForTheLockMeanwhileMakesNothingAgain()
    {
        Kill(One, "beforeSwap", 2);
        UndoForThisProcess second = Assert.Single(_lists.OutsideUndo.ListsFor(FolderId));
        var queued = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        second.Journal.WhenTheLockIsWaitedFor = () => queued.TrySetResult();
        UndoLock first = UndoLock.Take(second.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory());
        bool worked = false;
        Task<Exception?> waiter;
        try
        {
            waiter = Task.Run(() => Record.Exception(() => second.Journal.WithLock(_ => { worked = true; }, TimeSpan.FromSeconds(30))));
            await queued.Task.WaitAsync(TimeSpan.FromSeconds(30));
            File.Delete(second.Journal.LockPath);
        }
        finally { first.Dispose(); }
        Assert.Equal(UndoJournalFailure.ListIsGone, Assert.IsType<UndoJournalException>(await waiter).Failure);
        Assert.False(worked);
        Assert.False(File.Exists(second.Journal.LockPath));
    }

    /// <summary>A lock another program holds without sharing cannot go yet: it is left, nothing throws, and a later launch takes it away.</summary>
    [Fact]
    public void AListThatCannotGoYetIsLeftForALaterLaunch()
    {
        Kill(One, "beforeAnOutsideUndoListGoes");
        string change = Assert.Single(ChangesLeft());
        using (new FileStream(Path.Combine(change, ".lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Launch();
        Assert.Single(ChangesLeft());
        Launch();
        Assert.Empty(ChangesLeft());
        Assert.True(IsWhole(One));
    }
}

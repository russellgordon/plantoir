using System.IO.Compression;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #826: what replaces a course on the Reference Courses shelf, against
/// <c>shared-rules.json</c> → <c>referenceCourses.replacing</c>. The question
/// (Keep Both, Stop or Replace) and the three doors that ask it are
/// <see cref="ReferenceNameTakenTests"/>'.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ReferenceReplacerTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Old = "ICS3U-2025";
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-826-");
    private readonly List<UndoTrailLine> _undoTrail = [];
    private readonly List<string> _steps = [];
    private int _folders;
    private string _folder = "";

    /// <summary>Every sentence of the question, of the act and of the three doors.</summary>
    private static readonly Dictionary<string, string> Said = new(StringComparer.Ordinal)
    {
        ["replaceWhileBusy"] = ReferenceReplaceWording.ReplaceWhileBusy("{course}"),
        ["openInObsidian"] = ReferenceReplaceWording.OpenInObsidian("{course}"),
        ["notOnTheShelf"] = ReferenceReplaceWording.NotOnTheShelf("{course}"),
        ["couldNotBackUp"] = ReferenceReplaceWording.CouldNotBackUp("{course}"),
        ["backupIsIncomplete"] = ReferenceReplaceWording.BackupIsIncomplete("{course}", "{folder}"),
        ["couldNotReplace"] = ReferenceReplaceWording.CouldNotReplace("{course}"),
        ["fileIsOpen"] = ReferenceReplaceWording.FileIsOpen("{course}", "{file}"),
        ["aFileIsOpen"] = ReferenceReplaceWording.AFileIsOpen("{course}"),
        ["folderIsOpen"] = ReferenceReplaceWording.FolderIsOpen("{course}"),
        ["title"] = ReferenceReplaceWording.Title("{course}", "{group}"),
        ["titleInNoYear"] = ReferenceReplaceWording.TitleInNoYear("{course}", "{group}"),
        ["message"] = ReferenceReplaceWording.Message,
        ["alreadyThereLabel"] = ReferenceReplaceWording.AlreadyThereLabel,
        ["alreadyThereValue"] = ReferenceReplaceWording.AlreadyThereValue("{sections}", "{pages}"),
        ["keptOnLabel"] = ReferenceReplaceWording.KeptOnLabel,
        ["backedUpLabel"] = ReferenceReplaceWording.BackedUpLabel,
        ["backedUpValue"] = ReferenceReplaceWording.BackedUpValue("{folder}"),
        ["keepBothAddsLabel"] = ReferenceReplaceWording.KeepBothAddsLabel,
        ["keepBothButton"] = ReferenceReplaceWording.KeepBothButton,
        ["stopButton"] = ReferenceReplaceWording.StopButton,
        ["confirmButton"] = ReferenceReplaceWording.ConfirmButton,
        ["notTheCourseInTheWay"] = ReferenceReplaceWording.NotTheCourseInTheWay("{course}"),
        ["alreadyBeingReplaced"] = ReferenceReplaceWording.AlreadyBeingReplaced("{folder}"),
        ["replacedNote"] = ReferenceReplaceWording.ReplacedNote("{course}", "{group}", "{folder}"),
        ["couldNotPutBackYet"] = ReferenceReplaceWording.CouldNotPutBackYet("{course}"),
    };

    // ---- Computed properties -------------------------------------------------------

    private string Courses => Path.Combine(_folder, "courses");
    private string Place => Path.Combine(Courses, Old);
    private string Staging => Path.Combine(Courses, ReferenceStaging.StagingName(Old));
    private string ListFolder => _folder + "-undo";
    private string TrailPath => Path.Combine(_root, "activity.txt");
    private string Backups => CourseArchiver.BackupsDirectory(Courses, Old);

    private static JsonNode Replacing => ContractLoader.LoadJson("shared-rules.json")["referenceCourses"]!["replacing"]!;

    // ---- Initializer ---------------------------------------------------------------

    public ReferenceReplacerTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
        ObsidianFigureAddOns.CarriedPathForTesting.Value = ObsidianFigureAddOnsTests.VendorCarried;
        ReferenceStaging.ForgetEveryClaimForTesting();
        ANewWorkingFolder();
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ReferenceStaging.ForgetEveryClaimForTesting();
        ObsidianFigureAddOns.CarriedPathForTesting.Value = null;
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        ReferenceFixtures.Remove(_root);
    }

    private void ANewWorkingFolder()
    {
        _folder = Path.Combine(_root, "wf" + ++_folders);
        Directory.CreateDirectory(Path.Combine(_folder, "courses", ".internal"));
        _steps.Clear();
        if (File.Exists(TrailPath)) File.Delete(TrailPath);
    }

    private static void WriteCourse(string folder, string page, bool reference = true)
    {
        Directory.CreateDirectory(Path.Combine(folder, "section1"));
        File.WriteAllText(Path.Combine(folder, "course_config.json"),
            "{\n  \"course_code\": \"ICS3U\",\n  \"section_numbers\": [1],\n  \"kept_for_reference\": " + (reference ? "true" : "false") + ",\n  \"school_year\": 2025\n}\n");
        File.WriteAllText(Path.Combine(folder, "section1", "index.md"), page);
    }

    /// <summary>The old course on the shelf and the new one staged, both locked as Plantoir leaves them.</summary>
    private void TheOldCourseAndTheNewOne(bool reference = true)
    {
        WriteCourse(Place, "# Old\n", reference);
        WriteCourse(Staging, "# New\n");
        if (reference) ReferenceLock.Lock(Place);
        ReferenceLock.Lock(Staging);
    }

    private UndoForThisProcess List() => new(ListFolder, _undoTrail.Add);

    private ReferenceReplacer.World World(UndoForThisProcess list, UndoDoor? door = null) =>
        new() { ObsidianHoldsIt = _ => false, Undo = list, Door = door };

    private ReferenceReplacer.Replaced Replace(ReferenceReplacer.World world) =>
        ReferenceReplacer.Replace(new ReferenceReplacer.Asked(Old, "ICS3U", "a copy of ICS3U"), Staging, Courses, world);

    /// <summary>Edit > Undo or Redo as the app runs it, with the course held and locked again after.</summary>
    private static UndoOutcomeKind Move(UndoForThisProcess list, bool backward) =>
        UndoLeaseTaking.Move(list, backward, list.Door().JudgeForTheMenu(backward).Seq!.Value).Kind;

    private string PageAtThePlace() => File.ReadAllText(Path.Combine(Place, "section1", "index.md"));

    private bool ThePageIsLocked() => ReferenceLock.IsLocked(Path.Combine(Place, "section1", "index.md"));

    private string Trail() => File.Exists(TrailPath) ? File.ReadAllText(TrailPath) : "";

    private List<string> BackupsMade()
    {
        var names = new List<string>();
        if (!Directory.Exists(Backups)) return names;
        foreach (string file in Directory.EnumerateFiles(Backups, "*.zip")) names.Add(Path.GetFileName(file));
        return names;
    }

    // ---- Functions: the words ------------------------------------------------------

    [Fact]
    public void EverySentenceIsTheContracts()
    {
        JsonObject wording = Replacing["wording"]!.AsObject();
        Assert.Equal(wording.Select(pair => pair.Key).Where(key => key is not ("rule" or "machineryCheck")).Order(StringComparer.Ordinal),
            Said.Keys.Order(StringComparer.Ordinal));
        foreach ((string key, string sentence) in Said)
            Assert.True(wording[key]!.ToString() == sentence, $"{key}: {sentence}");
    }

    // ---- Functions: what may be replaced -------------------------------------------

    [Fact]
    public void OnlyAReferenceCourseIsReplaced()
    {
        int replayed = 0;
        foreach (JsonNode? theCase in Replacing["onlyAReferenceCourse"]!["cases"]!.AsArray())
        {
            ANewWorkingFolder();
            string folder = theCase!["folder"]!.ToString();
            if (theCase["keptForReference"] is { } kept) WriteCourse(Path.Combine(Courses, folder), "# A page\n", kept.GetValue<bool>());
            else if (folder == "_backups") Directory.CreateDirectory(Path.Combine(Courses, folder));
            bool replaces = theCase["expect"]!.ToString() == "replaces";
            Assert.True(replaces == (ReferenceReplacer.CourseOnTheShelf(folder, Courses) is not null), theCase["name"]!.ToString());
            Assert.Equal(replaces ? null : "notOnTheShelf", ReferenceReplacer.Refusal(folder, Courses, false, null)?.WordingKey);
            replayed++;
        }
        Assert.Equal(5, replayed);
    }

    [Fact]
    public void ObsidianHoldsTheCourseAsTheContractSays()
    {
        JsonNode rows = Replacing["obsidianCases"]!;
        string course = OnThisPc(rows["coursePath"]!.ToString());
        int replayed = 0;
        foreach (JsonNode? theCase in rows["cases"]!.AsArray())
        {
            string? registry = theCase!["registry"] switch
            {
                null => null,
                JsonValue => "{ not a list",
                JsonNode vaults => OnThisPcInJson(vaults),
            };
            Assert.True(theCase["expect"]!.GetValue<bool>() == ReferenceReplacer.ObsidianHoldsIt(course, theCase["obsidianRunning"]!.GetValue<bool>(), registry),
                        theCase["name"]!.ToString());
            replayed++;
        }
        Assert.Equal(8, replayed);
    }

    private static string OnThisPc(string path) => "C:" + path.Replace('/', '\\');

    private static string OnThisPcInJson(JsonNode registry)
    {
        JsonNode copy = registry.DeepClone();
        foreach ((_, JsonNode? vault) in copy["vaults"]!.AsObject()) vault!["path"] = OnThisPc(vault["path"]!.ToString());
        return copy.ToJsonString();
    }

    /// <summary>A course a Copy a Page pass reads from waits, and no longer once the pass has ended.</summary>
    [Fact]
    public void ACourseBeingCopiedFromIsBusy()
    {
        TheOldCourseAndTheNewOne();
        using (PageCopySourceReads.Begin(Place))
            Assert.Equal("replaceWhileBusy", ReferenceReplacer.Refusal(Old, Courses, false, null)?.WordingKey);
        Assert.Null(ReferenceReplacer.Refusal(Old, Courses, false, null));
    }

    // ---- Functions: the backup -----------------------------------------------------

    [Fact]
    public void ABackupIsComparedAsTheContractSays()
    {
        int replayed = 0;
        foreach (JsonNode? theCase in Replacing["backupCheck"]!["cases"]!.AsArray())
        {
            ANewWorkingFolder();
            Directory.CreateDirectory(Place);
            foreach (JsonNode? item in theCase!["onDisk"]!.AsArray())
            {
                string full = Path.Combine(Place, item!.ToString().Replace('/', '\\'));
                if (item.ToString().EndsWith('/')) { Directory.CreateDirectory(full); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, "something");
            }
            var inZip = new List<string>();
            foreach (JsonNode? name in theCase["inZip"]!.AsArray()) inZip.Add(name!.ToString());
            ReferenceReplacer.BackupCheck check = ReferenceReplacer.Compare(inZip, Place, Old, []);
            string found = check switch
            {
                ReferenceReplacer.BackupCheck.HoldsTheCourse => "holdsTheCourse",
                ReferenceReplacer.BackupCheck.IsMissing => "isMissing",
                _ => "couldNotBeRead",
            };
            Assert.True(theCase["expect"]!.ToString() == found, $"{theCase["name"]}: {found}");
            replayed++;
        }
        Assert.Equal(8, replayed);
    }

    /// <summary>Each real page name, backed up by the real archiver and checked through the default check.</summary>
    [Fact]
    public void ARealBackupHoldsEveryRealName()
    {
        foreach (JsonNode? name in Replacing["backupCheck"]!["realNames"]!.AsArray())
        {
            ANewWorkingFolder();
            WriteCourse(Place, "# Old\n");
            File.WriteAllText(Path.Combine(Place, "section1", name!.ToString()), "# A page\n");
            string zip = CourseArchiver.BackUpCourse(ReferenceReplacer.CourseOnTheShelf(Old, Courses)!, Courses, new BackupOccasion.BeforeAnAction());
            Assert.True(ReferenceReplacer.CheckTheBackUp(zip, Place) is ReferenceReplacer.BackupCheck.HoldsTheCourse { Pages: 2 }, name.ToString());
        }
    }

    [Fact]
    public void AZipCutShortIsNotTrusted()
    {
        WriteCourse(Place, "# Old\n");
        string zip = CourseArchiver.BackUpCourse(ReferenceReplacer.CourseOnTheShelf(Old, Courses)!, Courses, new BackupOccasion.BeforeAnAction());
        byte[] whole = File.ReadAllBytes(zip);
        foreach (JsonNode? row in Replacing["backupCheck"]!["unreadableZips"]!.AsArray())
        {
            int length = (row!["bytes"] ?? row["cutTo"])!.GetValue<int>();
            Assert.True(length < whole.Length);
            string cut = Path.Combine(Backups, "ICS3U-2025_backup_2026-12-01_120000.zip");
            File.WriteAllBytes(cut, whole[..length]);
            Assert.IsType<ReferenceReplacer.BackupCheck.CouldNotBeRead>(ReferenceReplacer.CheckTheBackUp(cut, Place));
        }
    }

    /// <summary>A small backup's pictures are in the shared store: held there they are in the backup, gone from there they are missing.</summary>
    [Fact]
    public void ASmallBackupHoldsAPictureOnlyWhileTheStoreDoes()
    {
        WriteCourse(Place, "# Old\n");
        Directory.CreateDirectory(Path.Combine(Place, "Media"));
        File.WriteAllBytes(Path.Combine(Place, "Media", "picture.png"), [1, 2, 3, 4]);
        string zip = CourseArchiver.BackUpCourse(ReferenceReplacer.CourseOnTheShelf(Old, Courses)!, Courses, new BackupOccasion.BeforeAnAction());
        using (ZipArchive inside = ZipFile.OpenRead(zip)) Assert.Null(inside.GetEntry(Old + "/Media/picture.png"));
        Assert.IsType<ReferenceReplacer.BackupCheck.HoldsTheCourse>(ReferenceReplacer.CheckTheBackUp(zip, Place));
        foreach (string file in Directory.GetFiles(new SharedMediaStore(Courses).FilesFolder, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
        }
        Assert.Equal(new ReferenceReplacer.BackupCheck.IsMissing(1), ReferenceReplacer.CheckTheBackUp(zip, Place));
    }

    /// <summary>A folder called build with a page in it, which every backup leaves out: refused, through the real archiver.</summary>
    [Fact]
    public void ACourseABackupCannotHoldIsNotReplaced()
    {
        TheOldCourseAndTheNewOne();
        ReferenceLock.Clear(Place);
        Directory.CreateDirectory(Path.Combine(Place, "build"));
        File.WriteAllText(Path.Combine(Place, "build", "Notes.md"), "# Mine\n");
        var refused = Assert.Throws<ReferenceReplacer.NotReplaced>(() => Replace(World(List())));
        Assert.Equal("backupIsIncomplete", refused.WordingKey);
        Assert.Equal("# Old\n", PageAtThePlace());
        Assert.Single(BackupsMade());
        Assert.False(Directory.Exists(Staging));
        Assert.Contains("does not hold 1 file of the course", Trail());
        Assert.DoesNotContain("Notes", Trail());
    }

    // ---- Functions: the act --------------------------------------------------------

    /// <summary>Every <c>sequence</c> case: the steps, what is on disk afterwards, what is said and the trail's one line.</summary>
    [Fact]
    public void EveryWayTheActCanGoLeavesWhatTheContractSays()
    {
        int replayed = 0;
        foreach (JsonNode? theCase in Replacing["sequence"]!["cases"]!.AsArray())
        {
            ANewWorkingFolder();
            string name = theCase!["name"]!.ToString();
            TheOldCourseAndTheNewOne(reference: theCase["live"] is null);
            if (theCase["asideAlreadyThere"] is not null) Directory.CreateDirectory(Path.Combine(Courses, ReferenceReplacer.AsidePrefix + Old));
            string failAt = theCase["failAt"]?.ToString() ?? "";
            bool diskIsFull = theCase["diskIsFull"]?.GetValue<bool>() ?? false;
            string openFile = theCase["openFile"]?.ToString() ?? "";
            if (openFile.Length > 0) AddAFile(openFile);
            string busy = theCase["busy"]?.ToString() ?? "", obsidian = theCase["obsidian"]?.ToString() ?? "";
            bool backedUp = false;
            FileStream? held = null;
            UndoForThisProcess list = List();
            // The new course's one rename answers as a full disk does.
            UndoDoor? door = failAt == "takeInNew" && diskIsFull
                ? new UndoDoor(list.Journal, list.Maintainers, new UndoSeams { RenameAnswers = (from, _) => string.Equals(from, Staging, StringComparison.OrdinalIgnoreCase) ? 112 : null })
                : null;
            var world = new ReferenceReplacer.World
            {
                Undo = list,
                Door = door,
                IsBusy = (_, _, _) => busy == "atTheStart" || (busy == "afterTheBackUp" && backedUp),
                ObsidianHoldsIt = _ => obsidian == "atTheStart" || (obsidian == "afterTheBackUp" && backedUp),
                BackUp = (course, courses, occasion) =>
                {
                    if (failAt == "backUp") { _steps.Add("backUp:fails"); throw diskIsFull ? AFullDisk() : new IOException("refused"); }
                    _steps.Add("backUp");
                    string zip = CourseArchiver.BackUpCourse(course, courses, occasion);
                    backedUp = true;
                    return zip;
                },
                CheckTheBackUp = (zip, course) =>
                {
                    bool fails = failAt == "checkTheBackUp";
                    _steps.Add(fails ? "checkTheBackUp:fails" : "checkTheBackUp");
                    ReferenceReplacer.BackupCheck check = fails ? new ReferenceReplacer.BackupCheck.IsMissing(1) : ReferenceReplacer.CheckTheBackUp(zip, course);
                    if (theCase["leavesTheShelf"] is not null)
                        File.WriteAllText(Path.Combine(course, "course_config.json"), "{\"course_code\":\"ICS3U\",\"section_numbers\":[1]}");
                    return check;
                },
                Swap = step =>
                {
                    try
                    {
                        if (failAt == "replaceAsOneStep") throw diskIsFull ? AFullDisk() : new IOException("refused");
                        // Held open with no delete sharing, as Word holds a document: a rename of its folder is refused.
                        if (failAt == "takeOutOld") held = OpenAsWordDoes(openFile);
                        if (failAt == "takeInNew" && !diskIsFull)
                            held = new FileStream(Path.Combine(Staging, "course_config.json"), FileMode.Open, FileAccess.Read, FileShare.Read);
                        step.Make();
                        _steps.Add("replaceAsOneStep");
                    }
                    catch
                    {
                        _steps.Add("replaceAsOneStep:fails");
                        throw;
                    }
                },
                RemoveTree = folder =>
                {
                    held?.Dispose();
                    _steps.Add("removeStaged");
                    return ReferenceStaging.Remove(folder);
                },
            };
            using CourseActivity.FolderRenameClaim? renaming = theCase["folderRename"] is null ? null : CourseActivity.BeginFolderRename(_folder, Old);

            string? said = null, sentence = null;
            bool saidFull = false;
            try { Replace(world); }
            catch (ReferenceReplacer.NotReplaced refused) { (said, sentence, saidFull) = (refused.WordingKey, refused.Message, ReferenceImport.TheDiskIsFull(refused)); }

            JsonNode expect = theCase["expect"]!;
            Assert.True(expect["steps"]!.AsArray().Select(step => step!.ToString()).SequenceEqual(_steps), $"{name}: {string.Join(", ", _steps)}");
            Assert.True(expect["said"]?.ToString() == said, $"{name}: said {said}");
            // Why, carried beside the sentence (ruling 221.11).
            Assert.True(diskIsFull == saidFull, $"{name}: the disk was full: {saidFull}");
            if (openFile.Length > 0) Assert.Equal(ReferenceReplaceWording.FileIsOpen("ICS3U", Path.GetFileName(openFile)), sentence);
            bool replaced = expect["new"]!.ToString() == "inPlace";
            Assert.True(PageAtThePlace() == (replaced ? "# New\n" : "# Old\n"), name);
            Assert.False(Directory.Exists(Staging), name);
            if (expect["backup"]?.ToString() == "kept" || replaced) Assert.True(BackupsMade().Count == 1, name);
            string line = replaced ? $"replaced {Old} on the reference shelf (" : $"could not replace {Old} on the reference shelf";
            Assert.True(Trail().Split('\n').Count(text => text.Contains(line, StringComparison.Ordinal)) == 1, $"{name}: {Trail()}");
            replayed++;
        }
        Assert.Equal(17, replayed);
    }

    /// <summary>What Windows gives for a full disk, inside the store's own problem as a backup throws it.</summary>
    private static Exception AFullDisk() =>
        SharedMediaProblem.CouldNotSave("what Windows says", new IOException("what Windows says", unchecked((int)0x80070000) | 112));

    /// <summary>A file put in the old course, which is then locked again as Plantoir leaves it.</summary>
    private void AddAFile(string inside)
    {
        ReferenceLock.Clear(Place);
        string full = Path.Combine(Place, inside.Replace('/', '\\'));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, "something");
        ReferenceLock.Lock(Place);
    }

    private FileStream OpenAsWordDoes(string inside) =>
        new(Path.Combine(Place, inside.Replace('/', '\\')), FileMode.Open, FileAccess.Read, FileShare.Read);

    /// <summary>Every <c>openFile</c> case: which sentence, and which file it names; the trail's never names one.</summary>
    [Fact]
    public void AnOpenFileIsNamedAsTheContractSays()
    {
        int replayed = 0;
        foreach (JsonNode? theCase in Replacing["openFile"]!["cases"]!.AsArray())
        {
            string key = theCase!["said"]!.ToString();
            ReferenceReplacer.NotReplaced why = ReferenceReplacer.WhyWhenInUse("ICS3U", OpenFilesOf(theCase));
            string sentence = Replacing["wording"]![key]!.ToString().Replace("{course}", "ICS3U", StringComparison.Ordinal)
                .Replace("{file}", theCase["file"]?.ToString() ?? "", StringComparison.Ordinal);
            Assert.True(key == why.WordingKey && sentence == why.Message, $"{theCase["name"]}: {why.Message}");
            string onTheTrail = Replacing["wording"]![key == "couldNotReplace" ? key : "aFileIsOpen"]!.ToString();
            Assert.Equal(onTheTrail.Replace("{course}", "ICS3U", StringComparison.Ordinal), why.ForTheTrail);
            replayed++;
        }
        Assert.Equal(6, replayed);
    }

    private static List<ReferenceReplacer.OpenFile> OpenFilesOf(JsonNode theCase)
    {
        var hidden = new List<string>();
        if (theCase["hiddenOnWindows"] is { } marked)
        {
            foreach (JsonNode? path in marked.AsArray()) hidden.Add(path!.ToString());
        }
        var open = new List<ReferenceReplacer.OpenFile>();
        foreach (JsonNode? path in theCase["open"]!.AsArray())
        {
            string inside = path!.ToString();
            open.Add(new ReferenceReplacer.OpenFile(inside, hidden.Contains(inside)));
        }
        return open;
    }

    /// <summary>A file Windows hides by its attribute, or by its folder's, is found and never named.</summary>
    [Theory]
    [InlineData("Media/Thumbs.db", "Media/Thumbs.db", FileAttributes.Hidden)]
    [InlineData("Media/desktop.ini", "Media/desktop.ini", FileAttributes.System)]
    [InlineData("Kept/Notes.docx", "Kept", FileAttributes.Hidden)]
    public void AnOpenFileWindowsHidesIsNeverNamed(string inside, string marked, FileAttributes attribute)
    {
        TheOldCourseAndTheNewOne();
        AddAFile(inside);
        ReferenceLock.Clear(Place);
        string hides = Path.Combine(Place, marked.Replace('/', '\\'));
        File.SetAttributes(hides, File.GetAttributes(hides) | attribute);
        ReferenceLock.Lock(Place);
        using FileStream held = OpenAsWordDoes(inside);
        List<ReferenceReplacer.OpenFile> open = ReferenceReplacer.OpenFilesIn(Place);
        Assert.Equal(new ReferenceReplacer.OpenFile(inside, true), Assert.Single(open));
        Assert.Equal(ReferenceReplaceWording.AFileIsOpen("ICS3U"), ReferenceReplacer.WhyWhenInUse("ICS3U", open).Message);
    }

    /// <summary>The built website in an older course's folder is no part of the course.</summary>
    [Fact]
    public void AnOpenFileOfTheBuiltWebsiteIsNotLookedFor()
    {
        TheOldCourseAndTheNewOne();
        AddAFile(".merged_output/section1/index.html");
        using FileStream held = OpenAsWordDoes(".merged_output/section1/index.html");
        Assert.Empty(ReferenceReplacer.OpenFilesIn(Place));
    }

    /// <summary>Found by a sharing violation though the file is locked, and only while it is open.</summary>
    [Fact]
    public void AnOpenFileOfALockedCourseIsFound()
    {
        TheOldCourseAndTheNewOne();
        AddAFile("section1/Unit 2 Handout.docx");
        Assert.Empty(ReferenceReplacer.OpenFilesIn(Place));
        using (OpenAsWordDoes("section1/Unit 2 Handout.docx"))
            Assert.Equal(new ReferenceReplacer.OpenFile("section1/Unit 2 Handout.docx", false), Assert.Single(ReferenceReplacer.OpenFilesIn(Place)));
        Assert.Empty(ReferenceReplacer.OpenFilesIn(Place));
    }

    /// <summary>Every <c>openFolder</c> case, with the folder and the file really open.</summary>
    [Fact]
    public void AnOpenFolderIsSaidAsTheContractSays()
    {
        int replayed = 0;
        foreach (JsonNode? theCase in Replacing["openFolder"]!["cases"]!.AsArray())
        {
            ANewWorkingFolder();
            TheOldCourseAndTheNewOne();
            string name = theCase!["name"]!.ToString(), key = theCase["said"]!.ToString();
            string? openFolder = theCase["openFolder"]?.ToString(), openFile = theCase["openFile"]?.ToString();
            if (openFolder is { Length: > 0 }) AddAFile(openFolder + "/Something.md");
            if (openFile is not null) AddAFile(openFile);
            UndoRefusalKind kind = theCase["refused"]!.ToString() switch
            {
                "inUse" => UndoRefusalKind.FileIsInUse,
                "anotherCause" => UndoRefusalKind.CannotTellNow,
                var other => throw new Xunit.Sdk.XunitException($"{name}: a refusal this test does not know, {other}"),
            };
            using FileSystemWatcher? window = openFolder is null ? null : ShownAsFileExplorerDoes(openFolder);
            using FileStream? held = openFile is null ? null : OpenAsWordDoes(openFile);
            ReferenceReplacer.NotReplaced why = ReferenceReplacer.WhyRefused("ICS3U", Place,
                new UndoStepRefusedException(new UndoRefusal(kind, "courses/" + Old) { AccessDenied = true }, "refused"));
            string sentence = Replacing["wording"]![key]!.ToString().Replace("{course}", "ICS3U", StringComparison.Ordinal)
                .Replace("{file}", Path.GetFileName(openFile ?? ""), StringComparison.Ordinal);
            Assert.True(key == why.WordingKey && sentence == why.Message, $"{name}: {why.Message}");
            replayed++;
        }
        Assert.Equal(6, replayed);
    }

    /// <summary>A folder open the way File Explorer has one it shows: watched for changes, everything shared.</summary>
    private FileSystemWatcher ShownAsFileExplorerDoes(string inside) =>
        new(Path.Combine(Place, inside.Replace('/', '\\'))) { EnableRaisingEvents = true };

    /// <summary>
    /// The invariant, end to end: with no file open, a folder shown in a
    /// window or stood in by a terminal refuses the swap by itself; the old
    /// course is as it was, the teacher reads why, and once it is closed the
    /// same replace goes through.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AReplaceRefusedForAnOpenFolderSaysSoAndGoesThroughOnceItIsClosed(bool aTerminal)
    {
        TheOldCourseAndTheNewOne();
        ReferenceReplacer.NotReplaced refused;
        using (IDisposable holder = aTerminal ? new Terminal(Path.Combine(Place, "section1")) : ShownAsFileExplorerDoes("section1"))
        {
            refused = Assert.Throws<ReferenceReplacer.NotReplaced>(() => Replace(World(List())));
        }
        Assert.Equal("folderIsOpen", refused.WordingKey);
        Assert.Equal(ReferenceReplaceWording.FolderIsOpen("ICS3U"), refused.Message);
        Assert.Equal("# Old\n", PageAtThePlace());
        Assert.False(Directory.Exists(Staging));
        Assert.Contains(ReferenceReplaceWording.FolderIsOpen("ICS3U"), Trail());

        WriteCourse(Staging, "# New\n");
        ReferenceLock.Lock(Staging);
        Replace(World(List()));
        Assert.Equal("# New\n", PageAtThePlace());
    }

    /// <summary>A Command Prompt standing in a folder, until it is disposed.</summary>
    private sealed class Terminal : IDisposable
    {
        private readonly System.Diagnostics.Process _prompt;

        public Terminal(string folder)
        {
            _prompt = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/d /c \"echo ready& set /p x=\"")
            {
                WorkingDirectory = folder,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
            })!;
            // Its first line: it is up, and stands in the folder.
            Assert.Equal("ready", _prompt.StandardOutput.ReadLine());
        }

        public void Dispose()
        {
            _prompt.StandardInput.Close();   // ends its wait for a line
            _prompt.WaitForExit();
            _prompt.Dispose();
        }
    }

    /// <summary>The door says the file's name; neither the replace's line nor the door's carries it.</summary>
    [Fact]
    public void TheTrailNeverNamesTheOpenFile()
    {
        TheOldCourseAndTheNewOne();
        ReferenceStaging.Remove(Staging);
        AddAFile("section1/Unit 2 Handout.docx");
        string live = Path.Combine(Courses, "ICS3U");
        WriteCourse(live, "# New\n", reference: false);
        var course = new Course("ICS3U", live, CourseConfiguration.Load(Path.Combine(live, "course_config.json")));
        ReferenceCopier.NotMade refused;
        using (OpenAsWordDoes("section1/Unit 2 Handout.docx"))
        {
            refused = Assert.Throws<ReferenceCopier.NotMade>(() => ReferenceCopier.KeepACopyReplacing(course, new ReferenceReplacer.Answer.Replace(Old), 2025,
                Courses, [new ReferenceCourse.Shelved("ICS3U", 2025, Old)], World(List())));
        }
        Assert.Equal(ReferenceReplaceWording.FileIsOpen("ICS3U", "Unit 2 Handout.docx"), refused.Message);
        Assert.Contains("could not replace " + Old, Trail());
        Assert.Contains("could not keep a copy of ICS3U", Trail());
        Assert.Contains(ReferenceReplaceWording.AFileIsOpen("ICS3U"), Trail());
        Assert.DoesNotContain("Handout", Trail());
        Assert.Equal("# Old\n", PageAtThePlace());
    }

    /// <summary>
    /// The invariant, end to end: one step, a pair held by the backup; Undo
    /// puts the old course back and Redo replaces again, each locked, the
    /// backup in Backups throughout and the group unchanged.
    /// </summary>
    [Fact]
    public void AReplaceIsOneStepUndoneAndRedoneWithTheBackupKept()
    {
        TheOldCourseAndTheNewOne();
        UndoForThisProcess list = List();
        ReferenceReplacer.Replaced replaced = Replace(World(list));

        Assert.Equal("# New\n", PageAtThePlace());
        Assert.True(ThePageIsLocked());
        JsonObject step = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder))["step"]!.AsObject();
        JsonArray ops = step["ops"]!.AsArray();
        Assert.Equal(2, ops.Count);
        Assert.Equal("removeTree", ops[0]!["kind"]!.ToString());
        Assert.Equal("createTree", ops[1]!["kind"]!.ToString());
        Assert.Equal("courses/_backups/" + Old + "/" + replaced.BackupFileName, ops[0]!["heldBy"]!["zip"]!.ToString());
        Assert.Null(ops[1]!["heldBy"]);

        Assert.Equal(UndoOutcomeKind.Undone, Move(list, backward: true));
        Assert.Equal("# Old\n", PageAtThePlace());
        Assert.True(ThePageIsLocked());
        Assert.Equal(replaced.BackupFileName, Assert.Single(BackupsMade()));

        Assert.Equal(UndoOutcomeKind.Redone, Move(list, backward: false));
        Assert.Equal("# New\n", PageAtThePlace());
        Assert.True(ThePageIsLocked());
        Assert.Equal(replaced.BackupFileName, Assert.Single(BackupsMade()));
    }

    /// <summary>The group a teacher put it in is by folder name, so the new course stands in it.</summary>
    [Fact]
    public void TheNewCourseStandsInTheOldOnesGroup()
    {
        TheOldCourseAndTheNewOne();
        const string shelf = "{\"groups\":[{\"id\":\"g1\",\"name\":\"Grade 11\"}],\"placements\":{\"ICS3U-2025\":\"g1\"}}";
        File.WriteAllText(ReferenceShelfStore.FilePath(Courses), shelf);
        string expected = ReferenceReplacer.GroupLabelOf(ReferenceReplacer.CourseOnTheShelf(Old, Courses)!, Courses);
        Assert.Equal(expected, Replace(World(List())).Group);
        Assert.Equal(shelf, File.ReadAllText(ReferenceShelfStore.FilePath(Courses)));
    }

    /// <summary>A test's stop stands for a dead process: nothing tidied by the act, and recovery leaves one whole course.</summary>
    [Fact]
    public void AStopAfterTheSwapIsSettledToTheNewCourse()
    {
        TheOldCourseAndTheNewOne();
        UndoForThisProcess list = List();
        var door = new UndoDoor(list.Journal, list.Maintainers, seams: new UndoSeams { StopsHere = (at, _) => at == "afterTheLastSwap" }, trail: list.Trail);
        Assert.Throws<UndoStepStoppedByATestException>(() => Replace(World(list, door)));
        var gone = new UndoJournal(ListFolder, TimeProvider.System, _ => false, step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System), memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero);
        gone.WithLock(writer => { UndoRecovery.Run(writer, gone, true, false, null, null, null); });
        Assert.Equal("# New\n", PageAtThePlace());
        var folders = new List<string>();
        foreach (string folder in Directory.EnumerateDirectories(Courses)) folders.Add(Path.GetFileName(folder));
        Assert.Equal(new[] { ".internal", Old, "_backups" }, folders.Order(StringComparer.Ordinal));
    }

    // ---- Functions: a replace that did not finish ----------------------------------

    [Fact]
    public void ALeftoverIsSettledAsTheContractSays()
    {
        int replayed = 0;
        foreach (JsonNode? theCase in Replacing["sweepCases"]!["cases"]!.AsArray())
        {
            ANewWorkingFolder();
            string name = theCase!["name"]!.ToString();
            string aside = Path.Combine(Courses, ReferenceReplacer.AsidePrefix + Old);
            string backup = theCase["backup"]!.ToString();
            if (backup != "none")
            {
                WriteCourse(Place, "# Old\n");
                string zip = CourseArchiver.BackUpCourse(ReferenceReplacer.CourseOnTheShelf(Old, Courses)!, Courses, new BackupOccasion.BeforeAnAction());
                if (backup == "doesNotHoldIt") File.WriteAllText(zip, "not a zip");
                Directory.Delete(Place, recursive: true);
            }
            foreach (JsonNode? folder in theCase["before"]!.AsArray())
            {
                string full = Path.Combine(Courses, folder!.ToString());
                WriteCourse(full, full == Place ? "# New\n" : "# Old\n");
            }
            if (Directory.Exists(aside)) ReferenceLock.Lock(aside);
            ReferenceStaging.Claim? claim = theCase["someoneIsReplacingIt"]!.GetValue<bool>()
                ? ReferenceStaging.TryClaim(Courses, Old, "", removeLeftover: _ => true, create: _ => (ReferenceStaging.CreateAnswer.Made, null)) : null;

            ReferenceReplacer.SettleLeftovers(Courses);
            if (claim is null) ReferenceStaging.SweepLeftovers(Courses);

            var after = new List<string>();
            foreach (string folder in Directory.EnumerateDirectories(Courses))
            {
                string folderName = Path.GetFileName(folder);
                if (folderName is not (".internal" or "_backups")) after.Add(folderName);
            }
            JsonNode expect = theCase["expect"]!;
            var expected = expect["after"]!.AsArray().Select(folder => folder!.ToString()).Order(StringComparer.Ordinal);
            Assert.True(expected.SequenceEqual(after.Order(StringComparer.Ordinal)), $"{name}: {string.Join(", ", after)}");
            Assert.True(expect["theOldCourseIsBack"]!.GetValue<bool>() == (Directory.Exists(Place) && PageAtThePlace() == "# Old\n"), name);
            bool said = Trail().Contains("reference shelf — a replace of it did not finish", StringComparison.Ordinal)
                        || Trail().Contains("left by a replace — the backup", StringComparison.Ordinal);
            bool expectsTheLine = expect["trail"]!.AsArray().Any(line => line!.ToString() == "unfinished replace of a reference course put right");
            Assert.True(expectsTheLine == said, $"{name}: {Trail()}");
            ReferenceStaging.ForgetEveryClaimForTesting();
            replayed++;
        }
        Assert.Equal(6, replayed);
    }

    /// <summary>What a swap had renamed to go and could not finish deleting is finished, locks and all.</summary>
    [Fact]
    public void AFinishedTakeOutIsDeletedAtTheNextReading()
    {
        string gone = Path.Combine(Courses, "." + Old + ".plantoir-undo-7-apply-0-gone");
        WriteCourse(gone, "# Old\n");
        ReferenceLock.Lock(gone);
        ReferenceReplacer.SettleLeftovers(Courses);
        Assert.True(Directory.Exists(gone), "a whole course deleted before the courses are listed, with the window waiting");
        ReferenceReplacer.FinishTakeOuts(Courses);
        Assert.False(Directory.Exists(gone));
        string reload = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "ViewModels", "WorkspaceViewModel.cs"));
        Assert.Matches(@"_ = Task\.Run\(\(\) =>\s*\{\s*try \{ ReferenceReplacer\.FinishTakeOuts\(", reload);
        Assert.DoesNotContain("replace", Trail());
    }
}

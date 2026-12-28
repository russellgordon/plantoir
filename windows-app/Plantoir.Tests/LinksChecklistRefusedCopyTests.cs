using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #912 G (Russell's ruling of 2026-12-12, round 9): when the links checklist's Publish cannot
/// save its safety copy, it publishes nothing, writes no page, record or Undo step, and the
/// teacher reads the one ruled message (222.2, <see cref="BackupStopped"/>), with the file in
/// use when there is one; never the system's words. A copy is refused through the
/// real door with #912 W13a's store seam (<see cref="CourseArchiver.StoreForTesting"/>),
/// cleared in tear-down. Laid out on <c>shared-rules.json</c> → <c>linksChecklist.publishCases</c>'
/// case iv-b, as <see cref="UndoLinksChecklistStepTests"/> lays it out.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class LinksChecklistRefusedCopyTests : IDisposable
{
    // MARK: - Stored properties

    private const string Course = "ICS3U";
    private const string AnsweredPath = "courses/ICS3U/.publish_state/section1.links-checklist-answered.json";
    private const string KeptPath = "courses/ICS3U/.publish_state/section1.later-classes-kept.json";
    private const string Title = "ICS3U could not be backed up, so nothing was changed.";
    private const string WhatToDo = "Make sure your working folder is available and has free space, then try again.";

    /// <summary>The words the refusing store's system error carries: they must reach the trail only.</summary>
    private const string SystemWords = "disk said no";

    /// <summary>The words of an error that is not the store's own: they must never reach the teacher.</summary>
    private const string RawWords = "raw words";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-links-checklist-refused-copy-");
    private readonly JsonObject _case;
    private readonly Dictionary<string, string> _pages;
    private readonly Dictionary<string, byte[]> _pagesBefore = new(StringComparer.Ordinal);
    private FileStream? _held;

    // MARK: - Computed properties

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string CourseDirectory => Path.Combine(Folder, "courses", Course);
    private string Answered => UndoDoor.FullPath(Folder, AnsweredPath);
    private string Kept => UndoDoor.FullPath(Folder, KeptPath);
    private string Picture => Path.Combine(CourseDirectory, "Media", "graph.png");
    private string BackupsOfTheCourse => CourseArchiver.BackupsDirectory(Path.Combine(Folder, "courses"), Course);

    // MARK: - Initializer

    public LinksChecklistRefusedCopyTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "trail.txt"));
        Directory.CreateDirectory(CourseDirectory);
        File.WriteAllText(Path.Combine(Folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), "# marker");
        File.WriteAllText(Path.Combine(CourseDirectory, "course_config.json"), $$"""
            { "course_code": "{{Course}}", "course_name": "A course", "deploy_target": "netlify",
              "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [],
              "section_numbers": [1] }
            """);
        JsonObject? found = null;
        foreach (JsonNode? publishCase in ContractLoader.LoadJson("shared-rules.json")!["linksChecklist"]!["publishCases"]!.AsArray())
        {
            if (publishCase!["name"]!.ToString().StartsWith("iv-b.", StringComparison.Ordinal)) found = publishCase.AsObject();
        }
        _case = found!;
        _pages = Lay(_case["pages"]!.AsArray());
        File.WriteAllText(Path.Combine(CourseDirectory, "section1", "index.md"),
            "---\npublish: true\n---\n## Most Recent Class\n\n![[Unit 1, Day 1]]\n");
        Directory.CreateDirectory(Path.GetDirectoryName(Picture)!);
        File.WriteAllBytes(Picture, new byte[] { 1, 2, 3, 4, 5 });
        foreach (KeyValuePair<string, string> page in _pages) _pagesBefore[page.Key] = File.ReadAllBytes(page.Value);
    }

    // MARK: - Functions: tear-down

    public void Dispose()
    {
        CourseArchiver.StoreForTesting.Value = null;
        _held?.Dispose();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); }
        catch { }
    }

    // MARK: - Functions: the tests

    /// <summary>Test 1 (red on the base: the store's problem escapes): a refused copy says the ruled message, never the system's words. MUST FAIL with "Nothing was changed: The backup could not be saved. Try again."</summary>
    [Fact]
    public void APublishWhoseCopyIsRefusedSaysTheRuledMessage()
    {
        var history = new UndoHistory();
        AssistWorkspace workspace = Open(history);
        LinksChecklistSheet sheet = Sheet(workspace);
        RefuseEveryCopy();

        AssistRefusal refusal = Assert.Throws<AssistRefusal>(() => workspace.PublishAndRemember(sheet));

        TheRuledMessage(refusal);
        Assert.DoesNotContain(SystemWords, refusal.ForTheTeacher, StringComparison.Ordinal);
    }

    /// <summary>Test 2 (a guard for the writing half: the copy is made before anything is written today too): after a refused copy every page is byte for byte as before, no answered record, no later-classes record, no Undo step.</summary>
    [Fact]
    public void NothingIsWrittenWhenTheCopyIsRefused()
    {
        var history = new UndoHistory();
        AssistWorkspace workspace = Open(history);
        LinksChecklistSheet sheet = Sheet(workspace);
        RefuseEveryCopy();

        Assert.ThrowsAny<Exception>(() => workspace.PublishAndRemember(sheet));

        foreach (KeyValuePair<string, string> page in _pages)
        {
            Assert.True(_pagesBefore[page.Key].AsSpan().SequenceEqual(File.ReadAllBytes(page.Value)), page.Key);
        }
        Assert.False(File.Exists(Answered), "an answered record was written");
        Assert.False(File.Exists(Kept), "a later-classes record was written");
        Assert.Empty(history.Entries);
        Assert.Empty(ZipsOfTheCourse());
    }

    /// <summary>Try Again after a page that could not be saved uses the copy the stopped press saved (#1068).</summary>
    [Fact]
    public void TryAgainSavesNoSecondCopy()
    {
        AssistWorkspace workspace = Open(new UndoHistory());
        LinksChecklistSheet sheet = Sheet(workspace);
        var held = new List<FileStream>();
        try
        {
            foreach (string page in _pages.Values) held.Add(new FileStream(page, FileMode.Open, FileAccess.Read, FileShare.Read));
            AssistRefusal refusal = Assert.Throws<AssistRefusal>(() => workspace.PublishAndRemember(sheet));
            Assert.NotNull(refusal.SaveStopped);
        }
        finally
        {
            foreach (FileStream page in held) page.Dispose();
        }
        Assert.Single(ZipsOfTheCourse());

        workspace.IsTryingAgain = true;
        workspace.PublishAndRemember(sheet);

        Assert.Equal((1, true), Assert.Single(SaveThatStoppedTests.RefusalsBy("aPageInUse")));
        Assert.Single(ZipsOfTheCourse());
    }

    /// <summary>
    /// Stopped because another change was still being made, as often as the
    /// contract says: that copy does not hold the other change, so Try Again
    /// saves a new one in its place. MUST FAIL with the first used again, or left.
    /// </summary>
    [Fact]
    public void OneCopyBelongsToAPressHoweverOftenItIsRefused()
    {
        (int times, bool theFirstOne) = SaveThatStoppedTests.RefusalsBy("anotherChange").MaxBy(refusal => refusal.Times);
        Assert.Equal(2, times);
        string? first = null;
        AssistWorkspace workspace = Open(new UndoHistory());
        LinksChecklistSheet sheet = Sheet(workspace);
        UndoForThisProcess list = workspace.UndoList!;
        Directory.CreateDirectory(Path.GetDirectoryName(list.Journal.LockPath)!);
        using (UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
        {
            for (int attempt = 1; attempt <= times; attempt++)
            {
                workspace.IsTryingAgain = attempt > 1;
                AssistRefusal refusal = Assert.Throws<AssistRefusal>(() => workspace.PublishAndRemember(sheet));
                Assert.True(refusal.SaveStopped is { IsForAnotherChange: true });
                string now = Assert.Single(ZipsOfTheCourse());
                first ??= now;
                Assert.Equal(attempt == 1, now == first);
            }
        }

        workspace.IsTryingAgain = true;   // as the sheet's Try Again says
        workspace.PublishAndRemember(sheet);

        Assert.Equal(theFirstOne, Assert.Single(ZipsOfTheCourse()) == first);
    }

    /// <summary>
    /// Test 3 (red on the base): a failure that is not the store's own says the same message,
    /// and its words appear nowhere. The store turns every error inside its copy into
    /// its own problem, so this reaches <c>PublishAndRemember</c> another real way: making the
    /// store itself fails (the seam's factory throws), before the store's own catch can see it.
    /// </summary>
    [Fact]
    public void AnUnrecognisedFailureSaysTheRuledMessage()
    {
        AssistWorkspace workspace = Open(new UndoHistory());
        LinksChecklistSheet sheet = Sheet(workspace);
        Func<string, SharedMediaStore> failsToMakeTheStore = (string coursesDirectory) => throw new InvalidOperationException(RawWords);
        CourseArchiver.StoreForTesting.Value = failsToMakeTheStore;

        AssistRefusal refusal = Assert.Throws<AssistRefusal>(() => workspace.PublishAndRemember(sheet));

        TheRuledMessage(refusal);
        Assert.DoesNotContain(RawWords, refusal.ForTheTeacher, StringComparison.Ordinal);
    }

    /// <summary>
    /// Test 6: a picture another program holds is named in the "In use" row, with what to do
    /// about it. MUST FAIL with the row left out.
    /// </summary>
    [Fact]
    public void APictureInUseIsNamedInTheRow()
    {
        AssistWorkspace workspace = Open(new UndoHistory(), new Photos());
        LinksChecklistSheet sheet = Sheet(workspace);
        _held = new FileStream(Picture, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        AssistRefusal refusal;
        using (HeldFiles.PausingWith(_ => { }))
            refusal = Assert.Throws<AssistRefusal>(() => workspace.PublishAndRemember(sheet));

        BackupStopped stopped = Assert.IsType<BackupStopped>(refusal.BackupStopped);
        Assert.Equal(Title, stopped.Title);
        FactsQuestionRow row = Assert.Single(stopped.Rows);
        Assert.Equal(("In use", "graph.png, by Photos"), (row.Label, row.Value));
        Assert.Equal(BackupStopped.CloseThatFile, stopped.Sentence);
    }

    /// <summary>Test 4 (a guard): a refused copy is not remembered, so once the refusal is cleared Try Again on the same workspace saves a copy and publishes.</summary>
    [Fact]
    public void ThePublishAfterARefusedCopyCopiesAgain()
    {
        AssistWorkspace workspace = Open(new UndoHistory());
        LinksChecklistSheet sheet = Sheet(workspace);
        RefuseEveryCopy();
        Assert.ThrowsAny<Exception>(() => workspace.PublishAndRemember(sheet));
        CourseArchiver.StoreForTesting.Value = null;

        workspace.IsTryingAgain = true;   // as the sheet's Try Again says
        workspace.PublishAndRemember(Sheet(workspace));

        Assert.Single(ZipsOfTheCourse());
        Assert.True(File.Exists(Answered), "the second Publish did not publish");
    }

    /// <summary>
    /// #1079's rider (sweep of integration 9, item 1; the mac's pm-8 saves
    /// <c>BackupOccasion.menu(sectionNumber:inMenu: .section)</c>): the checklist's Publish
    /// saves the Section menu's kind of copy, never the assistant's, and the activity record
    /// says the Section menu backed the course up. Red on the base (an assistant copy).
    /// </summary>
    [Fact]
    public void APublishSavesTheSectionMenusKindOfCopy()
    {
        AssistWorkspace workspace = Open(new UndoHistory());

        workspace.PublishAndRemember(Sheet(workspace));

        List<string> zips = ZipsOfTheCourse();
        Assert.Single(zips);
        string suffix = new BackupMaker.Menu(1, SubjectMenuLayout.Menu.Section).NameSuffix;
        Assert.Contains(suffix, zips[0], StringComparison.Ordinal);
        Assert.DoesNotContain(new BackupMaker.Assistant(1).NameSuffix, zips[0], StringComparison.Ordinal);
        string trail = File.ReadAllText(Path.Combine(_root, "trail.txt"));
        Assert.Contains("the Section menu backed up the course as " + zips[0], trail, StringComparison.Ordinal);
        Assert.DoesNotContain("assistant backed up the course", trail, StringComparison.Ordinal);
    }

    /// <summary>Test 5 (a guard): the checklist's Publish runs inside the <c>try</c> whose <c>catch (AssistRefusal refusal)</c> returns what stopped it, or <c>refusal.ForTheTeacher</c>, which the caller shows.</summary>
    [Fact]
    public void TheChecklistShowsTheRefusal()
    {
        string file = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "LinksChecklistDialog.cs");
        string code = UndoWriterScanTests.WithoutComments(File.ReadAllText(file), "Plantoir/Views/LinksChecklistDialog.cs");
        int publish = code.IndexOf("Task.Run(() => workspace.PublishAndRemember(sheet)", StringComparison.Ordinal);
        Assert.True(publish >= 0, "the checklist no longer publishes in Task.Run: this test is out of date");
        int tryAt = code.LastIndexOf("try {", publish, StringComparison.Ordinal);
        Assert.True(tryAt >= 0, "no try before the checklist's Publish");
        string between = code.Substring(tryAt, publish - tryAt);
        Assert.DoesNotContain("}", between, StringComparison.Ordinal);
        const string catchLine = "catch (AssistRefusal refusal)";
        int caught = code.IndexOf(catchLine, publish, StringComparison.Ordinal);
        Assert.True(caught > publish, "no catch of the refusal after the checklist's Publish");
        string afterPublish = code.Substring(publish, caught - publish);
        int closing = 0;
        foreach (char letter in afterPublish)
        {
            if (letter == '}') closing += 1;
        }
        Assert.Equal(1, closing);
        Assert.Contains("refusal.SaveStopped is not null || refusal.BackupStopped is not null || refusal.LeftPartWay is not null", code[caught..], StringComparison.Ordinal);
        Assert.Contains("return (isSaidInTheSheet ? null : new LinksChecklistSaid(refusal.ForTheTeacher), refusal.SaveStopped, refusal.BackupStopped, refusal.LeftPartWay);", code[caught..], StringComparison.Ordinal);
    }

    // MARK: - Functions: helpers

    /// <summary>The message of ruling 222.2, with no row, and no file of it called a page that could not be saved.</summary>
    private static void TheRuledMessage(AssistRefusal refusal)
    {
        BackupStopped stopped = Assert.IsType<BackupStopped>(refusal.BackupStopped);
        Assert.Equal(Title, stopped.Title);
        Assert.Equal(WhatToDo, stopped.Sentence);
        Assert.Empty(stopped.Rows);
        Assert.Null(refusal.SaveStopped);
        Assert.Equal(Title + "\n\n" + WhatToDo, refusal.ForTheTeacher);
    }

    /// <summary>Windows names Photos as the program holding any file.</summary>
    private sealed class Photos : IProgramUsingAFile
    {
        public FileHolders WhoHolds(string fullPath) => new(FileHoldersKind.OneName, "Photos");
    }

    /// <summary>Every copy through the door is refused by the store, as the system ending a copy part way does.</summary>
    private static void RefuseEveryCopy()
    {
        var hooks = new SharedMediaStore.Hooks
        {
            Reached = (SharedMediaStore.WritePoint point) =>
            {
                if (point == SharedMediaStore.WritePoint.PendingWritten) throw new IOException(SystemWords);
            },
        };
        CourseArchiver.StoreForTesting.Value = (string coursesDirectory) => new SharedMediaStore(coursesDirectory, hooks: hooks);
    }

    private UndoForThisProcess List() => new(ListFolder, null);

    /// <summary>The window's workspace for the sheet, as the checklist makes it; today is before both classes.</summary>
    private AssistWorkspace Open(UndoHistory history, IProgramUsingAFile? programs = null) =>
        new(Folder, new FakeLauncher(), undo: history)
        {
            Surface = AssistSurface.LocalWindow,
            UndoList = List(),
            ProgramsOfATest = programs,
            Today = () => new DateOnly(2026, 9, 1),
        };

    /// <summary>The sheet opened on the case's offer, ticked as the case ticks it.</summary>
    private LinksChecklistSheet Sheet(AssistWorkspace workspace)
    {
        var rows = new List<LinksChecklistRow>();
        foreach (JsonNode? row in _case["offer"]!.AsArray())
        {
            var dependsOn = new List<string>();
            foreach (JsonNode? place in row!["dependsOn"] as JsonArray ?? new JsonArray()) dependsOn.Add(place!.ToString());
            rows.Add(new LinksChecklistRow(row["place"]!.ToString(), row["group"]!.ToString(), row["ticked"]!.GetValue<bool>(), dependsOn,
                Path.GetFileName(row["place"]!.ToString()), row["date"]?.ToString(), row["why"]?.ToString(), row["firstUsedIn"]?.ToString()));
        }
        LinksChecklistSheet sheet = workspace.OpenLinksChecklist(new LinksChecklistOffer(Course, 1, "build-1", rows));
        var ticked = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonNode? place in _case["tick"]!.AsArray()) ticked.Add(LinksChecklist.Key(place!.ToString()));
        foreach (LinksChecklistRow row in sheet.Rows) sheet.Ticks[LinksChecklist.Key(row.Place)] = ticked.Contains(LinksChecklist.Key(row.Place));
        return sheet;
    }

    private Dictionary<string, string> Lay(JsonArray pages)
    {
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonNode? page in pages)
        {
            string title = page!["title"]!.ToString();
            bool isClass = page["kind"]!.ToString() == "class";
            bool visible = page["visible"]!.GetValue<bool>();
            string date = page["date"]?.ToString() ?? "2026-02-01";
            string links = "";
            foreach (JsonNode? link in page["links"] as JsonArray ?? new JsonArray()) links += $"\nSee [[{link}]].\n";
            string path = isClass
                ? Path.Combine(CourseDirectory, "section1", "All Classes", title + ".md")
                : Path.Combine(CourseDirectory, "Concepts", title + ".md");
            string front = isClass
                ? $"publish: {(visible ? "true" : "false")}\ncreated: {date}T07:00:00.000-0400"
                : $"publishForSection1: {(visible ? "true" : "false")}\ncreatedSection1: {date}T07:00:00.000-0400";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, $"---\n{front}\n---\nA sentence.\n{links}");
            paths[title] = path;
        }
        return paths;
    }

    private List<string> ZipsOfTheCourse()
    {
        var zips = new List<string>();
        if (!Directory.Exists(BackupsOfTheCourse)) return zips;
        foreach (string zip in Directory.EnumerateFiles(BackupsOfTheCourse, "*.zip"))
        {
            zips.Add(Path.GetFileName(zip));
        }
        return zips;
    }
}

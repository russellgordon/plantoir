using System.Text;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// The way back for a whole assistant conversation: one section, put back to
/// how it was when the chat started, from the copy the first change saved.
///
/// <para>The tests that matter are the ones about what is NOT touched — the
/// other section, and the shared pages' words — and the one about the copy
/// still being there after six changes, which is the hazard that made this a
/// two-part change rather than a button.</para>
/// </summary>
public sealed class SectionRestoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(),
        "plantoir-restore-" + Guid.NewGuid().ToString("N"));
    private readonly FakeLauncher _launcher = new();

    private string CoursesDir => Path.Combine(_folder, "courses");
    private string CourseDir => Path.Combine(CoursesDir, "ICS3U");

    public SectionRestoreTests()
    {
        Directory.CreateDirectory(Path.Combine(CourseDir, "section1", "All Classes"));
        Directory.CreateDirectory(Path.Combine(CourseDir, "section2", "All Classes"));
        Directory.CreateDirectory(Path.Combine(CourseDir, "Notes"));
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        File.WriteAllText(Path.Combine(CourseDir, "course_config.json"),
            """
            {
              "course_code": "ICS3U",
              "course_name": "Computer Science",
              "num_sections": 2,
              "shared_folders": ["Notes"],
              "per_section_folders": ["All Classes"],
              "per_section_files": [],
              "section_numbers": [1, 2],
              "unit_word": "Unit"
            }
            """);
        Page(1, "Unit 1, Day 1", "---\ntitle: Unit 1, Day 1\ncreated: 2026-09-08\npublish: true\n---\nOriginal one.\n");
        Page(2, "Unit 1, Day 1", "---\ntitle: Unit 1, Day 1\ncreated: 2026-09-08\npublish: true\n---\nOriginal two.\n");
        File.WriteAllText(Shared,
            "---\ntitle: Syllabus\npublishForSection1: false\npublishForSection2: false\n---\nThe syllabus.\n");
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private string PagePath(int section, string title) =>
        Path.Combine(CourseDir, "section" + section, "All Classes", title + ".md");
    private void Page(int section, string title, string text) => File.WriteAllText(PagePath(section, title), text);
    private string Shared => Path.Combine(CourseDir, "Notes", "Syllabus.md");

    private Course Course() => new AssistWorkspace(_folder, _launcher).Course("ICS3U");

    private BackupItem BackUp()
    {
        string path = CourseArchiver.BackUpCourse(Course(), CoursesDir, new BackupOccasion.Assistant(1));
        return BackupItem.From(path, "ICS3U")!;
    }

    // ---- The promise in the third paragraph ---------------------------------

    [Fact]
    public void TheSectionGoesBackWhollyAndTheOtherSectionIsNotTouched()
    {
        var copy = BackUp();

        // The conversation, and the teacher in Obsidian, change section 1.
        Page(1, "Unit 1, Day 1", "---\ntitle: Unit 1, Day 1\ncreated: 2026-09-08\npublish: false\n---\nRewritten.\n");
        Page(1, "Unit 1, Day 2", "---\ntitle: Unit 1, Day 2\n---\nAdded since.\n");
        File.WriteAllText(Path.Combine(CourseDir, "section1", ".hidden"), "x");
        // Meanwhile section 2 is being marked.
        Page(2, "Unit 1, Day 1", "---\ntitle: Unit 1, Day 1\ncreated: 2026-09-08\npublish: true\n---\nMarked.\n");

        CourseRestorer.RestoreSection(1, copy, CoursesDir);

        Assert.EndsWith("Original one.\n", File.ReadAllText(PagePath(1, "Unit 1, Day 1")));
        Assert.False(File.Exists(PagePath(1, "Unit 1, Day 2")), "a page added since the conversation started is gone");
        Assert.False(File.Exists(Path.Combine(CourseDir, "section1", ".hidden")), "hidden files included");
        Assert.EndsWith("Marked.\n", File.ReadAllText(PagePath(2, "Unit 1, Day 1")));
    }

    [Fact]
    public void OnlyThisSectionsPerSectionKeysOnSharedPagesGoBack()
    {
        var copy = BackUp();
        File.WriteAllText(Shared,
            "---\ntitle: Syllabus (edited)\npublishForSection1: true\npublishForSection2: true\n---\nThe syllabus, edited.\n");

        CourseRestorer.RestoreSection(1, copy, CoursesDir);

        string after = File.ReadAllText(Shared);
        Assert.Contains("publishForSection1: false", after);
        Assert.Contains("publishForSection2: true", after);      // section 2's own publishing stays
        Assert.Contains("title: Syllabus (edited)", after);      // and so do the page's words
        Assert.EndsWith("The syllabus, edited.\n", after);
    }

    [Fact]
    public void AnUnreadableCopyLeavesTheSectionExactlyAsItIs()
    {
        var copy = BackUp();
        File.WriteAllText(copy.FilePath, "not a zip");
        Page(1, "Unit 1, Day 1", "---\ntitle: Unit 1, Day 1\n---\nChanged.\n");

        Assert.ThrowsAny<CourseRestorer.RestoreException>(() => CourseRestorer.RestoreSection(1, copy, CoursesDir));
        Assert.EndsWith("Changed.\n", File.ReadAllText(PagePath(1, "Unit 1, Day 1")));
    }

    /// <summary>
    /// #912 W8b (the mac's <c>testASectionUnpackThatFailsOtherwiseSaysItIsDamaged</c>): a section
    /// restored from a backup that will not unpack is said with the fixed reason, never the
    /// unpacker's own words or the backup's file.
    /// </summary>
    [Fact]
    public void ASectionRestoreOfAnUnreadableBackupSaysItIsDamaged()
    {
        const string plainTextName = "ICS3U_backup_2026-12-06_101500.zip";
        string shelf = CourseArchiver.BackupsDirectory(CoursesDir, "ICS3U");
        Directory.CreateDirectory(shelf);
        string plainText = Path.Combine(shelf, plainTextName);
        File.WriteAllText(plainText, "This is not a backup, only a few words of plain text.\n");
        string unpackerSaid = "";
        try { using var opened = System.IO.Compression.ZipFile.OpenRead(plainText); }
        catch (Exception error) { unpackerSaid = error.Message; }
        Assert.NotEqual("", unpackerSaid);
        var item = BackupItem.From(plainText, "ICS3U")!;

        // A backup that will not unpack, told apart by its type (#912 W9); its message is the archive's sentence.
        var refused = Assert.Throws<CourseRestorer.BackupWillNotUnpack>(() => CourseRestorer.RestoreSection(1, item, CoursesDir));

        Assert.Equal(CourseRestorer.ArchiveUnreadable(RestoreSwap.ReasonWhenTheUnpackerFails), refused.Message);
        Assert.DoesNotContain(unpackerSaid.Trim(), refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(plainTextName, refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("\\", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// #912 W9 (the mac's <c>problemWhenTheUnpackerFails</c>, full disk first; <c>CourseRestorerStagedTests</c>
    /// 801 to 824): a disk that fills while a section's backup is unpacked says the disk ran out of
    /// room, is not taken for a backup that will not unpack, and its alert is "Could not restore"
    /// over that sentence.
    /// </summary>
    [Fact]
    public void AFullDiskOnTheUnpackerIsStillTheDiskRunningOutOfRoom()
    {
        var copy = BackUp();
        var hooks = new CourseRestorer.SectionSwapHooks
        {
            Move = CourseRestorer.SectionSwapHooks.Real.Move,
            Reached = CourseRestorer.SectionSwapHooks.Real.Reached,
            UnpackedAnEntry = _ => throw new IOException(
                @"C:\Users\t\Teaching\courses\.internal\restoring\1\backup\ICS3U\a.md: There is not enough space on the disk.",
                unchecked((int)0x80070070)),
        };

        var refused = Assert.ThrowsAny<CourseRestorer.RestoreException>(() => CourseRestorer.RestoreSection(1, copy, CoursesDir, hooks));
        (string title, string message) = RestoreWholeCourseWording.AlertForARefusedRestore("ICS3U", refused);

        Assert.Equal(RestoreWholeCourseWording.RanOutOfSpace("ICS3U"), refused.Message);
        Assert.IsNotType<CourseRestorer.BackupWillNotUnpack>(refused);
        Assert.Equal(BackupProblemTitle.Restoring("ICS3U"), title);
        Assert.Equal(RestoreWholeCourseWording.RanOutOfSpace("ICS3U"), message);
    }

    // ---- Per-section keys, line by line -------------------------------------

    [Theory]
    [InlineData("---\na: 1\npublishForSection1: true\n---\nbody", "---\npublishForSection1: false\n---\n",
                "---\na: 1\npublishForSection1: false\n---\nbody")]                       // replaced
    [InlineData("---\na: 1\npublishForSection1: true\n---\nbody", "---\na: 1\n---\n",
                "---\na: 1\n---\nbody")]                                                  // a key the conversation added goes
    [InlineData("---\ncreatedSection2: 2026-09-08\n---\nbody", "---\npublishForSection1: false\n---\n",
                "---\ncreatedSection2: 2026-09-08\npublishForSection1: false\n---\nbody")] // placed after the last per-section key
    [InlineData("body only", "---\npublishForSection1: false\n---\n",
                "---\npublishForSection1: false\n---\nbody only")]                         // a page with no block gets one
    [InlineData("body only", "---\ntitle: x\n---\n", "body only")]                        // nothing to restore, nothing touched
    public void SettingPerSectionKeysMatchesTheMacLineForLine(string live, string backup, string expected)
    {
        Assert.Equal(expected, CourseRestorer.SettingPerSectionKeys(1, live, backup).Text);
    }

    // ---- The copy is saved once, and survives six changes -------------------

    [Fact]
    public async Task OneConversationSavesOneCopyHoweverManyChangesItMakes()
    {
        string original = File.ReadAllText(PagePath(1, "Unit 1, Day 1"));
        var workspace = new AssistWorkspace(_folder, _launcher, "ICS3U", new UndoHistory());
        for (int change = 0; change < 7; change++)   // odd, so it ends unpublished; more than MostBackupsKept
        {
            bool draft = change % 2 == 0;        // starts published, so the first change unpublishes
            var plan = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 1" }, draft: draft);
            var result = await workspace.Apply(plan, preview: false);
            Assert.True(result.Succeeded, result.Message);
        }

        string backups = CourseArchiver.BackupsDirectory(CoursesDir, "ICS3U");
        var saved = Directory.GetFiles(backups, "*.zip");
        Assert.Single(saved);
        Assert.Equal(saved[0], workspace.ConversationBackupPath);
        Assert.Contains("assistant-section1", Path.GetFileName(saved[0]));

        // And the copy is from BEFORE the first change: restoring it gives the
        // page back byte for byte, whatever seven edits did to its frontmatter.
        Assert.NotEqual(original, File.ReadAllText(PagePath(1, "Unit 1, Day 1")));
        AssistSectionRestore.Restore(workspace.ConversationBackupPath, "ICS3U", 1, CoursesDir);
        Assert.Equal(original, File.ReadAllText(PagePath(1, "Unit 1, Day 1")));
    }

    [Fact]
    public void TheRefusalsSayWhy()
    {
        var nothing = Assert.Throws<AssistSectionRestore.Problem>(
            () => AssistSectionRestore.Restore(null, "ICS3U", 1, CoursesDir));
        Assert.Equal(AssistSectionRestore.NothingToRestore, nothing.Message);

        var noFolder = Assert.Throws<AssistSectionRestore.Problem>(
            () => AssistSectionRestore.Restore(Path.Combine(_folder, "x.zip"), "ICS3U", 1, null));
        Assert.Equal(AssistSectionRestore.NoWorkingFolder, noFolder.Message);

        var unreadable = Assert.Throws<AssistSectionRestore.Problem>(
            () => AssistSectionRestore.Restore(Path.Combine(_folder, "gone.zip"), "ICS3U", 1, CoursesDir));
        Assert.Equal(AssistSectionRestore.UnreadableBackup("gone.zip"), unreadable.Message);
    }

    // ---- Rule 1 -------------------------------------------------------------

    [Fact]
    public void TheSentencesNameNoMachinery()
    {
        var said = new StringBuilder()
            .Append(AssistSectionRestore.BannerTitle(1)).Append(AssistSectionRestore.BannerDetail())
            .Append(AssistSectionRestore.ButtonTitle(1))
            .Append(AssistSectionRestore.DoneMessage("ICS3U", 1))
            .Append(AssistSectionRestore.NothingToRestore).Append(AssistSectionRestore.NoWorkingFolder)
            .ToString().ToLowerInvariant();
        foreach (string word in new[] { "toolchain", "script", "docker", "container", "zip", "backup file", "process" })
            Assert.DoesNotContain(word, said);
    }

    // ---- The shared cases (#177, #182, #186 via #308) -------------------------

    /// <summary>
    /// course-management.json → backups.restoringOneSectionsKeys, compared as
    /// BYTES, with whether the page must be counted as not put back.
    /// </summary>
    [Fact]
    public void EveryRestoringOneSectionsKeysCaseIsFollowed()
    {
        var cases = ContractLoader.LoadJson("course-management.json")["backups"]!["restoringOneSectionsKeys"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 6, $"{cases.Count} restore cases; 6 were there on 2026-09-25.");
        var failures = new List<string>();
        foreach (var testCase in cases)
        {
            var (text, couldNotBePutBack) = CourseRestorer.SettingPerSectionKeys(
                testCase!["section"]!.GetValue<int>(), testCase["live"]!.ToString(), testCase["backup"]!.ToString());
            if (text != testCase["after"]!.ToString()
                || couldNotBePutBack != testCase["expectCouldNotBePutBack"]!.GetValue<bool>())
                failures.Add($"{testCase["name"]}: got {text.Replace("\n", "\\n")} (not put back: {couldNotBePutBack})");
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    /// <summary>
    /// #177: a restore reaches the pages the build reads — a <c>----</c> fence,
    /// and a blank line before the fence, which the restored page DROPS, as
    /// the mac's does (Russell, 2026-10-01; bundle 2 had kept it). The shared
    /// case is in <c>restoringOneSectionsKeys</c>.
    /// </summary>
    [Theory]
    [InlineData("----\ntitle: x\npublishForSection1: true\n----\nbody", "----\ntitle: x\npublishForSection1: false\n----\nbody")]
    [InlineData("\n---\ntitle: x\npublishForSection1: true\n---\nbody", "---\ntitle: x\npublishForSection1: false\n---\nbody")]
    [InlineData("\n\n---\ntitle: x\npublishForSection1: true\n---\nbody", "---\ntitle: x\npublishForSection1: false\n---\nbody")]
    public void ARestoreReachesAPageTheBuildReads(string live, string expected)
    {
        Assert.Equal(expected, CourseRestorer.SettingPerSectionKeys(1, live, "---\npublishForSection1: false\n---\n").Text);
    }

    [Fact]
    public void TheDoneMessageCountsThePagesNotPutBack()
    {
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!;
        Assert.Equal(wording["sharedPageWhoseSettingCouldNotBePutBack"]!.ToString(),
            AssistWording.SharedPageWhoseSettingCouldNotBePutBack("{section}"));
        Assert.Equal(wording["sharedPagesWhoseSettingsCouldNotBePutBack"]!.ToString(),
            AssistWording.SharedPagesWhoseSettingsCouldNotBePutBack(2, "{section}"));
        Assert.EndsWith(AssistWording.SharedPagesWhoseSettingsCouldNotBePutBack(3, "1") + " " + AssistSectionRestore.EditUndoTakesItBack,
            AssistSectionRestore.DoneMessage("ICS3U", 1, 3));
        Assert.Equal("left the settings of 1 page as they were while putting the section back: no room at the top for a new setting",
            Plantoir.Core.Scripting.ActivityTrail.PageSettingsLeftAsTheyWereLine("putting the section back", 1));
    }

    /// <summary>
    /// 873-8b (review 2a, LOW 2), the assistant window's route: a left-out <c>.git</c> whose
    /// file the test holds open, so the keep beside the backups moves
    /// <c>node_modules</c> and not it, then a throw inside the list's lock (the
    /// per-section keys step, the hold let go first): the set-aside copy stays
    /// in staging with the <c>.git</c> that did not move.
    /// </summary>
    [Fact]
    public void AThrowInsideTheLockAfterAPartLeftOutKeepKeepsTheCopyWithTheGitThatDidNotMove()
    {
        using var fixture = new SectionSwapFixture();
        fixture.Write("a.md", "as backed up");
        var backup = fixture.BackUp();
        fixture.Write("a.md", "changed since");
        fixture.Write(Path.Combine(".git", "HEAD"), "ref: main");
        fixture.Write(Path.Combine("node_modules", "x", "index.js"), "module");
        FileStream? held = null;
        var hooks = new CourseRestorer.SectionSwapHooks
        {
            Move = CourseRestorer.MoveEntry,
            Reached = point =>
            {
                if (point == CourseRestorer.SwapPoint.SetAside)
                {
                    string head = Path.Combine(fixture.AsideFoldersInStaging().Single(), "section2", ".git", "HEAD");
                    held = new FileStream(head, FileMode.Open, FileAccess.Read, FileShare.Read);
                }
                if (point == CourseRestorer.SwapPoint.PerSectionKeysPutBack)
                {
                    held?.Dispose();
                    throw new IOException("the per-section keys could not be written");
                }
            },
        };
        try
        {
            Assert.Throws<IOException>(() => CourseRestorer.RestoreSectionSayingWhatWasKept(2, backup, fixture.CoursesDir, Plantoir.Core.Undo.UndoListForARestore.OfThisProcess(fixture.CoursesDir), hooks));
        }
        finally { held?.Dispose(); }

        string aside = fixture.AsideFoldersInStaging().Single();
        Assert.Equal("ref: main", File.ReadAllText(Path.Combine(aside, "section2", ".git", "HEAD")));
        Assert.False(Directory.Exists(Path.Combine(aside, "section2", "node_modules")), "node_modules did not move");
    }

    // ---- a small backup, section by section (#912 W10, the mac's 785b-6c) ----

    /// <summary>
    /// #912 W10 (the mac's <c>testTheAssistantWindowRestoresASectionFromASmallBackup</c>): the assistant
    /// window's section restore (<c>AssistSectionRestore</c> → <see cref="CourseRestorer.RestoreSectionSayingWhatWasKept"/>,
    /// given the item directly, since <c>BackupItem.From</c> lists no small backup until W11) gives the same
    /// outcome from a small backup as from its whole twin, and never touches the course's Media. A guard,
    /// green on the base.
    /// </summary>
    [Fact]
    public void TheAssistantWindowRestoresASectionFromASmallBackup()
    {
        using var sections = new SectionSwapFixture();
        var twins = new SmallSectionBackupTwins(sections);

        var fromTheWhole = twins.RestoredByTheWindow(twins.Whole);
        var fromTheSmall = twins.RestoredByTheWindow(twins.Small);

        Assert.Equal(fromTheWhole.Put.PagesNotPutBack, fromTheSmall.Put.PagesNotPutBack);
        Assert.Equal(fromTheWhole.Put.LeftOutFoldersKeptAt, fromTheSmall.Put.LeftOutFoldersKeptAt);
        Assert.Equal(fromTheWhole.Put.LeftOutFoldersKept, fromTheSmall.Put.LeftOutFoldersKept);
        SmallSectionBackupTwins.AssertSameFiles(fromTheSmall.Course, fromTheWhole.Course);
        twins.AssertTheSectionIsTheBackupsAndMediaIsLive(fromTheSmall.Course, "the small backup");
        twins.AssertTheSectionIsTheBackupsAndMediaIsLive(fromTheWhole.Course, "the whole backup");
    }

    /// <summary>
    /// #912 W10 (the mac's 785b-6c: no section door calls the store): a source read of every section
    /// door. None of <c>CourseRestorer.cs</c>'s section functions, <c>OneSectionRestore.cs</c>,
    /// <c>MenuSectionRestore.cs</c> or <c>AssistSectionRestore.cs</c> names the picture store. A guard,
    /// green on the base.
    /// </summary>
    [Fact]
    public void NoSectionDoorCallsTheStore()
    {
        string core = Path.Combine(RepositoryRoot(), "windows-app", "Plantoir.Core");
        string restorer = File.ReadAllText(Path.Combine(core, "Models", "CourseRestorer.cs"));
        var doors = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["OneSectionRestore.cs"] = File.ReadAllText(Path.Combine(core, "Models", "OneSectionRestore.cs")),
            ["MenuSectionRestore.cs"] = File.ReadAllText(Path.Combine(core, "Models", "MenuSectionRestore.cs")),
            ["AssistSectionRestore.cs"] = File.ReadAllText(Path.Combine(core, "Assist", "AssistSectionRestore.cs")),
        };
        string[] sectionFunctions =
        [
            "internal static SectionPutBack RestoreSectionSayingWhatWasKept(",
            "internal static OneSectionRestore.Outcome RestoreSectionFromTheMenu(",
            "private sealed class RestoreStaging",
            // #949 S3: an archived section's unpack and move in (Extract's work) are these two now.
            "private static void RestoreAsOneStep(",
            // #1257: it returns what the teacher is told of a whole course's materials (a section: null).
            "private static MaterialsNews? MakeTheRestore(",
            "internal static string PayloadIn(",
        ];
        foreach (string start in sectionFunctions)
        {
            int at = restorer.IndexOf(start, StringComparison.Ordinal);
            Assert.True(at >= 0, "CourseRestorer.cs no longer holds " + start);
            doors["CourseRestorer.cs " + start] = BodyFrom(restorer, at);
        }
        Assert.True(restorer.Contains("SwapSectionHoldingTheList(", StringComparison.Ordinal));
        doors["CourseRestorer.cs SwapSectionHoldingTheList"] = BodyFrom(restorer, restorer.IndexOf("SwapSectionHoldingTheList(int", StringComparison.Ordinal));

        foreach (var (door, text) in doors)
        {
            Assert.False(text.Contains("SharedMediaStore", StringComparison.Ordinal), door + " names SharedMediaStore");
            Assert.False(text.Contains("SharedMediaRestore", StringComparison.Ordinal), door + " names SharedMediaRestore");
        }
    }

    /// <summary>The text from <paramref name="at"/> to the end of the first balanced brace block after it.</summary>
    private static string BodyFrom(string text, int at)
    {
        Assert.True(at >= 0, "a section function was not found");
        int open = text.IndexOf('{', at);
        int depth = 0;
        for (int index = open; index < text.Length; index++)
        {
            if (text[index] == '{') depth++;
            else if (text[index] == '}' && --depth == 0) return text.Substring(at, index + 1 - at);
        }
        return text.Substring(at);
    }

    private static string RepositoryRoot()
    {
        string? folder = AppContext.BaseDirectory;
        while (folder is not null && !File.Exists(Path.Combine(folder, "Dockerfile"))) folder = Path.GetDirectoryName(folder);
        Assert.NotNull(folder);
        return folder!;
    }
}

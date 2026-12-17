using System.Security.AccessControl;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// <c>contracts/course-management.json</c> → <c>backups.restoreOneSection</c>
/// (#911), run from the JSON: every sentence Windows says is the template
/// filled in, and the list of a section's files outside its folder is the
/// contract's, path, kind and treatment.
/// </summary>
public sealed class OneSectionRestoreContractTests
{
    private static JsonNode Rule => ContractLoader.LoadJson("course-management.json")["backups"]!["restoreOneSection"]!;

    private static string Template(string key) => Rule["wording"]![key]!.GetValue<string>();

    private static string Filled(string key, int section, string? code = null, string? reason = null, string? kept = null,
                                 string? madeBy = null, string? when = null, int? count = null) =>
        Template(key).Replace("{N}", section.ToString(System.Globalization.CultureInfo.InvariantCulture))
                     .Replace("{CODE}", code ?? "{CODE}")
                     .Replace("{REASON}", reason ?? "{REASON}")
                     .Replace("{KEPT}", kept ?? "{KEPT}")
                     .Replace("{MADE_BY}", madeBy ?? "{MADE_BY}")
                     .Replace("{WHEN}", when ?? "{WHEN}")
                     .Replace("{COUNT}", count?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "{COUNT}");

    // ---- step 3 and 4: the dialog's, the refusals' and the finished sentences ----

    [Fact]
    public void TheDialogsWordsAndTheRefusalsAreTheContractsTemplates()
    {
        Assert.Equal(Filled("title", 2, code: "ICS3U"), OneSectionRestoreWording.Title("ICS3U"));
        Assert.Equal(Filled("message", 2, madeBy: "before a change from the Section menu to Section 2", when: "November 21, 2026 at 3:15 AM"),
                     OneSectionRestoreWording.Message(2, "before a change from the Section menu to Section 2", "November 21, 2026 at 3:15 AM"));
        Assert.Equal(Filled("restoreSectionButton", 3), OneSectionRestoreWording.RestoreSectionButton(3));
        Assert.Equal(Template("restoreWholeCourseButton"), OneSectionRestoreWording.RestoreWholeCourseButton);
        Assert.Equal(Filled("doneTitle", 2, code: "ICS3U"), OneSectionRestoreWording.DoneTitle(2, "ICS3U"));
        Assert.Equal(Filled("notMadeForThisSection", 2), OneSectionRestoreWording.NotMadeForThisSection(2));
        Assert.Equal(Filled("foldersChanged", 2, code: "ICS3U"), OneSectionRestoreWording.FoldersChanged(2, "ICS3U"));
        Assert.Equal(Filled("namingChanged", 2, code: "ICS3U"), OneSectionRestoreWording.NamingChanged(2, "ICS3U"));
        Assert.Equal(Filled("busy", 2, code: "ICS3U"), OneSectionRestoreWording.Busy(2, "ICS3U"));
        Assert.Equal(Filled("sectionNotInCourse", 2, code: "ICS3U"), OneSectionRestoreWording.SectionNotInCourse(2, "ICS3U"));
        Assert.Equal(Filled("renameUnfinished", 2, code: "ICS3U"), OneSectionRestoreWording.RenameUnfinished(2, "ICS3U"));
    }

    /// <summary>
    /// <c>wording.doneJoin</c>: done, then each of hiddenSince, notPutBack,
    /// notSaved and websiteUnchanged that applies, in that order, each after a
    /// blank line; "One" for one, the count otherwise. Every combination of
    /// none, one and two of each count, with and without the website piece.
    /// </summary>
    [Fact]
    public void TheFinishedSentenceJoinsThePiecesAsDoneJoinSays()
    {
        Assert.Contains("two newlines", Template("doneJoin"));
        const string when = "November 21, 2026 at 3:15 AM";
        int combinations = 0;
        foreach (int hidden in new[] { 0, 1, 2 })
        foreach (int notPutBack in new[] { 0, 1, 3 })
        foreach (int notSaved in new[] { 0, 1, 4 })
        foreach (bool website in new[] { false, true })
        {
            var pieces = new List<string> { Filled("done", 2, when: when) };
            if (hidden > 0) pieces.Add(hidden == 1 ? Filled("hiddenSinceOne", 2) : Filled("hiddenSinceMany", 2, count: hidden));
            if (notPutBack > 0) pieces.Add(notPutBack == 1 ? Filled("notPutBackOne", 2) : Filled("notPutBackMany", 2, count: notPutBack));
            if (notSaved > 0) pieces.Add(notSaved == 1 ? Filled("notSavedOne", 2) : Filled("notSavedMany", 2, count: notSaved));
            if (website) pieces.Add(Filled("websiteUnchanged", 2));
            Assert.Equal(string.Join("\n\n", pieces),
                OneSectionRestoreWording.Done(2, when, new OneSectionRestore.Outcome(notPutBack, notSaved, hidden, website)));
            combinations++;
        }
        Assert.Equal(54, combinations);
    }

    [Fact]
    public void TheFoldersNeverPublishedAreTheContractsList()
    {
        var listed = ContractLoader.LoadJson("shared-rules.json")["geogebraFences"]!["files"]!["notPublished"]!["folders"]!.AsArray()
            .Select(folder => folder!.GetValue<string>()).ToList();
        Assert.Equal(listed, OneSectionRestore.FoldersNeverPublished);
        Assert.False(OneSectionRestore.IsPublishable(@"templates\Class.md"));
        Assert.False(OneSectionRestore.IsPublishable(@"Notes\.hidden\a.md"));
        Assert.True(OneSectionRestore.IsPublishable(@"Notes\private\a.md"), "only a TOP folder of those names is never published");
    }

    [Fact]
    public void TheStoppedAndLeftSentencesAreTheContractsTemplates()
    {
        Assert.Equal(Filled("leftAsItWas", 2, reason: "a file is open"), OneSectionRestoreWording.LeftAsItWas(2, "a file is open"));
        Assert.Equal(Filled("stoppedPartWay", 3, kept: @"courses\_backups\ICS3U\Section 3 before a restore 2026-11-21_031500"),
                     OneSectionRestoreWording.StoppedPartWay(3, @"courses\_backups\ICS3U\Section 3 before a restore 2026-11-21_031500"));
        Assert.Equal(Filled("stoppedPartWayNothingToOpen", 4), OneSectionRestoreWording.StoppedPartWayNothingToOpen(4));
        Assert.Equal(Template("stoppedPartWayArchived"), OneSectionRestoreWording.StoppedPartWayArchived);
    }

    [Fact]
    public void TheFilesOutsideTheSectionAreTheContractsList()
    {
        var listed = Rule["filesOutsideTheSection"]!.AsArray();
        Assert.Equal(listed.Count, OneSectionRestore.FilesOutsideTheSection.Count);
        for (int index = 0; index < listed.Count; index++)
        {
            var entry = listed[index]!;
            var ours = OneSectionRestore.FilesOutsideTheSection[index];
            Assert.Equal(entry["path"]!.GetValue<string>(), ours.PathTemplate);
            Assert.Equal(entry["folder"]!.GetValue<bool>(), ours.IsFolder);
            Assert.Equal(entry["treatment"]!.GetValue<string>(), JsonName(ours.Treatment));
        }
    }

    // ---- step 2: the offer rule and the naming rule, from the JSON ----------

    [Fact]
    public void EveryOfferCaseGivesTheContractsSection()
    {
        var cases = Rule["offerCases"]!.AsArray();
        Assert.Equal(8, cases.Count);
        foreach (var testCase in cases)
        {
            string name = testCase!["name"]!.GetValue<string>();
            int? makerSection = testCase["makerSection"]?.GetValue<int>();
            BackupMaker maker = testCase["maker"]!.GetValue<string>() switch
            {
                "menu" => new BackupMaker.Menu(makerSection!.Value, SubjectMenuLayout.Menu.Section),
                "assistant" => new BackupMaker.Assistant(makerSection!.Value),
                "teacher" => BackupMaker.DefaultTeacher,
                var other => throw new InvalidOperationException(name + ": a maker called " + other + " is not known here"),
            };
            int? offered = OneSectionRestore.OfferedSection(maker,
                testCase["sectionExistsNow"]!.GetValue<bool>(),
                testCase["keptForReference"]!.GetValue<bool>(),
                testCase["renameUnfinished"]!.GetValue<bool>(),
                testCase["backupHasTheSection"]!.GetValue<bool>(),
                testCase["namingSameAsNow"]!.GetValue<bool>());
            Assert.True(testCase["offered"]?.GetValue<int>() == offered, $"{name}: offered {offered?.ToString() ?? "null"}");
        }
    }

    [Fact]
    public void EveryNamingCaseFindsTheContractsDifference()
    {
        var cases = Rule["namingCases"]!.AsArray();
        Assert.Equal(12, cases.Count);
        foreach (var testCase in cases)
        {
            string name = testCase!["name"]!.GetValue<string>();
            var live = OneSectionRestore.Naming.Of(CourseConfiguration.FromBytes(System.Text.Encoding.UTF8.GetBytes(testCase["live"]!.ToJsonString())));
            var backup = OneSectionRestore.Naming.Of(CourseConfiguration.FromBytes(System.Text.Encoding.UTF8.GetBytes(testCase["backup"]!.ToJsonString())));
            var difference = live.DifferenceFromBackup(backup);
            string? expected = testCase["difference"]?.GetValue<string>();
            string? found = difference switch
            {
                OneSectionRestore.NamingDifference.ClassPages => "classPages",
                OneSectionRestore.NamingDifference.Folders => "folders",
                _ => null,
            };
            Assert.True(expected == found, $"{name}: {found ?? "null"}");
            Assert.Equal(testCase["same"]!.GetValue<bool>(), difference is null);
        }
    }

    [Fact]
    public void TheFactsAreReadFromTheZipsListingAndItsSettingsEntryAndAnUnreadableZipHoldsNothing()
    {
        using var fixture = new SectionSwapFixture();
        fixture.Write("a.md", "a");
        var backup = fixture.BackUp();

        var facts = OneSectionRestore.ReadFacts(backup.FilePath);
        Assert.Equal(new[] { 1, 2 }, facts.SectionsInside.OrderBy(number => number));
        Assert.NotNull(facts.Naming);
        Assert.Equal("Unit", facts.Naming!.Word);
        Assert.Equal(new[] { "Notes" }, facts.Naming.SharedFolders);

        string broken = Path.Combine(fixture.Folder, "broken.zip");
        File.WriteAllText(broken, "not a zip");
        var none = OneSectionRestore.ReadFacts(broken);
        Assert.Empty(none.SectionsInside);
        Assert.Null(none.Naming);
    }

    // ---- leftOutFolders (#873-3c, the mac's #909 and #911) -----------------

    /// <summary>Every <c>leftOutFoldersCases</c> row, by both routes.</summary>
    public static IEnumerable<object[]> LeftOutFoldersCaseRows()
    {
        foreach (var row in Rule["leftOutFoldersCases"]!.AsArray())
        {
            string name = row!["name"]!.GetValue<string>();
            yield return new object[] { name, "menu" };
            yield return new object[] { name, "assistant" };
        }
    }

    /// <summary>
    /// <c>leftOutFoldersCases</c> (the mac's <c>testEveryLeftOutFoldersCase</c>):
    /// a course with section1 and section2, each path of <c>files</c> written
    /// holding its own path, backed up as the Section menu does for Section 2,
    /// then Section 2 restored by <paramref name="route"/>. <c>kept</c> is
    /// every path in the one <c>notInTheArchive</c> folder, <c>inPlace</c>
    /// every path still where it was with its text, every other path in
    /// neither; the set-aside copy goes once all is kept.
    /// </summary>
    [Theory]
    [MemberData(nameof(LeftOutFoldersCaseRows))]
    public void EveryLeftOutFoldersCase(string name, string route)
    {
        JsonNode row = Rule["leftOutFoldersCases"]!.AsArray().First(found => found!["name"]!.GetValue<string>() == name)!;
        using var fixture = new SectionSwapFixture();
        fixture.Write("a.md", "as backed up");          // a backup holds no empty folder: the section needs a page
        List<string> files = Strings(row["files"]!);
        foreach (string path in files) WriteInCourse(fixture, path, path);
        var backup = fixture.BackUp(new BackupOccasion.Menu(2, SubjectMenuLayout.Menu.Section));

        if (route == "menu") CourseRestorer.RestoreSectionFromTheMenu(2, backup, fixture.CoursesDir);
        else CourseRestorer.RestoreSection(2, backup, fixture.CoursesDir);

        List<string> kept = KeptBesideTheBackups(fixture);
        var inPlace = new List<string>();
        foreach (string path in files)
        {
            string live = Path.Combine(fixture.CourseDir, path.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(live) && File.ReadAllText(live) == path) inPlace.Add(path);
        }
        Assert.Equal(Sorted(Strings(row["kept"]!)), Sorted(kept));
        Assert.Equal(Sorted(Strings(row["inPlace"]!)), Sorted(inPlace));
        Assert.Empty(fixture.AsideFoldersInStaging());
    }

    /// <summary><c>leftOutKeptOne</c> and <c>leftOutKeptMany</c> are the contract's templates, filled.</summary>
    [Fact]
    public void TheLeftOutKeptSentencesAreTheContractsTemplates()
    {
        string kept = "ICS3U not in the archive 2026-12-07 at 04.30.00";
        Assert.Equal(Template("leftOutKeptOne").Replace("{NAME}", "Unit 1/My App/.git").Replace("{KEPT}", kept),
                     OneSectionRestoreWording.LeftOutKeptOne("Unit 1/My App/.git", kept));
        Assert.Equal(Filled("leftOutKeptMany", 2, kept: kept, count: 6), OneSectionRestoreWording.LeftOutKeptMany(6, kept));
        Assert.Null(OneSectionRestoreWording.LeftOutKept([], "courses/_backups/ICS3U/" + kept));
    }

    /// <summary>Row 1 by the menu: the finished sentence ends with <c>leftOutKeptMany</c> after <c>doneJoin</c>'s blank line, naming the kept folder by its own name.</summary>
    [Fact]
    public void TheMenusFinishedSentenceEndsWithTheKeptFoldersAfterABlankLine()
    {
        JsonNode row = Rule["leftOutFoldersCases"]!.AsArray()[0]!;
        using var fixture = new SectionSwapFixture();
        fixture.Write("a.md", "as backed up");
        foreach (string path in Strings(row["files"]!)) WriteInCourse(fixture, path, path);
        var backup = fixture.BackUp(new BackupOccasion.Menu(2, SubjectMenuLayout.Menu.Section));

        var outcome = CourseRestorer.RestoreSectionFromTheMenu(2, backup, fixture.CoursesDir);

        string keptName = Path.GetFileName(KeptFolder(fixture));
        Assert.StartsWith(RestoreSwap.NotInTheArchiveName("ICS3U") + " ", keptName);
        string done = OneSectionRestoreWording.Done(2, "December 7, 2026 at 4:30 AM", outcome);
        Assert.EndsWith("\n\n" + Filled("leftOutKeptMany", 2, kept: keptName, count: 6), done);
    }

    /// <summary>One folder, deeper, by the assistant window: its own line is <c>leftOutKeptOne</c> with the path inside the section joined by <c>/</c>, and its frozen success sentence is unchanged.</summary>
    [Fact]
    public void TheAssistantsLineForOneFolderIsLeftOutKeptOne()
    {
        using var fixture = new SectionSwapFixture();
        fixture.Write("a.md", "as backed up");
        WriteInCourse(fixture, "section2/Unit 1/My App/.git/HEAD", "ref: main");
        var backup = fixture.BackUp(new BackupOccasion.Menu(2, SubjectMenuLayout.Menu.Section));

        var put = CourseRestorer.RestoreSectionSayingWhatWasKept(2, backup, fixture.CoursesDir, Plantoir.Core.Undo.UndoListForARestore.OfThisProcess(fixture.CoursesDir));

        string keptName = Path.GetFileName(KeptFolder(fixture));
        Assert.Equal(new[] { "Unit 1/My App/.git" }, put.LeftOutFoldersKept);
        Assert.Equal(Template("leftOutKeptOne").Replace("{NAME}", "Unit 1/My App/.git").Replace("{KEPT}", keptName),
                     OneSectionRestoreWording.LeftOutKept(put.LeftOutFoldersKept, put.LeftOutFoldersKeptAt));
        Assert.DoesNotContain("Backups leave out", Plantoir.Core.Assist.AssistSectionRestore.DoneMessage("ICS3U", 2, put.PagesNotPutBack));
    }

    /// <summary>
    /// Must-fail's refused-folder row: with <c>courses\_backups\ICS3U</c>
    /// refusing a new folder (a deny entry of AddSubdirectory for this
    /// account, removed in teardown), the section is the backup's, the
    /// set-aside copy stays in <c>courses\.internal\restoring\</c> with the
    /// left-out folder in it, and nothing is said about kept folders.
    /// </summary>
    [Fact]
    public void WhenTheKeptFolderIsRefusedTheCopyStaysInStagingAndNothingIsSaid()
    {
        using var fixture = new SectionSwapFixture();
        fixture.Write("a.md", "as backed up");
        WriteInCourse(fixture, "section2/.git/HEAD", "ref: main");
        var backup = fixture.BackUp(new BackupOccasion.Menu(2, SubjectMenuLayout.Menu.Section));
        fixture.Write("a.md", "changed since");
        string shelf = CourseArchiver.BackupsDirectory(fixture.CoursesDir, "ICS3U");
        OneSectionRestore.Outcome outcome;
        try
        {
            RestoreWholeCourseContractTests.Denies.Lay(shelf, FileSystemRights.CreateDirectories, InheritanceFlags.None, PropagationFlags.None);
            outcome = CourseRestorer.RestoreSectionFromTheMenu(2, backup, fixture.CoursesDir);
        }
        finally { RestoreWholeCourseContractTests.Denies.RemoveEvery(fixture.Folder); }

        Assert.Equal("as backed up", File.ReadAllText(Path.Combine(fixture.Section2, "a.md")));
        Assert.Null(outcome.LeftOutFoldersKeptAt);
        Assert.Empty(KeptBesideTheBackups(fixture));
        string aside = fixture.AsideFoldersInStaging().Single();
        Assert.Equal("ref: main", File.ReadAllText(Path.Combine(aside, "section2", ".git", "HEAD")));
        Assert.DoesNotContain("Backups leave out", OneSectionRestoreWording.Done(2, "December 7, 2026 at 4:30 AM", outcome));
    }

    private static List<string> Strings(JsonNode array)
    {
        var strings = new List<string>();
        foreach (var item in array.AsArray()) strings.Add(item!.GetValue<string>());
        return strings;
    }

    private static List<string> Sorted(List<string> paths)
    {
        var sorted = new List<string>(paths);
        sorted.Sort(StringComparer.Ordinal);
        return sorted;
    }

    private static void WriteInCourse(SectionSwapFixture fixture, string pathInsideTheCourse, string text)
    {
        string path = Path.Combine(fixture.CourseDir, pathInsideTheCourse.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>The folders beside the backups named <c>notInTheArchive</c>, filled, and a space.</summary>
    private static List<string> NotInTheArchiveFolders(SectionSwapFixture fixture)
    {
        var folders = new List<string>();
        string shelf = CourseArchiver.BackupsDirectory(fixture.CoursesDir, "ICS3U");
        if (!Directory.Exists(shelf)) return folders;
        string prefix = RestoreSwap.NotInTheArchiveName("ICS3U") + " ";
        foreach (string folder in Directory.GetDirectories(shelf))
            if (Path.GetFileName(folder).StartsWith(prefix, StringComparison.Ordinal)) folders.Add(folder);
        return folders;
    }

    private static string KeptFolder(SectionSwapFixture fixture) => NotInTheArchiveFolders(fixture).Single();

    /// <summary>Every file inside the one kept folder, as its path inside the course with <c>/</c>; none when there is no such folder.</summary>
    private static List<string> KeptBesideTheBackups(SectionSwapFixture fixture)
    {
        var kept = new List<string>();
        var folders = NotInTheArchiveFolders(fixture);
        Assert.True(folders.Count <= 1, "more than one kept folder");
        foreach (string folder in folders)
            foreach (string file in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
                kept.Add(Path.GetRelativePath(folder, file).Replace('\\', '/'));
        return kept;
    }

    private static string JsonName(OneSectionRestore.Treatment treatment) => treatment switch
    {
        OneSectionRestore.Treatment.FromTheBackup => "fromTheBackup",
        OneSectionRestore.Treatment.Discarded => "discarded",
        _ => "leftAsItIs",
    };

    // ---- a small backup, section by section (#912 W10, the mac's 785b-6c) ----

    /// <summary>
    /// #912 W10 (the mac's <c>testTheOfferReadsTheSameSectionsFromASmallBackup</c>): the offer's facts of a
    /// small backup are its whole twin's: the marker at the zip's root is neither a section nor the
    /// settings. With a third section in the course, still the same. A guard, green on the base.
    /// </summary>
    [Theory]
    [InlineData(false, new[] { 1, 2 })]
    [InlineData(true, new[] { 1, 2, 3 })]
    public void TheOfferReadsTheSameSectionsFromASmallBackup(bool thirdSection, int[] expected)
    {
        using var fixture = new SectionSwapFixture();
        var twins = new SmallSectionBackupTwins(fixture, thirdSection);

        var fromTheSmall = OneSectionRestore.ReadFacts(twins.Small.FilePath);
        var fromTheWhole = OneSectionRestore.ReadFacts(twins.Whole.FilePath);

        Assert.Equal(expected, fromTheWhole.SectionsInside.OrderBy(number => number));
        Assert.Equal(expected, fromTheSmall.SectionsInside.OrderBy(number => number));
        Assert.NotNull(fromTheSmall.Naming);
        Assert.NotNull(fromTheWhole.Naming);
        Assert.Equal(fromTheWhole.Naming!.Word, fromTheSmall.Naming!.Word);
        Assert.Equal(fromTheWhole.Naming.Scheme, fromTheSmall.Naming.Scheme);
        Assert.Equal(fromTheWhole.Naming.ClassFolder, fromTheSmall.Naming.ClassFolder);
        Assert.Equal(fromTheWhole.Naming.SharedFolders, fromTheSmall.Naming.SharedFolders);
        Assert.Equal(fromTheWhole.Naming.PerSectionFolders, fromTheSmall.Naming.PerSectionFolders);
    }
}

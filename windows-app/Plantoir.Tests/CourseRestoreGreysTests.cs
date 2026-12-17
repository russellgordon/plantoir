using Newtonsoft.Json.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Row = Plantoir.Core.Models.SubjectMenuRules.Row;
using Item = Plantoir.Core.Models.SubjectMenuRules.Item;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-37 (the Windows copy of the mac's u7-23; Round 16 ruling 1 and
/// Round 17): while a whole course is being restored from a backup
/// (<see cref="CourseActivity.CourseIsBeingRestored"/>), every item a Rename
/// Course of it greys is greyed, in every window, with
/// <c>undo.wording.restoreCourseUnderWayMenuReason</c> beneath; when the
/// restore ends, however it ends, they come back; nothing else greys. The
/// rider: a course rename's other reasons say the course's words, not the
/// Rename folder's. Round 23 number 4: the Unit word's Rename… is greyed while
/// the course is being renamed or restored.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class CourseRestoreGreysTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";
    private static readonly TimeSpan Deadline = TimeSpan.FromMinutes(2);
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-win-37-");
    private int _changes;

    // MARK: - Computed properties

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Workspace.CoursesDirectory(Folder);
    private string CourseFolder => Path.Combine(Courses, Code);
    private string Zip => Path.Combine(_root, "ICS3U backup.zip");

    // MARK: - Initializer

    public CourseRestoreGreysTests()
    {
        CourseActivity.Reset();
        CourseRestorer.WhileRestoringTheWholeCourse = null;
        CourseActivity.FolderRenameChanged += Counted;
        WriteCourse(CourseFolder, "LIVE");
        string then = Path.Combine(_root, "then", Code);
        WriteCourse(then, "BACKUP");
        CourseArchiver.ZipFolder(then, Zip);
    }

    // MARK: - Functions

    public void Dispose()
    {
        CourseRestorer.WhileRestoringTheWholeCourse = null;
        CourseActivity.FolderRenameChanged -= Counted;
        CourseActivity.Reset();
        try { CourseRestorer.DeleteTree(_root); } catch { }
    }

    private void Counted() => Interlocked.Increment(ref _changes);

    private static string Wording(string key) =>
        ContractLoader.LoadJson("shared-rules.json")["undo"]!["wording"]![key]!.ToString();

    private static string Restoring => Wording("restoreCourseUnderWayMenuReason");

    private static string WindowsSource(params string[] parts)
    {
        var all = new List<string> { ContractLoader.RepositoryRoot, "windows-app" };
        foreach (string part in parts) all.Add(part);
        return File.ReadAllText(Path.Combine(all.ToArray()));
    }

    private static void WriteCourse(string folder, string tag)
    {
        Directory.CreateDirectory(Path.Combine(folder, "section1"));
        File.WriteAllText(Path.Combine(folder, "course_config.json"), $"{{\"course_code\": \"{Code}\", \"tag\": \"{tag}\"}}");
        File.WriteAllText(Path.Combine(folder, "index.md"), tag + " front page\n");
        File.WriteAllText(Path.Combine(folder, "section1", "index.md"), tag + " section\n");
    }

    /// <summary>What the menus enable on <paramref name="row"/> of a course, with the facts the windows read for the hold.</summary>
    private IReadOnlySet<Item> EnabledOn(Row row, string code = Code) =>
        SubjectMenuRules.Enabled(new SubjectMenuRules.Situation
        {
            HasFolder = true,
            Row = row,
            StructuralHold = CourseActivity.StructuralHoldOn(row, Folder, code),
            FolderRenameUnderWay = CourseActivity.FolderRenameUnderWayOn(row, Folder, code),
            HasStartOfYearUndo = true,
            HasLinksOffer = true,
        });

    /// <summary>The items a Rename Course greys on each row (Win-27's list), each paired with its row.</summary>
    private static List<(Row Row, Item Item)> WhatARenameGreys() => new()
    {
        (Row.Course, Item.Rename),
        (Row.Course, Item.AddSection),
        (Row.Course, Item.CopyAPage),
        (Row.Section, Item.Rename),
        (Row.Section, Item.AddSection),
        (Row.Section, Item.CopyAPage),
        (Row.Section, Item.GetReadyForTheStartOfTheYear),
        (Row.Section, Item.UndoGettingReady),
        (Row.Section, Item.PublishPagesLinksLeadTo),
        (Row.Backup, Item.RestoreFromBackup),
        (Row.Archived, Item.RestoreFromArchive),
    };

    /// <summary>Each item of <see cref="WhatARenameGreys"/> that is enabled now.</summary>
    private List<string> EnabledOfWhatARenameGreys(string code = Code)
    {
        var enabled = new List<string>();
        foreach (var (row, item) in WhatARenameGreys())
        {
            if (EnabledOn(row, code).Contains(item)) enabled.Add($"{row}.{item}");
        }
        return enabled;
    }

    private Course TheCourse() =>
        new(Code, CourseFolder, CourseConfiguration.Load(Path.Combine(CourseFolder, "course_config.json")));

    private async Task<RestoreSwap.Restored> RestoreAsync()
    {
        var item = new BackupItem(Code, DateTime.Now, Zip);
        return await CourseRestorer.RestoreWholeCourse(item, TheCourse(), Courses);
    }

    // 1. The words: the contract's, by key.

    [Fact]
    public void TheRestoresReasonIsTheContractsOwnByKey()
    {
        Assert.Equal(Restoring, SpecialNames.RestoreCourseUnderWayMenuReason);
        Assert.Equal("Available once the course restore has finished", Restoring);
    }

    // 2. While a restore holds the course: every item greyed, the reason the restore's.

    [Fact]
    public void EveryItemARenameGreysIsGreyedWhileTheCourseIsRestored()
    {
        Assert.Equal(WhatARenameGreys().Count, EnabledOfWhatARenameGreys().Count);
        using (CourseActivity.BeginRestore(Folder, Code))
        {
            Assert.Empty(EnabledOfWhatARenameGreys());
            Assert.True(CourseActivity.LongChangeIsUnderWay(Folder, Code));
        }
        Assert.Equal(WhatARenameGreys().Count, EnabledOfWhatARenameGreys().Count);
        Assert.False(CourseActivity.LongChangeIsUnderWay(Folder, Code));
    }

    [Fact]
    public void TheReasonBeneathEachIsTheRestoresWhileTheCourseIsRestored()
    {
        using (CourseActivity.BeginRestore(Folder, Code))
        {
            Assert.Equal(Restoring, CourseActivity.BusyReason(Folder, Code));
            Assert.Equal(Restoring, CourseActivity.CopyAPageWaits(Folder, Code));
            Assert.Equal(Restoring, CourseActivity.StartOfYearGroupWaits(Folder, Code));
            Assert.Equal(Restoring, CourseActivity.LongChangeMenuReason(Folder, Code));
            Assert.NotEqual(Wording("renameCourseUnderWayMenuReason"), CourseActivity.BusyReason(Folder, Code));
        }
        Assert.Null(CourseActivity.BusyReason(Folder, Code));
        Assert.Null(CourseActivity.LongChangeMenuReason(Folder, Code));
    }

    [Fact]
    public void ARenameIsSaidBeforeTheRestoreAndTheRestoreBeforeABuild()
    {
        using var publish = CourseActivity.BeginPublish(Folder, Code, 1);
        Assert.Equal(CourseActivity.AvailableOnceDeployCompleted, CourseActivity.BusyReason(Folder, Code));
        using (CourseActivity.BeginRestore(Folder, Code))
        {
            Assert.Equal(Restoring, CourseActivity.BusyReason(Folder, Code));
            var claim = CourseActivity.BeginFolderRename(Folder, Code);
            Assert.NotNull(claim);
            try { Assert.Equal(Wording("renameFolderUnderWayMenuReason"), CourseActivity.BusyReason(Folder, Code)); }
            finally { CourseActivity.EndFolderRename(claim!); }
        }
    }

    [Fact]
    public void AnotherCoursesItemsAreLeftAlone()
    {
        using (CourseActivity.BeginRestore(Folder, "ICS4U"))
        {
            Assert.Equal(WhatARenameGreys().Count, EnabledOfWhatARenameGreys().Count);
            Assert.Null(CourseActivity.BusyReason(Folder, Code));
        }
    }

    [Fact]
    public void ARestoreGreysNothingARenameDoesNotGrey()
    {
        var free = EnabledOn(Row.Course);
        var section = EnabledOn(Row.Section);
        using (CourseActivity.BeginRestore(Folder, Code))
        {
            var held = EnabledOn(Row.Course);
            var heldSection = EnabledOn(Row.Section);
            var greyed = new HashSet<Item>(free);
            greyed.ExceptWith(held);
            greyed.UnionWith(new HashSet<Item>(section).Except(heldSection));
            var allowed = new HashSet<Item>();
            foreach (var (_, item) in WhatARenameGreys()) allowed.Add(item);
            greyed.ExceptWith(allowed);
            Assert.Empty(greyed);
        }
    }

    // 3. The places that are not menu items.

    [Fact]
    public void TheSectionButtonsAndSaveSayTheRestoresReason()
    {
        string? held;
        using (CourseActivity.BeginRestore(Folder, Code))
            held = CourseActivity.LongChangeMenuReason(Folder, Code);
        Assert.Equal(Restoring, SectionButtons.GreyedReason(null, renamingAFolder: true, held));
        var deploy = SectionButtons.Deploy(deployUnderWay: false, building: false, notReady: null, renamingAFolder: true, copying: false, courseCode: Code, heldReason: held);
        Assert.False(deploy.Enabled);
        Assert.Equal(Restoring, deploy.Tip);
        var preview = SectionButtons.Preview(running: false, busy: false, building: false, notReady: null, renamingAFolder: true, copying: false, courseCode: Code, heldReason: held);
        Assert.False(preview.Enabled);
        Assert.Equal(Restoring, preview.HelpText);

        var config = CourseConfiguration.FromDictionary(new JObject { ["course_code"] = Code, ["course_name"] = "Intro", ["deploy_target"] = "netlify" });
        config.CourseName = "Intro to Computer Science";
        var state = SettingsSaveState.Decide(config, "", renamingAFolder: true, heldReason: held);
        Assert.False(state.SaveEnabled);
        Assert.Equal(Restoring, state.Sentence);
    }

    [Fact]
    public void TheViewsAskTheLongChangeNotTheRenameAlone()
    {
        string section = WindowsSource("Plantoir", "Views", "SectionDetailView.xaml.cs");
        Assert.Contains("CourseActivity.LongChangeMenuReason(renamingIn, _course.Code)", section);
        Assert.Contains("SectionButtons.Deploy(DeployIsUnderWay, building, notReady, renaming, copying || undoing, _course.Code, held)", section);
        Assert.Contains("SectionButtons.Preview(running, IsBusy, building, notReady, renaming, copying || undoing, _course.Code, held)", section);
        string settings = WindowsSource("Plantoir", "Views", "CourseSettingsView.xaml.cs");
        Assert.Contains("SettingsSaveState.Decide(Config, _window.Workspace.Settings.CloudflareAccountId ?? \"\", held is not null, held)", settings);
    }

    [Fact]
    public void TheAssistantsRestoreSectionWaitsWhileTheCourseIsRestored()
    {
        Assert.False(AssistSectionRestore.WaitsForARename(Code, Courses));
        using (CourseActivity.BeginRestore(Folder, Code))
            Assert.True(AssistSectionRestore.WaitsForARename(Code, Courses));
        Assert.False(AssistSectionRestore.WaitsForARename(Code, Courses));
    }

    [Fact]
    public void AnOpenCopyAPageSaysTheRestoreOfItsSource()
    {
        var source = TheCourse();
        var destination = new Course("ICS4U", Path.Combine(Courses, "ICS4U"), CourseConfiguration.FromDictionary(new JObject { ["course_code"] = "ICS4U" }));
        using (CourseActivity.BeginRestore(Folder, Code))
            Assert.Equal(Restoring, CoursePageCopy.WhyCopyWaits(Folder, source, 1, 1, destination));
    }

    // 4. Every ending of a restore ends the greying, with a notice each way.

    [Fact]
    public void BeginningAndEndingARestoreEachRaiseTheNotice()
    {
        var restore = CourseActivity.BeginRestore(Folder, Code);
        Assert.Equal(1, _changes);
        restore.Dispose();
        Assert.Equal(2, _changes);
        restore.Dispose();
        Assert.Equal(2, _changes);
    }

    [Fact]
    public async Task ARestoreThatFinishesGivesEverythingBack()
    {
        List<string>? during = null;
        CourseRestorer.WhileRestoringTheWholeCourse = () => during = EnabledOfWhatARenameGreys();
        await RestoreAsync();
        Assert.NotNull(during);
        Assert.Empty(during!);
        Assert.Equal(WhatARenameGreys().Count, EnabledOfWhatARenameGreys().Count);
        Assert.True(_changes >= 2);
    }

    [Fact]
    public async Task ARefusedRestoreGivesEverythingBack()
    {
        using var publish = CourseActivity.BeginPublish(Folder, Code, 1);
        List<string>? during = null;
        CourseRestorer.WhileRestoringTheWholeCourse = () => during = EnabledOfWhatARenameGreys();
        await Assert.ThrowsAnyAsync<Exception>(RestoreAsync);
        Assert.NotNull(during);
        Assert.Empty(during!);
        Assert.False(CourseActivity.CourseIsBeingRestored(Folder, Code));
        Assert.Equal(CourseActivity.AvailableOnceDeployCompleted, CourseActivity.BusyReason(Folder, Code));
        Assert.True(_changes >= 2);
    }

    [Fact]
    public async Task ARestoreThatFailsGivesEverythingBack()
    {
        CourseRestorer.WhileRestoringTheWholeCourse = () => throw new IOException("the disk went away");
        await Assert.ThrowsAnyAsync<Exception>(RestoreAsync);
        Assert.False(CourseActivity.CourseIsBeingRestored(Folder, Code));
        Assert.Equal(WhatARenameGreys().Count, EnabledOfWhatARenameGreys().Count);
        Assert.Null(CourseActivity.BusyReason(Folder, Code));
        Assert.True(_changes >= 2);
    }

    // 5. The rider: a course rename's other reasons say the course's words.

    [Fact]
    public void ACourseRenamesOtherReasonsSayTheCoursesWords()
    {
        string courseReason = Wording("renameCourseUnderWayMenuReason");
        string courseRefusal = Wording("renameCourseUnderWay").Replace("{course}", Code);
        using (CourseActivity.BeginCourseRename(Folder, Code, "ICS3X")!)
        {
            string? held = CourseActivity.LongChangeMenuReason(Folder, Code);
            Assert.Equal(courseReason, held);
            Assert.Equal(courseReason, SectionButtons.GreyedReason(null, renamingAFolder: true, held));
            var config = CourseConfiguration.FromDictionary(new JObject { ["course_code"] = Code, ["deploy_target"] = "netlify" });
            config.CourseName = "Renamed";
            Assert.Equal(courseReason, SettingsSaveState.Decide(config, "", renamingAFolder: true, heldReason: held).Sentence);
            Assert.Equal(courseRefusal, CourseRestorer.RefusalSentence(CourseRestorer.WholeCourseRefusal.FolderRenameUnderWay, Folder, Code));
            var refused = Assert.Throws<SpecialFolderRenamer.RenameException>(() =>
                SpecialFolderRenamer.RenameHoldingTheCourse(Folder, Code, _ => Task.FromResult<RenameOutcome>(null!)).GetAwaiter().GetResult());
            Assert.Equal(courseRefusal, refused.Message);
        }
    }

    [Fact]
    public void ARenameFolderStillSaysTheFoldersWords()
    {
        var claim = CourseActivity.BeginFolderRename(Folder, Code)!;
        try
        {
            string? held = CourseActivity.LongChangeMenuReason(Folder, Code);
            Assert.Equal(Wording("renameFolderUnderWayMenuReason"), SectionButtons.GreyedReason(null, renamingAFolder: true, held));
            Assert.Equal(Wording("renameFolderUnderWay").Replace("{course}", Code),
                CourseRestorer.RefusalSentence(CourseRestorer.WholeCourseRefusal.FolderRenameUnderWay, Folder, Code));
        }
        finally { CourseActivity.EndFolderRename(claim); }
    }

    // 6. Round 23 number 4: the Unit word's Rename… while the course is renamed or restored.

    [Fact]
    public void TheUnitWordsRenameWaitsForARenameOrARestoreOfTheCourse()
    {
        Assert.Null(CourseActivity.UnitWordRenameWaits(Folder, Code));
        using (CourseActivity.BeginRestore(Folder, Code))
            Assert.Equal(Restoring, CourseActivity.UnitWordRenameWaits(Folder, Code));
        using (CourseActivity.BeginCourseRename(Folder, Code, "ICS3X")!)
            Assert.Equal(Wording("renameCourseUnderWayMenuReason"), CourseActivity.UnitWordRenameWaits(Folder, Code));
        Assert.Null(CourseActivity.UnitWordRenameWaits(Folder, Code));
        using (CourseActivity.BeginRestore(Folder, "ICS4U"))
            Assert.Null(CourseActivity.UnitWordRenameWaits(Folder, Code));
    }

    [Fact]
    public void TheUnitWordsRenameButtonIsGreyedWithItsReasonBeneath()
    {
        string settings = WindowsSource("Plantoir", "Views", "CourseSettingsView.xaml.cs");
        Assert.Contains("CourseActivity.UnitWordRenameWaits(", settings);
        Assert.Contains("_renameUnitWordButton.IsEnabled = waits is null", settings);
        Assert.Contains("_renameUnitWordWaits.Text = waits ?? \"\"", settings);
        Assert.Contains("RefreshUnitWordButton();", settings);
    }
}

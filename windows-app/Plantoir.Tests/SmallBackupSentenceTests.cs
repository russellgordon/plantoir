using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// #912 W11b (the mac's 785b-5a-2): every sentence a teacher reads, or an
/// assistant speaking for one says, that names a backup by its file names it as
/// <c>course-management.json → backups.sharedMedia.shownNameCases</c> gives,
/// through <see cref="BackupItem.NameAsShown"/> applied inside each builder; the
/// activity trail keeps the real file name. A translation of the mac's
/// <c>SharedMediaContractTests</c> <c>testEverySentenceNamesASmallBackupAsItsWholeTwin</c>
/// and <c>testEveryShownNameCaseIsWhatTheContractSays</c>, and <c>StartOfYearTests</c>
/// <c>testTheAssistantIsToldASmallBackupsNameAsItsWholeTwin</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class SmallBackupSentenceTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";
    private const string SmallName = "ICS3U_backup_2026-12-06_101500_menu-section2_shared-media.zip";
    private const string WholeTwin = "ICS3U_backup_2026-12-06_101500_menu-section2.zip";

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-small-sentences").FullName;

    // MARK: - Computed properties

    private static JsonObject SharedMedia =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["sharedMedia"]!.AsObject();

    private string BackupsFolder => Path.Combine(_root, "work", "courses", "_backups", Code);

    // MARK: - Initializer

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // MARK: - Functions

    /// <summary>
    /// Every sentence builder that names a backup's file, each given the backup's
    /// file name (or its path, where the builder takes a path), named for the
    /// assertion messages. One list, so a builder added here is held by test 1.
    /// </summary>
    private List<(string Builder, string Sentence)> EverySentenceNaming(string fileName)
    {
        string path = Path.Combine(BackupsFolder, fileName);
        string Fill(string template) => StartOfYearWording.Fill(template,
            ("course", Code), ("section", "2"), ("pages", "“Unit 1, Day 2”"), ("backup", fileName), ("when", fileName));
        return new List<(string, string)>
        {
            ("AssistWording.BackedUpCourse", AssistWording.BackedUpCourse(Code, fileName)),
            ("AssistSectionRestore.UnreadableBackup", AssistSectionRestore.UnreadableBackup(fileName)),
            ("StartOfYearWording.TakeThisBack", Fill(StartOfYearWording.TakeThisBack)),
            ("StartOfYearWording.WriteFailed", Fill(StartOfYearWording.WriteFailed)),
            ("StartOfYearWording.RestoreOffer", Fill(StartOfYearWording.RestoreOffer)),
            ("ClassChangeWording.OtherClassesMoved", ClassChangeWording.OtherClassesMoved(path)),
            ("ClassChangeWording.ThePlaceForTheCopyIsStillTaken",
                ClassChangeWording.ThePlaceForTheCopyIsStillTaken("Unit 1, Day 3", path)),
            ("ClassChangeWording.ThePlaceForTheCopyIsStillTakenNamingTheBackupForAMeeting",
                ClassChangeWording.ThePlaceForTheCopyIsStillTakenNamingTheBackupForAMeeting("Meeting 3", path)),
            ("ClassChangeWording.TheCopyCouldNotBeMadeHidden",
                ClassChangeWording.TheCopyCouldNotBeMadeHidden("Unit 1, Day 2", "Unit 1, Day 3", path)),
            ("ClassChangeWording.TheCopyCouldNotBeMadeHiddenNamingTheBackupForAMeeting",
                ClassChangeWording.TheCopyCouldNotBeMadeHiddenNamingTheBackupForAMeeting("Meeting 2", "Meeting 3", path)),
            ("CopyPageWording.theBackupTaken",
                CopyPageWording.Say("theBackupTaken", ("course", Code), ("when", fileName))),
        };
    }

    /// <summary>Test 1. Red on the base: no builder takes the ending off.</summary>
    [Fact]
    public void EverySentenceNamesASmallBackupAsItsWholeTwin()
    {
        var small = EverySentenceNaming(SmallName);
        var whole = EverySentenceNaming(WholeTwin);
        Assert.Equal(whole.Count, small.Count);
        // By when it was made, never by its file (rulings 211.23 and 223.3), but for the one they do not list.
        string madeWhen = Plantoir.Core.SharedMedia.SharedMediaWording.ShownInBackups(WholeTwin).When;
        Assert.NotEqual(Plantoir.Core.SharedMedia.SharedMediaWording.WhenNotRead, madeWhen);
        for (int index = 0; index < small.Count; index++)
        {
            var (builder, sentence) = small[index];
            bool namesTheFile = builder is "StartOfYearWording.WriteFailed";
            Assert.True(sentence.Contains(namesTheFile ? WholeTwin : "made " + madeWhen, StringComparison.Ordinal),
                $"{builder} does not name the backup: {sentence}");
            Assert.True(namesTheFile || !sentence.Contains("_backup_", StringComparison.Ordinal),
                $"{builder} names the file: {sentence}");
            Assert.False(sentence.Contains("shared-media", StringComparison.Ordinal),
                $"{builder} names the small ending: {sentence}");
            Assert.True(string.Equals(whole[index].Sentence, sentence, StringComparison.Ordinal),
                $"{builder} differs from its whole twin's sentence: {sentence}");
        }
    }

    /// <summary>
    /// Ruling 223.3: a backup that could not be read is named by when it was
    /// made, and a file whose name holds no date still gives a sentence that
    /// names no file. MUST FAIL with the old sentence back.
    /// </summary>
    [Fact]
    public void ABackupThatCouldNotBeReadIsNamedByWhenItWasMade()
    {
        string template = ContractLoader.LoadJson("assist-wording.json")["wording"]!["backupCouldNotBeRead"]!.ToString();
        string made = Plantoir.Core.SharedMedia.SharedMediaWording.ShownInBackups(WholeTwin).When;
        Assert.Equal(template.Replace("{course}", Code).Replace("{when}", made), AssistSectionRestore.UnreadableBackup(SmallName));
        Assert.Equal(template.Replace("{course}", Code).Replace("{when}", Plantoir.Core.SharedMedia.SharedMediaWording.WhenNotRead),
                     AssistSectionRestore.UnreadableBackup("ICS3U_backup_not-a-time.zip"));
    }

    /// <summary>Test 2. Red on the base: a sentence that names the file shows the small ending.</summary>
    [Fact]
    public void EveryShownNameCaseIsWhatTheContractSays()
    {
        Assert.False(string.IsNullOrWhiteSpace(SharedMedia["shownNameWhy"]?.ToString()), "No shownNameWhy");
        JsonArray cases = SharedMedia["shownNameCases"]!.AsArray();
        Assert.True(cases.Count >= 4, $"Only {cases.Count} shownNameCases");
        foreach (JsonNode? shownCase in cases)
        {
            string name = shownCase!["name"]!.ToString();
            string shownAs = shownCase["shownAs"]!.ToString();
            Assert.Equal(shownAs, BackupItem.NameAsShown(name));
            string fromName = StartOfYearWording.Fill(StartOfYearWording.WriteFailed, ("backup", name));
            string fromShown = StartOfYearWording.Fill(StartOfYearWording.WriteFailed, ("backup", shownAs));
            Assert.True(string.Equals(fromShown, fromName, StringComparison.Ordinal),
                $"StartOfYearWording.WriteFailed for {name}: {fromName}");
            Assert.Contains(shownAs, fromName, StringComparison.Ordinal);
            Assert.DoesNotContain("_shared-media", fromName, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Test 3. The MCP <c>back_up_course</c> result names the whole twin (red on
    /// the base); the trail line written for the same copy holds the REAL small
    /// name (green on the base). Windows' start-of-year result names no backup
    /// when it succeeds; its <c>writeFailed</c> sentence is held by test 1.
    /// </summary>
    [Fact]
    public void TheAssistantIsToldASmallBackupsNameAsItsWholeTwin()
    {
        string folder = Path.Combine(_root, "work");
        WriteCourse(folder);
        string trail = Path.Combine(_root, "activity.txt");
        ActivityTrail.SetCustomLogPathForTesting(trail);
        try
        {
            string? smallPath = null;
            var workspace = new AssistWorkspace(folder, new FakeLauncher())
            {
                BackUpACourse = (course, coursesDirectory, occasion) =>
                {
                    // The assistant's copy is a small backup since #912 W13a: the door's own.
                    smallPath = CourseArchiver.BackUpCourse(course, coursesDirectory, occasion);
                    return smallPath;
                },
            };
            var tools = new PlantoirTools(workspace);

            CallToolResult result = tools.BackUpCourse(Code, 1);

            string said = string.Join("\n", result.Content.OfType<TextContentBlock>().Select(block => block.Text));
            string realName = Path.GetFileName(smallPath!);
            string madeWhen = Plantoir.Core.SharedMedia.SharedMediaWording.ShownInBackups(realName).When;
            Assert.EndsWith("_shared-media.zip", realName, StringComparison.Ordinal);
            string trailLine = File.ReadAllLines(trail).Single(line => line.Contains("assistant backed up the course as", StringComparison.Ordinal));
            Assert.True(trailLine.Contains(realName, StringComparison.Ordinal), $"The trail does not name the real file: {trailLine}");
            Assert.True(said.Contains("made " + madeWhen, StringComparison.Ordinal), $"back_up_course does not say when the backup was made: {said}");
            Assert.False(said.Contains("shared-media", StringComparison.Ordinal), $"back_up_course names the small ending: {said}");
        }
        finally
        {
            ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        }
    }

    /// <summary>
    /// Test 4, a guard (green on the base): each trail line that names a backup's
    /// file is not given <c>NameAsShown(</c>, so support reads the file on disk.
    /// Each site is a file and a piece of its line; the line and the two after it
    /// are read.
    /// </summary>
    [Fact]
    public void TheTrailKeepsTheRealName()
    {
        var sites = new (string File, string Marker)[]
        {
            ("windows-app/Plantoir.Core/Assist/AssistWorkspace.cs", "assistant backed up the course as"),
            ("windows-app/Plantoir.Core/Assist/AssistWorkspace.cs", "MenuBackedUpLine(menu, course.Configuration.ClassNoun, Path.GetFileName(made)"),
            ("windows-app/Plantoir.Core/Assist/AssistWorkspace.StartOfYear.cs", "StartOfYearStoppedPartWayLine(where"),
            ("windows-app/Plantoir.Core/Assist/AssistWorkspace.StartOfYear.cs", "left as they were; backup {Path.GetFileName(backup)}"),
            ("windows-app/Plantoir.Core/Assist/AssistWorkspace.HowITeach.cs", "backup is null ? null : Path.GetFileName(backup)"),
            ("windows-app/Plantoir.Core/Assist/StartOfYearRestoreOffer.cs", "string backupFileName = Path.GetFileName(Stop.Backup.FilePath);"),
            ("windows-app/Plantoir.Core/Models/UnitWordRenamer.cs", "StoppedTrailLine(course.Code, plan.From, plan.To, Path.GetFileName(backup)"),
            ("windows-app/Plantoir.Core/Models/UnitWordRenamer.cs", "; backup {Path.GetFileName(outcome.BackupPath)}"),
            ("windows-app/Plantoir.Core/Models/CoursePageCopy.cs", "left alone; backup {outcome.BackupName}"),
            ("windows-app/Plantoir.Core/Models/CourseRestorer.cs", "string backupFileName = Path.GetFileName(item.FilePath);"),
            ("windows-app/Plantoir.Core/Models/CourseRestorer.cs", "string backupFileName = Path.GetFileName(zipPath);"),
            ("windows-app/Plantoir/Views/AssistWindow.xaml.cs", "put the section back to how it was when this conversation started, from"),
            ("windows-app/Plantoir/Views/SidebarPane.xaml.cs", "Path.GetFileName(item.FilePath), asked: WholeCourseRestoreTrail.AskedWhen.BeforeTheArchive"),
        };
        foreach (var (file, marker) in sites)
        {
            string[] lines = File.ReadAllLines(Path.Combine(ContractLoader.RepositoryRoot, file.Replace('/', Path.DirectorySeparatorChar)));
            int found = Array.FindIndex(lines, line => line.Contains(marker, StringComparison.Ordinal));
            Assert.True(found >= 0, $"{file}: the trail site \"{marker}\" was not found");
            for (int index = found; index < Math.Min(lines.Length, found + 3); index++)
            {
                Assert.False(lines[index].Contains("NameAsShown(", StringComparison.Ordinal),
                    $"{file}:{index + 1}: a trail line is given the shown name: {lines[index].Trim()}");
            }
        }
    }

    /// <summary>A course with one section and one class, enough to back up.</summary>
    private static void WriteCourse(string folder)
    {
        string directory = Path.Combine(folder, "courses", Code);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "course_config.json"),
            """
            {
              "course_code": "ICS3U",
              "course_name": "A course",
              "num_sections": 1,
              "per_section_folders": ["All Classes"],
              "per_section_files": [],
              "section_numbers": [1]
            }
            """);
        string page = Path.Combine(directory, "section1", "All Classes", "Unit 1, Day 1.md");
        Directory.CreateDirectory(Path.GetDirectoryName(page)!);
        File.WriteAllText(page, "---\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n");
        File.WriteAllText(Path.Combine(folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(folder, "deploy.ps1"), "# marker");
    }
}

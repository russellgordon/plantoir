using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// A one-section restore writes #909's record before its first move, and
/// <see cref="RestoreSettle"/> settles a killed one by the same rule as a
/// whole restore (#949 S5a; the mac's SectionRestoreSettleTests, #899 u7-6a).
/// </summary>
public sealed class SectionRestoreSettleTests : IDisposable
{
    // MARK: - Stored properties

    private const string GoneOwner = "2147483000\nPlantoir\n2026-12-01T10:00:00.0000000Z\n2026-12-01T09:59:00.000Z\n";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "plantoir-section-settle-" + Guid.NewGuid().ToString("N"));
    private readonly FakeLauncher _launcher = new();

    // MARK: - Computed properties

    private string CoursesDir => Path.Combine(_folder, "courses");
    private string CourseDir => Path.Combine(CoursesDir, "ICS3U");
    private string Restoring => Path.Combine(CoursesDir, ".internal", "restoring");

    // MARK: - Initializer

    public SectionRestoreSettleTests()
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
        File.WriteAllText(PagePath(), "---\ntitle: Unit 1, Day 1\npublish: true\n---\nOriginal one.\n");
        File.WriteAllText(Path.Combine(CourseDir, "section2", "All Classes", "Unit 1, Day 1.md"), "Two.\n");
        File.WriteAllText(Path.Combine(CourseDir, "Notes", "Syllabus.md"),
            "---\ntitle: Syllabus\npublishForSection1: false\npublishForSection2: false\n---\nThe syllabus.\n");
        Directory.CreateDirectory(Path.GetDirectoryName(Timetable)!);
        File.WriteAllText(Timetable, "{\"days\": 4}\n");
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    // MARK: - Functions

    private string Timetable => Path.Combine(CourseDir, ".internal", "timetable", "section1.json");

    private string Syllabus => Path.Combine(CourseDir, "Notes", "Syllabus.md");

    private string PagePath() => Path.Combine(CourseDir, "section1", "All Classes", "Unit 1, Day 1.md");

    private BackupItem BackUpThenChangeThePage()
    {
        var course = new AssistWorkspace(_folder, _launcher).Course("ICS3U");
        string path = CourseArchiver.BackUpCourse(course, CoursesDir, new BackupOccasion.Assistant(1));
        File.WriteAllText(PagePath(), "---\ntitle: Unit 1, Day 1\npublish: true\n---\nChanged one.\n");
        File.WriteAllText(Timetable, "{\"days\": 5}\n");
        File.WriteAllText(Syllabus, "---\ntitle: Syllabus\npublishForSection1: true\npublishForSection2: false\n---\nThe syllabus.\n");
        return BackupItem.From(path, "ICS3U")!;
    }

    private RestoreRecord? TheOneRecord()
    {
        if (!Directory.Exists(Restoring)) return null;
        foreach (string staging in Directory.GetDirectories(Restoring))
        {
            string path = Path.Combine(staging, RestoreRecord.FileName);
            if (File.Exists(path)) return RestoreRecord.Read(path);
        }
        return null;
    }

    private bool AnyRecordIsLeft()
    {
        if (!Directory.Exists(Restoring)) return false;
        foreach (string staging in Directory.GetDirectories(Restoring))
        {
            if (File.Exists(Path.Combine(staging, RestoreRecord.FileName))) return true;
        }
        return false;
    }

    private void AssertTheRecordIsASections(RestoreRecord? record, string route)
    {
        Assert.NotNull(record);
        Assert.Equal(RestoreRecord.SectionKind, record!.Kind);
        Assert.Equal(1, record.Section);
        Assert.Equal(route, record.Route);
        Assert.Equal("backups", record.From);
        Assert.Equal("ICS3U", record.Course);
        Assert.Equal(RestoreRecord.Swapping, record.Phase);
        Assert.NotEmpty(record.Moves);
        Assert.Equal(ThisComputer.Id, record.Computer);
        Assert.False(string.IsNullOrEmpty(record.Owner));
        Assert.False(string.IsNullOrEmpty(record.WrittenAt));
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from))
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (string folder in Directory.GetDirectories(from))
            CopyFolder(folder, Path.Combine(to, Path.GetFileName(folder)));
    }

    [Fact]
    public void TheRecordIsWrittenBeforeTheFirstMove()
    {
        var item = BackUpThenChangeThePage();
        RestoreRecord? atTheFirstMove = null;
        int moves = 0;
        var hooks = new CourseRestorer.SectionSwapHooks
        {
            Move = (source, destination) =>
            {
                if (moves == 0) atTheFirstMove = TheOneRecord();
                moves += 1;
                CourseRestorer.MoveEntry(source, destination);
            },
            Reached = _ => { },
        };

        CourseRestorer.RestoreSectionFromTheMenu(1, item, CoursesDir, hooks);

        AssertTheRecordIsASections(atTheFirstMove, RestoreRecord.MenuRoute);
        Assert.Equal(moves, atTheFirstMove!.Moves.Count);
        // The files outside the section are in the record: out from the course, and in from the backup.
        bool outsideOut = false;
        bool outsideIn = false;
        foreach (var move in atTheFirstMove.Moves)
        {
            if (move.Out && move.From == "ICS3U/.internal/timetable/section1.json") outsideOut = true;
            if (!move.Out && move.To == "ICS3U/.internal/timetable/section1.json") outsideIn = true;
        }
        Assert.True(outsideOut, "the timetable is not moved out in the record");
        Assert.True(outsideIn, "the backup's timetable is not moved in in the record");
        Assert.Contains("4", File.ReadAllText(Timetable));
        Assert.Contains("Original one.", File.ReadAllText(PagePath()));
        Assert.False(AnyRecordIsLeft());
    }

    [Fact]
    public void TheAssistantWindowsRestoreWritesTheRecordToo()
    {
        var item = BackUpThenChangeThePage();
        RestoreRecord? atTheFirstMove = null;
        bool first = true;
        var hooks = new CourseRestorer.SectionSwapHooks
        {
            Move = (source, destination) =>
            {
                if (first) atTheFirstMove = TheOneRecord();
                first = false;
                CourseRestorer.MoveEntry(source, destination);
            },
            Reached = _ => { },
        };

        CourseRestorer.RestoreSectionSayingWhatWasKept(1, item, CoursesDir,
            Plantoir.Core.Undo.UndoListForARestore.OfThisProcess(CoursesDir), hooks);

        AssertTheRecordIsASections(atTheFirstMove, RestoreRecord.AssistantRoute);
        Assert.False(AnyRecordIsLeft());
    }

    [Fact]
    public void AKillAtEveryPointIsSettledWhole()
    {
        var item = BackUpThenChangeThePage();
        string kills = Path.Combine(Path.GetTempPath(), "plantoir-section-kills-" + Guid.NewGuid().ToString("N"));
        var snapshots = new List<string>();
        var hooks = new CourseRestorer.SectionSwapHooks
        {
            // A kill just before each move, and one after the last (the record done, the keys not yet written).
            Move = (source, destination) =>
            {
                string snapshot = Path.Combine(kills, "before move " + snapshots.Count);
                CopyFolder(_folder, snapshot);
                snapshots.Add(snapshot);
                CourseRestorer.MoveEntry(source, destination);
            },
            Reached = _ => { },
        };
        try
        {
            CourseRestorer.RestoreSectionFromTheMenu(1, item, CoursesDir, hooks, keepingWhatWasReplaced: _ =>
            {
                // After the last move and its done record, before the section's keys are written.
                string snapshot = Path.Combine(kills, "after the last move");
                CopyFolder(_folder, snapshot);
                snapshots.Add(snapshot);
            });
            Assert.True(snapshots.Count >= 3);

            for (int index = 0; index < snapshots.Count; index++)
            {
                string courses = Path.Combine(snapshots[index], "courses");
                string restoring = Path.Combine(courses, ".internal", "restoring");
                string? recordPath = null;
                foreach (string staging in Directory.GetDirectories(restoring))
                {
                    string candidate = Path.Combine(staging, RestoreRecord.FileName);
                    if (File.Exists(candidate)) recordPath = candidate;
                }
                Assert.True(recordPath is not null, $"{snapshots[index]}: no record");
                var record = RestoreRecord.Read(recordPath!)!;
                bool isDone = record.Phase == RestoreRecord.Done;
                record.Owner = GoneOwner;
                RestoreRecord.WriteTo(record, recordPath!);

                var settled = RestoreSettle.Settle(courses);

                Assert.Single(settled);
                string page = File.ReadAllText(Path.Combine(courses, "ICS3U", "section1", "All Classes", "Unit 1, Day 1.md"));
                string syllabus = File.ReadAllText(Path.Combine(courses, "ICS3U", "Notes", "Syllabus.md"));
                string timetable = File.ReadAllText(Path.Combine(courses, "ICS3U", ".internal", "timetable", "section1.json"));
                if (isDone)
                {
                    Assert.Equal(RestoreSettleRule.Action.Finish, settled[0].Action);
                    Assert.Contains("Original one.", page);
                    Assert.Contains("publishForSection1: false", syllabus);
                    Assert.Contains("4", timetable);
                }
                else
                {
                    Assert.Equal(RestoreSettleRule.Action.PutBack, settled[0].Action);
                    Assert.Contains("Changed one.", page);
                    Assert.Contains("publishForSection1: true", syllabus);
                    Assert.Contains("5", timetable);
                }
                Assert.Equal(1, settled[0].Section);
                Assert.Equal("Two.\n", File.ReadAllText(Path.Combine(courses, "ICS3U", "section2", "All Classes", "Unit 1, Day 1.md")));
                // A settle that removes the last staging folder removes `restoring` too (the mac's
                // test reads a missing folder as holding no record).
                string[] stagingLeft = Directory.Exists(restoring) ? Directory.GetDirectories(restoring) : Array.Empty<string>();
                foreach (string staging in stagingLeft)
                    Assert.False(File.Exists(Path.Combine(staging, RestoreRecord.FileName)), $"{snapshots[index]}: a record is left");
            }
        }
        finally
        {
            try { Directory.Delete(kills, recursive: true); } catch { }
        }
    }

    [Fact]
    public void AStoppedSectionRecordKeepsItsSetAsideCopyUnderTheSectionsName()
    {
        string staging = Path.Combine(Restoring, Guid.NewGuid().ToString("D").ToUpperInvariant());
        Directory.CreateDirectory(Path.Combine(staging, "as-it-was", "section1", "All Classes"));
        File.WriteAllText(Path.Combine(staging, "as-it-was", "section1", "All Classes", "Kept.md"), "kept\n");
        var record = new RestoreRecord
        {
            Kind = RestoreRecord.SectionKind,
            Section = 1,
            Route = RestoreRecord.MenuRoute,
            Course = "ICS3U",
            Backup = "ICS3U_backup.zip",
            From = "backups",
            Phase = RestoreRecord.Stopped,
            Computer = ThisComputer.Id,
            Owner = GoneOwner,
            WrittenAt = RestoreRecord.MomentText(DateTime.UtcNow.AddMinutes(-1)),
        };
        RestoreRecord.Write(record, staging);

        var settled = RestoreSettle.Settle(CoursesDir);

        Assert.Single(settled);
        Assert.Equal(1, settled[0].Section);
        string shelf = Path.Combine(CoursesDir, "_backups", "ICS3U");
        bool found = false;
        foreach (string kept in Directory.GetDirectories(shelf))
        {
            if (Path.GetFileName(kept).StartsWith("Section 1 before a restore ", StringComparison.Ordinal)
                && File.Exists(Path.Combine(kept, "section1", "All Classes", "Kept.md")))
                found = true;
        }
        Assert.True(found, "the set-aside copy is not kept as Section 1 before a restore");
        Assert.False(Directory.Exists(staging));
    }

    [Fact]
    public void AWayBackThatFailsKeepsTheSetAsideCopy()
    {
        var item = BackUpThenChangeThePage();
        int moves = 0;
        int totalOut = -1;
        var hooks = new CourseRestorer.SectionSwapHooks
        {
            Move = (source, destination) =>
            {
                var record = TheOneRecord();
                if (totalOut < 0 && record is not null)
                {
                    totalOut = 0;
                    foreach (var move in record.Moves)
                    {
                        if (move.Out) totalOut += 1;
                    }
                }
                moves += 1;
                // The first move in fails, and so does every move back.
                if (moves > totalOut) throw new IOException("the disk is full");
                CourseRestorer.MoveEntry(source, destination);
            },
            Reached = _ => { },
        };

        Assert.ThrowsAny<Exception>(() => CourseRestorer.RestoreSectionFromTheMenu(1, item, CoursesDir, hooks));

        Assert.True(totalOut > 0, "no record before the first move");
        // The record went stopped before the copy was kept, and the copy is kept as the section's.
        bool kept = false;
        foreach (string folder in Directory.GetDirectories(Path.Combine(CoursesDir, "_backups", "ICS3U")))
        {
            if (Path.GetFileName(folder).StartsWith("Section 1 before a restore ", StringComparison.Ordinal)) kept = true;
        }
        Assert.True(kept);
        Assert.False(AnyRecordIsLeft());
    }
}

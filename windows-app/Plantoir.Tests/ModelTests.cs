using System.Text;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// Preview leases and the publish registry are process-wide statics, so the
/// classes that touch them must not run at the same time. xUnit runs test
/// CLASSES in parallel by default, and PreviewLeaseTests resets the lease
/// list around every one of its methods — which would yank the lease
/// CourseActivityTests is in the middle of asserting on, roughly one run in
/// three. Sharing a collection serializes them.
///
/// <para>It has since taken in two more kinds of shared thing, because the
/// question it answers is "what does this class touch that outlives it", not
/// "is it about previews": the ACTIVITY TRAIL's log path, which is a
/// process-wide static that several classes redirect to a scratch file and then
/// assert on — so a class merely WRITING trail lines belongs here too, or its
/// lines land in somebody else's file; and the SCHEDULED records under
/// <c>%LOCALAPPDATA%\Plantoir\scheduled</c>, which the generated wrapper
/// resolves at run time from the environment and no test can substitute away.
/// Two classes run those wrappers for ICS3U section 1, and one of them deletes
/// the record the other has just written (2026-09-18).</para>
/// </summary>
[CollectionDefinition(SharedActivityState.Name, DisableParallelization = true)]
public class SharedActivityStateCollection { }

public static class SharedActivityState { public const string Name = "Process-wide preview and publish state"; }

/// <summary>
/// For tests that read or write PROCESS-WIDE ENVIRONMENT — which is a
/// different shared thing from the preview and publish statics above, and
/// needs its own serialisation for the same reason.
///
/// <para>Added 2026-09-06. <c>BuildOutputLocation.BuildsRootFor</c> honours
/// <c>PLANTOIR_BUILD_ROOT</c>, so a test that sets it to prove that is
/// invisible to every other class until one of them calls the same function
/// while it is set — and then that class fails, roughly one run in a hundred,
/// looking exactly like a production bug about where built sites go. Found by
/// review before it could happen.</para>
/// </summary>
[CollectionDefinition(ProcessEnvironment.Name, DisableParallelization = true)]
public class ProcessEnvironmentCollection { }

public static class ProcessEnvironment { public const string Name = "Process-wide environment variables"; }

[Collection(SharedActivityState.Name)]
public class PreviewLeaseTests : IDisposable
{
    public PreviewLeaseTests() => PreviewLeases.Reset();
    public void Dispose() => PreviewLeases.Reset();

    /// <summary>#1074 rider (Russell, pm round 4): the rename's Obsidian alert is titled with a full stop, as the Mac's.</summary>
    [Fact]
    public void TheRenamesObsidianTitleEndsWithAFullStop()
    {
        Assert.Equal("HIST2O is open in Obsidian.", CourseRenamer.ObsidianHoldTitle("HIST2O"));
    }

    [Fact]
    public void SameSectionSameFolderIsRefused()
    {
        PreviewLeases.Take(@"C:\folder", "ICS3U", 1);
        var refusal = Assert.Throws<PreviewLeases.LeaseRefusedException>(
            () => PreviewLeases.Take(@"C:\folder", "ICS3U", 1));
        Assert.Equal("Section 1 of ICS3U is already being previewed in another window. Stop that preview first, or work with it there.",
            refusal.Message);
    }

    [Fact]
    public void SameSectionDifferentFolderIsAllowed()
    {
        PreviewLeases.Take(@"C:\folderA", "ICS3U", 1);
        var lease = PreviewLeases.Take(@"C:\folderB", "ICS3U", 1);
        Assert.Equal(8081, lease.Port);   // ports contend per folder only
    }

    [Fact]
    public void FifthPreviewOfAFolderIsRefusedPolitely()
    {
        for (int i = 1; i <= 4; i++) PreviewLeases.Take(@"C:\folder", "ICS3U", i);
        var refusal = Assert.Throws<PreviewLeases.LeaseRefusedException>(
            () => PreviewLeases.Take(@"C:\folder", "ICS3U", 5));
        Assert.Equal("Four previews of this folder are already running, which is the most that can run at once. Stop one, then try again.",
            refusal.Message);
    }

    [Fact]
    public void ReleaseFreesThePort()
    {
        var lease = PreviewLeases.Take(@"C:\folder", "ICS3U", 1);
        PreviewLeases.Release(lease);
        var again = PreviewLeases.Take(@"C:\folder", "ICS3U", 1);
        Assert.Equal(8081, again.Port);
    }
}

public class ArchivedItemTests
{
    [Fact]
    public void CourseArchiveParses()
    {
        var item = ArchivedItem.From(@"C:\b\ICS3U_2026-08-09_141530.zip", "ICS3U")!;
        Assert.Null(item.SectionNumber);
        Assert.Equal("ICS3U", item.Title);
        Assert.Equal(new DateTime(2026, 8, 9, 14, 15, 30), item.ArchivedAt);
    }

    [Fact]
    public void SectionArchiveParses()
    {
        var item = ArchivedItem.From(@"C:\b\ICS3U-section3_2026-08-09_141530.zip", "ICS3U")!;
        Assert.Equal(3, item.SectionNumber);
        Assert.Equal("ICS3U — Section 3", item.Title);
    }

    [Fact]
    public void WizardTimestampBackupsAreNotArchives() =>
        Assert.Null(ArchivedItem.From(@"C:\b\2026-08-09_141530.zip", "ICS3U"));

    [Fact]
    public void ForeignAndMalformedNamesAreIgnored()
    {
        Assert.Null(ArchivedItem.From(@"C:\b\OTHER_2026-08-09_141530.zip", "ICS3U"));
        Assert.Null(ArchivedItem.From(@"C:\b\ICS3U_notadate.zip", "ICS3U"));
        Assert.Null(ArchivedItem.From(@"C:\b\ICS3U-section3_2026-08-09_141530.txt", "ICS3U"));
        Assert.Null(ArchivedItem.From(@"C:\b\noseparator.zip", "ICS3U"));
    }
}

public class SectionAdderTests
{
    [Theory]
    [InlineData("ICS3U", "Grade 11")]
    [InlineData("SNC1W", "Grade 9")]
    [InlineData("MHF4U", "Grade 12")]
    [InlineData("ABC5X", "Grade ?")]
    [InlineData("CODING", "")]
    [InlineData("ART", "")]
    public void GradeLabelsComeFromTheFourthCharacter(string code, string label) =>
        Assert.Equal(label, SectionAdder.GradeLabel(code));

    [Fact]
    public void SuggestedNumberIsTheSmallestGap()
    {
        Assert.Equal(2, SectionAdder.SuggestedNumber(new[] { 1, 3 }));
        Assert.Equal(1, SectionAdder.SuggestedNumber(Array.Empty<int>()));
        Assert.Equal(4, SectionAdder.SuggestedNumber(new[] { 1, 2, 3 }));
    }

    [Fact]
    public void EntryProblemsMatchTheHouseWording()
    {
        Assert.Null(SectionAdder.EntryProblem("", new[] { 1 }, "ICS3U"));
        Assert.Equal("“2a” isn’t a section number — sections are 1 or higher.",
            SectionAdder.EntryProblem("2a", new[] { 1 }, "ICS3U"));
        Assert.Equal("“0” isn’t a section number — sections are 1 or higher.",
            SectionAdder.EntryProblem("0", new[] { 1 }, "ICS3U"));
        Assert.Equal("Section 1 of ICS3U already exists.",
            SectionAdder.EntryProblem("1", new[] { 1 }, "ICS3U"));
        Assert.Null(SectionAdder.EntryProblem("2", new[] { 1 }, "ICS3U"));
    }

    [Fact]
    public void TimestampUsesColonFreeOffset()
    {
        string stamp = SectionAdder.Timestamp(new DateTimeOffset(2026, 8, 10, 14, 30, 0, TimeSpan.FromHours(-4)));
        Assert.Equal("2026-08-10T14:30:00.000-0400", stamp);
    }

    [Fact]
    public void ScaffoldingMirrorsTheLowestSibling()
    {
        string root = Path.Combine(Path.GetTempPath(), "adder-" + Guid.NewGuid());
        try
        {
            var course = MakeCourse(root, "ICS3U", """
                {"course_code":"ICS3U","course_name":"Computer Science","section_numbers":[2],
                 "per_section_folders":["All Classes"],"per_section_files":["Private Notes.md","Key Links.md"]}
                """);
            string section2 = Path.Combine(course.DirectoryPath, "section2");
            Directory.CreateDirectory(Path.Combine(section2, "All Classes"));
            File.WriteAllText(Path.Combine(section2, "index.md"),
                "---\ntitle: My Special Wording, Section 2\ncreated: 2025-01-01T00:00:00.000-0500\nenableToc: false\n---");
            File.WriteAllText(Path.Combine(section2, "Private Notes.md"),
                "---\ntitle: Private Notes\ncreated: 2025-01-01T00:00:00.000-0500\ndraft: true\n---\nbody");
            File.WriteAllText(Path.Combine(section2, "All Classes", "index.md"),
                "---\ntitle: All Classes\ncreated: 2025-01-01T00:00:00.000-0500\n---\nbody");

            SectionAdder.AddSection(1, course);

            string index = File.ReadAllText(Path.Combine(course.DirectoryPath, "section1", "index.md"));
            Assert.Contains("title: My Special Wording, Section 1", index);   // teacher's wording kept, renumbered
            Assert.Contains("enableToc: false", index);                        // flags carried over
            Assert.DoesNotContain("2025-01-01", index);                        // created freshened

            string notes = File.ReadAllText(Path.Combine(course.DirectoryPath, "section1", "Private Notes.md"));
            Assert.Contains("draft: true", notes);                             // sibling's draft flag carried

            Assert.Equal(new[] { 1, 2 }, CourseConfiguration.Load(course.ConfigFilePath).SectionNumbers);
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    [Fact]
    public void FallbackTemplateMakesTeacherPagesDrafts()
    {
        string root = Path.Combine(Path.GetTempPath(), "adder-" + Guid.NewGuid());
        try
        {
            var course = MakeCourse(root, "SNC1W", """
                {"course_code":"SNC1W","course_name":"Science","section_numbers":[],
                 "per_section_files":["Private Notes.md","Key Links.md"]}
                """);
            SectionAdder.AddSection(1, course);
            // publish:, and inverted — a teacher-eyes-only page is publish: false.
            Assert.Contains("publish: false", File.ReadAllText(Path.Combine(course.DirectoryPath, "section1", "Private Notes.md")));
            Assert.Contains("publish: true", File.ReadAllText(Path.Combine(course.DirectoryPath, "section1", "Key Links.md")));
            Assert.Contains("title: Grade 9 Science, Section 1",
                File.ReadAllText(Path.Combine(course.DirectoryPath, "section1", "index.md")));
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    [Fact]
    public void RefusalsProtectExistingWork()
    {
        string root = Path.Combine(Path.GetTempPath(), "adder-" + Guid.NewGuid());
        try
        {
            var course = MakeCourse(root, "ICS3U", """{"course_code":"ICS3U","section_numbers":[1]}""");
            var listed = Assert.Throws<SectionAdder.SectionAddException>(() => SectionAdder.AddSection(1, course));
            Assert.Equal("Section 1 of ICS3U already exists.", listed.Message);

            Directory.CreateDirectory(Path.Combine(course.DirectoryPath, "section3"));
            var inTheWay = Assert.Throws<SectionAdder.SectionAddException>(() => SectionAdder.AddSection(3, course));
            Assert.Contains("Move it aside first — it may hold work you want to keep.", inTheWay.Message);
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    /// <summary>
    /// Gives every course-level page its new section's keys and writes it, as
    /// a test's shortcut: the plan is <see cref="SectionAdder.PlanCourseLevelPages"/>
    /// (pure since #899 Win-16, which lands it through the step), then each
    /// planned page written here.
    /// </summary>
    internal static void ExtendCourseLevelPages(Course course, int sectionNumber, string created)
    {
        foreach (SectionAdder.CourseLevelPage page in SectionAdder.PlanCourseLevelPages(course, sectionNumber, created).Pages)
            File.WriteAllBytes(page.FullPath, page.After);
    }

    internal static Course MakeCourse(string root, string code, string configJson)
    {
        string courseDir = Path.Combine(root, "courses", code);
        Directory.CreateDirectory(courseDir);
        File.WriteAllText(Path.Combine(courseDir, "course_config.json"), configJson);
        var config = CourseConfiguration.FromBytes(Encoding.UTF8.GetBytes(configJson));
        return new Course(code, courseDir, config);
    }
}

public class ArchiveRoundTripTests
{
    [Fact]
    public void RemovingACourseSurvivesAGitRepoInTheBuildOutput()
    {
        // The Quartz project copied into .merged_output carries a .git whose
        // pack files are READONLY — git marks them so — and removing a course
        // died on the first one ("Access to the path 'pack-….idx' is
        // denied"), half-deleted, behind an archive that had already
        // succeeded. The delete must strip attributes as it goes.
        string root = Path.Combine(Path.GetTempPath(), "arch-" + Guid.NewGuid());
        string pack = "";
        try
        {
            string coursesDir = Path.Combine(root, "courses");
            var course = SectionAdderTests.MakeCourse(root, "ADA1O",
                """{"course_code":"ADA1O","course_name":"Drama","section_numbers":[1]}""");
            string packDir = Path.Combine(course.DirectoryPath,
                ".merged_output", "section1", ".git", "objects", "pack");
            Directory.CreateDirectory(packDir);
            pack = Path.Combine(packDir, "pack-ace7b.idx");
            File.WriteAllText(pack, "git made me");
            File.SetAttributes(pack, FileAttributes.ReadOnly);
            File.WriteAllText(Path.Combine(course.DirectoryPath, "index.md"), "---\ntitle: T\n---");

            string archivePath = CourseArchiver.ArchiveAndRemoveCourse(course, coursesDir);

            Assert.False(Directory.Exists(course.DirectoryPath));
            Assert.True(File.Exists(archivePath));
        }
        finally
        {
            // If the delete under test failed, the readonly pack would trip
            // this cleanup too — clear it so the temp folder never leaks.
            try { if (File.Exists(pack)) File.SetAttributes(pack, FileAttributes.Normal); } catch { }
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SectionArchiveRoundTripsAndKeepsBookkeeping()
    {
        string root = Path.Combine(Path.GetTempPath(), "arch-" + Guid.NewGuid());
        try
        {
            string coursesDir = Path.Combine(root, "courses");
            var course = SectionAdderTests.MakeCourse(root, "ICS3U",
                """{"course_code":"ICS3U","course_name":"CS","section_numbers":[1,2]}""");
            string section2 = Path.Combine(course.DirectoryPath, "section2");
            Directory.CreateDirectory(Path.Combine(section2, ".merged_output", "junk"));
            File.WriteAllText(Path.Combine(section2, ".merged_output", "junk", "big.html"), "generated");
            File.WriteAllText(Path.Combine(section2, "index.md"), "---\ntitle: T\n---");

            string archivePath = CourseArchiver.ArchiveAndRemoveSection(course, 2, coursesDir);

            Assert.False(Directory.Exists(section2));
            Assert.Equal(new[] { 1 }, CourseConfiguration.Load(course.ConfigFilePath).SectionNumbers);
            var item = ArchivedItem.From(archivePath, "ICS3U")!;
            Assert.Equal(2, item.SectionNumber);

            // Restore refuses while the course is missing from the list, then succeeds.
            var missing = Assert.Throws<CourseRestorer.RestoreException>(
                () => CourseRestorer.Restore(item, coursesDir, Array.Empty<Course>()));
            Assert.Contains("Restore the course first", missing.Message);

            CourseRestorer.Restore(item, coursesDir, new[] { course });
            Assert.True(File.Exists(Path.Combine(section2, "index.md")));
            Assert.False(Directory.Exists(Path.Combine(section2, ".merged_output")));   // excluded from the zip
            Assert.Equal(new[] { 1, 2 }, CourseConfiguration.Load(course.ConfigFilePath).SectionNumbers);
            Assert.False(File.Exists(archivePath));   // restored = no longer archived
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    [Fact]
    public void ASectionWithNoCourseToGoIntoIsNotRestored()
    {
        string root = Path.Combine(Path.GetTempPath(), "arch-" + Guid.NewGuid());
        try
        {
            string coursesDir = Path.Combine(root, "courses");
            var course = SectionAdderTests.MakeCourse(root, "ICS3U",
                """{"course_code":"ICS3U","section_numbers":[1]}""");
            string section1 = Path.Combine(course.DirectoryPath, "section1");
            Directory.CreateDirectory(section1);
            File.WriteAllText(Path.Combine(section1, "index.md"), "---\ntitle: T\n---");

            string zipPath = Path.Combine(CourseArchiver.BackupsDirectory(coursesDir, "ICS3U"),
                CourseArchiver.TimestampedName("ICS3U-section1", DateTime.Now));
            Directory.CreateDirectory(Path.GetDirectoryName(zipPath)!);
            CourseArchiver.ZipFolder(section1, zipPath);
            var item = ArchivedItem.From(zipPath, "ICS3U")!;

            var refusal = Assert.Throws<CourseRestorer.RestoreException>(
                () => CourseRestorer.Restore(item, coursesDir, Array.Empty<Course>()));
            Assert.Equal("ICS3U is not in Courses & Clubs. Restore the course first, then restore this section into it.", refusal.Message);
            Assert.True(File.Exists(zipPath));   // refusal leaves the archive alone
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }
}

/// <summary>
/// Whole-course backups (row 106): the three zip name forms stay strangers,
/// backing up touches nothing, and a restore replaces the course folder's
/// CONTENTS — never the folder itself, which is Obsidian's vault anchor.
/// </summary>
public class CourseBackupTests
{
    private static string Temp()
    {
        string root = Path.Combine(Path.GetTempPath(), "backup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static Course MakeCourse(string coursesDir, string code)
    {
        string dir = Path.Combine(coursesDir, code);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "course_config.json"),
            $$"""{"course_code":"{{code}}","section_numbers":[1]}""");
        File.WriteAllText(Path.Combine(dir, "Learning Goals.md"), "original goals");
        Directory.CreateDirectory(Path.Combine(dir, ".merged_output"));
        File.WriteAllText(Path.Combine(dir, ".merged_output", "huge.txt"), "rebuildable");
        return Workspace.DiscoverCourses(Path.GetDirectoryName(coursesDir)!).First(c => c.Code == code);
    }

    [Fact]
    public void TheThreeZipNameFormsNeverCrossMatch()
    {
        const string backup = @"C:\x\ICS3U_backup_2026-08-12_101500.zip";
        const string archive = @"C:\x\ICS3U_2026-08-12_101500.zip";
        const string wizard = @"C:\x\2026-08-12_101500.zip";

        Assert.NotNull(BackupItem.From(backup, "ICS3U"));
        Assert.Null(ArchivedItem.From(backup, "ICS3U"));

        Assert.NotNull(ArchivedItem.From(archive, "ICS3U"));
        Assert.Null(BackupItem.From(archive, "ICS3U"));

        Assert.Null(BackupItem.From(wizard, "ICS3U"));
        Assert.Null(ArchivedItem.From(wizard, "ICS3U"));
    }

    /// <summary>#187: two backups inside one second both get a name the
    /// readers parse (the second waits for the next second), so both list and
    /// both count toward pruning.</summary>
    [Fact]
    public void Archive_SameSecondTwice_BothListAndPrune()
    {
        string root = Temp();
        try
        {
            string coursesDir = Path.Combine(root, "courses");
            var course = MakeCourse(coursesDir, "ICS3U");
            string first = CourseArchiver.BackUpCourse(course, coursesDir, new BackupOccasion.TeacherPressedBackUp());
            string second = CourseArchiver.BackUpCourse(course, coursesDir, new BackupOccasion.TeacherPressedBackUp());
            var a = BackupItem.From(first, "ICS3U");
            var b = BackupItem.From(second, "ICS3U");
            Assert.NotNull(a);
            Assert.True(b is not null, $"The second backup's name is not one the readers parse: {Path.GetFileName(second)}");
            Assert.NotEqual(first, second);
            Assert.NotEqual(a!.BackedUpAt, b!.BackedUpAt);
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    [Fact]
    public void BackingUpTouchesNothingAndSkipsTheRebuildableBulk()
    {
        string root = Temp();
        try
        {
            string coursesDir = Path.Combine(root, "courses");
            var course = MakeCourse(coursesDir, "ICS3U");

            string zipPath = CourseArchiver.BackUpCourse(course, coursesDir, new BackupOccasion.TeacherPressedBackUp());

            Assert.True(File.Exists(Path.Combine(course.DirectoryPath, "Learning Goals.md")));
            Assert.NotNull(BackupItem.From(zipPath, "ICS3U"));
            using var zip = System.IO.Compression.ZipFile.OpenRead(zipPath);
            Assert.Contains(zip.Entries, e => e.FullName.EndsWith("Learning Goals.md"));
            Assert.DoesNotContain(zip.Entries, e => e.FullName.Contains(".merged_output"));
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    [Fact]
    public void RestoreReplacesContentsInPlaceKeepsTheFolderAndTheZip()
    {
        string root = Temp();
        try
        {
            string coursesDir = Path.Combine(root, "courses");
            var course = MakeCourse(coursesDir, "ICS3U");
            string zipPath = CourseArchiver.BackUpCourse(course, coursesDir, new BackupOccasion.TeacherPressedBackUp());
            var backup = BackupItem.From(zipPath, "ICS3U")!;

            // The mess an LLM might make: a page rewritten, a stray added.
            File.WriteAllText(Path.Combine(course.DirectoryPath, "Learning Goals.md"), "MANGLED");
            File.WriteAllText(Path.Combine(course.DirectoryPath, "Rogue.md"), "should vanish");
            DateTime folderCreated = Directory.GetCreationTimeUtc(course.DirectoryPath);

            // Archived first, as the door does (RestoreWholeCourse): with no archive the old copy is kept whole since 873-3b1.
            DateTime began = DateTime.UtcNow;
            string archive = CourseArchiver.ArchiveCourseWithoutRemoving(course, coursesDir);
            CourseRestorer.RestoreWholeCourseFrom(backup.FilePath, backup.CourseCode, coursesDir, RestoreSwap.Hooks.Real,
                archivedFirst: archive, archiveBegan: began);

            Assert.Equal("original goals", File.ReadAllText(Path.Combine(course.DirectoryPath, "Learning Goals.md")));
            Assert.False(File.Exists(Path.Combine(course.DirectoryPath, "Rogue.md")));
            // The folder itself never left: same file-system identity for
            // Obsidian's watcher (a recreated folder gets a new creation time).
            Assert.Equal(folderCreated, Directory.GetCreationTimeUtc(course.DirectoryPath));
            Assert.True(File.Exists(zipPath));   // the backup STAYS after restoring
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    /// <summary>
    /// "course restored from a backup" (step 0 of v2.0.0, the mac's #572):
    /// the line carries the code shown and the folder, the zip's file name,
    /// what became of the course as it was (the archive made first, or that
    /// there was none; a restore from Archived uses its archive up, unless
    /// the delete failed), and whether the course is kept for reference as
    /// its settings say after the restore. No page's words, no path.
    /// </summary>
    [Fact]
    public void AWholeCourseRestoreSaysWhatCameBackAndFromWhere()
    {
        string root = Temp();
        try
        {
            string coursesDir = Path.Combine(root, "courses");
            var course = MakeCourse(coursesDir, "ICS3U");
            string zipPath = CourseArchiver.BackUpCourse(course, coursesDir, new BackupOccasion.TeacherPressedBackUp());
            var backup = BackupItem.From(zipPath, "ICS3U")!;
            string archived = CourseArchiver.ArchiveCourseWithoutRemoving(course, coursesDir);
            CourseRestorer.RestoreBackup(backup, coursesDir);

            string line = CourseRestorer.RestoredTrailLine(backup, archived, coursesDir);
            Assert.Equal($"restored ICS3U (ICS3U) from {Path.GetFileName(zipPath)} — the course as it was is in Archived as " +
                         $"{Path.GetFileName(archived)}; a course you teach", line);
            Assert.DoesNotContain(root, line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("original goals", line);
            Assert.EndsWith("there was no course in that folder to archive first; a course you teach",
                            CourseRestorer.RestoredTrailLine(backup, null, coursesDir));

            // From Archived: the archive is used up by the restore.
            var item = ArchivedItem.From(archived, "ICS3U")!;
            File.Delete(archived);
            Assert.Equal($"restored ICS3U (ICS3U) from Archived, {Path.GetFileName(archived)} — that archive is used up; a course you teach",
                         CourseRestorer.RestoredFromArchivedTrailLine(item, coursesDir));
            File.WriteAllText(archived, "still here");
            Assert.Contains("that archive could not be removed and is still listed", CourseRestorer.RestoredFromArchivedTrailLine(item, coursesDir));

            // Kept for reference: the code the teacher reads, then the folder.
            string reference = Path.Combine(coursesDir, "ICS3U-2025");
            Directory.CreateDirectory(reference);
            File.WriteAllText(Path.Combine(reference, "course_config.json"), """{"course_code":"ICS3U","kept_for_reference":true}""");
            var referenceBackup = BackupItem.From(Path.Combine(root, "ICS3U-2025_backup_2026-11-13_101500.zip"), "ICS3U-2025")!;
            Assert.Equal("restored ICS3U (ICS3U-2025) from ICS3U-2025_backup_2026-11-13_101500.zip — there was no course in that folder " +
                         "to archive first; kept for reference", CourseRestorer.RestoredTrailLine(referenceBackup, null, coursesDir));
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    [Fact]
    public void RestoreSurvivesReadonlyFilesAndUntraversableLinks()
    {
        // What a course folder REALLY holds after container builds: readonly
        // droppings and links Directory.Delete(recursive) cannot traverse —
        // the failure seen live before the delete learned to cope.
        string root = Temp();
        try
        {
            string coursesDir = Path.Combine(root, "courses");
            var course = MakeCourse(coursesDir, "ICS3U");
            string zipPath = CourseArchiver.BackUpCourse(course, coursesDir, new BackupOccasion.TeacherPressedBackUp());
            var backup = BackupItem.From(zipPath, "ICS3U")!;

            File.WriteAllText(Path.Combine(course.DirectoryPath, "Learning Goals.md"), "MANGLED");
            string stubborn = Path.Combine(course.DirectoryPath, ".merged_output", "locked.txt");
            File.WriteAllText(stubborn, "readonly dropping");
            File.SetAttributes(stubborn, FileAttributes.ReadOnly);
            try
            {
                // A link like the container's content\Media, when this
                // machine permits creating one (Developer Mode / admin).
                Directory.CreateSymbolicLink(
                    Path.Combine(course.DirectoryPath, ".merged_output", "Media"),
                    Path.Combine(root, "no-such-target"));
            }
            catch { /* the readonly file still exercises the robust delete */ }

            // Archived first, as the door does (RestoreWholeCourse): with no archive the old copy is kept whole since 873-3b1.
            DateTime began = DateTime.UtcNow;
            string archive = CourseArchiver.ArchiveCourseWithoutRemoving(course, coursesDir);
            CourseRestorer.RestoreWholeCourseFrom(backup.FilePath, backup.CourseCode, coursesDir, RestoreSwap.Hooks.Real,
                archivedFirst: archive, archiveBegan: began);

            Assert.Equal("original goals", File.ReadAllText(Path.Combine(course.DirectoryPath, "Learning Goals.md")));
            Assert.False(Directory.Exists(Path.Combine(course.DirectoryPath, ".merged_output")));
        }
        finally
        {
            // The readonly dropping would also stop the cleanup.
            foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                try { File.SetAttributes(file, FileAttributes.Normal); } catch { }
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void DeletingRemovesOnlyTheZip()
    {
        string root = Temp();
        try
        {
            string coursesDir = Path.Combine(root, "courses");
            var course = MakeCourse(coursesDir, "ICS3U");
            string zipPath = CourseArchiver.BackUpCourse(course, coursesDir, new BackupOccasion.TeacherPressedBackUp());
            var backup = BackupItem.From(zipPath, "ICS3U")!;

            CourseRestorer.DeleteBackup(backup);
            Assert.False(File.Exists(zipPath));
            Assert.True(Directory.Exists(course.DirectoryPath));
            Assert.Empty(Workspace.FindBackups(root));
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    [Fact]
    public void BackUpCourse_WithAssistantMaker_AppendsSuffixAndPrunes()
    {
        string root = Temp();
        try
        {
            string coursesDir = Path.Combine(root, "courses");
            var course = MakeCourse(coursesDir, "ICS3U");
            string zipPath = CourseArchiver.BackUpCourse(course, coursesDir, new BackupOccasion.Assistant(2));
            Assert.Contains("_assistant-section2_shared-media.zip", zipPath);   // small since #912 W13a

            var backup = BackupItem.From(zipPath, "ICS3U")!;
            Assert.NotNull(backup);
            Assert.IsType<BackupMaker.Assistant>(backup.Maker);
            Assert.Equal(2, ((BackupMaker.Assistant)backup.Maker).SectionNumber);
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    [Fact]
    public void PruneBackups_KeepsAtMostFiveAssistantBackups_AndNeverPrunesTeacherBackups()
    {
        string root = Temp();
        try
        {
            string coursesDir = Path.Combine(root, "courses");
            var course = MakeCourse(coursesDir, "ICS3U");
            string backupsDir = CourseArchiver.BackupsDirectory(coursesDir, "ICS3U");
            Directory.CreateDirectory(backupsDir);

            // Create 3 teacher backups
            var teacherFiles = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                var stamp = new DateTime(2026, 8, 1, 10, i, 0);
                string file = Path.Combine(backupsDir, CourseArchiver.TimestampedName("ICS3U_backup", stamp));
                File.WriteAllText(file, "teacher");
                teacherFiles.Add(file);
            }

            // Create 8 assistant backups with increasing timestamps
            var assistantFiles = new List<string>();
            for (int i = 0; i < 8; i++)
            {
                var stamp = new DateTime(2026, 8, 2, 10, i, 0);
                string file = Path.Combine(backupsDir, CourseArchiver.TimestampedName("ICS3U_backup", stamp, "_assistant-section1"));
                File.WriteAllText(file, "assistant");
                assistantFiles.Add(file);
            }

            // Run prune
            CourseArchiver.PruneBackups("ICS3U", coursesDir);

            // All 3 teacher backups must survive
            foreach (var tf in teacherFiles)
                Assert.True(File.Exists(tf), $"Teacher backup {tf} was wrongly pruned");

            // Only the 5 newest assistant backups must survive (indices 3, 4, 5, 6, 7)
            for (int i = 0; i < 3; i++)
                Assert.False(File.Exists(assistantFiles[i]), $"Old assistant backup {assistantFiles[i]} should have been pruned");

            for (int i = 3; i < 8; i++)
                Assert.True(File.Exists(assistantFiles[i]), $"New assistant backup {assistantFiles[i]} should have been kept");
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    // ---- A stamp that cannot be true never decides what gets deleted (issue #161) ----

    /// <summary>
    /// Writes <paramref name="count"/> assistant backups whose stamps are
    /// plausible, anchored to <see cref="ArchiveStamp.EarliestPossible"/>
    /// rather than to a date typed here, and returns their paths oldest
    /// first.
    /// </summary>
    private static List<string> WritePlausibleAssistantBackups(string backupsDir, int count)
    {
        var written = new List<string>();
        for (int i = 0; i < count; i++)
        {
            DateTime stamp = ArchiveStamp.EarliestPossible.AddDays(i);
            string file = Path.Combine(backupsDir,
                CourseArchiver.TimestampedName("ICS3U_backup", stamp, "_assistant-section1"));
            File.WriteAllText(file, "assistant");
            written.Add(file);
        }
        return written;
    }

    private static int CountExisting(IEnumerable<string> paths)
    {
        int found = 0;
        foreach (string path in paths)
            if (File.Exists(path)) found++;
        return found;
    }

    /// <summary>
    /// The defect this guard closes. A zip carried from a Mac that wrote its
    /// own calendar into the name — <c>2569-08-09_141530</c>, a Buddhist Mac's
    /// spelling of 2026-08-09 — parses cleanly as the year 2569 and sorts as
    /// the newest thing in the folder. Counted, it takes one of the five kept
    /// places and pushes a REAL backup off the disk.
    ///
    /// <para>The assertion that matters is the count of surviving real
    /// backups, not merely that the 2569 zip is still there: a guard that
    /// worked by refusing to PARSE the name would leave the zip alone and
    /// still delete two real copies instead of one.</para>
    /// </summary>
    [Fact]
    public void PruneBackups_ABackupWhoseStampCannotBeTrue_IsNeitherCountedNorDeleted()
    {
        string root = Temp();
        try
        {
            string coursesDir = Path.Combine(root, "courses");
            MakeCourse(coursesDir, "ICS3U");
            string backupsDir = CourseArchiver.BackupsDirectory(coursesDir, "ICS3U");
            Directory.CreateDirectory(backupsDir);

            var real = WritePlausibleAssistantBackups(backupsDir, CourseArchiver.MostBackupsKept + 1);

            // The one spelling written out here, because it is the whole point
            // of the guard. The rest of the old calendars' spellings arrive as
            // contract data with issue #161 part 2.
            string fromAThaiMac = Path.Combine(backupsDir,
                "ICS3U_backup_2569-08-09_141530_assistant-section1.zip");
            File.WriteAllText(fromAThaiMac, "carried in");
            Assert.NotNull(BackupItem.From(fromAThaiMac, "ICS3U"));   // it IS listed

            CourseArchiver.PruneBackups("ICS3U", coursesDir);

            Assert.True(File.Exists(fromAThaiMac), "A stamp that cannot be true must never be deleted");
            Assert.Equal(CourseArchiver.MostBackupsKept, CountExisting(real));
            Assert.False(File.Exists(real[0]), "The oldest REAL backup is the one that goes");
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    /// <summary>
    /// The other direction: stamps BELOW the floor. Read as Gregorian, the
    /// Japanese, Islamic and Ethiopic spellings all land before Plantoir could
    /// have written anything — the nearest of them years below
    /// <see cref="ArchiveStamp.EarliestPossible"/>. They are kept, and they do
    /// not count toward the five either.
    /// </summary>
    [Fact]
    public void PruneBackups_StampsBelowTheFloor_AreKeptAndDoNotCount()
    {
        string root = Temp();
        try
        {
            string coursesDir = Path.Combine(root, "courses");
            MakeCourse(coursesDir, "ICS3U");
            string backupsDir = CourseArchiver.BackupsDirectory(coursesDir, "ICS3U");
            Directory.CreateDirectory(backupsDir);

            var real = WritePlausibleAssistantBackups(backupsDir, CourseArchiver.MostBackupsKept + 1);

            var tooOld = new List<string>();
            foreach (DateTime stamp in new[]
                     {
                         ArchiveStamp.EarliestPossible.AddSeconds(-1),   // a second below
                         ArchiveStamp.EarliestPossible.AddYears(-7),     // the Ethiopic neighbourhood
                         ArchiveStamp.EarliestPossible.AddYears(-600),   // and the Islamic one
                     })
            {
                string file = Path.Combine(backupsDir,
                    CourseArchiver.TimestampedName("ICS3U_backup", stamp, "_assistant-section1"));
                File.WriteAllText(file, "carried in");
                Assert.NotNull(BackupItem.From(file, "ICS3U"));
                tooOld.Add(file);
            }

            CourseArchiver.PruneBackups("ICS3U", coursesDir);

            Assert.Equal(tooOld.Count, CountExisting(tooOld));
            Assert.Equal(CourseArchiver.MostBackupsKept, CountExisting(real));
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    /// <summary>
    /// A name no parser recognises was already safe — <see cref="BackupItem.From"/>
    /// answers null, so it is never listed, never counted and never deleted —
    /// and this pins it, because the guard added beside it moves the same
    /// decision and could easily have moved this one with it.
    /// </summary>
    [Fact]
    public void PruneBackups_AnUnreadableName_IsNeverListedCountedOrDeleted()
    {
        string root = Temp();
        try
        {
            string coursesDir = Path.Combine(root, "courses");
            MakeCourse(coursesDir, "ICS3U");
            string backupsDir = CourseArchiver.BackupsDirectory(coursesDir, "ICS3U");
            Directory.CreateDirectory(backupsDir);

            var real = WritePlausibleAssistantBackups(backupsDir, CourseArchiver.MostBackupsKept + 1);

            string unreadable = Path.Combine(backupsDir, "ICS3U_backup_sometime_assistant-section1.zip");
            File.WriteAllText(unreadable, "not a stamp");
            Assert.Null(BackupItem.From(unreadable, "ICS3U"));

            CourseArchiver.PruneBackups("ICS3U", coursesDir);

            Assert.True(File.Exists(unreadable), "A name nothing can read must never be deleted");
            Assert.Equal(CourseArchiver.MostBackupsKept, CountExisting(real));
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    /// <summary>
    /// The CEILING, exercised through pruning rather than against
    /// <see cref="ArchiveStamp"/> alone — which is the only thing on disk that
    /// moves when the clock does, and the reason
    /// <see cref="CourseArchiver.PruneBackups"/> takes a <c>now</c> at all.
    ///
    /// <para>The same file is asked about twice with the clock in two places:
    /// three days ahead of the first <c>now</c> it cannot be true, so it is
    /// neither counted nor deleted; with the clock moved forward two days it
    /// is inside the allowance, is counted like any other backup, and being
    /// the newest it keeps its place while the oldest REAL backup goes. A
    /// <c>now</c> that never reached the guard would make the first half of
    /// that wrong, because against the real clock this stamp is in the
    /// past.</para>
    /// </summary>
    [Fact]
    public void PruneBackups_AStampPastTheCeiling_CountsOnceTheClockCatchesUp()
    {
        string root = Temp();
        try
        {
            string coursesDir = Path.Combine(root, "courses");
            MakeCourse(coursesDir, "ICS3U");
            string backupsDir = CourseArchiver.BackupsDirectory(coursesDir, "ICS3U");
            Directory.CreateDirectory(backupsDir);

            DateTime now = ArchiveStamp.EarliestPossible.AddYears(1);
            var real = WritePlausibleAssistantBackups(backupsDir, CourseArchiver.MostBackupsKept + 1);

            DateTime pastTheCeiling = now + ArchiveStamp.FutureAllowance + TimeSpan.FromDays(1);
            string ahead = Path.Combine(backupsDir,
                CourseArchiver.TimestampedName("ICS3U_backup", pastTheCeiling, "_assistant-section1"));
            File.WriteAllText(ahead, "a clock that was wrong");
            Assert.NotNull(BackupItem.From(ahead, "ICS3U"));

            CourseArchiver.PruneBackups("ICS3U", coursesDir, now);

            Assert.True(File.Exists(ahead), "A stamp past the ceiling must never be deleted");
            Assert.Equal(CourseArchiver.MostBackupsKept, CountExisting(real));
            Assert.False(File.Exists(real[0]), "The OLDEST real backup is the one that goes");

            // Move the clock past it. Nothing on disk changed; the answer does.
            CourseArchiver.PruneBackups("ICS3U", coursesDir, now + ArchiveStamp.FutureAllowance);

            Assert.True(File.Exists(ahead), "Now plausible, and the newest, so it is kept");
            Assert.Equal(CourseArchiver.MostBackupsKept - 1, CountExisting(real));

            // WHICH one went, not merely how many are left: counting alone
            // passes a sort that threw away a backup from the middle, and the
            // whole point of the guard is which file the sort is allowed to
            // reach. `real` is written oldest first, so the second prune takes
            // the next-oldest and everything above it stays.
            Assert.False(File.Exists(real[1]), "The next-oldest real backup is the one that goes next");
            for (int i = 2; i < real.Count; i++)
                Assert.True(File.Exists(real[i]), $"A real backup from the middle was deleted: {real[i]}");
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    /// <summary>
    /// Both bounds are INCLUSIVE, and the clock is injected so the ceiling
    /// cannot move between one assertion and the next.
    /// </summary>
    [Fact]
    public void CouldHaveBeenStamped_IsInclusiveAtBothBounds()
    {
        DateTime now = ArchiveStamp.EarliestPossible.AddYears(2);

        Assert.True(ArchiveStamp.CouldHaveBeenStamped(ArchiveStamp.EarliestPossible, now));
        Assert.False(ArchiveStamp.CouldHaveBeenStamped(ArchiveStamp.EarliestPossible.AddSeconds(-1), now));

        Assert.True(ArchiveStamp.CouldHaveBeenStamped(now + ArchiveStamp.FutureAllowance, now));
        Assert.False(ArchiveStamp.CouldHaveBeenStamped(now + ArchiveStamp.FutureAllowance + TimeSpan.FromSeconds(1), now));
    }

    /// <summary>
    /// The two bounds themselves, written out. This is the ONE test here that
    /// holds the literals — everything else asks
    /// <see cref="ArchiveStamp"/> what they are — and it is replaced by the
    /// contract loop in issue #161 part 2, once the mac's
    /// <c>zipNames.couldHaveBeenStamped</c> block reaches dev and both
    /// platforms can go red together on a change to either bound.
    /// </summary>
    [Fact]
    public void CouldHaveBeenStamped_BoundsAreTheOnesTheMacUses()
    {
        Assert.Equal(new DateTime(2025, 1, 1, 0, 0, 0), ArchiveStamp.EarliestPossible);
        Assert.Equal(TimeSpan.FromDays(2), ArchiveStamp.FutureAllowance);
    }
}

/// <summary>
/// The per-window sidebar memory's string forms (row 99): selection and
/// expansion round-trips, unrecognized forms restoring nothing, and the
/// deliberate Windows divergence — no stored state means all-open.
/// </summary>
public class WindowMemoryCodecTests
{
    [Theory]
    [InlineData("course|ICS3U", "course", "ICS3U", 0, "")]
    [InlineData("section|MCV4U|3", "section", "MCV4U", 3, "")]
    [InlineData("archived|abc-123", "archived", "", 0, "abc-123")]
    [InlineData("referenceGroup|made-g-1", "referenceGroup", "", 0, "made-g-1")]
    [InlineData("referenceGroup|year-2025", "referenceGroup", "", 0, "year-2025")]
    [InlineData("archivedGroup|g-1", "archivedGroup", "", 0, "g-1")]
    [InlineData("archivedSection|C:\\a.zip|2", "archivedSection", "", 2, "C:\\a.zip")]
    public void SelectionsRoundTrip(string stored, string kind, string code, int section, string id)
    {
        var decoded = WindowMemoryCodec.ParseSelection(stored)!;
        Assert.Equal(kind, decoded.Kind);
        Assert.Equal(code, decoded.Code);
        Assert.Equal(section, decoded.Section);
        Assert.Equal(id, decoded.Id);
    }

    [Fact]
    public void EncodersProduceWhatTheParserReads()
    {
        Assert.Equal("course|ICS3U", WindowMemoryCodec.EncodeCourse("ICS3U"));
        Assert.Equal("section|MCV4U|3", WindowMemoryCodec.EncodeSection("MCV4U", 3));
        Assert.Equal("archived|x", WindowMemoryCodec.EncodeArchived("x"));
        Assert.Equal("referenceGroup|other", WindowMemoryCodec.EncodeReferenceGroup("other"));
        Assert.Equal("archivedGroup|g-1", WindowMemoryCodec.EncodeArchivedGroup("g-1"));
        Assert.Equal("archivedSection|a.zip|2", WindowMemoryCodec.EncodeArchivedSection("a.zip", 2));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("course|")]
    [InlineData("referenceGroup|")]
    [InlineData("section|ICS3U|zero")]
    [InlineData("section|ICS3U|0")]
    [InlineData("bookmark|whatever")]
    public void UnrecognizedSelectionsRestoreNothing(string? stored) =>
        Assert.Null(WindowMemoryCodec.ParseSelection(stored));

    [Fact]
    public void ExpansionRoundTripsAndNullMeansEverythingOpen()
    {
        Assert.Null(WindowMemoryCodec.EncodeExpandedCourses(null));
        Assert.Null(WindowMemoryCodec.ParseExpandedCourses(null));   // legacy entry: all open

        Assert.Equal("ICS3U,MCV4U", WindowMemoryCodec.EncodeExpandedCourses(new[] { "MCV4U", "ICS3U" }));
        Assert.Equal(new[] { "ICS3U", "MCV4U" },
            WindowMemoryCodec.ParseExpandedCourses("ICS3U,MCV4U")!.OrderBy(c => c));

        // An explicit empty string is "the teacher collapsed everything".
        Assert.Equal("", WindowMemoryCodec.EncodeExpandedCourses(Array.Empty<string>()));
        Assert.Empty(WindowMemoryCodec.ParseExpandedCourses("")!);
    }
}

/// <summary>
/// The cross-window busy registry gating Add Section (row 104). Folder paths
/// are unique per test so the static registry never crosses wires with the
/// lease tests.
/// </summary>
[Collection(SharedActivityState.Name)]
public class CourseActivityTests
{
    private static string Folder() => @"C:\activity-" + Guid.NewGuid().ToString("N");

    [Fact]
    public void PublishesAreScopedToTheirCourseAndFolder()
    {
        string folder = Folder(), other = Folder();
        using var publish = CourseActivity.BeginPublish(folder, "ICS3U", 1);
        Assert.True(CourseActivity.IsPublishing(folder, "ICS3U"));
        Assert.False(CourseActivity.IsPublishing(folder, "ICS4U"));
        Assert.False(CourseActivity.IsPublishing(other, "ICS3U"));   // same code, other folder = other course
    }

    [Fact]
    public void TwoPublishesOfOneCourseEndIndependently()
    {
        string folder = Folder();
        var first = CourseActivity.BeginPublish(folder, "ICS3U", 1);
        var second = CourseActivity.BeginPublish(folder, "ICS3U", 3);
        first.Dispose();
        Assert.True(CourseActivity.IsPublishing(folder, "ICS3U"));   // section 3 still going
        second.Dispose();
        Assert.False(CourseActivity.IsPublishing(folder, "ICS3U"));
        second.Dispose();   // double-dispose is harmless
        Assert.False(CourseActivity.IsPublishing(folder, "ICS3U"));
    }

    [Fact]
    public void BusyReasonNamesWhatStandsInTheWay()
    {
        string folder = Folder();
        Assert.Null(CourseActivity.BusyReason(folder, "ICS3U"));

        var publish = CourseActivity.BeginPublish(folder, "ICS3U", 1);
        Assert.Equal("Available once deploy completed", CourseActivity.BusyReason(folder, "ICS3U"));

        var lease = PreviewLeases.Take(folder, "ICS3U", 2);
        Assert.Equal("Available once preview and deploy complete", CourseActivity.BusyReason(folder, "ICS3U"));

        publish.Dispose();
        Assert.Equal("Available once preview completed", CourseActivity.BusyReason(folder, "ICS3U"));

        PreviewLeases.Release(lease);
        Assert.Null(CourseActivity.BusyReason(folder, "ICS3U"));
    }

    [Fact]
    public void PreviewsCountThroughTheirLeases()
    {
        string folder = Folder();
        var lease = PreviewLeases.Take(folder, "MCV4U", 1);
        Assert.True(CourseActivity.IsPreviewing(folder, "MCV4U"));
        Assert.False(CourseActivity.IsPreviewing(folder, "ICS3U"));
        PreviewLeases.Release(lease);
        Assert.False(CourseActivity.IsPreviewing(folder, "MCV4U"));
    }

    // ---- One folder however it is spelled (#769 item 1, mac #189) ---------

    /// <summary>The same folder by another name: upper case and a trailing separator.</summary>
    private static string Respelled(string folder) => folder.ToUpperInvariant() + System.IO.Path.DirectorySeparatorChar;

    [Fact]
    public void APublishIsFoundUnderASecondSpellingOfItsFolder()
    {
        string folder = Folder();
        using var publish = CourseActivity.BeginPublish(folder, "ICS3U", 2);
        Assert.True(CourseActivity.IsPublishing(Respelled(folder), "ICS3U"));
        Assert.True(CourseActivity.IsPublishingSection(Respelled(folder), "ICS3U", 2));
        Assert.False(CourseActivity.IsPublishingSection(Respelled(folder), "ICS3U", 3));   // still the section
    }

    [Fact]
    public void ALeaseIsFoundUnderASecondSpellingOfItsFolder()
    {
        string folder = Folder();
        var lease = PreviewLeases.Take(Respelled(folder), "MCV4U", 1);
        Assert.True(CourseActivity.IsPreviewing(folder, "MCV4U"));
        PreviewLeases.Release(lease);
        Assert.False(CourseActivity.IsPreviewing(folder, "MCV4U"));
    }

    [Fact]
    public void TwoClaimsOnOneSectionUnderTwoSpellingsCountOnce()
    {
        string folder = Folder();
        int before = CourseActivity.UnderWay().PreviewsBeingBuilt;
        using var window = CourseActivity.BeginPreviewBuild(folder, "ICS4U", 1);
        using var assistant = CourseActivity.BeginPreviewBuild(Respelled(folder), "ICS4U", 1);
        Assert.Equal(before + 1, CourseActivity.UnderWay().PreviewsBeingBuilt);
    }

    [Fact]
    public void ASecondSpellingOfALeasedSectionIsRefusedAndReleasesIt()
    {
        string folder = Folder();
        var lease = PreviewLeases.Take(folder, "ICS3U", 1);
        var refused = Assert.Throws<PreviewLeases.LeaseRefusedException>(
            () => PreviewLeases.Take(Respelled(folder), "ICS3U", 1));
        Assert.Contains("already being previewed in another window", refused.Message);

        // Another section of the same folder, however spelled, gets another port.
        var second = PreviewLeases.Take(Respelled(folder), "ICS3U", 2);
        Assert.NotEqual(lease.Port, second.Port);

        // Release by section, asked under the other spelling, removes it.
        PreviewLeases.Release(Respelled(folder), "ICS3U", 1);
        Assert.DoesNotContain(PreviewLeases.Active, held => ReferenceEquals(held, lease));
        Assert.Contains(PreviewLeases.Active, held => ReferenceEquals(held, second));   // the other section stays
        PreviewLeases.Release(second);
    }

    [Fact]
    public void ARowLeftBehindIsSweptUnderASecondSpelling()
    {
        string folder = Folder();
        object owner = new();
        var lease = PreviewLeases.Take(folder, "ICS3U", 1, owner);
        PreviewLeases.ReleaseLeftBehind(owner, Respelled(folder), "ICS3U", 1);
        Assert.DoesNotContain(PreviewLeases.Active, held => ReferenceEquals(held, lease));
    }

    [Fact]
    public void TheSameSectionInAnotherFolderIsStillAllowed()
    {
        string folder = Folder(), other = Folder();
        var first = PreviewLeases.Take(folder, "ICS3U", 1);
        var second = PreviewLeases.Take(other, "ICS3U", 1);   // compare-two-years: no refusal
        PreviewLeases.Release(other, "ICS3U", 1);
        Assert.Contains(PreviewLeases.Active, held => ReferenceEquals(held, first));   // the other folder's stays
        Assert.DoesNotContain(PreviewLeases.Active, held => ReferenceEquals(held, second));
        PreviewLeases.Release(first);
    }
}

public class BuildFreshnessTests
{
    // The builds root is a TEMP directory handed to every call. These fixtures
    // used to be built under <course>\.merged_output, which is where builds
    // lived before row 290 moved them out of the working folder - so they were
    // testing a location the product had stopped reading. Repointed rather
    // than deleted: three of these rules are the contract's, and
    // HiddenEntriesNeverTriggerRebuilds covers something nothing else does.
    private static string BuiltIndex(string buildsRoot, string code, int section)
    {
        string publicDir = Path.Combine(
            BuildOutputLocation.ForSection(buildsRoot, code, section), "public");
        Directory.CreateDirectory(publicDir);
        return Path.Combine(publicDir, "index.html");
    }

    [Fact]
    public void NeverBuiltNeedsRebuild()
    {
        string root = Path.Combine(Path.GetTempPath(), "fresh-" + Guid.NewGuid());
        try
        {
            var course = SectionAdderTests.MakeCourse(root, "ICS3U", """{"course_code":"ICS3U"}""");
            Assert.True(BuildFreshness.NeedsRebuild(course, 1, Path.Combine(root, "builds")));
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    [Fact]
    public void FreshBuildDoesNotRebuildUntilContentChanges()
    {
        string root = Path.Combine(Path.GetTempPath(), "fresh-" + Guid.NewGuid());
        try
        {
            var course = SectionAdderTests.MakeCourse(root, "ICS3U", """{"course_code":"ICS3U"}""");
            string buildsRoot = Path.Combine(root, "builds");
            string content = Path.Combine(course.DirectoryPath, "section1");
            Directory.CreateDirectory(content);
            File.WriteAllText(Path.Combine(content, "index.md"), "x");
            // The site built AFTER the content, on the real clock (#799): it
            // used to be dated five minutes ahead, which the clock guard now
            // reads as a build dated later than now.
            Thread.Sleep(FreshnessCases.PauseMilliseconds);
            string index = BuiltIndex(buildsRoot, "ICS3U", 1);
            File.WriteAllText(index, "built");
            Assert.False(BuildFreshness.NeedsRebuild(course, 1, buildsRoot));

            Thread.Sleep(FreshnessCases.PauseMilliseconds);
            File.AppendAllText(Path.Combine(content, "index.md"), "\nedited");
            Assert.True(BuildFreshness.NeedsRebuild(course, 1, buildsRoot));
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    [Fact]
    public void HiddenEntriesNeverTriggerRebuilds()
    {
        string root = Path.Combine(Path.GetTempPath(), "fresh-" + Guid.NewGuid());
        try
        {
            var course = SectionAdderTests.MakeCourse(root, "ICS3U", """{"course_code":"ICS3U"}""");
            string buildsRoot = Path.Combine(root, "builds");

            // Obsidian rewrites its own settings constantly; a teacher opening
            // the vault is not a content change. Since #799 this pins EDITING
            // inside a hidden folder, not creating one: making .obsidian at
            // the top changes the course folder's own time, which the rule
            // reads (knownLimits: a hidden entry made at the top builds once).
            // So the folder is there before the build, and edited after it.
            string obsidian = Path.Combine(course.DirectoryPath, ".obsidian");
            Directory.CreateDirectory(obsidian);
            File.WriteAllText(Path.Combine(obsidian, "workspace.json"), "{}");
            Thread.Sleep(FreshnessCases.PauseMilliseconds);
            string index = BuiltIndex(buildsRoot, "ICS3U", 1);
            File.WriteAllText(index, "built");
            Thread.Sleep(FreshnessCases.PauseMilliseconds);
            File.AppendAllText(Path.Combine(obsidian, "workspace.json"), " ");
            File.SetLastWriteTimeUtc(Path.Combine(obsidian, "workspace.json"), DateTime.UtcNow);

            Assert.False(BuildFreshness.NeedsRebuild(course, 1, buildsRoot));
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }

    [Fact]
    public void APreviewBuildIsNeverDeployFresh()
    {
        // Serve mode bakes a live-reload client into every page; deploying it
        // makes the public site knock on ws://localhost and browsers prompt.
        string root = Path.Combine(Path.GetTempPath(), "fresh-" + Guid.NewGuid());
        try
        {
            var course = SectionAdderTests.MakeCourse(root, "ICS3U", """{"course_code":"ICS3U"}""");
            string buildsRoot = Path.Combine(root, "builds");
            // Built after the course, on the real clock (#799): dated ahead,
            // the clean page below would now read as a build dated later than
            // now and rebuild for the clock, not for being a preview's.
            Thread.Sleep(FreshnessCases.PauseMilliseconds);
            string index = BuiltIndex(buildsRoot, "ICS3U", 1);
            // The client as Quartz writes it (#272): a retyped
            // <script>...new WebSocket(...)</script> is (rightly) not matched.
            File.WriteAllText(index, ContractLoader.LoadJson("app-rules.json")["buildFreshness"]!["previewBuild"]!
                ["signature"]!["asQuartzWritesIt"]!.ToString());

            Assert.True(BuildFreshness.BuiltForPreview(Path.GetDirectoryName(index)!));
            Assert.Equal(BuildFreshness.ReasonPreview, BuildFreshness.WhyRebuild(course, 1, buildsRoot));

            File.WriteAllText(index, "a clean production page");
            Assert.False(BuildFreshness.BuiltForPreview(Path.GetDirectoryName(index)!));
            Assert.False(BuildFreshness.NeedsRebuild(course, 1, buildsRoot));
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }
}

public class FolderContainerTests
{
    [Fact]
    public void ContainerNameMatchesTheLauncherDerivation()
    {
        // The launcher hashes the physical path (true casing) + "\n"; the app
        // must agree even when handed a differently-cased path.
        string dir = Path.Combine(Path.GetTempPath(), "MixedCase-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            string physical = FolderContainers.PhysicalPath(dir.ToLowerInvariant());
            byte[] hash = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(physical + "\n"));
            string expected = "teaching-quartz-" + Convert.ToHexString(hash).ToLowerInvariant()[..8];

            Assert.Equal(expected, FolderContainers.ContainerName(dir.ToLowerInvariant()));
            Assert.Equal(expected, FolderContainers.ContainerName(dir.ToUpperInvariant()));
            Assert.Equal(expected, FolderContainers.ContainerName(dir));
            Assert.StartsWith("teaching-quartz-", expected);
            Assert.Equal("teaching-quartz-".Length + 8, expected.Length);
        }
        finally { try { Directory.Delete(dir); } catch { } }
    }

    [Fact]
    public void QuitReleaseStopsContainersThenChecksForIdle()
    {
        var recorded = new List<string[]>();
        FolderContainers.CommandRunnerOverride = recorded.Add;
        try
        {
            FolderContainers.ReleaseEverythingAtQuit(new[] { @"C:\Windows", @"C:\Windows" });
            var command = Assert.Single(recorded);
            string joined = string.Join(" ", command);
            Assert.Contains("docker stop -t 2 teaching-quartz-", joined);
            Assert.Contains("docker ps -q", joined);          // the emptiness check
            Assert.Contains("--terminate", joined);           // only fires when idle (#231: it must ANSWER)
            // De-duplicated: one container name, mentioned once.
            int count = joined.Split("teaching-quartz-").Length - 1;
            Assert.Equal(1, count);
        }
        finally { FolderContainers.CommandRunnerOverride = null; }
    }
}

public class CourseRenamerTests
{
    [Fact]
    public void QuietOutcomeYieldsNoNotice()
    {
        var outcome = new CourseRenamer.Outcome("ICS4U", Array.Empty<int>(), Array.Empty<int>());
        Assert.True(outcome.IsQuiet);
        Assert.Null(CourseRenamer.NoticeAfterRenaming(outcome));
    }

    [Fact]
    public void StoppedSectionsYieldNotice()
    {
        var outcome = new CourseRenamer.Outcome("ICS4U", new[] { 1, 2 }, Array.Empty<int>());
        Assert.False(outcome.IsQuiet);
        var notice = CourseRenamer.NoticeAfterRenaming(outcome);
        Assert.NotNull(notice);
        Assert.Equal("Deploying on a schedule was turned off.", notice.Title);
        Assert.Contains("Sections 1 and 2", notice.Message);
    }

    [Fact]
    public void UnstoppedSectionsYieldErrorNotice()
    {
        var outcome = new CourseRenamer.Outcome("ICS4U", Array.Empty<int>(), new[] { 3 });
        Assert.False(outcome.IsQuiet);
        var notice = CourseRenamer.NoticeAfterRenaming(outcome);
        Assert.NotNull(notice);
        Assert.Equal("A scheduled deploy may still run.", notice.Title);
        Assert.Contains("Section 3", notice.Message);
    }

    [Fact]
    public void RenameUpdatesConfigAndMovesDirectory()
    {
        string workingFolder = Path.Combine(Path.GetTempPath(), "PlantoirRenameTest-" + Guid.NewGuid());
        // The working folder's `courses`, as every teacher's course is in one:
        // the rename is a step, recorded in its working folder.
        string tempDir = Path.Combine(workingFolder, "courses");
        Directory.CreateDirectory(tempDir);
        try
        {
            string courseDir = Path.Combine(tempDir, "ICS3U");
            Directory.CreateDirectory(courseDir);
            string configPath = Path.Combine(courseDir, "course_config.json");
            File.WriteAllText(configPath, "{\n  \"course_code\": \"ICS3U\",\n  \"sections\": [1]\n}\n");

            var config = CourseConfiguration.Load(configPath);
            var course = new Course("ICS3U", courseDir, config);

            var outcome = CourseRenamer.Rename(course, "ICS4U", tempDir, new[] { "ICS3U" });
            Assert.Equal("ICS4U", outcome.NewCode);
            Assert.False(Directory.Exists(courseDir));

            string newDir = Path.Combine(tempDir, "ICS4U");
            Assert.True(Directory.Exists(newDir));
            var newConfig = CourseConfiguration.Load(Path.Combine(newDir, "course_config.json"));
            Assert.Equal("ICS4U", newConfig.CourseCode);
        }
        finally
        {
            try { Directory.Delete(workingFolder, recursive: true); } catch { }
        }
    }
}

public class UnitDayAndSectionIndexTests
{
    [Fact]
    public void UnitDay_ComparesUnitThenDayCorrectly()
    {
        var u1d2 = UnitDay.Parse("Unit 1, Day 2");
        var u1d10 = UnitDay.Parse("Unit 1, Day 10");
        var u2d1 = UnitDay.Parse("Unit 2, Day 1");

        Assert.NotNull(u1d2);
        Assert.NotNull(u1d10);
        Assert.NotNull(u2d1);

        Assert.True(u1d2.Value.CompareTo(u1d10.Value) < 0);
        Assert.True(u1d10.Value.CompareTo(u1d2.Value) > 0);
        Assert.True(u1d10.Value.CompareTo(u2d1.Value) < 0);
        Assert.True(u2d1.Value.CompareTo(u1d10.Value) > 0);
    }

    [Fact]
    public void SectionIndex_TieBreaksSameDateClassesByUnitDay()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "PlantoirSectionIndexTest-" + Guid.NewGuid());
        Directory.CreateDirectory(tempDir);
        try
        {
            string page1 = Path.Combine(tempDir, "Unit 1, Day 1.md");
            string page2 = Path.Combine(tempDir, "Unit 1, Day 2.md");
            File.WriteAllText(page1, "---\ncreated: 2026-09-08\npublish: true\n---\n# Lesson 1");
            File.WriteAllText(page2, "---\ncreated: 2026-09-08\npublish: true\n---\n# Lesson 2");

            string configPath = Path.Combine(tempDir, "course_config.json");
            File.WriteAllText(configPath, "{\n  \"course_code\": \"ICS3U\",\n  \"sections\": [1]\n}\n");
            var config = CourseConfiguration.Load(configPath);
            var course = new Course("ICS3U", tempDir, config);

            string? best = SectionIndex.MostRecentPublished(course, 1, new[] { page1, page2 });
            Assert.Equal(page2, best);

            string? bestReversed = SectionIndex.MostRecentPublished(course, 1, new[] { page2, page1 });
            Assert.Equal(page2, bestReversed);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }
}

public class ProblemReportEnvironmentTests
{
    [Fact]
    public void EnvironmentDescriptions_ArePopulated()
    {
        string app = Plantoir.Core.Scripting.ProblemReportEnvironment.AppDescription;
        string sys = Plantoir.Core.Scripting.ProblemReportEnvironment.SystemDescription;
        string helpers = Plantoir.Core.Scripting.ProblemReportEnvironment.HelperDescription;

        Assert.StartsWith("Plantoir", app);
        Assert.Contains("pid", app);
        Assert.StartsWith("Windows", sys);
        Assert.Contains("cores", sys);
        Assert.Contains("llama.cpp b10435", helpers);
        Assert.Contains(".NET", helpers);
    }
}

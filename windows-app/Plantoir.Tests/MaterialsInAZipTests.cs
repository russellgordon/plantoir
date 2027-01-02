using System.IO.Compression;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1257: a course's materials in the zips made of it, and the readers that
/// pass over them (<c>course-management.json</c> → <c>backups.materials</c>;
/// the mac's <c>MaterialsInAZipTests</c>).
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class MaterialsInAZipTests : MaterialsFixture
{
    private string OnThisDisk(string contractPath) => contractPath.Replace("{workingFolder}", Folder).Replace("{outside}", Outside);

    private string BackUp(BackupOccasion occasion) => CourseArchiver.BackUpCourse(TheCourse(), Courses, occasion);

    private static List<string> MaterialsIn(string zipPath)
    {
        var names = new List<string>();
        using ZipArchive zip = ZipFile.OpenRead(zipPath);
        foreach (ZipArchiveEntry entry in zip.Entries)
            if (entry.FullName.StartsWith("_Materials/", StringComparison.Ordinal) && !entry.FullName.EndsWith('/')) names.Add(entry.FullName);
        return names;
    }

    private void Check(JsonNode? expected, Func<string> make, string what)
    {
        if (expected!.ToString() == "stops")
        {
            Assert.Throws<MaterialsNotCopiedException>(make);
            Assert.False(Directory.Exists(Backups) && Directory.GetFiles(Backups).Length > 0, what + ": a zip was left");
            return;
        }
        List<string> found = MaterialsIn(make());
        if ((bool)expected) Assert.Equal("_Materials/Day 1.docx", Assert.Single(found));
        else Assert.Empty(found);
    }

    [Fact]
    public void TheNameIsTheContracts() => Assert.Equal(Contract["nameInTheZip"]!.ToString(), MaterialsInAZip.NameInTheZip);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void EveryZipHoldsWhatTheContractSays(int index)
    {
        JsonArray cases = Contract["zipCases"]!["cases"]!.AsArray();
        Assert.Equal(6, cases.Count);
        JsonNode one = cases[index]!;
        string recorded = OnThisDisk(one["folder"]!.ToString());
        Record(recorded);
        if (one["onDisk"]?.GetValue<bool>() != false) Write(Path.Combine(MaterialsFolder.LocationOf(Place).Path, "Day 1.docx"), "a handout");

        Check(one["backUpNow"], () => BackUp(new BackupOccasion.TeacherPressedBackUp()), "Back Up Now");
        if (Directory.Exists(Backups))
            foreach (string zip in Directory.GetFiles(Backups)) File.Delete(zip);
        Check(one["archive"], () => CourseArchiver.ArchiveCourseWithoutRemoving(TheCourse(), Courses), "an archive");
        Assert.False((bool)one["madeByPlantoir"]!);
        Assert.Empty(MaterialsIn(BackUp(new BackupOccasion.Assistant(1))));
    }

    /// <summary>Two sections, so one can be removed: its archive holds none.</summary>
    [Fact]
    public void ASectionsArchiveHoldsNone()
    {
        Write(Path.Combine(Place, "course_config.json"), "{\n  \"course_code\" : \"ICS3U\",\n  \"section_numbers\" : [1, 2]\n}\n");
        Write(Path.Combine(Place, "section2", "index.md"), "# Section 2\n");
        Write(Path.Combine(Materials, "Day 1.docx"), "a handout");
        string archive = CourseArchiver.ArchiveAndRemoveSection(TheCourse(), 2, Courses, List());
        Assert.Empty(MaterialsIn(archive));
    }

    [Fact]
    public void TheyGoInWholeButForTheFindersFile()
    {
        Write(Path.Combine(Materials, "Day 1.docx"), "a handout");
        // A zip of a course leaves a folder of this name out. These are a teacher's own.
        Write(Path.Combine(Materials, "build", "été.pdf"), "made from it");
        Write(Path.Combine(Materials, ".DS_Store"), "the Finder's");
        Directory.CreateDirectory(Path.Combine(Materials, "empty"));
        string archive = CourseArchiver.ArchiveCourseWithoutRemoving(TheCourse(), Courses);
        List<string> found = MaterialsIn(archive);
        found.Sort(StringComparer.Ordinal);
        Assert.Equal(new List<string> { "_Materials/Day 1.docx", "_Materials/build/été.pdf" }, found);
        using ZipArchive zip = ZipFile.OpenRead(archive);
        Assert.NotNull(zip.GetEntry("_Materials/empty/"));
    }

    /// <summary>
    /// A folder OneDrive keeps can carry the reparse-point attribute and is not
    /// a link. Made without OneDrive: the Cloud Files API makes the folder a
    /// placeholder, under a sync root of the test's own.
    /// </summary>
    [CloudPlaceholderFact]
    public void AFolderThatOneDriveKeepsGoesIn()
    {
        string kept = Path.Combine(Materials, "Test 1");
        string file = Path.Combine(kept, "Test 1.docx");
        Write(file, "a test");
        try
        {
            Assert.Null(UndoCloudPlaceholders.Make(Materials, kept));
            Assert.True(File.GetAttributes(kept).HasFlag(FileAttributes.ReparsePoint), "the folder does not carry the attribute");
            Assert.Null(new DirectoryInfo(kept).LinkTarget);

            Assert.Equal("_Materials/Test 1/Test 1.docx", Assert.Single(MaterialsIn(CourseArchiver.ArchiveCourseWithoutRemoving(TheCourse(), Courses))));
            Assert.Equal("_Materials/Test 1/Test 1.docx", Assert.Single(MaterialsIn(BackUp(new BackupOccasion.TeacherPressedBackUp()))));
            Assert.Equal(new FileInfo(file).Length, MaterialsInAZip.Bytes(Place));
        }
        finally { UndoCloudPlaceholders.Unregister(Materials); }
    }

    [Fact]
    public void AFolderInsideTheCourseIsInTheZipOnce()
    {
        Record("courses/ICS3U/Handouts");
        Write(Path.Combine(Place, "Handouts", "Day 1.docx"), "a handout");
        string archive = CourseArchiver.ArchiveCourseWithoutRemoving(TheCourse(), Courses);
        Assert.Empty(MaterialsIn(archive));
        using ZipArchive zip = ZipFile.OpenRead(archive);
        Assert.NotNull(zip.GetEntry("ICS3U/Handouts/Day 1.docx"));
    }

    // ---- The copy that stops -----------------------------------------------------------

    [Fact]
    public void ADriveThatIsAwayStopsTheRemovalAndNothingIsChanged()
    {
        string away = FolderOnADriveThatIsAway("Handouts");
        Record(away);
        var stopped = Assert.Throws<MaterialsNotCopiedException>(() => CourseArchiver.ArchiveAndRemoveCourse(TheCourse(), Courses, List()));
        Assert.Equal(Paragraphs(Wording["notCopied"]!["driveIsNotConnected"], folder: "Handouts"), stopped.Paragraphs);
        Assert.True(File.Exists(Path.Combine(Place, "section1", "index.md")));
        Assert.Empty(InArchived());
    }

    [Fact]
    public void AFileThatCannotBeReadIsNamedAndNoZipIsLeft()
    {
        string file = Path.Combine(Materials, "Day 1.docx");
        Write(file, "a handout");
        using IDisposable quick = HeldFiles.PausingWith(_ => { });
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var stopped = Assert.Throws<MaterialsNotCopiedException>(() => BackUp(new BackupOccasion.TeacherPressedBackUp()));
            Assert.Equal(Paragraphs(Wording["notCopied"]!["fileCouldNotBeRead"], folder: "ICS3U Materials", file: "Day 1.docx"), stopped.Paragraphs);
        }
        Assert.Empty(Directory.GetFiles(Backups));
    }

    [Fact]
    public void AFileOpenInAnotherProgramThatLetsItBeReadGoesIn()
    {
        string file = Path.Combine(Materials, "Day 1.docx");
        Write(file, "a handout");
        using var open = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        Assert.Single(MaterialsIn(BackUp(new BackupOccasion.TeacherPressedBackUp())));
    }

    [Fact]
    public void TheWordsWhenNoFileIsKnownAreTheContracts()
    {
        var stopped = new MaterialsNotCopiedException(MaterialsNotCopiedException.Cause.CouldNotBeRead, Materials);
        Assert.Equal(Paragraphs(Wording["notCopied"]!["aFileCouldNotBeRead"], folder: "ICS3U Materials"), stopped.Paragraphs);
    }

    [Fact]
    public void ACopyThatIsNotWholeDoesNotCount()
    {
        string file = Path.Combine(Materials, "Day 1.docx");
        Write(file, "a handout");
        string zipPath = Path.Combine(Root, "made.zip");
        IReadOnlyDictionary<string, string> copied;
        using (ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create)) copied = MaterialsInAZip.Add(zip, Materials);
        MaterialsInAZip.ReadBack(zipPath, Materials, copied);

        File.Delete(zipPath);
        Write(file, "another");
        using (ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create)) MaterialsInAZip.Add(zip, Materials);
        Assert.Throws<MaterialsNotCopiedException>(() => MaterialsInAZip.ReadBack(zipPath, Materials, copied));

        // Every archive and Back Up Now read theirs back, and leave no zip that is not whole.
        CourseArchiver.BeforeTheMaterialsAreReadBack = made =>
        {
            using ZipArchive zip = ZipFile.Open(made, ZipArchiveMode.Update);
            zip.GetEntry("_Materials/Day 1.docx")!.Delete();
        };
        try
        {
            Assert.Throws<MaterialsNotCopiedException>(() => CourseArchiver.ArchiveCourseWithoutRemoving(TheCourse(), Courses));
            Assert.Throws<MaterialsNotCopiedException>(() => BackUp(new BackupOccasion.TeacherPressedBackUp()));
        }
        finally { CourseArchiver.BeforeTheMaterialsAreReadBack = null; }
        Assert.Empty(Directory.GetFiles(Backups));
    }

    /// <summary>The room a restore asks for counts the materials of the course it archives first, and those it unpacks.</summary>
    [Fact]
    public void TheRoomARestoreNeedsCountsTheMaterials()
    {
        Write(Path.Combine(Materials, "Day 1.docx"), new string('a', 50_000));
        Assert.Equal(50_000, MaterialsInAZip.Bytes(Place));
        string zip = CourseArchiver.ArchiveCourseWithoutRemoving(TheCourse(), Courses);
        long withMaterials = RestoreSwap.ArchiveListing.Read(zip)!.UncompressedBytes;
        Directory.Delete(Materials, recursive: true);
        long without = RestoreSwap.ArchiveListing.Read(CourseArchiver.ArchiveCourseWithoutRemoving(TheCourse(), Courses))!.UncompressedBytes;
        Assert.Equal(50_000, withMaterials - without);
    }

    // ---- The readers that pass over them -----------------------------------------------

    /// <summary>A materials folder can hold anything, a course's own names included.</summary>
    private string ZipWithConfusingMaterials()
    {
        Write(Path.Combine(Materials, "course_config.json"), "{\"course_code\":\"XXX1X\",\"kept_for_reference\":true}");
        Write(Path.Combine(Materials, "section7", "index.md"), "not a section");
        return CourseArchiver.ArchiveCourseWithoutRemoving(TheCourse(), Courses);
    }

    [Fact]
    public void WhatACourseHoldsIsReadWithoutThem()
    {
        string zip = ZipWithConfusingMaterials();
        Assert.Equal(1, Assert.Single(OneSectionRestore.ReadFacts(zip).SectionsInside));
        Assert.False(CourseRestorer.IsKeptForReference(Archived(zip)));
        RestoreSwap.ArchiveListing listing = RestoreSwap.ArchiveListing.Read(zip)!;
        Assert.True(listing.HoldsAnything("section1/index.md"));
        Assert.False(listing.HoldsAnything("section7"));
    }

    /// <summary>A zip whose course folder has another name than its file says is read by the one folder in it.</summary>
    [Fact]
    public void TheOneFolderInAZipIsTheCourses()
    {
        string staging = Path.Combine(Root, "staging");
        string course = Path.Combine(staging, "ICS3U");
        Directory.CreateDirectory(course);
        Directory.CreateDirectory(Path.Combine(staging, "_Materials"));
        Assert.Equal(course, CourseRestorer.PayloadIn(staging, "ICS4U"));
    }

    [Fact]
    public void ImportingForReferencePassesOverThem()
    {
        string zip = ZipWithConfusingMaterials();
        string into = Path.Combine(Root, "opened");
        Directory.CreateDirectory(into);
        ReferenceZipSource.Outcome opened = ReferenceZipSource.Open(zip, Courses, into);
        try { Assert.Equal("ICS3U", Path.GetFileName(opened.CourseFolder)); }
        finally { ReferenceZipSource.Remove(opened.OpenedInto); }
    }
}

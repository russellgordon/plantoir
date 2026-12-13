using System.IO.Compression;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// #912 night-4w: every file a restore on Windows puts into a course's Media folder
/// lands under a name Windows allows (Russell's rule, 2026-12-12 pm round 3), every
/// link to it in the course's pages names the new name in the same restore, nothing is
/// shown, and one activity record line is written (pm round 5, Q-N3).
/// <c>course-management.json</c> → <c>backups.picturesWindowsDoesNotAllow</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class PictureNamesWindowsAllowsTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";
    private const string Page = "Concepts/Unit 1/Concept 1.md";

    /// <summary>The part every form of the renaming line holds, one picture or many.</summary>
    private const string LineMark = "Windows does not allow while restoring";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-912-n4w-");

    // MARK: - Computed properties

    private string Courses => Workspace.CoursesDirectory(Path.Combine(_root, "wf"));
    private string CourseFolder => Path.Combine(Courses, Code);
    private string TrailPath => Path.Combine(_root, "activity.txt");

    // MARK: - Initializer

    public PictureNamesWindowsAllowsTests()
    {
        CourseActivity.Reset();
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
        WriteCourse(CourseFolder, "LIVE");
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        CourseActivity.Reset();
        try { CourseRestorer.DeleteTree(_root); } catch { }
    }

    // MARK: - Functions: the tests

    [Theory]
    [InlineData("graph: unit 2.png", "graph- unit 2.png")]
    [InlineData("notes.", "notes")]
    [InlineData("notes ", "notes")]
    [InlineData("con.png", "con-picture.png")]
    [InlineData("CON.png", "CON-picture.png")]
    [InlineData("lpt9", "lpt9-picture")]
    [InlineData("a|b?.png", "a-b-.png")]
    [InlineData("a*b<c>d\"e\\f.png", "a-b-c-d-e-f.png")]
    [InlineData("tab\there.png", "tab-here.png")]
    [InlineData("console.png", "console.png")]
    [InlineData("graph.png", "graph.png")]
    public void TheNamingRule(string name, string expected)
    {
        Assert.Equal(expected, PictureNamesWindowsAllows.NameWindowsAllows(name));
    }

    [Fact]
    public void ATakenNameGoesTheFindersWay()
    {
        string media = Path.Combine(_root, "taken", "Media");
        Write(Path.Combine(media, "graph- unit 2.png"), "already here\n");
        PictureNamesWindowsAllows pictureNames = new();

        string landed = pictureNames.Landed("Media/graph: unit 2.png", Path.Combine(_root, "taken"), isFolder: false);

        Assert.Equal("Media/graph- unit 2 2.png", landed);
        Assert.Equal("already here\n", File.ReadAllText(Path.Combine(media, "graph- unit 2.png")));
    }

    [Fact]
    public void AWholeZipLandsThePictureUnderANameWindowsAllowsAndItsLinksFollow()
    {
        string zip = WholeZip(new Dictionary<string, string>
        {
            ["Media/graph: unit 2.png"] = "BACKUP graph\n",
            ["Media/unit: 2/table?.png"] = "BACKUP table\n",
            [Page] = PageWithLinks(),
        });

        RestoreSwap.Restored restored = CourseRestorer.RestoreWholeCourseFrom(zip, Code, Courses, RestoreSwap.Hooks.Real);

        Assert.Empty(restored.PicturesNotPutBack);
        Assert.Equal("BACKUP graph\n", File.ReadAllText(Path.Combine(CourseFolder, "Media", "graph- unit 2.png")));
        Assert.Equal("BACKUP table\n", File.ReadAllText(Path.Combine(CourseFolder, "Media", "unit- 2", "table-.png")));
        Assert.Equal(PageWithLinksRenamed(), File.ReadAllText(Path.Combine(CourseFolder, Page.Replace('/', Path.DirectorySeparatorChar))));
        // The restore's message is today's: the course it replaced is kept, as any restore says, and the
        // renaming adds no sentence for the teacher.
        Assert.NotNull(restored.KeptWhatWasReplacedAt);
        Assert.Null(restored.KeptWhatTheArchiveMayNotHoldAt);
        Assert.Equal(RestoreWholeCourseWording.KeptWhatWasInTheFolder(Code, restored.KeptWhatWasReplacedAt!),
            RestoreWholeCourseWording.WhatWasKept(restored, Code));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AWholeZipLandsARenamedPictureAndARealOneOfTheSameNameBothWhateverTheirOrder(bool renamedFirst)
    {
        Dictionary<string, string> more = new();
        if (renamedFirst)
        {
            more["Media/a*b.png"] = "BACKUP star\n";
            more["Media/a-b.png"] = "BACKUP hyphen\n";
        }
        else
        {
            more["Media/a-b.png"] = "BACKUP hyphen\n";
            more["Media/a*b.png"] = "BACKUP star\n";
        }
        more[Page] = "![[a*b.png]]\n![[a-b.png]]\n";
        string zip = WholeZip(more);

        CourseRestorer.RestoreWholeCourseFrom(zip, Code, Courses, RestoreSwap.Hooks.Real);

        Assert.Equal("BACKUP hyphen\n", File.ReadAllText(Path.Combine(CourseFolder, "Media", "a-b.png")));
        Assert.Equal("BACKUP star\n", File.ReadAllText(Path.Combine(CourseFolder, "Media", "a-b 2.png")));
        Assert.Equal("![[a-b 2.png]]\n![[a-b.png]]\n", File.ReadAllText(Path.Combine(CourseFolder, Page.Replace('/', Path.DirectorySeparatorChar))));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASmallBackupLandsARenamedPictureAndARealOneOfTheSameNameBothWhateverTheirOrder(bool renamedFirst)
    {
        string payload = Path.Combine(_root, "unpacked", Code);
        Write(Path.Combine(payload, Page.Replace('/', Path.DirectorySeparatorChar)), "![[a*b.png]]\n![[a-b.png]]\n");
        SharedMediaStore store = new(Courses);
        Write(Path.Combine(CourseFolder, "Media", "first.png"), renamedFirst ? "BACKUP star\n" : "BACKUP hyphen\n");
        Write(Path.Combine(CourseFolder, "Media", "second.png"), renamedFirst ? "BACKUP hyphen\n" : "BACKUP star\n");
        SharedMediaStore.Written written = store.WriteSmallBackup(CourseFolder, Code, "ICS3U_backup_2026-12-12_201500_menu-section1_shared-media.zip");
        Assert.Equal("Media/first.png", written.List.Media[0].Path);
        SharedMediaList list = WithPathRenamed(written.List, "Media/first.png", renamedFirst ? "Media/a*b.png" : "Media/a-b.png");
        list = WithPathRenamed(list, "Media/second.png", renamedFirst ? "Media/a-b.png" : "Media/a*b.png");

        SharedMediaRestore restore = store.BeginRestore(list, currentCourseFolder: null);
        try
        {
            SharedMediaRestore.Filled filled = restore.Fill(payload, "ICS3U_backup.zip");
            Assert.Empty(filled.Missing);
        }
        finally
        {
            restore.End();
        }

        Assert.Equal("BACKUP hyphen\n", File.ReadAllText(Path.Combine(payload, "Media", "a-b.png")));
        Assert.Equal("BACKUP star\n", File.ReadAllText(Path.Combine(payload, "Media", "a-b 2.png")));
        Assert.Equal("![[a-b 2.png]]\n![[a-b.png]]\n", File.ReadAllText(Path.Combine(payload, Page.Replace('/', Path.DirectorySeparatorChar))));
    }

    [Fact]
    public void RestoreSectionWritesNoRenamingLineSinceNoPictureReachesTheCourse()
    {
        string zip = WholeZip(new Dictionary<string, string>
        {
            ["Media/graph: unit 2.png"] = "BACKUP graph\n",
            [Page] = PageWithLinks(),
        });

        CourseRestorer.RestoreSection(1, new BackupItem(Code, DateTime.Now, zip), Courses);

        Assert.Equal("BACKUP class\n", File.ReadAllText(Path.Combine(CourseFolder, "section1", "All Classes", "Unit 1, Day 1.md")));
        Assert.Empty(TrailLinesContaining(LineMark));
    }

    [Fact]
    public void ASmallBackupLandsThePictureUnderANameWindowsAllowsAndItsLinksFollow()
    {
        string payload = Path.Combine(_root, "unpacked", Code);
        Write(Path.Combine(payload, Page.Replace('/', Path.DirectorySeparatorChar)), PageWithLinks());
        SharedMediaStore store = new(Courses);
        Write(Path.Combine(CourseFolder, "Media", "graph.png"), "BACKUP graph\n");
        SharedMediaStore.Written written = store.WriteSmallBackup(CourseFolder, Code, "ICS3U_backup_2026-12-12_201500_menu-section1_shared-media.zip");
        SharedMediaList list = WithPathRenamed(written.List, "Media/graph.png", "Media/graph: unit 2.png");

        SharedMediaRestore restore = store.BeginRestore(list, currentCourseFolder: null);
        try
        {
            SharedMediaRestore.Filled filled = restore.Fill(payload, "ICS3U_backup.zip");
            Assert.Empty(filled.Missing);
        }
        finally
        {
            restore.End();
        }

        Assert.Equal("BACKUP graph\n", File.ReadAllText(Path.Combine(payload, "Media", "graph- unit 2.png")));
        string pageText = File.ReadAllText(Path.Combine(payload, Page.Replace('/', Path.DirectorySeparatorChar)));
        Assert.Contains("![[graph- unit 2.png]]", pageText);
        Assert.Contains("![a graph](Media/graph-%20unit%202.png)", pageText);
        Assert.Equal("Media/graph: unit 2.png", list.Media[0].Path);
    }

    /// <summary>
    /// #912 night2-6w: the record line gives how many, never a name (Russell, round 7
    /// Q5: a picture can be named after a student, and the record goes with problem
    /// reports). Two renamed pictures: his two-picture line, letter for letter.
    /// </summary>
    [Fact]
    public void TwoRenamedPicturesWriteTheCountLine()
    {
        string zip = WholeZip(new Dictionary<string, string>
        {
            ["Media/graph: unit 2.png"] = "BACKUP graph\n",
            ["Media/chart?.png"] = "BACKUP chart\n",
            [Page] = "![[graph: unit 2.png]]\n![[chart?.png]]\n",
        });

        CourseRestorer.RestoreWholeCourseFrom(zip, Code, Courses, RestoreSwap.Hooks.Real);

        string expected = "renamed 2 pictures whose names Windows does not allow while restoring ICS3U; "
            + "the pages that show them were changed to match";
        Assert.Single(TrailLinesContaining(expected));
        Assert.Single(TrailLinesContaining(LineMark));
    }

    /// <summary>One renamed picture: the singular of his line ("show it" completes his ellipsis).</summary>
    [Fact]
    public void OneRenamedPictureWritesTheOnePictureLine()
    {
        string zip = WholeZip(new Dictionary<string, string>
        {
            ["Media/graph: unit 2.png"] = "BACKUP graph\n",
            [Page] = "![[graph: unit 2.png]]\n",
        });

        CourseRestorer.RestoreWholeCourseFrom(zip, Code, Courses, RestoreSwap.Hooks.Real);

        string expected = "renamed 1 picture whose name Windows does not allow while restoring ICS3U; "
            + "the pages that show it were changed to match";
        Assert.Single(TrailLinesContaining(expected));
        Assert.Single(TrailLinesContaining(LineMark));
    }

    /// <summary>
    /// The count is of pictures, never of folders (round 7 Q5 names pictures only):
    /// a renamed folder holding three pictures Windows allows moves three pictures, so
    /// the line says three; the folder itself is not counted.
    /// </summary>
    [Fact]
    public void ARenamedFolderCountsThePicturesItHolds()
    {
        string zip = WholeZip(new Dictionary<string, string>
        {
            ["Media/unit: 2/one.png"] = "BACKUP one\n",
            ["Media/unit: 2/two.png"] = "BACKUP two\n",
            ["Media/unit: 2/three.png"] = "BACKUP three\n",
            [Page] = "![[Media/unit: 2/one.png]]\n",
        });

        CourseRestorer.RestoreWholeCourseFrom(zip, Code, Courses, RestoreSwap.Hooks.Real);

        string expected = "renamed 3 pictures whose names Windows does not allow while restoring ICS3U; "
            + "the pages that show them were changed to match";
        Assert.Single(TrailLinesContaining(expected));
        Assert.Single(TrailLinesContaining(LineMark));
    }

    /// <summary>A renamed picture inside a renamed folder is one picture, counted once.</summary>
    [Fact]
    public void ARenamedPictureInARenamedFolderCountsOnce()
    {
        string zip = WholeZip(new Dictionary<string, string>
        {
            ["Media/unit: 2/table?.png"] = "BACKUP table\n",
            [Page] = "![[Media/unit: 2/table?.png]]\n",
        });

        CourseRestorer.RestoreWholeCourseFrom(zip, Code, Courses, RestoreSwap.Hooks.Real);

        string expected = "renamed 1 picture whose name Windows does not allow while restoring ICS3U; "
            + "the pages that show it were changed to match";
        Assert.Single(TrailLinesContaining(expected));
        Assert.Single(TrailLinesContaining(LineMark));
    }

    /// <summary>No old name and no new name reaches the record.</summary>
    [Fact]
    public void TheRecordLineNamesNoPicture()
    {
        string zip = WholeZip(new Dictionary<string, string>
        {
            ["Media/graph: unit 2.png"] = "BACKUP graph\n",
            [Page] = PageWithLinks(),
        });

        CourseRestorer.RestoreWholeCourseFrom(zip, Code, Courses, RestoreSwap.Hooks.Real);

        List<string> lines = TrailLinesContaining(LineMark);
        Assert.Single(lines);
        string[] names = ["graph: unit 2", "graph- unit 2", "table?", "table-", "unit: 2", "unit- 2"];
        foreach (string name in names)
        {
            Assert.DoesNotContain(name, lines[0]);
        }
    }

    [Fact]
    public void ABackupWithOnlyAllowedNamesRestoresAsToday()
    {
        Dictionary<string, string> files = new()
        {
            ["Media/graph.png"] = "BACKUP graph\n",
            ["Media/unit 2/table.png"] = "BACKUP table\n",
            [Page] = "![[graph.png]] and ![t](Media/unit%202/table.png)\n",
        };
        string zip = WholeZip(files);

        CourseRestorer.RestoreWholeCourseFrom(zip, Code, Courses, RestoreSwap.Hooks.Real);

        foreach (KeyValuePair<string, string> file in files)
        {
            Assert.Equal(file.Value, File.ReadAllText(Path.Combine(CourseFolder, file.Key.Replace('/', Path.DirectorySeparatorChar))));
        }
        Assert.Empty(TrailLinesContaining(LineMark));
    }

    // MARK: - Functions: helpers

    /// <summary>An embed as the mac writes it, by name and by path, and a Markdown link percent-encoded; a folder too.</summary>
    private static string PageWithLinks() =>
        "![[graph: unit 2.png]]\n![[Media/graph: unit 2.png|a graph]]\n![a graph](Media/graph%3A%20unit%202.png)\n![[Media/unit: 2/table?.png]]\n";

    private static string PageWithLinksRenamed() =>
        "![[graph- unit 2.png]]\n![[Media/graph- unit 2.png|a graph]]\n![a graph](Media/graph-%20unit%202.png)\n![[Media/unit- 2/table-.png]]\n";

    /// <summary>A whole backup written entry by entry, so it can hold names Windows' own disk cannot.</summary>
    private string WholeZip(Dictionary<string, string> more)
    {
        string zip = Path.Combine(_root, "ICS3U whole " + Guid.NewGuid().ToString("N").Substring(0, 6) + ".zip");
        Dictionary<string, string> files = new()
        {
            ["course_config.json"] = "{\"course_code\": \"ICS3U\", \"tag\": \"BACKUP\"}",
            ["index.md"] = "BACKUP front page\n",
            ["section1/All Classes/Unit 1, Day 1.md"] = "BACKUP class\n",
        };
        foreach (KeyValuePair<string, string> pair in more)
        {
            files[pair.Key] = pair.Value;
        }
        using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            foreach (KeyValuePair<string, string> pair in files)
            {
                ZipArchiveEntry entry = archive.CreateEntry(Code + "/" + pair.Key);
                using StreamWriter writer = new(entry.Open());
                writer.Write(pair.Value);
            }
        }
        return zip;
    }

    private static SharedMediaList WithPathRenamed(SharedMediaList list, string from, string to)
    {
        List<SharedMediaList.MediaFile> media = [];
        foreach (SharedMediaList.MediaFile file in list.Media)
        {
            media.Add(file.Path == from ? file with { Path = to } : file);
        }
        return list with { Media = media };
    }

    private List<string> TrailLinesContaining(string text)
    {
        List<string> found = [];
        if (!File.Exists(TrailPath))
        {
            return found;
        }
        foreach (string line in File.ReadAllLines(TrailPath))
        {
            if (line.Contains(text, StringComparison.Ordinal))
            {
                found.Add(line);
            }
        }
        return found;
    }

    private static void WriteCourse(string folder, string tag)
    {
        Write(Path.Combine(folder, "course_config.json"), $"{{\"course_code\": \"{Code}\", \"tag\": \"{tag}\"}}");
        Write(Path.Combine(folder, "index.md"), tag + " front page\n");
        Write(Path.Combine(folder, "section1", "All Classes", "Unit 1, Day 1.md"), tag + " class\n");
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}

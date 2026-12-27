using System.IO.Compression;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #1002 d, ruling 79 (<c>referenceCourses.groups.archived</c>, <c>theCoursesRow</c>
/// and <c>theSectionsRow</c>): an archived course opens to show its sections,
/// read from the settings inside its zip, and they come back only with it.
/// </summary>
public sealed class ArchivedCourseSectionsTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-archived-sections-");

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    /// <summary>A course's archive holding these settings, or none, and a page.</summary>
    private ArchivedItem AnArchive(string name, JsonNode? settings)
    {
        string path = Path.Combine(_root, name + ".zip");
        using (ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            zip.CreateEntry("ICS3U/");
            Write(zip, "ICS3U/section1/index.md", "# A page\n");
            // A file of the same name further in is a page's neighbour, never the settings.
            Write(zip, "ICS3U/section1/course_config.json", "{\"section_numbers\": [9]}");
            if (settings is not null) Write(zip, "ICS3U/course_config.json", settings.ToJsonString());
        }
        return new ArchivedItem("ICS3U", null, new DateTime(2026, 8, 10, 10, 15, 0), path);
    }

    private static void Write(ZipArchive zip, string name, string text)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open());
        writer.Write(text);
    }

    [Fact]
    public async Task EverySectionCaseIsReadFromARealZip()
    {
        JsonArray cases = ContractLoader.LoadJson("shared-rules.json")["referenceCourses"]!["groups"]!["archived"]!["sectionCases"]!.AsArray();
        Assert.Equal(4, cases.Count);   // the README census counts them
        for (int index = 0; index < cases.Count; index++)
        {
            JsonNode theCase = cases[index]!;
            ArchivedItem item = AnArchive("case" + index, theCase["settings"]);
            var sections = new ArchivedCourseSections();
            await sections.ReadWhenOpened(item);
            Assert.True(theCase["expect"]!.AsArray().Select(number => number!.GetValue<int>()).SequenceEqual(sections.Of(item)),
                        $"{theCase["name"]}: {string.Join(", ", sections.Of(item))}");
        }
    }

    /// <summary>Nothing is under a course until it is opened, and what was read is kept.</summary>
    [Fact]
    public async Task TheSectionsAreReadWhenTheCourseIsOpenedAndOnlyOnce()
    {
        ArchivedItem item = AnArchive("once", new JsonObject { ["section_numbers"] = new JsonArray(1, 2) });
        var sections = new ArchivedCourseSections();
        Assert.Empty(sections.Of(item));
        Assert.True(await sections.ReadWhenOpened(item));
        Assert.Equal(new[] { 1, 2 }, sections.Of(item));

        // One that can be read and names another section, so a second reading would show.
        File.Delete(item.FilePath);
        AnArchive("once", new JsonObject { ["section_numbers"] = new JsonArray(5) });
        Assert.False(await sections.ReadWhenOpened(item), "the zip was read again");
        Assert.Equal(new[] { 1, 2 }, sections.Of(item));
    }

    [Fact]
    public async Task AZipThatCannotBeReadIsTriedAgainAtTheNextOpening()
    {
        ArchivedItem item = AnArchive("again", new JsonObject { ["section_numbers"] = new JsonArray(1, 2) });
        byte[] whole = File.ReadAllBytes(item.FilePath);
        File.WriteAllText(item.FilePath, "not a zip");
        var sections = new ArchivedCourseSections();
        Assert.False(await sections.ReadWhenOpened(item));
        Assert.Empty(sections.Of(item));

        File.WriteAllBytes(item.FilePath, whole);
        Assert.True(await sections.ReadWhenOpened(item));
        Assert.Equal(new[] { 1, 2 }, sections.Of(item));
    }

    /// <summary>A section archived on its own has nothing to open on.</summary>
    [Fact]
    public async Task ASectionArchivedOnItsOwnIsNotRead()
    {
        ArchivedItem section = AnArchive("alone", new JsonObject { ["section_numbers"] = new JsonArray(1, 2) }) with { SectionNumber = 1 };
        var sections = new ArchivedCourseSections();
        Assert.False(await sections.ReadWhenOpened(section));
        Assert.Empty(sections.Of(section));
    }

    /// <summary>Folded until the teacher opens it, and remembered with the window by the archive's file name.</summary>
    [Fact]
    public void ACourseInArchivedIsFoldedUntilItIsOpenedAndRememberedByItsArchive()
    {
        var item = new ArchivedItem("ICS3U", null, DateTime.Now, Path.Combine(_root, "ICS3U_2026-08-10_101500.zip"));
        string key = ArchivedShelf.FoldKey(item);
        Assert.False(ArchivedShelf.IsOpenUntilFolded(key));
        Assert.EndsWith("ICS3U_2026-08-10_101500.zip", key, StringComparison.Ordinal);
        Assert.Contains(key, WindowMemoryCodec.ParseExpandedCourses(WindowMemoryCodec.EncodeExpandedCourses(new[] { key, "ICS3U" }))!);
    }

    [Fact]
    public void ASelectedSectionIsReadBack()
    {
        var selection = new SidebarSelection.ArchivedSection(Path.Combine(_root, "ICS3U_2026-08-10_101500.zip"), 2);
        Assert.Equal(selection, SidebarSelection.Parse(selection.Serialized));
        Assert.Null(SidebarSelection.Parse("archivedSection|a.zip"));
        Assert.Null(SidebarSelection.Parse("archivedSection|a.zip|two"));
    }

    /// <summary>Deleting an archive lets go of the selection on its row or on one of its sections, and of no other.</summary>
    [Fact]
    public void ADeletedArchiveTakesTheSelectionOnItsSectionsWithIt()
    {
        var item = new ArchivedItem("ICS3U", null, DateTime.Now, "a.zip");
        Assert.True(ArchivedShelf.IsAtOrUnder(item, new SidebarSelection.ArchivedEntry("a.zip")));
        Assert.True(ArchivedShelf.IsAtOrUnder(item, new SidebarSelection.ArchivedSection("a.zip", 2)));
        Assert.False(ArchivedShelf.IsAtOrUnder(item, new SidebarSelection.ArchivedSection("b.zip", 2)));
        Assert.False(ArchivedShelf.IsAtOrUnder(item, new SidebarSelection.CourseItem("ICS3U")));
        Assert.False(ArchivedShelf.IsAtOrUnder(item, null));
    }

    // ---- The window, read as source ----------------------------------------------------

    /// <summary>The zip is read when the course opens and never as the list is drawn; a section's row has no menu and its page no button.</summary>
    [Fact]
    public void TheWindowReadsAtTheOpeningAndGivesASectionNoCommand()
    {
        static string Source(params string[] parts) => System.Text.RegularExpressions.Regex.Replace(
            File.ReadAllText(Path.Combine([ContractLoader.RepositoryRoot, "windows-app", "Plantoir", .. parts])), @"\s+", " ");
        string pane = Source("Views", "SidebarPane.xaml.cs"), sections = Source("Views", "SidebarPane.ArchivedSections.cs");
        Assert.Contains("if (row.Archived is { IsCourse: true } archivedCourse) _ = ReadTheSectionsOf(archivedCourse); _foldRuling.Ask();", pane);
        Assert.Equal(2, pane.Split("ReadTheSectionsOf(").Length);
        Assert.Single(sections.Split("ReadWhenOpened(").Skip(1));
        Assert.DoesNotContain("Menu =", sections);
        Assert.Contains("if (ArchivedShelf.IsAtOrUnder(item, Workspace.Selection)) Workspace.Selection = null;", pane);
        Assert.Contains("HighlightTheSelection(); ShowTheChevronOf(row);", pane);
        Assert.Contains("HasUnrealizedChildren=\"{x:Bind OpensOnRowsReadThen}\"", Source("Views", "SidebarPane.xaml"));
        // Its date, then how it comes back (ruling 269.1), in one paragraph.
        Assert.Contains("EmptyState(ArchivedItem.TitleOf(itsCourse.CourseCode, archivedNumber), $\"{itsCourse.Subtitle}. {RestoreWholeCourseWording.RestoreTheCourseForThisSection(itsCourse.CourseCode)}\", null, null);", Source("MainWindow.xaml.cs"));
    }
}

using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #1257: the line on an archive's page that says how to get the materials a
/// restore of it would not bring back (<c>course-management.json</c> →
/// <c>backups.materials.restoreFromArchived</c> and <c>wording.archivePage</c>;
/// the mac's <c>MaterialsHoldTests</c>, <c>testAnArchivesPage…</c> and
/// <c>testAnArchiveIsUnpackedOnce</c>).
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ArchivedMaterialsTests : MaterialsFixture
{
    private string Handout => Path.Combine(Materials, "Unit 1", "Day 1.docx");

    private ArchivedItem AnArchive() => Archived(CourseArchiver.ArchiveCourseWithoutRemoving(TheCourse(), Courses));

    private string? Kept(ArchivedMaterials archived, ArchivedItem item) =>
        archived.FolderKept(item, Place, CancellationToken.None).GetAwaiter().GetResult();

    [Fact]
    public void TheLineIsTheContracts() =>
        Assert.Equal(Spelled(Wording["archivePage"], folder: "ICS3U Materials"), RestoreWholeCourseWording.ArchiveHoldsOtherMaterials("ICS3U Materials"));

    /// <summary>A missing file, one of another size, and one of the same size that holds something else.</summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData("a longer handout", true)]
    [InlineData("a HANDOUT", true)]
    [InlineData("a handout", false)]
    public void ItNamesTheFolderThatLacksAFileOrHasAnotherVersion(string? now, bool isNamed)
    {
        Write(Handout, "a handout");
        ArchivedItem item = AnArchive();
        if (now is null) File.Delete(Handout);
        else Write(Handout, now);
        Write(Path.Combine(Materials, "newer.docx"), "made since, which counts for nothing");
        Assert.Equal(isNamed ? Materials : null, Kept(new ArchivedMaterials(), item));
    }

    [Fact]
    public void ItSaysNothingWhenTheFolderIsRenamedOrTheArchiveHoldsNone()
    {
        ArchivedItem without = AnArchive();
        Write(Handout, "a handout");
        Assert.Null(Kept(new ArchivedMaterials(), without));
        string place = Path.Combine(Outside, "Handouts");
        Record(place);
        Write(Path.Combine(place, "Day 1.docx"), "as archived");
        ArchivedItem item = AnArchive();
        // The folder the archive records counts, not the one the course uses now.
        Record("ICS3U Materials");
        Write(Path.Combine(place, "Day 1.docx"), "changed since");
        Assert.Equal(place, Kept(new ArchivedMaterials(), item));
        Directory.Move(place, Path.Combine(Outside, "Older"));
        Assert.Null(Kept(new ArchivedMaterials(), item));
    }

    /// <summary>It comes back beside the course that is there, and brings its own.</summary>
    [Fact]
    public void AnArchiveKeptForReferenceSaysNothing()
    {
        Write(Path.Combine(Place, "course_config.json"),
            "{\"course_code\": \"ICS3U\", \"section_numbers\": [1], \"kept_for_reference\": true, \"reference_school_year\": 2025}");
        Write(Handout, "a handout");
        ArchivedItem item = AnArchive();
        File.Delete(Handout);
        Assert.Null(Kept(new ArchivedMaterials(), item));
    }

    /// <summary>The zip taken away, the folder is still compared with what it held, as often as the folder changes.</summary>
    [Fact]
    public void AnArchiveIsReadOnce()
    {
        Write(Handout, "quiz");
        ArchivedItem item = AnArchive();
        var archived = new ArchivedMaterials();
        Assert.Null(Kept(archived, item));
        File.Move(item.FilePath, Path.Combine(Root, "away.zip"));
        DateTime then = File.GetLastWriteTimeUtc(Handout);
        // As long as the one archived, so that only what is in it differs.
        Write(Handout, "quit");
        File.SetLastWriteTimeUtc(Handout, then.AddMinutes(1));
        Assert.Equal(Materials, Kept(archived, item));
        Write(Handout, "quiz");
        File.SetLastWriteTimeUtc(Handout, then.AddMinutes(2));
        Assert.Null(Kept(archived, item));
        File.Delete(Handout);
        Assert.Equal(Materials, Kept(archived, item));
    }

    [Fact]
    public async Task ALookNobodyWaitsForStops()
    {
        Write(Handout, "a handout");
        ArchivedItem item = AnArchive();
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ArchivedMaterials().FolderKept(item, Place, stop.Token));
    }

    // ---- The line on the page ----------------------------------------------------------

    private static ArchivedItem Named(string file) => new(Code, null, default, file);

    /// <summary>An archive selected after another has its own usual line at once, and the look at the first is stopped.</summary>
    [Fact]
    public async Task APageNeverShowsTheLineOfTheArchiveBefore()
    {
        ArchivedItem first = Named(@"C:\first.zip"), second = Named(@"C:\second.zip"), third = Named(@"C:\third.zip");
        var secondsAnswer = new TaskCompletionSource<string?>();
        CancellationToken secondsToken = default;
        var line = new ArchivedItemLine((item, _, token) =>
        {
            if (item == second) { secondsToken = token; return secondsAnswer.Task; }
            return Task.FromResult<string?>(item == first ? @"C:\wf\Handouts" : null);
        });
        string said = RestoreWholeCourseWording.ArchiveHoldsOtherMaterials("Handouts");

        Assert.Equal("usual", line.Text(first, Place, "usual"));
        Assert.True(await line.Look(first, Place, again: false));
        Assert.Equal(said, line.Text(first, Place, "usual"));
        Assert.Equal("usual", line.Text(second, Place, "usual"));
        Assert.Equal("usual", line.Text(first, null, "usual"));

        Task<bool> look = line.Look(second, Place, again: false);
        // Drawn again meanwhile: the look under way is left to finish.
        Assert.False(await line.Look(second, Place, again: false));
        Assert.False(secondsToken.IsCancellationRequested);
        Assert.True(await line.Look(third, Place, again: false));
        Assert.True(secondsToken.IsCancellationRequested);
        secondsAnswer.SetResult(@"C:\wf\Handouts");
        Assert.False(await look);
        Assert.Equal("usual", line.Text(second, Place, "usual"));
        Assert.Equal("usual", line.Text(third, Place, "usual"));
    }

    /// <summary>The page looks when it is shown and when the window comes to the front, and stops when it goes.</summary>
    [Fact]
    public void ThePageLooksWhenItIsShownAndWhenTheWindowComesToTheFront()
    {
        string window = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.xaml.cs"));
        int activated = window.IndexOf("Workspace.NoteBecameKey();", StringComparison.Ordinal);
        int again = window.IndexOf("_ = LookAtTheArchivesMaterials(again: true);", StringComparison.Ordinal);
        Assert.True(activated > 0 && again > activated && again - activated < 600, "a window coming to the front does not look");
        Assert.Contains("EmptyState(item.Title, LineOfAnArchive(item),", window);
        Assert.Contains("_ = LookAtTheArchivesMaterials(again: false);", window);
        Assert.Contains("if (Workspace.Selection is not SidebarSelection.ArchivedEntry) _archivedLine.Stop();", window);
    }
}

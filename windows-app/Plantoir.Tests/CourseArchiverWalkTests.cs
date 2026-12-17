using System.IO.Compression;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// Guards the move of <c>CourseArchiver.AddFolder</c>'s two tests (an excluded
/// name; a directory reparse point) into the one predicate the small backup's
/// walk shares (#912 W4): the whole zip leaves out exactly what it left out
/// before. The expected entries are written out literally. Green before and
/// after the move.
/// </summary>
public sealed class CourseArchiverWalkTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-912-zip-");

    // ---- Initializer ---------------------------------------------------------------

    public void Dispose()
    {
        ReferenceFixtures.Remove(_root);
    }

    // ---- Functions -----------------------------------------------------------------

    [Fact]
    public void TheWholeZipLeavesOutWhatItDidBefore()
    {
        string course = Path.Combine(_root, "C1");
        Write(Path.Combine(course, "page.md"));
        Write(Path.Combine(course, ".DS_Store"));
        foreach (string name in CourseArchiver.ExcludedFromArchives)
        {
            if (name == ".DS_Store")
            {
                continue;
            }
            Write(Path.Combine(course, name, "inside.txt"));
            Write(Path.Combine(course, "sub", "deeper", name, "inside.txt"));
            Write(Path.Combine(course, "files", name));
        }
        Write(Path.Combine(course, "sub", "keep.txt"));
        Write(Path.Combine(course, "Media", "a.png"));
        string outside = Path.Combine(_root, "outside");
        Write(Path.Combine(outside, "far.txt"));
        ReferenceFixtures.Junction(Path.Combine(course, "linked"), outside);
        ReferenceFixtures.Junction(Path.Combine(course, "Media", "linked"), outside);

        string zip = Path.Combine(_root, "whole.zip");
        CourseArchiver.ZipFolder(course, zip);

        List<string> entries = [];
        using (ZipArchive archive = ZipFile.OpenRead(zip))
        {
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                entries.Add(entry.FullName);
            }
        }
        entries.Sort(StringComparer.Ordinal);
        // Every folder's own entry too, as the mac's zip -r writes them (#949 S2a review, M1); never a link's.
        Assert.Equal(["C1/", "C1/Media/", "C1/Media/a.png", "C1/files/", "C1/page.md", "C1/sub/", "C1/sub/deeper/", "C1/sub/keep.txt"], entries);
    }

    // ---- Helpers -------------------------------------------------------------------

    private static void Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
    }
}

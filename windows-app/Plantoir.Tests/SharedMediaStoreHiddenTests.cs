using System.Text.RegularExpressions;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// #912 (E), Russell's ruling of 2026-12-12 (round 4, "#912 sweep (<c>.shared-media</c> on
/// Windows): Yes, marked hidden when Plantoir makes it."): whenever Plantoir on Windows
/// creates <c>courses\_backups\.shared-media\</c>, it marks that folder Hidden at once; a
/// store that already exists keeps the attributes it has. Only the store folder is marked,
/// and nothing that reads the store changes. Every test runs on a scratch working folder
/// whose attributes are cleared in tear-down.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class SharedMediaStoreHiddenTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";
    private const string PictureText = "the diagram's bytes\n";

    private readonly SectionSwapFixture _fixture = new();

    // MARK: - Computed properties

    private string StoreFolder => Path.Combine(_fixture.CoursesDir, SharedMediaNames.BackupsFolder, SharedMediaNames.StoreFolder);
    private string Picture => Path.Combine(_fixture.CourseDir, "Media", "diagram.png");
    private static string CoreFolder => Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core");

    // MARK: - Initializer

    public SharedMediaStoreHiddenTests()
    {
        CourseActivity.Reset();
        ActivityTrail.SetCustomLogPathForTesting(_fixture.TrailPath);
        Directory.CreateDirectory(Path.GetDirectoryName(Picture)!);
        File.WriteAllText(Picture, PictureText);
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        CourseActivity.Reset();
        ClearEveryAttributeUnder(_fixture.Folder);
        _fixture.Dispose();
    }

    // MARK: - Functions: the tests

    [Fact]
    public void TheFirstSmallBackupMakesTheStoreHidden()
    {
        Assert.False(Directory.Exists(StoreFolder), "the scratch working folder already had a store");

        BackUpBeforeAnAction();

        Assert.True(Directory.Exists(StoreFolder), "the small backup made no store");
        Assert.True(IsHidden(StoreFolder), "the store Plantoir made is not Hidden");
    }

    [Fact]
    public void KeepingForUndoMakesTheStoreHidden()
    {
        Assert.False(Directory.Exists(StoreFolder), "the scratch working folder already had a store");
        SharedMediaStore store = new SharedMediaStore(_fixture.CoursesDir);

        store.KeepForUndo("THIS-PC-41", new HashSet<string>(), DateTimeOffset.UtcNow);

        Assert.True(Directory.Exists(StoreFolder), "keeping for Undo made no store");
        Assert.True(IsHidden(StoreFolder), "the store Undo's keep made is not Hidden");
    }

    /// <summary>Guard: a store that is already there (one OneDrive brought in from a Mac) keeps its attributes.</summary>
    [Fact]
    public void AStoreThatAlreadyExistsKeepsItsAttributes()
    {
        Directory.CreateDirectory(StoreFolder);
        Assert.False(IsHidden(StoreFolder), "the test's own store started Hidden");

        BackUpBeforeAnAction();

        Assert.False(IsHidden(StoreFolder), "a store that already existed was marked Hidden");
    }

    /// <summary>Guard: only the store folder is marked; what is inside it keeps its own attributes.</summary>
    [Fact]
    public void OnlyTheStoreFolderIsMarked()
    {
        BackUpBeforeAnAction();

        string[] inside =
        [
            Path.Combine(StoreFolder, SharedMediaNames.FilesFolder),
            Path.Combine(StoreFolder, SharedMediaNames.ListsFolder),
            Path.Combine(StoreFolder, SharedMediaNames.PendingFolder),
        ];
        foreach (string folder in inside)
        {
            Assert.True(Directory.Exists(folder), folder + " was not made");
            Assert.False(IsHidden(folder), folder + " was marked Hidden");
        }
        string lockPath = Path.Combine(StoreFolder, SharedMediaNames.Lock);
        if (File.Exists(lockPath))
        {
            Assert.False(IsHidden(lockPath), "the store's lock file was marked Hidden");
        }
    }

    /// <summary>Guard: a hidden store is read as before, by Backups' list and by a whole-course restore.</summary>
    [Fact]
    public void AHiddenStoreIsReadAsBefore()
    {
        string zipPath = BackUpBeforeAnAction();
        Directory.Delete(Path.Combine(_fixture.CourseDir, "Media"), recursive: true);

        bool listed = false;
        foreach (BackupItem item in Workspace.FindBackups(_fixture.Folder))
        {
            if (item.FilePath == zipPath && item.IsSmall)
            {
                listed = true;
            }
        }
        Assert.True(listed, "Backups does not list the small backup");

        RestoreSwap.Restored restored = CourseRestorer.RestoreWholeCourseFrom(zipPath, Code, _fixture.CoursesDir, RestoreSwap.Hooks.Real);

        Assert.Empty(restored.PicturesNotPutBack);
        Assert.Equal(PictureText, File.ReadAllText(Picture));
    }

    /// <summary>
    /// A source read of <c>Plantoir.Core</c>, comments stripped: every
    /// <c>Directory.CreateDirectory</c> whose argument can be the store folder or a folder
    /// inside it goes through <c>SharedMediaStore.MakeTheStoreFolder</c> first, in the same
    /// member; every other one in <c>SharedMedia</c> is listed with why it is not the store;
    /// and no file outside <c>SharedMedia</c> names the store folder.
    /// </summary>
    [Fact]
    public void NoPathMakesTheStoreUnmarked()
    {
        Dictionary<string, string> theStore = new(StringComparer.Ordinal)
        {
            ["SharedMedia/SharedMediaStore.cs|storeFolder"] = "MakeTheStoreFolder itself",
            ["SharedMedia/SharedMediaStore.cs|FilesFolder"] = "CreateStoreFolders",
            ["SharedMedia/SharedMediaStore.cs|ListsFolder"] = "CreateStoreFolders",
            ["SharedMedia/SharedMediaStore.cs|PendingFolder"] = "CreateStoreFolders",
            ["SharedMedia/SharedMediaStore.cs|group"] = "Keep: a kept file's group folder under files",
            ["SharedMedia/SharedMediaLock.cs|Path.GetDirectoryName(Path.GetFullPath(lockPath))!"] = "Shared: the lock's own folder, which is the store",
        };
        Dictionary<string, string> notTheStore = new(StringComparer.Ordinal)
        {
            ["SharedMedia/SharedMediaStore.cs|courseBackupsFolder"] = "the course's own folder in _backups, beside the store",
            ["SharedMedia/SharedMediaRestore.cs|payload"] = "the unpacked course in staging",
            ["SharedMedia/SharedMediaRestore.cs|folder"] = "a Media folder inside the unpacked course in staging",
        };

        List<string> faults = [];
        HashSet<string> found = new(StringComparer.Ordinal);
        Regex memberStart = new(@"\n    (?:public|internal|private|protected)\s");
        foreach (string file in Directory.EnumerateFiles(CoreFolder, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(CoreFolder, file).Replace('\\', '/');
            if (relative.StartsWith("bin/", StringComparison.Ordinal) || relative.StartsWith("obj/", StringComparison.Ordinal))
            {
                continue;
            }
            string code = UndoWriterScanTests.WithoutComments(File.ReadAllText(file), relative).Replace("\r\n", "\n");
            bool inSharedMedia = relative.StartsWith("SharedMedia/", StringComparison.Ordinal);
            if (!inSharedMedia)
            {
                if (code.Contains(".StoreFolder", StringComparison.Ordinal) || code.Contains(".shared-media", StringComparison.Ordinal))
                {
                    faults.Add(relative + " names the store folder outside SharedMedia");
                }
                continue;
            }
            const string Call = "Directory.CreateDirectory(";
            int at = code.IndexOf(Call, StringComparison.Ordinal);
            while (at >= 0)
            {
                string argument = ArgumentAt(code, at + Call.Length);
                string key = relative + "|" + argument;
                found.Add(key);
                if (theStore.ContainsKey(key))
                {
                    string before = code.Substring(0, at);
                    int lastMake = before.LastIndexOf("MakeTheStoreFolder(", StringComparison.Ordinal);
                    MatchCollection members = memberStart.Matches(before);
                    int lastMember = members.Count == 0 ? -1 : members[members.Count - 1].Index;
                    if (lastMake < 0 || lastMake < lastMember)
                    {
                        faults.Add(key + " (" + theStore[key] + ") does not go through MakeTheStoreFolder first");
                    }
                }
                else if (!notTheStore.ContainsKey(key))
                {
                    faults.Add(key + " is a new folder made in SharedMedia: list it as the store or not");
                }
                at = code.IndexOf(Call, at + Call.Length, StringComparison.Ordinal);
            }
        }
        foreach (string key in theStore.Keys)
        {
            if (!found.Contains(key))
            {
                faults.Add(key + " (" + theStore[key] + ") was not found");
            }
        }
        foreach (string key in notTheStore.Keys)
        {
            if (!found.Contains(key))
            {
                faults.Add(key + " (" + notTheStore[key] + ") was not found: a stale entry");
            }
        }

        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    // MARK: - Functions: helpers

    /// <summary>A small backup of the course, made as Plantoir makes one before an action; its zip's path.</summary>
    private string BackUpBeforeAnAction() =>
        CourseArchiver.BackUpCourse(_fixture.Course(), _fixture.CoursesDir, new BackupOccasion.BeforeAnAction());

    private static bool IsHidden(string path) => File.GetAttributes(path).HasFlag(FileAttributes.Hidden);

    /// <summary>The call's argument text, up to its matching closing bracket, trimmed.</summary>
    private static string ArgumentAt(string code, int start)
    {
        int depth = 1;
        int index = start;
        while (index < code.Length)
        {
            char letter = code[index];
            if (letter == '(')
            {
                depth++;
            }
            else if (letter == ')')
            {
                depth--;
                if (depth == 0)
                {
                    break;
                }
            }
            index++;
        }
        return code.Substring(start, index - start).Trim();
    }

    /// <summary>Clears Hidden (and every other attribute) on everything under the scratch folder, so it deletes cleanly.</summary>
    private static void ClearEveryAttributeUnder(string root)
    {
        if (!Directory.Exists(root))
        {
            return;
        }
        try
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(root, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = true }))
            {
                try
                {
                    FileAttributes now = File.GetAttributes(entry);
                    File.SetAttributes(entry, now.HasFlag(FileAttributes.Directory) ? FileAttributes.Directory : FileAttributes.Normal);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}

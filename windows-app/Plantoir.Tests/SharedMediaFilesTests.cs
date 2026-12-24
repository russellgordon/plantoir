using System.Text;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// The store's file steps on Windows (#912 W4): the SHA-256 in the contract's
/// form; a copy made under a NEW temporary <c>.incoming-&lt;uuid&gt;</c> name,
/// re-hashed, flushed, then renamed over whatever is under its final name (the
/// mac's keep; only W5's finished zip is renamed refusing an existing name); a copy never
/// carrying the read-only attribute (785b-5b0's rule where NTFS has it). A
/// translation of the mac's <c>SharedMediaStoreTests</c>
/// (<c>testASmallBackupOfALockedCourseIsKeptAndPutBack</c>, the copy's half;
/// <c>testTheStoresTemporaryFilesAreRemovableAfterAFailure</c>).
/// </summary>
public sealed class SharedMediaFilesTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-912-files-");

    // ---- Initializer ---------------------------------------------------------------

    public void Dispose()
    {
        foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            try { File.SetAttributes(file, FileAttributes.Normal); } catch { }
        }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions -----------------------------------------------------------------

    [Fact]
    public void TheChecksumIsTheContractsForm()
    {
        string file = Path.Combine(_root, "abc.txt");
        File.WriteAllBytes(file, Encoding.ASCII.GetBytes("abc"));

        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            SharedMediaFiles.Checksum(file));
    }

    /// <summary>
    /// #1043: a picture another program is writing is waited for, whether or not
    /// that program lets it be deleted meanwhile; one that stays held is given
    /// up after the pauses, and one that is not there is not waited for.
    /// </summary>
    [Theory]
    [InlineData(FileShare.Read)]
    [InlineData(FileShare.Read | FileShare.Delete)]
    public void APictureBeingWrittenIsWaitedFor(FileShare shared)
    {
        string file = Path.Combine(_root, "abc.png");
        File.WriteAllBytes(file, Encoding.ASCII.GetBytes("abc"));
        int pauses = 0;

        var writing = new FileStream(file, FileMode.Open, FileAccess.Write, shared);
        using (HeldFiles.PausingWith(_ => { pauses++; writing.Dispose(); }))
            Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
                         SharedMediaFiles.ChecksumWaitingForAHold(file));
        Assert.Equal(1, pauses);

        pauses = 0;
        using (new FileStream(file, FileMode.Open, FileAccess.Write, shared))
        using (HeldFiles.PausingWith(_ => pauses++))
            Assert.Null(SharedMediaFiles.ChecksumWaitingForAHold(file));
        Assert.Equal(HeldFiles.Pauses.Count, pauses);

        pauses = 0;
        using (HeldFiles.PausingWith(_ => pauses++))
            Assert.Null(SharedMediaFiles.ChecksumWaitingForAHold(Path.Combine(_root, "not-there.png")));
        Assert.Equal(0, pauses);
    }

    [Fact]
    public void ACopyArrivesUnderATemporaryNameThenItsOwn()
    {
        string source = Path.Combine(_root, "graph.png");
        File.WriteAllText(source, "picture bytes");
        string store = Path.Combine(_root, "store");
        Directory.CreateDirectory(store);
        string? seenTemporary = null;
        string? bytesWhenSeen = null;
        bool finalExistedWhenSeen = true;
        string checksum = SharedMediaFiles.Checksum(source)!;

        bool kept = SharedMediaFiles.KeepCopy(source, store, checksum, checksum, copied: (string temporary) =>
        {
            seenTemporary = temporary;
            bytesWhenSeen = File.ReadAllText(temporary);
            finalExistedWhenSeen = File.Exists(Path.Combine(store, checksum));
        });

        Assert.True(kept);
        Assert.NotNull(seenTemporary);
        Assert.StartsWith(SharedMediaFiles.IncomingPrefix, Path.GetFileName(seenTemporary!), StringComparison.Ordinal);
        Assert.Equal(store, Path.GetDirectoryName(seenTemporary));
        Assert.Equal("picture bytes", bytesWhenSeen);
        Assert.False(finalExistedWhenSeen);
        Assert.Equal("picture bytes", File.ReadAllText(Path.Combine(store, checksum)));
        Assert.Equal([checksum], NamesIn(store));
    }

    [Fact]
    public void ACopyNeverCarriesTheReadOnlyAttribute()
    {
        string source = Path.Combine(_root, "locked.png");
        File.WriteAllText(source, "kept for reference");
        File.SetAttributes(source, File.GetAttributes(source) | FileAttributes.ReadOnly);
        string store = Path.Combine(_root, "store");
        Directory.CreateDirectory(store);
        string checksum = SharedMediaFiles.Checksum(source)!;

        Assert.True(SharedMediaFiles.KeepCopy(source, store, checksum, checksum));

        string copy = Path.Combine(store, checksum);
        Assert.Equal((FileAttributes)0, File.GetAttributes(copy) & FileAttributes.ReadOnly);
        Assert.NotEqual((FileAttributes)0, File.GetAttributes(source) & FileAttributes.ReadOnly);
        File.Delete(copy);
        Assert.False(File.Exists(copy));
    }

    [Fact]
    public void TheRefusingRenameNeverOverwritesAnExistingName()
    {
        // The mac's moveRefusingAnExistingName (RENAME_EXCL), used only for a
        // small backup's finished zip (W5); never for a kept file.
        string store = Path.Combine(_root, "store");
        Directory.CreateDirectory(store);
        string temporary = Path.Combine(store, SharedMediaFiles.IncomingPrefix + Guid.NewGuid().ToString("D"));
        string final = Path.Combine(store, "taken");
        File.WriteAllText(temporary, "new");
        File.WriteAllText(final, "old");

        SharedMediaProblem problem = Assert.Throws<SharedMediaProblem>(
            () => SharedMediaFiles.MoveRefusingAnExistingName(temporary, final));

        Assert.Equal(SharedMediaProblemCase.NameAlreadyTaken, problem.Case);
        Assert.Equal("taken", problem.Named);
        Assert.Equal("new", File.ReadAllText(temporary));
        Assert.Equal("old", File.ReadAllText(final));
        File.Delete(temporary);
        Assert.False(File.Exists(temporary));
    }

    [Fact]
    public void ADamagedKeptFileIsReplacedByTheCheckedCopy()
    {
        // The mac's keep renames its checked copy over whatever is under the final
        // name (renameat replaces it), so a damaged kept file is mended.
        string source = Path.Combine(_root, "graph.png");
        File.WriteAllText(source, "picture");
        string checksum = SharedMediaFiles.Checksum(source)!;
        string store = Path.Combine(_root, "store");
        Directory.CreateDirectory(store);
        string final = Path.Combine(store, checksum);
        File.WriteAllText(final, "damaged");

        Assert.True(SharedMediaFiles.KeepCopy(source, store, checksum, checksum));

        Assert.Equal("picture", File.ReadAllText(final));
        Assert.Equal(checksum, SharedMediaFiles.Checksum(final));
        Assert.Equal([checksum], NamesIn(store));
    }

    [Fact]
    public void ACopyThatDoesNotMatchLeavesNothing()
    {
        string source = Path.Combine(_root, "graph.png");
        File.WriteAllText(source, "picture");
        string store = Path.Combine(_root, "store");
        Directory.CreateDirectory(store);
        string wrong = new('0', 64);

        Assert.False(SharedMediaFiles.KeepCopy(source, store, wrong, wrong));

        Assert.Empty(NamesIn(store));
    }

    // ---- Helpers -------------------------------------------------------------------

    private static List<string> NamesIn(string folder)
    {
        List<string> names = [];
        foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
        {
            names.Add(Path.GetFileName(entry));
        }
        names.Sort(StringComparer.Ordinal);
        return names;
    }
}

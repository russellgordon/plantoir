using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// A lease that is given back is gone, even when another program has its file
/// open at that moment (the same kind of fault as #1120): left behind, it
/// names a live process, and every other program sees the course as in use
/// until that Plantoir closes. Asserted on the file, since a program leaves
/// its own leases out of what it answers. Both kinds of lease: a course's
/// work lease, and an import's.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class LeaseReleaseTests : IDisposable
{
    // MARK: - Stored properties

    private const string Course = "ICS3U";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-lease-release-");

    // MARK: - Computed properties

    private string Courses => Path.Combine(_root, "courses");

    private string ImportLease =>
        Path.Combine(ReferenceStaging.ActivityDirectory(Courses), $"{Course}.import.{Environment.ProcessId}.lease");

    // MARK: - Initializer

    public LeaseReleaseTests() => Directory.CreateDirectory(Courses);

    // MARK: - Functions

    public void Dispose()
    {
        LeaseFiles.OfATest.Value = null;
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string WorkLeaseFile => Assert.Single(Directory.GetFiles(_root, Course + ".*.lease", SearchOption.AllDirectories));

    /// <summary>A look at the lease in progress does not stop its holder giving it back.</summary>
    [Fact]
    public void ALookDoesNotStopAWorkLeaseBeingGivenBack()
    {
        WorkLease.Held held = WorkLease.Take(_root, Course, WorkLease.Building);
        string file = WorkLeaseFile;
        bool looked = false;
        LeaseFiles.OfATest.Value = new LeaseFiles.Seams { LeaseIsOpen = _ => { looked = true; held.Dispose(); } };

        WorkLease.HeldBy(_root, Course);

        Assert.True(looked);
        Assert.False(File.Exists(file));
    }

    /// <summary>The same for an import's lease.</summary>
    [Fact]
    public void ALookDoesNotStopAnImportLeaseBeingGivenBack()
    {
        ReferenceStaging.TryClaim(Courses, Course, "in use");
        Assert.True(File.Exists(ImportLease));
        bool looked = false;
        LeaseFiles.OfATest.Value = new LeaseFiles.Seams { LeaseIsOpen = _ => { looked = true; ReferenceStaging.GiveBack(Courses, Course); } };

        ReferenceStaging.SomeoneIsWorkingOn(Courses, Course, ignoringMyself: false);

        Assert.True(looked);
        Assert.False(File.Exists(ImportLease));
    }

    /// <summary>
    /// A program that refuses the delete (a virus scanner has the file open)
    /// while the lease is given back: once it lets go, the file goes too.
    /// Waited for by the file's own Deleted event.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALeaseHeldOpenByAnotherProgramGoesOnceItLetsGo(bool anImports)
    {
        WorkLease.Held? held = null;
        if (anImports) ReferenceStaging.TryClaim(Courses, Course, "in use");
        else held = WorkLease.Take(_root, Course, WorkLease.Building);
        string file = anImports ? ImportLease : WorkLeaseFile;
        using var gone = new ManualResetEventSlim(false);
        using var watcher = new FileSystemWatcher(Path.GetDirectoryName(file)!, Path.GetFileName(file));
        watcher.Deleted += (_, _) => gone.Set();
        watcher.EnableRaisingEvents = true;

        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (anImports) ReferenceStaging.GiveBack(Courses, Course);
            else held!.Dispose();
            Assert.True(File.Exists(file));
        }

        Assert.True(gone.Wait(TimeSpan.FromSeconds(10)), "the lease was left behind");
        Assert.False(File.Exists(file));
    }

    /// <summary>
    /// A lease taken again before the late tries at removing the earlier one:
    /// the tries are called off, and the lease that is now held stays.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALateTryNeverRemovesALeaseTakenAgain(bool anImports)
    {
        using var ended = new ManualResetEventSlim(false);
        LeaseFiles.OfATest.Value = new LeaseFiles.Seams { TriesEnded = ended.Set };
        WorkLease.Held? held = null;
        if (anImports) ReferenceStaging.TryClaim(Courses, Course, "in use");
        else held = WorkLease.Take(_root, Course, WorkLease.Building);
        string file = anImports ? ImportLease : WorkLeaseFile;

        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (anImports) ReferenceStaging.GiveBack(Courses, Course);
            else held!.Dispose();
        }
        if (anImports) ReferenceStaging.TryClaim(Courses, Course, "in use");
        else held = WorkLease.Take(_root, Course, WorkLease.Building);

        Assert.True(ended.Wait(TimeSpan.FromSeconds(30)));
        Assert.True(File.Exists(file), "the lease that is held was removed");
        if (anImports) ReferenceStaging.GiveBack(Courses, Course);
        else held!.Dispose();
        Assert.False(File.Exists(file));
    }
}

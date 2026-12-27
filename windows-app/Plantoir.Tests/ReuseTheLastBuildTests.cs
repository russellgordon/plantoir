using System.Diagnostics;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// <c>contracts/app-rules.json → buildFreshness.reuseTheLastBuild</c> (#799,
/// the mac's #768): every case, built on the real clock by
/// <see cref="FreshnessCases"/>, asked of the app's reader
/// (<see cref="BuildFreshness.WhyRebuild(string, string, DateTime?)"/>) and,
/// for the two linked-course cases the Python suite cannot make on a PC
/// without Developer Mode, of the runtime Python's
/// <c>toolchain_paths.why_build_before_deploying</c> (what deploy.ps1 and
/// deploy.py ask) through JUNCTIONS. The mac's runner is
/// <c>mac-app/Tests/QuartzTeachersTests/ReuseTheLastBuildTests.swift</c>.
///
/// <para>The cases are deserialised, never retyped: a case the mac adds runs
/// here at once and goes red if this reader disagrees, which is the request
/// working. A case carrying <c>knownLimitOn: ["windows"]</c> is left out BY
/// NAME, and <see cref="TheKnownLimitsOnWindowsAreSkippedByName"/> pins
/// exactly which, so nothing else can ever be left out quietly (xUnit 2 has
/// no runtime skip). A case that closes a folder to listing runs in
/// <see cref="TheClosedFolderCasesAreTheContracts"/>.</para>
/// </summary>
public class ReuseTheLastBuildTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "plantoir-reuse-" + Guid.NewGuid().ToString("N"));

    public ReuseTheLastBuildTests() => Directory.CreateDirectory(_root);

    public void Dispose() => ReferenceFixtures.Remove(_root);

    public static IEnumerable<object[]> CasesTheAppRuns() =>
        FreshnessCases.Contract["cases"]!.AsArray()
            .Select(c => c!.AsObject())
            .Where(c => !FreshnessCases.IsAKnownLimitHere(c) && !FreshnessCases.ClosesAFolder(c))
            .Select(c => new object[] { c["name"]!.GetValue<string>() });

    public static IEnumerable<object[]> TheLinkedCourseCases() =>
        FreshnessCases.Contract["cases"]!.AsArray()
            .Select(c => c!.AsObject())
            .Where(c => c["courseFolderIsALink"]?.GetValue<bool>() == true && !FreshnessCases.IsAKnownLimitHere(c))
            .Select(c => new object[] { c["name"]!.GetValue<string>() });

    private static string Said(string? reason) => reason is null ? "reuse" : "build because " + reason;

    [Theory]
    [MemberData(nameof(CasesTheAppRuns))]
    public void TheAppsAnswerIsTheContracts(string name)
    {
        var @case = FreshnessCases.Case(name);
        var notes = new FreshnessCases.Notes();
        var built = FreshnessCases.Build(_root, @case, notes);

        AssertTheAppsAnswer(name, @case, built);

        // Moved over the old file (MoveFileEx with REPLACE_EXISTING, which is
        // os.replace too), the new copy keeps its OWN creation time, made after
        // the build: measured on this PC, no tunnelling on that path. Media's
        // time changes as well; that is what carries the case when the copy is
        // made the other way (below).
        if (notes.ReplacedFile is { } replaced)
        {
            DateTime reference = FreshnessCases.Reference(built.Section);
            string media = Path.GetDirectoryName(replaced)!;
            Assert.True(Later(Directory.GetLastWriteTimeUtc(media), Directory.GetCreationTimeUtc(media)) > reference,
                "Media's own time did not change when its picture was replaced");
        }
    }

    private static void AssertTheAppsAnswer(string name, JsonObject @case, FreshnessCases.Built built)
    {
        string? reason = BuildFreshness.WhyRebuild(built.Course, built.Section);

        var (expect, because) = FreshnessCases.Expected(@case, readsTheStamp: false);
        string wanted = expect == "reuse" ? "reuse" : "build because " + because;
        Assert.True(wanted == Said(reason), $"{name}: the contract says {wanted}; BuildFreshness said {Said(reason)}");
    }

    private static DateTime Later(DateTime a, DateTime b) => a > b ? a : b;

    /// <summary>
    /// The copy made the OTHER way, as Explorer, robocopy or a sync service
    /// can: the old file deleted and a new one written under its name, its
    /// modification time set back. NTFS tunnelling (a name removed and made
    /// again in the same folder within 15 s) then hands the new file the OLD
    /// creation time, so the FILE reads as unchanged by every time it has, and
    /// only Media's own time shows it. Pinned so a "files only"
    /// simplification fails here, loudly, for the right reason. Windows only:
    /// tunnelling is NTFS's.
    /// </summary>
    [Fact]
    public void APictureDeletedAndWrittenAgainIsCaughtByItsFolderAlone()
    {
        var built = FreshnessCases.Build(_root, FreshnessCases.Case("nothing has changed since the build"));
        string picture = Path.Combine(built.Course, "Media", "diagram.png");
        DateTime oldWrite = File.GetLastWriteTimeUtc(picture);
        File.Delete(picture);
        File.WriteAllText(picture, "a new copy\n");
        File.SetLastWriteTimeUtc(picture, oldWrite);
        DateTime reference = FreshnessCases.Reference(built.Section);

        DateTime fileTime = Later(File.GetLastWriteTimeUtc(picture), File.GetCreationTimeUtc(picture));
        Assert.True(fileTime <= reference,
            $"NTFS did not tunnel the old creation time ({fileTime:O} after {reference:O}): this test no longer proves the folder is needed");
        Assert.Equal(BuildFreshness.ReasonPages, BuildFreshness.WhyRebuild(built.Course, built.Section));
    }

    /// <summary>
    /// <see cref="BuildFreshness.ChangedSince"/> on its own, the walk every
    /// case above reaches through WhyRebuild: nothing changed since a time,
    /// a page edited after it, a page deleted after it (only the folder's time
    /// shows it), and a reference later than now.
    /// </summary>
    [Fact]
    public void ChangedSinceIsTheWalkOnItsOwn()
    {
        var built = FreshnessCases.Build(_root, FreshnessCases.Case("nothing has changed since the build"));
        DateTime reference = FreshnessCases.Reference(built.Section);
        DateTime now = DateTime.UtcNow;

        Assert.Null(BuildFreshness.ChangedSince(built.Course, reference, now));
        Assert.Equal(BuildFreshness.ReasonClock, BuildFreshness.ChangedSince(built.Course, now.AddMinutes(5), now));

        File.Delete(Path.Combine(built.Course, "notes", "day-2.md"));
        Assert.Equal(BuildFreshness.ReasonPages, BuildFreshness.ChangedSince(built.Course, reference, DateTime.UtcNow));
        Assert.Null(BuildFreshness.ChangedSince(built.Course, DateTime.UtcNow, DateTime.UtcNow.AddSeconds(1)));
    }

    /// <summary>
    /// #799's review, L2: a folder inside the course that cannot be LISTED
    /// counts as changed. Nobody can say what is in it, and passing it over
    /// would deploy the last build's copy of it. Windows only (an ACL).
    /// </summary>
    [ClosedFolderFact]
    public void AFolderThatCannotBeListedCountsAsChanged()
    {
        if (!OperatingSystem.IsWindows()) return;
        var built = FreshnessCases.Build(_root, FreshnessCases.Case("nothing has changed since the build"));
        Assert.Null(BuildFreshness.WhyRebuild(built.Course, built.Section));
        string folder = Path.Combine(built.Course, "notes");
        try
        {
            FreshnessCases.SetListingDenied(folder, denied: true);
            Assert.Throws<UnauthorizedAccessException>(() => new DirectoryInfo(folder).EnumerateFileSystemInfos().ToList());
            Assert.Equal(BuildFreshness.ReasonPages, BuildFreshness.WhyRebuild(built.Course, built.Section));
        }
        finally { FreshnessCases.SetListingDenied(folder, denied: false); }
    }

    /// <summary>
    /// The contract's own `denyListing` cases (#870), with the folder closed
    /// BEFORE the build started, as the contract orders it. A fact of their
    /// own rather than rows of <see cref="TheAppsAnswerIsTheContracts"/>: a
    /// theory's row cannot be skipped here, and an administrator's token over
    /// SSH lists the folder all the same.
    /// </summary>
    [ClosedFolderFact]
    public void TheClosedFolderCasesAreTheContracts() => AssertEveryClosedFolderCase(AssertTheAppsAnswer);

    /// <summary>Builds each case that closes a folder, asks about it while it is closed, and opens the folder again.</summary>
    private void AssertEveryClosedFolderCase(Action<string, JsonObject, FreshnessCases.Built> assertTheAnswer)
    {
        var names = FreshnessCases.Contract["cases"]!.AsArray()
            .Select(c => c!.AsObject())
            .Where(FreshnessCases.ClosesAFolder)
            .Select(c => c["name"]!.GetValue<string>()).ToList();
        Assert.NotEmpty(names);
        for (int index = 0; index < names.Count; index++)
        {
            string root = Path.Combine(_root, "closed-" + index);
            Directory.CreateDirectory(root);
            var @case = FreshnessCases.Case(names[index]);
            var notes = new FreshnessCases.Notes();
            try
            {
                var built = FreshnessCases.Build(root, @case, notes);
                assertTheAnswer(names[index], @case, built);
            }
            finally { notes.OpenTheClosedFolders(); }
        }
    }

    /// <summary>
    /// #799's fixes review, L2: a junction inside the course whose target is
    /// GONE is an entry with its own times, not a folder that cannot be listed,
    /// so it does not make every Deploy build (os.walk passes it over too).
    /// </summary>
    [Fact]
    public void ADanglingJunctionInsideTheCourseIsNotAFolderThatCannotBeListed()
    {
        string gone = Path.Combine(_root, "a-folder-that-will-go");
        Directory.CreateDirectory(gone);
        string course = Path.Combine(_root, "work", "courses", FreshnessCases.CourseCode);
        // Made with the course, before the build, as a teacher's link would be.
        Directory.CreateDirectory(course);
        ReferenceFixtures.Junction(Path.Combine(course, "linked-in"), gone);
        Thread.Sleep(FreshnessCases.PauseMilliseconds);
        var built = FreshnessCases.Build(_root, FreshnessCases.Case("nothing has changed since the build"));
        Directory.Delete(gone);
        Assert.False(Directory.Exists(gone));

        Assert.Null(BuildFreshness.WhyRebuild(built.Course, built.Section));
    }

    [Fact]
    public void TheKnownLimitsOnWindowsAreSkippedByName()
    {
        var all = FreshnessCases.Contract["cases"]!.AsArray().Select(c => c!["name"]!.GetValue<string>()).ToList();
        var run = CasesTheAppRuns().Select(row => (string)row[0]).ToHashSet();
        // The cases that close a folder run too, in a fact of their own.
        var closed = all.Where(name => FreshnessCases.ClosesAFolder(FreshnessCases.Case(name))).ToHashSet();
        Assert.Equal(new[] { "a folder that cannot be listed" }, closed.ToArray());
        var left = all.Where(name => !run.Contains(name) && !closed.Contains(name)).ToList();

        // Exactly the cases the contract marks as a known limit on Windows.
        Assert.Equal(
            all.Where(name => FreshnessCases.IsAKnownLimitHere(FreshnessCases.Case(name))).OrderBy(n => n),
            left.OrderBy(n => n));
        // Today one, and the contract's knownLimits says why for Windows.
        Assert.Single(left);
        Assert.Contains(FreshnessCases.Contract["knownLimits"]!.AsArray(),
            limit => limit!.GetValue<string>().StartsWith("On Windows", StringComparison.Ordinal) &&
                     limit.GetValue<string>().Contains("knownLimitOn", StringComparison.Ordinal));
        // And every other case is run, the linked ones included.
        Assert.Equal(all.Count - 1 - closed.Count, run.Count);
    }

    /// <summary>
    /// Hidden is judged by the NAME: a folder carrying Windows' hidden
    /// attribute but named without a dot is read like any other. Windows
    /// only, and not a contract case (the plan's §11: it would oblige the mac
    /// to make a Finder-flag fixture for a rule its readers already follow).
    /// </summary>
    [Fact]
    public void AFolderWithTheHiddenAttributeButNoDotIsStillRead()
    {
        var @case = FreshnessCases.Case("nothing has changed since the build");
        var built = FreshnessCases.Build(_root, @case);
        string lessons = Path.Combine(built.Course, "notes");
        File.SetAttributes(lessons, File.GetAttributes(lessons) | FileAttributes.Hidden | FileAttributes.System);
        Thread.Sleep(FreshnessCases.PauseMilliseconds);
        // The attribute itself changes no time; the edit does.
        string? before = BuildFreshness.WhyRebuild(built.Course, built.Section);
        File.AppendAllText(Path.Combine(lessons, "day-1.md"), "\nedited\n");
        string? after = BuildFreshness.WhyRebuild(built.Course, built.Section);
        File.SetAttributes(lessons, FileAttributes.Directory);

        Assert.Null(before);
        Assert.Equal(BuildFreshness.ReasonPages, after);
    }

    /// <summary>
    /// A junction INSIDE the course is followed, as the runtime Python's
    /// os.walk follows one (measured on this PC by the #799 plan review, L2),
    /// and a junction that leads back into the course ends rather than
    /// walking for ever.
    /// </summary>
    [Fact]
    public void AJunctionInsideTheCourseIsFollowedAndALoopEnds()
    {
        var @case = FreshnessCases.Case("nothing has changed since the build");
        string elsewhere = Path.Combine(_root, "section-kept-elsewhere");
        Directory.CreateDirectory(elsewhere);
        File.WriteAllText(Path.Combine(elsewhere, "lesson.md"), "a lesson\n");
        Thread.Sleep(FreshnessCases.PauseMilliseconds);
        var built = FreshnessCases.Build(_root, @case);
        // Made before the build is dated? No: the junctions are made after,
        // and making an entry changes the course folder's own time, so date
        // the comparison from after they exist.
        ReferenceFixtures.Junction(Path.Combine(built.Course, "linked-in"), elsewhere);
        ReferenceFixtures.Junction(Path.Combine(built.Course, "notes", "loop"), built.Course);
        Thread.Sleep(FreshnessCases.PauseMilliseconds);
        DateTime afterTheLinks = DateTime.UtcNow;
        Thread.Sleep(FreshnessCases.PauseMilliseconds);

        var clock = Stopwatch.StartNew();
        bool quiet = BuildFreshness.SomethingInTheCourseIsNewer(built.Course, afterTheLinks);
        clock.Stop();
        File.AppendAllText(Path.Combine(elsewhere, "lesson.md"), "\nedited\n");
        bool seen = BuildFreshness.SomethingInTheCourseIsNewer(built.Course, afterTheLinks);

        Assert.False(quiet);
        Assert.True(clock.ElapsedMilliseconds < 5000, $"the walk took {clock.ElapsedMilliseconds} ms: the loop did not end");
        Assert.True(seen, "a change behind a junction inside the course was not seen; os.walk sees it");
    }

    /// <summary>
    /// The same two linked-course cases through the RUNTIME Python's
    /// <c>why_build_before_deploying</c>, the reader deploy.ps1 and deploy.py
    /// ask, on junctions: the only proof on a PC without Developer Mode that
    /// they read a course folder through a junction and read the junction's
    /// own times. It reads the stamp, so <c>expect</c>/<c>because</c> apply
    /// without <c>inTheApps</c>. With no fetched runtime it says so and
    /// proves nothing (PythonToolchainTests is where a missing interpreter
    /// fails the suite).
    /// </summary>
    [Theory]
    [MemberData(nameof(TheLinkedCourseCases))]
    public void TheRuntimePythonReadsALinkedCourseFolderAsTheContractSays(string name)
    {
        if (NativeRuntime.Folder is not { } runtime) return;
        var @case = FreshnessCases.Case(name);
        AssertTheRuntimePythonsAnswer(runtime, name, @case, FreshnessCases.Build(_root, @case));
    }

    /// <summary>
    /// The closed-folder cases asked of the same Python (#870): the shared
    /// suite leaves them out on Windows, where chmod closes nothing. MUST FAIL
    /// with <c>toolchain_paths</c> passing over a folder it cannot list.
    /// </summary>
    [ClosedFolderFact]
    public void TheRuntimePythonReadsAClosedFolderAsTheContractSays()
    {
        if (NativeRuntime.Folder is not { } runtime) return;
        AssertEveryClosedFolderCase((name, @case, built) => AssertTheRuntimePythonsAnswer(runtime, name, @case, built));
    }

    private static void AssertTheRuntimePythonsAnswer(string runtime, string name, JsonObject @case, FreshnessCases.Built built)
    {
        string python = Path.Combine(runtime, "python", "python.exe");
        var info = new ProcessStartInfo(python)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        info.ArgumentList.Add("-c");
        info.ArgumentList.Add(
            "import sys; sys.path.insert(0, sys.argv[1]); import toolchain_paths as t; " +
            "r = t.why_build_before_deploying(sys.argv[2], sys.argv[3], toolchain_id=sys.argv[4]); " +
            "sys.stdout.write(r or 'reuse')");
        info.ArgumentList.Add(Path.Combine(ContractLoader.RepositoryRoot, "scripts"));
        info.ArgumentList.Add(built.Course);
        info.ArgumentList.Add(built.Section);
        info.ArgumentList.Add(FreshnessCases.ThisToolchain);
        info.Environment["PLANTOIR_CONTRACTS_DIR"] = Path.Combine(ContractLoader.RepositoryRoot, "contracts");
        using var process = Process.Start(info)!;
        string said = process.StandardOutput.ReadToEnd().Trim();
        string errors = process.StandardError.ReadToEnd();
        process.WaitForExit(60_000);
        Assert.True(process.ExitCode == 0, errors);

        var (expect, because) = FreshnessCases.Expected(@case, readsTheStamp: true);
        string? wanted = expect == "reuse" ? "reuse" : because;
        Assert.True(wanted == said, $"{name}: the contract says {wanted}; the runtime Python said {said}");
    }
}

/// <summary>
/// A fact that needs a deny rule on a folder to stop this account (listing it,
/// or taking a file out of it): SKIPPED, saying why, when it does not (an administrator's token, as over
/// SSH), by the probe of <see cref="DenyBitesFactAttribute"/>. Nothing stands
/// in for it there: <see cref="BuildFreshness"/> has no seam for its listing.
/// </summary>
public sealed class ClosedFolderFactAttribute : FactAttribute
{
    public ClosedFolderFactAttribute()
    {
        if (!DenyBitesFactAttribute.Bites)
            Skip = "A deny rule does not stop this account (an administrator's token, as over SSH), so "
                 + "a folder closed to it cannot be made here. It runs for an ordinary user, as in a VM.";
    }
}

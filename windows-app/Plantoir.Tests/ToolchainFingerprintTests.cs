using System.Security.Cryptography;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #559: the mirror compares by fingerprint where it can. A release built from
/// a freshly checked-out tree restamps every bundled file, and comparing by
/// time then read ~12,700 files twice (131.6 s on an i5-8365U). The bundle's
/// manifest (<c>Toolchain\.hashes</c>) and the folder's index (the manifest
/// last applied, under AppDataRoot) let a same-length, different-time pair be
/// compared without reading — but ONLY while each fingerprint still describes
/// its file, so a stale one costs reads and never a missed copy. A copy whose
/// own time moved is still read (once): nothing can tell it from an edit.
/// </summary>
public sealed class ToolchainFingerprintTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fingerprints-" + Guid.NewGuid().ToString("N"));
    private readonly string _bundled;
    private readonly string _folder;

    public ToolchainFingerprintTests()
    {
        _bundled = Path.Combine(_root, "bundled");
        _folder = Path.Combine(_root, "work");
        Directory.CreateDirectory(Path.Combine(_bundled, "scripts"));
        Directory.CreateDirectory(Path.Combine(_bundled, "support", "deep"));
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, Workspace.MarkerLauncher), "marker");
        File.WriteAllText(Path.Combine(_bundled, "Dockerfile"), "FROM node:20");
        File.WriteAllText(Path.Combine(_bundled, "scripts", "build_site.py"), "print('one')");
        File.WriteAllText(Path.Combine(_bundled, "support", "deep", "page.md"), "# A page");
        StampAll(_bundled, new DateTime(2026, 10, 3, 12, 0, 0, DateTimeKind.Utc));
    }

    public void Dispose()
    {
        try { File.Delete(ToolchainMirror.IndexPathFor(_folder)); } catch { }
        try { Directory.Delete(_root, true); } catch { }
    }

    private string Copy(string relative) => Path.Combine(_folder, ".toolchain", relative);

    private static void StampAll(string root, DateTime when)
    {
        foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            File.SetLastWriteTimeUtc(file, when);
    }

    /// <summary>The manifest the build writes, computed here independently of the product code.</summary>
    private void WriteManifest()
    {
        var entries = new Dictionary<string, ToolchainMirror.Fingerprint>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(_bundled, "*", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file) == ToolchainMirror.ManifestName) continue;
            var info = new FileInfo(file);
            entries[Path.GetRelativePath(_bundled, file)] = new ToolchainMirror.Fingerprint(
                info.Length, info.LastWriteTimeUtc.Ticks,
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant());
        }
        ToolchainMirror.WriteFingerprints(Path.Combine(_bundled, ToolchainMirror.ManifestName), entries);
    }

    [Fact]
    public void ARestampedCopyIsReadOnceAndThenTakenAtItsTimeAgain()
    {
        // A copy whose time moved is indistinguishable from one edited in
        // place, so neither fingerprint can vouch for it: it is READ (once,
        // hashed against the manifest, not both files) and stamped back.
        WriteManifest();
        var first = ToolchainMirror.RefreshToolchain(_folder, _bundled);
        Assert.Equal(3, first.Changed);
        Assert.Equal(0, first.Compared);
        Assert.True(File.Exists(ToolchainMirror.IndexPathFor(_folder)));

        StampAll(Path.Combine(_folder, ".toolchain"), DateTime.UtcNow);
        var second = ToolchainMirror.RefreshToolchain(_folder, _bundled);
        Assert.Equal(0, second.Changed);
        Assert.Equal(3, second.Compared);
        Assert.Equal(3, second.ReadInFull);
        Assert.Equal(new FileInfo(Path.Combine(_bundled, "Dockerfile")).LastWriteTimeUtc,
                     new FileInfo(Copy("Dockerfile")).LastWriteTimeUtc);

        var third = ToolchainMirror.RefreshToolchain(_folder, _bundled);
        Assert.Equal(3, third.Compared);
        Assert.Equal(0, third.ReadInFull);
    }

    [Fact]
    public void ARestampedBundleIsComparedWithoutReadingWhenItsManifestDescribesIt()
    {
        WriteManifest();
        ToolchainMirror.RefreshToolchain(_folder, _bundled);

        // The release case: the next bundle has the same bytes under new times, and its own manifest.
        StampAll(_bundled, new DateTime(2026, 10, 22, 9, 0, 0, DateTimeKind.Utc));
        WriteManifest();
        var pass = ToolchainMirror.RefreshToolchain(_folder, _bundled);

        Assert.Equal(0, pass.Changed);
        Assert.Equal(3, pass.Compared);
        Assert.Equal(0, pass.ReadInFull);
    }

    [Fact]
    public void WithNoIndexTheCopyIsReadOnceAndTheIndexIsWritten()
    {
        WriteManifest();
        ToolchainMirror.RefreshToolchain(_folder, _bundled);
        File.Delete(ToolchainMirror.IndexPathFor(_folder));

        StampAll(_bundled, new DateTime(2026, 10, 22, 9, 0, 0, DateTimeKind.Utc));
        WriteManifest();
        var pass = ToolchainMirror.RefreshToolchain(_folder, _bundled);
        Assert.Equal(0, pass.Changed);
        Assert.Equal(3, pass.ReadInFull);
        Assert.True(File.Exists(ToolchainMirror.IndexPathFor(_folder)));

        StampAll(_bundled, new DateTime(2026, 10, 23, 9, 0, 0, DateTimeKind.Utc));
        WriteManifest();
        Assert.Equal(0, ToolchainMirror.RefreshToolchain(_folder, _bundled).ReadInFull);
    }

    /// <summary>Moves every bundled file's time down by <paramref name="by"/>: what the installer's 2 s rounding does.</summary>
    private void RoundTheBundleDown(TimeSpan by)
    {
        foreach (string file in Directory.EnumerateFiles(_bundled, "*", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file) == ToolchainMirror.ManifestName) continue;
            File.SetLastWriteTimeUtc(file, File.GetLastWriteTimeUtc(file) - by);
        }
    }

    [Fact]
    public void AnInstalledBundleWhoseTimesWereRoundedDownIsStillTrusted()
    {
        // Inno rounds every installed file's time DOWN to 2 s, and a zip stores
        // DOS times rounded the same way, while the manifest holds the build
        // tree's exact ticks. Up to 1.999 s down is the same file.
        WriteManifest();
        ToolchainMirror.RefreshToolchain(_folder, _bundled);
        RoundTheBundleDown(TimeSpan.FromMilliseconds(1999));

        var pass = ToolchainMirror.RefreshToolchain(_folder, _bundled);

        Assert.Equal(0, pass.Changed);
        Assert.Equal(3, pass.Compared);
        Assert.Equal(0, pass.ReadInFull);
    }

    [Fact]
    public void ABundledFileLaterThanItsManifestIsNotTrusted()
    {
        // Rounding only ever moves a time DOWN; a later one is a file that moved on.
        WriteManifest();
        ToolchainMirror.RefreshToolchain(_folder, _bundled);
        RoundTheBundleDown(-TimeSpan.FromMilliseconds(500));

        var pass = ToolchainMirror.RefreshToolchain(_folder, _bundled);

        Assert.Equal(0, pass.Changed);
        Assert.Equal(3, pass.ReadInFull);   // read both, as before #559
    }

    [Fact]
    public void ABundledFileTwoSecondsOlderThanItsManifestIsNotTrusted()
    {
        WriteManifest();
        ToolchainMirror.RefreshToolchain(_folder, _bundled);
        RoundTheBundleDown(TimeSpan.FromSeconds(2));

        var pass = ToolchainMirror.RefreshToolchain(_folder, _bundled);

        Assert.Equal(0, pass.Changed);
        Assert.Equal(3, pass.ReadInFull);   // read both, as before #559
    }

    [Fact]
    public void AStaleManifestDoesNotSkipTheCopy()
    {
        WriteManifest();
        ToolchainMirror.RefreshToolchain(_folder, _bundled);

        // The bundled file changes AFTER its manifest was written: same length,
        // new content, new time. The manifest still names the OLD hash, which is
        // exactly the hash the index holds for the copy — trusting the manifest
        // would call the two the same and leave the old script in place.
        string script = Path.Combine(_bundled, "scripts", "build_site.py");
        File.WriteAllText(script, "print('two')");
        File.SetLastWriteTimeUtc(script, new DateTime(2026, 10, 4, 12, 0, 0, DateTimeKind.Utc));

        var pass = ToolchainMirror.RefreshToolchain(_folder, _bundled);

        Assert.Equal("print('two')", File.ReadAllText(Copy(Path.Combine("scripts", "build_site.py"))));
        Assert.Equal(1, pass.Changed);
        Assert.Equal(1, pass.ReadInFull);   // read both, as before #559
    }

    [Fact]
    public void ACopyEditedSinceTheIndexWasWrittenIsReadAndReplaced()
    {
        WriteManifest();
        ToolchainMirror.RefreshToolchain(_folder, _bundled);

        // Somebody edits the copy in place, keeping its length: its time moves, so the index no longer describes it.
        string copied = Copy(Path.Combine("scripts", "build_site.py"));
        File.WriteAllText(copied, "print('mod')");
        File.SetLastWriteTimeUtc(copied, DateTime.UtcNow);

        var pass = ToolchainMirror.RefreshToolchain(_folder, _bundled);

        Assert.Equal("print('one')", File.ReadAllText(copied));
        Assert.Equal(1, pass.Changed);
        Assert.Equal(1, pass.ReadInFull);
    }

    [Fact]
    public void WithNoManifestTheMirrorReadsAsItAlwaysDid()
    {
        ToolchainMirror.RefreshToolchain(_folder, _bundled);
        Assert.False(File.Exists(ToolchainMirror.IndexPathFor(_folder)));   // nothing known, nothing recorded
        StampAll(Path.Combine(_folder, ".toolchain"), DateTime.UtcNow);

        var pass = ToolchainMirror.RefreshToolchain(_folder, _bundled);

        Assert.Equal(0, pass.Changed);
        Assert.Equal(3, pass.Compared);
        Assert.Equal(3, pass.ReadInFull);
    }

    [Fact]
    public void TheManifestIsNeverMirroredIntoTheFolder()
    {
        WriteManifest();
        ToolchainMirror.RefreshToolchain(_folder, _bundled);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_folder, ".toolchain"), ToolchainMirror.ManifestName,
                                              SearchOption.AllDirectories));
    }

    [Fact]
    public void AManifestLineThatDoesNotParseIsSkippedNotTrusted()
    {
        string path = Path.Combine(_root, "odd.hashes");
        File.WriteAllLines(path, new[]
        {
            "Dockerfile\t12\t638000000000000000\t" + new string('a', 64),
            "broken line",
            "scripts\\x.py\tnot-a-number\t1\t" + new string('b', 64),
            "scripts\\y.py\t1\t1\tshort",
        });
        var entries = ToolchainMirror.ReadFingerprints(path)!;
        Assert.Single(entries);
        Assert.True(entries.ContainsKey("dockerfile"));   // compared without regard to case, as Windows paths are
    }

    // ---- #836: an update, told from what every pass changes ------------------

    /// <summary>The next version's bundle: new times throughout, and a manifest of its own.</summary>
    private void TheNextVersion(Action change)
    {
        change();
        StampAll(_bundled, new DateTime(2026, 10, 22, 9, 0, 0, DateTimeKind.Utc));
        WriteManifest();
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("new")]
    [InlineData("no longer carried")]
    public void AnUpdateThatChangedATool_IsTimed(string how)
    {
        WriteManifest();
        ToolchainMirror.RefreshToolchain(_folder, _bundled);
        TheNextVersion(() =>
        {
            string script = Path.Combine(_bundled, "scripts", "build_site.py");
            if (how == "changed") File.WriteAllText(script, "print('two')");
            else if (how == "new") File.WriteAllText(Path.Combine(_bundled, "scripts", "new.py"), "print('new')");
            else File.Delete(script);
        });

        var pass = ToolchainMirror.RefreshToolchain(_folder, _bundled);

        Assert.Equal(1, pass.Changed);
        Assert.True(pass.SecondsForAnUpdate > 0, how);
        Assert.Equal(0, ToolchainMirror.RefreshToolchain(_folder, _bundled).SecondsForAnUpdate);   // and once only
    }

    /// <summary>
    /// Files change on ordinary runs too, and none of these is an update: what
    /// a build left among the tools, a copy edited or deleted by hand, and the
    /// same tools under new times.
    /// </summary>
    [Theory]
    [InlineData("a build's own files", 1)]
    [InlineData("a copy edited by hand", 1)]
    [InlineData("a copy deleted by hand", 1)]
    [InlineData("the same tools under new times", 0)]
    public void WhatNoUpdateChanged_IsNotTimed(string how, int changed)
    {
        WriteManifest();
        ToolchainMirror.RefreshToolchain(_folder, _bundled);
        string copied = Copy(Path.Combine("scripts", "build_site.py"));
        switch (how)
        {
            case "a build's own files":
                Directory.CreateDirectory(Copy(Path.Combine("scripts", "__pycache__")));
                File.WriteAllText(Copy(Path.Combine("scripts", "__pycache__", "build_site.cpython-313.pyc")), "compiled");
                TheNextVersion(() => { });   // new times too, so the pass has work a wrong answer would time
                break;
            case "a copy edited by hand": File.WriteAllText(copied, "print('edited by hand')"); break;
            case "a copy deleted by hand": File.Delete(copied); break;
            default: TheNextVersion(() => { }); break;
        }

        var pass = ToolchainMirror.RefreshToolchain(_folder, _bundled);

        Assert.Equal(changed, pass.Changed);
        Assert.Equal(0, pass.SecondsForAnUpdate);
    }

    [Fact]
    public void WithNoIndexNothingIsSaidOfAnUpdate()
    {
        WriteManifest();
        ToolchainMirror.RefreshToolchain(_folder, _bundled);
        File.Delete(ToolchainMirror.IndexPathFor(_folder));
        TheNextVersion(() => File.WriteAllText(Path.Combine(_bundled, "scripts", "build_site.py"), "print('two')"));

        var pass = ToolchainMirror.RefreshToolchain(_folder, _bundled);

        Assert.Equal(1, pass.Changed);
        Assert.Equal(0, pass.SecondsForAnUpdate);   // what the folder had is not known
    }

    // ---- #735 (mac #683): pruning the index ---------------------------------

    private static readonly DateTime Now = new(2026, 11, 11, 12, 0, 0, DateTimeKind.Utc);

    private string PruneFolder()
    {
        string folder = Path.Combine(_root, "toolchain-index");
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static string Aged(string path, TimeSpan age)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) File.WriteAllText(path, "x");
        if (Directory.Exists(path)) Directory.SetLastWriteTimeUtc(path, Now - age);
        else File.SetLastWriteTimeUtc(path, Now - age);
        return path;
    }

    /// <summary>
    /// A pass that has nothing to change does not rewrite the index, and it
    /// still marks it used: a folder opened every day must never look unused.
    /// </summary>
    [Fact]
    public void APassMarksAnUnchangedIndexUsed()
    {
        WriteManifest();
        ToolchainMirror.RefreshToolchain(_folder, _bundled);
        string index = ToolchainMirror.IndexPathFor(_folder);
        string before = File.ReadAllText(index);
        var longAgo = DateTime.UtcNow - TimeSpan.FromDays(200);
        File.SetLastWriteTimeUtc(index, longAgo);

        var pass = ToolchainMirror.RefreshToolchain(_folder, _bundled);

        Assert.Equal(0, pass.Changed);
        Assert.Equal(before, File.ReadAllText(index));           // not rewritten...
        Assert.True(File.GetLastWriteTimeUtc(index) > DateTime.UtcNow - TimeSpan.FromMinutes(5),
            "the pass did not mark the index it read as used");  // ...but marked
    }

    [Fact]
    public void AnIndexUnusedForNinetyDaysIsRemoved()
    {
        string folder = PruneFolder();
        string old = Aged(Path.Combine(folder, "aaaaaaaa.hashes"), TimeSpan.FromDays(91));
        string recent = Aged(Path.Combine(folder, "bbbbbbbb.hashes"), TimeSpan.FromDays(89));

        Assert.Equal(1, ToolchainMirror.PruneIndexes(folder, Now, NothingKnown));

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
    }

    [Fact]
    public void ALeftoverTemporaryIndexIsRemoved()
    {
        string folder = PruneFolder();
        string leftover = Aged(Path.Combine(folder, "aaaaaaaa.hashes.4242.tmp"), TimeSpan.FromHours(25));
        string inFlight = Aged(Path.Combine(folder, "bbbbbbbb.hashes.4243.tmp"), TimeSpan.FromHours(23));

        Assert.Equal(1, ToolchainMirror.PruneIndexes(folder, Now, NothingKnown));

        Assert.False(File.Exists(leftover));
        Assert.True(File.Exists(inFlight));
    }

    [Fact]
    public void NothingButIndexesIsTouched()
    {
        string folder = PruneFolder();
        TimeSpan ancient = TimeSpan.FromDays(400);
        string text = Aged(Path.Combine(folder, "notes.txt"), ancient);
        string otherTmp = Aged(Path.Combine(folder, "something.tmp"), ancient);
        string notAPid = Aged(Path.Combine(folder, "aaaaaaaa.hashes.x.tmp"), ancient);
        // Near misses of <id>.hashes.<pid>.tmp: each is one part short or over.
        string notAnIndexTmp = Aged(Path.Combine(folder, "notes.4242.tmp"), ancient);
        string noPid = Aged(Path.Combine(folder, "x.hashes.tmp"), ancient);
        string lettersPid = Aged(Path.Combine(folder, "x.hashes.abc.tmp"), ancient);
        string notTmp = Aged(Path.Combine(folder, "x.hashes.1.tmp.bak"), ancient);
        Directory.CreateDirectory(Path.Combine(folder, "cccccccc.hashes"));
        string hashesFolder = Aged(Path.Combine(folder, "cccccccc.hashes"), ancient);
        string plain = Path.Combine(folder, "plain");
        Directory.CreateDirectory(plain);
        string nested = Aged(Path.Combine(plain, "dddddddd.hashes"), ancient);

        Assert.Equal(0, ToolchainMirror.PruneIndexes(folder, Now, NothingKnown));

        foreach (string kept in new[] { text, otherTmp, notAPid, notAnIndexTmp, noPid, lettersPid, notTmp, nested })
            Assert.True(File.Exists(kept), kept);
        Assert.True(Directory.Exists(hashesFolder));
    }

    /// <summary>
    /// The folder the app prunes is the one the indexes are written in, and
    /// under the suite it is NOT the teacher's real one. Compared with the real
    /// folder built from the system's own answer for %LOCALAPPDATA%, never
    /// from <see cref="AppDataRoot"/>, because a comparison with the
    /// redirected root itself could not fail.
    /// </summary>
    [Fact]
    public void APruneUnderTheSuiteNeverReachesTheRealIndexFolder()
    {
        string real = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Plantoir", "toolchain-index");
        Assert.NotEqual(Path.GetFullPath(real), Path.GetFullPath(ToolchainMirror.IndexFolder), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(ToolchainMirror.IndexFolder, Path.GetDirectoryName(ToolchainMirror.IndexPathFor(_folder)));
        Assert.Equal(Path.Combine(Path.GetDirectoryName(BuildOutputLocation.BuildsParent)!, ToolchainMirror.IndexFolderName),
                     ToolchainMirror.IndexFolder);
    }

    /// <summary>
    /// The app prunes once a launch, off the UI thread, with the folder the
    /// indexes are written in. Read from <c>App.xaml.cs</c> with its comments
    /// taken out, so a call that is commented out fails here.
    /// </summary>
    [Fact]
    public void TheAppPrunesTheIndexFolderOffTheUiThreadOnceALaunch()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Dockerfile"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string source = File.ReadAllText(Path.Combine(dir!.FullName, "windows-app", "Plantoir", "App.xaml.cs"));
        string code = System.Text.RegularExpressions.Regex.Replace(
            System.Text.RegularExpressions.Regex.Replace(source, @"/\*.*?\*/", "", System.Text.RegularExpressions.RegexOptions.Singleline),
            @"//[^\n]*", "");

        var call = System.Text.RegularExpressions.Regex.Match(code,
            @"string\s+(\w+)\s*=\s*ToolchainMirror\.IndexFolder\s*;\s*string\s+(\w+)\s*=\s*AppSettings\.DefaultPath\s*;\s*" +
            @"_\s*=\s*System\.Threading\.Tasks\.Task\.Run\(\s*\(\)\s*=>\s*\{\s*try\s*\{\s*" +
            @"var\s+(\w+)\s*=\s*ToolchainMirror\.IndexIdsToKeep\(\s*(\w+)\s*\)\s*;[^;]*;\s*" +
            @"int\s+\w+\s*=\s*ToolchainMirror\.PruneIndexes\(\s*(\w+)\s*,\s*DateTime\.UtcNow\s*,\s*(\w+)\s*\)\s*;");
        Assert.True(call.Success, "App.xaml.cs no longer prunes ToolchainMirror.IndexFolder, keeping the settings' folders, inside Task.Run");
        Assert.Equal(call.Groups[1].Value, call.Groups[5].Value);   // the index folder is the one pruned
        Assert.Equal(call.Groups[2].Value, call.Groups[4].Value);   // the keep-set is read from the settings
        Assert.Equal(call.Groups[3].Value, call.Groups[6].Value);   // and handed to the prune
        // In OnLaunched, beside the builds sweep: after it, once.
        Assert.True(code.IndexOf("DiscardBuildsForMissingWorkingFolders(", StringComparison.Ordinal) < call.Index);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(code, @"PruneIndexes\("));
    }

    /// <summary>The prune takes its folder with no default: a caller has to say which one.</summary>
    [Fact]
    public void ThePruneHasNoDefaultFolder()
    {
        var method = typeof(ToolchainMirror).GetMethod(nameof(ToolchainMirror.PruneIndexes))!;
        var folder = method.GetParameters()[0];
        Assert.Equal(typeof(string), folder.ParameterType);
        Assert.False(folder.IsOptional);
        Assert.False(folder.HasDefaultValue);
        var keep = method.GetParameters()[2];
        Assert.False(keep.IsOptional, "the keep-set must be said, not defaulted to nothing");
    }

    // ---- #735 final sweep: an index the settings still name is kept --------

    private static readonly IReadOnlySet<string> NothingKnown = new HashSet<string>();

    /// <summary>
    /// Before 1.9.3 nothing marked an index used, so its write time is its
    /// folder's last toolchain CHANGE. A folder the settings still name keeps
    /// its index however old that time is; one nobody names goes.
    /// </summary>
    [Fact]
    public void AKnownFoldersIndexIsKeptHoweverOld()
    {
        string folder = PruneFolder();
        string known = Aged(Path.Combine(folder, "aaaaaaaa.hashes"), TimeSpan.FromDays(400));
        string unknown = Aged(Path.Combine(folder, "bbbbbbbb.hashes"), TimeSpan.FromDays(400));

        Assert.Equal(1, ToolchainMirror.PruneIndexes(folder, Now, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "AAAAAAAA" }));

        Assert.True(File.Exists(known), "the index of a folder the settings name went by age");
        Assert.False(File.Exists(unknown));
    }

    /// <summary>Known folders that cannot be read keep every index by age; old temporary files still go.</summary>
    [Fact]
    public void UnreadableSettingsKeepEveryIndexButNotOldTemporaries()
    {
        string folder = PruneFolder();
        string index = Aged(Path.Combine(folder, "aaaaaaaa.hashes"), TimeSpan.FromDays(400));
        string leftover = Aged(Path.Combine(folder, "aaaaaaaa.hashes.4242.tmp"), TimeSpan.FromDays(400));
        string settings = Path.Combine(_root, "settings.json");
        File.WriteAllText(settings, "{ this is not json");

        var keep = ToolchainMirror.IndexIdsToKeep(settings);
        Assert.Null(keep);
        Assert.Null(ToolchainMirror.IndexIdsToKeep(Path.Combine(_root, "no-such-settings.json")));

        Assert.Equal(1, ToolchainMirror.PruneIndexes(folder, Now, keep));
        Assert.True(File.Exists(index));
        Assert.False(File.Exists(leftover));
    }

    /// <summary>
    /// The keep-set names every folder the settings name - the last working
    /// folder, the remembered windows and Open Recent - by the same id the
    /// index is filed under, and keeps one that is not there just now.
    /// </summary>
    [Fact]
    public void TheKeepSetIsEveryFolderTheSettingsName()
    {
        string open = Path.Combine(_root, "open");
        string window = Path.Combine(_root, "window");
        string recent = Path.Combine(_root, "recent");
        string unplugged = @"Q:\Teaching";
        foreach (string f in new[] { open, window, recent }) Directory.CreateDirectory(f);
        var written = new AppSettings
        {
            WorkspacePath = open,
            RecentWorkingFolders = new List<string> { recent, unplugged },
        };
        written.RememberedWindows.Add(new RememberedWindow(window, 0, 0, 800, 600));
        string settings = Path.Combine(_root, "settings.json");
        written.Save(settings);

        var keep = ToolchainMirror.IndexIdsToKeep(settings)!;

        foreach (string f in new[] { open, window, recent })
            Assert.Contains(Path.GetFileName(ToolchainMirror.IndexPathFor(f))[..^ToolchainMirror.ManifestName.Length], keep);
        Assert.Contains(FolderContainers.FolderIdentifier(unplugged), keep);
        Assert.Equal(4, keep.Count);
    }
}

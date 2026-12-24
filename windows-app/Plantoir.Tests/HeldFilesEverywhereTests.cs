using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1037: every file Plantoir replaces is asked for again while another
/// program holds it, within the one bound of <see cref="HeldFiles"/>, then
/// truly refused, and a read that was refused is never followed by a write.
/// Every hold is a real open handle. No test waits: the pause is the test's
/// own, and the holder lets go in it.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class HeldFilesEverywhereTests : IDisposable
{
    private static readonly DateTime Early = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-1037-").FullName;
    private readonly List<int> _pauses = new();

    public void Dispose()
    {
        try { File.Delete(ProblemsAcknowledgements.PathFor(_root)); } catch { }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string Place(string relative, string? text = null)
    {
        string path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (text is not null) File.WriteAllText(path, text);
        return path;
    }

    /// <summary>A reader that lets others read and nothing else, as a scanner and Obsidian do.</summary>
    private static FileStream AReader(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read);

    /// <summary>A holder nobody can read past.</summary>
    private static FileStream AWholeHold(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.None);

    /// <summary>Does <paramref name="act"/> while <paramref name="holder"/> has the file, letting go at the first pause.</summary>
    private T LettingGoAtTheFirstPause<T>(FileStream holder, Func<T> act)
    {
        _pauses.Clear();
        using (holder)
        using (HeldFiles.PausingWith(milliseconds => { _pauses.Add(milliseconds); holder.Dispose(); }))
            return act();
    }

    /// <summary>
    /// Does <paramref name="act"/> with the file held past one read's whole
    /// bound; it is let go at the next pause, which only a write that follows
    /// the refused read ever reaches.
    /// </summary>
    private T PastTheBound<T>(FileStream holder, Func<T> act)
    {
        _pauses.Clear();
        using (holder)
        using (HeldFiles.PausingWith(milliseconds =>
               {
                   _pauses.Add(milliseconds);
                   if (_pauses.Count > HeldFiles.Pauses.Count) holder.Dispose();
               }))
            return act();
    }

    private void OnePause() => Assert.Equal(new[] { HeldFiles.Pauses[0] }, _pauses);

    private void NothingLeftBeside(string path) =>
        Assert.Equal(new[] { Path.GetFileName(path) }, Directory.GetFiles(Path.GetDirectoryName(path)!).Select(file => Path.GetFileName(file)));

    // ---- The two ways of asking again ------------------------------------------------

    [Fact]
    public void ARefusalThatOutlastsTheBoundIsTheSystemsOwn()
    {
        string source = Place("one/a.txt", "a");
        string target = Place("two/a.txt", "b");
        var pauses = new List<int>();
        Exception refused;
        using (AReader(target))
        using (HeldFiles.PausingWith(pauses.Add))
            refused = Assert.ThrowsAny<Exception>(() => HeldFiles.WhileHeld(() => File.Move(source, target, overwrite: true), source, target));
        Assert.IsNotType<FileInUseException>(refused);
        Assert.Equal(HeldFiles.Pauses, pauses);
        Assert.Equal("b", File.ReadAllText(target));

        // A name already taken is no hold: said at once.
        pauses.Clear();
        using (HeldFiles.PausingWith(pauses.Add))
            Assert.ThrowsAny<IOException>(() => HeldFiles.WhileHeld(() => File.Move(source, target, overwrite: false), source));
        Assert.Empty(pauses);
    }

    [Fact]
    public void ARemovalIsAskedForAgainAtAnyRefusal()
    {
        string file = Place("addon/main.js", "x");
        string folder = Path.GetDirectoryName(file)!;
        LettingGoAtTheFirstPause(AReader(file), () => { HeldFiles.RemoveAskingAgain(() => Directory.Delete(folder, recursive: true)); return true; });
        OnePause();
        Assert.False(Directory.Exists(folder));
    }

    // ---- Obsidian's app.json --------------------------------------------------------

    [Fact]
    public void ReadingViewLandsWhenObsidianLetsGoAndKeepsItsOtherSettings()
    {
        string app = Place(".obsidian/app.json", """{"showLineNumber": true}""");
        Assert.True(LettingGoAtTheFirstPause(AReader(app), () => ReferenceCopier.MakeReadingViewTheDefault(_root)));
        OnePause();
        JObject now = JObject.Parse(File.ReadAllText(app));
        Assert.Equal("preview", (string?)now["defaultViewMode"]);
        Assert.True((bool)now["showLineNumber"]!);
        NothingLeftBeside(app);
    }

    [Fact]
    public void ObsidiansSettingsThatCannotBeReadAreNeverWritten()
    {
        string app = Place(".obsidian/app.json", """{"showLineNumber": true}""");
        Assert.False(PastTheBound(AWholeHold(app), () => ReferenceCopier.MakeReadingViewTheDefault(_root)));
        Assert.Equal(HeldFiles.Pauses, _pauses);
        Assert.Equal("""{"showLineNumber": true}""", File.ReadAllText(app));
        NothingLeftBeside(app);
    }

    // ---- A section's stamp ----------------------------------------------------------

    [Fact]
    public void ADeploysStampLandsWhenItsReaderLetsGo()
    {
        Assert.True(SectionPublishState.RecordPublish(_root, 1, "old", new[] { "netlify" }, Early));
        string stamp = SectionPublishState.StampPath(_root, 1);

        Assert.True(LettingGoAtTheFirstPause(AReader(stamp), () => SectionPublishState.RecordPublish(_root, 1, "new", new[] { "netlify" }, Early)));
        OnePause();
        Assert.Equal("new", SectionPublishState.ReadStamp(_root, 1)!.Fingerprint);
        NothingLeftBeside(stamp);

        using (HeldFiles.PausingWith(_ => { }))
        using (AReader(stamp))
            Assert.False(SectionPublishState.RecordPublish(_root, 1, "newest", new[] { "netlify" }, Early));
        Assert.Equal("new", SectionPublishState.ReadStamp(_root, 1)!.Fingerprint);
        NothingLeftBeside(stamp);
    }

    [Fact]
    public void AStampBeingReplacedDoesNotReadAsNeverPublished()
    {
        Assert.True(SectionPublishState.RecordPublish(_root, 1, "f", new[] { "netlify" }, Early));
        var read = LettingGoAtTheFirstPause(AWholeHold(SectionPublishState.StampPath(_root, 1)), () => SectionPublishState.ReadStamp(_root, 1));
        Assert.Equal("f", read?.Fingerprint);
    }

    // ---- What the app keeps for itself ----------------------------------------------

    [Fact]
    public void TheDeploysSeenAreNotReplacedByAPlantoirThatCouldNotReadThem()
    {
        string file = Place("section-visits.json");
        string course = Path.Combine(_root, "courses", "ICS3U");
        var first = new SectionVisits(file, Early);
        Assert.True(SectionPublishState.RecordPublish(course, 1, "f", new[] { "netlify" }, Early.AddDays(1)));
        first.NoteSeen(_root, "ICS3U", course, 1);
        string before = File.ReadAllText(file);

        SectionVisits second = PastTheBound(AWholeHold(file), () => new SectionVisits(file, Early.AddDays(2)));
        Assert.Equal(HeldFiles.Pauses, _pauses);
        Assert.True(SectionPublishState.RecordPublish(course, 2, "f", new[] { "netlify" }, Early.AddDays(3)));
        second.NoteSeen(_root, "ICS3U", course, 2);

        // Held until Plantoir quits, and the file keeps what it had.
        Assert.Equal(Early.AddDays(3), second.SeenDeploy(_root, "ICS3U", 2));
        Assert.Equal(before, File.ReadAllText(file));
    }

    [Fact]
    public void AnswersAreNotReplacedByAPlantoirThatCouldNotReadThem()
    {
        var first = ProblemsAcknowledgements.Read(_root);
        first.RememberAnswered("A", "MPM2D", 1);
        first.Write(_root);
        string file = ProblemsAcknowledgements.PathFor(_root);

        ProblemsAcknowledgements second = PastTheBound(AWholeHold(file), () => ProblemsAcknowledgements.Read(_root));
        Assert.Equal(HeldFiles.Pauses, _pauses);
        second.RememberAnswered("B", "MPM2D", 1);
        second.Write(_root);
        Assert.Equal(new[] { "A" }, ProblemsAcknowledgements.Read(_root).Answered("MPM2D", 1));

        // One that could be read is written when its holder lets go.
        var third = ProblemsAcknowledgements.Read(_root);
        third.RememberAnswered("C", "MPM2D", 1);
        LettingGoAtTheFirstPause(AReader(file), () => { third.Write(_root); return true; });
        OnePause();
        Assert.Equal(2, ProblemsAcknowledgements.Read(_root).Answered("MPM2D", 1).Count);
    }

    [Fact]
    public void ChosenSettingsAreNotReplacedByDefaultsAfterARefusedRead()
    {
        string file = Place("settings.json");
        new AppSettings { LastLaunchedVersion = "1.9.0" }.Save(file);
        string before = File.ReadAllText(file);

        AppSettings defaults = PastTheBound(AWholeHold(file), () => AppSettings.Load(file));
        Assert.Equal(HeldFiles.Pauses, _pauses);
        Assert.Null(defaults.LastLaunchedVersion);
        defaults.Save(file);
        Assert.Equal(before, File.ReadAllText(file));

        AppSettings read = LettingGoAtTheFirstPause(AWholeHold(file), () => AppSettings.Load(file));
        Assert.Equal("1.9.0", read.LastLaunchedVersion);
        read.LastLaunchedVersion = "2.0.0";
        LettingGoAtTheFirstPause(AReader(file), () => { read.Save(file); return true; });
        OnePause();
        Assert.Equal("2.0.0", AppSettings.Load(file).LastLaunchedVersion);
        NothingLeftBeside(file);
    }

    // ---- Records other programs read ------------------------------------------------

    [Fact]
    public void AShareRecordLandsWhenItsReaderLetsGo()
    {
        string marker = Place(".cloudflare_sites/plans-2026.json", "{}");
        Assert.True(LettingGoAtTheFirstPause(AReader(marker), () => PlanSharing.WriteMarker(marker, new JsonObject { ["a"] = 1 })));
        OnePause();
        Assert.Equal(1, (int)JsonNode.Parse(File.ReadAllText(marker))!["a"]!);
        NothingLeftBeside(marker);
    }

    [Fact]
    public void AScheduledDeploysOutcomeLandsWhenTheWindowLetsGoOfTheLastOne()
    {
        string folder = Path.Combine(_root, "outcomes");
        ScheduledPublishOutcome.Record(folder, "ICS3U", 1, ScheduledPublishOutcome.Kind.Succeeded, "Netlify");
        string record = Directory.GetFiles(folder).Single();
        LettingGoAtTheFirstPause(AReader(record), () =>
        {
            ScheduledPublishOutcome.Record(folder, "ICS3U", 1, ScheduledPublishOutcome.Kind.Succeeded, "Cloudflare");
            return true;
        });
        OnePause();
        Assert.Contains("Cloudflare", File.ReadAllText(record));
    }

    // ---- The hidden store of Media, and a deploy to a folder ------------------------

    [Fact]
    public void AKeptPictureAndASmallBackupAreRenamedInWhenTheirHolderLetsGo()
    {
        string incoming = Place("store/.incoming-1", "new");
        string kept = Place("store/ab", "old");
        LettingGoAtTheFirstPause(AReader(kept), () => { SharedMediaFiles.MoveReplacingAnExistingName(incoming, kept); return true; });
        OnePause();
        Assert.Equal("new", File.ReadAllText(kept));

        string writing = Place("backups/.writing-1.zip", "zip");
        string zip = Path.Combine(_root, "backups", "ICS3U.zip");
        LettingGoAtTheFirstPause(AReader(writing), () => { SharedMediaFiles.MoveRefusingAnExistingName(writing, zip); return true; });
        OnePause();
        Assert.Equal("zip", File.ReadAllText(zip));
    }

    /// <summary>Read as empty, the record would forget the store is shared with another computer.</summary>
    [Fact]
    public void ASweepThatCannotReadItsOwnRecordRemovesNothingAndLeavesTheRecord()
    {
        var store = new SharedMediaStore(Path.Combine(_root, "courses"), () => new DateTimeOffset(Early), "THIS-PC", (int pid) => false);
        foreach (string folder in new[] { store.FilesFolder, store.ListsFolder, store.PendingFolder }) Directory.CreateDirectory(folder);
        string literal = "{\"computer\": \"THIS-PC\", \"format\": 1, \"listsFirstSeen\": {}, \"sharedWithAnotherComputer\": true, \"unneededSince\": {}}";
        File.WriteAllText(store.SweepRecordPath, literal);

        SharedMediaStore.SweepResult result = PastTheBound(AWholeHold(store.SweepRecordPath), store.Sweep);

        Assert.Equal(HeldFiles.Pauses, _pauses);
        Assert.NotNull(result.KeptEverything);
        Assert.Equal(literal, File.ReadAllText(store.SweepRecordPath));
    }

    [Fact]
    public void ADeployedPageIsExchangedWhenItsReaderLetsGo()
    {
        string deployed = Place("site/index.html", "after");
        string held = Place("held/index.html", "before");
        Assert.Null(LettingGoAtTheFirstPause(AReader(deployed), () => UndoFolderDeploy.Exchange(deployed, held, seams: null)));
        OnePause();
        Assert.Equal("before", File.ReadAllText(deployed));
        Assert.Equal("after", File.ReadAllText(held));
    }

    // ---- What keeps it so -----------------------------------------------------------

    /// <summary>
    /// A rename that replaces and is not asked again here, and why. The scan
    /// sees only <c>overwrite: true</c>: one onto a free name is refused for a
    /// held SOURCE too, and is a reviewer's to look at.
    /// </summary>
    private static readonly Dictionary<string, (int Count, string Why)> NotAskedAgainHere = new(StringComparer.Ordinal)
    {
        ["Plantoir.Core/Assist/LeaseFiles.cs"] = (1, "a lease: the caller never waits, a thread of its own tries again"),
        ["Plantoir.Core/Models/ReferenceStaging.cs"] = (1, "a lease, through LeaseFiles; the folder's exclusive create holds without it"),
        ["Plantoir.Core/Assist/ScheduledPublishOutcome.cs"] = (2, "a record under its old name: the next sweep takes it up"),
        ["Plantoir.Core/Models/ObsidianVaultList.cs"] = (1, "Obsidian's list: the teacher's press answers, and pressing again asks again (#1008)"),
        ["Plantoir.Core/Undo/UndoOpKinds.cs"] = (1, "Undo's own writer: a refusal is the step's"),
        ["Plantoir.Core/Undo/UndoNewWebsiteAfterRollOver.cs"] = (1, "Undo's own writer: a refusal is the step's"),
    };

    private static readonly Regex AReplacingRename = new(@"\bFile\.Move\s*\([^;]*overwrite:\s*true", RegexOptions.CultureInvariant);

    [Fact]
    public void EveryRenameThatReplacesIsAskedAgainOrNamedWithAReason()
    {
        UndoWriterScanTests.WritersInTheProduct(out int scanned);
        Assert.True(scanned > 300, $"the scan read {scanned} files");
        string root = WindowsApp;
        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        int asked = 0;
        foreach (string project in new[] { "Plantoir", "Plantoir.Core", "Plantoir.Mcp", "PtyDriver" })
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal)) continue;
                foreach (string line in UndoWriterScanTests.WithoutComments(File.ReadAllText(file), relative).Split('\n'))
                {
                    if (!AReplacingRename.IsMatch(line)) continue;
                    if (line.Contains("HeldFiles.Replace(", StringComparison.Ordinal) || line.Contains("HeldFiles.WhileHeld(", StringComparison.Ordinal)) asked++;
                    else found[relative] = found.GetValueOrDefault(relative) + 1;
                }
            }
        }
        Assert.True(asked >= 7, $"only {asked} renames were seen going through HeldFiles");
        var wrong = new List<string>();
        foreach (var (file, count) in found)
        {
            if (!NotAskedAgainHere.TryGetValue(file, out var named) || named.Count != count)
                wrong.Add($"{file}: {count} renames onto a file another program may hold, asked once only");
        }
        foreach (string file in NotAskedAgainHere.Keys)
        {
            if (!found.ContainsKey(file)) wrong.Add($"{file} has none any more: remove its entry");
        }
        wrong.Sort(StringComparer.Ordinal);
        Assert.True(wrong.Count == 0, "Put the rename through HeldFiles.Replace or HeldFiles.WhileHeld:\n" + string.Join("\n", wrong));
    }

    private static string WindowsApp
    {
        get
        {
            for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            {
                string candidate = Path.Combine(folder.FullName, "windows-app");
                if (Directory.Exists(Path.Combine(candidate, "Plantoir.Core"))) return candidate;
            }
            throw new DirectoryNotFoundException("Could not find windows-app/ above the test assembly.");
        }
    }
}

using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// One working folder of its own for the tests of what Plantoir removes by
/// itself (#1063, #1145): its backups, and each hold of
/// <c>backups.pruneHolds.heldByValues</c> made by its real means. Watches the
/// passes of its own flow; nothing reaches the real Recycle Bin or settings.
/// </summary>
internal sealed class BackupSpaceFixture : IDisposable
{
    // ---- Stored properties

    /// <summary>A program that is always running and is never this one: the Windows kernel's own process.</summary>
    internal const int AnotherProgram = 4;

    internal const string Code = "ICS3U";

    internal static readonly DateTime Now = new(2026, 12, 20);

    internal string Folder { get; } = RunOwnedTempFolders.Create("plantoir-backup-space-");

    internal BackupSpaceKeeper.Watch Watch { get; }

    internal TestBin Bin { get; } = new();

    internal BackupSpaceLimit Limit { get; set; } = new("test", "test", 1_000);

    internal bool Told { get; set; } = true;

    /// <summary>The folder's Undo list, once <see cref="TakeHold"/> made one.</summary>
    internal UndoJournal? Journal { get; private set; }

    // ---- Computed properties

    internal string Courses => Path.Combine(Folder, "courses");

    internal static JsonObject Contract => ContractLoader.LoadJson("course-management.json")["backups"]!.AsObject();

    // ---- Initializer

    internal BackupSpaceFixture()
    {
        Directory.CreateDirectory(Path.Combine(Courses, ".internal"));
        Watch = new BackupSpaceKeeper.Watch { Bin = Bin, Now = Now, Stored = () => new StoredBackupSpace(Limit, Told) };
        BackupSpaceKeeper.Watching.Value = Watch;
    }

    // ---- Functions

    public void Dispose()
    {
        try { Watch.LastStarted?.Wait(); } catch (AggregateException) { }
        BackupSpaceKeeper.Watching.Value = null;
        BackupSpaceKeeper.ServesAnAssistantInATest.Value = null;
        CourseActivity.Reset();
        HeldBackups.Reset();
        try { Directory.Delete(Folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    internal string PathOf(string name) => Path.Combine(CourseArchiver.BackupsDirectory(Courses, name.Split('_')[0]), name);

    /// <summary>A backup of <paramref name="bytes"/> bytes with this name.</summary>
    internal string Make(string name, int bytes = 1)
    {
        string path = PathOf(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }

    internal static string Assistants(int day) => $"{Code}_backup_2026-09-{day:00}_120000_assistant-section1.zip";

    internal bool IsThere(string name) => File.Exists(PathOf(name));

    internal string[] Names() => BackupSpace.CourseFolders(Courses).SelectMany(folder => Directory.GetFiles(folder))
        .Select(file => Path.GetFileName(file)).Order(StringComparer.Ordinal).ToArray();

    /// <summary>Starts a pass after <paramref name="name"/> was saved by the assistant, and waits for it.</summary>
    internal BackupSpaceKeeper.Outcome Pass(string name, BackupOccasion? occasion = null) =>
        BackupSpaceKeeper.Start(PathOf(name), occasion ?? new BackupOccasion.Assistant(1), Courses).GetAwaiter().GetResult();

    internal string ActivityFile(string name, string body)
    {
        string file = Path.Combine(Courses, ".internal", "activity", name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, body);
        return file;
    }

    internal static string LeaseOfAnotherProgram(string moment)
    {
        using Process other = Process.GetProcessById(AnotherProgram);
        return $"{AnotherProgram}\n{other.ProcessName}\n{moment}\n";
    }

    /// <summary>Takes one hold of <c>heldByValues</c> by its real means; dispose to let go.</summary>
    internal IDisposable TakeHold(string by, string? backup, string? sessionBegan)
    {
        string path = backup is null ? "" : PathOf(backup);
        switch (by)
        {
            case "conversation":
                return HeldBackups.HoldWhileOpen(path);
            case "outsideSession":
                return Removing(ActivityFile($"{Code}.held-backup.{AnotherProgram}", path));
            case "cannotTell":
                return Removing(ActivityFile($"{Code}.held-backup.{AnotherProgram}", ""));
            case "courseBeingPutBack":
                return CourseActivity.BeginRestore(Folder, Code);
            case "anotherCopy":
                return CourseActivity.BeginCopy(Folder, Code);
            // The menu's question, the restores and the pass of the backup just
            // made all hold through the one door (BackupsShownTests reads where).
            case "beingRead" or "restoreQuestion" or "waitingForItsPass":
                return BackupHolds.Hold(path);
            case "outsideBuild":
                return Removing(ActivityFile($"{Code}.build.{AnotherProgram}.lease", LeaseOfAnotherProgram("2026-09-03T00:00:00.0000000Z")));
            case "sinceASessionBegan":
                return Removing(ActivityFile($"{Code}.assist.{AnotherProgram}.lease", LeaseOfAnotherProgram(sessionBegan!)));
            case "outsideAssistantsProcess":
                BackupSpaceKeeper.ServesAnAssistantInATest.Value = true;
                return new WhenDisposed(() => BackupSpaceKeeper.ServesAnAssistantInATest.Value = null);
            case "undoList":
                TakeTheCourseOutHeldBy(path);
                return new WhenDisposed(() => { });
            default:
                throw new InvalidOperationException($"heldBy \"{by}\" is not one this test knows");
        }
    }

    /// <summary>A step on the folder's own Undo list that took the course out, its files held by this zip (as <c>UndoHeldByZipTests</c>).</summary>
    private void TakeTheCourseOutHeldBy(string zip)
    {
        string place = Path.Combine(Courses, Code);
        Directory.CreateDirectory(place);
        File.WriteAllText(Path.Combine(place, "Day 1.md"), "# Day 1\n");
        File.Delete(zip);
        ZipFile.CreateFromDirectory(place, zip, CompressionLevel.Fastest, includeBaseDirectory: true);
        string relative = $"courses/{Code}";
        UndoTreeListing listing = Assert.IsType<UndoTreeReading.Tree>(UndoTreeReading.Read(place, UndoListingRules.ForPlace(relative))).Listing;
        UndoTrashIdentity identity = UndoFileIdentity.ReadingAt(zip).Identity!;
        var op = new JsonObject
        {
            ["kind"] = UndoOp.RemoveTree, ["path"] = relative, ["listingSha"] = listing.Sha, ["blobs"] = new JsonArray(listing.Sha),
            ["heldBy"] = new JsonObject
            {
                ["zip"] = $"courses/_backups/{Code}/{Path.GetFileName(zip)}", ["inZip"] = Code,
                ["identity"] = new JsonObject { ["size"] = identity.Size, ["fileNumber"] = identity.FileNumber, ["modified"] = identity.Modified },
            },
        };
        var clock = new UndoTestClock(new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero));
        Journal = new UndoJournal(Path.Combine(Folder, "undo"), clock,
            process => process is not null && process.Pid == Environment.ProcessId,
            step => UndoJournalChecks.FolderIsReachable(step, clock), memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero);
        UndoOutcome made = new UndoDoor(Journal).Perform(new UndoOpsDraft
        {
            ActionKey = "deleteBackup", MadeBy = "menu", WorkingFolder = Folder, Course = Code, Ops = [op], Blobs = [listing.Bytes],
        });
        Assert.Equal(UndoOutcomeKind.Applied, made.Kind);
    }

    private static IDisposable Removing(string file) => new WhenDisposed(() => File.Delete(file));

    private sealed class WhenDisposed(Action act) : IDisposable
    {
        public void Dispose() => act();
    }

    /// <summary>A Recycle Bin of the test's own.</summary>
    internal sealed class TestBin : IUndoRecycleBin
    {
        /// <summary>Null for a drive that keeps none.</summary>
        internal long? MostItTakes { get; set; } = long.MaxValue;

        /// <summary>The names it was handed, in order.</summary>
        internal List<string> Took { get; } = [];

        /// <summary>Run before each file is taken.</summary>
        internal Action<string>? Taking { get; set; }

        public long? LimitFor(string fullPath) => MostItTakes;

        public string Recycle(string fullPath)
        {
            Taking?.Invoke(fullPath);
            File.Delete(fullPath);
            Took.Add(Path.GetFileName(fullPath));
            return fullPath;
        }
    }
}

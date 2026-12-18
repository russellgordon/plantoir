using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// The record a whole-course restore keeps in its staging folder,
/// <c>courses\.internal\restoring\&lt;id&gt;\restore.json</c>
/// (<c>contracts/file-formats.json</c> → <c>restoreRecord</c>; the mac's
/// <c>RestoreSwap.Record</c>, #873, the mac's #909). It says where the
/// restore is before each step, so the next reading of the folder, on either
/// platform, can settle one that did not finish (873-4, 873-5). Both apps
/// read the other's: an absent key reads as null, an unknown key is ignored.
/// </summary>
public sealed class RestoreRecord
{
    public const string FileName = "restore.json";
    public const string TemporaryName = ".restore.json.tmp";

    public const string Unpacking = "unpacking";
    public const string Swapping = "swapping";
    public const string Done = "done";
    public const string Stopped = "stopped";

    /// <summary>The kind of a one-section restore's record (#899 u7-6a, #949 S5a; file-formats.json → restoreRecord.fields.kind).</summary>
    public const string SectionKind = "section";

    /// <summary>The routes of a one-section restore (file-formats.json → restoreRecord.fields.route).</summary>
    public const string MenuRoute = "menu";
    public const string AssistantRoute = "assistant";
    /// <summary>The door's own swap of a section, for Undo or Redo (#949 S5b, the mac's u7-6b-1): no per-section keys, no built site discarded.</summary>
    public const string UndoRoute = "undo";

    [JsonPropertyName("version")] public int Version { get; set; } = 1;
    [JsonPropertyName("kind")] public string Kind { get; set; } = "course";
    [JsonPropertyName("section")] public int? Section { get; set; }
    [JsonPropertyName("route")] public string? Route { get; set; }
    [JsonPropertyName("course")] public string Course { get; set; } = "";
    [JsonPropertyName("backup")] public string Backup { get; set; } = "";
    /// <summary><c>backups</c> or <c>archived</c>; null (absent) reads as backups.</summary>
    [JsonPropertyName("from")] public string? From { get; set; }
    [JsonPropertyName("archive")] public string? Archive { get; set; }
    [JsonPropertyName("phase")] public string Phase { get; set; } = Unpacking;
    [JsonPropertyName("moves")] public List<RestoreSwap.Move> Moves { get; set; } = [];
    [JsonPropertyName("computer")] public string Computer { get; set; } = "";
    [JsonPropertyName("owner")] public string Owner { get; set; } = "";
    [JsonPropertyName("writtenAt")] public string WrittenAt { get; set; } = "";
    /// <summary>The Undo step this restore is or belongs to (<c>&lt;computer id&gt;-&lt;seq&gt;</c>), written by <see cref="RestoreSwap.Restore"/> on the <c>swapping</c> record (#949 S4a, S4b).</summary>
    [JsonPropertyName("journalStep")] public string? JournalStep { get; set; }
    /// <summary>True when no archive was made of a course folder that is there, decided under the hold when the moves are planned (873-3b1); never written false. Absent reads as false.</summary>
    [JsonPropertyName("keepsWhatWasReplaced")] public bool? KeepsWhatWasReplaced { get; set; }
    /// <summary>What the archive made first left out on purpose, paths inside the course (<see cref="CourseArchiver.PlantoirAddOnsIn"/>), written in the unpacking record; absent when none or no archive (873-3b2).</summary>
    [JsonPropertyName("leftOutOnPurpose")] public List<string>? LeftOutOnPurpose { get; set; }
    /// <summary>When the archive made first began, <see cref="MomentTextRoundedDown"/>, written in the unpacking record; absent with no archive (873-3b2).</summary>
    [JsonPropertyName("archiveBegan")] public string? ArchiveBegan { get; set; }
    /// <summary>Written with phase swapping (<see cref="RestoreSwap.WrittenAfterMoment(DateTime, string)"/>): a file of the backup's items with a time later than it was written while they were in the course (873-4d). Absent: nothing is judged written.</summary>
    [JsonPropertyName("writtenAfter")] public string? WrittenAfter { get; set; }

    /// <summary>The mac leaves out a key with no value, and so does this writer.</summary>
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>A moment as a record writes it (the mac's <c>momentText</c>): ISO 8601, fractional seconds, UTC.</summary>
    public static string MomentText(DateTime moment) =>
        moment.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    /// <summary>
    /// A moment to the millisecond, rounded DOWN (the mac's
    /// <c>momentTextRoundedDown</c>), so a file written in that millisecond is
    /// judged written after it: the side that keeps.
    /// </summary>
    public static string MomentTextRoundedDown(DateTime moment)
    {
        DateTime utc = moment.ToUniversalTime();
        return MomentText(new DateTime(utc.Ticks - utc.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc));
    }

    /// <summary>A moment a record wrote (either app's ISO 8601), in UTC, or null when it does not read (the mac's <c>parsedMoment</c>).</summary>
    public static DateTime? ParsedMoment(string text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var moment)
            ? moment.UtcDateTime
            : null;

    /// <summary>The record as JSON, keys as the contract names them.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>
    /// Writes the record into <paramref name="staging"/>: to
    /// <see cref="TemporaryName"/>, flushed past the disk's cache, then renamed
    /// over <see cref="FileName"/> durably (<see cref="UndoSwap.Rename"/>,
    /// write-through), so a power cut leaves the old record or the new one,
    /// never half of one. <paramref name="flushed"/> is a test's look at each flush.
    /// </summary>
    public static void Write(RestoreRecord record, string staging, Action<string>? flushed = null) =>
        WriteTo(record, Path.Combine(staging, FileName), flushed);

    /// <summary>The same, onto <paramref name="path"/>: a settler's claim (<c>restore.settling.&lt;pid&gt;.json</c>) as well as <see cref="FileName"/> (review 2b, LOW 2).</summary>
    public static void WriteTo(RestoreRecord record, string path, Action<string>? flushed = null)
    {
        string temporary = Path.Combine(Path.GetDirectoryName(path)!, TemporaryName);
        File.WriteAllBytes(temporary, System.Text.Encoding.UTF8.GetBytes(record.ToJson()));
        Flush(temporary, flushed);
        // MOVEFILE_WRITE_THROUGH (or the POSIX-semantics rename): the rename is on the disk when it returns.
        // Windows has no handle on a folder to flush, so this is the folder's flush (the mac flushes the folder after).
        int error = UndoSwap.Rename(temporary, path, replace: true);
        if (error != 0) throw new IOException(new System.ComponentModel.Win32Exception(error).Message);
    }

    /// <summary>The record in a file, or null when there is none that reads (the mac's <c>readRecord</c>).</summary>
    public static RestoreRecord? Read(string path)
    {
        try { return JsonSerializer.Deserialize<RestoreRecord>(File.ReadAllBytes(path), Options); }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// Flushes a file past the disk's cache (<c>FileStream.Flush(true)</c>,
    /// FlushFileBuffers): the record's temporary, and the archive made first.
    /// </summary>
    public static void Flush(string path, Action<string>? flushed = null)
    {
        // FlushFileBuffers needs a handle that may write; nothing is written through it.
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            stream.Flush(flushToDisk: true);
        flushed?.Invoke(path);
    }
}

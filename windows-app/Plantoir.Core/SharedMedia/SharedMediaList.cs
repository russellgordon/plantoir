using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Plantoir.Core.SharedMedia;

/// <summary>Why a list in the store could not be read (#912 W2): the mac's <c>SharedMediaList.Problem</c>.</summary>
public enum SharedMediaListProblem
{
    /// <summary>Not a JSON object.</summary>
    NotJson,

    /// <summary>A format number other than 1; the detail is the number.</summary>
    WrongFormat,

    /// <summary>A field missing or of the wrong kind; the detail is its name (<c>media.path</c> for a file's).</summary>
    MissingField,

    /// <summary>A path that could point outside the course's Media folder; the detail is the path.</summary>
    UnsafePath,

    /// <summary>A checksum that is not 64 lower-case hex digits; the detail is the text.</summary>
    BadChecksum,
}

/// <summary>
/// A list that could not be read (#912 W2), with the mac's case and what it names.
/// Program words for the trail, never a teacher's. Never a reason to guess: a sweep
/// that meets one deletes nothing, and a restore that meets one refuses.
/// </summary>
public sealed class SharedMediaListException : Exception
{
    // ---- Initializer ---------------------------------------------------------------

    public SharedMediaListException(SharedMediaListProblem problem, string detail)
        : base("shared Media list: " + problem + " " + detail)
    {
        Problem = problem;
        Detail = detail;
    }

    // ---- Stored properties ---------------------------------------------------------

    public SharedMediaListProblem Problem { get; }

    public string Detail { get; }
}

/// <summary>
/// What a small backup records about the Media folder it left out (#912 W2): every
/// file by path, checksum, size and date, and every folder, so a restore can put the
/// folder back exactly as a whole zip would have. The mac's <c>SharedMediaList</c>
/// (<c>SharedMediaList.swift</c> 1 to 295), in the format
/// <c>file-formats.json</c> → <c>sharedMediaStore.list</c>.
///
/// Paths are kept, compared and split exactly as given: by UTF-16 code unit
/// (ordinal), split on the <c>/</c> code unit, never normalised and never by text
/// element. A <c>/</c> or a backslash is one code unit in UTF-16 as it is one byte in
/// UTF-8, so the parts are the mac's parts.
///
/// <c>mode</c>: Windows writes 420 for a file and 493 for a folder and ignores what
/// it reads (the format's own words), so the record carries none.
/// </summary>
public sealed record SharedMediaList
{
    // ---- Types ---------------------------------------------------------------------

    /// <summary>One file of the Media folder.</summary>
    /// <param name="Path">From the course folder: always <c>Media/…</c>, <c>/</c> between parts.</param>
    /// <param name="Sha256">64 lower-case hex digits: also its name in the store.</param>
    /// <param name="Size">Its length in bytes.</param>
    /// <param name="Modified">When it was last changed, put back on the restored file.</param>
    public sealed record MediaFile(string Path, string Sha256, long Size, DateTimeOffset Modified);

    /// <summary>One folder inside Media, Media itself included, so an empty folder comes back too.</summary>
    public sealed record MediaFolder(string Path);

    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The format number this version writes and is the only one it reads.</summary>
    public const int FormatNumber = 1;

    /// <summary>The folder a small backup leaves out, at the top of the course, spelled exactly so.</summary>
    public const string MediaFolderName = "Media";

    /// <summary>What Windows writes as a file's <c>mode</c> (0644).</summary>
    public const int FileMode = 420;

    /// <summary>What Windows writes as a folder's <c>mode</c> (0755), as the format's example has it.</summary>
    public const int FolderMode = 493;

    /// <summary>The course code the backup is of.</summary>
    public required string Course { get; init; }

    /// <summary>The backup's zip file name, which <c>lists/</c> is keyed on.</summary>
    public required string BackupName { get; init; }

    /// <summary>When the backup was written, by the clock of the computer that wrote it.</summary>
    public required DateTimeOffset WrittenAt { get; init; }

    /// <summary>Which computer wrote it.</summary>
    public required string Host { get; init; }

    public required IReadOnlyList<MediaFile> Media { get; init; }

    public required IReadOnlyList<MediaFolder> Folders { get; init; }

    // ---- Computed properties -------------------------------------------------------

    /// <summary>Every checksum the list names, once each.</summary>
    public IReadOnlySet<string> Checksums
    {
        get
        {
            HashSet<string> result = new(StringComparer.Ordinal);
            foreach (MediaFile file in Media)
            {
                result.Add(file.Sha256);
            }
            return result;
        }
    }

    // ---- Functions -----------------------------------------------------------------

    /// <summary>Equal when every field is, files and folders in the same order, paths compared ordinally.</summary>
    public bool Equals(SharedMediaList? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        return string.Equals(Course, other.Course, StringComparison.Ordinal)
            && string.Equals(BackupName, other.BackupName, StringComparison.Ordinal)
            && WrittenAt == other.WrittenAt
            && string.Equals(Host, other.Host, StringComparison.Ordinal)
            && Media.SequenceEqual(other.Media)
            && Folders.SequenceEqual(other.Folders);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(Course, BackupName, WrittenAt, Host, Media.Count, Folders.Count);
    }

    /// <summary>The list as the JSON both apps write: UTF-8, keys in ordinal order, moments in UTC with milliseconds.</summary>
    public byte[] Encode()
    {
        JsonArray mediaObjects = [];
        foreach (MediaFile file in Media)
        {
            mediaObjects.Add(new JsonObject
            {
                ["mode"] = FileMode,
                ["modified"] = SharedMediaMoments.Text(file.Modified),
                ["path"] = file.Path,
                ["sha256"] = file.Sha256,
                ["size"] = file.Size,
            });
        }
        JsonArray folderObjects = [];
        foreach (MediaFolder folder in Folders)
        {
            folderObjects.Add(new JsonObject
            {
                ["mode"] = FolderMode,
                ["path"] = folder.Path,
            });
        }
        JsonObject list = new()
        {
            ["backup"] = BackupName,
            ["course"] = Course,
            ["folders"] = folderObjects,
            ["format"] = FormatNumber,
            ["host"] = Host,
            ["kind"] = "backup",
            ["media"] = mediaObjects,
            ["writtenAt"] = SharedMediaMoments.Text(WrittenAt),
        };
        return Written(list);
    }

    /// <summary>
    /// Reads a list, refusing anything that is not exactly what this version writes:
    /// another format number, a missing field, a checksum that is not one, or a path
    /// that could point outside the course's Media folder.
    /// </summary>
    public static SharedMediaList Decode(byte[] data)
    {
        JsonObject list = ObjectIn(data);
        RequireFormat(list);
        if (TextOf(list, "kind") != "backup")
        {
            throw new SharedMediaListException(SharedMediaListProblem.MissingField, "kind");
        }
        string course = TextOf(list, "course") ?? throw Missing("course");
        string backupName = TextOf(list, "backup") ?? throw Missing("backup");
        DateTimeOffset writtenAt = MomentOf(list, "writtenAt") ?? throw Missing("writtenAt");
        string host = TextOf(list, "host") ?? throw Missing("host");
        JsonArray mediaObjects = list["media"] as JsonArray ?? throw Missing("media");
        JsonArray folderObjects = list["folders"] as JsonArray ?? throw Missing("folders");

        List<MediaFile> media = [];
        foreach (JsonNode? node in mediaObjects)
        {
            JsonObject file = node as JsonObject ?? throw Missing("media");
            string path = TextOf(file, "path") ?? throw Missing("media.path");
            if (!IsSafeMediaPath(path))
            {
                throw new SharedMediaListException(SharedMediaListProblem.UnsafePath, path);
            }
            string checksum = TextOf(file, "sha256") ?? throw Missing("media.sha256");
            if (!IsChecksum(checksum))
            {
                throw new SharedMediaListException(SharedMediaListProblem.BadChecksum, checksum);
            }
            long size = SizeOf(file) ?? throw Missing("media.size");
            DateTimeOffset modified = MomentOf(file, "modified") ?? throw Missing("media.modified");
            media.Add(new MediaFile(path, checksum, size, modified));
        }

        List<MediaFolder> folders = [];
        foreach (JsonNode? node in folderObjects)
        {
            JsonObject folder = node as JsonObject ?? throw Missing("folders");
            string path = TextOf(folder, "path") ?? throw Missing("folders.path");
            bool isMediaItself = string.Equals(path, MediaFolderName, StringComparison.Ordinal);
            if (!isMediaItself && !IsSafeMediaPath(path))
            {
                throw new SharedMediaListException(SharedMediaListProblem.UnsafePath, path);
            }
            folders.Add(new MediaFolder(path));
        }

        return new SharedMediaList
        {
            Course = course,
            BackupName = backupName,
            WrittenAt = writtenAt,
            Host = host,
            Media = media,
            Folders = folders,
        };
    }

    /// <summary>
    /// <c>Media/…</c> with no part that is empty, <c>.</c> or <c>..</c>, and no backslash
    /// or NUL anywhere (a Windows separator read on the mac is one strange name, and on
    /// Windows a way out of the folder). Judged by code unit, never by text element.
    /// </summary>
    public static bool IsSafeMediaPath(string path)
    {
        List<string> parts = PathParts(path);
        if (parts.Count < 2 || !string.Equals(parts[0], MediaFolderName, StringComparison.Ordinal))
        {
            return false;
        }
        foreach (string part in parts)
        {
            if (part.Length == 0 || part == "." || part == "..")
            {
                return false;
            }
            if (part.Contains('\\') || part.Contains('\0'))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>A list path's parts, split on the <c>/</c> code unit only, empty parts kept.</summary>
    public static List<string> PathParts(string path)
    {
        List<string> parts = [];
        int start = 0;
        for (int index = 0; index < path.Length; index++)
        {
            if (path[index] == '/')
            {
                parts.Add(path.Substring(start, index - start));
                start = index + 1;
            }
        }
        parts.Add(path.Substring(start));
        return parts;
    }

    /// <summary>64 lower-case hexadecimal digits.</summary>
    public static bool IsChecksum(string text)
    {
        if (text.Length != 64)
        {
            return false;
        }
        foreach (char unit in text)
        {
            bool isDigit = unit >= '0' && unit <= '9';
            bool isLowerHex = unit >= 'a' && unit <= 'f';
            if (!isDigit && !isLowerHex)
            {
                return false;
            }
        }
        return true;
    }

    // ---- Shared with SharedMediaHold ------------------------------------------------

    /// <summary>The JSON object in <paramref name="data"/>, or <see cref="SharedMediaListProblem.NotJson"/>.</summary>
    internal static JsonObject ObjectIn(byte[] data)
    {
        try
        {
            if (JsonNode.Parse(data) is JsonObject found)
            {
                return found;
            }
        }
        catch (JsonException)
        {
        }
        catch (ArgumentException)
        {
        }
        throw new SharedMediaListException(SharedMediaListProblem.NotJson, "");
    }

    /// <summary>Refuses a list or hold whose format is missing or is not <see cref="FormatNumber"/>.</summary>
    internal static void RequireFormat(JsonObject list)
    {
        if (list["format"] is not JsonValue value || !value.TryGetValue(out int format))
        {
            throw Missing("format");
        }
        if (format != FormatNumber)
        {
            throw new SharedMediaListException(SharedMediaListProblem.WrongFormat, format.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>The text of a string field, or null when it is missing or not a string.</summary>
    internal static string? TextOf(JsonObject list, string field)
    {
        if (list[field] is JsonValue value && value.TryGetValue(out string? text))
        {
            return text;
        }
        return null;
    }

    /// <summary>The moment a string field names, or null.</summary>
    internal static DateTimeOffset? MomentOf(JsonObject list, string field)
    {
        string? text = TextOf(list, field);
        if (text == null)
        {
            return null;
        }
        return SharedMediaMoments.Read(text);
    }

    internal static SharedMediaListException Missing(string field)
    {
        return new SharedMediaListException(SharedMediaListProblem.MissingField, field);
    }

    /// <summary>UTF-8 JSON with every object's keys in ordinal order (the mac's <c>.sortedKeys</c>).</summary>
    internal static byte[] Written(JsonObject list)
    {
        JsonSerializerOptions options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        return Encoding.UTF8.GetBytes(Sorted(list).ToJsonString(options));
    }

    private static JsonNode? Sorted(JsonNode? node)
    {
        if (node is JsonObject source)
        {
            List<string> keys = [];
            foreach (KeyValuePair<string, JsonNode?> property in source)
            {
                keys.Add(property.Key);
            }
            keys.Sort(StringComparer.Ordinal);
            JsonObject result = new();
            foreach (string key in keys)
            {
                result[key] = Sorted(source[key]);
            }
            return result;
        }
        if (node is JsonArray array)
        {
            JsonArray result = [];
            foreach (JsonNode? item in array)
            {
                result.Add(Sorted(item));
            }
            return result;
        }
        return node?.DeepClone();
    }

    /// <summary>A file's size: any JSON number, as the mac's <c>NSNumber.int64Value</c> reads it.</summary>
    private static long? SizeOf(JsonObject file)
    {
        if (file["size"] is not JsonValue value)
        {
            return null;
        }
        if (value.TryGetValue(out long whole))
        {
            return whole;
        }
        if (value.TryGetValue(out double number))
        {
            return (long)number;
        }
        return null;
    }
}

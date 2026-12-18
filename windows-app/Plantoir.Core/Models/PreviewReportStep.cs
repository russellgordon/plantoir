using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// What landing a preview's report came to (#899 Win-18): the console
/// sentences to show when the step was made (<see cref="Console"/> not
/// null); otherwise nothing landed and nothing was written, unless the door
/// stopped part way or could not finish, when <see cref="Said"/> carries its
/// own sentence for the caller to show (never an exception swallowed).
/// </summary>
internal sealed record PreviewReportLanding(IReadOnlyList<string>? Console, string? Said)
{
    // ---- Computed properties ---------------------------------------------------------

    internal bool Made => Console is not null;

    internal static PreviewReportLanding Nothing => new(null, null);
}

/// <summary>
/// A preview's changes to a course as ONE step of their own (#899 Win-18, the
/// Windows copy of the mac's <c>PreviewSettingsStep</c> at U4d-P2: U4d-5,
/// 5f, 5b2, P1, P2; ruled 11-26, U4 plan Q2; Q-P of 2026-12-12). The build,
/// passed <c>--report-preflight-changes &lt;file&gt;</c>, writes nothing in
/// the course: it writes its WHOLE report to that file and prints one
/// <c>PLANTOIR_PREFLIGHT_CHANGES: {"sha256": "&lt;hex&gt;"}</c> line. Given the
/// file's bytes and the line's SHA-256, <see cref="Land(byte[], string, Course, UndoStepMaker, UndoForThisProcess?, UndoDoor?)"/>
/// lands the report as ONE step (action <c>preview</c>, the maker handed,
/// holds the course, no section) or nothing: each settings member an
/// <c>editJSON</c> planned from the settings' bytes read once and compared
/// with <c>config.readSha</c>; each page a write planned from its bytes read
/// once and compared with its <c>readSha</c>, its new bytes
/// <c>read[0..from) + UTF-8(insert) + read[from+remove..)</c> in BYTES (a
/// CR LF page stays CR LF outside the splice). Any mismatch lands nothing.
/// Reading and removing the file, and the line's place in a run, are the
/// caller's (Win-19); nothing calls this from a preview yet.
/// </summary>
internal static class PreviewReportStep
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>The line's prefix: <c>build_site.py</c>'s <c>PREFLIGHT_CHANGES_MARKER</c>.</summary>
    internal const string MarkerPrefix = "PLANTOIR_PREFLIGHT_CHANGES:";

    /// <summary>The step's action key (Undo Preview).</summary>
    internal const string ActionKey = "preview";

    /// <summary>The only members a preflight writes (the mac's U4d-4); a report naming any other lands nothing.</summary>
    internal static readonly string[] MembersAPreflightWrites =
        ["shared_folders", "shared_files", "per_section_folders", "per_section_files", "expandable"];

    /// <summary>Called once every file has been read and compared, before the step is planned, so a test can change a file in between. Null in the app.</summary>
    internal static Action? AfterTheReadsAreCompared { get; set; }

    // ---- Nested types ----------------------------------------------------------------

    /// <summary>One settings member the build would have changed (its before is proved by the settings' readSha).</summary>
    internal sealed record MemberChange(string Key, JToken After);

    /// <summary>One page the build would have written, as a splice of the bytes it read.</summary>
    internal sealed record Page(string Path, string ReadSha, long From, long Remove, string Insert)
    {
        /// <summary><paramref name="read"/> with the splice applied, in bytes; null when it does not fit them.</summary>
        internal byte[]? SplicedInto(byte[] read)
        {
            if (From < 0 || Remove < 0 || From > read.Length || Remove > read.Length - From) return null;
            int from = (int)From;
            int remove = (int)Remove;
            byte[] insert = new UTF8Encoding(false).GetBytes(Insert);
            byte[] result = new byte[read.Length - remove + insert.Length];
            Array.Copy(read, 0, result, 0, from);
            Array.Copy(insert, 0, result, from, insert.Length);
            Array.Copy(read, from + remove, result, from + insert.Length, read.Length - from - remove);
            return result;
        }
    }

    /// <summary>What one report file carries.</summary>
    internal sealed record Report(string? ConfigReadSha, IReadOnlyList<MemberChange> Members,
                                  IReadOnlyList<Page> Pages, IReadOnlyList<string> Console);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The SHA-256 of <paramref name="data"/> in lower-case hex, as Python's <c>hexdigest</c>.</summary>
    internal static string Sha256Hex(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    /// <summary>The SHA-256 a report line names, or null when the line is not one.</summary>
    internal static string? Sha256InLine(string line)
    {
        if (!line.StartsWith(MarkerPrefix + " ", StringComparison.Ordinal)) return null;
        JObject? json = ParseObject(line.Substring(MarkerPrefix.Length + 1));
        if (json?["sha256"] is JValue { Type: JTokenType.String } sha) return (string?)sha;
        return null;
    }

    /// <summary>The report a file's bytes carry, or null when they do not read as the build writes them.</summary>
    internal static Report? ReportIn(byte[] json)
    {
        string text;
        try { text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(json); }
        catch (DecoderFallbackException) { return null; }
        JObject? root = ParseObject(text);
        if (root is null) return null;

        string? configReadSha = null;
        var members = new List<MemberChange>();
        if (root.TryGetValue("config", out JToken? config))
        {
            if (config is not JObject configObject
                || configObject["readSha"] is not JValue { Type: JTokenType.String } readSha
                || configObject["members"] is not JObject memberObject) return null;
            configReadSha = (string?)readSha;
            var keys = new List<string>();
            foreach (JProperty property in memberObject.Properties()) keys.Add(property.Name);
            keys.Sort(StringComparer.Ordinal);
            foreach (string key in keys)
            {
                if (Array.IndexOf(MembersAPreflightWrites, key) < 0) return null;
                if (memberObject[key] is not JObject change || !change.TryGetValue("after", out JToken? after)) return null;
                members.Add(new MemberChange(key, after.DeepClone()));
            }
        }

        var pages = new List<Page>();
        if (root.TryGetValue("pages", out JToken? pageList))
        {
            if (pageList is not JArray entries) return null;
            foreach (JToken entry in entries)
            {
                if (entry is not JObject page
                    || page["path"] is not JValue { Type: JTokenType.String } path
                    || page["readSha"] is not JValue { Type: JTokenType.String } pageSha
                    || WholeNumber(page["from"]) is not { } from
                    || WholeNumber(page["remove"]) is not { } remove
                    || page["insert"] is not JValue { Type: JTokenType.String } insert
                    || !IsAPageInsideTheCourse((string)path!)) return null;
                pages.Add(new Page((string)path!, (string)pageSha!, from, remove, (string)insert!));
            }
        }

        var console = new List<string>();
        if (root.TryGetValue("console", out JToken? sentences))
        {
            if (sentences is not JArray list) return null;
            foreach (JToken sentence in list)
            {
                if (sentence is not JValue { Type: JTokenType.String }) return null;
                console.Add((string)sentence!);
            }
        }
        return new Report(configReadSha, members, pages, console);
    }

    /// <summary>A JSON number that is a whole number (never a boolean), else null.</summary>
    internal static long? WholeNumber(JToken? value)
    {
        if (value is not JValue number) return null;
        if (number.Type == JTokenType.Integer)
        {
            try { return (long)number; }
            catch (OverflowException) { return null; }
        }
        if (number.Type != JTokenType.Float) return null;
        double asDouble = (double)number;
        if (double.IsNaN(asDouble) || double.IsInfinity(asDouble) || Math.Floor(asDouble) != asDouble) return null;
        if (asDouble < long.MinValue || asDouble > long.MaxValue) return null;
        return (long)asDouble;
    }

    /// <summary>
    /// A page path as the build names a page inside the course: relative,
    /// <c>/</c> separated, no empty, <c>.</c> or <c>..</c> part, ending in
    /// <c>.md</c>. On Windows a backslash or a colon is a separator or a
    /// drive (or a stream), never part of a <c>/</c>-separated name, so a
    /// path holding either is not one.
    /// </summary>
    internal static bool IsAPageInsideTheCourse(string path)
    {
        if (path.Length == 0 || path.StartsWith('/')) return false;
        if (path.Contains('\\') || path.Contains(':')) return false;
        foreach (string part in path.Split('/'))
        {
            if (part.Length == 0 || part == "." || part == "..") return false;
        }
        return path.EndsWith(".md", StringComparison.Ordinal);
    }

    /// <summary>
    /// Lands the report file's bytes on the build's line: their SHA-256 must
    /// be <paramref name="lineSha"/>, and they must read as a report. Reading
    /// and removing the file are the caller's.
    /// </summary>
    internal static PreviewReportLanding Land(byte[] reportFile, string lineSha, Course course, UndoStepMaker maker,
                                              UndoForThisProcess? undo = null, UndoDoor? door = null)
    {
        if (!string.Equals(Sha256Hex(reportFile), lineSha, StringComparison.Ordinal)) return PreviewReportLanding.Nothing;
        Report? report = ReportIn(reportFile);
        if (report is null) return PreviewReportLanding.Nothing;
        return Land(report, course, maker, undo, door);
    }

    /// <summary>The files a report changes, each read once (#1071 D2c): the bytes compared and the bytes planned.</summary>
    internal sealed record ComparedReads(IReadOnlyList<(string FullPath, byte[] Read, byte[] Planned)> Pages, byte[]? SettingsRead);

    /// <summary>
    /// Every file <paramref name="report"/> changes, read once and compared
    /// on those very bytes with what the build read; null when one changed
    /// since, cannot be read, or the report changes nothing. Shared by a
    /// preview's step and a deploy's (#1071 D2c, the mac's comparedReads).
    /// </summary>
    internal static ComparedReads? CompareReads(Report report, Course course)
    {
        if (report.Members.Count == 0 && report.Pages.Count == 0) return null;
        var pageReads = new List<(string FullPath, byte[] Read, byte[] Planned)>();
        foreach (Page page in report.Pages)
        {
            string fullPath = Path.Combine(course.DirectoryPath, page.Path.Replace('/', Path.DirectorySeparatorChar));
            byte[]? read = ReadOnce(fullPath);
            if (read is null || !string.Equals(Sha256Hex(read), page.ReadSha, StringComparison.Ordinal)) return null;
            byte[]? spliced = page.SplicedInto(read);
            if (spliced is null) return null;
            pageReads.Add((fullPath, read, spliced));
        }
        byte[]? settingsRead = null;
        if (report.Members.Count > 0)
        {
            settingsRead = ReadOnce(CourseConfiguration.FileALinkLeadsTo(course.ConfigFilePath));
            if (settingsRead is null || report.ConfigReadSha is null
                || !string.Equals(Sha256Hex(settingsRead), report.ConfigReadSha, StringComparison.Ordinal)) return null;
        }
        return new ComparedReads(pageReads, settingsRead);
    }

    /// <summary>The settings as the report leaves them: its members over the values read.</summary>
    internal static Func<JObject, JObject> SettingsChangeOf(Report report)
    {
        IReadOnlyList<MemberChange> members = report.Members;
        return values =>
        {
            var changed = (JObject)values.DeepClone();
            foreach (MemberChange member in members) changed[member.Key] = member.After.DeepClone();
            return changed;
        };
    }

    /// <summary>
    /// Plans <paramref name="report"/>'s writes into <paramref name="step"/>
    /// from <paramref name="reads"/>; the caller makes the step and then
    /// calls <c>FinishRecord</c> with the answer. Throws as
    /// <c>PlanRecordOnDisk</c> does, before it plans anything.
    /// </summary>
    internal static CourseConfiguration.PlannedRecord? Plan(Report report, ComparedReads reads, Course course, UndoActionStep step)
    {
        CourseConfiguration.PlannedRecord? planned = null;
        if (reads.SettingsRead is not null)
            planned = course.Configuration.PlanRecordOnDisk(SettingsChangeOf(report), course.ConfigFilePath, reads.SettingsRead, step);
        foreach ((string fullPath, byte[] read, byte[] plannedBytes) in reads.Pages)
            step.WriteBytes(fullPath, plannedBytes, plannedFrom: read);
        return planned;
    }

    /// <summary>Lands <paramref name="report"/> as ONE step, or nothing at all.</summary>
    internal static PreviewReportLanding Land(Report report, Course course, UndoStepMaker maker,
                                              UndoForThisProcess? undo = null, UndoDoor? door = null)
    {
        // Every file read once, and compared on those very bytes.
        ComparedReads? reads = CompareReads(report, course);
        if (reads is null) return PreviewReportLanding.Nothing;

        AfterTheReadsAreCompared?.Invoke();

        var step = new UndoActionStep(maker, HowITeachSettingsRow.WorkingFolderOf(course.DirectoryPath), course.Code,
            section: null, holds: "course", undo: undo, door: door);
        CourseConfiguration.PlannedRecord? planned = null;
        try
        {
            planned = Plan(report, reads, course, step);
            step.Make();
        }
        catch (UndoStepStoppedByATestException)
        {
            throw;
        }
        catch (Exception error) when (error is UndoStepLeftPartWayException or UndoStepCouldNotFinishException)
        {
            // Not "nothing": the door's own sentence says where things stand.
            return new PreviewReportLanding(null, error.Message);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            // Nothing landed: a file changed since it was read, the list or
            // the course refused. The next preview reports it again.
            return PreviewReportLanding.Nothing;
        }
        if (planned is not null) course.Configuration.FinishRecord(planned, SettingsChangeOf(report), course.ConfigFilePath);
        return new PreviewReportLanding(report.Console, null);
    }

    /// <summary>A file's bytes, read once; null when it cannot be read.</summary>
    private static byte[]? ReadOnce(string fullPath)
    {
        try { return File.ReadAllBytes(fullPath); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>A JSON object read with nothing turned into a date, or null.</summary>
    private static JObject? ParseObject(string text)
    {
        try
        {
            using var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None };
            JToken token = JToken.ReadFrom(reader);
            if (reader.Read() && reader.TokenType != JsonToken.Comment) return null;
            return token as JObject;
        }
        catch (JsonException) { return null; }
    }
}

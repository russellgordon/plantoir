using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Plantoir.Core.Models;

/// <summary>
/// What a teacher has ANSWERED about each section's problems, and which
/// changes are already on the trail — one small file per working folder,
/// <c>%LOCALAPPDATA%\Plantoir\problems-acknowledged\&lt;folder id&gt;.json</c>
/// (<c>sectionProblems.band</c>; #717 plan review, HIGH 2). The mac keeps the
/// same shape under its Application Support, so the two are easy to compare,
/// though nothing shares the file.
/// </summary>
/// <remarks>
/// <para><b>Never in the record</b>, which the build rewrites, and never in the
/// teacher's folder. Under <see cref="AppDataRoot"/>, so <c>--state-dir</c>
/// and the unit suite keep their own — unlike the record, which is where the
/// launchers built (<see cref="BuildOutputLocation.WhereTheLaunchersBuild"/>).</para>
///
/// <para>Per section key <c>"&lt;course lowercased&gt;/&lt;section&gt;"</c>: <c>answered</c>
/// and <c>noted</c>, each the last <see cref="Kept"/> keys
/// (<c>band.acknowledgedKept</c>), oldest dropped first; and <c>seen</c> (#991),
/// the ids of the rows an answer covered, never longer than the record it
/// was read with. Written whole and atomically; a file that cannot be written costs
/// at most one line shown again. One that is there and could not be read is not
/// written at all (#1037), so the answers it holds are never replaced by a few.</para>
/// </remarks>
public sealed class ProblemsAcknowledgements
{
    /// <summary>How many keys of each list are kept per section.</summary>
    public const int Kept = 20;

    private readonly Dictionary<string, List<string>> _answered = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _noted = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _seen = new(StringComparer.Ordinal);

    /// <summary>The file was there and refused when these were read, so <see cref="Write"/> leaves it as it is.</summary>
    private bool _couldNotBeRead;

    /// <summary>Whether the file was there and refused when these were read: the store then asks for it again.</summary>
    internal bool CouldNotBeRead => _couldNotBeRead;

    /// <summary>Every read-modify-write of any working folder's file, in this process.</summary>
    internal static readonly object Gate = new();

    public static string FolderPath => AppDataRoot.Combine("problems-acknowledged");

    /// <summary>One working folder's file, named by the eight characters its builds folder is.</summary>
    public static string PathFor(string workingFolder) =>
        Path.Combine(FolderPath, FolderContainers.FolderIdentifier(workingFolder) + ".json");

    public static string SectionKeyFor(string courseCode, int sectionNumber) =>
        $"{courseCode.ToLowerInvariant()}/{sectionNumber}";

    /// <summary>The file for <paramref name="workingFolder"/>, or an empty one. Never throws.</summary>
    /// <param name="pause">How a held file is waited for: <see cref="HeldFiles"/>' own way by default.</param>
    public static ProblemsAcknowledgements Read(string workingFolder, Action<int>? pause = null)
    {
        var read = new ProblemsAcknowledgements();
        try
        {
            string path = PathFor(workingFolder);
            HeldFiles.FileBytes found = HeldFiles.ReadBytes(path, pause);
            read._couldNotBeRead = found.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow;
            if (found.Outcome != HeldFiles.ReadOutcome.Read) return read;
            if (JsonNode.Parse(HeldFiles.TextOf(found.Data!)) is not JsonObject root) return read;
            if (root["sections"] is not JsonObject sections) return read;
            foreach (var (name, value) in sections)
            {
                if (value is not JsonObject entry) continue;
                read._answered[name] = SectionProblemsRecord.Texts(entry["answered"]).ToList();
                read._noted[name] = SectionProblemsRecord.Texts(entry["noted"]).ToList();
                read._seen[name] = SectionProblemsRecord.Texts(entry["seen"]).ToList();
            }
        }
        catch (Exception) { }
        return read;
    }

    public IReadOnlySet<string> Answered(string courseCode, int sectionNumber) =>
        _answered.TryGetValue(SectionKeyFor(courseCode, sectionNumber), out var list)
            ? list.ToHashSet(StringComparer.Ordinal) : new HashSet<string>();

    public IReadOnlySet<string> Noted(string courseCode, int sectionNumber) =>
        _noted.TryGetValue(SectionKeyFor(courseCode, sectionNumber), out var list)
            ? list.ToHashSet(StringComparer.Ordinal) : new HashSet<string>();

    /// <summary>The ids of the rows an answer has covered (#991).</summary>
    public IReadOnlySet<string> Seen(string courseCode, int sectionNumber) =>
        _seen.TryGetValue(SectionKeyFor(courseCode, sectionNumber), out var list)
            ? list.ToHashSet(StringComparer.Ordinal) : new HashSet<string>();

    /// <summary>Replaces what the answers cover for a section, whole.</summary>
    public void RememberSeen(IEnumerable<string> rowIds, string courseCode, int sectionNumber) =>
        _seen[SectionKeyFor(courseCode, sectionNumber)] = rowIds.OrderBy(id => id, StringComparer.Ordinal).ToList();

    public void RememberAnswered(string alertKey, string courseCode, int sectionNumber) =>
        Remember(_answered, alertKey, courseCode, sectionNumber);

    public void RememberNoted(string alertKey, string courseCode, int sectionNumber) =>
        Remember(_noted, alertKey, courseCode, sectionNumber);

    /// <summary>Adds what <paramref name="session"/> holds: the answers given while the file could not be read.</summary>
    internal void TakeIn(ProblemsAcknowledgements session)
    {
        AddEach(session._answered, _answered);
        AddEach(session._noted, _noted);
        foreach (var (name, ids) in session._seen)
        {
            var together = new HashSet<string>(ids, StringComparer.Ordinal);
            if (_seen.TryGetValue(name, out var before)) together.UnionWith(before);
            _seen[name] = together.OrderBy(id => id, StringComparer.Ordinal).ToList();
        }
    }

    private static void AddEach(Dictionary<string, List<string>> from, Dictionary<string, List<string>> to)
    {
        foreach (var (name, keys) in from)
        {
            IReadOnlyList<string> together = to.TryGetValue(name, out var before) ? before : new List<string>();
            foreach (string key in keys) together = Adding(key, together);
            to[name] = together.ToList();
        }
    }

    private static void Remember(Dictionary<string, List<string>> lists, string key, string courseCode, int sectionNumber)
    {
        string name = SectionKeyFor(courseCode, sectionNumber);
        lists[name] = Adding(key, lists.TryGetValue(name, out var list) ? list : new List<string>()).ToList();
    }

    /// <summary><paramref name="list"/> with <paramref name="key"/> last, at most <see cref="Kept"/> long, oldest dropped.</summary>
    public static IReadOnlyList<string> Adding(string key, IReadOnlyList<string> list)
    {
        var kept = list.Where(existing => existing != key).ToList();
        kept.Add(key);
        while (kept.Count > Kept) kept.RemoveAt(0);
        return kept;
    }

    /// <summary>
    /// Written whole and atomically, the rename asked again while a scanner or
    /// a sync client holds the file (<see cref="HeldFiles"/>): a replace refused
    /// for a moment would lose an answer (seen once in the full UI run,
    /// 2026-11-11: an alert answered Not Now was raised again on returning).
    /// Never throws.
    /// </summary>
    public void Write(string workingFolder)
    {
        if (_couldNotBeRead) return;
        try
        {
            var sections = new JsonObject();
            foreach (string name in _answered.Keys.Union(_noted.Keys).Union(_seen.Keys).OrderBy(n => n, StringComparer.Ordinal))
                sections[name] = new JsonObject
                {
                    ["answered"] = new JsonArray((_answered.TryGetValue(name, out var a) ? a : new List<string>()).Select(k => (JsonNode)k).ToArray()),
                    ["noted"] = new JsonArray((_noted.TryGetValue(name, out var n) ? n : new List<string>()).Select(k => (JsonNode)k).ToArray()),
                    ["seen"] = new JsonArray((_seen.TryGetValue(name, out var s) ? s : new List<string>()).Select(k => (JsonNode)k).ToArray()),
                };
            var root = new JsonObject { ["sections"] = sections, ["version"] = 1 };
            string path = PathFor(workingFolder);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            AgentGuidance.WriteAtomically(path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception) { }
    }
}

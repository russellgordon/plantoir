using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// One row of the links checklist the build offers
/// (<c>file-formats.json</c> → <c>linksChecklistOffer.rowKeys</c>; #392 / mac #379).
/// </summary>
public sealed record LinksChecklistRow(
    string Place,
    string Group,
    bool Ticked,
    IReadOnlyList<string> DependsOn,
    string? Title = null,
    string? Date = null,
    string? Why = null,
    string? FirstUsedIn = null,
    IReadOnlyList<string>? LinkedFrom = null)
{
    public bool IsClass => Group == LinksChecklist.ClassGroup;

    /// <summary>The place of the class whose date the page takes, or null (#1178).</summary>
    public string? ClaimedBy { get; init; }
}

/// <summary>The offer a build wrote for one section, read as the sheet reads it.</summary>
public sealed record LinksChecklistOffer(string Course, int Section, string? BuildId, IReadOnlyList<LinksChecklistRow> Rows)
{
    /// <summary>The place of the first class of the year, or null when the section has no dated class (#1178).</summary>
    public string? FirstClassPlace { get; init; }

    /// <summary>
    /// <c>courses/&lt;CODE&gt;/.publish_state/section&lt;N&gt;.links-checklist.json</c>.
    /// </summary>
    public static string PathFor(string courseDirectory, int section) =>
        Path.Combine(courseDirectory, ".publish_state", $"section{section}.links-checklist.json");

    /// <summary>
    /// Read an offer. An offer written by a builder older than #385 carries
    /// no <c>dependsOn</c>: read it as <c>[]</c>. Null when there is none or
    /// it cannot be read — the sheet then is simply not offered.
    /// </summary>
    public static LinksChecklistOffer? Read(string path)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(File.ReadAllText(path)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return null; }
        if (root is not JsonObject offer) return null;
        var rows = new List<LinksChecklistRow>();
        foreach (var node in offer["pages"] as JsonArray ?? new JsonArray())
        {
            if (node is not JsonObject row || row["place"]?.ToString() is not { } place) continue;
            rows.Add(new LinksChecklistRow(
                place,
                row["group"]?.ToString() ?? LinksChecklist.NotReachedGroup,
                row["ticked"] is JsonValue t && t.TryGetValue(out bool ticked) && ticked,
                Strings(row["dependsOn"]),
                row["title"]?.ToString(),
                row["date"]?.ToString(),
                row["why"]?.ToString(),
                row["firstUsedIn"]?.ToString(),
                Strings(row["linkedFrom"]))
            {
                ClaimedBy = row["claimedBy"]?.ToString(),
            });
        }
        int section = offer["section"] is JsonValue s && s.TryGetValue(out int n) ? n : 0;
        return new LinksChecklistOffer(offer["course"]?.ToString() ?? "", section, offer["buildId"]?.ToString(), rows)
        {
            FirstClassPlace = (offer["firstClass"] as JsonObject)?["place"]?.ToString(),
        };
    }

    private static IReadOnlyList<string> Strings(JsonNode? node) =>
        node is JsonArray list ? list.Select(x => x?.ToString()).OfType<string>().ToList() : Array.Empty<string>();
}

/// <summary>
/// The links checklist's rules that are logic, not pixels (#392, #399, #405;
/// mac <c>LinksChecklistGate</c>). Pure: the sheet and the contract runner
/// both call these, so the checkbox and its tests cannot disagree.
/// </summary>
public static class LinksChecklist
{
    public const string FromAClassGroup = "fromAClass";
    public const string NotReachedGroup = "notReachedByAClass";
    public const string ClassGroup = "class";
    public static readonly string[] GroupOrder = { FromAClassGroup, NotReachedGroup, ClassGroup };

    /// <summary>
    /// Places are compared in composed Unicode form (#405 trap): Swift's
    /// String equality is canonical-equivalence and C#'s is ordinal, so a
    /// French course whose build read a name decomposed would show a brought
    /// row unticked while it was published.
    /// </summary>
    public static string Key(string place) => place.Normalize(NormalizationForm.FormC);

    /// <summary>
    /// The rows that GO on their own ticks (#385): own tick on AND (no
    /// dependsOn, or one of those rows goes). The LEAST fixed point — start
    /// from nothing and add until nothing more can be added — so two pages
    /// linking only each other behind an unticked hub never publish
    /// themselves. A dependsOn place that is not a row is not a parent.
    /// </summary>
    public static HashSet<string> Going(IReadOnlyList<LinksChecklistRow> rows, IReadOnlyDictionary<string, bool> ticks)
    {
        var places = rows.Select(r => Key(r.Place)).ToHashSet(StringComparer.Ordinal);
        var going = new HashSet<string>(StringComparer.Ordinal);
        bool added = true;
        while (added)
        {
            added = false;
            foreach (var row in rows)
            {
                string place = Key(row.Place);
                if (going.Contains(place) || !Ticked(ticks, place)) continue;
                var parents = row.IsClass ? new List<string>() :
                    row.DependsOn.Select(Key).Where(places.Contains).ToList();
                if (parents.Count == 0 || parents.Any(going.Contains))
                {
                    going.Add(place);
                    added = true;
                }
            }
        }
        return going;
    }

    /// <summary>
    /// Rows a TICKED class brings (#398), each naming the FIRST such class in
    /// the sheet's order. <paramref name="brings"/> is what each class row's
    /// publish would bring — from the publish planner, never from
    /// <c>firstUsedIn</c>. A class row is never brought.
    /// </summary>
    public static Dictionary<string, string> ComingWith(IReadOnlyList<LinksChecklistRow> rows,
        IReadOnlyDictionary<string, bool> ticks, IReadOnlyDictionary<string, IReadOnlyList<string>> brings)
    {
        var classRows = rows.Where(r => r.IsClass).Select(r => Key(r.Place)).ToHashSet(StringComparer.Ordinal);
        var rowPlaces = rows.Select(r => Key(r.Place)).ToHashSet(StringComparer.Ordinal);
        var bringsByKey = brings.ToDictionary(pair => Key(pair.Key), pair => pair.Value, StringComparer.Ordinal);
        var coming = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var cls in rows.Where(r => r.IsClass))
        {
            string k = Key(cls.Place);
            if (!Ticked(ticks, k) || !bringsByKey.TryGetValue(k, out var brought)) continue;
            foreach (string place in brought.Select(Key))
                if (rowPlaces.Contains(place) && !classRows.Contains(place) && !coming.ContainsKey(place))
                    coming[place] = cls.Place;
        }
        return coming;
    }

    /// <summary>Shown locked: has dependsOn among the rows, none of which goes, and comes with no ticked class.</summary>
    public static HashSet<string> Locked(IReadOnlyList<LinksChecklistRow> rows, IReadOnlySet<string> going,
                                         IReadOnlyDictionary<string, string> comingWith)
    {
        var places = rows.Select(r => Key(r.Place)).ToHashSet(StringComparer.Ordinal);
        return rows.Where(r => !r.IsClass)
                   .Select(r => (Key: Key(r.Place), r))
                   .Where(x => x.r.DependsOn.Select(Key).Any(places.Contains) &&
                               // Locked only while nothing it comes under goes: under a
                               // row that goes, an unticked row is simply unticked.
                               !x.r.DependsOn.Select(Key).Any(going.Contains) &&
                               !going.Contains(x.Key) && !comingWith.ContainsKey(x.Key))
                   .Select(x => x.Key)
                   .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Shown ticked: going ∪ coming with a ticked class. The Publish button counts these.</summary>
    public static HashSet<string> ShownTicked(IReadOnlySet<string> going, IReadOnlyDictionary<string, string> comingWith)
    {
        var shown = new HashSet<string>(going, StringComparer.Ordinal);
        shown.UnionWith(comingWith.Keys);
        return shown;
    }

    /// <summary>
    /// THE checkbox: the only function the sheet and the harness change a
    /// tick through. A tick or untick on a row that comes with a ticked class
    /// at that moment is IGNORED (its own tick is kept, never written by the
    /// class); otherwise only that row's own tick changes.
    /// </summary>
    public static void Toggle(IReadOnlyList<LinksChecklistRow> rows, Dictionary<string, bool> ticks,
                              IReadOnlyDictionary<string, IReadOnlyList<string>> brings, string place, bool on)
    {
        string k = Key(place);
        if (ComingWith(rows, ticks, brings).ContainsKey(k)) return;
        ticks[k] = on;
    }

    public static Dictionary<string, bool> StartingTicks(IEnumerable<LinksChecklistRow> rows) =>
        rows.ToDictionary(r => Key(r.Place), r => r.Ticked, StringComparer.Ordinal);

    /// <summary>
    /// The order and depth the sheet lists rows in (#385): groups in order; a
    /// row with dependsOn[0] among the rows is listed after that row (and its
    /// own followers), one deeper, inside the parent's group.
    /// </summary>
    public static List<(string Place, int Depth)> ShownOrder(IReadOnlyList<LinksChecklistRow> rows)
    {
        var byKey = rows.ToDictionary(r => Key(r.Place), r => r, StringComparer.Ordinal);
        string? ParentOf(LinksChecklistRow r) =>
            !r.IsClass && r.DependsOn.Count > 0 && byKey.ContainsKey(Key(r.DependsOn[0])) ? Key(r.DependsOn[0]) : null;
        var children = rows.Where(r => ParentOf(r) is not null)
                           .GroupBy(r => ParentOf(r)!)
                           .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var shown = new List<(string, int)>();
        var placed = new HashSet<string>(StringComparer.Ordinal);
        void Add(LinksChecklistRow r, int depth)
        {
            if (!placed.Add(Key(r.Place))) return;
            shown.Add((r.Place, depth));
            if (children.TryGetValue(Key(r.Place), out var under))
                foreach (var child in under) Add(child, depth + 1);
        }
        foreach (string group in GroupOrder)
            foreach (var r in rows.Where(r => r.Group == group && ParentOf(r) is null)) Add(r, 0);
        foreach (var r in rows) Add(r, 0);   // a cycle with no root: listed at the end rather than lost
        return shown;
    }

    private static bool Ticked(IReadOnlyDictionary<string, bool> ticks, string place) =>
        ticks.TryGetValue(place, out bool on) && on;

    // ---- The answered file (file-formats.json → linksChecklistAnswered) ----

    /// <summary>
    /// offeredWhen.onlyWhenSomethingNew: an offer whose every page the teacher
    /// has already answered is not shown again on its own; a new page brings it back.
    /// </summary>
    public static bool HoldsSomethingNew(LinksChecklistOffer offer, IReadOnlySet<string> answeredOffered) =>
        offer.Rows.Any(row => !answeredOffered.Contains(Key(row.Place)));

    /// <summary>
    /// Plans the release of the published-pages record into a rollover's ONE
    /// step (#949 S7b1; the mac's <c>PublishedPagesRecord.release</c> into its
    /// step, <c>contracts/undo-action-steps.json</c> → <c>rollOverKeepingTheWebsite</c>),
    /// on EVERY rollover of the section, "same" website or "new" (#392; NOT
    /// in ReleaseSite, which runs only for a new website): each fragment is a
    /// plain <c>move</c> into <c>section&lt;N&gt;.published-pages.previous-yyyy-MM-dd_HHmmss/</c>
    /// (never one of the records' <c>moveApart</c> group), the checklist's
    /// answered file a removal, and so the record of classes kept at their
    /// dates (#475, <see cref="LaterClassesKept"/>). Nothing is written here:
    /// the step makes it all or none, and one Undo takes it back with the dates.
    /// </summary>
    /// <returns>Where the fragments go, or null when there are none.</returns>
    internal static string? PlanReleaseOfPublishedPages(UndoActionStep step, string courseDirectory, int section, DateTime now)
    {
        string state = Path.Combine(courseDirectory, ".publish_state");
        string record = Path.Combine(state, $"section{section}.published-pages");
        string? moved = null;
        if (Directory.Exists(record))
        {
            List<string> fragments;
            try { fragments = Directory.GetFiles(record).OrderBy(path => path, StringComparer.Ordinal).ToList(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Named as the step names a file it cannot read, so the
                // rollover says the record's own sentence (#958).
                throw new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.CannotTellNow, record), error.Message);
            }
            if (fragments.Count > 0)
            {
                moved = Path.Combine(state, $"section{section}.published-pages.previous-" +
                    now.ToString("yyyy-MM-dd_HHmmss", System.Globalization.CultureInfo.InvariantCulture));
                foreach (string fragment in fragments)
                    step.MoveAFile(fragment, Path.Combine(moved, Path.GetFileName(fragment)), todaysUndoKeepsIt: true);
            }
        }
        string answered = AnsweredPathFor(courseDirectory, section);
        if (step.Exists(answered)) step.Remove(answered);
        // Today's in-memory undo is told of each as well, as the mac's re-date
        // change holds them (#949 S7b1 review, M1: copy the mac).
        // The classes kept at their dates (#475, laterClassesKept) are last
        // term's answer too, released with it, in the same step.
        string kept = LaterClassesKept.PathFor(courseDirectory, section);
        if (step.Exists(kept)) step.Remove(kept);
        return moved;
    }

    /// <summary>
    /// Whether <paramref name="error"/> is a step refused because the
    /// section's published-pages record could not be changed: a file of it,
    /// its folder, or the folder it is set aside in (#958; the mac's
    /// <c>PublishedPagesRecord.couldNotBeUpdated</c>). On this platform that
    /// is also a file another program lets nobody read: the rollover stops
    /// for it too, since it cannot be moved either, and the copy of the
    /// course made first, which reads it, is stopped there as well.
    /// </summary>
    internal static bool TheRecordCouldNotBeUpdated(Exception error, int section)
    {
        string? refusedAt = error switch
        {
            UndoStepRefusedException refused => refused.Refusal.Path,
            Plantoir.Core.Models.FileHeldOpenException held => held.FilePath,
            // The assistant's and the menu's copy is a small backup, which says any failure as its own problem.
            Plantoir.Core.SharedMedia.SharedMediaProblem { InnerException: Plantoir.Core.Models.FileHeldOpenException held } => held.FilePath,
            _ => null,
        };
        if (refusedAt is null) return false;
        foreach (string part in refusedAt.Split('/', '\\'))
        {
            if (part.StartsWith($"section{section}.published-pages", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>Whether the section has a record of published pages for a rollover to set aside. One that cannot be listed counts: the rollover stops at it.</summary>
    internal static bool HasARecordOfPublishedPages(string courseDirectory, int section)
    {
        string folder = Path.Combine(courseDirectory, ".publish_state", $"section{section}.published-pages");
        if (!Directory.Exists(folder)) return false;
        try { return Directory.EnumerateFiles(folder, "*.json").Any(file => !Path.GetFileName(file).StartsWith('.')); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>
    /// Every place the section's published-pages record holds — the union of
    /// every fragment's <c>places</c> (<c>file-formats.json</c> →
    /// <c>publishedPagesRecord</c>), in composed form. A page listed here has
    /// been on a site students could reach, and KEEPS its date when a class
    /// brings it again (<c>datingPagesAClassBrings.publishedBeforeIsRecorded</c>,
    /// Russell's decision 4 on #379). The build's own reader is
    /// <c>build_site.py</c>'s; this is the assistant's publish's.
    /// </summary>
    public static HashSet<string> PublishedPlaces(string courseDirectory, int section)
    {
        var places = new HashSet<string>(StringComparer.Ordinal);
        string folder = Path.Combine(courseDirectory, ".publish_state", $"section{section}.published-pages");
        if (!Directory.Exists(folder)) return places;
        foreach (string fragment in Directory.GetFiles(folder, "*.json"))
        {
            try
            {
                if (JsonNode.Parse(File.ReadAllText(fragment))?["places"] is JsonArray list)
                    foreach (var place in list)
                        if (place is not null) places.Add(Key(place.ToString()));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        }
        return places;
    }

    public static string AnsweredPathFor(string courseDirectory, int section) =>
        Path.Combine(courseDirectory, ".publish_state", $"section{section}.links-checklist-answered.json");

    /// <summary>
    /// The answered record on a step of its own (#899 W7b2-8; the mac's
    /// <c>LinksChecklistAnswered.write</c> with no step given, key
    /// <c>answerTheLinksChecklist</c>, made by <c>sheet</c>), on this
    /// process's list: the working folder is the one holding the course's
    /// <c>courses</c> folder, as the mac's <c>JournaledStep(courseCode:courseDirectory:)</c>
    /// finds it. Written by the app only, after Publish or the band's Dismiss
    /// (<see cref="PlanAnswered"/>).
    /// </summary>
    /// <returns>False when the record could not be written: the checklist is offered again, nothing else.</returns>
    public static bool WriteAnswered(string courseDirectory, int section, IEnumerable<string> offered,
                                     IEnumerable<string> leftUnticked, DateTime answeredAtUtc)
    {
        string full = Path.GetFullPath(courseDirectory);
        string? courses = Path.GetDirectoryName(full);
        string? workspacePath = courses is not null && string.Equals(Path.GetFileName(courses), "courses", StringComparison.OrdinalIgnoreCase)
            ? Path.GetDirectoryName(courses) : null;
        return WriteAnswered(workspacePath, Path.GetFileName(full), courseDirectory, section, offered, leftUnticked, answeredAtUtc,
                             new UndoStepMaker("sheet", AnsweredActionKey), undo: null, door: null);
    }

    /// <summary>The same, with the step's working folder, maker, and a test's own list and door (this process's when null).</summary>
    internal static bool WriteAnswered(string? workspacePath, string courseCode, string courseDirectory, int section,
                                       IEnumerable<string> offered, IEnumerable<string> leftUnticked, DateTime answeredAtUtc,
                                       UndoStepMaker by, UndoForThisProcess? undo, UndoDoor? door)
        => RecordTheAnswer(new UndoActionStep(by, workspacePath, courseCode, section, undo: undo, door: door),
                           courseDirectory, section, offered, leftUnticked, answeredAtUtc);

    /// <summary>The links checklist's answer, as a step's key (<c>undo-action-steps.json</c> → <c>answerTheLinksChecklist</c>).</summary>
    internal const string AnsweredActionKey = "answerTheLinksChecklist";

    /// <summary>The band's Dismiss, as a step's key (#991, ruling 152): Edit reads "Undo Dismiss", and a real Publish keeps its own name.</summary>
    internal const string DismissedActionKey = "dismissHiddenPagesLine";

    /// <summary>
    /// Plans the answered record into <paramref name="step"/> and makes it:
    /// ONE step of that one file (the band's Dismiss, and the record on a step of its
    /// own). The step must be new.
    /// </summary>
    /// <returns>
    /// False when the record could not be written, for any reason, the door's
    /// refusal or anything else: it costs only the record (the checklist is
    /// offered again), never the answer, as the mac's <c>try?</c>. A step
    /// left part way has written the record, and says true.
    /// </returns>
    internal static bool RecordTheAnswer(UndoActionStep step, string courseDirectory, int section, IEnumerable<string> offered,
                                         IEnumerable<string> leftUnticked, DateTime answeredAtUtc)
    {
        try
        {
            PlanAnswered(step, courseDirectory, section, offered, leftUnticked, answeredAtUtc);
            step.Make();
            return true;
        }
        catch (UndoStepLeftPartWayException) { return true; }
        catch { return false; }
    }

    /// <summary>
    /// Plans the answered record in <paramref name="step"/>, without making
    /// it: Dismiss's one file, and a file of the press's own step after its
    /// pages (#899 W7b2-8). <c>leftUnticked</c> holds rows whose OWN tick was
    /// off (#399) — a locked row with its own tick on is not remembered as
    /// unticked. Its folder is made by the swap. Never told to today's undo
    /// (it never was); the bytes are Windows' own, as before
    /// (System.Text.Json, indented).
    /// </summary>
    internal static void PlanAnswered(UndoActionStep step, string courseDirectory, int section, IEnumerable<string> offered,
                                      IEnumerable<string> leftUnticked, DateTime answeredAtUtc)
    {
        var json = new JsonObject
        {
            ["version"] = 1,
            ["answeredAt"] = answeredAtUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture),
            ["offered"] = new JsonArray(offered.Select(p => (JsonNode)JsonValue.Create(p)!).ToArray()),
            ["leftUnticked"] = new JsonArray(leftUnticked.Select(p => (JsonNode)JsonValue.Create(p)!).ToArray()),
        };
        step.Write(AnsweredPathFor(courseDirectory, section), json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                   todaysUndoKeepsIt: false);
    }

    /// <summary>
    /// (offered, leftUnticked) as places in composed form; empty when there is
    /// no answer yet, or it cannot be read at this moment: it does not wait,
    /// since what is shown is asked for on the interface thread (#1037).
    /// </summary>
    public static (HashSet<string> Offered, HashSet<string> LeftUnticked) ReadAnswered(string courseDirectory, int section) =>
        ReadAnswered(courseDirectory, section, waits: false, out _);

    /// <summary>
    /// The same, saying whether an answer is there and could not be read just
    /// now (#1037): it reads as none, so a caller that writes the answer back
    /// writes nothing then. <paramref name="waits"/> asks again for
    /// <see cref="Models.HeldFiles"/>'s bound, about 0.75 s: for a worker, and
    /// for Dismiss (<see cref="AssistWorkspace.DismissTheHiddenPagesLine"/>).
    /// </summary>
    internal static (HashSet<string> Offered, HashSet<string> LeftUnticked) ReadAnswered(string courseDirectory, int section,
                                                                                         bool waits, out bool couldNotBeRead)
    {
        var offered = new HashSet<string>(StringComparer.Ordinal);
        var left = new HashSet<string>(StringComparer.Ordinal);
        Models.HeldFiles.FileBytes read = Models.HeldFiles.ReadBytes(AnsweredPathFor(courseDirectory, section), waits ? null : _ => { });
        couldNotBeRead = read.Outcome == Models.HeldFiles.ReadOutcome.CouldNotReadNow;
        if (read.Data is not { } data) return (offered, left);
        try
        {
            if (JsonNode.Parse(Models.HeldFiles.TextOf(data)) is JsonObject root)
            {
                foreach (var p in root["offered"] as JsonArray ?? new JsonArray()) if (p is not null) offered.Add(Key(p.ToString()));
                foreach (var p in root["leftUnticked"] as JsonArray ?? new JsonArray()) if (p is not null) left.Add(Key(p.ToString()));
            }
        }
        catch (JsonException) { }
        return (offered, left);
    }
}

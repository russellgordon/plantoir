using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// What this session changed, so a teacher who published the wrong class can
/// say "undo that" and get exactly that back.
///
/// A whole-course backup is taken before every write and is the durable safety
/// net, but it is a sledgehammer: restoring it puts the entire course back,
/// losing anything else done since. The common mistake is small and recent —
/// the wrong class, in a rush, thirty seconds ago — and it deserves a small
/// and recent fix.
///
/// Deliberately **in memory and session-scoped**. It lives as long as the
/// server process, which lives as long as the teacher's conversation, and goes
/// when that does. Nothing accumulates on disk, nothing has to be pruned, and
/// there is no second store of course content to fall out of step with the
/// files. For anything older than the conversation, the backups are the
/// answer, and they are what the undo tool points at once its own history runs
/// out.
///
/// Every entry stores what each file held BEFORE and what this session wrote
/// AFTER. The "after" is the important half: on undo, a file whose contents no
/// longer match what we wrote has been changed by someone else — Obsidian, the
/// teacher, another session — and putting our old copy back would destroy
/// their work. Those are reported and skipped rather than overwritten.
/// </summary>
public sealed class UndoHistory
{
    /// <summary>One operation, and the files it touched.</summary>
    public sealed record Entry(string Description, DateTime When, IReadOnlyDictionary<string, FileState> Files)
    {
        /// <summary>The course and section the entry's own words leave out ("ICS3U Section 1"); null when nobody named them.</summary>
        internal string? Where { get; init; }

        /// <summary>The course and section of an entry a front page that follows late can join (#1175), where <see cref="Where"/> does not say them ("ICS3U Section 1"); null for any other entry.</summary>
        internal string? About { get; init; }

        /// <summary>The front page this change was refused, as it was then (#1175); null when it followed, or the change moves none.</summary>
        internal FrontPageLeftByAChange? FrontPageLeft { get; init; }

        /// <summary><see cref="Description"/> in the course's own noun (#1031); null where the two are the same words.</summary>
        internal string? ForTheTeacher { get; init; }

        /// <summary>
        /// The entry for a place that has not named the section, such as the
        /// list of recent changes (the mac's <c>AssistChange.description</c>);
        /// "undo that" says <see cref="Description"/> alone, as the mac's does.
        /// </summary>
        public string DescriptionInAList => Where is null ? Description : $"{Description} in {Where}";
    }

    /// <summary>What a file held before and after. Null means it did not exist.</summary>
    /// <param name="BeforeBytes">The file's bytes before, when the writer had them (#899 W7a, review 1 MEDIUM 3): written back as they were, so a page in another encoding (UTF-16) or with a byte-order mark comes back byte for byte.</param>
    /// <param name="Apart">Set on a rollover's website record (#959), which never holds its change on the list.</param>
    public readonly record struct FileState(string? Before, string? After, byte[]? BeforeBytes = null,
                                            StandsApart Apart = StandsApart.No);

    /// <summary>
    /// How a rollover's website record stands apart from the rest of its
    /// change, as the Undo list's <c>moveApart</c> and <c>setAside</c> do
    /// (#959, Round 42 number 13; the mac's <c>AssistStandsApart</c>): changed
    /// since, it is left where it is and the change still comes off the list.
    /// The rows are <c>contracts/assist-cases.json</c> →
    /// <c>undoFiles.websiteGivenUp</c>.
    /// </summary>
    public enum StandsApart
    {
        /// <summary>Not a website record: an edited one holds its change on the list.</summary>
        No,

        /// <summary>
        /// The record of the website the section deploys to. When one is
        /// changed since, every one of the change is left: the website is
        /// given up.
        /// </summary>
        Website,

        /// <summary>An old record no deploy reads: judged on its own.</summary>
        NoDeployReads,
    }

    /// <summary>
    /// Held for each look at, or change of, <see cref="_entries"/>, never while
    /// a file is read or written (#1096): a question reads the list while a
    /// change is under way. What is still being recorded (<see cref="_open"/>
    /// and its words) is one change's alone; plantoir-mcp carries out one
    /// change at a time.
    /// </summary>
    private readonly object _listGate = new();
    private readonly List<Entry> _entries = new();
    private Dictionary<string, FileState>? _open;
    private string _description = "";
    private string? _where;
    private string? _about;
    private string? _forTheTeacher;
    private FrontPageLeftByAChange? _frontPageLeft;

    /// <summary>How many operations back a teacher can go before the backups take over.</summary>
    private const int MostRemembered = 20;

    /// <summary>The list as it stands now, oldest first: a copy, which a change made meanwhile does not alter.</summary>
    public IReadOnlyList<Entry> Entries
    {
        get { lock (_listGate) return _entries.ToArray(); }
    }

    /// <summary>
    /// Start recording an operation. Nested calls are ignored — the outermost
    /// wins — and the return says which this call was.
    /// </summary>
    /// <returns>
    /// True when this call actually opened the entry, false when one was
    /// already open. <see cref="Recording"/> uses it so that an inner scope
    /// cannot end or abandon an outer operation's entry.
    /// </returns>
    public bool Begin(string description)
    {
        if (_open is not null) return false;
        _open = new Dictionary<string, FileState>(StringComparer.OrdinalIgnoreCase);
        _description = description;
        _where = null;
        _about = null;
        _forTheTeacher = null;
        _frontPageLeft = null;
        return true;
    }

    /// <summary>
    /// Begin an operation whose entry cannot be left open, whatever happens.
    ///
    /// <para><b>Why a scope rather than a Begin/End pair.</b> Three tools
    /// called <see cref="Begin"/> and never <see cref="End"/>, and five more
    /// closed theirs only on the path where nothing threw — and the failure is
    /// silent in both directions. Nothing is recorded, so "undo that" tells a
    /// teacher nothing has been changed; and the entry stays OPEN, so the NEXT
    /// operation's files are swallowed into it and committed under the earlier
    /// description. A teacher who made room, published a class and asked to
    /// undo was told they had made room, and had the publish taken back with
    /// it.</para>
    ///
    /// <para>So the pairing is no longer something to remember:
    /// <c>using var recording = UndoHistory.Record(_undo, "…");</c> at the top,
    /// <c>recording.Done();</c> where the operation has finished. Anything that
    /// leaves without reaching <c>Done</c> — a throw, or a return added years
    /// later by somebody who never read this — abandons instead, which is the
    /// safe default rather than the lossy one. See
    /// <c>documentation/10-local-ai-assistant.md</c> for WHY abandoning is
    /// right when an operation threw partway, and what was rejected.</para>
    /// </summary>
    /// <param name="history">May be null: an MCP server with no history simply records nothing.</param>
    public static Recording Record(UndoHistory? history, string description) => new(history, description);

    /// <summary>One operation's recording, ended or abandoned by leaving its scope.</summary>
    public sealed class Recording : IDisposable
    {
        private readonly UndoHistory? _history;
        private readonly bool _owns;
        private bool _settled;

        internal Recording(UndoHistory? history, string description)
        {
            _history = history;
            _owns = history is not null && history.Begin(description);
        }

        /// <summary>
        /// Name the operation once what it did is known (a re-date counts the
        /// classes it wrote). A nested scope names nothing: the outermost
        /// call's name stands.
        /// </summary>
        /// <param name="forTheTeacher">The same in the course's own noun (#1031), or null when it is the same words.</param>
        internal void Describe(string description, string? forTheTeacher = null)
        {
            if (_settled || !_owns) return;
            _history!._description = description;
            _history!._forTheTeacher = forTheTeacher;
        }

        /// <summary>Say which course and section the entry is about, for the list of recent changes only.</summary>
        internal void NameTheSection(string courseCode, int section)
        {
            if (_settled || !_owns) return;
            _history!._where = $"{courseCode} Section {section}";
        }

        /// <summary>The course and section of an entry whose own words name them, so that a front page that follows late can join it (#1175).</summary>
        internal void IsAbout(string courseCode, int section)
        {
            if (_settled || !_owns) return;
            _history!._about = $"{courseCode} Section {section}";
        }

        /// <summary>The operation finished. Commit what it touched.</summary>
        public void Done()
        {
            if (_settled || !_owns) return;
            _settled = true;
            _history!.End();
        }

        /// <summary>
        /// Finish as TWO entries, as the mac's rollover onto a new website
        /// from the window records them (#949 S7b2 fix): the files in <paramref name="laterPaths"/>
        /// become a later entry named <paramref name="laterDescription"/>, the
        /// rest stay in this one. An empty half is not remembered.
        /// </summary>
        public void DoneInTwo(string laterDescription, IReadOnlyCollection<string> laterPaths)
        {
            if (_settled || !_owns) return;
            _settled = true;
            _history!.EndInTwo(laterDescription, laterPaths);
        }

        /// <summary>
        /// Left without finishing, so nothing is remembered. A nested scope
        /// does nothing at all here: the outermost call owns the entry.
        /// </summary>
        public void Dispose()
        {
            if (_settled || !_owns) return;
            _settled = true;
            _history!.Abandon();
        }
    }

    /// <summary>
    /// Note a file about to be written. Called before the write, so the
    /// "before" is genuinely what was there.
    /// </summary>
    /// <param name="apart">A rollover's website record (#959), which never holds its change on the list.</param>
    public void Touch(string path, string? before, byte[]? beforeBytes = null, StandsApart apart = StandsApart.No)
    {
        if (_open is null) return;
        // Only the FIRST before matters: if one operation writes a file twice,
        // undoing it should reach back past both writes.
        if (!_open.ContainsKey(path)) _open[path] = new FileState(before, null, beforeBytes, apart);
    }

    /// <summary>Note what was actually written, so a later change by someone else is detectable.</summary>
    public void Wrote(string path, string? after)
    {
        if (_open is null || !_open.TryGetValue(path, out var state)) return;
        _open[path] = state with { After = after };
    }

    /// <summary>The change being recorded was refused the front page (#1175): undone, that is forgotten.</summary>
    internal void LeavesTheFrontPageBehind(FrontPageLeftByAChange left)
    {
        if (_open is not null) _frontPageLeft = left;
    }

    /// <summary>Finish recording. An operation that changed nothing is not remembered.</summary>
    public void End()
    {
        if (_open is null) return;
        var touched = _open.Where(f => f.Value.Before != f.Value.After)
            .ToDictionary(f => f.Key, f => f.Value, StringComparer.OrdinalIgnoreCase);
        if (touched.Count > 0)
        {
            var entry = new Entry(_description, DateTime.Now, touched)
            {
                Where = _where, About = _about, ForTheTeacher = _forTheTeacher, FrontPageLeft = _frontPageLeft,
            };
            lock (_listGate)
            {
                _entries.Add(entry);
                while (_entries.Count > MostRemembered) _entries.RemoveAt(0);
            }
        }
        _open = null;
    }

    /// <summary>
    /// Finish recording as two entries: the files in <paramref name="laterPaths"/>
    /// in a later one named <paramref name="laterDescription"/>, the rest in
    /// the first. A half that changed nothing is not remembered.
    /// </summary>
    internal void EndInTwo(string laterDescription, IReadOnlyCollection<string> laterPaths)
    {
        if (_open is null) return;
        var later = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in laterPaths) later.Add(path);
        var first = new Dictionary<string, FileState>(StringComparer.OrdinalIgnoreCase);
        var second = new Dictionary<string, FileState>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, state) in _open)
        {
            if (state.Before == state.After) continue;
            if (later.Contains(path)) second[path] = state;
            else first[path] = state;
        }
        lock (_listGate)
        {
            if (first.Count > 0)
            {
                _entries.Add(new Entry(_description, DateTime.Now, first)
                {
                    Where = _where, About = _about, ForTheTeacher = _forTheTeacher, FrontPageLeft = _frontPageLeft,
                });
            }
            if (second.Count > 0) _entries.Add(new Entry(laterDescription, DateTime.Now, second) { About = _about ?? _where });
            while (_entries.Count > MostRemembered) _entries.RemoveAt(0);
        }
        _open = null;
    }

    /// <summary>
    /// The front page followed the newest change a moment late (#1175, the
    /// mac's <c>addToTheNewestChange</c>): it joins that change, so "undo that"
    /// takes the front page back with the pages. Nothing when the newest
    /// change is another section's.
    /// </summary>
    /// <param name="about">The course and section: "ICS3U Section 1".</param>
    internal void AddToTheNewestChange(string path, string before, string after, string about)
    {
        lock (_listGate)
        {
            if (_entries.Count == 0 || _entries[^1] is not { } newest || (newest.About ?? newest.Where) != about) return;
            var files = new Dictionary<string, FileState>(newest.Files, StringComparer.OrdinalIgnoreCase);
            // The earliest before and the latest after, as one operation that writes a file twice.
            files[path] = files.TryGetValue(path, out var state) ? state with { After = after } : new FileState(before, after);
            _entries[^1] = newest with { Files = files };
            _open?.Remove(path);   // that change's, not the one being recorded meanwhile
        }
    }

    /// <summary>
    /// Remember an entry exactly as given, for the contract's undo rows
    /// (<c>undoFiles</c>): <see cref="End"/> drops a file whose BEFORE equals
    /// its AFTER, and one row is exactly that file.
    /// </summary>
    internal void Remember(Entry entry)
    {
        lock (_listGate) _entries.Add(entry);
    }

    /// <summary>Abandon recording, for an operation that threw partway.</summary>
    public void Abandon() => _open = null;

    /// <summary>
    /// Put the most recent operation back. Each file gets ONE verdict
    /// (<see cref="UndoVerdict.Of"/>, #564 / mac #555): already back (nothing
    /// written, not counted, does not hold the entry), put back, or left alone
    /// because somebody else has changed it since — our copy of it is stale
    /// and writing it would destroy whatever they did. The entry comes off the
    /// list once nothing is left alone; a rollover's website record changed
    /// since is left apart and never holds it (#959, Round 42 number 13).
    /// </summary>
    public UndoResult Undo()
    {
        if (Entries is not { Count: > 0 } entries)
            return new UndoResult(false, "This conversation hasn’t changed anything yet.",
                Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());

        var entry = entries[^1];
        var restored = new List<string>();
        var alreadyBack = new List<string>();
        var skipped = new List<string>();
        var leftApart = new List<string>();
        bool givesUpOnTheWebsite = AWebsiteRecordIsChangedSince(entry.Files);
        bool theNewWebsiteIsOnline = false;

        foreach (var (path, state) in entry.Files)
        {
            if (givesUpOnTheWebsite && state.Apart == StandsApart.Website)
            {
                leftApart.Add(path);
                if (NamesANewWebsite(path, state)) theNewWebsiteIsOnline = true;
                continue;
            }
            switch (UndoVerdict.Of(path, state))
            {
                case UndoVerdict.Kind.AlreadyBack:
                    alreadyBack.Add(path);
                    continue;
                case UndoVerdict.Kind.LeftAlone when state.Apart != StandsApart.No:
                    leftApart.Add(path);
                    continue;
                case UndoVerdict.Kind.LeftAlone:
                    skipped.Add(path);
                    continue;
            }
            try
            {
                // Asked again for a moment (#1096): a question may be reading the page.
                Models.HeldFiles.WhileHeld(() =>
                {
                    if (state.Before is null) File.Delete(path);
                    else if (state.BeforeBytes is { } bytes) File.WriteAllBytes(path, bytes);
                    else File.WriteAllText(path, state.Before);
                }, path);
                restored.Add(path);
            }
            // A write that fails is left alone, as the mac's is: the file
            // still holds what the change left, so the entry must stay.
            catch { skipped.Add(path); }
        }

        // Only forget the operation once nothing is left holding it. A
        // half-undone change stays on the list so the teacher can try again
        // after sorting out whatever is holding the other files — and the
        // files an earlier press put back no longer count against it (#564).
        bool cameOff = skipped.Count == 0;
        if (cameOff)
        {
            lock (_listGate) _entries.Remove(entry);
        }

        // Succeeded is the mac's `!restored.isEmpty || entryCameOff`: something
        // was written back, or the change is off the list (every file back).
        return new UndoResult(restored.Count > 0 || cameOff, entry.Description, restored, skipped, alreadyBack)
        {
            LeftApart = leftApart,
            TheNewWebsiteIsOnline = theNewWebsiteIsOnline,
            DescriptionForTheTeacher = entry.ForTheTeacher ?? entry.Description,
            FrontPageLeft = cameOff ? entry.FrontPageLeft : null,
        };
    }

    /// <summary>Whether any website record of a change is changed since: the one test that leaves them all where they are.</summary>
    private static bool AWebsiteRecordIsChangedSince(IReadOnlyDictionary<string, FileState> files)
    {
        foreach (var (path, state) in files)
        {
            if (state.Apart == StandsApart.Website && UndoVerdict.Of(path, state) == UndoVerdict.Kind.LeftAlone) return true;
        }
        return false;
    }

    /// <summary>Whether the record now in the file's place names a website other than the one it named before the change.</summary>
    private static bool NamesANewWebsite(string path, FileState state)
    {
        if (state.Before is not { } before) return false;
        if (UndoNewWebsiteAfterRollOver.DestinationOfRecordAt(path) is not { } destination) return false;
        byte[] beforeBytes = state.BeforeBytes ?? System.Text.Encoding.UTF8.GetBytes(before);
        if (UndoNewWebsiteAfterRollOver.SiteInRecord(beforeBytes, destination) is not { } lastYears) return false;
        return UndoNewWebsiteAfterRollOver.SiteInRecordAt(path, destination) is { } now && now != lastYears;
    }
}

/// <summary>
/// What an undo does with one saved file (#564, the mac's
/// <c>AssistUndoVerdict</c>, #555; the rows are <c>contracts/assist-cases.json</c>
/// → <c>undoFiles.files</c>). ONE rule, asked by <see cref="UndoHistory.Undo"/>.
/// </summary>
public static class UndoVerdict
{
    public enum Kind
    {
        /// <summary>The disk holds what the change left: write BEFORE back (or remove the file when BEFORE is null).</summary>
        PutBack,

        /// <summary>
        /// The disk already holds BEFORE — an earlier press, or the teacher,
        /// put it back. Nothing is written, it is not counted as put back, and
        /// it does not hold the change on the list. Until #564 it read as
        /// "edited since", so a change taken back in part never came off.
        /// </summary>
        AlreadyBack,

        /// <summary>Anything else: the teacher has changed it since, and newer work is never thrown away.</summary>
        LeftAlone,
    }

    /// <summary>
    /// Which of the three this file is, read off the disk now. BEFORE is
    /// compared first, so a row the change left as it found it (all absent,
    /// or BEFORE equal to AFTER) is already back rather than a removal that
    /// fails and holds the change for ever.
    /// </summary>
    public static Kind Of(string path, UndoHistory.FileState state) =>
        Holds(path, state.Before) ? Kind.AlreadyBack
        : Holds(path, state.After) ? Kind.PutBack
        : Kind.LeftAlone;

    /// <summary>
    /// Whether the disk holds this copy. Null means NOTHING is at the path —
    /// not "could not be read as text": a folder, or a file that is not UTF-8,
    /// matches neither copy (the contract's <c>currentKind</c> rows). Text
    /// means a readable UTF-8 file with exactly this text, ONE leading byte-
    /// order mark dropped first, because the saved copies came from
    /// <c>File.ReadAllText</c>, which drops it (the mac's
    /// <c>String(contentsOf:encoding:)</c> drops it too).
    /// </summary>
    internal static bool Holds(string path, string? expected)
    {
        bool isFile = File.Exists(path);
        if (expected is null) return !isFile && !Directory.Exists(path);
        if (!isFile) return false;
        return ReadStrictly(path) is { } now && now == expected;
    }

    private static readonly System.Text.UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>The file's text, or null when it cannot be read or is not UTF-8.</summary>
    internal static string? ReadStrictly(string path)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            int start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            return Strict.GetString(bytes, start, bytes.Length - start);
        }
        catch { return null; }
    }
}

/// <summary>
/// Which sentence answers an undo (#564): the names are
/// <c>assist-wording.json</c> keys, except <see cref="GaveUpOnTheWebsite"/>,
/// whose words are <c>UndoNewWebsiteAfterRollOver.StillOnline</c> (#959).
/// </summary>
public enum UndoAnswer { NothingToUndo, Undid, UndidPartly, CouldNotUndo, GaveUpOnTheWebsite }

/// <summary>A front page a change was refused (#1175).</summary>
/// <param name="WouldShow">The class it would have shown.</param>
internal sealed record FrontPageLeftByAChange(string CourseCode, int Section, string WouldShow);

/// <summary>How an undo went: what was written back, what was left alone, and what was already back.</summary>
public sealed record UndoResult(
    bool Succeeded, string Description, IReadOnlyList<string> Restored, IReadOnlyList<string> Skipped,
    IReadOnlyList<string> AlreadyBack)
{
    /// <summary>A rollover's website records left as they are because they have changed since; they do not hold the change on the list (#959).</summary>
    public IReadOnlyList<string> LeftApart { get; init; } = Array.Empty<string>();

    /// <summary>Whether a new website, named by a record now where last year's was, is what was given up on.</summary>
    public bool TheNewWebsiteIsOnline { get; init; }

    /// <summary>The front page the change was refused, once the change is wholly undone (#1175); null otherwise.</summary>
    internal FrontPageLeftByAChange? FrontPageLeft { get; init; }

    /// <summary><see cref="Description"/> as the teacher reads it, in the course's own noun (#1031).</summary>
    public string DescriptionForTheTeacher { get; init; } = Description;

    /// <summary>
    /// Every file back → undid (even when this press wrote nothing, its files
    /// all already back); written and left → undidPartly; nothing written and
    /// something left → couldNotUndo; no files at all → nothingToUndo. A new
    /// website given up on → gaveUpOnTheWebsite, only when one really is
    /// online: a record rewritten since that names none is something left (#959).
    /// </summary>
    public UndoAnswer Answer =>
        Restored.Count == 0 && Skipped.Count == 0 && AlreadyBack.Count == 0 && LeftApart.Count == 0 ? UndoAnswer.NothingToUndo
        : Skipped.Count == 0 && TheNewWebsiteIsOnline ? UndoAnswer.GaveUpOnTheWebsite
        : Skipped.Count == 0 && LeftApart.Count == 0 ? UndoAnswer.Undid
        : Restored.Count == 0 ? UndoAnswer.CouldNotUndo
        : UndoAnswer.UndidPartly;
}

using System.Text;
using System.Text.Json;

namespace Plantoir.Core.Undo;

/// <summary>The events of <c>undoJournal.events</c>.</summary>
internal enum UndoEvent
{
    Begin, Applied, RolledBack, Interrupted, Undoing, Undone, Redoing, Redone,
    Failed, Dropped, Pruned, Cleared, Note,

    /// <summary>
    /// Some of a step's files were replaced by a restore while it was in
    /// flight (#899, <c>events.filesReplacedByARestore</c>): no move, its
    /// <c>paths</c> join the step's files set aside.
    /// </summary>
    FilesReplacedByARestore,

    /// <summary>
    /// A deploy set for later has run (#1071 D1b, the mac's D2;
    /// <c>events.scheduleRan</c>): its <c>job</c> takes a done Schedule Deploy
    /// step that set that job off the list, nothing shown.
    /// </summary>
    ScheduleRan,
}

/// <summary>What a <c>failed</c>, <c>rolledBack</c> or <c>interrupted</c> line ended.</summary>
internal enum UndoPhase { Begin, Undoing, Redoing }

/// <summary>
/// The process a <c>begin</c>, <c>undoing</c> or <c>redoing</c> names, as
/// written. <c>Host</c> is for a person and never compared; <c>Started</c> is
/// the writing platform's own spelling, compared only by that platform.
/// </summary>
internal sealed record UndoProcess(string? Host, long Pid, string? Name, string? Started);

/// <summary>A step's <c>workingFolder</c>: its identifier and the canonical path it had.</summary>
internal sealed record UndoWorkingFolder(string? Id, string? PathAtTheTime);

/// <summary>
/// <c>madeBy</c>, split at its ENDS (<c>stepKeys.madeBy</c>): who is the word
/// before the FIRST colon, the id what follows the LAST, and the client name
/// whatever is between (it may hold colons). An open string: nothing here
/// rejects a value it does not know.
/// </summary>
internal readonly record struct UndoMadeBy(string Who, string? Client, string? Id)
{
    internal static UndoMadeBy Split(string madeBy)
    {
        int first = madeBy.IndexOf(':', StringComparison.Ordinal);
        if (first < 0) return new UndoMadeBy(madeBy, null, null);
        int last = madeBy.LastIndexOf(':');
        string? client = last > first ? madeBy[(first + 1)..last] : null;
        return new UndoMadeBy(madeBy[..first], client, madeBy[(last + 1)..]);
    }
}

/// <summary>
/// One op of a step, as far as this version can read it
/// (<c>undoJournal.opKinds</c>). <see cref="Readable"/> false means the op is
/// KEPT and never acted on: an unknown kind (every reserved kind included), a
/// field of the wrong type, a path that breaks the rules, a
/// <c>recompute</c> whose maintainer is not one this version knows.
/// </summary>
internal sealed record UndoOp
{
    internal required string? Kind { get; init; }
    internal required bool Readable { get; init; }
    internal string? Path { get; init; }

    // editLine
    internal string? Key { get; init; }
    internal string? Before { get; init; }
    internal string? After { get; init; }
    internal string? AfterKey { get; init; }
    internal bool CreatedTheBlock { get; init; }

    // writeFile
    internal string? BeforeSha { get; init; }
    internal string? AfterSha { get; init; }

    // recompute
    internal string? Maintainer { get; init; }
    internal long? Section { get; init; }

    // replaceText (with Before and After): the text either side of the hunk
    internal string? ContextBefore { get; init; }
    internal string? ContextAfter { get; init; }

    // editJSON: the members walked from the top-level object down
    internal IReadOnlyList<string>? KeyPath { get; init; }

    /// <summary><c>editJSON</c> and <c>external</c>: the value before and after, any JSON (null: no such member, or not set; <see cref="UndoJson.Null"/>: JSON's null).</summary>
    internal UndoJson? ValueBefore { get; init; }
    internal UndoJson? ValueAfter { get; init; }

    // move: where the item was and where it went; a file's SHA-256 (never a blob)
    internal string? From { get; init; }
    internal string? To { get; init; }
    internal string? Sha { get; init; }

    /// <summary>A folder's <c>move</c>, <c>createTree</c> and <c>removeTree</c>: the SHA-256 of the folder's listing (<see cref="UndoTreeListing"/>).</summary>
    internal string? ListingSha { get; init; }

    /// <summary><c>trash</c>: where the Recycle Bin call put the file, a full path with its drive (#899 W9a).</summary>
    internal string? ResultingPath { get; init; }

    /// <summary><c>trash</c>: which file it moved (size, NTFS file ID, last-write ticks).</summary>
    internal UndoTrashIdentity? Identity { get; init; }

    /// <summary>
    /// <c>removeTree</c> and <c>createTree</c>: the zip Plantoir made inside the
    /// working folder that holds the folder's files, in place of the list's
    /// blobs (#949 S1, the mac's u7-2; <c>opKinds.removeTree</c>'s heldBy).
    /// </summary>
    internal UndoHeldBy? HeldBy { get; init; }

    /// <summary><c>replaceContents</c>: the contents as they were, held by the restore's safety archive.</summary>
    internal UndoContentsSide? ContentsBefore { get; init; }

    /// <summary><c>replaceContents</c>: the contents put in, held by the backup restored from.</summary>
    internal UndoContentsSide? ContentsAfter { get; init; }

    /// <summary><c>replaceContents</c>: what the safety archive leaves out that the course held, a zip in the held place.</summary>
    internal UndoHeldLeftOut? ContentsLeftOut { get; init; }

    /// <summary><c>replaceContents</c>: the add-ons made again in the contents put back.</summary>
    internal IReadOnlyList<string>? ContentsAddOns { get; init; }

    /// <summary><c>replaceContents</c> at a section's folder: the section's files outside its folder that a restore brings back (#949 S5b, the mac's u7-6b-1).</summary>
    internal IReadOnlyList<string>? ContentsOutside { get; init; }

    /// <summary><c>external</c>: what outside every working folder it changed (<c>preference:&lt;name&gt;</c>).</summary>
    internal string? Target { get; init; }

    /// <summary><c>external</c>, family <c>website</c>, Netlify alone (#1071 D1b): the earlier version's creation time, as written.</summary>
    internal string? BeforeCreated { get; init; }

    /// <summary><c>folderDeploy</c> (#1071 D1b): the folder the deploy copied the website into, an absolute path.</summary>
    internal string? Destination { get; init; }

    /// <summary>
    /// <c>folderDeploy</c>, and a GitHub Pages leg's <c>external</c> (#669):
    /// where what the deploy replaced is kept, one folder directly in the held place.
    /// </summary>
    internal string? KeptIn { get; init; }

    /// <summary><c>folderDeploy</c>: every file kept in <see cref="KeptIn"/>, by its path in the destination, with its SHA-256.</summary>
    internal IReadOnlyDictionary<string, string>? KeptFiles { get; init; }

    /// <summary><c>folderDeploy</c>: every file the deploy wrote, by its path in the destination, with its SHA-256.</summary>
    internal IReadOnlyDictionary<string, string>? Written { get; init; }

    /// <summary><c>folderDeploy</c>: what the deploy added, files then folders deepest first.</summary>
    internal IReadOnlyList<string>? Added { get; init; }

    /// <summary><c>storeHeld</c>: the 785 store's folder, relative to the working folder (#899 W9b).</summary>
    internal string? Store { get; init; }

    /// <summary><c>storeHeld</c>: the hold's list in the store's <c>lists</c> folder, <c>undo-&lt;computer id&gt;-&lt;seq&gt;.json</c>.</summary>
    internal string? ListName { get; init; }

    /// <summary>Every blob this op names: <c>blobs</c>, writeFile's two hashes, and a listing's hash.</summary>
    internal IReadOnlyList<string> Blobs { get; init; } = [];

    /// <summary>Every path inside the working folder the op names: its <c>path</c>, or a move's <c>from</c> and <c>to</c>; none for an <c>external</c> op.</summary>
    internal IEnumerable<string> PathsNamed
    {
        get
        {
            if (Path is not null) yield return Path;
            if (From is not null) yield return From;
            if (To is not null) yield return To;
            if (ContentsOutside is not null)
            {
                foreach (string outside in ContentsOutside) yield return outside;
            }
        }
    }

    /// <summary>
    /// The op's place as recovery and the "content missing" refusal name it:
    /// its path, a move's <c>from</c>, or an external op's target. A move's
    /// other refusals name <see cref="PlaceAsFound"/> or the place that leads
    /// out (<see cref="UndoPlaces.FirstPlaceLeadingOut"/>).
    /// </summary>
    internal string PlaceName => Path ?? From ?? Target ?? Kind ?? "";

    /// <summary>
    /// A move, a tree or an external op: judged and changed AS A WHOLE against
    /// what is there now, on its own, never folded into another op's file
    /// (<c>opKinds.wholeOps</c>).
    /// </summary>
    internal bool IsWhole => Readable && Kind is Move or MoveApart or SetAside or CreateTree or RemoveTree or External or Trash or ReplaceContents or FolderDeploy;

    /// <summary>
    /// An op that stands apart from its step (contract <c>opKinds.external</c>;
    /// the mac's <c>UndoOp.standsApart</c>): a <c>scheduledDeploy:</c> op. An
    /// Undo or a Redo that cannot set it leaves it as it is and names it (#899 Win-28).
    /// </summary>
    internal bool StandsApart => Kind is MoveApart or SetAside
                                 || Kind == External && Target is { } target
                                 && target.StartsWith(UndoScheduledDeployPlaces.Family, StringComparison.Ordinal);

    /// <summary>
    /// Whether this is a rollover's change to a course's custom domains, which
    /// goes with the step's website records (#957; the mac's
    /// <c>goesWithTheWebsiteRecords</c>): an Undo or a Redo that leaves those
    /// where they are leaves this too, so a domain never goes back while the
    /// section still uses the new website (<c>customDomain.oneStep</c>).
    /// </summary>
    internal bool GoesWithTheWebsiteRecords =>
        Kind == EditJson && KeyPath is { Count: > 0 } path && path[0] == Plantoir.Core.Assist.RollOverCustomDomain.SettingKey;

    /// <summary>
    /// A move, a <c>moveApart</c> or a <c>setAside</c>: one shape, judged,
    /// made, undone and redone alike (<c>opKinds.moveApart</c>,
    /// <c>opKinds.setAside</c>; #949 S7a). Only an Undo or a Redo tells them
    /// apart (<see cref="StandsApart"/>, and the group rule in <c>UndoCheck.Plan</c>).
    /// </summary>
    internal bool IsAMove => Kind is Move or MoveApart or SetAside;

    /// <summary>
    /// A capitalisation-only rename (the mac's <c>UndoOp.isCaseOnlyMove</c>,
    /// U4b part C; #899 W8-5): a <c>move</c> whose <c>from</c> and <c>to</c>
    /// are spelled alike but for case and differ in their last part only
    /// (<c>Media</c> to <c>media</c>), readable although the two places
    /// overlap (<c>opKinds.move</c>). "Alike but for case" is
    /// <see cref="PartInside"/>, the one comparison, giving "" (the same
    /// place); the parts above the last are then the same as spelled, and
    /// the two are not the same spelling. On NTFS the two spellings are one
    /// item, judged by the spelling its folder lists
    /// (<see cref="UndoMoveSides.SpellingListed"/>).
    /// </summary>
    internal bool IsCaseOnlyMove
    {
        get
        {
            if (Kind != Move || From is not { } from || To is not { } to) return false;
            if (string.Equals(from, to, StringComparison.Ordinal) || PartInside(from, to) is not "") return false;
            int fromSlash = from.LastIndexOf('/');
            int toSlash = to.LastIndexOf('/');
            // Alike after NFC alone is another normalisation of one name, not
            // a change of case: the places overlap and the op is not readable
            // (mac-1's normalisation row); a change of case and normalisation
            // together is still a capitalisation-only move.
            if (string.Equals(from[(fromSlash + 1)..].Normalize(NormalizationForm.FormC), to[(toSlash + 1)..].Normalize(NormalizationForm.FormC), StringComparison.Ordinal)) return false;
            return fromSlash == toSlash && string.Equals(from[..(fromSlash + 1)], to[..(toSlash + 1)], StringComparison.Ordinal);
        }
    }

    internal const string WriteFile = "writeFile";
    internal const string EditLine = "editLine";
    internal const string Recompute = "recompute";
    internal const string ReplaceText = "replaceText";
    internal const string EditJson = "editJSON";
    internal const string Move = "move";

    /// <summary>A website record a rollover moves aside: a move that stands apart, with the step's other records as a group (U3b; #949 S7a).</summary>
    internal const string MoveApart = "moveApart";

    /// <summary>A leftover no deploy reads, set aside: a move that stands apart on its own (U3b; #949 S7a).</summary>
    internal const string SetAside = "setAside";
    internal const string CreateTree = "createTree";
    internal const string RemoveTree = "removeTree";
    internal const string External = "external";
    internal const string Trash = "trash";
    internal const string StoreHeld = "storeHeld";

    /// <summary>A course folder's contents replaced in place, the folder never moved (#949 S4a, the mac's u7-5a; <c>opKinds.replaceContents</c>).</summary>
    internal const string ReplaceContents = "replaceContents";

    /// <summary>A deploy's folder leg, outside every working folder (#1071 D1b, the mac's D2; <c>opKinds.folderDeploy</c>).</summary>
    internal const string FolderDeploy = "folderDeploy";

    /// <summary>The kinds this version reads (U1's three, U2's six, U5a's <c>trash</c>, #899 W9a, and U5d's <c>storeHeld</c>, W9b); every other kind is one it does not know.</summary>
    internal static readonly IReadOnlySet<string> KindsThisVersionKnows = new HashSet<string>(StringComparer.Ordinal)
    {
        WriteFile, EditLine, Recompute, ReplaceText, EditJson, Move, MoveApart, SetAside, CreateTree, RemoveTree, External, Trash, StoreHeld, ReplaceContents, FolderDeploy,
    };

    /// <summary>
    /// The step id a <c>storeHeld</c> list name holds (<c>undo-&lt;step id&gt;.json</c>,
    /// a name the store's seam takes), or null when it is not one (the mac's
    /// <c>UndoOp.holdStepID(inListName:)</c>).
    /// </summary>
    internal static string? HoldStepIdIn(string listName)
    {
        const string start = "undo-";
        const string ending = ".json";
        if (!listName.StartsWith(start, StringComparison.Ordinal) || !listName.EndsWith(ending, StringComparison.Ordinal)) return null;
        if (listName.Length <= start.Length + ending.Length) return null;
        string stepId = listName[start.Length..^ending.Length];
        return Plantoir.Core.SharedMedia.SharedMediaStore.IsUsableStepId(stepId) ? stepId : null;
    }

    /// <summary>The <c>external</c> families this version reads and writes, by the part before the first colon.</summary>
    internal static readonly IReadOnlySet<string> ExternalFamiliesThisVersionKnows = new HashSet<string>(StringComparer.Ordinal) { "preference", "scheduledDeploy", UndoDeployStep.Family };

    /// <summary>The one maintainer U1 defines (<c>opKinds.recompute</c>).</summary>
    internal const string SectionFrontPage = "sectionFrontPage";

    /// <summary>
    /// Whether two places are the same, or one is a folder holding the other,
    /// compared part by part WITHOUT regard to case (the mac's U2b hard review,
    /// MEDIUM 7): NTFS, like a Mac's volume, takes <c>a.json</c> and
    /// <c>A.json</c> for one place, so two ops naming them, or a move between
    /// them, is a step this version cannot read; the one exception is a move
    /// that differs in case in its last part only (<see cref="UndoOp.IsCaseOnlyMove"/>,
    /// W8-5), which is made by ONE rename, never two through a third name.
    /// </summary>
    internal static bool PlacesOverlap(string first, string second) =>
        PartInside(first, second) is not null || PartInside(second, first) is not null;

    /// <summary>
    /// Whether <paramref name="edit"/> is an edit (a <c>writeFile</c>, an
    /// <c>editLine</c>, a <c>replaceText</c> or an <c>editJSON</c>) of the item
    /// a <c>move</c> moved, or of a file inside the folder it moved, named at
    /// the NEW place and naming nothing inside the old one (the mac's
    /// <c>UndoOp.moveCarries</c>, U4b; <c>opKinds.wholeOps</c>' one exception;
    /// #899 W8-2). Such an edit is made, and redone, after the move and taken
    /// back before it, and the move is judged as if it were taken back.
    /// Whether it comes AFTER the move in the step is the caller's to check.
    /// "At or inside" is <see cref="PartInside"/>, the one comparison. For a
    /// capitalisation-only move (<see cref="IsCaseOnlyMove"/>; W8-5) the two
    /// spellings are one place, so the edit is told to be named at the new
    /// spelling by the moved item's own part alone, as spelled (never the
    /// <c>from</c> spelling), the parts above it by <see cref="PartInside"/>
    /// (review 1 of U4b2-9, L3).
    /// </summary>
    internal static bool MoveCarries(UndoOp move, UndoOp edit)
    {
        if (move.Kind != Move || !move.Readable || move.From is not { } from || move.To is not { } to || edit.Path is not { } path) return false;
        if (edit.Kind is not (WriteFile or EditLine or ReplaceText or EditJson)) return false;
        if (edit.From is not null || edit.To is not null || edit.Target is not null) return false;
        if (PartInside(to, path) is null) return false;
        if (move.IsCaseOnlyMove)
        {
            string[] fromParts = from.Split('/');
            string[] pathParts = path.Split('/');
            return !string.Equals(pathParts[fromParts.Length - 1], fromParts[^1], StringComparison.Ordinal);
        }
        return !PlacesOverlap(from, path);
    }

    /// <summary>The place <paramref name="path"/>, named inside a move's <paramref name="to"/>, had before the move: the same path under its <paramref name="from"/> (the mac's <c>placeBeforeTheMove</c>).</summary>
    internal static string PlaceBeforeTheMove(string path, string from, string to) =>
        PartInside(to, path) is not { } inside ? path : inside.Length == 0 ? from : from + "/" + inside;

    /// <summary>
    /// Where a teacher finds the item this op names now, going this way: a
    /// <c>move</c>'s <c>to</c> before it is undone and its <c>from</c> before
    /// it is redone (the mac's <c>placeAsFound</c>, U4b); <see cref="PlaceName"/>
    /// for every other op.
    /// </summary>
    internal string PlaceAsFound(bool backward) =>
        Kind == Move && From is { } from && To is { } to ? (backward ? to : from) : PlaceName;

    /// <summary>
    /// The part of <paramref name="path"/> inside <paramref name="place"/>,
    /// spelled as <paramref name="path"/> spells it: "" when it is the place
    /// itself, null when it is neither the place nor inside it (the mac's
    /// <c>UndoOp.partInside</c>, U4b2-9; #899 W8-2). Compared part by part
    /// (split on <c>/</c>), each part WITHOUT regard to case, as NTFS takes
    /// them: <c>Renamed/a.md</c> is inside <c>renamed</c>, and
    /// <c>Mediahouse/a.md</c> is not inside <c>Media</c>. The ONE comparison
    /// for "at or inside" (W8 COMMON, lesson 6): <see cref="PlacesOverlap"/>,
    /// whether a move carries an edit, and every later use.
    /// </summary>
    internal static string? PartInside(string place, string path)
    {
        // Two names are one part when equal after NFC normalisation and
        // lowercasing (opKinds.wholeOps' one comparison, mac-1 review 2 LOW 1),
        // as the mac's volume and Python's part_inside take them.
        string[] placeParts = place.Split('/');
        string[] pathParts = path.Split('/');
        if (pathParts.Length < placeParts.Length) return null;
        for (int index = 0; index < placeParts.Length; index++)
        {
            if (!string.Equals(OnePart(placeParts[index]), OnePart(pathParts[index]), StringComparison.Ordinal)) return null;
        }
        return string.Join('/', pathParts, placeParts.Length, pathParts.Length - placeParts.Length);
    }

    /// <summary>One part as <see cref="PartInside"/> compares it: NFC-normalised, then lowercased.</summary>
    private static string OnePart(string part) => part.Normalize(NormalizationForm.FormC).ToLowerInvariant();

    /// <summary>
    /// A file's own <c>move</c> (by its <c>sha</c>): the one move whose places
    /// <see cref="PlaceLeftBy"/> and <see cref="PlaceFilledBy"/> name. Never a
    /// folder's (<c>listingSha</c>), a capitalisation-only one, a link's, a
    /// <c>moveApart</c> or a <c>setAside</c> (the mac's
    /// <c>UndoCheck.handsOverAsAMove</c>).
    /// </summary>
    internal static bool HandsOverAsAMove(UndoOp op)
    {
        if (op.Kind != Move || op.ListingSha is not null || op.IsCaseOnlyMove) return false;
        return op.Sha is not null;
    }

    /// <summary>The place an op leaves: a file's move's <c>from</c>, or a removed file's path (the mac's <c>placeLeft(by:)</c>).</summary>
    internal static string? PlaceLeftBy(UndoOp op)
    {
        if (HandsOverAsAMove(op)) return op.From;
        if (op.Kind == WriteFile && op.AfterSha is null && op.BeforeSha is not null) return op.Path;
        return null;
    }

    /// <summary>The place an op fills: a file's move's <c>to</c>, or a new file's path (the mac's <c>placeFilled(by:)</c>).</summary>
    internal static string? PlaceFilledBy(UndoOp op)
    {
        if (HandsOverAsAMove(op)) return op.To;
        if (op.Kind == WriteFile && op.BeforeSha is null && op.AfterSha is not null) return op.Path;
        return null;
    }
}

/// <summary>
/// A step, as its <c>begin</c> line wrote it (<c>undoJournal.stepKeys</c>).
/// <see cref="Readable"/> false is <c>unknown.unreadableStep</c>: the step moves
/// through the fold like any other, but is never undone, redone or settled,
/// and is a barrier at its seq.
/// </summary>
internal sealed record UndoStep
{
    internal required long Seq { get; init; }
    internal required bool Readable { get; init; }
    internal DateTimeOffset? MadeAt { get; init; }
    internal IReadOnlyList<UndoOp> Ops { get; init; } = [];
    internal UndoWorkingFolder? WorkingFolder { get; init; }
    internal string? Course { get; init; }
    internal long? Section { get; init; }
    internal string? Class { get; init; }
    internal string? Holds { get; init; }
    internal string? MadeBy { get; init; }
    internal string? ActionKey { get; init; }
    internal IReadOnlyDictionary<string, string> ActionArguments { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// The pages the command was asked for and found as asked already
    /// (<c>stepKeys.foundRight</c>, #1068), in no op: set aside from an earlier
    /// step left part way once this one is done (<see cref="UndoLaterChange"/>).
    /// Empty when the key is missing or cannot be read, which never makes the
    /// step unreadable.
    /// </summary>
    internal IReadOnlyList<string> FoundRight { get; init; } = [];

    /// <summary>
    /// The blobs it keeps while it is kept: for a readable step every op's
    /// <see cref="UndoOp.Blobs"/>; for one this version cannot read, every
    /// 64-character lower-case hexadecimal name its begin line's text holds
    /// (<c>unknown.deleting</c>).
    /// </summary>
    internal IReadOnlyList<string> Blobs { get; init; } = [];

    /// <summary>Every path its ops name (a move's two included), for an <c>interrupted</c> line that closes it unsettled and for the tidy of its staged files.</summary>
    internal IEnumerable<string> Paths
    {
        get
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (UndoOp op in Ops)
            {
                foreach (string path in op.PathsNamed)
                {
                    if (seen.Add(path)) yield return path;
                }
            }
        }
    }

    /// <summary>
    /// Every path the tidy of its staged files looks beside: <see cref="Paths"/>,
    /// and each edit a move carries also where it is before the move
    /// (<see cref="UndoOp.PlaceBeforeTheMove"/>), so the step's own files
    /// inside a moved folder are found wherever the folder is now (U4b, M1;
    /// #899 W8-3).
    /// </summary>
    internal IEnumerable<string> PathsToTidy
    {
        get
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string path in Paths)
            {
                if (seen.Add(path)) yield return path;
            }
            foreach ((string carried, UndoOp move) in UndoCheck.Carriers(Ops))
            {
                string before = UndoOp.PlaceBeforeTheMove(carried, move.From!, move.To!);
                if (seen.Add(before)) yield return before;
            }
        }
    }

    /// <summary>
    /// <c>opKinds.wholeOps</c>: no other op of the step names a whole op's
    /// places (a move's two, a tree's folder or anything inside it) or its
    /// target. A step that breaks it is one this version cannot read: a
    /// barrier, never undone in a guessed order. The two exceptions: an edit a
    /// move carries (<see cref="UndoOp.MoveCarries"/>), after the move (one
    /// inside the move's <c>from</c>, or before it, is still a barrier); and a
    /// replacement pair (<see cref="UndoReplacementPair"/>).
    /// </summary>
    internal static bool WholeOpsStandAlone(IReadOnlyList<UndoOp> ops)
    {
        for (int index = 0; index < ops.Count; index++)
        {
            UndoOp op = ops[index];
            if (!op.IsWhole) continue;
            for (int other = 0; other < ops.Count; other++)
            {
                if (other == index) continue;
                UndoOp second = ops[other];
                if (op.Target is { } target && string.Equals(second.Target, target, StringComparison.Ordinal)) return false;
                // An edit inside what a move moved, named at its new place
                // and written after it, is the one op that may share a
                // move's place (opKinds.wholeOps' order; #899 W8-2).
                if (other > index && UndoOp.MoveCarries(op, second)) continue;
                // A replacement pair: a removeTree and the createTree right
                // after it at the same path are one place (the second
                // exception; #899 u7-7a). Only its two ops may share it.
                if (other == index + 1 && UndoReplacementPair.Is(op, second)) continue;
                if (index == other + 1 && UndoReplacementPair.Is(second, op)) continue;
                foreach (string mine in op.PathsNamed)
                {
                    foreach (string theirs in second.PathsNamed)
                    {
                        if (UndoOp.PlacesOverlap(mine, theirs)) return false;
                    }
                }
            }
        }
        return true;
    }
}

/// <summary>
/// One line of a segment, read leniently. A line this version cannot read is
/// <see cref="Readable"/> false and is KEPT (<c>unknown.unreadableLine</c>):
/// its seq, when it has a whole number for one, counts for the highest seq, it
/// is a barrier at that seq or at its <see cref="Place"/>, and the blob names
/// its text holds are kept.
/// </summary>
internal sealed record UndoLine
{
    internal required bool Readable { get; init; }
    internal long? Seq { get; init; }
    internal UndoEvent Event { get; init; }
    internal UndoPhase? Phase { get; init; }
    internal DateTimeOffset? At { get; init; }
    internal UndoStep? Step { get; init; }
    internal UndoProcess? Process { get; init; }
    internal string? Reason { get; init; }

    /// <summary>A <c>begin</c> moved from <c>undo\no-folder\</c> (#949 W5, <c>eventKeys.movedFrom</c>): <c>&lt;computer-id&gt;/&lt;seq there&gt;</c>.</summary>
    internal string? MovedFrom { get; init; }

    /// <summary>A <c>filesReplacedByARestore</c> line's <c>paths</c>: the files a restore replaced (empty on every other line).</summary>
    internal IReadOnlyList<string> Paths { get; init; } = [];

    /// <summary>A <c>scheduleRan</c> line's <c>job</c> (#1071 D1b); null when it has none, and the line is then ignored by the fold.</summary>
    internal string? Job { get; init; }

    /// <summary>
    /// An <c>undoing</c> or <c>undone</c> line's <c>stoodIn</c> (#1071 D4d,
    /// <c>eventKeys.stoodIn</c>): the one-page version that stands in for a
    /// first deploy's class site, by the op's target. Null when the line has
    /// none; any other line's is passed over.
    /// </summary>
    internal IReadOnlyDictionary<string, UndoJson>? StoodIn { get; init; }

    /// <summary>For an unreadable line: the blob names its text holds.</summary>
    internal IReadOnlyList<string> BlobNamesInText { get; init; } = [];

    /// <summary>Which segment it is in (its number, from 1) and its place in the whole journal (from 0).</summary>
    internal int Segment { get; init; }
    internal long Place { get; init; }
}

/// <summary>
/// The lenient reader of one journal line (<c>file-formats.json</c> →
/// <c>undoJournal</c>, #899 piece W1).
///
/// <para><b>The rule it is built round: what it cannot read it KEEPS, and never
/// skips.</b> The mac's first reader was typed and threw on a field it did not
/// expect; the line was skipped as if absent, and Undo then took back the step
/// BELOW a newer one. So nothing here throws: a line that is not what this
/// version writes comes back as a line (or a step, or an op) marked
/// unreadable, with whatever could be read of its seq and its blob
/// names.</para>
///
/// <para>Read with <see cref="JsonDocument"/>, never a typed deserialiser.
/// Bytes are decoded as strict UTF-8 (a line that is not is unreadable); a
/// carriage return before the line feed is JSON white space after the object
/// and changes nothing, since readers never compare a line's bytes. A key it
/// does not know is ignored. A key that appears twice in one object is read as
/// unreadable at that level (the line, the step or the op): JSON does not say
/// which of the two is meant, <see cref="JsonDocument"/> would silently keep
/// one, and "when in doubt, keep and do not act" is the contract's rule.</para>
/// </summary>
internal static class UndoFormat
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static readonly JsonDocumentOptions Options = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 64,
    };

    internal static readonly IReadOnlyDictionary<string, UndoEvent> Events = new Dictionary<string, UndoEvent>(StringComparer.Ordinal)
    {
        ["begin"] = UndoEvent.Begin,
        ["applied"] = UndoEvent.Applied,
        ["rolledBack"] = UndoEvent.RolledBack,
        ["interrupted"] = UndoEvent.Interrupted,
        ["undoing"] = UndoEvent.Undoing,
        ["undone"] = UndoEvent.Undone,
        ["redoing"] = UndoEvent.Redoing,
        ["redone"] = UndoEvent.Redone,
        ["failed"] = UndoEvent.Failed,
        ["dropped"] = UndoEvent.Dropped,
        ["pruned"] = UndoEvent.Pruned,
        ["cleared"] = UndoEvent.Cleared,
        ["note"] = UndoEvent.Note,
        ["filesReplacedByARestore"] = UndoEvent.FilesReplacedByARestore,
        ["scheduleRan"] = UndoEvent.ScheduleRan,
    };

    private static readonly IReadOnlyDictionary<string, UndoPhase> Phases = new Dictionary<string, UndoPhase>(StringComparer.Ordinal)
    {
        ["begin"] = UndoPhase.Begin,
        ["undoing"] = UndoPhase.Undoing,
        ["redoing"] = UndoPhase.Redoing,
    };

    /// <summary>The two values of <c>holds</c> this version knows; absent is readable too.</summary>
    internal static readonly IReadOnlySet<string> HoldsKnown = new HashSet<string>(StringComparer.Ordinal) { "section", "course" };

    /// <summary>One line's bytes, without its line feed (a carriage return before it is allowed).</summary>
    internal static UndoLine Parse(ReadOnlySpan<byte> bytes, int segment = 1, long place = 0)
    {
        string text;
        try { text = StrictUtf8.GetString(bytes); }
        catch (DecoderFallbackException)
        {
            return Unreadable(null, BlobNames(Encoding.Latin1.GetString(bytes)), segment, place);
        }
        return Parse(text, segment, place);
    }

    /// <summary>One line's text, without its line feed.</summary>
    internal static UndoLine Parse(string text, int segment = 1, long place = 0)
    {
        JsonDocument document;
        try { document = JsonDocument.Parse(text, Options); }
        catch (JsonException) { return Unreadable(null, BlobNames(text), segment, place); }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return Unreadable(null, BlobNames(text), segment, place);

            long? seq = WholeNumber(root, "seq");
            Func<IReadOnlyList<string>> names = () => BlobNames(text);   // scanned only for what cannot be read
            if (HasDuplicateKeys(root)) return Unreadable(seq, names(), segment, place);
            if (!IsTheNumberOne(root)) return Unreadable(seq, names(), segment, place);
            if (!root.TryGetProperty("event", out JsonElement eventElement)
                || eventElement.ValueKind != JsonValueKind.String
                || !Events.TryGetValue(eventElement.GetString()!, out UndoEvent kind))
                return Unreadable(seq, names(), segment, place);

            // Every event needs a whole-number seq. A note too (events.note):
            // without one it is an unreadable line, a barrier at its place.
            if (seq is null) return Unreadable(null, names(), segment, place);

            DateTimeOffset? at = root.TryGetProperty("at", out JsonElement atElement) && atElement.ValueKind == JsonValueKind.String
                ? UndoMoment.Parse(atElement.GetString())
                : null;

            if (kind == UndoEvent.Note)
            {
                // Passed over whatever else it carries: a phase or a reason of
                // any value leaves it a note.
                return new UndoLine { Readable = true, Seq = seq, Event = kind, At = at, Segment = segment, Place = place };
            }

            UndoPhase? phase = null;
            if (kind is UndoEvent.Failed or UndoEvent.RolledBack or UndoEvent.Interrupted)
            {
                if (!root.TryGetProperty("phase", out JsonElement phaseElement)
                    || phaseElement.ValueKind != JsonValueKind.String
                    || !Phases.TryGetValue(phaseElement.GetString()!, out UndoPhase known))
                    return Unreadable(seq, names(), segment, place);
                phase = known;
            }

            UndoStep? step = null;
            if (kind == UndoEvent.Begin)
            {
                if (!root.TryGetProperty("step", out JsonElement stepElement) || stepElement.ValueKind != JsonValueKind.Object)
                    return Unreadable(seq, names(), segment, place);
                if (WholeNumber(stepElement, "seq") is not { } stepSeq || stepSeq != seq.Value)
                    return Unreadable(seq, names(), segment, place);
                step = ReadStep(stepElement, stepSeq, names);
            }

            UndoProcess? process = kind is UndoEvent.Begin or UndoEvent.Undoing or UndoEvent.Redoing
                && root.TryGetProperty("process", out JsonElement processElement)
                ? ReadProcess(processElement)
                : null;

            string? reason = root.TryGetProperty("reason", out JsonElement reasonElement) && reasonElement.ValueKind == JsonValueKind.String
                ? reasonElement.GetString()
                : null;

            string? movedFrom = kind == UndoEvent.Begin
                && root.TryGetProperty("movedFrom", out JsonElement movedFromElement) && movedFromElement.ValueKind == JsonValueKind.String
                ? movedFromElement.GetString()
                : null;

            // The files a restore replaced: a list of paths, or the line is
            // one this version cannot read, a barrier, never passed over as
            // if it named none (the next recovery would judge them).
            var paths = new List<string>();
            if (kind == UndoEvent.FilesReplacedByARestore)
            {
                if (!root.TryGetProperty("paths", out JsonElement pathsElement) || pathsElement.ValueKind != JsonValueKind.Array)
                    return Unreadable(seq, names(), segment, place);
                foreach (JsonElement pathElement in pathsElement.EnumerateArray())
                {
                    if (pathElement.ValueKind != JsonValueKind.String || pathElement.GetString() is not { Length: > 0 } path)
                        return Unreadable(seq, names(), segment, place);
                    paths.Add(path);
                }
            }

            // A scheduleRan line's job (#1071 D1b): a line with none is still
            // read, and the fold ignores it (events.scheduleRan).
            string? job = kind == UndoEvent.ScheduleRan
                          && root.TryGetProperty("job", out JsonElement jobElement) && jobElement.ValueKind == JsonValueKind.String
                ? jobElement.GetString()
                : null;

            // The one page an Undo of a first deploy stood in (#1071 D4d): each
            // target's version kept as written; a value that is not an object
            // of objects is passed over, as any key a reader does not know.
            Dictionary<string, UndoJson>? stoodIn = null;
            if (kind is UndoEvent.Undoing or UndoEvent.Undone
                && root.TryGetProperty("stoodIn", out JsonElement stoodInElement) && stoodInElement.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty named in stoodInElement.EnumerateObject())
                {
                    if (named.Value.ValueKind != JsonValueKind.Object || UndoJson.From(named.Value) is not { } version) continue;
                    (stoodIn ??= new Dictionary<string, UndoJson>(StringComparer.Ordinal))[named.Name] = version;
                }
            }

            return new UndoLine
            {
                Readable = true,
                Seq = seq,
                Event = kind,
                StoodIn = stoodIn,
                Phase = phase,
                At = at,
                Step = step,
                Process = process,
                Reason = reason,
                MovedFrom = movedFrom,
                Paths = paths,
                Job = job,
                Segment = segment,
                Place = place,
            };
        }
    }

    private static UndoLine Unreadable(long? seq, IReadOnlyList<string> names, int segment, long place) =>
        new() { Readable = false, Seq = seq, BlobNamesInText = names, Segment = segment, Place = place };

    // ---- The step and its ops -------------------------------------------

    private static UndoStep ReadStep(JsonElement element, long seq, Func<IReadOnlyList<string>> namesInText)
    {
        bool readable = !HasDuplicateKeys(element);

        DateTimeOffset? madeAt = null;
        if (element.TryGetProperty("madeAt", out JsonElement madeAtElement) && madeAtElement.ValueKind == JsonValueKind.String)
            madeAt = UndoMoment.Parse(madeAtElement.GetString());
        if (madeAt is null) readable = false;   // required, and the limits need it

        var ops = new List<UndoOp>();
        if (element.TryGetProperty("ops", out JsonElement opsElement) && opsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement opElement in opsElement.EnumerateArray())
            {
                UndoOp op = ReadOp(opElement);
                if (!op.Readable) readable = false;
                ops.Add(op);
            }
        }
        else
        {
            readable = false;   // required
        }

        UndoWorkingFolder? folder = null;
        if (element.TryGetProperty("workingFolder", out JsonElement folderElement))
        {
            if (folderElement.ValueKind == JsonValueKind.Object && !HasDuplicateKeys(folderElement)
                && OptionalString(folderElement, "id", out string? id) && OptionalString(folderElement, "pathAtTheTime", out string? pathAtTheTime))
                folder = new UndoWorkingFolder(id, pathAtTheTime);
            else
                readable = false;
        }
        // A step with ops that name paths and no working folder cannot say
        // where they are; a step of external ops alone needs none (wholeOps).
        if (folder is null && ops.Any(op => op.PathsNamed.Any())) readable = false;
        if (readable && !UndoStep.WholeOpsStandAlone(ops)) readable = false;

        if (!OptionalString(element, "course", out string? course)) readable = false;
        if (!OptionalWholeNumber(element, "section", out long? section)) readable = false;
        if (!OptionalString(element, "class", out string? klass)) readable = false;     // an open string
        if (!OptionalString(element, "madeBy", out string? madeBy)) readable = false;   // an open string
        if (!OptionalString(element, "holds", out string? holds)) readable = false;
        if (holds is not null && !HoldsKnown.Contains(holds)) readable = false;

        string? actionKey = null;
        var arguments = new Dictionary<string, string>(StringComparer.Ordinal);
        if (element.TryGetProperty("action", out JsonElement actionElement))
        {
            if (actionElement.ValueKind != JsonValueKind.Object || HasDuplicateKeys(actionElement)
                || !OptionalString(actionElement, "key", out actionKey))
            {
                readable = false;
            }
            else if (actionElement.TryGetProperty("arguments", out JsonElement argumentsElement))
            {
                if (argumentsElement.ValueKind != JsonValueKind.Object || HasDuplicateKeys(argumentsElement)) readable = false;
                else
                {
                    foreach (JsonProperty argument in argumentsElement.EnumerateObject())
                    {
                        if (argument.Value.ValueKind == JsonValueKind.String) arguments[argument.Name] = argument.Value.GetString()!;
                        else readable = false;
                    }
                }
            }
        }

        IReadOnlyList<string> blobs;
        if (readable)
        {
            var kept = new List<string>();
            foreach (UndoOp op in ops) kept.AddRange(op.Blobs);
            blobs = kept.Distinct(StringComparer.Ordinal).ToList();
        }
        else
        {
            blobs = namesInText();
        }

        return new UndoStep
        {
            Seq = seq,
            Readable = readable,
            MadeAt = madeAt,
            Ops = ops,
            WorkingFolder = folder,
            Course = course,
            Section = section,
            Class = klass,
            Holds = holds,
            MadeBy = madeBy,
            ActionKey = actionKey,
            ActionArguments = arguments,
            Blobs = blobs,
            FoundRight = FoundRightIn(element),
        };
    }

    /// <summary><c>foundRight</c> as a list of paths; empty for anything else.</summary>
    private static IReadOnlyList<string> FoundRightIn(JsonElement step)
    {
        if (!step.TryGetProperty("foundRight", out JsonElement listed) || listed.ValueKind != JsonValueKind.Array) return [];
        var paths = new List<string>();
        foreach (JsonElement path in listed.EnumerateArray())
        {
            if (path.ValueKind != JsonValueKind.String) return [];
            paths.Add(path.GetString()!);
        }
        return paths;
    }

    /// <summary>
    /// One op. Never throws: anything it cannot read makes the op unreadable.
    /// A key of the wrong type makes a known op unreadable whatever its kind
    /// (the mac's <c>UndoLenient</c>); a kind's own rules are then
    /// <see cref="ShapeIsKnown"/>'s, the mac's <c>UndoOp.shapeIsKnown</c>.
    /// </summary>
    internal static UndoOp ReadOp(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return new UndoOp { Kind = null, Readable = false };
        string? kind = element.TryGetProperty("kind", out JsonElement kindElement) && kindElement.ValueKind == JsonValueKind.String
            ? kindElement.GetString()
            : null;
        bool readable = kind is not null && UndoOp.KindsThisVersionKnows.Contains(kind) && !HasDuplicateKeys(element);

        // `blobs` binds every kind, a kind this version does not know included,
        // so a pruner that cannot read the op still keeps what it names.
        var blobs = new List<string>();
        List<string>? listedBlobs = null;
        if (element.TryGetProperty("blobs", out JsonElement blobsElement) && blobsElement.ValueKind != JsonValueKind.Null)
        {
            listedBlobs = [];
            if (blobsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement blob in blobsElement.EnumerateArray())
                {
                    if (blob.ValueKind == JsonValueKind.String) { blobs.Add(blob.GetString()!); listedBlobs.Add(blob.GetString()!); }
                    else readable = false;
                }
            }
            else readable = false;
        }

        if (!OptionalString(element, "path", out string? path)) readable = false;

        // editJSON's and external's before and after are ANY JSON, null
        // included (a member holding null is not a member that is absent);
        // every other kind's are strings.
        bool valuesAreJson = kind is UndoOp.EditJson or UndoOp.External;
        string? before = null, after = null;
        UndoJson? valueBefore = null, valueAfter = null;
        // replaceContents' before and after are its two sides (#949 S4a).
        UndoContentsSide? contentsBefore = null, contentsAfter = null;
        if (kind == UndoOp.ReplaceContents)
        {
            contentsBefore = element.TryGetProperty("before", out JsonElement beforeSide) ? ReadContentsSide(beforeSide) : null;
            contentsAfter = element.TryGetProperty("after", out JsonElement afterSide) ? ReadContentsSide(afterSide) : null;
            if (contentsBefore is null || contentsAfter is null) readable = false;
        }
        else if (valuesAreJson)
        {
            if (!OptionalJson(element, "before", out valueBefore)) readable = false;
            if (!OptionalJson(element, "after", out valueAfter)) readable = false;
        }
        else
        {
            if (!OptionalString(element, "before", out before)) readable = false;
            if (!OptionalString(element, "after", out after)) readable = false;
        }
        if (!OptionalString(element, "key", out string? key)) readable = false;
        if (!OptionalString(element, "afterKey", out string? afterKey)) readable = false;
        bool okBeforeSha = OptionalString(element, "beforeSha", out string? beforeSha);
        bool okAfterSha = OptionalString(element, "afterSha", out string? afterSha);
        bool okMaintainer = OptionalString(element, "maintainer", out string? maintainer);
        bool okSection = OptionalWholeNumber(element, "section", out long? section);
        if (!OptionalString(element, "contextBefore", out string? contextBefore)) readable = false;
        if (!OptionalString(element, "contextAfter", out string? contextAfter)) readable = false;
        if (!OptionalString(element, "from", out string? from)) readable = false;
        if (!OptionalString(element, "to", out string? to)) readable = false;
        if (!OptionalString(element, "sha", out string? sha)) readable = false;
        if (!OptionalString(element, "listingSha", out string? listingSha)) readable = false;
        if (!OptionalString(element, "target", out string? target)) readable = false;
        if (!OptionalString(element, "resultingPath", out string? resultingPath)) readable = false;
        if (!OptionalString(element, "store", out string? store)) readable = false;
        if (!OptionalString(element, "listName", out string? listName)) readable = false;
        // storeHeld is {kind, store, listName} and nothing else (#899 W9b).
        if (kind == UndoOp.StoreHeld)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (property.Name is not ("kind" or "store" or "listName")) readable = false;
            }
        }
        UndoTrashIdentity? identity = null;
        if (element.TryGetProperty("identity", out JsonElement identityElement) && identityElement.ValueKind != JsonValueKind.Null)
        {
            identity = ReadIdentity(identityElement);
            if (identity is null) readable = false;
        }
        List<string>? keyPath = null;
        if (element.TryGetProperty("keyPath", out JsonElement keyPathElement) && keyPathElement.ValueKind != JsonValueKind.Null)
        {
            if (keyPathElement.ValueKind != JsonValueKind.Array) readable = false;
            else
            {
                keyPath = [];
                foreach (JsonElement part in keyPathElement.EnumerateArray())
                {
                    if (part.ValueKind == JsonValueKind.String) keyPath.Add(part.GetString()!);
                    else readable = false;
                }
            }
        }
        bool created = false;
        bool okCreated = true;
        if (element.TryGetProperty("createdTheBlock", out JsonElement createdElement))
        {
            if (createdElement.ValueKind == JsonValueKind.True) created = true;
            else if (createdElement.ValueKind is JsonValueKind.False or JsonValueKind.Null) created = false;
            else okCreated = false;
        }
        // `element` (an array element of editJSON) is a later piece's meaning:
        // an op carrying it is one this version cannot undo by its own rule.
        if (kind == UndoOp.EditJson && element.TryGetProperty("element", out _)) readable = false;
        // `heldBy` (#949 S1): a tree's files held by a zip, on removeTree and
        // createTree only; on any other kind, or not of its shape, unreadable.
        UndoHeldBy? heldBy = null;
        if (element.TryGetProperty("heldBy", out JsonElement heldByElement))
        {
            heldBy = kind is UndoOp.RemoveTree or UndoOp.CreateTree ? ReadHeldBy(heldByElement) : null;
            if (heldBy is null) readable = false;
        }
        // replaceContents' leftOut and addOns (#949 S4a): read on that kind
        // alone, removeTree's heldBy.leftOut and heldBy.addOns in shape; on any
        // other kind they make the op unreadable.
        UndoHeldLeftOut? contentsLeftOut = null;
        List<string>? contentsAddOns = null;
        if (element.TryGetProperty("leftOut", out JsonElement contentsLeftOutElement))
        {
            contentsLeftOut = kind == UndoOp.ReplaceContents ? ReadLeftOut(contentsLeftOutElement) : null;
            if (contentsLeftOut is null) readable = false;
        }
        if (element.TryGetProperty("addOns", out JsonElement contentsAddOnsElement))
        {
            contentsAddOns = kind == UndoOp.ReplaceContents ? ReadAddOns(contentsAddOnsElement) : null;
            if (contentsAddOns is null) readable = false;
        }
        // replaceContents' outside (#949 S5b): read on that kind alone.
        List<string>? contentsOutside = null;
        if (element.TryGetProperty("outside", out JsonElement contentsOutsideElement))
        {
            contentsOutside = kind == UndoOp.ReplaceContents ? ReadOutside(contentsOutsideElement) : null;
            if (contentsOutside is null) readable = false;
        }
        if (kind == UndoOp.ReplaceContents)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (property.Name is not ("kind" or "path" or "before" or "after" or "leftOut" or "addOns" or "outside" or "blobs")) readable = false;
            }
        }

        // beforeCreated (#1071 D1b) on an external op alone; the folder
        // deploy's keys on a folderDeploy alone, each of its shape.
        string? beforeCreated = null;
        if (element.TryGetProperty("beforeCreated", out _))
        {
            if (kind != UndoOp.External || !OptionalString(element, "beforeCreated", out beforeCreated) || beforeCreated is null) readable = false;
        }
        string? destination = null, keptIn = null;
        Dictionary<string, string>? keptFiles = null, written = null;
        List<string>? added = null;
        foreach (string folderKey in new[] { "destination", "keptIn", "keptFiles", "written", "added" })
        {
            // A GitHub Pages leg keeps what it replaced too (#669): which web
            // host may carry keptIn is UndoDeployStep.ShapeIsKnown's.
            if (folderKey == "keptIn" && kind == UndoOp.External) continue;
            if (element.TryGetProperty(folderKey, out _) && kind != UndoOp.FolderDeploy) readable = false;
        }
        if (kind == UndoOp.External && element.TryGetProperty("keptIn", out _)
            && (!OptionalString(element, "keptIn", out keptIn) || keptIn is null)) readable = false;
        if (kind == UndoOp.FolderDeploy)
        {
            if (!OptionalString(element, "destination", out destination)) readable = false;
            if (!OptionalString(element, "keptIn", out keptIn)) readable = false;
            keptFiles = ReadShaTable(element, "keptFiles");
            written = ReadShaTable(element, "written");
            added = element.TryGetProperty("added", out JsonElement addedElement) ? ReadStrings(addedElement) : null;
            if (!okSection || keptFiles is null || written is null || added is null) readable = false;
        }

        switch (kind)
        {
            case UndoOp.EditLine:
                if (!okCreated || key is null) readable = false;
                if (before is null && after is null) readable = false;   // at least one present
                break;
            case UndoOp.WriteFile:
                if (!okBeforeSha || !okAfterSha) readable = false;
                if (beforeSha is not null && !IsBlobName(beforeSha)) readable = false;
                if (afterSha is not null && !IsBlobName(afterSha)) readable = false;
                if (beforeSha is not null) blobs.Add(beforeSha);
                if (afterSha is not null) blobs.Add(afterSha);
                break;
            case UndoOp.Recompute:
                // A maintainer a reader does not know is a re-derivation it
                // cannot run: never undone with it skipped (opKinds.recompute).
                if (!okMaintainer || !okSection || !string.Equals(maintainer, UndoOp.SectionFrontPage, StringComparison.Ordinal)) readable = false;
                break;
        }
        // A tree's listing is one of its blobs, so the folder can be made
        // again. A folder move's is not: "The moved content is never a blob:
        // the item itself is what moves" (opKinds.move). Named as one, the
        // door's vetting refused every folder move as not readable, as the
        // mac's JournaledWrite.vet did until U4b (#899 W8-2).
        if (listingSha is not null && kind is not (UndoOp.Move or UndoOp.MoveApart or UndoOp.SetAside)) blobs.Add(listingSha);

        var op = new UndoOp
        {
            Kind = kind,
            Readable = readable,
            Path = path,
            Key = key,
            Before = before,
            After = after,
            AfterKey = afterKey,
            CreatedTheBlock = created,
            BeforeSha = beforeSha,
            AfterSha = afterSha,
            Maintainer = maintainer,
            Section = section,
            ContextBefore = contextBefore,
            ContextAfter = contextAfter,
            KeyPath = keyPath,
            ValueBefore = valueBefore,
            ValueAfter = valueAfter,
            From = from,
            To = to,
            Sha = sha,
            ListingSha = listingSha,
            Target = target,
            ResultingPath = resultingPath,
            Identity = identity,
            HeldBy = heldBy,
            ContentsBefore = contentsBefore,
            ContentsAfter = contentsAfter,
            ContentsLeftOut = contentsLeftOut,
            ContentsAddOns = contentsAddOns,
            ContentsOutside = contentsOutside,
            Store = store,
            ListName = listName,
            BeforeCreated = beforeCreated,
            Destination = destination,
            KeptIn = keptIn,
            KeptFiles = keptFiles,
            Written = written,
            Added = added,
            Blobs = blobs.Distinct(StringComparer.Ordinal).ToList(),
        };
        return readable && ShapeIsKnown(op, listedBlobs) ? op : op with { Readable = false };
    }

    /// <summary>
    /// Whether an op of a kind this version knows has the shape that kind
    /// needs (the mac's <c>UndoOp.shapeIsKnown</c>): every blob a blob's name,
    /// safe paths, and the fields of its kind.
    /// </summary>
    private static bool ShapeIsKnown(UndoOp op, IReadOnlyList<string>? listedBlobs)
    {
        foreach (string name in op.Blobs)
        {
            if (!IsBlobName(name)) return false;
        }
        if (op.Sha is not null && !IsBlobName(op.Sha)) return false;
        switch (op.Kind)
        {
            case UndoOp.Move or UndoOp.MoveApart or UndoOp.SetAside:
                // No path: from and to follow path's rules, differ, and neither
                // holds the other, but for a capitalisation-only rename (U4b;
                // W8-5); exactly one of a file's sha and a folder's listingSha
                // (#1055 W4: no build moves a link as itself, so a move that
                // carries an older build's linkSha holds neither).
                if (op.Path is not null || op.From is null || op.To is null) return false;
                if (!UndoPath.IsWithinTheRules(op.From) || !UndoPath.IsWithinTheRules(op.To)) return false;
                if (UndoOp.PlacesOverlap(op.From, op.To) && !op.IsCaseOnlyMove) return false;
                return (op.Sha is not null) != (op.ListingSha is not null);
            case UndoOp.Trash:
                // {kind, path, resultingPath, identity} (opKinds.trash): path's
                // rules, an absolute resultingPath, an identity, no from, to or
                // target, and no blob: the file itself is what moves.
                if (op.From is not null || op.To is not null || op.Target is not null) return false;
                if (op.Blobs.Count > 0 || op.Sha is not null || op.ListingSha is not null) return false;
                if (op.Identity is null || op.ResultingPath is not { } resulting || !Path.IsPathFullyQualified(resulting)) return false;
                return UndoPath.IsWithinTheRules(op.Path);
            case UndoOp.StoreHeld:
                // {kind, store, listName} (opKinds.storeHeld, #899 W9b): the
                // store's own folder exactly and an Undo list name; no path,
                // no blobs (the pictures are the store's), no other kind's keys.
                if (op.Path is not null || listedBlobs is not null || op.Blobs.Count > 0) return false;
                if (!string.Equals(op.Store, Plantoir.Core.SharedMedia.SharedMediaNames.StoreRelativePath, StringComparison.Ordinal)) return false;
                return op.ListName is { } heldList && UndoOp.HoldStepIdIn(heldList) is not null;
            case UndoOp.FolderDeploy:
                return listedBlobs is null && UndoDeployStep.FolderShapeIsKnown(op);
            case UndoOp.External:
            {
                if (op.Path is not null || op.Target is not { } target) return false;
                int colon = target.IndexOf(':', StringComparison.Ordinal);
                if (colon < 0) return false;
                string family = target[..colon];
                if (target.Length == colon + 1 || !UndoOp.ExternalFamiliesThisVersionKnows.Contains(family)) return false;
                if (family == UndoDeployStep.Family) return UndoDeployStep.ShapeIsKnown(op);
                if (op.BeforeCreated is not null || op.KeptIn is not null) return false;
                return op.ValueBefore is not null || op.ValueAfter is not null;
            }
        }
        if (!UndoPath.IsWithinTheRules(op.Path)) return false;
        switch (op.Kind)
        {
            case UndoOp.ReplaceText:
                // Every part present (an empty string is a part), and the two
                // windows differ, or the hunk could never tell its states apart.
                if (op.Before is null || op.After is null || op.ContextBefore is null || op.ContextAfter is null) return false;
                return !string.Equals(op.ContextBefore + op.Before + op.ContextAfter, op.ContextBefore + op.After + op.ContextAfter, StringComparison.Ordinal);
            case UndoOp.EditJson:
                if (op.KeyPath is not { Count: > 0 }) return false;
                if (op.ValueBefore is null && op.ValueAfter is null) return false;
                return !UndoJson.Same(op.ValueBefore, op.ValueAfter);
            case UndoOp.ReplaceContents:
                // A course's own folder with no outside, or a section's own
                // folder with its outside files (#949 S5b); blobs the two
                // listings and nothing else (#949 S4a), as the Mac reads them:
                // a side the same as the other is named twice, [a, a].
                if (!UndoReplaceContents.HasItsShape(op.Path!, op.ContentsOutside)) return false;
                if (op.ContentsBefore is not { } beforeSide || op.ContentsAfter is not { } afterSide || listedBlobs is null) return false;
                var sides = new HashSet<string>(StringComparer.Ordinal) { beforeSide.ListingSha, afterSide.ListingSha };
                return sides.SetEquals(listedBlobs);
            case UndoOp.CreateTree:
            case UndoOp.RemoveTree:
                return op.ListingSha is not null && listedBlobs is not null && listedBlobs.Contains(op.ListingSha, StringComparer.Ordinal);
        }
        return true;
    }

    /// <summary>
    /// A tree's <c>heldBy</c>: <c>{zip, identity, inZip, leftOut?, addOns?}</c>
    /// (<c>opKinds.removeTree</c>), or null when it is not of that shape: zip a
    /// plain relative path, inZip empty or one, leftOut a zip in the held place,
    /// each addOns id without a slash, no other key.
    /// </summary>
    /// <summary>A folder deploy's <c>{path: SHA-256}</c> table, or null when it is not an object of strings or names a path twice.</summary>
    private static Dictionary<string, string>? ReadShaTable(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement table) || table.ValueKind != JsonValueKind.Object || HasDuplicateKeys(table)) return null;
        var read = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonProperty entry in table.EnumerateObject())
        {
            if (entry.Value.ValueKind != JsonValueKind.String) return null;
            read[entry.Name] = entry.Value.GetString()!;
        }
        return read;
    }

    /// <summary>A list of strings, or null when it is not one.</summary>
    private static List<string>? ReadStrings(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array) return null;
        var read = new List<string>();
        foreach (JsonElement item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) return null;
            read.Add(item.GetString()!);
        }
        return read;
    }

    private static UndoHeldBy? ReadHeldBy(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object || HasDuplicateKeys(element)) return null;
        foreach (JsonProperty property in element.EnumerateObject())
        {
            // A key not known is unreadable, where the mac's Codable ignores it
            // (S1's review, L4): the lists are never shared between the two.
            if (property.Name is not ("zip" or "identity" or "inZip" or "leftOut" or "addOns")) return null;
        }
        if (!RequiredString(element, "zip", out string zip) || !UndoHeldByZip.IsAPlainRelativePath(zip)) return null;
        if (!RequiredString(element, "inZip", out string inZip)) return null;
        if (inZip.Length > 0 && !UndoHeldByZip.IsAPlainRelativePath(inZip)) return null;
        if (!element.TryGetProperty("identity", out JsonElement identityElement) || ReadIdentity(identityElement) is not { } identity) return null;
        UndoHeldLeftOut? leftOut = null;
        if (element.TryGetProperty("leftOut", out JsonElement leftOutElement))
        {
            if (leftOutElement.ValueKind != JsonValueKind.Object || HasDuplicateKeys(leftOutElement)) return null;
            foreach (JsonProperty property in leftOutElement.EnumerateObject())
            {
                if (property.Name is not ("zip" or "identity")) return null;
            }
            if (!RequiredString(leftOutElement, "zip", out string leftOutZip) || !UndoHeldByZip.IsInTheHeldPlace(leftOutZip)) return null;
            if (!leftOutElement.TryGetProperty("identity", out JsonElement leftOutIdentity) || ReadIdentity(leftOutIdentity) is not { } leftOutFound) return null;
            leftOut = new UndoHeldLeftOut(leftOutZip, leftOutFound);
        }
        List<string>? addOns = null;
        if (element.TryGetProperty("addOns", out JsonElement addOnsElement))
        {
            if (addOnsElement.ValueKind != JsonValueKind.Array) return null;
            addOns = [];
            foreach (JsonElement id in addOnsElement.EnumerateArray())
            {
                if (id.ValueKind != JsonValueKind.String || id.GetString() is not { Length: > 0 } named
                    || !UndoHeldByZip.IsAPlainRelativePath(named) || named.Contains('/') || named.Contains('\\')) return null;
                addOns.Add(named);
            }
        }
        return new UndoHeldBy(zip, identity, inZip, leftOut, addOns);
    }

    /// <summary>One side of a <c>replaceContents</c>: exactly <c>{zip, identity, inZip, listingSha}</c>, or null.</summary>
    private static UndoContentsSide? ReadContentsSide(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object || HasDuplicateKeys(element)) return null;
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (property.Name is not ("zip" or "identity" or "inZip" or "listingSha")) return null;
        }
        if (!RequiredString(element, "zip", out string zip) || !UndoHeldByZip.IsAPlainRelativePath(zip)) return null;
        if (!RequiredString(element, "inZip", out string inZip)) return null;
        if (inZip.Length > 0 && !UndoHeldByZip.IsAPlainRelativePath(inZip)) return null;
        if (!RequiredString(element, "listingSha", out string listingSha) || !IsBlobName(listingSha)) return null;
        if (!element.TryGetProperty("identity", out JsonElement identityElement) || ReadIdentity(identityElement) is not { } identity) return null;
        return new UndoContentsSide(zip, identity, inZip, listingSha);
    }

    /// <summary>A <c>leftOut {zip, identity}</c> in the held place, or null.</summary>
    private static UndoHeldLeftOut? ReadLeftOut(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object || HasDuplicateKeys(element)) return null;
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (property.Name is not ("zip" or "identity")) return null;
        }
        if (!RequiredString(element, "zip", out string zip) || !UndoHeldByZip.IsInTheHeldPlace(zip)) return null;
        if (!element.TryGetProperty("identity", out JsonElement identityElement) || ReadIdentity(identityElement) is not { } identity) return null;
        return new UndoHeldLeftOut(zip, identity);
    }

    /// <summary>An <c>outside</c> list, one plain path inside the working folder each, or null.</summary>
    private static List<string>? ReadOutside(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array) return null;
        var outside = new List<string>();
        foreach (JsonElement path in element.EnumerateArray())
        {
            if (path.ValueKind != JsonValueKind.String || path.GetString() is not { Length: > 0 } named
                || !UndoHeldByZip.IsAPlainRelativePath(named)) return null;
            outside.Add(named);
        }
        return outside;
    }

    /// <summary>An <c>addOns</c> list, one plain name each, or null.</summary>
    private static List<string>? ReadAddOns(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array) return null;
        var addOns = new List<string>();
        foreach (JsonElement id in element.EnumerateArray())
        {
            if (id.ValueKind != JsonValueKind.String || id.GetString() is not { Length: > 0 } named
                || !UndoHeldByZip.IsAPlainRelativePath(named) || named.Contains('/') || named.Contains('\\')) return null;
            addOns.Add(named);
        }
        return addOns;
    }

    /// <summary>A member that must be present and a string.</summary>
    private static bool RequiredString(JsonElement element, string name, out string value)
    {
        value = "";
        if (!element.TryGetProperty(name, out JsonElement found) || found.ValueKind != JsonValueKind.String) return false;
        value = found.GetString()!;
        return true;
    }

    /// <summary>A trash op's <c>identity</c>: <c>{size, fileNumber, modified}</c>, each a whole number, or null.</summary>
    private static UndoTrashIdentity? ReadIdentity(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object || HasDuplicateKeys(element)) return null;
        if (WholeNumber(element, "size") is not { } size || size < 0) return null;
        if (WholeNumber(element, "modified") is not { } modified) return null;
        if (!element.TryGetProperty("fileNumber", out JsonElement number) || number.ValueKind != JsonValueKind.Number
            || !number.TryGetUInt64(out ulong fileNumber)) return null;
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (property.Name is not ("size" or "fileNumber" or "modified")) return null;
        }
        return new UndoTrashIdentity(size, fileNumber, modified);
    }

    internal static UndoProcess? ReadProcess(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        if (WholeNumber(element, "pid") is not { } pid) return null;
        OptionalString(element, "host", out string? host);
        OptionalString(element, "name", out string? name);
        OptionalString(element, "started", out string? started);
        return new UndoProcess(host, pid, name, started);
    }

    // ---- Small readers ----------------------------------------------------

    private static bool IsTheNumberOne(JsonElement root) =>
        root.TryGetProperty("v", out JsonElement v) && v.ValueKind == JsonValueKind.Number
        && v.TryGetInt64(out long version) && version == 1;

    private static long? WholeNumber(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt64(out long number)
            ? number
            : null;

    /// <summary>False only when the key is there with a value that is neither a string nor null.</summary>
    private static bool OptionalString(JsonElement element, string name, out string? value)
    {
        value = null;
        if (!element.TryGetProperty(name, out JsonElement found) || found.ValueKind == JsonValueKind.Null) return true;
        if (found.ValueKind != JsonValueKind.String) return false;
        value = found.GetString();
        return true;
    }

    /// <summary>Any JSON value, null included (absent: null; JSON's null: <see cref="UndoJson.Null"/>). False when it is there and no double can hold a number in it.</summary>
    private static bool OptionalJson(JsonElement element, string name, out UndoJson? value)
    {
        value = null;
        if (!element.TryGetProperty(name, out JsonElement found)) return true;
        value = UndoJson.From(found);
        return value is not null;
    }

    private static bool OptionalWholeNumber(JsonElement element, string name, out long? value)
    {
        value = null;
        if (!element.TryGetProperty(name, out JsonElement found) || found.ValueKind == JsonValueKind.Null) return true;
        if (found.ValueKind != JsonValueKind.Number || !found.TryGetInt64(out long number)) return false;
        value = number;
        return true;
    }

    private static bool HasDuplicateKeys(JsonElement element)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!seen.Add(property.Name)) return true;
        }
        return false;
    }

    /// <summary>A blob's name: exactly 64 lower-case hexadecimal characters.</summary>
    internal static bool IsBlobName(string text)
    {
        if (text.Length != 64) return false;
        foreach (char character in text)
        {
            if (!IsLowerHex(character)) return false;
        }
        return true;
    }

    private static bool IsLowerHex(char character) => character is >= '0' and <= '9' or >= 'a' and <= 'f';

    /// <summary>
    /// Every run of exactly 64 lower-case hexadecimal characters standing alone
    /// in a line's text (<c>unknown.deleting</c>): neither neighbour is a
    /// letter or a digit, so a longer run, or a name inside a word, is not one.
    /// </summary>
    internal static IReadOnlyList<string> BlobNames(string text)
    {
        var found = new List<string>();
        int index = 0;
        while (index < text.Length)
        {
            if (!IsLowerHex(text[index])) { index++; continue; }
            int start = index;
            while (index < text.Length && IsLowerHex(text[index])) index++;
            bool alone = (start == 0 || !char.IsAsciiLetterOrDigit(text[start - 1]))
                && (index == text.Length || !char.IsAsciiLetterOrDigit(text[index]));
            if (index - start == 64 && alone)
            {
                string name = text[start..index];
                if (!found.Contains(name, StringComparer.Ordinal)) found.Add(name);
            }
        }
        return found;
    }
}

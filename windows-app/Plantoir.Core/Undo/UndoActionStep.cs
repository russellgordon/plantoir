using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>Who makes a step and what it is called: the step's <c>madeBy</c> and its action key (the mac's <c>UndoStepMaker</c>).</summary>
internal sealed record UndoStepMaker(string MadeBy, string ActionKey)
{
    /// <summary>The same maker, for another action.</summary>
    internal UndoStepMaker Making(string actionKey) => this with { ActionKey = actionKey };

    /// <summary>
    /// A whole-course change made outside Undo (#1070, ruling 231): whole or
    /// absent through the same door, on a list of its own that is never on
    /// Edit ▸ Undo or Redo (<see cref="ChangeOutsideUndo"/>).
    /// </summary>
    internal bool IsOutsideUndo { get; init; }

    /// <summary>The maker of such a change.</summary>
    internal static UndoStepMaker OutsideUndo(string actionKey) => new("sheet", actionKey) { IsOutsideUndo = true };
}

/// <summary>
/// One member of a JSON file a step changes (#899 W8-11; the mac's
/// <c>(keyPath, before, after)</c> of <c>JournaledStep.editJSON</c>): null
/// before or after is the member absent.
/// </summary>
internal sealed record UndoMemberChange(IReadOnlyList<string> KeyPath, UndoJson? Before, UndoJson? After)
{
    /// <summary>The member as its <c>editJSON</c> op, at <paramref name="relativePath"/> inside the working folder.</summary>
    internal JsonObject Op(string relativePath)
    {
        var keyPath = new JsonArray();
        foreach (string part in KeyPath) keyPath.Add(part);
        var op = new JsonObject { ["kind"] = UndoOp.EditJson, ["path"] = relativePath, ["keyPath"] = keyPath };
        if (Before is not null) op["before"] = JsonNode.Parse(Before.Spelled()!);
        if (After is not null) op["after"] = JsonNode.Parse(After.Spelled()!);
        return op;
    }
}

/// <summary>
/// A daily action's step that the door refused (#899 W7a; the mac's
/// <c>JournaledStepError.refused</c>): NOTHING of it was written. An
/// <see cref="IOException"/>, so a caller that said "Nothing was changed: …"
/// for a failed first write says the same sentence now.
/// </summary>
internal class UndoStepRefusedException(UndoRefusal refusal, string message) : IOException(message)
{
    internal UndoRefusal Refusal { get; } = refusal;

    /// <summary>The list could not take the step because the disk is full: it keeps what the pages held, and every file of a folder a step takes in (#595, #1068; the mac's <c>theListHadNoRoom</c>).</summary>
    internal bool TheListHadNoRoom { get; init; }

    /// <summary>The disk was full, at the Undo list or at a file of the step. Told by the system's error, never by its words (ruling 222.1).</summary>
    internal bool IsForAFullDisk => TheListHadNoRoom || Refusal.DiskIsFull;
}

/// <summary>
/// A daily action's step refused PART WAY (the mac's
/// <c>JournaledStepError.leftPartWay</c>): a file could not be put back after
/// the step was refused, so it holds the new content while what it held
/// before is kept beside it under each name in <see cref="KeptOriginals"/>.
/// Never said as "Nothing was changed"; its message names where each page's
/// earlier content is kept (<c>undo.wording.keptBesideIt</c>).
/// </summary>
internal sealed class UndoStepLeftPartWayException(UndoRefusal refusal, IReadOnlyList<string> keptOriginals, string message)
    : IOException(message)
{
    internal UndoRefusal Refusal { get; } = refusal;
    internal IReadOnlyList<string> KeptOriginals { get; } = keptOriginals;

    /// <summary>The step this very error is about, to be put back or finished (#1068); null when its list could not be read.</summary>
    internal UndoLeftPartWay? Left { get; init; }

    /// <summary>The refusal's own reason, for when every page has been put back after all and the step is a refused one.</summary>
    internal string Reason { get; init; } = message;

    /// <summary>The refusal's reason, then where each page's earlier content is kept, for the kept files that are there now.</summary>
    internal static UndoStepLeftPartWayException Naming(UndoRefusal refusal, IReadOnlyList<string> keptOriginals, string reason, UndoLeftPartWay? left)
    {
        var said = new StringBuilder(reason);
        var stillThere = new List<string>();
        foreach (string kept in keptOriginals)
        {
            if (IsGone(kept)) continue;
            stillThere.Add(kept);
            string name = Path.GetFileName(kept);
            said.Append(' ').Append(UndoActionStep.KeptSentence("“" + (UndoSwap.PlaceOfStagedName(name) ?? name) + "”", name));
        }
        return new UndoStepLeftPartWayException(refusal, stillThere, said.ToString()) { Left = left, Reason = reason };
    }

    /// <summary>
    /// The same once Plantoir has tried to put the pages back and could not: a
    /// try removes a kept file whose content the list holds, and a file that is
    /// gone is never named (#1068).
    /// </summary>
    internal UndoStepLeftPartWayException AfterItsTries() =>
        KeptOriginals.Any(IsGone) ? Naming(Refusal, KeptOriginals, Reason, Left) : this;

    /// <summary>The same error about the step as it is now.</summary>
    internal UndoStepLeftPartWayException About(UndoLeftPartWay left) => new(Refusal, KeptOriginals, Message) { Left = left, Reason = Reason };

    /// <summary>Whether a kept file is gone from its folder. One whose drive is not there cannot be looked for, and is not.</summary>
    private static bool IsGone(string kept) =>
        UndoCurrent.ReadWithoutFollowingALink(kept) is UndoCurrent.Absent && Directory.Exists(Path.GetDirectoryName(kept));
}

/// <summary>
/// A one-file settings step stopped part way and judged at once, closed
/// WITHOUT the change because its file holds neither value (#899 W8c-1a; the
/// mac's <c>JournaledStepError.notMade</c>): recovery's rule for a file
/// changed by hand closed it and cleared the list. Nothing is written over
/// what the file holds, nothing is offered, and a caller never tries it
/// again (it is not a <see cref="UndoStepRefusedException"/>). Its message
/// names no file: the mac's <c>notMade</c> description, "The file couldn’t be
/// saved." (<see cref="Plantoir.Core.Models.SettingPutBack.NamingNoFile"/>), which a caller's
/// sentence carries as its <c>{said}</c> (review 1 of W8c-1, LOW 1).
/// </summary>
internal sealed class UndoStepNotMadeException() : IOException(Plantoir.Core.Models.SettingPutBack.NamingNoFile);

/// <summary>
/// A one-file settings step stopped part way that the door could not judge
/// now (#899 W8c-1a; the mac's <c>JournaledStepError.couldNotFinish</c>): its
/// file could not be read, or the list's lock was not had. Left in flight;
/// <see cref="Seq"/> is the step Put It Back takes
/// (<see cref="UndoDoor.PutBackAtOnce"/>). Never the part-way exception. Its
/// message names no file.
/// </summary>
internal sealed class UndoStepCouldNotFinishException(long seq, UndoRefusal? refusal) : IOException("the change could not be finished")
{
    internal long Seq { get; } = seq;
    internal UndoRefusal? Refusal { get; } = refusal;
}

/// <summary>
/// A step stopped at a kill point of a test or the harness
/// (<see cref="UndoOutcomeKind.StoppedByATest"/>; the mac's
/// <c>JournaledStepError.stoppedByATest</c>): as a process that died there,
/// which may be after the swap. Its own type so a caller can keep what a
/// process that died would leave (Rename folder's record) and treat every
/// other exception as nothing changed (#899 W8b window B, LOW 1).
/// </summary>
/// <summary>
/// A step made with no working folder (<see cref="UndoActionStep.WithNoWorkingFolder"/>)
/// had a file, a move, a folder or a front page planned into it (#899 Win-31,
/// the mac's <c>JournaledStepError.aStepWithNoWorkingFolderNamesAPath</c>): a
/// programming error, refused at the make before anything is written or
/// recorded, and never a sentence a teacher sees.
/// </summary>
internal sealed class UndoStepWithNoWorkingFolderNamesAPathException()
    : InvalidOperationException("a step with no working folder cannot name a path");

internal sealed class UndoStepStoppedByATestException()
    : InvalidOperationException("The step was stopped by a test.");

/// <summary>
/// ONE action's writes, gathered and then made through the door as ONE step
/// (#899 W7a; the mac's <c>JournaledStep</c>, U3a). The action plans every
/// file it will write here instead of writing it (<see cref="Write"/>); it
/// reads through this too (<see cref="ReadText"/>), so a page it wrote a
/// moment ago reads as it will be. <see cref="Make"/> then hands the whole
/// step to <see cref="UndoDoor.Perform(UndoStepDraft)"/>, which writes it
/// down first and stages every file beside its target and swaps them in
/// together: all of them or none (<c>undo.rule.stagedThenSwapped</c>).
///
/// <para><b>A file a step cannot name</b> (no working folder above the course,
/// a link leading outside it, a target that is a link): the step is refused
/// before anything changes. A target that is a
/// folder, or a file that cannot be read when first planned, refuses the
/// action before anything is written.</para>
///
/// <para><b>Plan time.</b> Each file's before is what it held when FIRST
/// planned, never a second read at <see cref="Make"/>: a file another
/// program changed in between refuses the step instead of being written
/// over (the U3a review's trap).</para>
///
/// <para><b>The front page</b> is a <c>recompute</c> op
/// (<see cref="KeepsTheFrontPageTrue"/>), re-derived ONCE after the step by
/// the door (or here, when the door made no step), never planned as a file
/// of the step (W6's note: one write of it, not two).</para>
/// </summary>
internal sealed class UndoActionStep
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly UndoStepMaker _maker;
    private readonly string? _root;
    private readonly string? _course;
    private readonly long? _section;
    private readonly string? _holds;
    /// <summary>The door the step is made through: given by a test, or found from the step's working folder at the make (#949 W1).</summary>
    private UndoDoor? _door;

    /// <summary>Every list of this process (or a test's), from which the step's own folder's list is found at the make.</summary>
    private readonly UndoLists _lists;

    /// <summary>An outside assistant's change (the mac's M7): made through a list of its own, removed once made, so no step is appended.</summary>
    private readonly UndoForThisProcess? _listOfItsOwn;

    /// <summary>The list of a whole-course change outside Undo (#1070), made as its step is.</summary>
    private UndoForThisProcess? _outsideUndoList;
    private readonly Action<UndoTrailLine>? _trail;
    private readonly IUndoMaintainers _maintainers;

    /// <summary>Each planned file's full path, in the order first planned.</summary>
    private readonly List<string> _order = [];
    private readonly Dictionary<string, byte[]?> _before = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte[]?> _after = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _shownAs = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Pages asked for and right already (<see cref="IsRightAlready"/>): no part of the change, so they never make a plan one that changes anything.</summary>
    private readonly List<string> _foundRight = [];
    private readonly List<(string FullPath, long Section)> _frontPages = [];
    /// <summary>Planned files today's in-memory undo does not keep (a record beside the pages).</summary>
    private readonly HashSet<string> _notForToday = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Planned files the step removed at some point (a rename's old name), whatever it writes there after.</summary>
    private readonly HashSet<string> _removedOnce = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Where each page the step gives a new name to goes, by its old place (<see cref="Remove(string, string)"/>).</summary>
    private readonly Dictionary<string, string> _newPlaces = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>A JSON file planned member by member (<see cref="EditJson"/>): its members, by the file's full path.</summary>
    private readonly Dictionary<string, IReadOnlyList<UndoMemberChange>> _members = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Each folder the step makes whole (<see cref="MakeTree"/>, <see cref="TakeInTree"/>), in the order planned.
    /// A folder TAKEN IN (#899 W-U4c-1: one already made on disk under a staged name) has its staged place in
    /// <c>TakenInFrom</c> and no contents: its files' bytes are read from the disk one at a time as the step is
    /// recorded, never held here.</summary>
    private readonly List<(string FullPath, UndoTreeListing Listing, Dictionary<string, byte[]> Contents, string? TakenInFrom)> _trees = [];
    /// <summary>Each folder the step moves whole (<see cref="MoveFolder"/>), in the order planned, with its listing's hash as it stood when planned.</summary>
    private readonly List<(string FromFull, string ToFull, string ListingSha)> _folderMoves = [];

    /// <summary>
    /// Each folder taken out held by its zip (#949 S2, the mac's
    /// <c>takeOutTree</c>), by the full path its tree entry names: the op's
    /// <c>heldBy</c>, written as given. Such a tree is a <c>removeTree</c>
    /// whose only blob is its listing.
    /// </summary>
    private readonly Dictionary<string, JsonObject> _heldBy = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The same for each folder taken IN held by a zip (#949 S3): apart from
    /// <see cref="_heldBy"/>, because a replacement pair takes one folder out
    /// and another in at one path (#826), and the zip holds only the first.
    /// </summary>
    private readonly Dictionary<string, JsonObject> _takenInHeldBy = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Each file the step moves (<see cref="MoveAFile"/>), in the order planned, with its bytes' hash as they stood when planned.</summary>
    private readonly List<(string FromFull, string ToFull, string Sha, string Kind)> _fileMoves = [];

    /// <summary>The file moves today's in-memory undo is told of once the step is made (a rollover's, as the mac's saved files; #949 S7b2a).</summary>
    private readonly List<(string FromFull, string ToFull, string Kind)> _movesForToday = [];

    /// <summary>The file moves today's in-memory undo keeps, from and to and the op's kind, in the order planned.</summary>
    internal IReadOnlyList<(string FromFull, string ToFull, string Kind)> MovesTodaysUndoKeeps => _movesForToday;

    /// <summary>Each value outside every working folder the step sets (<see cref="SetExternal"/>), in the order planned (#899 Win-26).</summary>
    private readonly List<(string Target, UndoJson? Before, UndoJson? After)> _externals = [];
    private readonly List<JsonObject> _alreadyMade = [];
    private readonly List<byte[]> _alreadyMadeBlobs = [];

    /// <summary>Made by <see cref="WithNoWorkingFolder"/>: only external ops, never a path (#899 Win-31).</summary>
    private bool _hasNoWorkingFolderByDesign;

    // ---- Initializer ---------------------------------------------------------------

    /// <param name="workingFolder">The folder holding <c>courses\</c>, or null when the course is not inside one.</param>
    /// <param name="undo">The list and trail: a test's own in a test; with none, the step's working folder's list (#949 W1).</param>
    /// <param name="door">A test's door over <paramref name="undo"/> (seams); the list's own by default.</param>
    /// <param name="lists">Every list a step may go to (#949 W1): this process's by default; a test's own in a test. With
    /// <paramref name="undo"/> and <paramref name="door"/> both null, the step goes to its working folder's own list
    /// (the no-folder list with none), found at the make.</param>
    internal UndoActionStep(UndoStepMaker maker, string? workingFolder, string? course, long? section, string? holds = "section",
                            UndoForThisProcess? undo = null, UndoDoor? door = null, UndoLists? lists = null)
    {
        _lists = lists ?? UndoLists.Current;
        _maker = maker;
        _root = workingFolder is null ? null : Path.GetFullPath(workingFolder);
        _course = course;
        _section = section;
        _holds = holds;
        _trail = undo?.Trail ?? _lists.Trail;
        _maintainers = undo?.Maintainers ?? _lists.Maintainers;
        if (maker.MadeBy.StartsWith("outsideAssistant", StringComparison.Ordinal))
        {
            // An outside assistant's change is not a step (Round 27 numbers 3
            // and 5, the mac's M7): all or none through the same door, on a
            // list of its own, which no Undo ever reads.
            _listOfItsOwn = _lists.OfItsOwn();
            _door = new UndoDoor(_listOfItsOwn.Journal, _maintainers, seams: door?.Seams, trail: _trail);
        }
        else if (!maker.IsOutsideUndo)
        {
            _door = door ?? undo?.Door();
        }
    }

    /// <summary>
    /// The step's door: the one given, else its own working folder's list's
    /// (#949 W1). Null when that list cannot be had (the folder's id can be
    /// neither read nor made): the step is then refused before anything
    /// changes, as a begin that cannot be written is.
    /// </summary>
    private UndoDoor? TheDoor()
    {
        if (_door is not null) return _door;
        try
        {
            if (_maker.IsOutsideUndo)
            {
                if (_root is null) return null;
                OutsideUndoLists outside = _lists.OutsideUndo;
                _outsideUndoList = outside.NewList(_root);
                _door = new UndoDoor(_outsideUndoList.Journal, _maintainers, seams: outside.Seams, process: outside.ActingProcess, trail: _trail);
                return _door;
            }
            _door = _lists.ForWorkingFolder(_root).Door();
            return _door;
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Through the step's door; a list that cannot be had answers as a list that cannot record the step.</summary>
    private UndoOutcome PerformThroughTheList(Func<UndoDoor, UndoOutcome> perform)
    {
        if (TheDoor() is not { } door)
        {
            CouldNotRecord("the working folder's identifier could not be read or made", UndoUnrecordedChange.NothingWasChanged);
            return new UndoOutcome(UndoOutcomeKind.CouldNotRecordTheStep);
        }
        return perform(door);
    }

    /// <summary>
    /// A step over a file of the working folder that belongs to no course
    /// (#899 W-U4c-2, the mac's <c>JournaledStep(workingFolder:maker:)</c>;
    /// today <c>courses/.internal/reference-shelf.json</c>, the Reference
    /// Courses shelf's arrangement): its begin carries no <c>course</c>, no
    /// <c>section</c> and no <c>holds</c> at all
    /// (<c>undoJournal.stepKeys.holds</c>), and it is recorded, read back,
    /// undone and redone like any other. The working folder is the one given,
    /// never worked out from a course's folder; every file is named relative
    /// to it, and one outside it is refused, as a course's step is. Its "undo could not record a step"
    /// line names no course. Its caller is the Reference Courses
    /// shelf's groups (#827).
    /// </summary>
    internal static UndoActionStep WithNoCourse(UndoStepMaker maker, string workingFolder,
                                                UndoForThisProcess? undo = null, UndoDoor? door = null) =>
        new(maker, workingFolder, course: null, section: null, holds: null, undo: undo, door: door);

    /// <summary>
    /// A step with no course, no section and no working folder, holding only
    /// <c>external</c> ops (#899 Win-31, the mac's <c>JournaledStep(maker:)</c>):
    /// its draft reaches the door with no working folder, so its begin has no
    /// <c>workingFolder</c> member and no folder identity file is read or
    /// written. A file, a move, a folder or a front page planned into it is
    /// refused at <see cref="Make"/> before anything is written or recorded
    /// (<see cref="UndoStepWithNoWorkingFolderNamesAPathException"/>). A
    /// factory beside <see cref="WithNoCourse"/>, not a constructor: the
    /// constructor's null working folder already means "a course not inside
    /// one", which keeps its own refusal. Its steps are the no-folder stack's
    /// (Round 27 number 4); W5 hands them to the next folder opened.
    /// </summary>
    internal static UndoActionStep WithNoWorkingFolder(UndoStepMaker maker, UndoForThisProcess? undo = null, UndoDoor? door = null) =>
        new(maker, workingFolder: null, course: null, section: null, holds: null, undo: undo, door: door) { _hasNoWorkingFolderByDesign = true };

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>The front pages this step keeps true, as their full paths.</summary>
    internal IReadOnlyList<string> FrontPages
    {
        get
        {
            var pages = new List<string>();
            foreach ((string full, _) in _frontPages) pages.Add(full);
            return pages;
        }
    }

    /// <summary>
    /// Set by an action that can say what became of another program's change
    /// to its one file (<c>undo.rule.aRaceOnOneFileActs</c>, #1068): such a
    /// race is then settled by the door, the step is made, and
    /// <see cref="RaceLanding"/> says how it went.
    /// </summary>
    internal bool SettlesARace { get; set; }

    /// <summary>
    /// Set by a publish and a hide, which can say it: a step that changes one
    /// page alone, and into which another program wrote as it went in, is
    /// finished at once where it would be left part way (#1068, ruling 223.7;
    /// <c>whenAnotherProgramChangedAPage.onePageAlone</c>), and
    /// <see cref="RaceOnItsOnePage"/> says so.
    /// </summary>
    internal bool SettlesARaceOnItsOnePage { get; set; }

    /// <summary>How such a race went; null when there was none.</summary>
    internal UndoRaceOnOnePage? RaceOnItsOnePage { get; private set; }

    /// <summary>What became of another program's version of the step's one file; null when there was no race (<see cref="SettlesARace"/>).</summary>
    internal UndoRaceLanding? RaceLanding { get; private set; }

    /// <summary>The step's number on its list once it is made, for Cancel at Deploy, which takes back that step and no other (#1068, ruling 227.2). Null until then, and for a change that made none.</summary>
    internal long? MadeSeq { get; private set; }

    /// <summary>Whether anything is planned that differs from what its file held.</summary>
    internal bool ChangesAnything
    {
        get
        {
            if (_trees.Count > 0 || _folderMoves.Count > 0 || _fileMoves.Count > 0 || _externals.Count > 0 || _alreadyMade.Count > 0) return true;
            foreach (string path in _order)
            {
                if (!Same(_before[path], _after[path])) return true;
            }
            return false;
        }
    }

    /// <summary>Each planned file that changes, with the text it held and holds (for today's in-memory undo, <c>UndoHistory</c>).</summary>
    internal IReadOnlyList<(string FullPath, string? Before, string? After, byte[]? BeforeBytes)> ChangedFiles
    {
        get
        {
            var changed = new List<(string, string?, string?, byte[]?)>();
            foreach (string path in _order)
            {
                if (Same(_before[path], _after[path])) continue;
                changed.Add((_shownAs[path], TextOf(_before[path]), TextOf(_after[path]), _before[path]));
            }
            return changed;
        }
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>Plans <paramref name="text"/> as the file's content, written as <c>File.WriteAllText</c> writes it (UTF-8, no byte-order mark).</summary>
    /// <param name="todaysUndoKeepsIt">False for a file beside the pages that today's in-memory undo (<c>UndoHistory</c>) never kept, such as <c>later-classes-kept.json</c>: it is in the step, and Undo Last Change leaves it.</param>
    internal void Write(string fullPath, string text, bool todaysUndoKeepsIt = true)
    {
        Plan(fullPath, new UTF8Encoding(false).GetBytes(text));
        if (!todaysUndoKeepsIt) _notForToday.Add(Path.GetFullPath(fullPath));
    }

    /// <summary>Plans <paramref name="bytes"/> as the file's content, exactly as given.</summary>
    internal void WriteBytes(string fullPath, byte[] bytes) => Plan(fullPath, bytes);

    /// <summary>
    /// Plans <paramref name="bytes"/> as the file's content, from
    /// <paramref name="plannedFrom"/>: the bytes the caller's plan was built
    /// from, read by the caller, which are the step's before for the file,
    /// never a second read of the disk (the mac's <c>write(_:to:plannedFrom:)</c>;
    /// window A fixes, review 1 M1). A file another program changes or
    /// removes after that read refuses the step (<c>changedSince</c>) instead
    /// of being written over or brought back. A file already planned in this
    /// step keeps the before it was first planned with.
    /// </summary>
    internal void WriteBytes(string fullPath, byte[] bytes, byte[] plannedFrom) => PlanFrom(fullPath, plannedFrom, bytes);

    /// <summary>
    /// Plans <paramref name="bytes"/> as a NEW file where the caller's plan
    /// read none (the mac's <c>writeNew</c>): its before is "no file", never a
    /// second read of the disk, so a file another program makes there after
    /// that read refuses the step instead of being written over.
    /// </summary>
    internal void WriteNewFile(string fullPath, byte[] bytes) => PlanFrom(fullPath, null, bytes);

    /// <summary>
    /// Plans a file Plantoir keeps beside the pages, from the bytes the
    /// caller read (null: none was there). It is in the step; today's
    /// in-memory undo, which is of pages, is not told of it.
    /// </summary>
    internal void WriteBesideThePages(string fullPath, byte[] bytes, byte[]? plannedFrom)
    {
        PlanFrom(fullPath, plannedFrom, bytes);
        _notForToday.Add(Path.GetFullPath(fullPath));
    }

    /// <summary>
    /// Plans a JSON file's change as one <c>editJSON</c> per member (#899 W8-11;
    /// the mac's <c>JournaledStep.editJSON</c>, U4a): <paramref name="read"/>
    /// is the bytes the caller's plan was built from, read when planned and
    /// never again at <see cref="Make"/> (the U3a trap), and the step's before
    /// for the file; <paramref name="after"/> the bytes the members leave it
    /// holding, which the caller worked out with the member rule. Made, each
    /// member is moved in the file as it is THEN, so a member another window
    /// changed meanwhile is kept, and one of this step's own changed meanwhile
    /// refuses the step (<c>changedSince</c>). A file already planned in this
    /// step is planned whole instead.
    /// </summary>
    internal void EditJson(string fullPath, byte[] read, IReadOnlyList<UndoMemberChange> members, byte[] after)
    {
        bool plannedBefore = _before.ContainsKey(Path.GetFullPath(fullPath));
        PlanFrom(fullPath, read, after);
        if (!plannedBefore && members.Count > 0) _members[Path.GetFullPath(fullPath)] = members;
    }

    /// <summary>
    /// Plans <paramref name="after"/> for a file whose before is
    /// <paramref name="read"/>, the caller's own read (<see cref="EditJson"/>,
    /// <see cref="WriteBytes(string, byte[], byte[])"/>); a file already
    /// planned is planned whole, its first before kept.
    /// </summary>
    private void PlanFrom(string fullPath, byte[]? read, byte[] after)
    {
        string key = Path.GetFullPath(fullPath);
        if (_before.ContainsKey(key))
        {
            Plan(fullPath, after);
            return;
        }
        if (Directory.Exists(PlaceOnDiskNow(key))) throw new IOException($"“{Path.GetFileName(key)}” is a folder, so it could not be written.");
        _before[key] = read;
        _order.Add(key);
        _shownAs[key] = fullPath;
        _after[key] = after;
    }

    /// <summary>
    /// Plans the file's removal (the mac's <c>remove</c>): the step leaves it
    /// absent, read as absent through the step from now on. A rename is a
    /// <see cref="Write"/> of the new name and a remove of the old one, so a
    /// later write of the old name in the same step (a chain of renames, or a
    /// new page put where a renamed one stood) is ONE change of that file
    /// (#899 W7b2-1, Make Room for Classes).
    /// </summary>
    internal void Remove(string fullPath) => Plan(fullPath, null);

    /// <summary><see cref="Remove(string)"/>, for a page this step writes at <paramref name="nowAt"/> under a new name (#1068, <see cref="UndoLeftPartWay.NewNames"/>).</summary>
    internal void Remove(string fullPath, string nowAt)
    {
        Remove(fullPath);
        _newPlaces[Path.GetFullPath(fullPath)] = Path.GetFullPath(nowAt);
    }

    /// <summary>
    /// Plans a folder made whole at <paramref name="fullPath"/>, where nothing
    /// is yet, as ONE <c>createTree</c> (#899 W8-13; the mac's
    /// <c>JournaledStep.makeTree</c>, U4a): <paramref name="folders"/> the
    /// folders inside it and <paramref name="files"/> every file inside it by
    /// its path in the folder (<c>/</c>-separated), with its bytes. Made, the
    /// door is given the listing and every listed file's content as blobs, so
    /// the folder can always be made again.
    /// </summary>
    internal void MakeTree(string fullPath, IReadOnlyList<string> folders, IReadOnlyDictionary<string, byte[]> files)
    {
        var paths = new List<string>();
        foreach (string path in files.Keys) paths.Add(path);
        paths.Sort((first, second) => Encoding.UTF8.GetBytes(first).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(second)));
        var listed = new List<(string Path, string Sha)>();
        var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (string path in paths)
        {
            listed.Add((path, UndoCheck.Sha(files[path])));
            contents[path] = files[path];
        }
        _trees.Add((Path.GetFullPath(fullPath), new UndoTreeListing(new List<string>(folders), listed), contents, null));
    }

    /// <summary>
    /// Plans the folder already made on disk at <paramref name="stagedFull"/>
    /// to be taken in at <paramref name="fullPath"/> as one <c>createTree</c>
    /// (#899 W-U4c-1; the mac's <c>JournaledStep.takeInTree</c>, U4c-1). The
    /// listing is read NOW, each file hashed as it is read and nothing held
    /// (<see cref="UndoTreeReading.Read"/>): it is the listing the step
    /// records, so a file changed between now and <see cref="Make"/> no longer
    /// hashes to it and refuses the step. Made, the door renames the staged
    /// folder onto its place, which never replaces anything; refused or not
    /// recorded, the staged folder stays where it is, untouched, for the
    /// caller to tidy. A staged folder that cannot be listed just now refuses
    /// here, planning nothing (<c>cannotTellNow</c>).
    /// </summary>
    /// <param name="heldBy">#949 S3: the zip that holds the folder once it is taken out again (Undo), written on the <c>createTree</c> with the listing as its only blob.</param>
    internal void TakeInTree(string stagedFull, string fullPath, JsonObject? heldBy = null)
    {
        string staged = Path.GetFullPath(stagedFull);
        // The rule is the place's, the op's path (#899 W-U4c-5), never the staged name's.
        UndoListingRule rule = RelativeOf(Path.GetFullPath(fullPath)) is { } place ? UndoListingRules.ForPlace(place) : UndoListingRule.EveryItem;
        if (UndoTreeReading.Read(staged, rule) is not UndoTreeReading.Tree tree)
        {
            var refusal = new UndoRefusal(UndoRefusalKind.CannotTellNow, Path.GetFileName(staged));
            throw new UndoStepRefusedException(refusal, Reason(refusal));
        }
        _trees.Add((Path.GetFullPath(fullPath), tree.Listing, new Dictionary<string, byte[]>(StringComparer.Ordinal), staged));
        if (heldBy is not null) _takenInHeldBy[Path.GetFullPath(fullPath)] = heldBy;
    }

    /// <summary>
    /// Plans a folder taken out of its place, held by the zip <paramref name="heldBy"/>
    /// names (#949 S2): read now by the place's listing rule; a link, or a folder
    /// that cannot be read, refuses the step before anything is written.
    /// </summary>
    internal void TakeOutTree(string fullPath, JsonObject heldBy)
    {
        string full = Path.GetFullPath(fullPath);
        UndoListingRule rule = RelativeOf(full) is { } place ? UndoListingRules.ForPlace(place) : UndoListingRule.EveryItem;
        if (UndoLinks.Look(full) is not UndoLinks.What.Folder || UndoTreeReading.Read(full, rule) is not UndoTreeReading.Tree tree)
        {
            var refusal = new UndoRefusal(UndoRefusalKind.CannotTellNow, RelativeOf(full) ?? full);
            throw new UndoStepRefusedException(refusal, Reason(refusal));
        }
        _trees.Add((full, tree.Listing, new Dictionary<string, byte[]>(StringComparer.Ordinal), null));
        _heldBy[full] = heldBy;
    }

    /// <summary>
    /// Plans the folder at <paramref name="fullPath"/> replaced by the one
    /// staged at <paramref name="stagedFull"/> as ONE replacement pair (#826;
    /// the mac's <c>replaceTree</c>, u7-7b): the <c>removeTree</c> held by
    /// <paramref name="heldBy"/>, then right after it the <c>createTree</c>
    /// taken in from the staged folder, its files kept in the list.
    /// </summary>
    internal void ReplaceTree(string fullPath, JsonObject heldBy, string stagedFull)
    {
        TakeOutTree(fullPath, heldBy);
        TakeInTree(stagedFull, fullPath);
    }

    /// <summary>Each folder planned to be made, as planned (a test reads it: a taken-in folder holds no bytes).</summary>
    internal IReadOnlyList<(string FullPath, UndoTreeListing Listing, IReadOnlyDictionary<string, byte[]> Contents, string? TakenInFrom)> PlannedTrees
    {
        get
        {
            var planned = new List<(string, UndoTreeListing, IReadOnlyDictionary<string, byte[]>, string?)>();
            foreach ((string full, UndoTreeListing listing, Dictionary<string, byte[]> contents, string? takenInFrom) in _trees)
                planned.Add((full, listing, contents, takenInFrom));
            return planned;
        }
    }

    /// <summary>
    /// Plans the folder at <paramref name="fromFull"/> moved whole to
    /// <paramref name="toFull"/> as ONE <c>move</c> op <c>{from, to, listingSha}</c>
    /// (#899 W8b-15a; the mac's <c>JournaledStep.moveFolder</c>, U4b): one
    /// rename that never replaces, judged by its listing's hash, taken NOW
    /// from the folder as it stands (<see cref="UndoTreeReading"/>, the
    /// listing <see cref="UndoMoveSides"/> judges with), never at
    /// <see cref="Make"/>. No blob: the folder itself is what moves. Plan
    /// every read and write inside the folder AFTER this, at its NEW place:
    /// each is read from the old place (<see cref="PlaceOnDiskNow"/>) and
    /// named at the new one, where the move carries it (<see cref="UndoOp.MoveCarries"/>).
    /// A folder that is a link (<see cref="UndoLinks.Look"/>) is never listed
    /// or moved, and no link is moved as itself (#1055): given one, or a
    /// folder that cannot be listed now, this refuses the action,
    /// <c>cannotTellNow</c>, before anything changes. The link check below
    /// repeats one the tree reading (<see cref="UndoTreeReading.Read"/>)
    /// makes first, since it calls the same <see cref="UndoLinks.Look"/> and
    /// gives a link or a place it cannot look at no listing; it is kept so
    /// this method states the rule itself, and no test can bite it alone.
    /// </summary>
    internal void MoveFolder(string fromFull, string toFull)
    {
        string from = Path.GetFullPath(fromFull);
        string to = Path.GetFullPath(toFull);
        // Listed by the move's rule, from the two places the op will name (#899 Win-24).
        UndoListingRule rule = MovePaths(from, to) is var (fromPath, toPath) ? UndoListingRules.ForMove(fromPath, toPath) : UndoListingRule.EveryItem;
        if (UndoLinks.Look(from) is UndoLinks.What.Link or UndoLinks.What.CannotLook
            || UndoTreeReading.Read(from, rule).ListingSha is not { } listingSha)
        {
            var refusal = new UndoRefusal(UndoRefusalKind.CannotTellNow, RelativeOf(from) ?? from);
            throw new UndoStepRefusedException(refusal, Reason(refusal));
        }
        _folderMoves.Add((from, to, listingSha));
    }

    /// <summary>
    /// Plans one <c>external</c> op (#899 Win-26; the mac's
    /// <c>JournaledStep.setExternal</c>): <paramref name="target"/> from
    /// <paramref name="before"/>, the value read now, to
    /// <paramref name="after"/> (null: not set). Made by the door in the
    /// step's one swap, after its files and folders, all or none.
    /// </summary>
    internal void SetExternal(string target, UndoJson? before, UndoJson? after) => _externals.Add((target, before, after));

    /// <summary>
    /// Records one op whose change the action has ALREADY made, outside the
    /// door (#1071 D2a; the mac's <c>JournaledStep.recordAlreadyMade</c>): a
    /// deploy's website version, a fragment deploy.py wrote. Written in the
    /// step's begin before every planned op and vetted as they are, never
    /// planned forward; <paramref name="blobs"/> are the contents it names.
    /// </summary>
    internal void RecordAlreadyMade(JsonObject op, IReadOnlyList<byte[]>? blobs = null)
    {
        _alreadyMade.Add(op);
        if (blobs is not null) _alreadyMadeBlobs.AddRange(blobs);
    }

    /// <summary>How many ops already made the step records.</summary>
    internal int AlreadyMadeCount => _alreadyMade.Count;

    /// <summary>
    /// The deploy set for later this step is the run of (#1071 D6a, the mac's
    /// <c>JournaledStep.scheduledDeployThatRan</c>): its Schedule Deploy steps
    /// leave the list in the hold that writes this step's <c>applied</c>
    /// (<see cref="UndoOpsDraft.ScheduledDeployThatRan"/>). Set by the run
    /// before <see cref="Make"/>, on the thread that makes the step.
    /// </summary>
    internal string? ScheduledDeployThatRan { get; set; }

    /// <summary>Takes a planned external op out of the step (the mac's <c>forgetExternal</c>): one the place refused at the make, so the rest can be made without it.</summary>
    internal void ForgetExternal(string target)
    {
        for (int index = _externals.Count - 1; index >= 0; index--)
        {
            if (string.Equals(_externals[index].Target, target, StringComparison.Ordinal)) _externals.RemoveAt(index);
        }
    }

    /// <summary>Whether <paramref name="target"/> is one of the step's planned external ops.</summary>
    internal bool PlansExternal(string target)
    {
        foreach ((string planned, _, _) in _externals)
        {
            if (string.Equals(planned, target, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>
    /// Plans the file at <paramref name="fromFull"/> moved to
    /// <paramref name="toFull"/> as ONE <c>move</c> op <c>{from, to, sha}</c>
    /// (#899 Win-17; the mac's file move in <c>JournaledStep</c>, U4d-3): one
    /// rename that never replaces, judged by the hash of the bytes read NOW.
    /// Plan the file's new text AFTER this, at its NEW place: it is read
    /// from the old place (<see cref="PlaceOnDiskNow"/>) and named at the new
    /// one, and the move goes before the files' ops (<c>opKinds.wholeOps</c>:
    /// "the same order serves a folder move and a file move alike"). The new
    /// place is named as given, so a change of capitalisation alone keeps
    /// the new spelling. A file that is a link, or cannot be read now,
    /// refuses the action, <c>cannotTellNow</c>, before anything changes.
    /// <paramref name="kind"/> is the op's kind: <c>move</c>, or a move that
    /// stands apart, <c>moveApart</c> (a website record, grouped with the
    /// step's others) or <c>setAside</c> (#949 S7b2a, the mac's step.move).
    /// <paramref name="todaysUndoKeepsIt"/>: true for a move today's in-memory
    /// undo is told of once made (a rollover's leftovers and records, which
    /// the mac's re-date change holds); other moves were never on it.
    /// </summary>
    internal void MoveAFile(string fromFull, string toFull, string kind = UndoOp.Move, bool todaysUndoKeepsIt = false)
    {
        string from = Path.GetFullPath(fromFull);
        string to = Path.GetFullPath(toFull);
        byte[]? bytes = null;
        if (UndoLinks.Look(from) is not (UndoLinks.What.Link or UndoLinks.What.CannotLook))
        {
            try { bytes = File.ReadAllBytes(from); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { bytes = null; }
        }
        if (bytes is null)
        {
            var refusal = new UndoRefusal(UndoRefusalKind.CannotTellNow, RelativeOf(from) ?? from);
            throw new UndoStepRefusedException(refusal, Reason(refusal));
        }
        _fileMoves.Add((from, to, UndoCheck.Sha(bytes), kind));
        if (todaysUndoKeepsIt) _movesForToday.Add((from, to, kind));
    }

    /// <summary>Whether a planned file move's <c>to</c> is this place exactly (case ignored, as the volume compares).</summary>
    private bool IsAFileMovesTo(string fullPath)
    {
        string place = Path.GetFullPath(fullPath);
        foreach ((_, string to, _, _) in _fileMoves)
        {
            if (string.Equals(to, place, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>Whether something planned with content changes at a file move's <c>to</c>: the move carries it, and goes first.</summary>
    private bool FileMoveCarriesAChange(string toFull)
    {
        foreach (string path in _order)
        {
            if (Same(_before[path], _after[path])) continue;
            if (string.Equals(path, toFull, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>Each planned file move's <c>move</c> op, carrying ones or the others, or null when one cannot be named in a step.</summary>
    private List<JsonObject>? RecordableFileMoves(bool carrying)
    {
        var result = new List<JsonObject>();
        foreach ((string fromFull, string toFull, string sha, string kind) in _fileMoves)
        {
            if (RelativeOf(fromFull) is not { } from || RelativeOf(toFull) is not { } to) return null;
            var move = new JsonObject { ["kind"] = kind, ["from"] = from, ["to"] = to, ["sha"] = sha };
            if (UndoPlaces.FirstPlaceLeadingOut(_root!, UndoLineOps.Read(move)) is not null) return null;
            if (FileMoveCarriesAChange(toFull) == carrying) result.Add(move);
        }
        return result;
    }

    /// <summary>
    /// Where a place is on the disk while the step is planned (the mac's
    /// <c>placeOnDiskNow</c>): under a planned folder move's <c>from</c> when
    /// the place is at or inside its <c>to</c>, by the one comparison
    /// (<see cref="UndoOp.PartInside"/>), else the place itself.
    /// </summary>
    private string PlaceOnDiskNow(string fullPath)
    {
        string place = Path.GetFullPath(fullPath);
        foreach ((string fileFrom, string fileTo, _, _) in _fileMoves)
        {
            if (UndoOp.PartInside(Slashed(fileTo), Slashed(place)) is "") return fileFrom;
        }
        foreach ((string from, string to, _) in _folderMoves)
        {
            if (UndoOp.PartInside(Slashed(to), Slashed(place)) is not { } inside) continue;
            return inside.Length == 0 ? from : Path.Combine(from, inside.Replace('/', Path.DirectorySeparatorChar));
        }
        return place;
    }

    private static string Slashed(string fullPath) => fullPath.Replace('\\', '/');

    /// <summary>
    /// The one page order (#899 W8b-15a; documentation 12, "What W8 owes from
    /// U4b2-11" and "-12"): the lowercased path (<c>ToLowerInvariant</c>,
    /// ordinal), then on a tie the UTF-8 bytes as spelled, no locale. Each
    /// page by its own place, as the step names it, never a link's target.
    /// </summary>
    internal static int ComparePageOrder(string first, string second)
    {
        int lowered = string.CompareOrdinal(first.ToLowerInvariant(), second.ToLowerInvariant());
        if (lowered != 0) return lowered;
        return Encoding.UTF8.GetBytes(first).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(second));
    }

    /// <summary>
    /// Each planned folder move's <c>move</c> op, its places inside the
    /// working folder (<see cref="UndoPlaces.FirstPlaceLeadingOut"/>), or null
    /// when one cannot be named in a step.
    /// </summary>
    private List<JsonObject>? RecordableFolderMoves()
    {
        var result = new List<JsonObject>();
        foreach ((string fromFull, string toFull, string listingSha) in _folderMoves)
        {
            if (RelativeOf(fromFull) is not { } from || RelativeOf(toFull) is not { } to) return null;
            JsonObject move = FolderMoveOp(from, to, listingSha);
            if (UndoPlaces.FirstPlaceLeadingOut(_root!, UndoLineOps.Read(move)) is not null) return null;
            result.Add(move);
        }
        return result;
    }

    /// <summary>A planned folder move as its op between the places given, by its <c>listingSha</c>.</summary>
    private static JsonObject FolderMoveOp(string from, string to, string listingSha) =>
        new() { ["kind"] = UndoOp.Move, ["from"] = from, ["to"] = to, ["listingSha"] = listingSha };

    /// <summary>
    /// Each planned folder's <c>createTree</c> op and the blobs it needs (its
    /// listing, then every listed file's bytes), or null when one cannot be
    /// named in a step. A folder taken in (W-U4c-1) gives its files as
    /// <c>BlobFiles</c> instead, read from the staged folder one at a time as
    /// the begin is written, and names its staged place.
    /// </summary>
    private List<(JsonObject Op, List<byte[]> Blobs, List<UndoBlobFile> BlobFiles, string? TakenInFrom)>? RecordableTrees()
    {
        var result = new List<(JsonObject, List<byte[]>, List<UndoBlobFile>, string?)>();
        foreach ((string full, UndoTreeListing listing, Dictionary<string, byte[]> contents, string? takenInFrom) in _trees)
        {
            if (RelativeOf(full) is not { } relative || !UndoPlaces.StaysInside(_root!, relative)) return null;
            var names = new JsonArray(listing.Sha);
            var blobs = new List<byte[]> { listing.Bytes };
            var blobFiles = new List<UndoBlobFile>();
            if ((takenInFrom is null ? _heldBy : _takenInHeldBy).TryGetValue(full, out JsonObject? heldBy))
            {
                result.Add((new JsonObject
                {
                    ["kind"] = takenInFrom is null ? UndoOp.RemoveTree : UndoOp.CreateTree, ["path"] = relative, ["listingSha"] = listing.Sha, ["blobs"] = names,
                    ["heldBy"] = heldBy.DeepClone(),
                }, blobs, blobFiles, takenInFrom));
                continue;
            }
            var seen = new HashSet<string>(StringComparer.Ordinal) { listing.Sha };
            foreach ((string path, string sha) in listing.Files)
            {
                if (seen.Add(sha)) names.Add(sha);
                if (takenInFrom is not null) blobFiles.Add(new UndoBlobFile(sha, UndoTreeReading.Under(takenInFrom, path), relative));
                else blobs.Add(contents[path]);
            }
            result.Add((new JsonObject { ["kind"] = UndoOp.CreateTree, ["path"] = relative, ["listingSha"] = listing.Sha, ["blobs"] = names },
                        blobs, blobFiles, takenInFrom));
        }
        return result;
    }

    /// <summary>Every planned file the step leaves with content, as its full path, in the order first planned.</summary>
    internal IReadOnlyList<string> PlannedWithContent
    {
        get
        {
            var present = new List<string>();
            foreach (string path in _order)
            {
                if (_after[path] is not null) present.Add(_shownAs[path]);
            }
            return present;
        }
    }

    /// <summary>Whether today's in-memory undo is told of this planned file.</summary>
    internal bool TodaysUndoKeeps(string fullPath) => !_notForToday.Contains(Path.GetFullPath(fullPath));

    /// <summary>The file's text as the step will leave it, or null when it is (or will be) absent.</summary>
    internal string? ReadTextIfAny(string fullPath)
    {
        string key = Path.GetFullPath(fullPath);
        if (_after.TryGetValue(key, out byte[]? planned)) return TextOf(planned);
        string onDisk = PlaceOnDiskNow(key);
        return File.Exists(onDisk) ? File.ReadAllText(onDisk) : null;
    }

    /// <summary>Whether the file is there as the step will leave it: planned with content, else on the disk (the mac's <c>fileExists</c>).</summary>
    internal bool Exists(string fullPath)
    {
        string key = Path.GetFullPath(fullPath);
        if (_after.TryGetValue(key, out byte[]? planned)) return planned is not null;
        return File.Exists(PlaceOnDiskNow(key));
    }

    /// <summary>
    /// Whether the file held content when the step first planned it: the
    /// step's own before, read once at plan time, never the disk again (W7b2-3
    /// review 1, L1). A file this step has not planned throws.
    /// </summary>
    internal bool WasThereWhenPlanned(string fullPath)
    {
        string key = Path.GetFullPath(fullPath);
        if (!_before.TryGetValue(key, out byte[]? before))
            throw new InvalidOperationException($"“{Path.GetFileName(key)}” is not planned in this step.");
        return before is not null;
    }

    /// <summary>
    /// A page's text as the step will leave it, to be written back changed:
    /// what is planned, else the disk's. A plan leaves out a page that is not
    /// UTF-8, so one met here became so after the plan was made: refused as one
    /// that could not be read, never written back without the letters that
    /// cannot be (#1187, the mac's <c>readTextOrThrow</c>).
    /// </summary>
    internal string ReadText(string fullPath) =>
        PageToRewrite.TextOf(BytesAsLeft(fullPath)) ?? throw CouldNotReadNow(fullPath);

    /// <summary>A page's text as the step will leave it, for a plan; null when it is not UTF-8, so the plan leaves the page out (#1187).</summary>
    internal string? ReadTextIfUtf8(string fullPath) => PageToRewrite.TextOf(BytesAsLeft(fullPath));

    /// <summary>The file's bytes as the step will leave it; one the step removes, or that is not there, throws.</summary>
    private byte[] BytesAsLeft(string fullPath)
    {
        string key = Path.GetFullPath(fullPath);
        if (_after.TryGetValue(key, out byte[]? planned))
            return planned ?? throw new FileNotFoundException("A file this change removes.", fullPath);
        return File.ReadAllBytes(PlaceOnDiskNow(key));
    }

    /// <summary>The section's front page is kept true by its rule after the step (<c>recompute</c>, <c>sectionFrontPage</c>).</summary>
    internal void KeepsTheFrontPageTrue(long section, string fullPath)
    {
        // Once per page, as the mac's: an action that plans one class after
        // another names the same front page each time (review 1, LOW).
        var page = (Path.GetFullPath(fullPath), section);
        if (!_frontPages.Contains(page)) _frontPages.Add(page);
    }

    private void Plan(string fullPath, byte[]? after)
    {
        string key = Path.GetFullPath(fullPath);
        if (!_before.ContainsKey(key))
        {
            // Read NOW, at plan time: the step's before is what the plan was
            // built from. A file that cannot be read stops the action here,
            // before anything is written (it threw at this read before W7a too).
            // Inside a folder this step moves: read at its old place, named at the new one.
            string onDisk = PlaceOnDiskNow(key);
            if (Directory.Exists(onDisk)) throw new IOException($"“{Path.GetFileName(key)}” is a folder, so it could not be written.");
            _before[key] = File.Exists(onDisk) ? File.ReadAllBytes(onDisk) : null;
            _order.Add(key);
            _shownAs[key] = fullPath;
        }
        _after[key] = after;
        if (after is null) _removedOnce.Add(key);
        // Planned again as a whole file: no longer member by member.
        _members.Remove(key);
    }

    /// <summary>
    /// Makes the step: once, all or none. Throws <see cref="UndoStepRefusedException"/>
    /// when nothing was written and <see cref="UndoStepLeftPartWayException"/>
    /// when a file could not be put back.
    /// </summary>
    /// <summary>The folder of an outside change's list of its own (none for any other step); for a test.</summary>
    internal string? ListOfItsOwnFolder => _listOfItsOwn?.Folder;

    /// <summary>
    /// A page the action was asked for that is as it asked already, so nothing
    /// is planned for it (#1068, the mac's <c>isRightAlready</c>): once the
    /// step is made, or <see cref="SetAsideWhatIsRightAlready"/> is called for
    /// want of one, an earlier change left part way no longer takes it back.
    /// </summary>
    internal void IsRightAlready(string fullPath)
    {
        if (RelativeOf(Path.GetFullPath(fullPath)) is { } path && !_foundRight.Contains(path)) _foundRight.Add(path);
    }

    /// <summary>
    /// For an action that had nothing to change, and so makes no step. An
    /// outside assistant's has no place on the list, and does nothing. Waits
    /// for the list's lock, so never on the window's thread.
    /// </summary>
    internal void SetAsideWhatIsRightAlready()
    {
        if (_listOfItsOwn is not null || _maker.IsOutsideUndo || _root is null || _foundRight.Count == 0) return;
        UndoJournal? journal;
        // Looked for without making anything: a folder with no list has nothing part way.
        try { journal = _door?.Journal ?? _lists.ExistingJournalFor(_root); }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException) { return; }
        if (journal is not null) UndoLaterChange.SetAsideWhatIsRightAlready(_foundRight, journal, _trail);
    }

    internal void Make()
    {
        try
        {
            MakeTheStep();
        }
        finally
        {
            // Judged by the list itself, never by the exception: whatever is still in flight on it keeps its way back.
            if (_outsideUndoList is { } change) _lists.OutsideUndo.TheChangeHasEnded(change);
            if (_listOfItsOwn is not null)
            {
                try { Directory.Delete(_listOfItsOwn.Folder, recursive: true); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    // Copies of the teacher's page stay in it, in %TEMP%: said
                    // once, never its place (the review of W1, LOW 2; Round 30).
                    string words = ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, UndoRecovery.RemovingAnOutsideChangesOwnList,
                                                                       _maker.ActionKey, ActivityTrail.ErrorKind(error), UndoRecovery.ListLeftAsItWas);
                    _trail?.Invoke(new UndoTrailLine(ActivityTrail.Event.ActionMetAnError, _course, _section, words));
                }
            }
        }
    }

    private void MakeTheStep()
    {
        if (_hasNoWorkingFolderByDesign)
        {
            MakeWithNoWorkingFolder();
            return;
        }
        if (!ChangesAnything)
        {
            RederiveTheFrontPages();
            return;
        }
        if (RecordableChanges() is not { } changes || (_trees.Count > 0 && RecordableTrees() is null)
            || (_folderMoves.Count > 0 && RecordableFolderMoves() is null)
            || (_fileMoves.Count > 0 && RecordableFileMoves(carrying: true) is null))
        {
            CouldNotRecord("a file it writes cannot be named in a step", UndoUnrecordedChange.NothingWasChanged);
            throw new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.NotReadable),
                "a file it writes cannot be named in a step");
        }
        var recomputes = new List<JsonObject>();
        foreach ((string full, long section) in _frontPages)
        {
            recomputes.Add(new JsonObject
            {
                ["kind"] = UndoOp.Recompute, ["maintainer"] = UndoOp.SectionFrontPage,
                ["path"] = RelativeOf(full)!, ["section"] = section,
            });
        }
        if (_members.Count > 0 || _trees.Count > 0 || _folderMoves.Count > 0 || _fileMoves.Count > 0 || _externals.Count > 0
            || _alreadyMade.Count > 0)
        {
            MakeAsOps(changes, recomputes);
            return;
        }
        var draft = new UndoStepDraft
        {
            ActionKey = _maker.ActionKey,
            ActionArguments = new Dictionary<string, string>(StringComparer.Ordinal) { ["pageCount"] = changes.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            MadeBy = _maker.MadeBy,
            WorkingFolder = _root!,
            Course = _course,
            Section = _section,
            Class = "A",
            Holds = _holds,
            Changes = changes,
            Recomputes = recomputes,
            SettlesARace = SettlesARace,
            FoundRight = _foundRight,
        };
        HashSet<string> keptBefore = KeptOriginalsNow();
        UndoOutcome outcome = PerformThroughTheList(door => door.Perform(draft));
        MadeSeq = outcome.Kind == UndoOutcomeKind.Applied ? outcome.Seq : null;
        RaceLanding = outcome.RaceLanding;
        Answer(outcome, keptBefore);
    }

    /// <summary>
    /// A step made by <see cref="WithNoWorkingFolder"/> (#899 Win-31, the mac's
    /// <c>makeAsOps</c> for a step with no folder): anything that names a path
    /// is refused first, before anything is written or recorded, in every
    /// mode; then its external ops go through the door that takes every kind
    /// with no working folder (its begin has no <c>workingFolder</c>, and no
    /// identity file is read).
    /// </summary>
    private void MakeWithNoWorkingFolder()
    {
        if (_order.Count > 0 || _trees.Count > 0 || _folderMoves.Count > 0 || _fileMoves.Count > 0 || _frontPages.Count > 0)
            throw new UndoStepWithNoWorkingFolderNamesAPathException();
        if (_externals.Count == 0) return;
        MakeAsOps([], []);
    }

    /// <summary>
    /// A step holding a JSON file planned member by member (#899 W8-11; the
    /// mac's <c>makeAsOps</c>): its files in the order planned, a member-planned
    /// file as its <c>editJSON</c> ops (no blob) and every other file by the
    /// door's own rule, then its recomputes, through the door that takes every
    /// kind (<see cref="UndoDoor.Perform(UndoOpsDraft)"/>), which plans them
    /// forward from the disk as it is at the make. A list that cannot take
    /// the step refuses it before anything changes.
    /// </summary>
    private void MakeAsOps(List<UndoFileChange> changes, List<JsonObject> recomputes)
    {
        var ops = new JsonArray();
        var blobs = new List<byte[]>();
        // Every folder move first: each edit inside it, named at its new
        // place, comes after it and is carried by it (W8b-15a; the mac's
        // makeAsOps, opKinds.wholeOps' order).
        foreach (JsonObject move in RecordableFolderMoves()!) ops.Add(move);
        // A file's own move that carries an edit goes first too (Win-17, the
        // mac's U4d-3); one that carries none keeps its place after the files.
        foreach (JsonObject move in RecordableFileMoves(carrying: true)!) ops.Add(move);
        foreach ((string path, UndoFileChange change) in InTheStepsOrder(changes))
        {
            if (_members.TryGetValue(path, out IReadOnlyList<UndoMemberChange>? members))
            {
                foreach (UndoMemberChange member in members) ops.Add(member.Op(change.RelativePath));
                continue;
            }
            foreach (JsonNode? op in UndoLineOps.ForAFile(change.RelativePath, change.Before, change.After))
            {
                ops.Add(op!.DeepClone());
                if ((string?)op["kind"] != UndoOp.WriteFile) continue;
                if (change.Before is { } before) blobs.Add(before);
                if (change.After is { } after) blobs.Add(after);
            }
        }
        foreach (JsonObject move in RecordableFileMoves(carrying: false)!) ops.Add(move);
        // Each folder made whole after the files, as the mac's makeAsOps
        // orders them, counted in pageCount as the mac counts it (W8-13).
        // A folder taken in (W-U4c-1) gives its files' blobs to be copied from
        // the disk at the begin, and is made by renaming its staged folder in.
        var blobFiles = new List<UndoBlobFile>();
        var takenIn = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((JsonObject treeOp, List<byte[]> treeBlobs, List<UndoBlobFile> treeBlobFiles, string? takenInFrom) in RecordableTrees()!)
        {
            ops.Add(treeOp);
            blobs.AddRange(treeBlobs);
            blobFiles.AddRange(treeBlobFiles);
            if (takenInFrom is not null) takenIn[(string)treeOp["path"]!] = takenInFrom;
        }
        // Each external op after the trees, as the mac's makeAsOps orders
        // them, never counted in pageCount (#899 Win-26).
        foreach ((string target, UndoJson? before, UndoJson? after) in _externals) ops.Add(ExternalOp(target, before, after));
        foreach (JsonObject recompute in recomputes) ops.Add(recompute);
        var draft = new UndoOpsDraft
        {
            ActionKey = _maker.ActionKey,
            ActionArguments = new Dictionary<string, string>(StringComparer.Ordinal) { ["pageCount"] = (changes.Count + _trees.Count + _folderMoves.Count + _fileMoves.Count).ToString(System.Globalization.CultureInfo.InvariantCulture) },
            MadeBy = _maker.MadeBy,
            WorkingFolder = _root!,
            Course = _course,
            Section = _section,
            Class = "A",
            Holds = _holds,
            Ops = ops,
            OpsAlreadyMade = AlreadyMadeOps(),
            ScheduledDeployThatRan = ScheduledDeployThatRan,
            Blobs = WithTheAlreadyMadeBlobs(blobs),
            BlobFiles = blobFiles,
            TakenIn = takenIn,
            FoundRight = _foundRight,
        };
        HashSet<string> keptBefore = KeptOriginalsNow();
        UndoOutcome outcome = PerformThroughTheList(door => door.Perform(draft));
        // The door refuses a step the list cannot take, before anything
        // changes (the mac's makeAsOps).
        if (outcome.Kind == UndoOutcomeKind.CouldNotRecordTheStep)
            throw new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.CouldNotWrite), "the list of changes could not be written") { TheListHadNoRoom = outcome.NoRoomInTheList };
        Answer(outcome, keptBefore);
    }

    /// <summary>The ops already made, as the begin writes them.</summary>
    private JsonArray AlreadyMadeOps()
    {
        var ops = new JsonArray();
        foreach (JsonObject op in _alreadyMade) ops.Add(op.DeepClone());
        return ops;
    }

    /// <summary>The planned ops' blobs, then those of the ops already made.</summary>
    private List<byte[]> WithTheAlreadyMadeBlobs(List<byte[]> blobs)
    {
        var all = new List<byte[]>(blobs);
        all.AddRange(_alreadyMadeBlobs);
        return all;
    }

    /// <summary>
    /// Each changed file with its change. In the order first planned; in a
    /// step that moves a folder (W8b-15a), the pages planned whole in the one
    /// page order (<see cref="ComparePageOrder"/>, never the directory's or
    /// the plan's), then every other file (one planned member by member, or
    /// a settings file planned whole) in the order planned, as the mac keeps
    /// it (window A fixes, review 1 L4).
    /// </summary>
    private List<(string Path, UndoFileChange Change)> InTheStepsOrder(List<UndoFileChange> changes)
    {
        var planned = new List<(string Path, UndoFileChange Change)>();
        int index = 0;
        foreach (string path in _order)
        {
            if (Same(_before[path], _after[path])) continue;
            planned.Add((path, changes[index++]));
        }
        if (_folderMoves.Count == 0) return planned;
        var pages = new List<(string Path, UndoFileChange Change)>();
        var otherFiles = new List<(string Path, UndoFileChange Change)>();
        foreach ((string path, UndoFileChange change) in planned)
        {
            if (IsAPage(path) && !_members.ContainsKey(path)) pages.Add((path, change));
            else otherFiles.Add((path, change));
        }
        pages.Sort((first, second) => ComparePageOrder(first.Change.RelativePath, second.Change.RelativePath));
        pages.AddRange(otherFiles);
        return pages;
    }

    /// <summary>A page, by its name: a Markdown file (<c>.md</c>), as the page walk names one.</summary>
    private static bool IsAPage(string fullPath) => fullPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase);

    /// <summary>What the door's outcome means for the action: nothing more to do, or the refusal it throws.</summary>
    private void Answer(UndoOutcome outcome, HashSet<string> keptBefore)
    {
        switch (outcome.Kind)
        {
            case UndoOutcomeKind.Applied:
                return;
            case UndoOutcomeKind.ChangedNothing:
                RederiveTheFrontPages();
                return;
            case UndoOutcomeKind.NotMade:
                throw new UndoStepNotMadeException();
            case UndoOutcomeKind.CouldNotFinish:
                throw new UndoStepCouldNotFinishException(outcome.Seq!.Value, outcome.Refusal);
            case UndoOutcomeKind.Refused when outcome.LeftPartWay:
                if (LeftPartWay(outcome, keptBefore) is { } stopped) throw stopped;
                return;
            case UndoOutcomeKind.Refused:
                throw new UndoStepRefusedException(outcome.Refusal!, Reason(outcome.Refusal!));
            case UndoOutcomeKind.StoppedByATest:
                // A kill point of a test or the harness, which may fall after
                // the swap: never said in the "Nothing was changed" family
                // (review 1, LOW).
                throw new UndoStepStoppedByATestException();
            case UndoOutcomeKind.AnotherChangeIsUnderWay:
                // Told apart by type (#899 Win-36): each action says its own sentence.
                throw new UndoStepAnotherChangeException(outcome.ListIsBusy);
            default:
                throw new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.CouldNotWrite), "the list of changes could not be written") { TheListHadNoRoom = outcome.NoRoomInTheList };
        }
    }

    /// <summary>
    /// Every planned file as a change the step can name, or null when one
    /// cannot be: no working folder, a path that leads outside it through a
    /// link, a target that is itself a link.
    /// </summary>
    private List<UndoFileChange>? RecordableChanges()
    {
        if (_root is null || !Directory.Exists(Path.Combine(_root, "courses"))) return null;
        var changes = new List<UndoFileChange>();
        foreach (string path in _order)
        {
            if (Same(_before[path], _after[path])) continue;
            if (RelativeOf(path) is not { } relative || !UndoPlaces.StaysInside(_root, relative)) return null;
            if (UndoLinks.Look(PlaceOnDiskNow(path)) is UndoLinks.What.Link or UndoLinks.What.CannotLook) return null;
            changes.Add(new UndoFileChange(relative, _before[path], _after[path]));
        }
        foreach ((string full, _) in _frontPages)
        {
            if (RelativeOf(full) is not { } relative || !UndoPlaces.StaysInside(_root, relative)) return null;
        }
        return changes;
    }


    /// <summary>The trail line, written once what became of the change is known (the mac's <c>UndoTrailHook.couldNotRecord</c>).</summary>
    private void CouldNotRecord(string why, UndoUnrecordedChange change, Action? after = null)
    {
        if (after is not null)
        {
            try { after(); }
            catch (UndoStepLeftPartWayException)
            {
                CouldNotRecord(why, UndoUnrecordedChange.StoppedPartWay);
                throw;
            }
            catch
            {
                CouldNotRecord(why, UndoUnrecordedChange.NothingWasChanged);
                throw;
            }
        }
        _trail?.Invoke(new UndoTrailLine(ActivityTrail.Event.UndoCouldNotRecordAStep, _course, _section,
                                         UndoTrail.CouldNotRecordWords(_maker.ActionKey, why, change)));
    }

    private void RederiveTheFrontPages()
    {
        if (_root is null) return;
        foreach ((string full, long section) in _frontPages)
        {
            if (RelativeOf(full) is not { } relative) continue;
            var op = UndoLineOps.Read(new JsonObject
            {
                ["kind"] = UndoOp.Recompute, ["maintainer"] = UndoOp.SectionFrontPage, ["path"] = relative, ["section"] = section,
            });
            // After the files are in: never a failure of the action (review 1, MEDIUM 4).
            try { _maintainers.Rederive(op, _root); }
            catch (Exception) { }
        }
    }

    /// <summary>An <c>external</c> op as the list records it: its target, and its before and after when set.</summary>
    private static JsonObject ExternalOp(string target, UndoJson? before, UndoJson? after)
    {
        var op = new JsonObject { ["kind"] = UndoOp.External, ["target"] = target };
        if (before is not null) op["before"] = JsonNode.Parse(before.Spelled()!);
        if (after is not null) op["after"] = JsonNode.Parse(after.Spelled()!);
        return op;
    }

    /// <summary>Whether a refusal names an external op's target rather than a place in the working folder.</summary>
    internal static bool NamesAnExternal(UndoRefusal refusal) =>
        refusal.Path is { } named && named.IndexOf(':') > 1 && !Path.IsPathRooted(named);

    /// <summary>
    /// The refusal of a step for a file of its action that is there and could
    /// not be read just now (#1037), found by the caller before the make:
    /// nothing is written, and the words are the step's own for it.
    /// </summary>
    internal UndoStepRefusedException CouldNotReadNow(string fullPath)
    {
        string full = Path.GetFullPath(fullPath);
        var refusal = new UndoRefusal(UndoRefusalKind.CannotTellNow, RelativeOf(full) ?? full);
        return new UndoStepRefusedException(refusal, Reason(refusal));
    }

    /// <summary>
    /// Said for want of permission, of a file that is not a page of the teacher's, here and by <c>AssistWorkspace.ReasonItStopped</c>:
    /// <c>shared-rules.json</c> → <c>undo.savesOfSeveralPages.aFileWithNoPermission</c> (ruling 221.12).
    /// </summary>
    internal const string NoPermissionToChangeAFile = "Plantoir doesn’t have permission to change one of this course’s files.";

    /// <summary>The refusal as a teacher reads it after "Nothing was changed: ".</summary>
    private string Reason(UndoRefusal refusal)
    {
        string file = refusal.Path is { } path ? "“" + Path.GetFileName(path.Replace('/', Path.DirectorySeparatorChar)) + "”" : "a page";
        // A page marked read-only refuses its rename: said as a permission,
        // which is what it is, never as a full disk.
        // An external op's target names no page (#899 Win-26): never looked for on the disk.
        string? refusedPage = refusal.Path is not { } named || NamesAnExternal(refusal) ? null
            : Path.IsPathRooted(named) ? named
            : _root is not null ? UndoDoor.FullPath(_root, named) : null;
        if (refusal.Kind == UndoRefusalKind.CouldNotWrite && refusedPage is not null
            && File.Exists(refusedPage) && File.GetAttributes(refusedPage).HasFlag(FileAttributes.ReadOnly))
            return NoPermissionToChangeAFile;
        return refusal.Kind switch
        {
            UndoRefusalKind.ChangedSince => $"{file} was changed by another program while it was being saved.",
            UndoRefusalKind.FileIsInUse => $"{file} is in use by another program.",
            UndoRefusalKind.CannotTellNow => $"{file} could not be read just now.",
            // Room and permission are one refusal (couldNotWrite): the
            // sentence names both, so a folder denied by its permissions is
            // never told only that the disk may be full (review 1, LOW).
            UndoRefusalKind.CouldNotWrite when refusal.EveryKeptNameTaken =>
                $"nothing could be written beside {file}: every name Plantoir keeps an earlier copy of it under is already taken there.",
            UndoRefusalKind.CouldNotWrite => $"nothing could be written beside {file} (the disk may be full, or Plantoir may not have permission to write there).",
            _ => $"{file} could not be saved.",
        };
    }

    /// <summary>
    /// The part-way exception, with the step to put back or finish. An outside
    /// assistant's list goes with this call, so its step is put back at once,
    /// once, when nothing another program wrote is beside a page: it is then a
    /// refused one (<c>undo.savesOfSeveralPages.whenPuttingBackFails</c>, #1068).
    /// </summary>
    /// <returns>Null when it was a race on the step's one page and the step is made after all (<see cref="SettlesARaceOnItsOnePage"/>).</returns>
    private IOException? LeftPartWay(UndoOutcome outcome, HashSet<string> keptBefore)
    {
        UndoRefusal refusal = outcome.Refusal!;
        var kept = new List<string>();
        foreach (string name in KeptOriginalsNow())
        {
            if (keptBefore.Contains(name)) continue;
            kept.Add(name);
            UndoSwap.HideAKeptFileLeft(name);
        }
        UndoLeftPartWay? left = outcome.Seq is { } seq ? TheStepLeft(seq, kept) : null;
        if (left is not null && SettlesARaceOnItsOnePage && TheOnePageAnotherProgramWroteInto(left) is { } raced
            && left.Settle(UndoSettleWish.EverythingMade) is { } versions)
        {
            RaceOnItsOnePage = new UndoRaceOnOnePage(raced.Path, raced.File,
                versions.Where(version => string.Equals(version.Page, raced.Path, StringComparison.OrdinalIgnoreCase)).Select(version => version.KeptFile).ToList());
            return null;
        }
        if (left is { MayBePutBackSilently: true } && (left.IsOnAListOfItsOwn || _outsideUndoList is not null) && left.Settle(UndoSettleWish.EverythingBack, silently: true) is { })
            return new UndoStepRefusedException(refusal, Reason(refusal));
        return UndoStepLeftPartWayException.Naming(refusal, kept, Reason(refusal), left);
    }

    /// <summary>
    /// The one page the step changes, when what is kept beside it is anything
    /// but what the page held before: another program wrote there
    /// (<c>onePageCases</c>, never read from the refusal's words). Null otherwise.
    /// </summary>
    private (string Path, string File)? TheOnePageAnotherProgramWroteInto(UndoLeftPartWay left)
    {
        if (left.PagesChanged.Count != 1) return null;
        foreach (string file in _order)
        {
            if (RelativeOf(file) is not { } path || SaveThatStopped.IsTheFrontPage(path) || SaveThatStopped.PageName(path) != left.PagesChanged[0]) continue;
            foreach (string kept in left.KeptOriginals)
            {
                if (UndoSwap.PlaceOfStagedName(Path.GetFileName(kept)) is not { } name
                    || !string.Equals(Path.Combine(Path.GetDirectoryName(kept)!, name), file, StringComparison.OrdinalIgnoreCase)) continue;
                if (UndoCurrent.ReadWithoutFollowingALink(kept) is UndoCurrent.Bytes bytes && !Same(bytes.Content, _before[file])) return (path, file);
            }
        }
        return null;
    }

    /// <summary>The step left in flight, as it stands at the stop; null for a step of no course or no folder, which no banner can show.</summary>
    private UndoLeftPartWay? TheStepLeft(long seq, IReadOnlyList<string> kept)
    {
        if (_root is null || _course is null || _door is null) return null;
        var changed = new Dictionary<string, (byte[]? Before, byte[]? After)>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in _order) changed[path] = (_before[path], _after[path]);
        var own = new List<string>();
        var versions = new List<UndoVersionSeen>();
        foreach (string file in _order)
        {
            if (RelativeOf(file) is not { } path) continue;
            foreach (byte[]? content in new[] { _before[file], _after[file] })
                if (content is not null) own.Add(UndoVersionsKept.OwnKey(path, content));
        }
        foreach (string hidden in kept)
        {
            if (UndoSwap.PlaceOfStagedName(Path.GetFileName(hidden)) is not { } name || !IsAPage(name)
                || RelativeOf(Path.Combine(Path.GetDirectoryName(hidden)!, name)) is not { } path
                || UndoCurrent.ReadWithoutFollowingALink(hidden) is not UndoCurrent.Bytes bytes
                || own.Contains(UndoVersionsKept.OwnKey(path, bytes.Content))) continue;
            versions.Add(new UndoVersionSeen(path, UndoCheck.Sha(bytes.Content)));
        }
        var newNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string oldPlace, string newPlace) in _newPlaces)
        {
            // An old name another page of the step takes is that page's, and is not taken away.
            if (_after[oldPlace] is null && RelativeOf(oldPlace) is { } from && RelativeOf(newPlace) is { } to) newNames[from] = to;
        }
        var left = new UndoLeftPartWay(seq, Environment.ProcessId, _root, _course, _section)
        {
            IsOnAListOfItsOwn = _listOfItsOwn is not null,
            KeptOriginals = kept,
            NewNames = newNames,
            MayBePutBackSilently = UndoLeftPartWay.HoldsNothingElse(kept, changed),
            VersionsSeen = versions,
            PlantoirsOwn = own,
            GivenDoor = _door,
            OwnListFolder = _outsideUndoList?.Folder ?? "",
            OnceSettled = _outsideUndoList is { } change ? () => _lists.OutsideUndo.RemoveIfItHasEnded(change) : null,
        };
        return left with { StandingAtTheStop = left.StandingNow() };
    }

    /// <summary>
    /// One kept original, said after a step refused part way:
    /// <c>shared-rules.json</c> → <c>undo.wording.keptBesideIt</c> (pinned by
    /// <c>UndoActionStepTests</c>). <paramref name="place"/> is already quoted.
    /// </summary>
    internal static string KeptSentence(string place, string kept) =>
        $"What {place} held before is kept beside it as the hidden file “{kept}”.";

    /// <summary>Where the plain write puts a planned file: the file a link leads to, or the planned path itself.</summary>
    private static string PlaceWritten(string path)
    {
        try
        {
            return UndoLinks.Look(path) == UndoLinks.What.Link && File.ResolveLinkTarget(path, returnFinalTarget: true) is { } final
                ? final.FullName : path;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return path; }
    }

    /// <summary>
    /// Every kept original (<c>.&lt;name&gt;.plantoir-undo-…-orig</c>) beside a
    /// planned file now, and beside the file a planned link leads to, where
    /// the plain write keeps it (W7a part two, review 1, LOW 5).
    /// </summary>
    private HashSet<string> KeptOriginalsNow()
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var places = new List<string>();
        foreach (string planned in _order)
        {
            places.Add(planned);
            string written = PlaceWritten(planned);
            if (!string.Equals(written, planned, StringComparison.OrdinalIgnoreCase)) places.Add(written);
        }
        foreach (string path in places)
        {
            string? folder = Path.GetDirectoryName(path);
            if (folder is null || !Directory.Exists(folder)) continue;
            string prefix = "." + Path.GetFileName(path) + ".plantoir-undo-";
            try
            {
                foreach (string entry in Directory.EnumerateFiles(folder, prefix + "*"))
                {
                    if (entry.EndsWith("-orig", StringComparison.Ordinal)) found.Add(entry);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        return found;
    }

    /// <summary>
    /// A folder move's two places as its op names them, inside the working
    /// folder, or null when either is not inside it (#899 Win-24): the plan
    /// and an unrecorded move's swap read by the same rule from them.
    /// </summary>
    private (string From, string To)? MovePaths(string fromFull, string toFull) =>
        RelativeOf(fromFull) is { } from && RelativeOf(toFull) is { } to ? (from, to) : null;

    /// <summary>A file's path inside the step's working folder, or null when it is not inside it.</summary>
    internal string? RelativePathOf(string fullPath) => RelativeOf(fullPath);

    /// <summary>The step's working folder (null: made with none); a folder leg's kept folder is in its held place (#1071 D2b).</summary>
    internal string? WorkingFolderPath => _root;

    private string? RelativeOf(string fullPath)
    {
        if (_root is null) return null;
        string relative = Path.GetRelativePath(_root, fullPath);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)) return null;
        return relative.Replace('\\', '/');
    }

    private static bool Same(byte[]? left, byte[]? right) =>
        left is null ? right is null : right is not null && left.AsSpan().SequenceEqual(right);

    /// <summary>
    /// The text as <c>File.ReadAllText</c> reads it, a byte-order mark
    /// (UTF-8, UTF-16, UTF-32) detected and dropped, as <c>Save</c> read the
    /// before it gave today's undo (review 1, MEDIUM 3).
    /// </summary>
    private static string? TextOf(byte[]? bytes)
    {
        if (bytes is null) return null;
        using var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }
}

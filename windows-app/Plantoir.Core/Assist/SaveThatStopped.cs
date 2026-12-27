using System.Diagnostics;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// What a teacher reads when a change of several pages could not be saved and
/// every page was put back (#1068; page four, drawings 25 and 26; the mac's
/// <c>SaveThatStopped</c>): what was not done, that nothing was changed, and
/// the page that stood in the way, with the one program using it when Windows
/// names one, or why, whenever Plantoir knows: a read-only page, a full disk,
/// or another change still being made (rulings 216, 220.1 and 220.2). The section's
/// front page is named as File Explorer shows it, and an assistant, which has no
/// Try Again, is told what to do as well (rulings 221.6 and 221.7). In the contract
/// as <c>shared-rules.json</c> → <c>undo.savesOfSeveralPages</c>. Never a hidden file, never the system's words.
/// </summary>
/// <param name="Title">What was not done; with <see cref="IsForAnotherChange"/>, that change's own sentence, which says why as well.</param>
/// <param name="Row">The page, or null when there is none a teacher can see.</param>
public sealed record SaveThatStopped(string Title, FactsQuestionRow? Row)
{
    // ---- Types ---------------------------------------------------------------------

    /// <summary>The pages a publish or a hide was asked for, as its title names them.</summary>
    /// <param name="What">A whole unit, one page, or the pages ticked or named.</param>
    /// <param name="IsSeveral">"were" rather than "was".</param>
    public sealed record WhatWasAsked(string What, bool IsSeveral)
    {
        /// <summary>Whether <see cref="What"/> is a unit, every class of it (drawing 25b).</summary>
        public bool IsAWholeUnit { get; init; }

        /// <summary>Whether they were asked for in a sheet: one page has its own name either way, and the pages it brings along have not.</summary>
        public bool IsFromASheet { get; init; }

        /// <summary>Whether they were unticked in the question about classes dated later at Deploy, not ticked (ruling 226.1).</summary>
        public bool IsUntickedAtDeploy { get; init; }

        /// <summary>Whether the pages were ticked in a sheet, rather than named to an assistant.</summary>
        public bool IsWhatWasTicked => IsFromASheet || What == PagesYouTicked;
    }

    /// <summary>What was asked for, which decides the title.</summary>
    public abstract record Change
    {
        private Change() { }

        public sealed record Published(WhatWasAsked Asked) : Change;
        public sealed record Hidden(WhatWasAsked Asked) : Change;
        public sealed record Duplicated : Change;
        public sealed record MadeRoom(int Section) : Change;
        public sealed record ReDated(int Section) : Change;
        /// <param name="Count">How many classes were asked for.</param>
        public sealed record Added(int Count) : Change;
        public sealed record MadeReady(string CourseCode, int Section) : Change;
        /// <summary>A course's curriculum connections, from Course Settings (#1070; <c>connectionForms.courseChange.message</c>).</summary>
        public sealed record CurriculumConnections(CurriculumConnectionForm Chosen) : Change;

        public string TitleFor(ClassNoun noun)
        {
            bool meeting = noun == ClassNoun.Meeting;
            return this switch
            {
                Published(var asked) => (asked.IsSeveral ? SeveralPublished : OnePublished).Replace("{what}", asked.What, StringComparison.Ordinal),
                Hidden(var asked) => (asked.IsSeveral ? SeveralHidden : OneHidden).Replace("{what}", asked.What, StringComparison.Ordinal),
                Duplicated => NotDuplicated,
                MadeRoom => RoomNotMade.Replace("{nouns}", meeting ? "meetings" : "classes", StringComparison.Ordinal),
                ReDated => NotReDated.Replace("{nouns}", meeting ? "meetings" : "classes", StringComparison.Ordinal),
                Added(> 1) => SeveralNotAdded.Replace("{nouns}", meeting ? "meetings" : "classes", StringComparison.Ordinal),
                Added => NotAdded.Replace("{noun}", meeting ? "meeting" : "class", StringComparison.Ordinal),
                MadeReady(var course, var section) => NotMadeReady
                    .Replace("{section}", section.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
                    .Replace("{course}", course, StringComparison.Ordinal),
                CurriculumConnections(CurriculumConnectionForm.Folded) => ConnectionsNotFolded,
                CurriculumConnections => ConnectionsNotListed,
                _ => throw new UnreachableException(),
            };
        }

        /// <summary>
        /// What is said in place of the title when another change is still
        /// being made (rulings 220.2 and 223.10), in the course's own word.
        /// </summary>
        /// <param name="course">The course's code as the sidebar shows it.</param>
        public string ForAnotherChange(string course, ClassNoun noun, bool listIsBusy) => this switch
        {
            Published(var asked) => RefusedForAnotherChange.PublishPages(asked.What, course, listIsBusy),
            Hidden(var asked) => RefusedForAnotherChange.HidePages(asked.What, course, listIsBusy),
            Duplicated => RefusedForAnotherChange.DuplicatePage(course, listIsBusy),
            MadeReady(var shownCourse, var section) => RefusedForAnotherChange.GetReadyForTheStartOfTheYear(section, shownCourse, listIsBusy),
            MadeRoom(var section) => RefusedForAnotherChange.MakeRoomForClasses(noun == ClassNoun.Meeting ? "meetings" : "classes", section, course, listIsBusy),
            ReDated(var section) => RefusedForAnotherChange.RedateClasses(noun == ClassNoun.Meeting ? "meetings" : "classes", section, course, listIsBusy),
            Added(var count) => RefusedForAnotherChange.AddClass(noun, count, course, listIsBusy),
            CurriculumConnections => RefusedForAnotherChange.SaveCourseSettings(course, listIsBusy),
            _ => throw new UnreachableException(),
        };
    }

    // ---- The contract's words --------------------------------------------------------

    public const string OnePublished = "{what} was not published.";
    public const string SeveralPublished = "{what} were not published.";
    public const string OneHidden = "{what} was not hidden.";
    public const string SeveralHidden = "{what} were not hidden.";
    public const string PagesYouTicked = "The pages you ticked";
    public const string PagesYouNamed = "The pages you named";
    /// <summary>At Deploy (ruling 226.1).</summary>
    public const string ClassesYouUnticked = "The {nouns} you unticked";
    public const string NotDuplicated = "The page was not duplicated.";
    public const string RoomNotMade = "Room was not made for {nouns}.";
    public const string NotReDated = "The {nouns} were not re-dated.";
    public const string NotAdded = "The {noun} was not added.";
    public const string SeveralNotAdded = "The {nouns} were not added.";
    public const string NotMadeReady = "{course} Section {section} was not made ready for the start of the year.";
    /// <summary><c>connectionForms.courseChange.message.titles.folded</c> (#1070).</summary>
    public const string ConnectionsNotFolded = "The curriculum connections were not folded into a box.";
    /// <summary><c>connectionForms.courseChange.message.titles.listed</c> (#1070).</summary>
    public const string ConnectionsNotListed = "The curriculum connections were not listed in full.";
    /// <summary><c>connectionForms.courseChange.message.wording.pageCouldNotBeRead</c> (ruling 234.6).</summary>
    public const string PageCouldNotBeRead =
        "“{page}” could not be read. The working folder may still be syncing. Wait for it to finish, then choose Try Again.";
    /// <summary><c>connectionForms.courseChange.message.wording.folderCouldNotBeOpened</c> (ruling 238).</summary>
    public const string FolderCouldNotBeOpened =
        "The folder “{folder}” could not be opened. The working folder may still be syncing. Wait for it to finish, then choose Try Again.";
    public const string NothingChanged = "Nothing was changed.";
    /// <summary><c>anAssistantsOtherChanges.openings.writeHowITeach</c>.</summary>
    public const string NothingSaved = "Nothing was saved.";
    public const string InUse = "In use";
    public const string InUseBy = "{page}, by {program}";
    public const string CouldNotBeSaved = "Could not be saved";
    public const string FrontPage = "Front page";
    /// <summary><c>aFullDisk.sentences.windows</c> (ruling 220.1).</summary>
    public const string TheDiskIsFull = "Your PC’s disk is full. Make some room, then choose Try Again.";
    /// <summary><c>aFullDisk.asAnAssistant.windows</c> (ruling 221.7).</summary>
    public const string TheDiskIsFullAskAgain = "Your PC’s disk is full. Make some room, then ask again.";
    /// <summary><c>aPageLockedOrReadOnly.theFrontPage.readOnly.windows</c> (ruling 221.6).</summary>
    public const string TheFrontPageIsReadOnly = "The section’s front page is read-only. " + TheFrontPageIsReadOnlySteps;
    /// <summary>How to put the front page right, for <see cref="FrontPageStillShows"/> too.</summary>
    public const string TheFrontPageIsReadOnlySteps =
        "To change that, right-click “index” in the section’s folder in File Explorer, choose Properties, and clear the Read-only checkbox. Then choose Try Again.";
    /// <summary><c>aPageLockedOrReadOnly.asAnAssistant.theFrontPage.readOnly.windows</c>.</summary>
    public const string TheFrontPageIsReadOnlyAskAgain = "The section’s front page is read-only. " + TheFrontPageIsReadOnlyStepsAskAgain;
    /// <summary>The same steps for an assistant, which has no Try Again.</summary>
    public const string TheFrontPageIsReadOnlyStepsAskAgain =
        "To change that, right-click “index” in the section’s folder in File Explorer, choose Properties, and clear the Read-only checkbox. Then ask again.";
    /// <summary><c>aPageLockedOrReadOnly.asAnAssistant.aPage.readOnly.windows</c>.</summary>
    public const string APageIsReadOnlyAskAgain =
        "“{page}” is read-only. To change that, right-click it in File Explorer, choose Properties, and clear the Read-only checkbox. Then ask again.";
    public const string CancelButton = "Cancel";
    public const string TryAgainButton = "Try Again";

    // ---- Stored properties -----------------------------------------------------------

    /// <summary>The page itself has the Read-only attribute (ruling 216).</summary>
    public bool PageIsReadOnly { get; init; }

    /// <summary>The page is the section's own front page, told from its place: a teacher may have a page really called Front page (ruling 221.6).</summary>
    public bool PageIsTheFrontPage { get; init; }

    /// <summary>The disk was full, at the page or at the Undo list, which is written before any page: then there is no row (ruling 220.1).</summary>
    public bool DiskIsFull { get; init; }

    /// <summary>
    /// What is said of a page that could not be read, or a folder that could
    /// not be opened, before anything was written (#1070). Course Settings'
    /// alone: it never travels to a window from the menu's server.
    /// </summary>
    public string? WhatCouldNotBeRead { get; init; }

    /// <summary>
    /// Another change was still being made (ruling 220.2): <see cref="Title"/>
    /// and <see cref="RefusedForAnotherChange.WaitAMoment"/> are then the
    /// whole of it, and "Nothing was changed." is not said.
    /// </summary>
    public bool IsForAnotherChange { get; init; }

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>For a full disk, for a read-only page, and for what could not be read, what it is and how to put it right: the sheet says it in place of the row, and its last words are the sheet's Try Again. Null otherwise.</summary>
    public string? HowToPutItRight => WhatCouldNotBeRead is { } notRead ? notRead
        : DiskIsFull ? TheDiskIsFull
        : !PageIsReadOnly || Row is null ? null
        : PageIsTheFrontPage ? TheFrontPageIsReadOnly : AssistWording.RollOverPageReadOnlyOnWindows(Row.Value);

    /// <summary>The same reason for an assistant, which has no Try Again (ruling 221.7): sentences of their own, ending "ask again".</summary>
    public string? HowToPutItRightAndAskAgain => DiskIsFull ? TheDiskIsFullAskAgain
        : !PageIsReadOnly || Row is null ? null
        : PageIsTheFrontPage ? TheFrontPageIsReadOnlyAskAgain : APageIsReadOnlyAskAgain.Replace("{page}", Row.Value, StringComparison.Ordinal);

    /// <summary>The same facts for an assistant, which has no sheet.</summary>
    public string AsSentences => IsForAnotherChange ? RefusedForAnotherChange.Said(Title)
        : HowToPutItRightAndAskAgain is { } whatToDo ? $"{Title} {NothingChanged} {whatToDo}"
        : Row is null ? $"{Title} {NothingChanged}" : $"{Title} {NothingChanged} {Row.Label}: {Row.Value}.";

    /// <summary>The same as the standard sheet.</summary>
    public FactsQuestion AsQuestion => IsForAnotherChange
        ? new(Title, RefusedForAnotherChange.WaitAMoment, [], TryAgainButton, CancelButton)
        : HowToPutItRight is { } howToPutItRight
        ? new(Title, NothingChanged + "\n\n" + howToPutItRight, [], TryAgainButton, CancelButton)
        : new(Title, NothingChanged, Row is null ? [] : [Row], TryAgainButton, CancelButton);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// What to say for <paramref name="error"/>; null when this is not a
    /// change whose every page was put back: a step left part way or not
    /// finished, and any error that is not the door's, keep their own sentences.
    /// </summary>
    /// <param name="course">The course's code as the sidebar shows it.</param>
    /// <param name="folder">The working folder a step's path is counted from.</param>
    /// <param name="programs">Who holds a file; Windows' own answer when null.</param>
    internal static SaveThatStopped? For(Exception error, Change change, ClassNoun noun, string course, string folder, IProgramUsingAFile? programs = null)
    {
        // Told by its type, never by its text: a busy list names no course.
        if (error is UndoStepAnotherChangeException another)
        {
            return SaidForAnotherChange(change, noun, course, another.ListIsBusy);
        }
        if (error is CurriculumPageNotReadException notRead)
        {
            string page = PageName(Path.GetRelativePath(folder, notRead.Page)) ?? Path.GetFileNameWithoutExtension(notRead.Page);
            return new SaveThatStopped(change.TitleFor(noun), null) { WhatCouldNotBeRead = PageCouldNotBeRead.Replace("{page}", page, StringComparison.Ordinal) };
        }
        if (error is CurriculumFolderNotOpenedException notOpened)
        {
            string notOpenedName = Path.GetFileName(Path.TrimEndingDirectorySeparator(notOpened.Folder));
            return new SaveThatStopped(change.TitleFor(noun), null) { WhatCouldNotBeRead = FolderCouldNotBeOpened.Replace("{folder}", notOpenedName, StringComparison.Ordinal) };
        }
        if (error is not UndoStepRefusedException refused) return null;
        string path = refused.Refusal.Path ?? "";
        string full = SavePatience.FullPath(folder, path);
        string? program = null;
        // Asked only about a page that will be named, and only when a program
        // can be what stopped it.
        if (PageName(path) is not null && refused.Refusal.Kind is UndoRefusalKind.FileIsInUse or UndoRefusalKind.CannotTellNow)
        {
            program = (programs ?? ProgramUsingAFileByRestartManager.ForTheApp).WhoHolds(full).Name;
        }
        return Described(change.TitleFor(noun), refused, folder, program);
    }

    /// <summary>
    /// What an assistant's Roll Over, curriculum mentions and How I Teach say
    /// after their opening when a full disk, or a page of the teacher's that is
    /// read-only, stopped them with nothing written (<c>anAssistantsOtherChanges</c>,
    /// rulings 222.1 and 222.15); null for anything else, which keeps its own words.
    /// </summary>
    /// <param name="folder">The working folder a step's path is counted from.</param>
    internal static string? WhatToDoAndAskAgain(Exception error, string folder) =>
        error is UndoStepRefusedException refused and not UndoStepAnotherChangeException
            ? Described("", refused, folder, program: null).HowToPutItRightAndAskAgain
            : null;

    /// <summary>The facts of a refused step: the page, and why when Plantoir knows.</summary>
    private static SaveThatStopped Described(string title, UndoStepRefusedException refused, string folder, string? program)
    {
        string path = refused.Refusal.Path ?? "";
        return new SaveThatStopped(title, RowFor(path, program))
        {
            PageIsReadOnly = PageName(path) is not null && UndoSwap.IsRefusedForBeingReadOnly(refused.Refusal, SavePatience.FullPath(folder, path)),
            PageIsTheFrontPage = IsTheFrontPage(path),
            DiskIsFull = refused.IsForAFullDisk,
        };
    }

    /// <summary>A change not begun, or not made, because another change is still being made.</summary>
    internal static SaveThatStopped SaidForAnotherChange(Change change, ClassNoun noun, string course, bool listIsBusy) =>
        new(change.ForAnotherChange(course, noun, listIsBusy), null) { IsForAnotherChange = true };

    /// <summary>The row for the page at a step's path; null for anything a teacher does not see as a page.</summary>
    internal static FactsQuestionRow? RowFor(string path, string? program)
    {
        if (PageName(path) is not { } page) return null;
        return program is null
            ? new FactsQuestionRow(CouldNotBeSaved, page)
            : new FactsQuestionRow(InUse, InUseBy.Replace("{program}", program, StringComparison.Ordinal).Replace("{page}", page, StringComparison.Ordinal));
    }

    /// <summary>A page as Obsidian shows it, without <c>.md</c>; null for any other file and for a page in a hidden folder.</summary>
    internal static string? PageName(string path)
    {
        string[] parts = PartsOf(path);
        if (parts.Length == 0 || !parts[^1].EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return null;
        foreach (string part in parts)
        {
            if (part.StartsWith('.')) return null;
        }
        return IsTheFrontPage(path) ? FrontPage : parts[^1][..^3];
    }

    /// <summary>Whether a step's path is a section's own front page.</summary>
    internal static bool IsTheFrontPage(string path)
    {
        string[] parts = PartsOf(path);
        return parts.Length > 1 && parts[^1] == "index.md" && IsASectionFolder(parts[^2]);
    }

    private static string[] PartsOf(string path) => path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);

    private static bool IsASectionFolder(string name) =>
        name.StartsWith("section", StringComparison.Ordinal)
        && int.TryParse(name["section".Length..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _);

    /// <summary>
    /// The pages asked for, as the title names them: one page by its own name,
    /// a whole unit by its own, and otherwise the pages ticked or named, or the
    /// classes unticked at Deploy.
    /// </summary>
    /// <param name="pages">The pages asked for, by path from the course folder.</param>
    /// <param name="classes">Every class page of the section, by the same path, with its unit; null where the name carries none.</param>
    internal static WhatWasAsked WhatWasAskedFor(IReadOnlyCollection<string> pages, IReadOnlyDictionary<string, int?> classes,
                                                 string unitWord, bool fromASheet, bool untickedAtDeploy = false, ClassNoun noun = ClassNoun.Class)
    {
        var asked = new HashSet<string>(pages, StringComparer.OrdinalIgnoreCase);
        if (asked.Count == 1)
            return new WhatWasAsked(Path.GetFileNameWithoutExtension(asked.First()), false) { IsFromASheet = fromASheet, IsUntickedAtDeploy = untickedAtDeploy };
        if (TheWholeUnit(asked, classes) is { } unit)
            return new WhatWasAsked($"{unitWord} {unit.ToString(System.Globalization.CultureInfo.InvariantCulture)}", false) { IsAWholeUnit = true, IsFromASheet = fromASheet };
        if (untickedAtDeploy)
        {
            string unticked = ClassesYouUnticked.Replace("{nouns}", noun == ClassNoun.Meeting ? "meetings" : "classes", StringComparison.Ordinal);
            return new WhatWasAsked(unticked, true) { IsFromASheet = fromASheet, IsUntickedAtDeploy = true };
        }
        return new WhatWasAsked(fromASheet ? PagesYouTicked : PagesYouNamed, true) { IsFromASheet = fromASheet };
    }

    /// <summary>The unit a class page's name carries; null in a numbered course, which has none (every page of it reads as unit 1).</summary>
    internal static int? UnitOf(ClassPageNaming naming, string title) => naming.IsNumbered ? null : naming.Parse(title)?.Unit;

    /// <summary>The one unit whose classes are exactly the pages asked for.</summary>
    private static int? TheWholeUnit(HashSet<string> asked, IReadOnlyDictionary<string, int?> classes)
    {
        int? unitAsked = null;
        int classesAsked = 0;
        foreach ((string page, int? unit) in classes)
        {
            if (!asked.Contains(page)) continue;
            if (unit is null || (unitAsked is not null && unitAsked != unit)) return null;
            unitAsked = unit;
            classesAsked++;
        }
        if (unitAsked is null || classesAsked != asked.Count) return null;
        foreach ((string page, int? unit) in classes)
        {
            if (unit == unitAsked && !asked.Contains(page)) return null;
        }
        return unitAsked;
    }

    // ---- From the menu's server to the window ------------------------------------------

    /// <summary>As it travels in <c>_meta</c> (<see cref="AssistToolAnswer.SaveStoppedKey"/>).</summary>
    public JsonObject ToJson()
    {
        var sent = new JsonObject { ["title"] = Title };
        if (Row is not null)
        {
            sent["label"] = Row.Label;
            sent["value"] = Row.Value;
            if (PageIsTheFrontPage) sent[FrontPageKey] = true;
        }
        // Beside the row or without one: a full disk usually has no page to name.
        if (IsForAnotherChange) sent["cause"] = AnotherChangeCause;
        else if (DiskIsFull) sent["cause"] = DiskIsFullCause;
        else if (PageIsReadOnly) sent["cause"] = ReadOnlyCause;
        return sent;
    }

    /// <summary>Back out of a <c>_meta</c> value; null when missing or not this shape, and the text is then shown.</summary>
    public static SaveThatStopped? FromJson(JsonNode? node)
    {
        if (node is not JsonObject sent || TextOf(sent["title"]) is not { } title) return null;
        FactsQuestionRow? row = TextOf(sent["label"]) is { } label && TextOf(sent["value"]) is { } value ? new FactsQuestionRow(label, value) : null;
        string? cause = TextOf(sent["cause"]);
        return new SaveThatStopped(title, row)
        {
            PageIsReadOnly = row is not null && cause == ReadOnlyCause,
            PageIsTheFrontPage = row is not null && sent[FrontPageKey] is JsonValue isIt && isIt.TryGetValue(out bool isTheFrontPage) && isTheFrontPage,
            DiskIsFull = cause == DiskIsFullCause,
            IsForAnotherChange = cause == AnotherChangeCause,
        };
    }

    /// <summary><see cref="PageIsTheFrontPage"/> as <c>_meta</c> spells it: sent only when true.</summary>
    private const string FrontPageKey = "isTheFrontPage";

    /// <summary><see cref="PageIsReadOnly"/> as <c>_meta</c> and the contract spell it.</summary>
    private const string ReadOnlyCause = "readOnly";

    /// <summary><see cref="DiskIsFull"/> as <c>_meta</c> spells it.</summary>
    private const string DiskIsFullCause = "diskIsFull";

    /// <summary><see cref="IsForAnotherChange"/> as <c>_meta</c> spells it.</summary>
    private const string AnotherChangeCause = "anotherChange";

    private static string? TextOf(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;
}

/// <summary>
/// How long a refused step is made again by itself before the teacher is told
/// (<c>undo.savesOfSeveralPages.retry</c>).
/// </summary>
internal sealed record SavePatience(TimeSpan TryFor, TimeSpan Between)
{
    internal static readonly SavePatience AFewSeconds = new(TimeSpan.FromSeconds(3), TimeSpan.FromMilliseconds(250));

    /// <summary>
    /// Runs <paramref name="make"/>, the whole step, again for a few seconds
    /// when a page could not be saved. A refused step has put every page back,
    /// so each try begins from the teacher's own pages, and the door checks
    /// each of them again. Never on the window's thread. The pause is the
    /// point here: another program lets go of a page when it is done. A step
    /// left part way is put back in the same way before anything is said, and
    /// is then a refused one; when it cannot be, or another program's version
    /// of a page is beside it, it stays left part way
    /// (<c>whenPuttingBackFails</c>).
    /// </summary>
    /// <param name="folder">The working folder a step's path is counted from.</param>
    internal void Make(Action make, string folder = "")
    {
        var since = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                make();
                return;
            }
            // A list held by another change was waited for already, as on the mac.
            catch (UndoStepRefusedException refused) when (refused is not UndoStepAnotherChangeException
                                                           && MayPassByItself(refused.Refusal, folder) && since.Elapsed < TryFor)
            {
                Thread.Sleep(Between);   // timed: the pace of tries at a file another program holds
            }
            catch (UndoStepLeftPartWayException partWay)
            {
                if (!EverythingIsPutBack(partWay.Left, since, out UndoLeftPartWay? stillToTell))
                    throw (stillToTell is null ? partWay : partWay.About(stillToTell)).AfterItsTries();
                if (!MayPassByItself(partWay.Refusal, folder) || since.Elapsed >= TryFor)
                    throw new UndoStepRefusedException(partWay.Refusal, partWay.Reason);
                Thread.Sleep(Between);   // timed: the pace of tries at a file another program holds
            }
        }
    }

    /// <summary>
    /// Puts back what this very step left part way, trying once at least and
    /// then until the time is up. False when it could not be, or may not be
    /// without telling the teacher.
    /// </summary>
    /// <param name="stillToTell">The step with a version another program wrote of a page as this put it back: closed, and still to be told (ruling 223.9).</param>
    private bool EverythingIsPutBack(UndoLeftPartWay? left, Stopwatch since, out UndoLeftPartWay? stillToTell)
    {
        stillToTell = null;
        if (left is not { IsOnAListOfItsOwn: false, MayBePutBackSilently: true }) return false;
        IReadOnlyList<UndoKeptVersion>? versions;
        while ((versions = left.Settle(UndoSettleWish.EverythingBack, silently: true)) is null)
        {
            if (since.Elapsed >= TryFor) return false;
            Thread.Sleep(Between);   // timed: the pace of tries at a file another program holds
        }
        if (versions.Count == 0) return true;
        stillToTell = left.ToTellOf(versions);
        return false;
    }

    /// <summary>Whether the same step may go in a moment later.</summary>
    internal static bool MayPassByItself(UndoRefusal refusal, string folder = "") => refusal.Kind switch
    {
        UndoRefusalKind.FileIsInUse or UndoRefusalKind.CannotTellNow => true,
        // With no path it is the list that could not be written; a deploy set
        // for later is no page, and its caller goes on without it.
        UndoRefusalKind.CouldNotWrite => !refusal.DiskIsFull && !refusal.EveryKeptNameTaken && refusal.Path is { } path
                                         && !path.StartsWith(UndoScheduledDeployPlaces.Family, StringComparison.Ordinal)
                                         && !UndoSwap.IsRefusedForBeingReadOnly(refusal, FullPath(folder, path)),
        _ => false,
    };

    /// <summary>A step's path, whole.</summary>
    internal static string FullPath(string folder, string path) => Path.IsPathRooted(path) ? path : UndoDoor.FullPath(folder, path);
}

using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// The Section menu's voice on the server (#489, the mac's #457 batch B):
/// each sentence a menu path can meet that speaks as a conversation — "I",
/// "ask again", "Undo that" — is chosen here by <see cref="SpeaksFromTheMenu"/>.
/// The conversation's sentences, and every byte the model reads, are unchanged.
/// </summary>
public sealed partial class AssistWorkspace
{
    /// <summary>Pages whose settings could not be added to, in the voice of whoever asked.</summary>
    internal string SettingsCannotBeAddedTo(IReadOnlyList<string> pages) => SpeaksFromTheMenu
        ? AssistWording.PagesWhoseSettingsCannotBeAddedToFromTheMenu(pages)
        : AssistWording.PagesWhoseSettingsCannotBeAddedTo(pages);

    /// <summary>Pages a re-date or make-room could not give their new dates, in the voice of whoever asked.</summary>
    internal string NewDatesCouldNotBeSet(IReadOnlyList<string> pages) => SpeaksFromTheMenu
        ? AssistWording.PagesWhoseNewDatesCouldNotBeSetFromTheMenu(pages)
        : AssistWording.PagesWhoseNewDatesCouldNotBeSet(pages);

    /// <summary>Pages a make-room could not finish, in the voice of whoever asked.</summary>
    internal string ChangeCouldNotFinish(IReadOnlyList<string> pages) => SpeaksFromTheMenu
        ? AssistWording.PagesAChangeCouldNotFinishFromTheMenu(pages)
        : AssistWording.PagesAChangeCouldNotFinish(pages);

    /// <summary>
    /// Every name given matched no page. The menu sends each page by its
    /// folder AND name (<c>section1/All Classes/Unit 2, Day 5</c>), so the
    /// teacher is told the name they ticked — the part after the last slash —
    /// and the menu's sentence says the list may be out of date rather than
    /// "check the name and ask again".
    /// </summary>
    internal string NoPageNamed(string course, int section, IReadOnlyList<string> unknownNames)
    {
        string sectionText = section.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!SpeaksFromTheMenu)
            return unknownNames.Count == 1
                ? AssistWording.NoPageCalled(course, sectionText, unknownNames[0])
                : AssistWording.NoPagesCalled(course, sectionText, AssistWording.ListingEither(unknownNames));
        var titles = unknownNames.Select(LastPartOfAName).ToList();
        return titles.Count == 1
            ? AssistWording.NoPageCalledFromTheMenu(titles[0], course, sectionText)
            : AssistWording.NoPagesCalledFromTheMenu(PublishPlan.Listing(titles), course, sectionText);
    }

    /// <summary>
    /// A page plan as the menu's table (#548): the Folder cell is the page's
    /// folder from the course folder, the COURSE CODE for a page at its root
    /// (the mac's <c>StartOfYearPageNaming.folder</c>), and the noun is the
    /// course's. Sent only by the menu's server — see
    /// <see cref="AssistToolAnswer.PlanTableKey"/>.
    /// </summary>
    public PlanTable Tabulate(PublishPlan plan)
    {
        var course = Course(plan.CourseCode);
        return plan.Tabulate(page => FolderOf(course, page), course.Configuration.ClassNoun);
    }

    /// <summary>"section1/All Classes/Unit 2, Day 5" → "Unit 2, Day 5".</summary>
    internal static string LastPartOfAName(string name)
    {
        string forward = name.Replace('\\', '/');
        int slash = forward.LastIndexOf('/');
        return slash >= 0 ? forward[(slash + 1)..] : forward;
    }

    // ---- What the menu's dialogs offer (#489) ------------------------------

    /// <summary>One page a teacher may tick in Publish Pages… or Hide Pages….</summary>
    /// <param name="Name">What the call sends: its place in the course, <c>section1/All Classes/Unit 2, Day 3</c>.</param>
    /// <param name="Title">What the teacher reads.</param>
    /// <param name="Folder">Its folder in the course, to tell apart two pages of one title.</param>
    public sealed record MenuPage(string Name, string Title, string Folder, bool IsClass, DateOnly? Date);

    /// <summary>What Publish Pages… or Hide Pages… opens with (#900).</summary>
    /// <param name="Offered">The pages to tick: hidden ones to publish, or visible ones to hide.</param>
    /// <param name="Classes">EVERY class page of the section, offered or not, which the current unit is judged by (<c>class-planning.json</c> → <c>pagesToTick.whenTheSheetOpens</c>).</param>
    public sealed record MenuPages(IReadOnlyList<MenuPage> Offered, IReadOnlyList<MenuPage> Classes);

    /// <summary>
    /// The pages Publish Pages… (hidden ones) or Hide Pages… (visible ones)
    /// offers for a section: classes first, by date then title, then the rest
    /// by folder then title — never the How I Teach page. A page whose flag
    /// cannot be read is offered to Publish Pages… too: publishing it writes
    /// the flag out in full, which is how such a page is mended (the mac's
    /// <c>SectionVerbSheetModel.rows</c>). With them, every class page of the
    /// section. Read in-process, changing nothing.
    /// </summary>
    /// <remarks>
    /// Each file is read ONCE and nothing is planned: the plan is made after
    /// Continue, for the pages ticked. A page neither offered nor a class gets
    /// no row, as on the mac, which reads its pages as the sheet opens too.
    /// </remarks>
    public MenuPages PagesToTick(string courseCode, int section, bool publishing)
    {
        var course = Course(courseCode);
        int number = Section(course, section);
        var classes = new List<MenuPage>();
        var others = new List<MenuPage>();
        var everyClass = new List<MenuPage>();
        foreach (string page in PagePaths.MarkdownPages(course.DirectoryPath, number).Where(p => ListsAsAPage(course, p)))
        {
            string? text;
            try { text = PageToRewrite.TextAt(page); } catch { continue; }
            if (text is null) continue; // not UTF-8: ticking it would change nothing (#1187)
            bool visible = !PageFrontmatter.IsDraft(text, number);
            bool certain = PageFrontmatter.Visibility(text, number) != PageVisibility.CannotTell;
            bool offered = publishing ? (!visible || !certain) : visible;
            bool isClass = IsAClassPage(course, number, page);
            if (!offered && !isClass) continue;
            string name = SectionVerbs.PageName(course.DirectoryPath, page);
            int slash = name.LastIndexOf('/');
            var row = new MenuPage(name, PagePaths.DisplayTitle(page, text), slash > 0 ? name[..slash] : "", isClass,
                                   PageFrontmatter.CreatedOn(text, number, PagePaths.IsSectionLocal(course.DirectoryPath, page)));
            if (row.IsClass) everyClass.Add(row);
            if (offered) (row.IsClass ? classes : others).Add(row);
        }
        var orderedClasses = classes
            .OrderBy(row => row.Date is null)
            .ThenBy(row => row.Date ?? default)
            .ThenBy(row => row.Title, StringComparer.OrdinalIgnoreCase);
        var orderedOthers = others
            .OrderBy(row => row.Folder, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Title, StringComparer.OrdinalIgnoreCase);
        return new MenuPages(orderedClasses.Concat(orderedOthers).ToList(), everyClass);
    }

    /// <summary>A class Make Room for Classes… can make room in front of.</summary>
    public sealed record MenuClass(string Title, int Unit, int Day);

    /// <summary>The section's class pages the course's naming can read, in unit and day order.</summary>
    public IReadOnlyList<MenuClass> ClassesToMakeRoomBefore(string courseCode, int section)
    {
        var course = Course(courseCode);
        int number = Section(course, section);
        var naming = course.Configuration.Naming;
        var found = new List<MenuClass>();
        foreach (string page in ClassPages(course, number))
        {
            string title = Path.GetFileNameWithoutExtension(page);
            if (naming.Parse(title) is { } position) found.Add(new MenuClass(title, position.Unit, position.Day));
        }
        return found.OrderBy(row => row.Unit).ThenBy(row => row.Day).ToList();
    }

    // ---- What the menu's server tells the window after a call (#489) ----

    /// <summary>
    /// The <c>_meta</c> key carrying how many changes this server's undo list
    /// holds after the call — so the window's trail line can say whether a menu
    /// item "carried out" a change or "changed nothing" without parsing a
    /// sentence. Sent by the menu's server only.
    /// </summary>
    public const string ChangesToUndoKey = "plantoir.app/changesToUndo";

    /// <summary>
    /// The <c>_meta</c> key saying whether the call CHANGED anything — sent by
    /// the menu's server only, beside <see cref="ChangesToUndoKey"/>, so the
    /// window's "ran from a menu" line says "carried out" or "changed nothing"
    /// from a fact the server knows rather than from the undo list's depth.
    /// </summary>
    /// <remarks>
    /// The depth alone was wrong twice over (2B's implementation review, M1):
    /// Make Room for Classes records NO undo entry on purpose (see
    /// <c>ApplyInsertClasses</c>), so a room really made read as "changed
    /// nothing"; and the list keeps at most twenty, so from the twenty-first
    /// change on the depth stays at twenty and every change read the same way.
    /// A call changed something when the top of the undo list is a different
    /// entry afterwards — a new one, however deep the list, or one taken back —
    /// or when a change that keeps no undo entry said it wrote something.
    /// </remarks>
    public const string ChangedKey = "plantoir.app/changed";

    /// <summary>One change's alone: set, read and cleared inside its turn in plantoir-mcp, never by a call that takes none (#1096).</summary>
    private bool _changedWithNoUndoEntry;

    /// <summary>The turn the running call has (#1096), set by plantoir-mcp in the call's own flow; null in the app and for a call that takes none.</summary>
    public AssistTurn? TurnOfTheCall
    {
        get => _turnOfTheCallHere.Value;
        set => _turnOfTheCallHere.Value = value;
    }

    private readonly AsyncLocal<AssistTurn?> _turnOfTheCallHere = new();

    /// <summary>
    /// A call wrote something that leaves no NEW undo entry, so the menu's
    /// trail line ends "carried out" (or, for an undo, "took part of the last
    /// change back") rather than "changed nothing" (#489 M1; #550, the mac's
    /// #531). Five paths say so: Make Room for Classes when it wrote anything
    /// (it keeps no entry on purpose), a partial undo (its entry stays on the
    /// list), and a publish or hide — page list or whole unit — or a re-date
    /// that stopped part way after writing (the recording is abandoned).
    /// Public because <c>undo_last_change</c>, in plantoir-mcp, notes the
    /// partial undo.
    /// </summary>
    public void NoteAChangeWithNoUndoEntry() => _changedWithNoUndoEntry = true;

    /// <summary>
    /// Why a write failed, in a teacher's words: a permission said plainly,
    /// anything else as the system put it — what a publish that stopped part
    /// way has said since #165.
    /// </summary>
    internal static string ReasonItStopped(Exception error) => error is UnauthorizedAccessException
        ? UndoActionStep.NoPermissionToChangeAFile
        : error.Message;

    /// <summary>
    /// A change whose FIRST write failed: nothing was changed — the mac's
    /// "Nothing was changed: {error}" (#550). In no contract on either side.
    /// </summary>
    internal static string NothingWasChanged(Exception error) => NothingWasChanged(ReasonItStopped(error));

    /// <summary>"Nothing was changed: " followed by <paramref name="sentence"/>, unchanged (its blank lines kept).</summary>
    internal static string NothingWasChanged(string sentence) => "Nothing was changed: " + sentence;

    /// <summary>
    /// A copy whose new page could not be made: nothing was created — the
    /// mac's "Nothing was created: {error}" (its <c>saidWhenTheStepStopped</c>
    /// with <c>nothing:</c>), the reason said as <see cref="ReasonItStopped"/>
    /// says it, so a permission is plain words and never a .NET message
    /// (#1027's review, low 3). In no contract on either side, as
    /// <see cref="NothingWasChanged"/> is not.
    /// </summary>
    internal static string NothingWasCreated(Exception error) => "Nothing was created: " + ReasonItStopped(error);

    /// <summary>
    /// A publish, hide or re-date that failed while writing (#550). After a
    /// write it is noted as a change with no undo entry and the caller
    /// rethrows, so the part-way sentence is said; before any write it is
    /// refused as <see cref="NothingWasChanged"/>, since "Only part of … was
    /// changed" would be false.
    /// </summary>
    internal void StoppedWhileWriting(bool wrote, Exception error)
    {
        if (!wrote) throw new AssistRefusal(NothingWasChanged(error));
        NoteAChangeWithNoUndoEntry();
    }

    /// <summary>
    /// What a converted action says when its ONE step fails (#899 W7b1,
    /// review 1, MEDIUM 2; the mac's <c>saidWhenTheStepStopped</c>): "Nothing
    /// was changed" when the door wrote nothing; when it left a file holding
    /// the new content with its earlier content kept beside it, the part-way
    /// sentence (<see cref="StoppedPartWay"/>), which names each kept file.
    /// Always an <see cref="AssistRefusal"/>, so every caller answers it and
    /// none says "That couldn’t be read".
    /// </summary>
    internal AssistRefusal RefusalForAStepThatStopped(Exception error, string what, int section)
    {
        if (error is not UndoStepLeftPartWayException) return RefusalWithNothingChanged(error);
        NoteAChangeWithNoUndoEntry();
        return new AssistRefusal(StoppedPartWay(what, error, section));
    }

    /// <summary>The same for words that name classes: the model's the class form, the teacher's in the course's own noun (#1031).</summary>
    internal AssistRefusal RefusalForAStepThatStopped(Exception error, PartWayWhat what, ClassNoun noun, int section)
    {
        if (error is not UndoStepLeftPartWayException) return RefusalWithNothingChanged(error);
        NoteAChangeWithNoUndoEntry();
        return PartWayRefusal(what, error, noun, section);
    }

    /// <summary>The part-way sentence as a refusal, in both copies (#1031).</summary>
    public AssistRefusal PartWayRefusal(PartWayWhat what, Exception error, ClassNoun noun, int section)
    {
        string forTheModel = StoppedPartWay(AssistWording.PartWay(what, ClassNoun.Class), error, section);
        string forTheTeacher = StoppedPartWay(AssistWording.PartWay(what, noun), error, section);
        return new AssistRefusal(forTheModel, forTheTeacher);
    }

    /// <summary>
    /// The refusal of a change of several pages whose ONE step did not go in
    /// (#1068; the mac's <c>refusedWhenTheSaveStopped</c>): what was not done,
    /// that nothing was changed, and the page in the way or why, which the menu's
    /// sheet shows with Try Again. The model reads the class form, the teacher
    /// the course's own word. Anything else keeps <see cref="RefusalForAStepThatStopped"/>'s.
    /// </summary>
    internal AssistRefusal RefusalForASaveThatStopped(Exception error, SaveThatStopped.Change change, string what, Course course, int section) =>
        RefusalForASaveThatStopped(error, change, course) ?? RefusalForAStepThatStopped(error, what, section);

    /// <summary>
    /// The refusal of a change with its own words for a stop part of the way
    /// (ruling 223.8: Duplicate, Make Room, Re-date Classes, Add Class): every
    /// page put back, only some of it made, or stopped before the step.
    /// </summary>
    internal AssistRefusal RefusalForAChangeThatStopped(Exception error, SaveThatStopped.Change change, Course course) =>
        RefusalForASaveThatStopped(error, change, course)
        ?? RefusalForAChangeLeftPartWay(error, change, course.Configuration.ClassNoun)
        ?? RefusalWithNothingChanged(error);

    /// <summary>
    /// "Nothing was changed" and why: the same words to the teacher and the
    /// model, except where the reason names class dates (#1031).
    /// </summary>
    private static AssistRefusal RefusalWithNothingChanged(Exception error) =>
        new(NothingWasChanged(error), error is ClassDatesNotReadException unread ? NothingWasChanged(unread.ForTheTeacher) : null);

    /// <summary>The refusal naming the page in the way, or null when what stopped it is anything else.</summary>
    private AssistRefusal? RefusalForASaveThatStopped(Exception error, SaveThatStopped.Change change, Course course)
    {
        if (SaveThatStopped.For(error, change, course.Configuration.ClassNoun, ReferenceCourse.ShownCode(course), _folder, ProgramsOfATest) is not { } stopped)
            return null;
        // Saved before the other change finished, so it does not hold it: Try Again saves a new one in its place.
        if (stopped.IsForAnotherChange) TheStoppedCopyMissesAChange();
        string titleForTheModel = error is UndoStepAnotherChangeException another
            ? change.ForAnotherChange(ReferenceCourse.ShownCode(course), ClassNoun.Class, another.ListIsBusy)
            : change.TitleFor(ClassNoun.Class);
        string forTheModel = (stopped with { Title = titleForTheModel }).AsSentences;
        return new AssistRefusal(forTheModel, stopped.AsSentences) { SaveStopped = stopped };
    }

    /// <summary>
    /// The refusal of a change only some of which was made, and which Plantoir
    /// could not put back (#1068, <c>whenPuttingBackFails</c>): its title alone
    /// when the step cannot be found again to be put right (<c>saidForNote</c>).
    /// The model reads the class form. Null for any other error.
    /// </summary>
    internal AssistRefusal? RefusalForAChangeLeftPartWay(Exception error, SaveThatStopped.Change change, ClassNoun noun)
    {
        if (!ChangeLeftPartWay.IsSomeOfItMade(error)) return null;
        NoteAChangeWithNoUndoEntry();
        return ChangeLeftPartWay.For(error, change, noun) is { } left
            ? new AssistRefusal(left.InTheClassForm.AsSentences, left.AsSentences) { LeftPartWay = left }
            : new AssistRefusal(ChangeLeftPartWay.TitleOf(change, ClassNoun.Class, []), ChangeLeftPartWay.TitleOf(change, noun, []));
    }

    /// <summary>
    /// The pages <paramref name="plan"/> found right already, told to
    /// <paramref name="step"/>; one that is no longer as it was asked for is
    /// written after all and given back: put back by Plantoir's own try, say,
    /// while a copy of the course was saved (#1068, <c>aLaterChange</c>).
    /// </summary>
    private List<PlannedPage> WrittenAfterAll(PublishPlan plan, UndoActionStep step, Course course, int section)
    {
        var written = new List<PlannedPage>();
        foreach (PlannedPage page in plan.PagesFoundRight)
        {
            string full = PagePaths.ResolveInside(_folder, page.RelativePath);
            string text;
            try { text = step.ReadText(full); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                step.IsRightAlready(full);
                continue;
            }
            if (PageFrontmatter.IsDraft(text, section) != plan.Hiding)
            {
                var (updated, edit) = PageFrontmatter.SetDraft(text, page.FrontmatterKey, plan.Hiding, section);
                if (edit.Changed && !edit.NoRoomForAKey)
                {
                    step.Write(full, updated);
                    written.Add(page);
                    continue;
                }
            }
            step.IsRightAlready(full);
        }
        return written;
    }

    /// <summary>
    /// A command that ends with "already published", or hidden, has said so of
    /// those pages: an earlier change left part way no longer takes them back
    /// (#1068, <c>UndoLaterChange</c>). No page is written. An outside
    /// assistant's change has no place on the list, and does nothing here.
    /// </summary>
    public void KeepWhatIsRightAlready(PublishPlan plan)
    {
        if (IsOutside || plan.PagesFoundRight.Count == 0) return;
        UndoActionStep step = NewUndoStep(plan.Hiding ? "hidePages" : "publishPages", plan.CourseCode, plan.SectionNumber);
        foreach (PlannedPage page in plan.PagesFoundRight) step.IsRightAlready(PagePaths.ResolveInside(_folder, page.RelativePath));
        step.SetAsideWhatIsRightAlready();
    }

    /// <summary>What the pages named by <paramref name="plan"/> are called in the title of a publish or hide that stopped.</summary>
    private SaveThatStopped.Change ThePagesOf(PublishPlan plan, Course course, int section)
    {
        var named = new List<string>();
        foreach (PlannedPage page in plan.NamedPages) named.Add(Path.GetFullPath(PagePaths.ResolveInside(_folder, page.RelativePath)));
        var classes = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
        foreach (string page in ClassPages(course, section))
            classes[Path.GetFullPath(page)] = SaveThatStopped.UnitOf(course.Configuration.Naming, Path.GetFileNameWithoutExtension(page));
        var asked = SaveThatStopped.WhatWasAskedFor(named, classes, course.Configuration.UnitWord, fromASheet: SpeaksFromTheMenu,
                                                    untickedAtDeploy: SpeaksFromTheMenu && HidesWhatWasUntickedAtDeploy, noun: course.Configuration.ClassNoun);
        return plan.Hiding ? new SaveThatStopped.Change.Hidden(asked) : new SaveThatStopped.Change.Published(asked);
    }

    /// <summary>
    /// <c>wording.publishStoppedPartWay</c> with its way back, said by every
    /// change that stopped part way (#165, #436; the re-date since #550):
    /// the menu, which has no Restore banner, points at the course's Backups
    /// (#489); Plantoir's own window at its Restore Section button; an outside
    /// assistant at neither. The undo entry is abandoned on a throw, so the
    /// copy is what puts it back.
    /// </summary>
    public string StoppedPartWay(string what, Exception error, int section)
    {
        string said = AssistWording.PublishStoppedPartWay(what, ReasonItStopped(error));
        if (SpeaksFromTheMenu && ConversationBackupPath is not null)
            said += " " + AssistWording.RestoreFromBackupPutsItBack;
        else if (ServesTheLocalWindow && ConversationBackupPath is not null)
            said += " " + AssistWording.RestoreSectionPutsItBack(section.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return said;
    }

    /// <summary>Pages named one to a line by their place in the folder, at most fifteen — <c>PlantoirTools.Listing</c>'s shape.</summary>
    internal string ListingOf(IReadOnlyList<string> paths)
    {
        const int mostListed = 15;
        var lines = new List<string>();
        foreach (string path in paths.Take(mostListed)) lines.Add("  " + Relative(path));
        if (paths.Count > mostListed) lines.Add("  " + AssistWording.AndSoManyMore(paths.Count - mostListed));
        return string.Join("\n", lines);
    }

    /// <summary>
    /// After a call: whether it changed anything (see <see cref="ChangedKey"/>).
    /// Reading it clears the no-undo-entry note, so the next call starts clean.
    /// </summary>
    public bool TakeWhetherTheCallChangedAnything(UndoHistory.Entry? topBefore)
    {
        bool changed = !ReferenceEquals(topBefore, TopOfTheUndoList) || _changedWithNoUndoEntry;
        _changedWithNoUndoEntry = false;
        return changed;
    }

    /// <summary>The top undo entry now, to compare after a call.</summary>
    public UndoHistory.Entry? TopOfTheUndoList =>
        History?.Entries is { Count: > 0 } entries ? entries[^1] : null;
}

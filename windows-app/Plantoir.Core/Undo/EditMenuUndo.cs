namespace Plantoir.Core.Undo;

/// <summary>An Edit menu item as drawn: its title and greyed state, the step it names kept inside.</summary>
public sealed class EditMenuItemShown
{
    // ---- Stored properties ---------------------------------------------------------

    internal UndoMenuItem Item { get; }

    // ---- Computed properties ---------------------------------------------------------

    public string Title => Item.Title;

    public bool IsEnabled => Item.IsEnabled;

    /// <summary>#1071 D5a: the line saying why a greyed Undo Deploy or Redo Deploy cannot be chosen; null: none.</summary>
    public string? Reason => Item.Reason;

    /// <summary>#1071 D5a2 (Round 40 number 3): the separate greyed line drawn directly under a greyed item, its reason letter for letter; null: no line (a free item, or greyed with no reason).</summary>
    public string? LineUnder => IsEnabled ? null : Reason;

    // ---- Initializer -----------------------------------------------------------------

    internal EditMenuItemShown(UndoMenuItem item)
    {
        Item = item;
    }
}

/// <summary>What a choice of Edit ▸ Undo or Redo did, for the window: whether the step moved, and its folder, course and section.</summary>
public sealed record EditMenuChoice(bool MovedTheStep, bool ActedOnTheTextBox, string? WorkingFolder, string? Course, long? Section)
{
    /// <summary>#949 E6: the sections the move left out of step with their websites, for the offer to deploy (null: none asked).</summary>
    public UndoDeployDecision? DeployOffer { get; init; }

    /// <summary>#949 S7c1: the question about the new website after an Undo of Roll Over, asked before the offer to deploy (null: none asked).</summary>
    public UndoNewWebsiteQuestion? NewWebsiteQuestion { get; init; }

    /// <summary>Round 43 number 67: what the move does to a removal's bands, in every window on the folder (empty: nothing).</summary>
    public IReadOnlyList<Models.RemovalBannerMove> RemovalBanners { get; init; } = [];

    /// <summary>What there is to say of the materials of the courses the move brought back (#1257); null for nothing.</summary>
    public Models.MaterialsAfterUndo? Materials { get; init; }

    /// <summary>
    /// Nothing moved and the reason has ruled words (#949 E3: a change since,
    /// still working, the list unreadable; Round 28 number 4, Obsidian did not
    /// close): the dialog's title and message, kept apart; null says nothing.
    /// </summary>
    public EditUndoSaid? Said { get; init; }

    /// <summary>#949 E5: the item's title as drawn for the assistant window ("Undo Add Section").</summary>
    public string? Title { get; init; }

    /// <summary>#949 E5: the item was greyed, so nothing was tried.</summary>
    public bool WasGreyed { get; init; }

    /// <summary>#949 E5's review (LOW 1): Cancel was chosen at the Obsidian question.</summary>
    public bool ChoseCancel { get; init; }

    /// <summary>Round 37 number 6: the Obsidian question could not be shown (another message open), so nothing moved.</summary>
    public bool QuestionCouldNotBeShown { get; init; }

    /// <summary>#949 E5's review (LOW 1): judged again, the item was greyed or its step gone, and no reason has words.</summary>
    public bool StepIsGoneNow { get; init; }
}

/// <summary>
/// #949 E1e (Win-35's question): the window's half of asking about Obsidian
/// before Edit ▸ Undo or Redo moves a course's folder: the vaults open now,
/// the question (title, sentence, go-ahead button; true to go ahead), and the
/// rename's own Obsidian calls.
/// </summary>
public sealed record EditMenuObsidian(
    Func<IReadOnlyList<string>> OpenVaultPaths,
    Func<string, string, string, Task<UndoObsidianAnswer>> Ask,
    Func<Task> Quit,
    Func<bool> StillRunning,
    Action<string, string> Repoint,
    Func<IReadOnlyList<string>, Task> Reopen);

/// <summary>
/// #949 E1b: the window's door to Edit ▸ Undo and Redo (<see cref="EditUndoMenu"/>
/// behind it stays internal). The window draws <see cref="Shown"/> when a
/// menu opens and after each <see cref="Refresh"/>, and hands the item it drew
/// back to <see cref="Choose"/>, so the step moved is the one the title named.
/// </summary>
public sealed class EditMenuUndo
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly EditUndoMenu _menu;

    private readonly Action<UndoTrailLine>? _trail;

    /// <summary>
    /// A list's lock given back in this process (a step, an Undo, a Redo, a
    /// recovery, made or refused), or a hold on a step begun or let go
    /// (#949 E2): the menu is judged again, on this event and
    /// never on a timer. Raised on the thread that gave the lock back.
    /// </summary>
    public static event Action? ListGivenBack;

    // ---- Initializer -----------------------------------------------------------------

    static EditMenuUndo()
    {
        UndoJournal.LockGivenBack += journal => ListGivenBack?.Invoke();
        // #949 E2: a hold on a step begun or let go (a build, a deploy, an
        // assistant's turn, a restore, a rename, a copy, an Undo): judged
        // again on the event, never on a timer.
        Models.CourseActivity.UndoHoldsChanged += () => ListGivenBack?.Invoke();
        Models.CourseActivity.PublishChanged += () => ListGivenBack?.Invoke();
        Models.CourseActivity.FolderRenameChanged += () => ListGivenBack?.Invoke();
        Assist.AssistActivity.Changed += () => ListGivenBack?.Invoke();
        // #1071 D5a: the network came or went (Undo Deploy greyed while
        // offline): judged again on the system's event, never on a timer.
        System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += (sender, change) => ListGivenBack?.Invoke();
    }

    internal EditMenuUndo(EditUndoMenu menu, Action<UndoTrailLine>? trail)
    {
        _menu = menu;
        _trail = trail;
    }

    /// <summary>The app's lists, by the front window's working folder (<c>App.FrontmostWorkingFolder</c>).</summary>
    public EditMenuUndo(Func<string?> frontWorkingFolder, EditMenuObsidian? obsidian = null)
        : this(EditUndoMenu.ForTheApp(frontWorkingFolder, ObsidianFor(obsidian)), UndoTrail.ToTheActivityTrail)
    {
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The front folder's list judged again, off the UI thread.</summary>
    public Task Refresh() => _menu.Refresh();

    /// <summary>
    /// #1071 D5b: the host answered about the Redo Deploy offered and the menu
    /// was judged again with its answer; raised on the thread pool, so the
    /// window draws it on its own thread.
    /// </summary>
    public event Action? JudgedAgainByTheHost
    {
        add => _menu.JudgedAgainByTheHost += value;
        remove => _menu.JudgedAgainByTheHost -= value;
    }

    /// <summary>#1071 D5b: this window came to the front (its <c>Activated</c>): the next refresh asks the host again about a Redo Deploy.</summary>
    public void NoteCameToTheFront() => _menu.NoteCameToTheFront();

    /// <summary>Both items as drawn now: the front window's folder and course decide " (CODE)"; a focused text box gives its own plain items.</summary>
    public (EditMenuItemShown Undo, EditMenuItemShown Redo) Shown(string? frontFolder, string? frontCourse, EditUndoTextBox? focused)
    {
        (UndoMenuItem undo, UndoMenuItem redo) = _menu.Shown(new UndoMenuFront(frontFolder, frontCourse), focused);
        return (new EditMenuItemShown(undo), new EditMenuItemShown(redo));
    }

    /// <summary>The item drawn, chosen: the step it named moved (or the focused box's own undo run), then the menu judged again.</summary>
    public async Task<EditMenuChoice> Choose(bool backward, EditMenuItemShown shown, EditUndoTextBox? focused)
    {
        EditUndoChoice choice = await _menu.Choose(backward, shown.Item, focused, _trail);
        UndoMenuJudged? moved = choice.Moved;
        return new EditMenuChoice(choice.MovedTheStep, choice.ActedOnTheTextBox, choice.WorkingFolder, moved?.Course, moved?.Section)
        {
            Said = choice.Said,
            DeployOffer = choice.DeployOffer,
            NewWebsiteQuestion = choice.NewWebsiteQuestion,
            RemovalBanners = choice.RemovalBanners,
            Materials = choice.Materials,
            ChoseCancel = choice.ChoseCancel,
        };
    }

    /// <summary>
    /// #949 E5 (the mac's <c>chooseFromTheAssistantWindow</c>): "undo that"
    /// or "redo that" in Plantoir's own assistant window. The window's own
    /// folder's list judged now, never the front window's, and never a text
    /// box's typing; greyed moves nothing. Otherwise the step moves as the
    /// menu's item would (Obsidian question, outcomes, E3's words, the trail
    /// line, E6's read), its title drawn with the window's folder and course in front.
    /// </summary>
    public async Task<EditMenuChoice> ChooseFromTheAssistantWindow(bool backward, string folder, string? courseCode)
    {
        EditUndoMenu menu = _menu.ForFolder(folder);
        await menu.Refresh();
        (UndoMenuItem undo, UndoMenuItem redo) = menu.Shown(new UndoMenuFront(folder, courseCode));
        UndoMenuItem item = backward ? undo : redo;
        if (!item.IsEnabled)
            return new EditMenuChoice(false, false, folder, null, null) { WasGreyed = true };
        EditUndoChoice choice = await menu.Choose(backward, item, _trail);
        UndoMenuJudged? moved = choice.Moved;
        return new EditMenuChoice(choice.MovedTheStep, false, choice.WorkingFolder, moved?.Course, moved?.Section)
        {
            Said = choice.Said,
            DeployOffer = choice.DeployOffer,
            NewWebsiteQuestion = choice.NewWebsiteQuestion,
            RemovalBanners = choice.RemovalBanners,
            Materials = choice.Materials,
            Title = item.Title,
            ChoseCancel = choice.ChoseCancel,
            QuestionCouldNotBeShown = choice.QuestionCouldNotBeShown,
            StepIsGoneNow = !choice.MovedTheStep && !choice.ChoseCancel && !choice.QuestionCouldNotBeShown && choice.Said is null
                && choice.Outcome.Kind is UndoOutcomeKind.NotAvailable or UndoOutcomeKind.NothingToUndo or UndoOutcomeKind.NothingToRedo,
        };
    }

    /// <summary>The window's Obsidian half as the menu's: the question's ruled words (<see cref="UndoObsidianHold"/>) put together here.</summary>
    private static EditUndoObsidian? ObsidianFor(EditMenuObsidian? window)
    {
        if (window is null) return null;
        return new EditUndoObsidian(
            EditUndoObsidian.CheckWith(window.OpenVaultPaths),
            (request, direction) => window.Ask(
                UndoObsidianHold.TitleText(request.CourseFolderName),
                UndoObsidianHold.QuestionText(request),
                UndoObsidianHold.ButtonText(direction)),
            new UndoObsidianHold.ObsidianCalls(window.Quit, window.StillRunning, window.Repoint, window.Reopen))
        {
            OpenVaultPaths = window.OpenVaultPaths,
        };
    }
}

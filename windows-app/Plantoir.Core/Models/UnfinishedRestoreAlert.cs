namespace Plantoir.Core.Models;

/// <summary>
/// What the readings of a window's folder said of unfinished restores, kept
/// until the window's alert shows it (#873-9c, the mac's
/// <c>WorkspaceModel.reloadCourses</c>, which puts it in the backup alert's
/// slot). A reading that says something adds to what is kept, never clears
/// it, and raises <see cref="SomethingToSay"/>; the window takes the text when
/// it shows the alert, which clears it, so nothing is shown twice.
/// </summary>
public sealed class UnfinishedRestoreAlert
{
    // MARK: - Stored properties

    /// <summary>This computer's settles' sentences, kept until shown.</summary>
    private readonly List<string> _settledHere = new();

    /// <summary>Another computer's unfinished restores' sentences, kept until shown.</summary>
    private readonly List<string> _elsewhere = new();

    /// <summary>The folders the set-aside sentences kept name, full paths, kept with them until shown (#873 R3w).</summary>
    private readonly List<string> _setAsideFolders = new();

    /// <summary>Set by a reading that said another computer's restore has not finished; cleared when the alert takes what is kept (#873 R10w).</summary>
    private bool _offersCheckAgain;

    /// <summary>Raised by a reading that said something; the window shows the alert.</summary>
    public event EventHandler? SomethingToSay;

    // MARK: - Computed properties

    /// <summary>The alert's title: the contract's <c>didNotFinishTitle</c>.</summary>
    public static string Title => RestoreWholeCourseWording.DidNotFinishTitle;

    /// <summary>Every sentence kept and not yet shown: this computer's settles, then another computer's.</summary>
    public IReadOnlyList<string> Said
    {
        get
        {
            var said = new List<string>(_settledHere);
            said.AddRange(_elsewhere);
            return said;
        }
    }

    /// <summary>The alert's message (<see cref="RestoreSettle.AlertText"/>); empty when nothing is kept.</summary>
    public string Text => RestoreSettle.AlertText(_settledHere, _elsewhere);

    /// <summary>The set-aside folders kept and not yet shown: the alert offers Show in File Explorer only when there is one.</summary>
    public IReadOnlyList<string> SetAsideFolders => new List<string>(_setAsideFolders);

    // MARK: - Functions

    /// <summary>
    /// What one reading said (<see cref="RestoreSettle.Sentences"/> of its
    /// settle, then <see cref="RestoreSettle.UnfinishedOnAnotherComputer"/>):
    /// added to what is kept, and <see cref="SomethingToSay"/> raised when it
    /// said something.
    /// </summary>
    public void Keep(IReadOnlyList<string> settledHere, IReadOnlyList<string> elsewhere) =>
        Keep(settledHere, elsewhere, []);

    /// <summary>
    /// As <see cref="Keep(IReadOnlyList{string}, IReadOnlyList{string})"/>, with
    /// the folders the set-aside sentences name (<see cref="RestoreSettle.SetAsideFolders"/>)
    /// kept beside them (#873 R3w).
    /// </summary>
    public void Keep(IReadOnlyList<string> settledHere, IReadOnlyList<string> elsewhere, IReadOnlyList<string> setAsideFolders)
    {
        if (settledHere.Count == 0 && elsewhere.Count == 0) return;
        _settledHere.AddRange(settledHere);
        _elsewhere.AddRange(elsewhere);
        _setAsideFolders.AddRange(setAsideFolders);
        if (elsewhere.Count > 0) _offersCheckAgain = true;
        SomethingToSay?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// True while what is kept says another computer's restore has not
    /// finished: the alert then offers Check Again beside OK (#873 R10w, the
    /// mac's <c>WorkspaceModel.offersCheckAgain</c>).
    /// </summary>
    public bool OffersCheckAgain => _offersCheckAgain;

    /// <summary>The text, the set-aside folders and whether Check Again is offered, taken together: all are cleared (#873 R10w).</summary>
    public (string Text, List<string> SetAsideFolders, bool OffersCheckAgain) TakeForTheAlert()
    {
        bool offersCheckAgain = _offersCheckAgain;
        var (text, folders) = TakeWithFolders();
        return (text, folders, offersCheckAgain);
    }

    /// <summary>
    /// Check Again (#873 R10w, the mac's <c>closeBackupProblem()</c> after
    /// <c>checkAgainWhenTheAlertCloses()</c>; Russell's answer of the night of
    /// 2026-12-07): forgets, for this one look, which other computers'
    /// restores the window has told, then runs File → Reload Courses' act,
    /// once. So a restore still unfinished is said again in the same alert,
    /// and a finished one shows its course and says nothing.
    /// </summary>
    public static void CheckAgain(ISet<string> alreadyTold, Action reloadCoursesFromTheMenu)
    {
        alreadyTold.Clear();
        reloadCoursesFromTheMenu();
    }

    /// <summary>
    /// How Show in File Explorer shows the set-aside folders (Russell's ruling
    /// on #873 R3w, built in review R-b): folders that share one parent folder
    /// are shown together, all selected in one File Explorer window; otherwise
    /// each folder is shown alone in its parent, as before. One group per
    /// window to open, in the order the folders were kept.
    /// </summary>
    public static List<List<string>> RevealGroups(IReadOnlyList<string> folders)
    {
        var groups = new List<List<string>>();
        if (folders.Count > 1 && ShareOneParent(folders) && false)
        {
            groups.Add(new List<string>(folders));
            return groups;
        }
        foreach (string folder in folders)
            groups.Add(new List<string> { folder });
        return groups;
    }

    /// <summary>True when every folder sits in the same parent folder (compared without case, as Windows does).</summary>
    private static bool ShareOneParent(IReadOnlyList<string> folders)
    {
        string? first = ParentOf(folders[0]);
        if (first is null) return false;
        foreach (string folder in folders)
        {
            if (!string.Equals(ParentOf(folder), first, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    private static string? ParentOf(string folder) => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder));

    /// <summary>The text the alert shows, taken: what is kept is cleared.</summary>
    public string Take() => TakeWithFolders().Text;

    /// <summary>The text the alert shows and the set-aside folders it offers to show, taken together: both are cleared (#873 R3w).</summary>
    public (string Text, List<string> SetAsideFolders) TakeWithFolders()
    {
        string text = Text;
        var folders = new List<string>(_setAsideFolders);
        _settledHere.Clear();
        _elsewhere.Clear();
        _setAsideFolders.Clear();
        _offersCheckAgain = false;
        return (text, folders);
    }
}

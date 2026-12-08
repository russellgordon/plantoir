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
        SomethingToSay?.Invoke(this, EventArgs.Empty);
    }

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
        return (text, folders);
    }
}

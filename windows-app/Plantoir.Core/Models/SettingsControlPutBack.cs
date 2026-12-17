namespace Plantoir.Core.Models;

/// <summary>
/// #949 E1d2: one Settings control (a box, a switch, a set of choices). A
/// teacher's choice is made in turn (<see cref="AppSettings"/> makes each
/// change in the order begun); the control goes back to what is stored only
/// when the choice changed nothing AND no later change is in hand, since the
/// last change to end decides what shows. Setting the control back raises its
/// own change event: that is never a teacher's choice, so it begins nothing.
/// </summary>
public sealed class SettingsControlPutBack<T>
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly AppSettings _settings;
    private readonly Func<T> _shown;
    private readonly Func<T> _stored;
    private readonly Action<T> _show;

    /// <summary>True while the control is set to what is stored.</summary>
    private bool _puttingBack;

    // ---- Initializer ---------------------------------------------------------------

    public SettingsControlPutBack(AppSettings settings, Func<T> shown, Func<T> stored, Action<T> show)
    {
        _settings = settings;
        _shown = shown;
        _stored = stored;
        _show = show;
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// The teacher's choice, made in turn by <paramref name="change"/>. Answers
    /// whether it changed what is stored. The control's own put-back begins
    /// nothing and answers false.
    /// </summary>
    public async Task<bool> ChooseAsync(T choice, Func<T, Task<bool>> change)
    {
        if (_puttingBack) return false;
        bool changed = await change(choice);
        if (!changed)
        {
            // Put back once no change on any Settings control is in hand: a
            // change made on another control puts nothing back for this one
            // (the review of E1d2, LOW 6). Waited on its event, never a timer.
            while (_settings.AChangeIsInHand) await Task.WhenAny(_settings.WhenTheChangesInHandEnd());
            ShowWhatIsStored();
        }
        return changed;
    }

    /// <summary>
    /// Sets the control to what is stored, unless a change is still in hand
    /// (that change, when it ends, shows its own outcome). Begins no change.
    /// </summary>
    public void ShowWhatIsStored()
    {
        if (_settings.AChangeIsInHand) return;
        T stored = _stored();
        if (EqualityComparer<T>.Default.Equals(_shown(), stored)) return;
        _puttingBack = true;
        try
        {
            _show(stored);
        }
        finally
        {
            _puttingBack = false;
        }
    }
}

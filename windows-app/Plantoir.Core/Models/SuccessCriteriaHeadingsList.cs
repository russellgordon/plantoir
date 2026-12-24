using Newtonsoft.Json.Linq;

namespace Plantoir.Core.Models;

/// <summary>
/// The rows of "Success criteria headings" as Course Settings shows them,
/// which are selected, and those open as a box (#595; the mac's
/// <c>SuccessCriteriaHeadingsList</c>; <c>shared-rules.json</c> →
/// <c>myProgress.settings</c>).
/// </summary>
/// <remarks>
/// <para>What is typed goes into the settings at each keystroke, already in
/// its place and never blank or repeated, so that whatever ends the edit
/// writes the list as it should be. <see cref="SettingsAutosave"/> holds the
/// setting back until then.</para>
///
/// <para>A row that repeats another one stays open when it is left, marked,
/// and waits there while other rows are acted on; it is saved as soon as
/// nothing repeats (rulings 188 and 207). So several rows may be marked, but
/// only one is being typed in.</para>
///
/// <para>One list belongs to one page, and so to one course's settings: what
/// is typed can reach no other course. Used on the window's thread only.</para>
/// </remarks>
public sealed class SuccessCriteriaHeadingsList(Func<CourseConfiguration> settings, SettingsAutosave autosave)
{
    // ---- Types -------------------------------------------------------------------------

    /// <summary>A row that is open: being typed in, or marked.</summary>
    /// <param name="Id">The row's own, and its field's name for the autosave.</param>
    /// <param name="Original">What the row was called, or null for a new row.</param>
    /// <param name="HeadingsBefore">The teacher's headings before the edit.</param>
    /// <param name="StoredBefore">The setting exactly as it was before the edit (null: absent).</param>
    /// <param name="Text">What is typed so far.</param>
    /// <param name="Repeats">The other row that has this heading: the row is then marked.</param>
    public sealed record OpenRow(string Id, string? Original, IReadOnlyList<string> HeadingsBefore,
                                 JToken? StoredBefore, string Text, string? Repeats = null)
    {
        /// <summary>The row's id in the list: a renamed row stays where it was.</summary>
        public string RowId => Original is null ? "new|" + Id : RowIdOf(Original);
    }

    /// <summary>One row to draw. <c>Open</c> is set when it is a box.</summary>
    public sealed record Row(string Id, string Name, bool IsPlaceholder, OpenRow? Open);

    // ---- Stored properties -------------------------------------------------------------

    public const string Key = "success_criteria_headings";

    private readonly List<OpenRow> _open = new();

    /// <summary>The open row last typed in or chosen: the one highlighted while nothing is selected.</summary>
    private string? _currentId;

    private HashSet<string> _selected = new(StringComparer.Ordinal);

    /// <summary>The headings as this list last left or saw them: what differs came from outside (Edit ▸ Undo or Redo).</summary>
    private IReadOnlyList<string> _lastSeen = settings().OwnSuccessCriteriaHeadings;

    private int _opened;

    // ---- Computed properties -----------------------------------------------------------

    /// <summary>The open rows, in the order they were opened.</summary>
    public IReadOnlyList<OpenRow> OpenRows => _open;

    /// <summary>The headings selected.</summary>
    public IReadOnlyCollection<string> Selected => _selected;

    /// <summary>The open row last typed in or chosen.</summary>
    public OpenRow? Current => Find(_currentId);

    /// <summary>The row being typed in: open and not marked. There is one at most.</summary>
    public OpenRow? RowBeingTyped => _open.FirstOrDefault(row => row.Repeats is null);

    /// <summary>The headings the marked rows repeat, each once: a sentence each.</summary>
    public IReadOnlyList<string> RepeatedHeadings =>
        _open.Where(row => row.Repeats is not null).Select(row => row.Repeats!).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>Whether the grey headings show: the teacher has none, and none is being typed.</summary>
    public bool ShowsPlaceholders => _open.Count == 0 && Own.Count == 0;

    /// <summary>Whether − and Delete have something to remove.</summary>
    public bool CanRemove => Current is not null || _selected.Overlaps(Own);

    private IReadOnlyList<string> Own => settings().OwnSuccessCriteriaHeadings;

    // ---- What the list shows -----------------------------------------------------------

    public static string RowIdOf(string heading) => "heading|" + heading;

    /// <summary>The rows, in the order they show. While a row is typed in, the others stay where they were.</summary>
    public IReadOnlyList<Row> Rows()
    {
        if (ShowsPlaceholders)
        {
            return SuccessCriteriaHeadings.InOrder(CourseConfiguration.DefaultSuccessCriteriaHeadings)
                .Select(heading => new Row("placeholder|" + heading, heading, IsPlaceholder: true, Open: null)).ToList();
        }
        var rows = new List<Row>();
        // A file edited by hand may hold one heading twice.
        foreach (string heading in SuccessCriteriaHeadings.InOrder((RowBeingTyped?.HeadingsBefore ?? Own).Distinct(StringComparer.Ordinal)))
        {
            OpenRow? open = _open.FirstOrDefault(row => row.Original == heading);
            rows.Add(new Row(RowIdOf(heading), heading, IsPlaceholder: false, open));
        }
        foreach (OpenRow row in _open.Where(row => row.Original is null)) rows.Add(new Row(row.RowId, row.Text, IsPlaceholder: false, row));
        return rows;
    }

    /// <summary>The ids of the rows highlighted.</summary>
    public IReadOnlySet<string> SelectedRowIds()
    {
        if (_selected.Count == 0 && Current is { } current) return new HashSet<string>(StringComparer.Ordinal) { current.RowId };
        return _selected.Select(RowIdOf).ToHashSet(StringComparer.Ordinal);
    }

    // ---- What the teacher does ---------------------------------------------------------

    /// <summary>
    /// The rows clicked. Another row than the one being typed in ends the
    /// edit, as Enter does, and is then what is selected. A marked row stays
    /// open meanwhile.
    /// </summary>
    public void Select(IEnumerable<string> rowIds)
    {
        var clicked = rowIds.ToHashSet(StringComparer.Ordinal);
        var justTyped = new HashSet<string>(StringComparer.Ordinal);
        if (RowBeingTyped is { } typed)
        {
            bool staysSelected = clicked.Remove(typed.RowId);
            if (clicked.Count == 0) return;   // the list following the row being typed in
            EndEdit(typed.Id);
            if (staysSelected && Find(typed.Id) is null) justTyped.UnionWith(_selected);
        }
        foreach (OpenRow row in _open)
        {
            if (clicked.Remove(row.RowId) && clicked.Count == 0) _currentId = row.Id;
        }
        _selected = Own.Where(heading => clicked.Contains(RowIdOf(heading))).ToHashSet(StringComparer.Ordinal);
        _selected.UnionWith(justTyped);
    }

    /// <summary>The keyboard went into a marked row's box: that row is the one highlighted.</summary>
    public void BoxTookTheKeyboard(string id)
    {
        if (Find(id) is null || RowBeingTyped is not null) return;
        _currentId = id;
        _selected.Clear();
    }

    /// <summary>+: a new row, already being typed in.</summary>
    public void Add() => Begin(null);

    /// <summary>A double-click, or the row menu's Rename.</summary>
    public void Rename(string heading) => Begin(heading);

    /// <summary>An open row's text as it stands after a keystroke. Text it already has changes nothing.</summary>
    public void Type(string text, string id)
    {
        if (Find(id) is not { } asItWas || asItWas.Text == text) return;
        if (RowBeingTyped is { } typed && typed.Id != id) EndEdit(typed.Id);
        if (Find(id) is not { } row) return;
        _currentId = id;
        row = row with { Text = text };
        if (row.Repeats is not null)
        {
            // The mark goes as soon as the name is one the list has not got.
            row = AskedAgain(row) with { StoredBefore = settings().Values[Key]?.DeepClone() };
            _selected.Clear();
            if (row.Repeats is null) autosave.EditBegan(row.Id, Key);
        }
        Replace(row);
        if (row.Repeats is not null) return;
        IReadOnlyList<string> headings = WithWhatIsTyped(row);
        if (headings.SequenceEqual(row.HeadingsBefore, StringComparer.Ordinal)) GiveBack(row.StoredBefore);
        else settings().OwnSuccessCriteriaHeadings = headings;
        _lastSeen = Own;
    }

    /// <summary>
    /// Enter was pressed in the row, or it was left. A heading another row has
    /// stays where it is, marked. An edit that has already ended is not ended again.
    /// </summary>
    public void EndEdit(string id)
    {
        if (Find(id) is not { Repeats: null } row) return;
        if (SuccessCriteriaHeadings.OtherRowRepeatedBy(row.Text, row.Original, row.HeadingsBefore) is { } repeated)
        {
            Replace(row with { Repeats = repeated });
            autosave.FieldWasLeft(id);
            return;
        }
        IReadOnlyList<string> headings = WithWhatIsTyped(row);
        string typed = row.Text.Trim();
        bool nothingChanged = headings.SequenceEqual(row.HeadingsBefore, StringComparer.Ordinal);
        _selected.Clear();
        if (row.Original is { } original && (nothingChanged || !headings.Contains(typed))) _selected.Add(original);
        else if (headings.Contains(typed)) _selected.Add(typed);
        Close(id);
        // A step of its own, before a marked row is saved as another.
        autosave.FieldWasLeft(id);
        SaveWhatNoLongerRepeats();
    }

    /// <summary>Escape: the row goes back to what it was, and a new one goes away.</summary>
    public void CancelEdit(string id)
    {
        if (Find(id) is not { } row) return;
        if (row.Repeats is null) GiveBack(row.StoredBefore);
        _selected.Clear();
        if (row.Original is { } original) _selected.Add(original);
        Close(id);
        _lastSeen = Own;
        autosave.FieldWasLeft(id);
    }

    /// <summary>The row being typed in is finished as Enter finishes it; a marked one stays as it is.</summary>
    public void FinishTheRowBeingTyped()
    {
        if (RowBeingTyped is { } typed) EndEdit(typed.Id);
    }

    /// <summary>The page is going away: what is only marked is dropped, as Escape drops it.</summary>
    public void CloseEveryRow()
    {
        FinishTheRowBeingTyped();
        foreach (OpenRow row in _open.ToList()) CancelEdit(row.Id);
    }

    /// <summary>The row menu's Remove. A row being typed in is finished first, so its new name and the removal are a step each.</summary>
    public void RemoveFromTheRowMenu(IReadOnlyCollection<string> headings)
    {
        FinishTheRowBeingTyped();
        Remove(headings);
    }

    /// <summary>− and Delete: the selected rows, or the open one that is highlighted.</summary>
    public void RemoveSelected()
    {
        // A new row only goes away; a renamed one is removed as it was.
        if (_selected.Count == 0 && _currentId is { } current) CancelEdit(current);
        Remove(_selected.ToList());
    }

    /// <summary>
    /// The settings were read again. What came back from outside the list
    /// (Edit ▸ Undo or Redo) is selected, and a marked row that no longer
    /// repeats one is saved. The rows open stay open.
    /// </summary>
    public void SettingsWereReadAgain()
    {
        IReadOnlyList<string> before = _lastSeen, now = Own;
        _lastSeen = now;
        if (RowBeingTyped is not null || now.SequenceEqual(before, StringComparer.Ordinal)) return;
        List<string> cameBack = now.Except(before, StringComparer.Ordinal).ToList();
        if (cameBack.Count > 0) _selected = cameBack.ToHashSet(StringComparer.Ordinal);
        else _selected.IntersectWith(now);
        SaveWhatNoLongerRepeats();
    }

    /// <summary>The course was read again whole, and this page's list took the place of <paramref name="earlier"/>: its marked rows wait on here.</summary>
    public void TakeTheMarkedRowsOf(SuccessCriteriaHeadingsList earlier)
    {
        foreach (OpenRow row in earlier._open.Where(row => row.Repeats is not null))
        {
            _open.Add(row with { Id = NewId() });
            _currentId ??= _open[^1].Id;
        }
        SaveWhatNoLongerRepeats();
    }

    // ---- Private helpers ---------------------------------------------------------------

    private string NewId() => "success-criteria-row-" + ++_opened;

    private OpenRow? Find(string? id) => _open.FirstOrDefault(row => row.Id == id);

    private void Replace(OpenRow row) => _open[_open.FindIndex(other => other.Id == row.Id)] = row;

    private void Close(string id)
    {
        _open.RemoveAll(row => row.Id == id);
        if (_currentId == id) _currentId = null;
    }

    private void GiveBack(JToken? stored)
    {
        if (stored is null) settings().Values.Remove(Key);
        else settings().Values[Key] = stored.DeepClone();
    }

    private void Begin(string? original)
    {
        FinishTheRowBeingTyped();
        _selected.Clear();
        if (original is not null && _open.FirstOrDefault(row => row.Original == original) is { } marked)
        {
            // Marked already: its box takes the keyboard again, with what was typed in it.
            _currentId = marked.Id;
            return;
        }
        var opened = new OpenRow(NewId(), original, Own, settings().Values[Key]?.DeepClone(), original ?? "");
        _open.Add(opened);
        _currentId = opened.Id;
        autosave.EditBegan(opened.Id, Key);
    }

    /// <summary>Nothing is asked: Edit ▸ Undo brings the rows back.</summary>
    private void Remove(IReadOnlyCollection<string> headings)
    {
        foreach (OpenRow row in _open.Where(row => row.Original is { } original && headings.Contains(original)).ToList()) Close(row.Id);
        List<string> kept = Own.Where(heading => !headings.Contains(heading)).ToList();
        if (kept.Count != Own.Count) Change(SuccessCriteriaHeadings.InOrder(kept));
        _selected.ExceptWith(headings);
        SaveWhatNoLongerRepeats();
    }

    /// <summary>Saves each marked row whose heading no other row has now, as Enter would, a step each. Called once something else has changed the list.</summary>
    private void SaveWhatNoLongerRepeats()
    {
        foreach (OpenRow row in _open.Where(row => row.Repeats is not null).ToList())
        {
            OpenRow now = AskedAgain(row);
            if (now.Repeats is not null)
            {
                Replace(now);
                continue;
            }
            Close(now.Id);
            IReadOnlyList<string> headings = WithWhatIsTyped(now);
            Change(headings);
            string saved = now.Text.Trim();
            if (_selected.Count == 0 && RowBeingTyped is null && headings.Contains(saved)) _selected.Add(saved);
            // The list is another now, for the other marked rows too.
            SaveWhatNoLongerRepeats();
            return;
        }
    }

    /// <summary>Changes the headings as one step.</summary>
    private void Change(IReadOnlyList<string> headings)
    {
        if (headings.SequenceEqual(Own, StringComparer.Ordinal)) return;
        settings().OwnSuccessCriteriaHeadings = headings;
        _lastSeen = headings;
        autosave.ValuesChanged();
    }

    /// <summary>A marked row, asked whether it repeats one against the list as it is now. One whose own row has gone since is a new row.</summary>
    private OpenRow AskedAgain(OpenRow row)
    {
        IReadOnlyList<string> now = Own;
        string? original = row.Original is { } old && now.Contains(old) ? old : null;
        return row with
        {
            HeadingsBefore = now,
            Original = original,
            Repeats = SuccessCriteriaHeadings.OtherRowRepeatedBy(row.Text, original, now),
        };
    }

    private static IReadOnlyList<string> WithWhatIsTyped(OpenRow row) => row.Original is { } original
        ? SuccessCriteriaHeadings.Renaming(original, row.Text, row.HeadingsBefore)
        : SuccessCriteriaHeadings.Adding(row.Text, row.HeadingsBefore);
}

using Newtonsoft.Json.Linq;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// Writes each finished change in Course Settings to the course's settings
/// file at once, with no Save pressed (#986; <c>shared-rules.json</c> →
/// <c>savingSettings.whenAChangeIsWritten</c>; the mac's
/// <c>SettingsAutosave</c>).
/// </summary>
/// <remarks>
/// <para>The form tells this ONE object that its values changed; no control
/// writes for itself. What changed is worked out here, setting by setting,
/// against the file as this window last read or wrote it, with what is being
/// written and what waits taken as made. Never against a copy of its own: the
/// file moves under the page at an Undo, and a value chosen again after it
/// must count as a change.</para>
///
/// <para>Every member is called on one thread, the window's: only the write
/// itself leaves it. The one thing shared between windows, which autosaves
/// are writing, is behind a lock.</para>
/// </remarks>
public sealed class SettingsAutosave
{
    // ---- Types -----------------------------------------------------------------------

    /// <summary>
    /// A folder the teacher added to a list: made on disk in the same step as
    /// the list's change. <c>Created</c> is its pages' <c>created</c> stamp; null is now.
    /// </summary>
    public sealed record FolderToMake(string Name, FolderScope Scope, string? Template = null,
                                      Func<IReadOnlyList<string>?>? CurriculumPageNames = null, string? Created = null)
    {
        /// <summary>Whether the folder's name is in its list in <paramref name="settings"/>.</summary>
        internal bool IsListedIn(JObject settings)
        {
            string list = Scope == FolderScope.Shared ? "shared_folders" : "per_section_folders";
            return settings[list] is JArray names && names.Any(name => name.Type == JTokenType.String && (string)name! == Name);
        }
    }

    /// <summary>The settings one action changed, by top-level key, each with its new value; null is a setting now absent.</summary>
    public sealed class Change
    {
        private readonly SortedDictionary<string, JToken?> _values = new(StringComparer.Ordinal);
        private readonly List<FolderToMake> _folders = new();

        public IReadOnlyCollection<string> Keys => _values.Keys;
        public IReadOnlyList<FolderToMake> Folders => _folders;

        internal void Take(string key, JObject from) => _values[key] = from[key]?.DeepClone();

        internal void AlsoMakes(IEnumerable<FolderToMake> folders)
        {
            foreach (FolderToMake folder in folders) KeepOnce(_folders, folder);
        }

        /// <summary>Whether this change holds <paramref name="key"/> with the very value <paramref name="settings"/> have now.</summary>
        internal bool HoldsAsItIsIn(JObject settings, string key) =>
            _values.TryGetValue(key, out JToken? value) && JToken.DeepEquals(value, settings[key]);

        /// <summary>A whole copy of the settings with this change made in it.</summary>
        internal JObject AppliedTo(JObject whole)
        {
            var changed = (JObject)whole.DeepClone();
            foreach (var (key, value) in _values)
            {
                if (value is null) changed.Remove(key);
                else changed[key] = value.DeepClone();
            }
            return changed;
        }
    }

    public enum Outcome
    {
        /// <summary>Written, or nothing in it differed from the file.</summary>
        Done,
        /// <summary>Not written; worth trying again.</summary>
        Failed,
        /// <summary>Not written because another change is under way, and already said.</summary>
        Refused,
        /// <summary>Stopped part way, and the offer to put it back has been answered: the write ends only then, so nothing is written behind the question.</summary>
        StoppedPartWay,
    }

    /// <summary>How one write ended, and why when it failed.</summary>
    public sealed record Attempt(Outcome Outcome, Exception? Error = null);

    // ---- Stored properties -----------------------------------------------------------

    /// <summary><c>savingSettings.whenAChangeIsWritten.footerPauseSeconds</c>.</summary>
    public const int FooterPauseSeconds = 2;

    private readonly Func<JObject> _current;
    private readonly Func<JObject?> _lastReadOrWritten;
    private readonly Func<Change, Task<Attempt>> _write;
    private readonly Action<Exception> _couldNotBeWritten;
    private readonly Func<Task?> _anotherAction;
    private readonly Func<CancellationToken, Task> _pause;

    /// <summary>The setting each field with the keyboard is typing into.</summary>
    private readonly Dictionary<string, string> _fieldsBeingEdited = new(StringComparer.Ordinal);

    /// <summary>The footer box's pause under way, by field.</summary>
    private readonly Dictionary<string, CancellationTokenSource> _pauses = new(StringComparer.Ordinal);

    /// <summary>Finished changes not begun yet, oldest first.</summary>
    private readonly List<Change> _waiting = new();

    private Change? _beingWritten;

    /// <summary>Settings a write could not keep, as they were then: the next write carries them.</summary>
    private readonly Dictionary<string, JToken?> _notKept = new(StringComparer.Ordinal);

    /// <summary>Settings whose write stopped part way, as they were then: the teacher's answer decides, never a next write.</summary>
    private readonly Dictionary<string, JToken?> _leftToTheTeacher = new(StringComparer.Ordinal);

    /// <summary>Folders added in the form since the last change was taken.</summary>
    private readonly List<FolderToMake> _foldersToMake = new();

    /// <summary>Folders a write could not make: the next write carries them, with <see cref="_notKept"/>.</summary>
    private readonly List<FolderToMake> _foldersNotMade = new();

    private bool _isWriting;

    private static readonly object _inHandLock = new();
    private static readonly List<TaskCompletionSource> _inHand = new();

    // ---- Initializer -----------------------------------------------------------------

    /// <param name="current">The settings as the form has them now.</param>
    /// <param name="lastReadOrWritten">The settings as this copy last read or wrote the file.</param>
    /// <param name="write">Writes one change as one step.</param>
    /// <param name="couldNotBeWritten">Tells the teacher once that a change could not be written.</param>
    /// <param name="anotherAction">Null when nothing else is changing the course; else a task that ends when it has ended.</param>
    /// <param name="pause">The footer box's pause; two seconds by default.</param>
    public SettingsAutosave(Func<JObject> current, Func<JObject?> lastReadOrWritten, Func<Change, Task<Attempt>> write,
                            Action<Exception> couldNotBeWritten, Func<Task?>? anotherAction = null,
                            Func<CancellationToken, Task>? pause = null)
    {
        _current = current;
        _lastReadOrWritten = lastReadOrWritten;
        _write = write;
        _couldNotBeWritten = couldNotBeWritten;
        _anotherAction = anotherAction ?? (() => null);
        _pause = pause ?? (cancelled => Task.Delay(TimeSpan.FromSeconds(FooterPauseSeconds), cancelled));
    }

    // ---- What the form says ----------------------------------------------------------

    /// <summary>The form's values changed: whatever is finished is written.</summary>
    public void ValuesChanged() => TakeWhatChanged(finished: null);

    /// <summary>A folder was added to a list: the write of that list's change makes it too. Said before <see cref="ValuesChanged"/>.</summary>
    public void AlsoMakes(FolderToMake folder) => KeepOnce(_foldersToMake, folder);

    /// <summary>A field took the keyboard: what is typed into it waits.</summary>
    public void EditBegan(string field, string key) => _fieldsBeingEdited[field] = key;

    /// <summary>The edit in a field ended and the field keeps the keyboard: Return, or the window left the front.</summary>
    public void EditEnded(string field)
    {
        StopThePause(field);
        if (_fieldsBeingEdited.TryGetValue(field, out string? key)) TakeWhatChanged(key);
    }

    /// <summary>The keyboard left a field, or the field left the page.</summary>
    public void FieldWasLeft(string field)
    {
        StopThePause(field);
        if (_fieldsBeingEdited.Remove(field, out string? key)) TakeWhatChanged(key);
    }

    /// <summary>Every edit under way has ended, each field keeping the keyboard: the window closes, leaves the front, or Plantoir quits.</summary>
    public void EveryEditEnded()
    {
        foreach (string field in _fieldsBeingEdited.Keys.ToList()) EditEnded(field);
    }

    /// <summary>The page went away, its fields with it.</summary>
    public void EveryFieldWasLeft()
    {
        foreach (string field in _fieldsBeingEdited.Keys.ToList()) FieldWasLeft(field);
    }

    /// <summary>Something was typed in the footer box: written once the pause has passed with no more typed.</summary>
    public void TypedInto(string field)
    {
        StopThePause(field);
        if (!_fieldsBeingEdited.ContainsKey(field)) return;
        var pause = new CancellationTokenSource();
        _pauses[field] = pause;
        _ = EndTheEditAfterThePause(field, pause);
    }

    // ---- What a close waits for ------------------------------------------------------

    /// <summary>Returns once nothing of this page is being written and nothing waits.</summary>
    public async Task WhenEverythingIsWritten()
    {
        while (_ended is { } ended) await ended.Task;
    }

    /// <summary>Whether any page's change is being written or waits to be, in any window, a page already gone included.</summary>
    public static bool AnyIsWriting
    {
        get { lock (_inHandLock) return _inHand.Count > 0; }
    }

    /// <summary>Ends when every page's changes have been written or refused. An event, never a timed wait.</summary>
    public static async Task WhenEveryWriteEnds()
    {
        while (true)
        {
            Task next;
            lock (_inHandLock)
            {
                if (_inHand.Count == 0) return;
                next = _inHand[0].Task;
            }
            await next;
        }
    }

    // ---- Private helpers -------------------------------------------------------------

    private TaskCompletionSource? _ended;

    private void StopThePause(string field)
    {
        if (_pauses.Remove(field, out var pause)) pause.Cancel();
    }

    private async Task EndTheEditAfterThePause(string field, CancellationTokenSource pause)
    {
        try { await _pause(pause.Token); }
        catch (OperationCanceledException) { return; }
        if (pause.IsCancellationRequested) return;
        EditEnded(field);
    }

    /// <summary>
    /// Lines up what differs from the file as ONE change, leaving out every
    /// setting still being typed except <paramref name="finished"/>. A change
    /// a write could not keep goes along with a later one, and is tried again
    /// by itself only when its own field is finished again.
    /// </summary>
    private void TakeWhatChanged(string? finished)
    {
        JObject current = _current();
        ForgetWhatIsNoLongerSo(current);
        JObject written = AsItWillBeWritten();
        var held = new HashSet<string>(StringComparer.Ordinal);
        foreach (string key in _fieldsBeingEdited.Values)
        {
            if (key != finished) held.Add(key);
        }
        var change = new Change();
        bool somethingNew = _foldersToMake.Count > 0;
        foreach (string key in KeysOf(current, written))
        {
            if (held.Contains(key) || JToken.DeepEquals(current[key], written[key])) continue;
            if (IsAsItWas(_leftToTheTeacher, key, current)) continue;
            change.Take(key, current);
            if (key == finished || !IsAsItWas(_notKept, key, current)) somethingNew = true;
        }
        if (change.Keys.Count == 0 || !somethingNew) return;
        // A folder being tried again is made once, as it was added last.
        change.AlsoMakes(_foldersNotMade);
        change.AlsoMakes(_foldersToMake);
        _foldersNotMade.Clear();
        _foldersToMake.Clear();
        _waiting.Add(change);
        if (_isWriting) return;
        _isWriting = true;
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ended = ended;
        lock (_inHandLock) _inHand.Add(ended);
        _ = WriteWhatWaits(ended);
    }

    /// <summary>
    /// A setting that has been changed since is no longer one a write could
    /// not keep, nor one left to the teacher: the same choice made again is a
    /// change like any other. A folder whose name has left its list is not made.
    /// </summary>
    private void ForgetWhatIsNoLongerSo(JObject current)
    {
        foreach (var kept in new[] { _notKept, _leftToTheTeacher })
        {
            foreach (string key in kept.Keys.ToList())
            {
                if (!IsAsItWas(kept, key, current)) kept.Remove(key);
            }
        }
        foreach (FolderToMake folder in _foldersNotMade.ToList())
        {
            if (!folder.IsListedIn(current)) _foldersNotMade.Remove(folder);
        }
    }

    /// <summary>One folder is made once, however often it was added.</summary>
    private static void KeepOnce(List<FolderToMake> folders, FolderToMake folder)
    {
        folders.RemoveAll(kept => kept.Name == folder.Name && kept.Scope == folder.Scope);
        folders.Add(folder);
    }

    /// <summary>The settings as last read or written, with what is being written and what waits made in them.</summary>
    private JObject AsItWillBeWritten()
    {
        JObject written = _lastReadOrWritten() ?? new JObject();
        if (_beingWritten is not null) written = _beingWritten.AppliedTo(written);
        foreach (Change change in _waiting) written = change.AppliedTo(written);
        return written;
    }

    private static List<string> KeysOf(JObject first, JObject second)
    {
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var property in first.Properties()) keys.Add(property.Name);
        foreach (var property in second.Properties()) keys.Add(property.Name);
        return keys.ToList();
    }

    private static bool IsAsItWas(Dictionary<string, JToken?> kept, string key, JObject current) =>
        kept.TryGetValue(key, out JToken? then) && JToken.DeepEquals(then, current[key]);

    /// <summary>Writes the waiting changes one at a time, each when the one before has ended.</summary>
    private async Task WriteWhatWaits(TaskCompletionSource ended)
    {
        try
        {
            while (_waiting.Count > 0)
            {
                if (_anotherAction() is { } untilItEnds)
                {
                    try { await untilItEnds; }
                    catch (Exception error) { NoteWhatWentWrong(error); }
                    TakeTheWaitingChangesAsTheyAreNow();
                    continue;
                }
                Change change = _waiting[0];
                _waiting.RemoveAt(0);
                _beingWritten = change;
                Attempt attempt = await Written(change);
                if (attempt.Outcome == Outcome.Failed) attempt = await Written(change);
                _beingWritten = null;
                foreach (string key in change.Keys)
                {
                    _notKept.Remove(key);
                    _leftToTheTeacher.Remove(key);
                }
                switch (attempt.Outcome)
                {
                    case Outcome.StoppedPartWay:
                        // Answered: what is still on screen as it stopped is
                        // left to the teacher, and what waited goes on.
                        JObject answered = _current();
                        foreach (string key in change.Keys)
                        {
                            if (change.HoldsAsItIsIn(answered, key)) _leftToTheTeacher[key] = answered[key]?.DeepClone();
                        }
                        break;
                    case Outcome.Refused:
                        KeepForTheNextWrite(change);
                        break;
                    case Outcome.Failed:
                        KeepForTheNextWrite(change);
                        try { _couldNotBeWritten(attempt.Error ?? new IOException()); }
                        catch (Exception error) { NoteWhatWentWrong(error); }
                        break;
                }
            }
        }
        finally
        {
            _beingWritten = null;
            _isWriting = false;
            _ended = null;
            lock (_inHandLock) _inHand.Remove(ended);
            ended.SetResult();
        }
    }

    /// <summary>Something beside the write itself went wrong: the support log says so, and what waits is still written.</summary>
    private static void NoteWhatWentWrong(Exception error) =>
        ActivityTrail.Note(ActivityTrail.Event.SettingsCouldNotBeSaved, "writing Course Settings went on after: " + error.Message);

    private async Task<Attempt> Written(Change change)
    {
        try { return await _write(change); }
        catch (Exception error) { return new Attempt(Outcome.Failed, error); }
    }

    /// <summary>A change that was not written, and those behind it, go with the next write: the same trouble is said once, not once each.</summary>
    private void KeepForTheNextWrite(Change change)
    {
        var notWritten = new List<Change> { change };
        notWritten.AddRange(_waiting);
        _waiting.Clear();
        JObject current = _current();
        foreach (Change one in notWritten)
        {
            foreach (string key in one.Keys)
            {
                if (!_leftToTheTeacher.ContainsKey(key)) _notKept[key] = current[key]?.DeepClone();
            }
            foreach (FolderToMake folder in one.Folders) KeepOnce(_foldersNotMade, folder);
        }
    }

    /// <summary>After a rename, a restore or an Undo, which may have changed the same settings: what waited is written as the form has it NOW.</summary>
    private void TakeTheWaitingChangesAsTheyAreNow()
    {
        JObject current = _current();
        var together = new Change();
        foreach (Change change in _waiting)
        {
            foreach (string key in change.Keys)
            {
                // Typed into again: written when that edit ends.
                if (!_fieldsBeingEdited.ContainsValue(key)) together.Take(key, current);
            }
            together.AlsoMakes(change.Folders);
        }
        _waiting.Clear();
        if (together.Keys.Count > 0) _waiting.Add(together);
    }
}

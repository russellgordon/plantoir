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
        /// <summary>Stopped part way, and put back: the write ends only once the question is answered, so nothing is written behind it. What waited is written next.</summary>
        StoppedPartWay,
        /// <summary>Stopped part way and left so (Not Now, or it could not be put back): what waited is written by Try Again or by the next change.</summary>
        LeftAsItStopped,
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
    private readonly Action _stillWaits;
    private readonly Action _everythingIsWritten;
    private readonly Action<string, JObject> _putRight;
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

    /// <summary>
    /// Settings with a change that could not be written yet, whatever they
    /// hold now: Try Again is offered until each is written, or holds again
    /// what the file holds.
    /// </summary>
    private readonly HashSet<string> _notWritten = new(StringComparer.Ordinal);

    /// <summary>
    /// Typed settings whose last finished edit is not in the file yet, as that
    /// edit left them: what a value that cannot be kept goes back to.
    /// </summary>
    private readonly Dictionary<string, JToken?> _asItsEditEnded = new(StringComparer.Ordinal);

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
    /// <param name="stillWaits">The question about a change that stopped was answered, and another change still waits.</param>
    /// <param name="everythingIsWritten">No change that could not be written is left.</param>
    /// <param name="putRight">The edit of a setting ended: puts right what was typed, given every setting as its last finished edit left it.</param>
    public SettingsAutosave(Func<JObject> current, Func<JObject?> lastReadOrWritten, Func<Change, Task<Attempt>> write,
                            Action<Exception> couldNotBeWritten, Func<Task?>? anotherAction = null,
                            Func<CancellationToken, Task>? pause = null,
                            Action? stillWaits = null, Action? everythingIsWritten = null,
                            Action<string, JObject>? putRight = null)
    {
        _current = current;
        _lastReadOrWritten = lastReadOrWritten;
        _write = write;
        _couldNotBeWritten = couldNotBeWritten;
        _anotherAction = anotherAction ?? (() => null);
        _stillWaits = stillWaits ?? (() => { });
        _everythingIsWritten = everythingIsWritten ?? (() => { });
        _putRight = putRight ?? ((_, _) => { });
        _pause = pause ?? (cancelled => Task.Delay(TimeSpan.FromSeconds(FooterPauseSeconds), cancelled));   // timed: how long the footer's word stays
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
    /// <param name="afterTheWait">The close comes back once the writes it waited for have ended: one that failed is not begun again, or it would never end.</param>
    public void EveryEditEnded(bool afterTheWait = false)
    {
        foreach (string field in _fieldsBeingEdited.Keys.ToList())
        {
            StopThePause(field);
            TakeWhatChanged(_fieldsBeingEdited[field], triesAgain: !afterTheWait);
        }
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

    /// <summary>Whether Try Again has something to write.</summary>
    public bool HasSomethingToTryAgain => _notWritten.Count > 0;

    /// <summary>
    /// Try Again: writes what could not be written, with nothing else changed,
    /// a setting whose field has the keyboard included.
    /// </summary>
    public void WriteWhatWasNotWritten()
    {
        foreach (string key in _fieldsBeingEdited.Values.Where(_notWritten.Contains).Distinct().ToList()) PutRight(key);
        JObject current = _current();
        ForgetWhatIsNoLongerSo(current);
        JObject written = AsItWillBeWritten();
        var change = new Change();
        foreach (string key in _notWritten)
        {
            if (!JToken.DeepEquals(current[key], written[key])) change.Take(key, current);
        }
        if (change.Keys.Count == 0) TellIfEverythingIsWritten();
        else LineUp(change);
    }

    /// <summary>
    /// The page this one took the place of could not write a change: whatever
    /// here differs from the file is not written yet.
    /// </summary>
    public void AnEarlierPageCouldNotWrite()
    {
        JObject current = _current();
        JObject written = AsItWillBeWritten();
        foreach (string key in KeysOf(current, written))
        {
            if (JToken.DeepEquals(current[key], written[key]) || _fieldsBeingEdited.ContainsValue(key)) continue;
            _notKept[key] = current[key]?.DeepClone();
            _asItsEditEnded[key] = current[key]?.DeepClone();
            _notWritten.Add(key);
        }
    }

    /// <summary>
    /// A page looks once as it appears: a change an earlier page of its course
    /// could not write is still in its settings. The look waits for every
    /// write in hand, whichever course or window it is of, and is never
    /// skipped: one of this course that fails meanwhile has said so to this
    /// page (<see cref="AnEarlierPageCouldNotWrite"/>) and is not tried twice.
    /// </summary>
    /// <param name="isStillShown">Asked once those writes have ended: a page left meanwhile leaves the look to the course's next one.</param>
    public async Task WriteWhatAnEarlierPageLeft(Func<bool> isStillShown)
    {
        await WhenEveryWriteEnds();
        if (isStillShown()) ValuesChanged();
    }

    /// <summary>The settings were read again, as after an Undo: what now holds what the file holds waits for nothing.</summary>
    public void SettingsWereReadAgain()
    {
        ForgetWhatIsNoLongerSo(_current());
        TellIfEverythingIsWritten();
        foreach (string key in _asItsEditEnded.Keys.ToList())
        {
            if (!_notWritten.Contains(key)) _asItsEditEnded.Remove(key);
        }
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
    /// The edit of a setting has ended: a value that cannot be kept puts
    /// itself right before anything is compared or written, so it never
    /// reaches the file.
    /// </summary>
    private void PutRight(string key)
    {
        JObject written = AsItWillBeWritten();
        var lastGood = (JObject)written.DeepClone();
        if (_asItsEditEnded.TryGetValue(key, out JToken? left))
        {
            if (left is null) lastGood.Remove(key);
            else lastGood[key] = left.DeepClone();
        }
        _putRight(key, lastGood);
        JToken? now = _current()[key];
        if (JToken.DeepEquals(now, written[key])) _asItsEditEnded.Remove(key);
        else _asItsEditEnded[key] = now?.DeepClone();
    }

    /// <summary>
    /// Lines up what differs from the file as ONE change, leaving out every
    /// setting still being typed except <paramref name="finished"/>. A change
    /// a write could not keep goes along with a later one, and is tried again
    /// by itself only when its own field is finished again and
    /// <paramref name="triesAgain"/>.
    /// </summary>
    private void TakeWhatChanged(string? finished, bool triesAgain = true)
    {
        if (finished is not null) PutRight(finished);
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
            if ((key == finished && triesAgain) || !IsAsItWas(_notKept, key, current)) somethingNew = true;
        }
        if (change.Keys.Count == 0 || !somethingNew)
        {
            TellIfEverythingIsWritten();
            return;
        }
        LineUp(change);
    }

    /// <summary>Puts a change behind those waiting, with every folder still to make, and starts writing if nothing is.</summary>
    private void LineUp(Change change)
    {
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

    /// <summary>Says so when every change that could not be written has been, or its control holds again what the file holds.</summary>
    private void TellIfEverythingIsWritten()
    {
        if (_notWritten.Count > 0)
        {
            JObject current = _current();
            JObject onFile = _lastReadOrWritten() ?? new JObject();
            _notWritten.RemoveWhere(key => JToken.DeepEquals(current[key], onFile[key]));
        }
        if (_notWritten.Count == 0) _everythingIsWritten();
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
                    if (attempt.Outcome is Outcome.Failed or Outcome.Refused) continue;
                    _notWritten.Remove(key);
                    if (attempt.Outcome != Outcome.LeftAsItStopped) _asItsEditEnded.Remove(key);
                }
                switch (attempt.Outcome)
                {
                    case Outcome.StoppedPartWay or Outcome.LeftAsItStopped:
                        // Answered: what is still on screen as it stopped is
                        // left to the teacher, and what waited goes on.
                        JObject answered = _current();
                        foreach (string key in change.Keys)
                        {
                            if (change.HoldsAsItIsIn(answered, key)) _leftToTheTeacher[key] = answered[key]?.DeepClone();
                        }
                        if (attempt.Outcome == Outcome.StoppedPartWay) break;
                        KeepWhatWaitsForTheNextWrite(new List<Change>());
                        if (HasSomethingToTryAgain) _stillWaits();
                        break;
                    case Outcome.Refused:
                        KeepWhatWaitsForTheNextWrite(new List<Change> { change });
                        break;
                    case Outcome.Failed:
                        KeepWhatWaitsForTheNextWrite(new List<Change> { change });
                        try { _couldNotBeWritten(attempt.Error ?? new IOException()); }
                        catch (Exception error) { NoteWhatWentWrong(error); }
                        break;
                }
                TellIfEverythingIsWritten();
                // The answer took the row away; an earlier change may still need it.
                if (attempt.Outcome == Outcome.StoppedPartWay && HasSomethingToTryAgain) _stillWaits();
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

    /// <summary>What was not written, and what waits behind it, go with the next write or with Try Again: the same trouble is said once, not once each.</summary>
    private void KeepWhatWaitsForTheNextWrite(List<Change> notWritten)
    {
        notWritten.AddRange(_waiting);
        _waiting.Clear();
        JObject current = _current();
        foreach (Change one in notWritten)
        {
            foreach (string key in one.Keys)
            {
                if (_leftToTheTeacher.ContainsKey(key)) continue;
                _notKept[key] = current[key]?.DeepClone();
                _notWritten.Add(key);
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
                // Typed into since: written when that edit ends. One only
                // still with the keyboard is written now: after a close or a
                // quit no later end comes (#986 c).
                bool isTypedSince = !change.HoldsAsItIsIn(current, key);
                if (!_fieldsBeingEdited.ContainsValue(key) || !isTypedSince) together.Take(key, current);
            }
            together.AlsoMakes(change.Folders);
        }
        _waiting.Clear();
        if (together.Keys.Count > 0) _waiting.Add(together);
    }
}

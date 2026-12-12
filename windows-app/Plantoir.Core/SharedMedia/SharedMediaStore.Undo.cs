namespace Plantoir.Core.SharedMedia;

/// <summary>
/// The shared Media store's two keepers of a picture that is still wanted (#912 W7b),
/// as the mac keeps it (<c>SharedMediaStore.swift</c> 954 to 1012 and 1381 to 1421):
/// <list type="bullet">
/// <item>Undo's seam (#899): <see cref="KeepForUndo"/> writes <c>lists\undo-&lt;step&gt;.json</c>,
/// which every sweep on any computer honours for 61 days from its own moment;
/// <see cref="ReleaseForUndo"/> removes it. Nothing calls them yet: the caller is #899's
/// Windows W9 (the Undo of Delete Backup, the mac's U5), at the place marked in
/// <c>BackupDeleter.Delete</c> before the zip leaves (#912 W14).</item>
/// <item><see cref="ForgetWhenFoundUnneeded"/>, called by a small backup being written
/// (step 3), so a picture listed again waits the full time again after that backup is
/// deleted (785b-8 review 1, L1). It sits here rather than beside W7a's record code in
/// <c>SharedMediaStore.Sweep.cs</c> only to keep this row's lines apart from W7a's while
/// both are reviewed; it uses W7a's <see cref="SweepRecord.Read"/> and
/// <see cref="SweepRecord.Encode"/>, never a reader of its own.</item>
/// </list>
/// </summary>
public sealed partial class SharedMediaStore
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The longest step id, in UTF-8 bytes: the mac's.</summary>
    private const int MostStepIdBytes = 200;

    // ---- Functions: Undo's seam ----------------------------------------------------

    /// <summary>
    /// Keeps the store files named by <paramref name="checksums"/> for 61 days from
    /// <paramref name="writtenAt"/>, for a step on the Undo list: called BEFORE the step
    /// deletes or moves a small backup, with the checksums of that backup's list, and
    /// <see cref="ReleaseForUndo"/> when the step leaves the Undo list. Written whole or
    /// not at all, under the store's shared lock, so a sweep either sees all of it or
    /// runs before it. Every failure is <c>CouldNotKeepForUndo</c>, Undo's own sentence,
    /// never "The backup could not be saved." (785b-4, LOW 1); the step id or the
    /// system's words travel in <see cref="SharedMediaProblem.ProgramWords"/> only.
    /// </summary>
    public void KeepForUndo(string stepId, IReadOnlySet<string> checksums, DateTimeOffset writtenAt)
    {
        if (!IsUsableStepId(stepId))
        {
            throw SharedMediaProblem.CouldNotKeepForUndo(stepId);
        }
        try
        {
            CreateStoreFolders();
            using SharedMediaLock storeLock = SharedMediaLock.Shared(LockPath);
            SharedMediaHold hold = new SharedMediaHold
            {
                Kind = SharedMediaHoldKind.Undo,
                Id = stepId,
                WrittenAt = writtenAt,
                Host = _computer,
                Pid = 0,
                Checksums = checksums,
            };
            WriteWhole(hold.Encode(), UndoListPathOf(stepId));
        }
        catch (SharedMediaProblem problem)
        {
            throw SharedMediaProblem.CouldNotKeepForUndo(problem.ProgramWords ?? problem.Message);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw SharedMediaProblem.CouldNotKeepForUndo(error.Message);
        }
    }

    /// <summary>
    /// The step has left the Undo list: its files are kept by nothing of its own any more
    /// (the next sweeps decide, a day apart). A list that cannot be removed is left, as
    /// the mac's <c>try?</c> leaves it; it expires on its own.
    /// </summary>
    public void ReleaseForUndo(string stepId)
    {
        if (!IsUsableStepId(stepId))
        {
            return;
        }
        try
        {
            File.Delete(UndoListPathOf(stepId));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Letters, digits, <c>-</c>, <c>_</c> and <c>.</c>, not starting with <c>.</c>, at most
    /// 200 UTF-8 bytes: Undo's <c>&lt;computer id&gt;-&lt;seq&gt;</c>. ASCII letters and digits
    /// only, as the mac's.
    /// </summary>
    public static bool IsUsableStepId(string id)
    {
        if (id.Length == 0 || id.StartsWith('.') || System.Text.Encoding.UTF8.GetByteCount(id) > MostStepIdBytes)
        {
            return false;
        }
        foreach (char character in id)
        {
            bool isLetterOrDigit = (character >= 'a' && character <= 'z')
                || (character >= 'A' && character <= 'Z')
                || (character >= '0' && character <= '9');
            if (!isLetterOrDigit && character != '-' && character != '_' && character != '.')
            {
                return false;
            }
        }
        return true;
    }

    // ---- Functions: the record, from a backup being written ------------------------

    /// <summary>
    /// Removes <paramref name="checksums"/> from this computer's record of when each store
    /// file was first found unneeded, because a backup being written lists them: they are
    /// needed again. Without this, a picture found unneeded, listed again by a new backup,
    /// and never seen needed by a sweep (every sweep while that backup was here found the
    /// store busy) would keep its old moment, and go at once when that backup is deleted
    /// instead of after the full wait.
    /// <para>Called under the store's shared lock, so no sweep writes the record meanwhile;
    /// two backups written at once on this computer (the app and the MCP server) take
    /// turns through <see cref="SharedMediaLock.RecordTurn(string)"/>, so neither puts back
    /// a moment the other removed. A record that cannot be read or written is left as it
    /// is: the backup is not refused for it.</para>
    /// </summary>
    private void ForgetWhenFoundUnneeded(IReadOnlySet<string> checksums)
    {
        using SharedMediaLock recordTurn = SharedMediaLock.RecordTurn(LockPath);
        SweepRecord record = SweepRecord.Read(ReadBytesOrNull(SweepRecordPath));
        Dictionary<string, DateTimeOffset> since = new(record.UnneededSince, StringComparer.Ordinal);
        bool forgotAny = false;
        foreach (string checksum in checksums)
        {
            string relativePath = checksum.Substring(0, 2) + "/" + checksum;
            if (since.Remove(relativePath))
            {
                forgotAny = true;
            }
        }
        if (!forgotAny)
        {
            return;
        }
        SharedMediaSweepRule.Decision rewritten = new SharedMediaSweepRule.Decision
        {
            KeptEverything = null,
            EntriesToDelete = [],
            ListFilesToRemove = [],
            UnneededSince = since,
            SharedWithAnotherComputer = record.Shared,
            ListsFirstSeen = record.ListsFirstSeen,
        };
        try
        {
            WriteWhole(SweepRecord.Encode(rewritten, _computer), SweepRecordPath);
        }
        catch (SharedMediaProblem) { }   // the mac's try?: the record is left as it was
    }

    private string UndoListPathOf(string stepId) =>
        Path.Combine(StoreFolder, SharedMediaNames.UndoListOf(stepId).Replace('/', Path.DirectorySeparatorChar));
}

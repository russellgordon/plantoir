using System.ComponentModel;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>
/// The seam a Recycle Bin call goes through (#899 W9a; the mac's
/// <c>UndoTrashing</c>): the shell's Recycle Bin in the app
/// (<see cref="UndoSystemRecycleBin"/>), a folder of the test's own in a test,
/// so no test ever reaches the real Recycle Bin.
/// </summary>
internal interface IUndoRecycleBin
{
    /// <summary>
    /// The largest file, in bytes, the Recycle Bin of the drive holding
    /// <paramref name="fullPath"/> takes; null when that drive keeps none (its
    /// Recycle Bin off, or no limit to read). A longer file is never handed to
    /// <see cref="Recycle"/>: the shell would delete it for good.
    /// </summary>
    long? LimitFor(string fullPath);

    /// <summary>
    /// Sends the FILE at <paramref name="fullPath"/> to the Recycle Bin and
    /// gives back where it is now. Throws, having moved nothing;
    /// <see cref="UndoNoRecycleBinException"/> when the shell offered only a
    /// delete for good and it was refused.
    /// </summary>
    string Recycle(string fullPath);

    /// <summary>
    /// The drive (volume) that holds <paramref name="fullPath"/>, so one step
    /// can count what it sends to each drive's Recycle Bin; null when it
    /// cannot be told, and then every such file counts against one total.
    /// </summary>
    string? VolumeFor(string fullPath) => null;
}

/// <summary>
/// The Recycle Bin call refused because the shell offered only a delete for
/// good (<c>PreDeleteItem</c> without <c>TSF_DELETE_RECYCLE_IF_POSSIBLE</c>:
/// the bin turned off between the size check and the call, or a policy):
/// nothing moved. The door answers it as <see cref="UndoOutcomeKind.NoRecycleBin"/>
/// (Round 15 ruling 1: one outcome).
/// </summary>
internal sealed class UndoNoRecycleBinException()
    : IOException("This drive keeps no Recycle Bin.", unchecked((int)0x80004004));

/// <summary>
/// What the size check reads (#899 W9a): the volume that really holds a file,
/// and registry values under the current user and the machine. The system's
/// own in the app (<see cref="UndoSystemRecycleBinSettings"/>), a test's
/// stand-in in a test, so no test sets a real policy.
/// </summary>
internal interface IUndoRecycleBinSettings
{
    /// <summary>The <c>{GUID}</c> of the volume that holds the file at <paramref name="fullPath"/> (junctions on the way followed); null when it cannot be read.</summary>
    string? VolumeOf(string fullPath);

    /// <summary>The size in bytes of the volume that holds the file at <paramref name="fullPath"/>; null when it cannot be read.</summary>
    long? CapacityOf(string fullPath);

    /// <summary>The value <paramref name="name"/> under <c>HKEY_CURRENT_USER\<paramref name="key"/></c>; null when absent.</summary>
    object? UserValue(string key, string name);

    /// <summary>The value <paramref name="name"/> under <c>HKEY_LOCAL_MACHINE\<paramref name="key"/></c>; null when absent.</summary>
    object? MachineValue(string key, string name);
}

/// <summary>The largest file a drive's Recycle Bin takes (step 0's measured rule, and the W9c rider's policies), read through <see cref="IUndoRecycleBinSettings"/>.</summary>
internal static class UndoRecycleBinLimit
{
    internal const string Volumes = @"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume";

    /// <summary>Where Group Policy puts File Explorer's settings, under the user and under the machine.</summary>
    internal const string Policies = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";

    /// <summary>
    /// The limit in bytes; null when the drive keeps no Recycle Bin, or nothing can be read.
    /// Measured in VM A, 2026-12-16 (W9c rider; notes of #899 W9c): the policy
    /// "Do not move deleted files to the Recycle Bin" (<c>NoRecycleFiles</c>)
    /// turns the bin off when it is not 0, the machine's value going first when
    /// present. "Maximum allowed Recycle Bin size" (<c>RecycleBinSize</c>) did
    /// not move the shell's limit in one session, but was never measured after
    /// a sign-out or a restart, and a file must never be deleted for good
    /// without the question (director's rider, 2026-12-16): when it is present,
    /// under the user or the machine, the limit is the SMALLER of
    /// <c>MaxCapacity</c> and that share of the drive's size, and a value that
    /// is not a whole number from 0 to 100, or a drive whose size cannot be
    /// read, counts as no Recycle Bin.
    /// </summary>
    internal static long? For(string fullPath, IUndoRecycleBinSettings settings)
    {
        if (fullPath.StartsWith(@"\\", StringComparison.Ordinal)) return null;
        object? off = settings.MachineValue(Policies, "NoRecycleFiles") ?? settings.UserValue(Policies, "NoRecycleFiles");
        if (off is not null && (off is not int value || value != 0)) return null;
        if (settings.VolumeOf(fullPath) is not { } volume) return null;
        string key = Volumes + @"\" + volume;
        if (settings.UserValue(key, "NukeOnDelete") is int nuke && nuke == 1) return null;
        if (settings.UserValue(key, "MaxCapacity") is not int megabytes) return null;
        long limit = (long)(uint)megabytes * 1048576;
        object?[] sizePolicies = [settings.UserValue(Policies, "RecycleBinSize"), settings.MachineValue(Policies, "RecycleBinSize")];
        foreach (object? sizePolicy in sizePolicies)
        {
            if (sizePolicy is null) continue;
            if (sizePolicy is not int percent || percent < 0 || percent > 100) return null;
            if (settings.CapacityOf(fullPath) is not { } capacity) return null;
            long share = (long)((decimal)capacity * percent / 100);
            if (share < limit) limit = share;
        }
        return limit;
    }
}

internal sealed partial class UndoDoor
{
    // ---- A file sent to the Recycle Bin (opKinds.trash) ---------------------------

    /// <summary>
    /// Sends the FILE at <paramref name="path"/> (inside the draft's working
    /// folder) to the Recycle Bin through <paramref name="bin"/>, as ONE step
    /// holding one <c>trash</c> op (#899 W9a; the mac's
    /// <c>JournaledWrite.perform(trashing:)</c>): <see cref="PerformTrashingEach"/>
    /// with one path, the same answers. A call that fails throws its own error
    /// unchanged and records nothing; a refusal comes back as
    /// <see cref="UndoOutcomeKind.Refused"/>; a file the drive's Recycle Bin
    /// cannot take as <see cref="UndoOutcomeKind.NoRecycleBin"/>.
    /// </summary>
    internal UndoOutcome PerformTrashing(string path, UndoOpsDraft draft, IUndoRecycleBin bin)
    {
        UndoTrashEachOutcome each = PerformTrashingEach([path], draft, bin);
        foreach (UndoNotSent notSent in each.NotSent)
        {
            if (notSent.Error is { } error) ExceptionDispatchInfo.Capture(error).Throw();
        }
        return each.Outcome;
    }

    /// <summary>
    /// Sends each FILE at <paramref name="paths"/> (inside the draft's working
    /// folder) to the Recycle Bin through <paramref name="bin"/>, as ONE step
    /// holding one <c>trash</c> op per file sent, then ONE <c>storeHeld</c> op
    /// for the draft's pictures (#899 W9c; the mac's
    /// <c>JournaledWrite.perform(trashingEach:)</c>, U5b). Each file is judged
    /// as one is: refused before the lock (a folder or link, nothing, something
    /// unreadable), its identity read again inside the lock, the drive's limit
    /// checked (never a delete for good), the call made. A file refused, left
    /// out as <see cref="UndoNotSentCase.NoRecycleBin"/>, or whose call fails is
    /// left out with its own case and never stops the rest. The pictures are
    /// held once, inside the lock, before the first call, and released on every
    /// path that records no step. The begin is written once every call has said
    /// where its file went; a step that cannot be recorded puts every file it
    /// sent back where it was (any that cannot be put back:
    /// <see cref="UndoOutcomeKind.InTheRecycleBinWithoutAStep"/>, naming where
    /// the first is). In shadow, when the list cannot take the step, each file
    /// still to go is sent with no record and ONE could-not-record trail line
    /// is written (<c>rule.shadow</c>; the mac's <c>trashWithoutARecord</c>).
    /// <c>draft.Ops</c> is not read.
    /// </summary>
    internal UndoTrashEachOutcome PerformTrashingEach(IReadOnlyList<string> paths, UndoOpsDraft draft, IUndoRecycleBin bin)
    {
        var result = new UndoTrashEachOutcome();
        if (draft.WorkingFolder is not { } root)
        {
            foreach (string path in paths) result.NotSent.Add(UndoNotSent.For(path, new UndoRefusal(UndoRefusalKind.NotReadable)));
            result.Outcome = new UndoOutcome(UndoOutcomeKind.Refused, Refusal: new UndoRefusal(UndoRefusalKind.NotReadable));
            return result;
        }
        // Refused before the lock, path by path.
        var candidates = new List<string>();
        foreach (string path in paths)
        {
            if (!UndoPath.IsWithinTheRules(path) || !UndoPlaces.StaysInside(root, path))
            {
                result.NotSent.Add(UndoNotSent.For(path, new UndoRefusal(UndoRefusalKind.NotReadable)));
                continue;
            }
            if (RefusalBeforeTheCall(UndoFileIdentity.ReadingAt(FullPath(root, path)), path) is { } before)
            {
                result.NotSent.Add(UndoNotSent.For(path, before));
                continue;
            }
            candidates.Add(path);
        }
        if (candidates.Count == 0)
        {
            result.Outcome = OutcomeWithNothingSent(result.NotSent);
            return result;
        }

        JsonObject header = Header(draft.ActionKey, draft.ActionArguments, draft.MadeBy, draft.Course, draft.Section, draft.Class, draft.Holds);
        JsonObject folder;
        try
        {
            string identifier = new FolderIdentityFile(Path.Combine(root, "courses", ".internal", "folder-id"), _journal.Clock).ReadOrMake()
                ?? throw new UndoJournalException(UndoJournalFailure.CouldNotWrite, "The working folder's identifier could not be read or made.");
            folder = new JsonObject { ["id"] = identifier, ["pathAtTheTime"] = root };
        }
        catch (Exception error) when (IsAFailureOfTheList(error))
        {
            if (!Live) return SendWithoutARecord(candidates, root, result, draft, bin, error);
            return NothingRecorded(candidates, result, UndoOutcomeKind.CouldNotRecordTheStep, UndoNotSentCase.CouldNotBeRecorded);
        }

        if (Live) Recover();
        bool holdFailed = false;
        string? heldStepId = null;
        string? leftInTheBinAt = null;
        var notSentInside = new List<UndoNotSent>();
        var sent = new List<string>();
        long? seq;
        // Every path that records no step removes the hold it wrote.
        void ReleaseIfHeld()
        {
            if (heldStepId is not null) ReleaseTheHold(root, heldStepId);
            heldStepId = null;
        }
        try
        {
            seq = _journal.WithLock<long?>(writer =>
            {
                UndoRecovery.Run(writer, _journal, _mode, trySwapsNow: false, leavingStepsThatRederive: true, _maintainers, _trail, _seams, _places);
                if (Live && UndoRecovery.DeadStepThatKeepsAFileTrue(writer, _journal, draft.Course) is not null)
                    throw new AnotherChangeIsUnderWayException();
                long next = writer.Folded.NextSeq;
                // One clock read: the hold's writtenAt is the step's madeAt (opKinds.storeHeld).
                DateTimeOffset madeAt = _journal.Now;
                // The step's pictures are held ONCE, before the first call
                // (#899 W9b; the mac's U5d): a hold that cannot be written
                // refuses the step with nothing sent (in shadow, the files go
                // with no record), and every path below that records no step
                // removes the hold.
                var heldOps = new JsonArray();
                if (draft.PicturesToHold.Count > 0)
                {
                    try { heldStepId = HoldThePictures(root, next, draft.PicturesToHold, heldOps, madeAt); }
                    catch (UndoJournalException) when (Live) { holdFailed = true; return null; }
                }
                // Anything that escapes from here on releases the hold while
                // the lock is still held: once it is given up, another window
                // could take this number and write its own hold under it
                // (Win-8 review LOW 1).
                try
                {
                    // Each file, one call each; a file left out never stops the rest.
                    var trashOps = new JsonArray();
                    var sentHere = new List<(string Path, string Place, string Resulting)>();
                    var identities = new List<UndoTrashIdentity>();
                    // What this step has sent to each drive's Recycle Bin: no
                    // file of the step may push another of it out (the shell
                    // deletes older items for good to make room, Win-7's step 0).
                    var sentToTheDrive = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                    foreach (string path in candidates)
                    {
                        string place = FullPath(root, path);
                        // Read again inside the lock: the identity the op records
                        // is the file's just before the call.
                        UndoIdentityReading reading = UndoFileIdentity.ReadingAt(place);
                        if (RefusalBeforeTheCall(reading, path) is { } changed) { notSentInside.Add(UndoNotSent.For(path, changed)); continue; }
                        UndoTrashIdentity identity = reading.Identity!;
                        // The size check (Round 15 ruling 1): never a delete for
                        // good, and never past what the drive's Recycle Bin
                        // takes with this step's earlier files in it.
                        string drive = bin.VolumeFor(place) ?? "";
                        sentToTheDrive.TryGetValue(drive, out long alreadySent);
                        if (bin.LimitFor(place) is not { } limit || identity.Size > limit - alreadySent)
                        {
                            notSentInside.Add(new UndoNotSent(path, UndoNotSentCase.NoRecycleBin));
                            continue;
                        }
                        string resulting;
                        try { resulting = bin.Recycle(place); }
                        catch (UndoNoRecycleBinException) { notSentInside.Add(new UndoNotSent(path, UndoNotSentCase.NoRecycleBin)); continue; }
                        catch (Exception error) { notSentInside.Add(new UndoNotSent(path, UndoNotSentCase.CallFailed, error)); continue; }

                        var opJson = new JsonObject
                        {
                            ["kind"] = UndoOp.Trash, ["path"] = path, ["resultingPath"] = resulting,
                            ["identity"] = new JsonObject { ["size"] = identity.Size, ["fileNumber"] = identity.FileNumber, ["modified"] = identity.Modified },
                        };
                        UndoOp op = UndoLineOps.Read(opJson);
                        // A file no reader could undo is never in the step: it
                        // goes back where it was.
                        if (!op.Readable || !IsOutside(root, resulting) || UndoCheck.TrashPairState(place, resulting, identity) != UndoOpState.After)
                        {
                            if (UndoSwap.Rename(resulting, place, replace: false, _seams) == 0)
                                notSentInside.Add(UndoNotSent.For(path, new UndoRefusal(UndoRefusalKind.NotReadable)));
                            else leftInTheBinAt ??= resulting;
                            continue;
                        }
                        trashOps.Add(opJson);
                        sentHere.Add((path, place, resulting));
                        identities.Add(identity);
                        sentToTheDrive[drive] = alreadySent + identity.Size;
                    }
                    // Once more before the step is recorded: every file sent is
                    // still in the Recycle Bin. One that is not is left out of
                    // the step: put back where it was when it can be, else told
                    // as no longer at its place (Win-9 review, For Russell).
                    var trashOpsStillThere = new JsonArray();
                    var sentStillThere = new List<(string Path, string Place, string Resulting)>();
                    for (int index = 0; index < sentHere.Count; index++)
                    {
                        (string Path, string Place, string Resulting) each = sentHere[index];
                        if (UndoCheck.TrashPairState(each.Place, each.Resulting, identities[index]) == UndoOpState.After)
                        {
                            trashOpsStillThere.Add(trashOps[index]!.DeepClone());
                            sentStillThere.Add(each);
                            continue;
                        }
                        if (File.Exists(each.Resulting) && UndoSwap.Rename(each.Resulting, each.Place, replace: false, _seams) == 0)
                            notSentInside.Add(UndoNotSent.For(each.Path, new UndoRefusal(UndoRefusalKind.NotReadable)));
                        else
                            notSentInside.Add(UndoNotSent.For(each.Path, new UndoRefusal(UndoRefusalKind.ChangedSince, each.Path)));
                    }
                    trashOps = trashOpsStillThere;
                    sentHere = sentStillThere;
                    if (trashOps.Count == 0) { ReleaseIfHeld(); return null; }
                    // The trash ops, then the one storeHeld op (opKinds.storeHeld).
                    var stepOps = new JsonArray();
                    foreach (JsonNode? trashOp in trashOps) stepOps.Add(trashOp!.DeepClone());
                    foreach (JsonNode? heldOp in heldOps) stepOps.Add(heldOp!.DeepClone());
                    // The hold is released only when the begin line was never
                    // written: one appended but not made durable is on the list,
                    // and its step keeps its hold (the mac's late-3 review LOW).
                    bool beginWritten = false;
                    try
                    {
                        writer.Append(BeginLine(next, header, folder, stepOps, madeAt));
                        beginWritten = true;
                        writer.Sync();
                    }
                    catch (Exception error) when (IsAFailureOfTheList(error))
                    {
                        if (beginWritten) heldStepId = null;
                        else ReleaseIfHeld();
                        bool allBack = true;
                        foreach ((string Path, string Place, string Resulting) each in sentHere)
                        {
                            if (UndoSwap.Rename(each.Resulting, each.Place, replace: false, _seams) != 0)
                            {
                                allBack = false;
                                leftInTheBinAt ??= each.Resulting;
                            }
                        }
                        // Every file back: the step could not be recorded (in
                        // shadow, each goes again with no record, below).
                        if (allBack) ExceptionDispatchInfo.Capture(error).Throw();
                        return null;
                    }
                    heldStepId = null;   // recorded: the step keeps its hold
                    foreach ((string Path, string Place, string Resulting) each in sentHere) sent.Add(each.Path);
                    return next;
                }
                catch
                {
                    ReleaseIfHeld();
                    throw;
                }
            }, inShadow: !Live);
        }
        catch (AnotherChangeIsUnderWayException)
        {
            return NothingRecorded(candidates, result, UndoOutcomeKind.AnotherChangeIsUnderWay, UndoNotSentCase.AnotherChangeIsUnderWay);
        }
        catch (Exception error) when (IsAFailureOfTheList(error))
        {
            if (leftInTheBinAt is { } stranded)
            {
                result.NotSent.AddRange(notSentInside);
                result.Outcome = new UndoOutcome(UndoOutcomeKind.InTheRecycleBinWithoutAStep) { ResultingPath = stranded };
                return result;
            }
            if (!Live)
            {
                result.NotSent.AddRange(notSentInside);
                return SendWithoutARecord(candidates, root, result, draft, bin, error);
            }
            return NothingRecorded(candidates, result, UndoOutcomeKind.CouldNotRecordTheStep, UndoNotSentCase.CouldNotBeRecorded);
        }
        if (holdFailed) return NothingRecorded(candidates, result, UndoOutcomeKind.CouldNotRecordTheStep, UndoNotSentCase.CouldNotBeRecorded);
        result.NotSent.AddRange(notSentInside);
        if (seq is not { } made)
        {
            result.Outcome = leftInTheBinAt is { } left
                ? new UndoOutcome(UndoOutcomeKind.InTheRecycleBinWithoutAStep) { ResultingPath = left }
                : OutcomeWithNothingSent(result.NotSent);
            return result;
        }
        Finish(made, "applied", null, null);
        result.Sent.AddRange(sent);
        result.Outcome = new UndoOutcome(UndoOutcomeKind.Applied, made);
        return result;
    }

    /// <summary>No step and nothing sent: each candidate left out with <paramref name="why"/>, the step's outcome <paramref name="kind"/>.</summary>
    private static UndoTrashEachOutcome NothingRecorded(List<string> candidates, UndoTrashEachOutcome result, UndoOutcomeKind kind, UndoNotSentCase why)
    {
        foreach (string path in candidates) result.NotSent.Add(new UndoNotSent(path, why));
        result.Outcome = new UndoOutcome(kind);
        return result;
    }

    /// <summary>
    /// The step's outcome when no file went and the list took no part: every
    /// file left out for no Recycle Bin, <see cref="UndoOutcomeKind.NoRecycleBin"/>;
    /// every file refused, the first refusal; otherwise nothing changed.
    /// </summary>
    private static UndoOutcome OutcomeWithNothingSent(List<UndoNotSent> notSent)
    {
        bool allNoRecycleBin = notSent.Count > 0;
        UndoRefusal? firstRefusal = null;
        bool allRefused = notSent.Count > 0;
        foreach (UndoNotSent each in notSent)
        {
            if (each.Case != UndoNotSentCase.NoRecycleBin) allNoRecycleBin = false;
            if (each.Refusal is null) allRefused = false;
            firstRefusal ??= each.Refusal;
        }
        if (allNoRecycleBin) return new UndoOutcome(UndoOutcomeKind.NoRecycleBin);
        if (allRefused) return new UndoOutcome(UndoOutcomeKind.Refused, Refusal: firstRefusal);
        return new UndoOutcome(UndoOutcomeKind.ChangedNothing);
    }

    /// <summary>
    /// Shadow only (the mac's <c>trashWithoutARecord</c>): the list could not
    /// take the step, so each candidate not already left out goes to the
    /// Recycle Bin with no record, as it would with no list at all, and ONE
    /// trail line says so (<c>wentAhead</c>, or <c>nothingWasChanged</c> when
    /// none went). The size check still comes first: never a delete for good.
    /// </summary>
    private UndoTrashEachOutcome SendWithoutARecord(List<string> candidates, string root, UndoTrashEachOutcome result, UndoOpsDraft draft,
                                                    IUndoRecycleBin bin, Exception problem)
    {
        bool sentAny = false;
        var sentToTheDrive = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in candidates)
        {
            bool settled = false;
            foreach (UndoNotSent each in result.NotSent)
            {
                if (each.Path == path) settled = true;
            }
            if (settled) continue;
            string place = FullPath(root, path);
            UndoIdentityReading reading = UndoFileIdentity.ReadingAt(place);
            if (RefusalBeforeTheCall(reading, path) is { } changed) { result.NotSent.Add(UndoNotSent.For(path, changed)); continue; }
            string drive = bin.VolumeFor(place) ?? "";
            sentToTheDrive.TryGetValue(drive, out long alreadySent);
            if (bin.LimitFor(place) is not { } limit || reading.Identity!.Size > limit - alreadySent)
            {
                result.NotSent.Add(new UndoNotSent(path, UndoNotSentCase.NoRecycleBin));
                continue;
            }
            try
            {
                bin.Recycle(place);
                result.Sent.Add(path);
                sentAny = true;
                sentToTheDrive[drive] = alreadySent + reading.Identity!.Size;
            }
            catch (UndoNoRecycleBinException) { result.NotSent.Add(new UndoNotSent(path, UndoNotSentCase.NoRecycleBin)); }
            catch (Exception error) { result.NotSent.Add(new UndoNotSent(path, UndoNotSentCase.CallFailed, error)); }
        }
        UndoUnrecordedChange change = sentAny ? UndoUnrecordedChange.WentAhead : UndoUnrecordedChange.NothingWasChanged;
        _trail?.Invoke(new UndoTrailLine(ActivityTrail.Event.UndoCouldNotRecordAStep, draft.Course, draft.Section,
                                         UndoTrail.CouldNotRecordWords(draft.ActionKey, WordFor(problem), change)));
        result.Outcome = sentAny ? new UndoOutcome(UndoOutcomeKind.AppliedWithoutARecord) : OutcomeWithNothingSent(result.NotSent);
        return result;
    }

    /// <summary>What refuses a trash before its call: a folder or a link (not readable), nothing (changed since), something unreadable (cannot tell now); null for a file.</summary>
    private static UndoRefusal? RefusalBeforeTheCall(UndoIdentityReading reading, string path) => reading.Kind switch
    {
        UndoIdentityReadingKind.File => null,
        UndoIdentityReadingKind.NotAFile => new UndoRefusal(UndoRefusalKind.NotReadable),
        UndoIdentityReadingKind.Absent => new UndoRefusal(UndoRefusalKind.ChangedSince, path),
        _ => new UndoRefusal(UndoRefusalKind.CannotTellNow, path),
    };

    /// <summary>Whether a Recycle Bin place is outside the working folder (<c>opKinds.trash</c>: outside every working folder).</summary>
    private static bool IsOutside(string root, string resulting)
    {
        string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        return !Path.GetFullPath(resulting).StartsWith(folder, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Why one file asked for was not sent to the Recycle Bin (#899 W9c): the
/// mac's four <c>notMoved</c> keys, "no longer at its place" (the system's own
/// sentence), no Recycle Bin, and a call that failed (its error kept). The
/// words are the caller's (W9d); this is the case only.
/// </summary>
internal enum UndoNotSentCase
{
    /// <summary>The step could not be recorded (the mac's <c>notMoved.couldNotRecord</c>).</summary>
    CouldNotBeRecorded,
    /// <summary>Another change is under way (the mac's <c>notMoved.anotherChange</c>).</summary>
    AnotherChangeIsUnderWay,
    /// <summary>Something at the path could not be read just now: <c>cannotTellNow</c>.</summary>
    CouldNotBeReadJustNow,
    /// <summary>A folder or a link, not a file Undo can bring back: <c>notReadable</c>.</summary>
    NotAFileUndoCanBringBack,
    /// <summary>Nothing at the path any more: <c>changedSince</c> (the system's own no-such-file sentence).</summary>
    NoLongerAtItsPlace,
    /// <summary>The drive's Recycle Bin cannot take it (off, or the file over its limit), never handed to the call (Round 15 ruling 1).</summary>
    NoRecycleBin,
    /// <summary>The Recycle Bin call failed, having moved nothing; <see cref="UndoNotSent.Error"/> is its error, unchanged.</summary>
    CallFailed,
}

/// <summary>One file asked for and not sent, with its case (and the refusal or the call's error behind it).</summary>
internal sealed record UndoNotSent(string Path, UndoNotSentCase Case, Exception? Error = null, UndoRefusal? Refusal = null)
{
    // ---- Functions -----------------------------------------------------------------

    /// <summary>A file refused with <paramref name="refusal"/>, as the mac's <c>whyNotMoved(refusal:)</c> maps it.</summary>
    internal static UndoNotSent For(string path, UndoRefusal refusal) => new(path, refusal.Kind switch
    {
        UndoRefusalKind.ChangedSince => UndoNotSentCase.NoLongerAtItsPlace,
        UndoRefusalKind.NotReadable => UndoNotSentCase.NotAFileUndoCanBringBack,
        _ => UndoNotSentCase.CouldNotBeReadJustNow,
    }, Refusal: refusal);
}

/// <summary>What one door call for several files did (#899 W9c; the mac's <c>UndoTrashEachOutcome</c>).</summary>
internal sealed class UndoTrashEachOutcome
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The step's outcome: <see cref="UndoOutcomeKind.Applied"/> when at least one file went in a step.</summary>
    internal UndoOutcome Outcome { get; set; } = new(UndoOutcomeKind.ChangedNothing);

    /// <summary>The paths sent, in the order asked.</summary>
    internal List<string> Sent { get; } = [];

    /// <summary>Each path asked for that was not sent, with its case.</summary>
    internal List<UndoNotSent> NotSent { get; } = [];
}

/// <summary>
/// The shell's Recycle Bin (#899 W9a step 0, measured in VM B on 2026-12-13 and
/// 2026-12-15): one file through <c>IFileOperation</c> with no dialog, the place
/// it went from <c>PostDeleteItem</c>'s new item, and two guards against a
/// delete for good. The limit, read before the call (<see cref="UndoRecycleBinLimit"/>
/// through <see cref="UndoSystemRecycleBinSettings"/>), is none when Group
/// Policy turns the Recycle Bin off (<c>NoRecycleFiles</c> not 0), else the file's own volume's
/// <c>HKCU\...\Explorer\BitBucket\Volume\{volume GUID}</c> <c>MaxCapacity</c> in
/// megabytes (none when <c>NukeOnDelete</c> is 1 or no value can be read); the
/// shell deletes for good exactly a file LONGER than it. A delete the shell
/// offers without <c>TSF_DELETE_RECYCLE_IF_POSSIBLE</c> is answered
/// <c>E_ABORT</c> and thrown as <see cref="UndoNoRecycleBinException"/>. No
/// test uses this type.
/// </summary>
internal sealed class UndoSystemRecycleBin : IUndoRecycleBin
{
    public long? LimitFor(string fullPath) =>
        OperatingSystem.IsWindows() ? UndoRecycleBinLimit.For(fullPath, new UndoSystemRecycleBinSettings()) : null;

    public string? VolumeFor(string fullPath) => new UndoSystemRecycleBinSettings().VolumeOf(fullPath);

    public string Recycle(string fullPath)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("The Recycle Bin is Windows' own.");
        string? resulting = null;
        Exception? failure = null;
        // The shell's file operation on a thread of its own, single-threaded
        // apartment, as step 0 ran it.
        var thread = new Thread(() =>
        {
            try { resulting = RecycleHere(fullPath); }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        return resulting!;
    }

    /// <summary>
    /// The failure the shell's answer means, or null for none (Win-10 review
    /// LOW 1): a file another program holds open is the system's own
    /// sharing-violation sentence (<c>Win32Exception(32)</c>), whether
    /// <c>PerformOperations</c> or <c>PostDeleteItem</c> says so; any other
    /// Win32 code is the system's own sentence for it; never "Exception from
    /// HRESULT".
    /// </summary>
    internal static Exception? FailureFor(int performResult, int postResult)
    {
        if (IsSharingViolation(postResult) || IsSharingViolation(performResult))
            return new IOException(new Win32Exception(ErrorSharingViolation).Message, unchecked((int)0x80070020));
        int failed = performResult != 0 ? performResult : postResult < 0 ? postResult : 0;
        if (failed == 0) return null;
        if ((failed & unchecked((int)0xFFFF0000)) == unchecked((int)0x80070000))
            return new IOException(new Win32Exception(failed & 0xFFFF).Message, failed);
        return Marshal.GetExceptionForHR(failed);
    }

    private const int ErrorSharingViolation = 32;

    /// <summary>ERROR_SHARING_VIOLATION as an HRESULT, or the copy engine's own sharing-violation codes (source and destination).</summary>
    private static bool IsSharingViolation(int result) =>
        result == unchecked((int)0x80070020) || SharingViolationCodes.Contains(result);

    /// <summary>
    /// The copy engine's sharing-violation HRESULT, measured in VM B on
    /// 2026-12-16 (<c>vm-tools/guest/899-w9e-held-open-measure.ps1</c>): a file
    /// another program holds open, with any share mode (None, Read,
    /// ReadWrite), answers 0x80270027 from both <c>PerformOperations</c> and
    /// <c>PostDeleteItem</c>, the file left where it was.
    /// </summary>
    private static readonly HashSet<int> SharingViolationCodes = [unchecked((int)0x80270027)];

    private static string RecycleHere(string fullPath)
    {
        Type type = Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09"), throwOnError: true)!;
        var operation = (IFileOperation)Activator.CreateInstance(type)!;
        try
        {
            var sink = new Sink();
            operation.SetOperationFlags(Flags);
            SHCreateItemFromParsingName(fullPath, IntPtr.Zero, typeof(IShellItem).GUID, out IShellItem item);
            operation.DeleteItem(item, sink);
            int result = operation.PerformOperations();
            // The second guard first: its E_ABORT is the refused delete for
            // good, the door's NoRecycleBin, not an error of the call.
            if (sink.Refused) throw new UndoNoRecycleBinException();
            if (FailureFor(result, sink.PostResult) is { } failure) throw failure;
            if (string.IsNullOrEmpty(sink.NewPath)) throw new IOException("The Recycle Bin did not say where the file went.");
            return sink.NewPath;
        }
        finally { Marshal.ReleaseComObject(operation); }
    }

    // FOF_SILENT, FOF_NOCONFIRMATION, FOF_ALLOWUNDO, FOF_NOCONFIRMMKDIR, FOF_NOERRORUI,
    // FOFX_EARLYFAILURE, FOFX_RECYCLEONDELETE; never FOF_WANTNUKEWARNING (a dialog).
    private const uint Flags = 0x4 | 0x10 | 0x40 | 0x200 | 0x400 | 0x100000 | 0x80000;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr context, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItem item);

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IShellItem
    {
        void BindToHandler(IntPtr context, ref Guid handler, ref Guid riid, out IntPtr result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint form, out IntPtr name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IShellItem other, uint hint, out int order);
    }

    [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IFileOperationProgressSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int result);
        [PreserveSig] int PreRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName);
        [PreserveSig] int PostRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, int result, IShellItem created);
        [PreserveSig] int PreMoveItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string newName);
        [PreserveSig] int PostMoveItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string newName, int result, IShellItem created);
        [PreserveSig] int PreCopyItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string newName);
        [PreserveSig] int PostCopyItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string newName, int result, IShellItem created);
        [PreserveSig] int PreDeleteItem(uint flags, IShellItem item);
        [PreserveSig] int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem created);
        [PreserveSig] int PreNewItem(uint flags, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string newName);
        [PreserveSig] int PostNewItem(uint flags, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string newName, [MarshalAs(UnmanagedType.LPWStr)] string template, uint attributes, int result, IShellItem created);
        [PreserveSig] int UpdateProgress(uint total, uint soFar);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }

    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IFileOperation
    {
        void Advise(IFileOperationProgressSink sink, out uint cookie);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
        void SetProgressDialog(IntPtr dialog);
        void SetProperties(IntPtr properties);
        void SetOwnerWindow(IntPtr owner);
        void ApplyPropertiesToItem(IShellItem item);
        void ApplyPropertiesToItems([MarshalAs(UnmanagedType.IUnknown)] object items);
        void RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, IFileOperationProgressSink sink);
        void RenameItems([MarshalAs(UnmanagedType.IUnknown)] object items, [MarshalAs(UnmanagedType.LPWStr)] string newName);
        void MoveItem(IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string newName, IFileOperationProgressSink sink);
        void MoveItems([MarshalAs(UnmanagedType.IUnknown)] object items, IShellItem folder);
        void CopyItem(IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string copyName, IFileOperationProgressSink sink);
        void CopyItems([MarshalAs(UnmanagedType.IUnknown)] object items, IShellItem folder);
        void DeleteItem(IShellItem item, IFileOperationProgressSink sink);
        void DeleteItems([MarshalAs(UnmanagedType.IUnknown)] object items);
        void NewItem(IShellItem folder, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string template, IFileOperationProgressSink sink);
        [PreserveSig] int PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    /// <summary>Refuses a delete offered without <c>TSF_DELETE_RECYCLE_IF_POSSIBLE</c> (0x80), and keeps where the file went.</summary>
    [ComVisible(true)]
    private sealed class Sink : IFileOperationProgressSink
    {
        internal bool Refused;
        internal string NewPath = "";
        internal int PostResult;

        public int PreDeleteItem(uint flags, IShellItem item)
        {
            if ((flags & 0x80) != 0) return 0;
            Refused = true;
            return unchecked((int)0x80004004);   // E_ABORT: never a delete for good
        }

        public int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem created)
        {
            PostResult = result;
            if (created is null) return 0;
            created.GetDisplayName(0x80058000, out IntPtr name);   // SIGDN_FILESYSPATH
            NewPath = Marshal.PtrToStringUni(name) ?? "";
            Marshal.FreeCoTaskMem(name);
            return 0;
        }

        public int StartOperations() => 0;
        public int FinishOperations(int result) => 0;
        public int PreRenameItem(uint flags, IShellItem item, string newName) => 0;
        public int PostRenameItem(uint flags, IShellItem item, string newName, int result, IShellItem created) => 0;
        public int PreMoveItem(uint flags, IShellItem item, IShellItem folder, string newName) => 0;
        public int PostMoveItem(uint flags, IShellItem item, IShellItem folder, string newName, int result, IShellItem created) => 0;
        public int PreCopyItem(uint flags, IShellItem item, IShellItem folder, string newName) => 0;
        public int PostCopyItem(uint flags, IShellItem item, IShellItem folder, string newName, int result, IShellItem created) => 0;
        public int PreNewItem(uint flags, IShellItem folder, string newName) => 0;
        public int PostNewItem(uint flags, IShellItem folder, string newName, string template, uint attributes, int result, IShellItem created) => 0;
        public int UpdateProgress(uint total, uint soFar) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;
    }
}

/// <summary>The system's own <see cref="IUndoRecycleBinSettings"/>: the registry, and the volume of the file. No test uses this type.</summary>
internal sealed class UndoSystemRecycleBinSettings : IUndoRecycleBinSettings
{
    public string? VolumeOf(string fullPath)
    {
        if (!OperatingSystem.IsWindows()) return null;
        // The volume that really holds the file, read from the file's own
        // handle (junctions and mount points on the way followed), never from
        // the path's drive letter (W9a review, LOW 3).
        using SafeFileHandle handle = CreateFileW(UndoLock.LongPath(fullPath), 0, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid) return null;
        var name = new StringBuilder(1024);
        uint length = GetFinalPathNameByHandleW(handle, name, (uint)name.Capacity, VolumeNameGuid);
        if (length == 0 || length >= name.Capacity) return null;
        return GuidIn(name.ToString());
    }

    public long? CapacityOf(string fullPath)
    {
        if (!OperatingSystem.IsWindows()) return null;
        // The folder that holds the file: the size of the volume it is on
        // (mount points on the way followed by the call).
        string? folder = Path.GetDirectoryName(fullPath);
        if (folder is null) return null;
        if (!GetDiskFreeSpaceExW(UndoLock.LongPath(folder) + @"\", out _, out ulong total, out _)) return null;
        if (total == 0 || total > long.MaxValue) return null;
        return (long)total;
    }

    public object? UserValue(string key, string name)
    {
        if (!OperatingSystem.IsWindows()) return null;
        using RegistryKey? opened = Registry.CurrentUser.OpenSubKey(key);
        return opened?.GetValue(name);
    }

    public object? MachineValue(string key, string name)
    {
        if (!OperatingSystem.IsWindows()) return null;
        using RegistryKey? opened = Registry.LocalMachine.OpenSubKey(key);
        return opened?.GetValue(name);
    }

    /// <summary>The <c>{GUID}</c> inside a volume name such as <c>\\?\Volume{GUID}\</c>; null when there is none.</summary>
    private static string? GuidIn(string volume)
    {
        int open = volume.IndexOf('{');
        int close = volume.IndexOf('}');
        if (open < 0 || close < open) return null;
        return volume[open..(close + 1)];
    }

    private const uint ShareAll = 0x7;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;
    private const uint VolumeNameGuid = 0x1;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceExW(string directory, out ulong freeToCaller, out ulong total, out ulong free);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder path, uint length, uint flags);
}

using System.Security.Cryptography;
using System.Text;

namespace Plantoir.Core.Undo;

/// <summary>
/// One page a check puts back from a kept original (<see cref="UndoCheck.Plan"/>'s
/// <c>keptOriginalUsed</c>; the mac's <c>UndoKeptOriginalUse</c>): the content
/// taken from it, the hash the other direction wants there (null: no file),
/// and what the page holds at that op, which the swap sets aside.
/// </summary>
internal sealed record UndoKeptOriginalUse(string Path, byte[] Kept, string? OtherSha, UndoCurrent Outgoing);

/// <summary>
/// What a put-back from kept originals could not write back into the list
/// (<see cref="UndoRecovery.StoreWhatKeptOriginalsGive"/>): the pages whose
/// outgoing content the list did not take (the swap keeps it beside them), and
/// the hashes of kept originals' bytes it did not take (no tidy removes a kept
/// original holding one; the second review of U3c, MEDIUM).
/// </summary>
internal sealed record UndoWhatTheListCouldNotTake(IReadOnlySet<string> OutgoingOf, IReadOnlySet<string> KeptOriginalsHolding)
{
    internal static readonly UndoWhatTheListCouldNotTake Nothing = new(new HashSet<string>(), new HashSet<string>());

    /// <summary>Whether the list took everything.</summary>
    internal bool IsEmpty => OutgoingOf.Count == 0 && KeptOriginalsHolding.Count == 0;
}

/// <summary>
/// What is at an op's path now, as the check sees it (#899, W1).
///
/// <para><see cref="CannotReadNow"/> is Windows' own case and the reason this
/// type exists rather than a nullable byte array. A page another program holds
/// with no read sharing (<c>FileShare.None</c>), a cloud file that is not
/// available offline, a network share that dropped: the read FAILS, and the
/// page has not been changed by anyone. Reading that failure as "changed since"
/// would make ruling 13 clear the WHOLE list for a file that was merely busy.
/// So it is refused, the file named, nothing on the list changed, to be
/// tried again, in one of two ways (<see cref="UndoCheck.StateOf"/>). A
/// sharing or lock violation (32, 33: another program has it open) ends the
/// way the contract's <c>fileIsInUse</c> ends (<c>stepCases</c>,
/// <c>rule.recovery</c>'s "a file is in use", the everyday case on Windows);
/// the contract has no check case for it, and the proposed cases are the plan
/// review's D1, amended. Every other failed read (access denied, a cloud file
/// not downloaded yet, a network share that dropped, a disk error) is the
/// contract's <c>cannotTell</c> (<c>checkCasesHow</c>, the director's ruling on
/// U2b's review, 2026-11-19, confirmed by Russell: "a teacher file Undo cannot
/// read at check time" is refused <c>cannotTellNow</c>, the list kept).</para>
/// </summary>
internal abstract record UndoCurrent
{
    private UndoCurrent() { }

    internal sealed record Absent : UndoCurrent;
    internal sealed record Folder : UndoCurrent;
    /// <summary>A symbolic link or junction at the path (<see cref="UndoLinks.Look(string)"/>), as recovery judges a page's place (<see cref="ReadWithoutFollowingALink"/>): not a file, never read through (the mac's <c>UndoItem.notAFile</c>, lstat).</summary>
    internal sealed record NotAFile : UndoCurrent;
    internal sealed record Bytes(byte[] Content) : UndoCurrent;
    internal sealed record CannotReadNow(int ErrorCode) : UndoCurrent;

    /// <summary>
    /// Reads what is at this path, asking only to READ and sharing everything
    /// (<c>FileShare.ReadWrite | FileShare.Delete</c>), so a check never stands
    /// in the way of the teacher's editor or of another process's swap. It
    /// never asks for write or delete access: a probe that did would call
    /// every page Obsidian has open "cannot read now" (the plan review's M2,
    /// measured: a <c>FileShare.ReadWrite</c> holder does not stop a read).
    /// </summary>
    /// <param name="open">A seam for tests (a cloud or network failure); the real open by default.</param>
    internal static UndoCurrent Read(string fullPath, Func<string, Stream>? open = null)
    {
        if (Directory.Exists(fullPath)) return new Folder();
        try
        {
            using Stream stream = open is null
                ? new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)
                : open(fullPath);
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return new Bytes(memory.ToArray());
        }
        catch (FileNotFoundException) { return new Absent(); }
        catch (DirectoryNotFoundException) { return new Absent(); }
        catch (UnauthorizedAccessException exception)
        {
            // A folder that appeared between the two looks, or an access
            // denial: neither is a change by hand.
            if (Directory.Exists(fullPath)) return new Folder();
            return new CannotReadNow(exception.HResult & 0xFFFF);
        }
        catch (IOException exception)
        {
            // A sharing or lock violation (32, 33), a cloud file not available
            // offline (the 362 to 400 range), a network error: the page is
            // there and has not been read, which is not the same as changed.
            if (!File.Exists(fullPath) && !Directory.Exists(fullPath) && IsNotFound(exception)) return new Absent();
            return new CannotReadNow(exception.HResult & 0xFFFF);
        }
    }

    /// <summary>
    /// <see cref="Read"/> as recovery judges a page op's place (<see cref="UndoRecovery.FileStates"/>)
    /// and as every tidy judges whether a kept original is a copy of its place
    /// (<see cref="UndoSwap.IsACopyOfItsPlace"/>, review 2 of window D):
    /// a link there (<see cref="UndoLinks.Look(string)"/>, the one test of a
    /// link) is <see cref="NotAFile"/>, and what it leads to is never read as
    /// the page, as the mac's <c>UndoItem.read</c> (lstat) calls it
    /// <c>notAFile</c>. Read through, a link the mac writes
    /// (<c>../library/Day 2.md</c>) was cannot tell, and the page a step
    /// removed stayed hidden (#899 W8b-21c2); a link Windows writes was judged
    /// by its target's bytes. The door's plan and the swap's re-read read a
    /// page through its link, so with the switch off a step on a linked page
    /// is written through it.
    /// </summary>
    /// <param name="look">A seam for tests (a reparse tag that cannot be read); <see cref="UndoLinks.Look(string)"/> by default.</param>
    internal static UndoCurrent ReadWithoutFollowingALink(string fullPath, Func<string, UndoLinks.What>? look = null) =>
        (look is null ? UndoLinks.Look(fullPath) : look(fullPath)) switch
        {
            UndoLinks.What.Link => new NotAFile(),
            // A reparse point whose tag cannot be read is never read through
            // (review 3 of the 21a line, LOW 1; the mac's failing lstat):
            // ERROR_CANT_ACCESS_FILE, cannot tell, never a copy or a state.
            UndoLinks.What.CannotLook => new CannotReadNow(CannotLookAtIt),
            _ => Read(fullPath),
        };

    /// <summary>ERROR_CANT_ACCESS_FILE: a place whose reparse tag cannot be read.</summary>
    private const int CannotLookAtIt = 1920;

    private static bool IsNotFound(IOException exception) => (exception.HResult & 0xFFFF) is 2 or 3;
}

/// <summary>Where one op's target stands against what the op recorded.</summary>
internal enum UndoOpState
{
    /// <summary>As the step found it (the op's before).</summary>
    Before,
    /// <summary>As the step left it (the op's after).</summary>
    After,
    /// <summary>Neither: changed since, by hand or by something else.</summary>
    Neither,
    /// <summary>Another program holds it with no read sharing (a sharing or lock violation, Windows): never "changed since".</summary>
    InUse,
    /// <summary>It is there and could not be read now for any other reason (access denied, a cloud file, a network or disk error): never "changed since" (<c>checkCasesHow</c>'s <c>cannotTell</c>).</summary>
    CannotTell,
    /// <summary>The op is not one this version can read: never acted on.</summary>
    NotReadable,
}

/// <summary>The contract's verdicts (<c>checkCasesHow</c>), plus the in-use refusal the contract already names.</summary>
internal enum UndoVerdict { CanUndo, AlreadyBack, CanRedo, AlreadyRedone, ChangedSince, CannotTell, NotReadable, FileIsInUse }

/// <summary>
/// "Has what this step changed been changed by hand since?", asked of what is
/// on the disk now and nothing else (#899 piece W1, <c>rule.contentNotTimes</c>).
///
/// <para>Content only, never a time: NTFS keeps an old creation time across a
/// replace within fifteen seconds and a copy keeps its modification time (the
/// Windows director's fact 6 on #899). An <c>editLine</c> entry is compared
/// byte for byte with carriage returns, comments and a byte-order mark kept,
/// after a STRICT UTF-8 decode (a page that is not UTF-8 is changed since for a
/// line op); a whole file by SHA-256 of its bytes. Never
/// <c>File.ReadAllText</c>: it drops a leading byte-order mark and replaces
/// invalid bytes with U+FFFD without a word, and either would make a changed
/// page read as unchanged.</para>
/// </summary>
internal static class UndoCheck
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>SHA-256 in lower-case hexadecimal, the journal's name for content.</summary>
    internal static string Sha(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    /// <summary>Strict UTF-8, keeping a byte-order mark as U+FEFF; null when the bytes are not UTF-8.</summary>
    internal static string? DecodeStrictly(byte[] content)
    {
        try { return StrictUtf8.GetString(content); }
        catch (DecoderFallbackException) { return null; }
    }

    private const int SharingViolation = 32;
    private const int LockViolation = 33;

    internal static UndoOpState StateOf(UndoOp op, UndoCurrent current)
    {
        if (!op.Readable) return UndoOpState.NotReadable;
        if (current is UndoCurrent.CannotReadNow cannot)
            return cannot.ErrorCode is SharingViolation or LockViolation ? UndoOpState.InUse : UndoOpState.CannotTell;
        switch (op.Kind)
        {
            case UndoOp.Recompute:
                // No check (opKinds.recompute): re-derived after the other ops, never compared.
                return UndoOpState.After;

            case UndoOp.WriteFile:
            {
                if (current is UndoCurrent.Folder or UndoCurrent.NotAFile) return UndoOpState.Neither;
                string? sha = current is UndoCurrent.Bytes bytes ? Sha(bytes.Content) : null;
                if (string.Equals(sha, op.BeforeSha, StringComparison.Ordinal)) return UndoOpState.Before;
                if (string.Equals(sha, op.AfterSha, StringComparison.Ordinal)) return UndoOpState.After;
                return UndoOpState.Neither;
            }

            case UndoOp.EditLine:
            {
                // A line op never reads a missing page as already back, and a
                // folder or an undecodable page is changed since.
                if (current is not UndoCurrent.Bytes bytes) return UndoOpState.Neither;
                if (DecodeStrictly(bytes.Content) is not { } text) return UndoOpState.Neither;
                UndoEntries.Reading reading = UndoEntries.ReadingOf(op.Key!, text);
                if (reading.Matches(op.Before)) return UndoOpState.Before;
                if (reading.Matches(op.After)) return UndoOpState.After;
                return UndoOpState.Neither;
            }

            case UndoOp.ReplaceText:
                return UndoHunk.StateOf(op, current);

            case UndoOp.EditJson:
                return UndoJsonMember.StateOf(op, current);

            case UndoOp.Move or UndoOp.MoveApart or UndoOp.SetAside or UndoOp.CreateTree or UndoOp.RemoveTree or UndoOp.External or UndoOp.Trash:
                // Judged on the disk as a whole (WholeStateOf), never by one file.
                return UndoOpState.Neither;

            case UndoOp.StoreHeld:
                // Passed over, never changed (opKinds.storeHeld): neither, as the mac's UndoCheck answers.
                return UndoOpState.Neither;

            default:
                return UndoOpState.NotReadable;
        }
    }

    /// <summary>
    /// Where a move, a tree or an external op stands now, each judged AS A
    /// WHOLE against what is there, on its own (<c>opKinds.wholeOps</c>; the
    /// mac's <c>UndoCheck.wholeState</c>). A move is judged as a PAIR, never
    /// by one place alone (#897 piece B, seam 1): its <c>from</c> free and
    /// its <c>to</c> holding the content is as the step left it; the other way
    /// round is as it was; anything else (both full, both free, either holding
    /// something else) is a change since, so an undo leaves BOTH where they
    /// are. <paramref name="cannotRead"/> is a test's seam (a full path that
    /// cannot be read just now).
    /// </summary>
    /// <param name="overridingTo">For a move that carries edits, going back: each carried file, relative to its <c>to</c>, as the step's own edit leaves it once taken back (the listing override; the mac's <c>overridingTo</c>, U4b; #899 W8-2), and the step's own staged and kept files inside it as absent (W8-3).</param>
    /// <param name="overridingFrom">For a move that carries edits: the step's own staged and kept files inside its <c>from</c>, as absent (the mac's <c>overridingFrom</c>, U4b's M1; #899 W8-3).</param>
    internal static UndoOpState WholeStateOf(UndoOp op, string root, IUndoExternalPlaces places, Func<string, bool>? cannotRead = null,
                                             IReadOnlyDictionary<string, UndoCurrent>? overridingTo = null,
                                             IReadOnlyDictionary<string, UndoCurrent>? overridingFrom = null,
                                             Func<string, byte[]?>? blob = null)
    {
        if (!op.Readable) return UndoOpState.NotReadable;
        switch (op.Kind)
        {
            case UndoOp.Move or UndoOp.MoveApart or UndoOp.SetAside:
            {
                if (op.IsCaseOnlyMove && UndoMoveSides.SpellingListed(UndoTreeReading.Under(root, op.From!), UndoTreeReading.Under(root, op.To!), cannotRead) is { } spelled)
                {
                    // One item under two spellings (U4b; W8-5): judged by the
                    // spelling its folder lists, holding the content.
                    if (spelled == UndoCaseOnlySpelling.CannotRead) return UndoOpState.CannotTell;
                    if (spelled == UndoCaseOnlySpelling.Another) return UndoOpState.Neither;
                    UndoMoveSide side = spelled == UndoCaseOnlySpelling.To
                        ? UndoMoveSides.Read(op, UndoTreeReading.Under(root, op.To!), cannotRead, overridingTo)
                        : UndoMoveSides.Read(op, UndoTreeReading.Under(root, op.From!), cannotRead, overridingFrom);
                    if (side == UndoMoveSide.CannotRead) return UndoOpState.CannotTell;
                    if (side != UndoMoveSide.HoldsTheContent) return UndoOpState.Neither;
                    return spelled == UndoCaseOnlySpelling.To ? UndoOpState.After : UndoOpState.Before;
                }
                UndoMoveSide atFrom = UndoMoveSides.Read(op, UndoTreeReading.Under(root, op.From!), cannotRead, overridingFrom);
                UndoMoveSide atTo = UndoMoveSides.Read(op, UndoTreeReading.Under(root, op.To!), cannotRead, overridingTo);
                if (atFrom == UndoMoveSide.CannotRead || atTo == UndoMoveSide.CannotRead) return UndoOpState.CannotTell;
                if (atFrom == UndoMoveSide.Free && atTo == UndoMoveSide.HoldsTheContent) return UndoOpState.After;
                if (atFrom == UndoMoveSide.HoldsTheContent && atTo == UndoMoveSide.Free) return UndoOpState.Before;
                return UndoOpState.Neither;
            }
            case UndoOp.CreateTree:
            case UndoOp.RemoveTree:
            {
                bool present;
                string placeFull = UndoTreeReading.Under(root, op.Path!);
                UndoListingRule rule = UndoListingRules.ForPlace(op.Path!);
                switch (UndoTreeReading.Read(placeFull, rule, cannotRead: cannotRead))
                {
                    case UndoTreeReading.Absent: present = false; break;
                    case UndoTreeReading.CannotRead: return UndoOpState.CannotTell;
                    case UndoTreeReading.Tree tree:
                        // A take-out's question (#899 Win-13): with the list at
                        // hand, a course's own folder as made after Obsidian's
                        // first open is the folder made (UndoAsMade).
                        if (!string.Equals(tree.Listing.Sha, op.ListingSha, StringComparison.Ordinal)
                            && (blob is null || !UndoAsMade.IsAsMadeFromTheList(op.ListingSha!, blob, tree, placeFull, rule)))
                            return UndoOpState.Neither;
                        present = true;
                        break;
                    default: return UndoOpState.Neither;
                }
                if (op.Kind == UndoOp.CreateTree) return present ? UndoOpState.After : UndoOpState.Before;
                return present ? UndoOpState.Before : UndoOpState.After;
            }
            case UndoOp.Trash:
                return TrashPairState(UndoTreeReading.Under(root, op.Path!), op.ResultingPath!, op.Identity!);
            case UndoOp.External when UndoDeployStep.IsWebsiteTarget(op.Target!):
            {
                // The site's live version from the host (#1071 D3a1), judged by
                // D1b's rows: no answer is cannot tell, a site gone is changed since.
                UndoExternalReading found = places.ReadWebsite(op.Target!, op.ValueAfter);
                if (found.CannotTell) return UndoOpState.CannotTell;
                // A first deploy undone: its one page, from the step's lines
                // or this move (#1071 D4c2), is the website as Plantoir left it.
                return UndoDeployStep.UndoVerdictOf(op, found.NotSet ? null : found.Value, places.StoodIn(op.Target!)) switch
                {
                    UndoDeployVerdict.CanUndo or UndoDeployVerdict.BeforeUnknown => UndoOpState.After,
                    UndoDeployVerdict.AlreadyBack => UndoOpState.Before,
                    _ => UndoOpState.Neither,
                };
            }
            case UndoOp.FolderDeploy:
                // Every file the deploy wrote, replaced or removed, judged
                // where it is (#1071 D4a1, the mac's UndoFolderDeploy.state).
                return UndoFolderDeploy.StateOf(op, root);
            case UndoOp.External:
            {
                UndoExternalReading found = places.Read(op.Target!);
                if (found.Matches(op.ValueBefore)) return UndoOpState.Before;
                if (found.Matches(op.ValueAfter)) return UndoOpState.After;
                return UndoOpState.Neither;
            }
            case UndoOp.ReplaceContents:
                return UndoReplaceContents.StateOf(op, root);   // by the course's listing (#949 S4a)
            default:
                return UndoOpState.Neither;
        }
    }

    /// <summary>
    /// Where a <c>trash</c> op stands, read now at its two full places: the ONE
    /// judgement the plan's check and the swap's re-check just before the
    /// rename both make (#899 W9a; the mac's <c>trashPairState</c>). The path
    /// free and the file with that identity at the Recycle Bin place is as the
    /// step left it; that very file at the path and the Recycle Bin place free
    /// is as before (File Explorer's Restore included); either end unreadable
    /// is cannot tell; anything else is changed since, never guessed at.
    /// </summary>
    internal static UndoOpState TrashPairState(string placeInTheFolder, string placeInTheRecycleBin, UndoTrashIdentity identity)
    {
        UndoIdentityReading atThePath = UndoFileIdentity.ReadingAt(placeInTheFolder);
        UndoIdentityReading inTheBin = UndoFileIdentity.ReadingAt(placeInTheRecycleBin);
        if (atThePath.Kind == UndoIdentityReadingKind.Unreadable || inTheBin.Kind == UndoIdentityReadingKind.Unreadable) return UndoOpState.CannotTell;
        if (atThePath.Kind == UndoIdentityReadingKind.Absent && inTheBin.IsTheFile(identity)) return UndoOpState.After;
        if (atThePath.IsTheFile(identity) && inTheBin.Kind == UndoIdentityReadingKind.Absent) return UndoOpState.Before;
        return UndoOpState.Neither;
    }

    internal static UndoVerdict UndoVerdictOf(UndoOpState state) => state switch
    {
        UndoOpState.After => UndoVerdict.CanUndo,
        UndoOpState.Before => UndoVerdict.AlreadyBack,
        UndoOpState.Neither => UndoVerdict.ChangedSince,
        UndoOpState.InUse => UndoVerdict.FileIsInUse,
        UndoOpState.CannotTell => UndoVerdict.CannotTell,
        _ => UndoVerdict.NotReadable,
    };

    internal static UndoVerdict RedoVerdictOf(UndoOpState state) => state switch
    {
        UndoOpState.Before => UndoVerdict.CanRedo,
        UndoOpState.After => UndoVerdict.AlreadyRedone,
        UndoOpState.Neither => UndoVerdict.ChangedSince,
        UndoOpState.InUse => UndoVerdict.FileIsInUse,
        UndoOpState.CannotTell => UndoVerdict.CannotTell,
        _ => UndoVerdict.NotReadable,
    };

    // ---- The whole step: all or nothing ----------------------------------

    /// <summary>What checking every op of a step comes to.</summary>
    internal abstract record PlanResult
    {
        private PlanResult() { }

        /// <summary>Every op can be moved: the new content of each file it touches (null: no file).</summary>
        internal sealed record Ready(IReadOnlyDictionary<string, byte[]?> Changes) : PlanResult
        {
            /// <summary>
            /// Going forward, each move that carries edits, swapped in BEFORE
            /// every file (<c>opKinds.wholeOps</c>' order: the edit is made after
            /// the move; the mac's <c>leadingTargets</c>, U4b; #899 W8-2).
            /// </summary>
            internal IReadOnlyList<UndoSwapTarget> Leading { get; init; } = [];
            /// <summary>Each web host's leg, in op order, set before anything else (#1071 D3a1; <c>undo.deployStep.order</c>).</summary>
            internal IReadOnlyList<UndoSwapTarget> Websites { get; init; } = [];
            /// <summary>Each folder deploy's move, in op order, after the websites and before every file (#1071 D4a1).</summary>
            internal IReadOnlyList<UndoSwapTarget> Folders { get; init; } = [];

            /// <summary>The carried files (relative paths) staged only at their turn, once the move has made their folder (staging first would make the folder at <c>to</c>, and the move would be refused).</summary>
            internal IReadOnlySet<string> StagedAtItsTurn { get; init; } = new HashSet<string>(StringComparer.Ordinal);

            /// <summary>The whole ops' changes (a move, a tree made or taken out, an external target set), in the order the check met them, after every file's (<c>opKinds.external</c>: "after every file's content has been swapped in").</summary>
            internal IReadOnlyList<UndoSwapTarget> Whole { get; init; } = [];

            /// <summary>The places of ops that stand apart and are left where they are (<c>leavesApart</c>), in the order judged (#899 Win-28).</summary>
            internal IReadOnlyList<string> LeftApart { get; init; } = [];

            /// <summary>
            /// The same changes in the order the check MET their files (an undo
            /// meets its ops in reverse), each with what the file held when it
            /// was checked (null: no file): what the staged swap re-reads before
            /// each rename (W2b).
            /// </summary>
            internal IReadOnlyList<(string Path, byte[]? Expected, byte[]? Replacement)> InOrder { get; init; } = [];
        }

        /// <summary>Something it changed was changed since: the first met is named, with how many others.</summary>
        internal sealed record ChangedSince(string First, int Others) : PlanResult;

        /// <summary>Content it needs is not in the list's store.</summary>
        internal sealed record ContentMissing(string Path) : PlanResult;

        /// <summary>A file another program holds could not be read at the moment: refused, the list unchanged.</summary>
        internal sealed record FileIsInUse(string Path) : PlanResult;

        /// <summary>A file in a folder deploy's destination another program will not let be read (#1071 D4a1): its full path and the deploy's folder.</summary>
        internal sealed record DeployFolderFileInUse(string File, string DeployFolder) : PlanResult;

        /// <summary>
        /// A file is there and could not be read now for another reason: the
        /// contract's refusal <c>cannotTellNow</c>, the list unchanged, to be
        /// tried again. Only content that was read and differs is changed since.
        /// </summary>
        /// <param name="DeployFolder">The deploy's folder, when the place is a folder deploy's (the alert names it).</param>
        internal sealed record CannotTellNow(string Path, string? DeployFolder = null) : PlanResult;
        /// <summary>A website step whose "before" was not known when it was made (Round 34 number 3): refused, the list cleared.</summary>
        internal sealed record WebsiteBeforeUnknown(string Target) : PlanResult;

        /// <summary>An op this version cannot read: never acted on.</summary>
        internal sealed record NotReadable : PlanResult;

        /// <summary>
        /// Every page in the way is simply not there, and the working folder
        /// cannot be reached now: a drive or share that went away, not a change
        /// by hand. Greyed (ruling 10), nothing cleared, to be tried again.
        /// </summary>
        internal sealed record FolderCannotBeReached(string Path) : PlanResult;
    }

    /// <summary>
    /// Whether any <c>moveApart</c> op of a step (a website record) is changed
    /// since, judged as <see cref="Plan"/> judges it: the one test that leaves
    /// the whole group apart (the mac's <c>aWebsiteRecordIsChangedSince</c>).
    /// A record whose place leads out of the working folder is left to the
    /// plan, which names it in the way.
    /// </summary>
    private static bool AWebsiteRecordIsChangedSince(IReadOnlyList<UndoOp> ops, bool backward, UndoWholeReads whole)
    {
        foreach (UndoOp op in ops)
        {
            if (op.Kind != UndoOp.MoveApart) continue;
            if (UndoPlaces.FirstPlaceLeadingOut(whole.Root, op) is not null) continue;
            UndoOpState state = WholeStateOf(op, whole.Root, whole.Places, whole.CannotRead);
            UndoVerdict verdict = backward ? UndoVerdictOf(state) : RedoVerdictOf(state);
            if (verdict == UndoVerdict.ChangedSince) return true;
        }
        return false;
    }

    /// <summary>
    /// Checks EVERY op of a step before anything is written (ruling 4,
    /// <c>rule.stagedThenSwapped</c>), and works out what each file it touches
    /// becomes. Pure: it reads through <paramref name="read"/> and
    /// <paramref name="blob"/> and writes nothing.
    ///
    /// <para>An undo goes through the ops in reverse order, so the last op met
    /// first (<c>stepCases</c>: "an undo checks ops in reverse order"). A
    /// line op that cannot be placed is changed since, and a page found in the
    /// way is reported before content that is missing (U1's F2, which the mac
    /// fixes in U2 and Windows builds from the start). A read that fails at the
    /// moment is reported only when nothing is in the way: a page changed by
    /// hand settles the question whatever else is busy.</para>
    /// </summary>
    /// <param name="read">What is at an op's path now (relative path in, current out).</param>
    /// <param name="blob">A blob's bytes by name, or null when the store does not have it (or its bytes do not hash to its name).</param>
    /// <param name="folderIsReachable">Asked again when every page in the way is absent (the W1 review's M1); null: not asked.</param>
    /// <param name="whole">Where a whole op (a move, a tree, an external target) is read and changed: the working folder's
    /// root and the external places. Needed by a step that holds one (U2's kinds, W6); without it such a step is not readable here.
    /// With it, every place every op names is checked inside the working folder, links resolved, before anything is read through it.</param>
    /// <param name="keptOriginal">For a <c>writeFile</c> whose blob the list no longer holds: the step's own kept original beside
    /// that page whose bytes hash to exactly the sha wanted (page path and sha in), or null when none matches (the mac's U3c,
    /// Russell's ruling of 2026-11-20, 15:20; <see cref="UndoRecovery.KeptOriginal"/>).</param>
    /// <param name="keptOriginalUsed">Told of each page put back from a kept original, with what the page holds at that op.</param>
    /// <param name="ownSeq">The step's number for an Undo or a Redo (null while a step is made): a move that carries edits is
    /// judged without the step's own staged and kept files inside its folder, from any of its swaps, on either side (the mac's
    /// <c>ownSeq</c>, U4b's M1; #899 W8-3).</param>
    internal static PlanResult Plan(IReadOnlyList<UndoOp> ops, bool backward,
                                    Func<string, UndoCurrent> read, Func<string, byte[]?> blob,
                                    Func<bool>? folderIsReachable = null, UndoWholeReads? whole = null,
                                    Func<string, string, byte[]?>? keptOriginal = null, Action<UndoKeptOriginalUse>? keptOriginalUsed = null,
                                    long? ownSeq = null, IReadOnlyDictionary<string, string>? takingIn = null,
                                    Func<string, bool>? blobIsHeld = null, bool leavesApart = false)
    {
        foreach (UndoOp op in ops)
        {
            if (!op.Readable) return new PlanResult.NotReadable();
        }

        var ordered = backward ? ops.Reverse().ToList() : ops.ToList();
        var original = new Dictionary<string, UndoCurrent>(StringComparer.Ordinal);
        var met = new List<string>();
        var working = new Dictionary<string, UndoCurrent>(StringComparer.Ordinal);
        var inTheWay = new List<string>();
        string? missing = null;
        string? inUse = null;
        string? cannotTell = null;

        var wholeChanges = new List<UndoSwapTarget>();
        var leftApart = new List<string>();
        // A step's moveApart ops (a section's website records) move as a
        // GROUP (the director's decision of 2026-11-20, on #899): any one
        // changed since leaves every one apart, so a section is never split
        // across two websites; a setAside is never one of them (U3b; the
        // mac's groupStaysApart; #949 S7a).
        bool groupStaysApart = leavesApart && whole is { Root.Length: > 0 } && AWebsiteRecordIsChangedSince(ordered, backward, whole);
        // U4b (opKinds.wholeOps' order; #899 W8-2): each edit named inside a
        // move's new place, after the move in the step, is carried by it.
        // Going forward it is judged where its file is before the move and
        // made after it; going back it is taken back first, and the move is
        // judged as if it were (the mac's UndoCheck.plan).
        Dictionary<string, UndoOp> carriers = Carriers(ops);
        var movingNow = new HashSet<string>(StringComparer.Ordinal);
        var stagedAtItsTurn = new HashSet<string>(StringComparer.Ordinal);
        // Where each file was read: a carried file whose move goes in now is
        // where it is before the move, and its kept original beside it there.
        var readAt = new Dictionary<string, string>(StringComparer.Ordinal);
        var leading = new List<UndoSwapTarget>();
        var websites = new List<UndoSwapTarget>();
        string? beforeUnknown = null;
        var folders = new List<UndoSwapTarget>();
        PlanResult.DeployFolderFileInUse? folderInUse = null;
        string? cannotTellInTheDeployFolder = null;
        foreach (UndoOp op in ordered)
        {
            if (op.Kind == UndoOp.Recompute) continue;   // re-derived after, never checked
            if (op.Kind == UndoOp.StoreHeld) continue;   // the store's hold: never in the way, never changed (#899 W9b)
            // A course's contents replaced in place are judged and moved by
            // UndoReplaceContents alone, through a restore's one staged swap (#949 S4a).
            if (op.Kind == UndoOp.ReplaceContents) continue;
            // Every place it names still inside the working folder, links
            // resolved: a folder on its path replaced by a junction to outside
            // since the step was made is a change since, judged before
            // anything is read through it (the mac's second hard review of
            // U2b, MEDIUM 2).
            // The place named is the first that leads out, never the other
            // side of a move (U4b2-2; #899 W8-1).
            if (whole is { Root.Length: > 0 } && UndoPlaces.FirstPlaceLeadingOut(whole.Root, op) is { } leadingOut)
            {
                if (!inTheWay.Contains(leadingOut, StringComparer.Ordinal)) inTheWay.Add(leadingOut);
                continue;
            }
            if (op.Kind == UndoOp.External && UndoDeployStep.IsWebsiteTarget(op.Target!))
            {
                // A web host's leg (#1071 D3a1, the mac's D4a): judged from what
                // the move read before the lock; a first deploy (before null)
                // is undone by its one page standing in (#1071 D4c1).
                if (whole is null) return new PlanResult.NotReadable();
                UndoOpState websiteState = WholeStateOf(op, whole.Root, whole.Places, whole.CannotRead);
                UndoVerdict websiteVerdict = backward ? UndoVerdictOf(websiteState) : RedoVerdictOf(websiteState);
                if (websiteVerdict is UndoVerdict.AlreadyBack or UndoVerdict.AlreadyRedone) continue;
                if (websiteVerdict == UndoVerdict.CannotTell) { cannotTell ??= op.Target!; continue; }
                if (websiteVerdict == UndoVerdict.ChangedSince)
                {
                    if (!inTheWay.Contains(op.Target!, StringComparer.Ordinal)) inTheWay.Add(op.Target!);
                    continue;
                }
                if (backward && UndoDeployStep.UndoVerdictOf(op, op.ValueAfter, null) == UndoDeployVerdict.BeforeUnknown)
                {
                    beforeUnknown ??= op.Target!;
                    continue;
                }
                UndoSwapTarget website = WholeTarget(op, backward, whole.Root, blob)!;
                // A Redo of a first deploy finds its one page live, not "no
                // version" (#1071 D4c2, the mac's expected = stoodIn).
                if (!backward && op.ValueBefore is UndoJson.Null && whole.Places.StoodIn(op.Target!) is { } stoodIn)
                    website = website with { Change = new UndoSwapChange.SetExternal(op.Target!, stoodIn, op.ValueAfter) };
                websites.Add(website);
                continue;
            }
            if (op.Kind == UndoOp.FolderDeploy)
            {
                // A folder destination's leg (#1071 D4a1, the mac's D4b): its
                // disk not connected is cannot tell, never changed since.
                if (whole is null || string.IsNullOrEmpty(whole.Root)) return new PlanResult.NotReadable();
                string destination = op.Destination ?? "";
                UndoFolderDeploy.Verdict folderVerdict = UndoFolderDeploy.VerdictOf(op, backward, whole.Root);
                switch (folderVerdict.Kind)
                {
                    case UndoFolderDeploy.VerdictKind.AlreadyThere:
                        break;
                    case UndoFolderDeploy.VerdictKind.ChangedSince:
                        if (!inTheWay.Contains(destination, StringComparer.Ordinal)) inTheWay.Add(destination);
                        break;
                    case UndoFolderDeploy.VerdictKind.InUse:
                        folderInUse ??= new PlanResult.DeployFolderFileInUse(folderVerdict.File!, destination);
                        break;
                    case UndoFolderDeploy.VerdictKind.CannotTell:
                        if (cannotTell is null) cannotTellInTheDeployFolder = destination;
                        cannotTell ??= destination;
                        break;
                    default:
                        folders.Add(new UndoSwapTarget(destination, destination, null, null)
                        {
                            Change = new UndoSwapChange.FolderMove(op, whole.Root, backward),
                        });
                        break;
                }
                continue;
            }
            if (op.IsWhole)
            {
                if (whole is null) return new PlanResult.NotReadable();
                bool carriesEdits = false;
                Dictionary<string, UndoCurrent>? overridingTo = null;
                foreach ((string carried, UndoOp carrier) in carriers)
                {
                    if (!ReferenceEquals(carrier, op)) continue;
                    carriesEdits = true;
                    // Going back, the move is judged with each carried file as
                    // the edit's other side, taken back already (the listing
                    // override), matched by the one comparison.
                    if (backward && working.TryGetValue(carried, out UndoCurrent? takenBack) && UndoOp.PartInside(op.To!, carried) is { } inside)
                        (overridingTo ??= new Dictionary<string, UndoCurrent>(StringComparer.Ordinal))[inside] = takenBack;
                }
                // The step's own staged and kept files inside the folder, from
                // any of its swaps, on either side, are never its content (U4b,
                // M1); a carried file's override above wins over its own.
                // Only for a move that carries edits, as the mac's plan does:
                // the swap's last look leaves them out for every move, which
                // is the looser of the two, and so never lets through what the
                // plan refused (the day26-3 sweep's LOW 4: keep them apart).
                Dictionary<string, UndoCurrent>? overridingFrom = null;
                if (carriesEdits && ownSeq is { } seq)
                {
                    overridingFrom = UndoSwap.StepsOwnFilesInside(UndoTreeReading.Under(whole.Root, op.From!), seq);
                    foreach ((string inside, UndoCurrent absent) in UndoSwap.StepsOwnFilesInside(UndoTreeReading.Under(whole.Root, op.To!), seq))
                        (overridingTo ??= new Dictionary<string, UndoCurrent>(StringComparer.Ordinal)).TryAdd(inside, absent);
                }
                // A capitalisation-only move's two spellings are one place:
                // one set of overrides serves whichever spelling is listed
                // (the mac's U4b; W8-5).
                if (op.IsCaseOnlyMove && (overridingTo is not null || overridingFrom is not null))
                {
                    var both = new Dictionary<string, UndoCurrent>(overridingTo ?? new Dictionary<string, UndoCurrent>(), StringComparer.Ordinal);
                    foreach ((string inside, UndoCurrent item) in overridingFrom ?? new Dictionary<string, UndoCurrent>()) both.TryAdd(inside, item);
                    overridingTo = both;
                    overridingFrom = both;
                }
                // Both ops of a replacement pair are judged by the one place
                // they share, so the folder made is made where the folder
                // taken out leaves the place free (#899 u7-7a).
                UndoOpState wholeState = UndoReplacementPair.Holding(op, ops) is { } pair
                    ? UndoReplacementPair.StateOf(pair.Removal, pair.Creation, whole.Root, whole.Places, whole.CannotRead, blob)
                    : WholeStateOf(op, whole.Root, whole.Places, whole.CannotRead, overridingTo, overridingFrom, blob);
                UndoVerdict verdict = backward ? UndoVerdictOf(wholeState) : RedoVerdictOf(wholeState);
                if (verdict is UndoVerdict.AlreadyBack or UndoVerdict.AlreadyRedone) continue;
                // A moved item is named where a teacher finds it now: its to
                // before an Undo, its from before a Redo (placeAsFound).
                if (verdict == UndoVerdict.CannotTell) { cannotTell ??= op.PlaceAsFound(backward); continue; }
                if (groupStaysApart && op.Kind == UndoOp.MoveApart)
                {
                    leftApart.Add(op.PlaceName);
                    continue;
                }
                // An op that stands apart, found changed since or set to a job
                // whose moment has gone by (never registered again), is left
                // where it is and named, the rest going ahead: an Undo or a
                // Redo only (the mac's plan, leavesApart; #899 Win-28).
                if (leavesApart && op.StandsApart
                    && (verdict == UndoVerdict.ChangedSince
                        || (backward ? op.ValueBefore : op.ValueAfter) is { } wanted && UndoScheduledDeployPlaces.MomentHasGoneBy(wanted, DateTimeOffset.Now)))
                {
                    leftApart.Add(op.PlaceName);
                    continue;
                }
                if (verdict == UndoVerdict.ChangedSince)
                {
                    string found = op.PlaceAsFound(backward);
                    if (!inTheWay.Contains(found, StringComparer.Ordinal)) inTheWay.Add(found);
                    continue;
                }
                if (WholeTarget(op, backward, whole.Root, blob, takingIn, blobIsHeld) is not { } target) { missing ??= op.PlaceName; continue; }
                if (carriesEdits && !backward)
                {
                    movingNow.Add(op.To!);
                    leading.Add(target);
                    continue;
                }
                wholeChanges.Add(target);
                continue;
            }
            // A rollover's custom domain goes with its website records (#957).
            if (groupStaysApart && op.GoesWithTheWebsiteRecords) continue;
            string path = op.Path!;
            if (!original.ContainsKey(path))
            {
                // A carried file whose move goes in now is read where it is
                // before the move, and staged only at its turn.
                string readPath = path;
                if (carriers.TryGetValue(path, out UndoOp? carrying) && movingNow.Contains(carrying.To!))
                {
                    readPath = UndoOp.PlaceBeforeTheMove(path, carrying.From!, carrying.To!);
                    stagedAtItsTurn.Add(path);
                }
                readAt[path] = readPath;
                original[path] = read(readPath);
                working[path] = original[path];
                met.Add(path);
            }
            UndoOpState state = StateOf(op, working[path]);
            if (state == UndoOpState.InUse) { inUse ??= path; continue; }
            if (state == UndoOpState.CannotTell) { cannotTell ??= path; continue; }
            if (state == UndoOpState.Neither)
            {
                if (!inTheWay.Contains(path, StringComparer.Ordinal)) inTheWay.Add(path);
                continue;
            }
            UndoOpState wantedFrom = backward ? UndoOpState.After : UndoOpState.Before;
            if (state != wantedFrom) continue;   // already where this move takes it

            if (op.Kind == UndoOp.WriteFile)
            {
                string? targetSha = backward ? op.BeforeSha : op.AfterSha;
                if (targetSha is null) { working[path] = new UndoCurrent.Absent(); continue; }
                byte[]? content = blob(targetSha);
                if (content is null || !string.Equals(Sha(content), targetSha, StringComparison.Ordinal))
                {
                    // A blob the list no longer holds: put back from the kept
                    // original beside the page when its hash is the one wanted.
                    if (keptOriginal?.Invoke(readAt[path], targetSha) is { } kept)
                    {
                        keptOriginalUsed?.Invoke(new UndoKeptOriginalUse(path, kept, backward ? op.AfterSha : op.BeforeSha, working[path]));
                        working[path] = new UndoCurrent.Bytes(kept);
                        continue;
                    }
                    // None matches. The check goes on, so every page in the way is reported first.
                    missing ??= path;
                    continue;
                }
                working[path] = new UndoCurrent.Bytes(content);
            }
            else if (op.Kind is UndoOp.ReplaceText or UndoOp.EditJson)
            {
                // As the step left it, yet it cannot be placed exactly (a hunk
                // found twice, a member that cannot be put back byte for
                // byte): changed by hand since, never content missing.
                byte[] bytes = ((UndoCurrent.Bytes)working[path]).Content;
                byte[]? moved = op.Kind == UndoOp.ReplaceText ? UndoHunk.Moved(op, bytes, backward) : UndoJsonMember.Moved(op, bytes, backward);
                if (moved is null)
                {
                    if (!inTheWay.Contains(path, StringComparer.Ordinal)) inTheWay.Add(path);
                    continue;
                }
                working[path] = new UndoCurrent.Bytes(moved);
            }
            else
            {
                string text = DecodeStrictly(((UndoCurrent.Bytes)working[path]).Content)!;
                string? source = backward ? op.After : op.Before;
                string? target = backward ? op.Before : op.After;
                if (UndoEntries.Move(op, source, target, text) is not { } moved)
                {
                    if (!inTheWay.Contains(path, StringComparer.Ordinal)) inTheWay.Add(path);
                    continue;
                }
                working[path] = new UndoCurrent.Bytes(StrictUtf8.GetBytes(moved));
            }
        }

        if (inTheWay.Count > 0)
        {
            // A page that is simply not there while the folder cannot be
            // reached is a drive or share gone between the reach check and
            // the plan, not a change by hand: asked again before ruling 13
            // clears the whole list for it (the W1 review's M1).
            bool everyOneIsGone = true;
            foreach (string path in inTheWay)
            {
                if (original.TryGetValue(path, out UndoCurrent? was) && was is not UndoCurrent.Absent) everyOneIsGone = false;
            }
            foreach (string path in inTheWay)
            {
                if (!original.ContainsKey(path)) everyOneIsGone = false;   // a whole op's place, or one leading outside
            }
            if (everyOneIsGone && folderIsReachable is not null && !folderIsReachable())
                return new PlanResult.FolderCannotBeReached(inTheWay[0]);
            return new PlanResult.ChangedSince(inTheWay[0], inTheWay.Count - 1);
        }
        // In the mac's order (UndoCheck.plan): a page in the way, then a
        // page that cannot be read now, then content the list no longer holds.
        // In op order whichever way the step moves (#1071 D3a1; the check met them in reverse for an Undo).
        if (backward) websites.Reverse();
        if (backward) folders.Reverse();
        if (beforeUnknown is not null) return new PlanResult.WebsiteBeforeUnknown(beforeUnknown);
        if (cannotTell is not null) return new PlanResult.CannotTellNow(cannotTell, cannotTellInTheDeployFolder);
        if (missing is not null) return new PlanResult.ContentMissing(missing);
        if (inUse is not null) return new PlanResult.FileIsInUse(inUse);
        if (folderInUse is not null) return folderInUse;

        var changes = new Dictionary<string, byte[]?>(StringComparer.Ordinal);
        var inOrder = new List<(string, byte[]?, byte[]?)>();
        foreach (string path in met)
        {
            UndoCurrent was = original[path];
            UndoCurrent now = working[path];
            if (SameContent(was, now)) continue;
            byte[]? replacement = now is UndoCurrent.Bytes bytes ? bytes.Content : null;
            changes[path] = replacement;
            inOrder.Add((path, was is UndoCurrent.Bytes before ? before.Content : null, replacement));
        }
        return new PlanResult.Ready(changes) { InOrder = inOrder, Whole = wholeChanges, Leading = leading, Websites = websites, Folders = folders, StagedAtItsTurn = stagedAtItsTurn, LeftApart = leftApart };
    }

    /// <summary>Each edit's path a move of the step carries (<see cref="UndoOp.MoveCarries"/>, the edit after the move), with that move (the mac's <c>UndoCheck.carriers</c>).</summary>
    internal static Dictionary<string, UndoOp> Carriers(IReadOnlyList<UndoOp> ops)
    {
        var found = new Dictionary<string, UndoOp>(StringComparer.Ordinal);
        for (int index = 0; index < ops.Count; index++)
        {
            for (int later = index + 1; later < ops.Count; later++)
            {
                if (ops[later].Path is { } path && UndoOp.MoveCarries(ops[index], ops[later])) found[path] = ops[index];
            }
        }
        return found;
    }

    private static bool SameContent(UndoCurrent a, UndoCurrent b) => (a, b) switch
    {
        (UndoCurrent.Absent, UndoCurrent.Absent) => true,
        (UndoCurrent.Bytes x, UndoCurrent.Bytes y) => x.Content.AsSpan().SequenceEqual(y.Content),
        _ => false,
    };

    /// <summary>
    /// The one change a move, a tree or an external op makes going this way,
    /// or null when content it needs is missing from the list. A folder is
    /// never taken out unless the list holds everything needed to make it
    /// again (the mac's hard review of U2b, HIGH 2). <paramref name="blob"/>
    /// throws when the list cannot be read, as for any other op.
    /// </summary>
    /// <param name="takingIn">Each <c>createTree</c> path made going forward by renaming a folder already on the disk
    /// (its staged place) onto it (#899 W-U4c-1): its files' blobs are checked held by <paramref name="blobIsHeld"/>,
    /// never read into memory.</param>
    private static UndoSwapTarget? WholeTarget(UndoOp op, bool backward, string root, Func<string, byte[]?> blob,
                                               IReadOnlyDictionary<string, string>? takingIn = null, Func<string, bool>? blobIsHeld = null)
    {
        switch (op.Kind)
        {
            case UndoOp.Move or UndoOp.MoveApart or UndoOp.SetAside:
            {
                string source = backward ? op.To! : op.From!;
                string destination = backward ? op.From! : op.To!;
                return new UndoSwapTarget(UndoTreeReading.Under(root, destination), destination, null, null)
                {
                    Change = new UndoSwapChange.MoveHere(UndoTreeReading.Under(root, source), source, op),
                };
            }
            case UndoOp.CreateTree:
            case UndoOp.RemoveTree:
            {
                bool makes = (op.Kind == UndoOp.CreateTree) == !backward;
                if (blob(op.ListingSha!) is not { } listingBytes || UndoTreeListing.Parse(listingBytes) is not { } listing
                    || !string.Equals(listing.Sha, op.ListingSha, StringComparison.Ordinal))
                    return null;
                // #949 S1: a folder held by a zip. Put in place from the zip,
                // unzipped beside the place by the door before the plan (never
                // here); taken out as any folder, its files never blobs.
                if (op.HeldBy is not null)
                {
                    var heldTarget = new UndoSwapTarget(UndoTreeReading.Under(root, op.Path!), op.Path!, null, null);
                    if (!makes) return heldTarget with { Change = new UndoSwapChange.TakeTree(op.ListingSha!) };
                    if (takingIn is null || !takingIn.TryGetValue(op.Path!, out string? unzipped)) return null;
                    return heldTarget with { Change = new UndoSwapChange.TakeInTree(unzipped, op.ListingSha!) };
                }
                if (makes && !backward && takingIn is not null && blobIsHeld is not null
                    && takingIn.TryGetValue(op.Path!, out string? stagedFull))
                {
                    foreach ((_, string sha) in listing.Files)
                    {
                        if (!blobIsHeld(sha)) return null;
                    }
                    return new UndoSwapTarget(UndoTreeReading.Under(root, op.Path!), op.Path!, null, null)
                    {
                        Change = new UndoSwapChange.TakeInTree(stagedFull, op.ListingSha!),
                    };
                }
                var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                foreach ((string path, string sha) in listing.Files)
                {
                    if (blob(sha) is not { } bytes || !string.Equals(Sha(bytes), sha, StringComparison.Ordinal)) return null;
                    contents[path] = bytes;
                }
                var target = new UndoSwapTarget(UndoTreeReading.Under(root, op.Path!), op.Path!, null, null);
                return makes
                    ? target with { Change = new UndoSwapChange.MakeTree(listing, contents) }
                    : target with { Change = new UndoSwapChange.TakeTree(op.ListingSha!, listing, contents) };
            }
            case UndoOp.Trash:
            {
                // Undo: the Recycle Bin place onto the path; Redo: the path
                // back onto the same Recycle Bin place, never a new call.
                string placeFull = UndoTreeReading.Under(root, op.Path!);
                string fromFull = backward ? op.ResultingPath! : placeFull;
                string ontoFull = backward ? placeFull : op.ResultingPath!;
                return new UndoSwapTarget(ontoFull, op.Path!, null, null)
                {
                    Change = new UndoSwapChange.RenameTrashed(fromFull, placeFull, op, backward),
                };
            }
            case UndoOp.External:
                return new UndoSwapTarget("", op.Target!, null, null)
                {
                    Change = new UndoSwapChange.SetExternal(op.Target!, backward ? op.ValueAfter : op.ValueBefore,
                                                            backward ? op.ValueBefore : op.ValueAfter),
                };
            default:
                return null;
        }
    }
}

/// <summary>
/// Where a plan reads and changes the whole ops of a step (U2's kinds, W6):
/// the working folder's root (empty for a step none of whose ops names a
/// path: an external op alone) and the places outside every working folder.
/// <see cref="CannotRead"/> is a test's seam.
/// </summary>
internal sealed record UndoWholeReads(string Root, IUndoExternalPlaces Places, Func<string, bool>? CannotRead = null);

/// <summary>The kinds of change a swap makes besides a file's content (the mac's <c>UndoSwapChange</c>).</summary>
internal abstract record UndoSwapChange
{
    private UndoSwapChange() { }

    /// <summary>The item at <see cref="FromFull"/> renamed onto the target, which must be free: one rename that never replaces, the pair re-checked first.</summary>
    internal sealed record MoveHere(string FromFull, string FromRelative, UndoOp Op) : UndoSwapChange;

    /// <summary>A folder made with every file in it: built beside its place under a staged name, then renamed in, never over anything.</summary>
    internal sealed record MakeTree(UndoTreeListing Listing, IReadOnlyDictionary<string, byte[]> Contents) : UndoSwapChange;

    /// <summary>
    /// A folder whose listing must still be this one, taken out: renamed aside FIRST, checked there, removed once every
    /// change has gone in. With the made side carried (<see cref="Made"/>, <see cref="MadeBytes"/>; the mac's
    /// <c>.takeTree(made:)</c>), a folder as made counts (<see cref="UndoAsMade.IsStillToTakeOut"/>, #899 Win-13);
    /// without it the check is exact.
    /// </summary>
    internal sealed record TakeTree(string ListingSha, UndoTreeListing? Made = null, IReadOnlyDictionary<string, byte[]>? MadeBytes = null) : UndoSwapChange;

    /// <summary>
    /// A folder already made on disk under a staged name (#899 W-U4c-1: a course setup.ps1 has just built) renamed
    /// from <see cref="FromFull"/> onto its free place, one rename that never replaces, while its listing still hashes
    /// to <see cref="ListingSha"/>. Refused, it stays at <see cref="FromFull"/>, untouched.
    /// </summary>
    internal sealed record TakeInTree(string FromFull, string ListingSha) : UndoSwapChange;

    /// <summary>
    /// A <c>trash</c> op's file renamed from <see cref="FromFull"/> onto the target (#899 W9a): one rename that never
    /// replaces, the pair re-checked just before it by <see cref="UndoCheck.TrashPairState"/>; going back, the path's
    /// missing parent folder is made. <see cref="PlaceFull"/> is the path inside the working folder.
    /// </summary>
    internal sealed record RenameTrashed(string FromFull, string PlaceFull, UndoOp Op, bool Backward) : UndoSwapChange;

    /// <summary>An external target set (null: removed), which must still hold <see cref="Expected"/>.</summary>
    internal sealed record SetExternal(string Target, UndoJson? Expected, UndoJson? Value) : UndoSwapChange;

    /// <summary>A folder deploy's files moved to the side wanted (#1071 D4a1; <see cref="UndoFolderDeploy"/>).</summary>
    internal sealed record FolderMove(UndoOp Op, string Root, bool Backward) : UndoSwapChange
    {
        /// <summary>Where the move's one trail line goes when it settles a move cut off part way (#1071 D4a2); the words only.</summary>
        internal Action<string>? Note { get; init; }
    }

}

# #899 u7-10c: a recovery holds its section as an Undo does, and the reading after it loses nothing

Started 03:42, hard stop 05:20. Base e3f13b581 (u7-13) with origin/day16/integration-28 (34be3b4f8) merged in.

1. MEDIUM 1: `WorkspaceModel.keepingUnsavedEdits(of:in:)`: the reading after a recovery keeps the `Course` of any course with `hasUnsavedChanges` whose folder is still listed; the rest are the ones just read.
2. LOW 3: that reading happens only when `UndoLaunchRecovery.settledSoFar` grew (live settles only; shadow adds nothing) or a reading found a restore not yet settled (`aReadingLeftARestoreToRecovery`).
3. LOW 2: `UndoRecoveryLeases.recoverHolding` takes the lease of every step recovery may move (in flight and dead, or left here; a restoring step while its folder holds a restore) through `CourseActivity.beginUndoMove`, for launch recovery, the settle of steps left here, and the Undo's own recovery. Comment at `untilItHasRun()` and at the deploy's wait in `AssistSiteWork`: never there, the server owes a recovery it never starts.
4. LOW 1: `UndoLeaseTaking.move` recovers first, then judges; the judged step (`UndoJudgedStep`) is handed to the list's move, which answers `anotherChangeIsUnderWay` for any other step, or for a step where the judging found none.
5. LOW 4: `NamedGapLedger.cs`: the u7-23 comment back over `Reason899U7_23`.

Red first (66e921f57): 6 of 7 new tests failed; test 14 first used the wrong trail hook (never fired), corrected to `rolledBackLine` with the fix.

Set aside: `JournaledWrite.performAndRederive`'s recovery before a door's own write takes no lease (the door holds its own work); a step whose process dies between the lockless read of the leases and the lock is settled without a lease.

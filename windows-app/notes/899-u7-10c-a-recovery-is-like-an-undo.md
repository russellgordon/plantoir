# #899 u7-10c: a recovery holds its section as an Undo does, and the reading after it loses nothing

Started 03:42, hard stop 05:20. Base e3f13b581 (u7-13) with origin/day16/integration-28 (34be3b4f8) merged in.

1. MEDIUM 1: `WorkspaceModel.keepingUnsavedEdits(of:in:)`: the reading after a recovery keeps the `Course` of any course with `hasUnsavedChanges` whose folder is still listed; the rest are the ones just read.
2. LOW 3: that reading happens only when `UndoLaunchRecovery.settledSoFar` grew (live settles only; shadow adds nothing) or a reading found a restore not yet settled (`aReadingLeftARestoreToRecovery`).
3. LOW 2: `UndoRecoveryLeases.recoverHolding` takes the lease of every step recovery may move (in flight and dead, or left here; a restoring step while its folder holds a restore) through `CourseActivity.beginUndoMove`, for launch recovery, the settle of steps left here, and the Undo's own recovery. Comment at `untilItHasRun()` and at the deploy's wait in `AssistSiteWork`: never there, the server owes a recovery it never starts.
4. LOW 1: `UndoLeaseTaking.move` recovers first, then judges; the judged step (`UndoJudgedStep`) is handed to the list's move, which answers `anotherChangeIsUnderWay` for any other step, or for a step where the judging found none.
5. LOW 4: `NamedGapLedger.cs`: the u7-23 comment back over `Reason899U7_23`.

Red first (66e921f57): 6 of 7 new tests failed; test 14 first used the wrong trail hook (never fired), corrected to `rolledBackLine` with the fix.

Set aside: `JournaledWrite.performAndRederive`'s recovery before a door's own write takes no lease (the door holds its own work); a step whose process dies between the lockless read of the leases and the lock is settled without a lease.

## u7-13 review, on the director's word (before 04:40)

- MEDIUM 1 (red tests in the first review commit, fix e3cb8306a): `UndoMenuJudgedAnswer` keeps the step's course, folder id and where its folder is now; `UndoMenuState.answers` puts the course in brackets on the main actor from the front window as it is when read. u7-13 rows 3 and 7 re-aimed; row 7 here.
- LOW 2 (ea702468a): the title guard reads the contract's keys and the source's; row 10.
- LOW 3 (8164e5b3f): the comment at `UndoRestoreSectionStep.actionKey` matches the table ("Restore Section N"); Russell's question on that title stands.
- LOW 4 and 5 (83aa83b35 red, e3631c02a rows 8 and 9): closing the last window is right at once; the window-change refresh point is tested.
- Left for the director and Russell: the cost of the full check on every activation (LOW 6), the Meetings noun (LOW 7).

Classes at the head: 24 of 24 passed (281 tests).

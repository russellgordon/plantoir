# #949 S7b, split: S7b1 (proven in VM A) and S7b2 (brief only)

S7b1 started 09:19 (2026-12-18), hard stop 10:59; stopped early on the run's
wind-down. Tests NOT run, tree NOT compiled (no Windows build here).

## S7b1 brief

The rollover's leftovers go into its ONE `rollOver` step exactly as
`contracts/undo-action-steps.json` → `rollOverKeepingTheWebsite` records
them: each published-pages fragment a plain `move` (standsApart false), the
checklist answers (and #475's kept classes) a `writeFile` removal. Proves
that row and traces action-127 to 132. Must-fail rows: brief's 3
(`ReleasePublishedPages` still records on `UndoHistory`) and 6 (a rollover
keeping the website gains a record op). Classes: UndoActionStepsOnWindowsTests,
UndoActionTraceContractTests, NamedGapLedgerTests, UndoWriterScanTests,
ContractTests, PublishedPagesRecordTests, FutureDatedClassesContractTests,
RollOverFromTheMenuTests, RolloverWebsiteTests, RollOverCouldNotTellTests,
UndoMoveApartTests, UndoLeftApartTests.

### Where S7b1 stopped

Done (unproven): `LinksChecklist.PlanReleaseOfPublishedPages(step, …)`
replaces `ReleasePublishedPages` (no `_undo`); `PutPublishedPagesBack`
removed (test-only writer); `ApplyReDate` plans the release inside its step
before the front page; `ReleasePublishedPagesForARollover` (dates already
right) makes a `rollOver` step of its own, none when nothing changes;
`AssistWorkspace.MomentOfTheRollover` (per-workspace clock seam, no shared
state); writer scan entry for LinksChecklist.cs removed (0 writes now);
replay converts `rollOverKeepingTheWebsite` (Converted, Lay with the moves'
`from`, Run at 2026-09-08 07:00 with website "same", Windows' own timetable
file, own file's kind inserted before the first `move`); ledger lets go
that row and action-127 to 132.
Not done: `PublishedPagesRecordTests.EveryRolloverReleasesTheRecord…` and
`FutureDatedClassesContractTests.TheKeptRecordGoesOnRollover_UnderTheSameUndo`
still call the removed `ReleasePublishedPages`: the tree does NOT compile
until they go through a step (workspace with `UndoList`, then
`list.Door().Undo()`). Unchecked: whether the trace replay's Windows-action
path accepts the own timetable file for 127 to 132 (reDateClasses' traces
may use the recorded draft instead); whether a file move into the
not-yet-made `previous-<stamp>/` folder makes its folder (UndoSwap 612
suggests yes). Not written: `UndoRolloverStepTests`, kill tests, the rows
file. Parked: a refusal of the dates-already-right release has no sentence
of its own (propagates as before).

## S7b1 finished (2026-12-18 evening)

Started 18:50, hard stop 20:30. `origin/dev` 52bc7e991 merged in (clean).
Tests-first order was lost for the product code already written (c3bc54219);
`UndoRolloverStepTests` was committed before the fixes it then drove.

- Proven: classes passed 17 of 17 in VM A (767 passed, 2 skipped, 769 total,
  bd34d23c1). Skips: the older one, and `AKeptCopyDeletedByHandIsLeftAlone`
  (parked, below).
- Fixes the tests drove, each seen red first: the leftovers are planned
  BEFORE the timetable (the step's files then run in the contract's order,
  Windows' own timetable file last); the answers' and kept classes' removals
  are never mirrored onto `UndoHistory` (`UndoActionStep.Remove` takes
  `todaysUndoKeepsIt`, as `Write` does); the two older tests and
  `RolloverWebsiteTests.TheRecordIsReleasedInsideTheReDatesOwnUndoEntry` go
  through the step (today's Undo keeps its own dates entry, as the mac's
  `...TodaysUndoKeepsItsTwoEntries`; none of the leftovers is on it).
- Unchecked point 1 (trace replay, own timetable file, action-127 to 132):
  NO as it stood: the replay put the own file's op before the first
  recompute; it now goes after the last file op (before a move that carries
  no edit), which leaves every other trace's order as it was. All six pass.
- Unchecked point 2 (a move into the not-yet-made `previous-<stamp>/`):
  the move makes its folder (yes); Undo puts the file back but LEAVES THE
  EMPTIED FOLDER behind (not taken away as the contract's trace says; the
  trace replay does not measure folders). Not built; parked.
- Must-fail rows: `vm-tools/guest/949-s7b1-mustfail.json`, 6 rows, never run.

### Parked (S7b1)

- Undo of a rollover leaves an empty hidden folder `previous-<stamp>` behind
  in the course's publish state; the mac's trace takes it away.
- A last-year page record copy the teacher deleted by hand: today the whole
  Undo of the rollover is refused (as for any plain move changed since); the
  brief wanted the rest put back. Test written and skipped, a ruling first.
- A refusal of the dates-already-right release (no sentence of its own): the
  teacher would see the general "could not ..." reply of Roll Over to a New
  Year when the class dates were already right and the release of last
  year's page record could not be made (a file of it locked or unreadable).

## S7b2 brief (for a cold start)

Invariant: a rollover onto a new website is one `rollOver` step: dates,
timetable, the leftovers (S7b1), each record `ReleaseSite` moves as a
`moveApart`, and a deploy set for later turned off as its `external`
`scheduledDeploy:<task>` op (contract `rollOverOntoANewWebsite`, stackCases
`rollOverTurningOffASchedule`).
- Files: `Plantoir.Core/Undo/UndoActionStep.cs` (`MoveAFile` takes a kind,
  `move`/`moveApart`/`setAside`, carried into `RecordableFileMoves`; no new
  link code); `Plantoir.Core/Assist/AssistWorkspace.cs` (`ReleaseSite`
  2980 becomes a planner into the step; `ApplyReDate` gains the website
  choice); `Plantoir.Mcp/PlantoirTools.cs` callers 1315 (RollOverSection),
  1516 (ReDateClasses), `SettleTheWebsiteAfterARollover` 1647 and
  `SettleTheWebsiteFromTheMenu`, `TurnOffAnyScheduledPublish` 1849 (plan
  as `TaskScheduling.CancelScheduledDeployAsAStep` does: `SetExternal(target,
  places.Read(target).Value, null)` into the SAME step).
- Order today: `ApplyReDate` makes the step, THEN the website is settled.
  Move the decision first: work out new/same and run the records' refusals
  ("could not tell", "still pinned", #899 night-2w, said exactly as today)
  BEFORE `ApplyReDate`, pass the release plan in, and keep the reply's
  sentences after. Mac shape: `AssistToolRunner.swift` ~5927,
  `DeployCommand.planSiteRelease`, `KeptNames` (never two ops on one place).
- Legacy `.netlify_site.json` lives in the build root, outside the working
  folder: cannot be an op; leave it to S7b3 (waits for a ruling).
- Clock seam: `MomentOfTheRollover` (S7b1) for the kept names
  (`previous-2026-09-08_070000`).
- Tests first: `UndoRolloverStepTests` (one step holding dates, records,
  leftovers, turned-off task; Undo all back; a deploy writes a new record:
  records left apart and named, rest back, step before still undoable; two
  hosts; menu and assistant make the same step; nothing on `UndoHistory`),
  run beside RollOverFromTheMenuTests, RolloverWebsiteTests,
  RollOverCouldNotTellTests, RolloverLegacyMarkerInTheBuildRootTests,
  UndoActionStepContractTests, UndoActionTraceContractTests, UndoMoveApartTests,
  UndoLeftApartTests, UndoWriterScanTests, NamedGapLedgerTests (convert
  `rollOverOntoANewWebsite`; let go action-121 to 126, `Reason899W28Rollover`,
  `Reason899W7U3b` once unnamed; take out the W7c guard for moves).
- Must-fail rows 1, 2, 4, 5 of the old brief. Kill tests: making stopped at
  each `beforeSwap`, and an Undo stopped in the group, settled all or none
  (S7a's `UndoMoveApartTests` shape).

# #949 S7b: Roll Over to a New Year is one step (Windows)

Started 09:17 (2026-12-18); hard stop 11:07 (110 minutes). Writer: Fable 5.2.
Base: S7a's head f7a341777. Stopped at 09:20 on the token budget, with no
product or test code written: the premise check showed three gaps that make
this piece larger than one invariant at 70k, so it is split below rather
than left half built.

## What the reading found (the premise check's gaps)

1. **The contract does not make the published-pages fragments `setAside`.**
   `contracts/undo-action-steps.json`, `rollOverOntoANewWebsite` and
   `rollOverKeepingTheWebsite`: each fragment is a plain `move`
   (`standsApart: false`) into `section1.published-pages.previous-<stamp>/`,
   the links checklist's answers a `writeFile` removal, the Netlify record a
   `moveApart`. Ops in order: editLine, writeFile, move, (moveApart),
   recompute. The replay compares against these values, so Windows must
   follow the contract, not the brief's wording "each leftover ... as a
   `setAside` op".
2. **On the Mac, `setAside` is only for the stale leftovers brought in from
   the built output** (`section<N>.from-built-output[.<k>].json`;
   `DeployCommand.planSiteRelease`, `LegacyNetlifyRecord.moveTheLegacyMarkerIn`).
   Windows has no bring-in at all: `AssistWorkspace.ReleaseSite` moves the
   legacy `.netlify_site.json` where it lies, and on Windows that is the
   build root under `%LOCALAPPDATA%` (`LegacyMarkerHomes`), OUTSIDE the
   working folder. A step cannot name a place outside its working folder
   (`UndoActionStep.RecordableFileMoves` gives null when `RelativeOf` fails),
   so the legacy marker cannot be a `moveApart` of the step until Windows
   brings it in first, as the Mac does. That port is its own piece.
3. **The rollover is two calls, not one.** `ApplyReDate` makes the step and
   returns; `PlantoirTools.SettleTheWebsiteAfterARollover` then releases the
   records (`ReleaseSite`, on `UndoHistory`) and turns off the schedule
   (`TaskScheduling.CancelFor`, outside any step). Both callers (the
   assistants' path at 1315/1516 and the menu's `SettleTheWebsiteFromTheMenu`)
   must decide the website BEFORE `ApplyReDate` and pass it in, so the
   records' refusals ("could not tell", #899 night-2w) are said before the
   step is made. The dates-already-right path
   (`ReleasePublishedPagesForARollover`, `releasedWithTheDates: false`) needs
   a `rollOver` step of its own too. The kept names carry a stamp
   (`2026-09-08_070000` in the contract), so the replay needs a clock seam
   for it, as the Mac's `momentForATest`.

Also useful for the next writer: `UndoActionStep.MoveAFile` makes only
`move`; it needs a kind (`moveApart`, `setAside`) passed through to
`RecordableFileMoves`, with no new link code (the existing `UndoLinks.Look`
stays as it is; the standing rule forbids adding any).

## Proposed split

- **S7b1, the leftovers in the step (keeping the website):** `ApplyReDate`
  plans each fragment as `MoveAFile` (`move`), the answers and the classes
  kept at their dates (#475) as `Remove`, inside the rollover step;
  `ReleasePublishedPages` loses `_undo` (and the dates-already-right path
  makes its own `rollOver` step); a clock seam for the stamp; convert
  `rollOverKeepingTheWebsite` in `UndoActionStepsOnWindowsTests` (Converted,
  Lay, Run with website "same"); let go its ledger row. Must-fail rows 3 and
  6 of the brief belong here.
- **S7b2, the records and the schedule:** `MoveAFile` with a kind; the
  website decided before the step in both callers; each record a
  `moveApart`; the schedule's turn-off as its `external`
  `scheduledDeploy:<task>` op; `rollOverOntoANewWebsite`, action-121 to 132,
  `Reason899W28Rollover`, the W7c trace guard; brief rows 1, 2, 4, 5.
- **S7b3 (or a ruling first), the legacy marker:** port the Mac's bring-in
  of the built output's `.netlify_site.json` into the working folder, with
  its `from-built-output` leftovers as `setAside` ops. Until then a legacy
  marker in the build root cannot be in the step at all.

## Tests, rows, kill tests

None written, none run; no must-fail rows file (nothing to break yet).
No interface change, no words. Thread safety: nothing written.

## Questions for Russell

- None of his; the split above is the director's to accept.

## Set aside

None.

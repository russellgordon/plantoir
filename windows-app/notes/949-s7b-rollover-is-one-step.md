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

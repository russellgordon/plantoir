# #949 E9 (Windows): one press of "Add Them" is one Undo step

First writer (14:12) found the plan and stopped at its budget. Second writer: started 14:29, hard stop 15:49 (80 minutes).

## What landed

- `AppSettings.FigureAddOnsHold` (the mac's `HeldChoice` with its `HeldChoiceClaim`): `HoldFigureAddOnsAnswer` sets the copy at once (Settings' toggle reads it); `SpelledAsStored` writes the held BEFORE while it waits, as for an uncommitted Account ID. The pass takes it once (`TakeForTheStep`, under the hold's lock) and puts `preference:ObsidianFigureAddOns` before/after as an `external` op in its own `addFigureAddOns` step; marked carried only after `step.Make()`; a refused step gives it back. `ReleaseAsync` at every end of the press: with no pass step (nothing to add, the pass refused, Obsidian not closed, the reopen answered no) one `changeSetting` step through `ChangeInOrderAsync`, from the held before; refused, the copy goes back.
- An answer already stored holds nothing (`Before == After`), so a second press carries only its own answer.
- The mac's #1075, which Windows did not follow (no hold before E9): `AnswerObsidianFigureAddOnsAsync`'s plan drops a held answer first (the toggle and Not Now with Don't ask again), the copy reads as stored, and the Settings step is its own. Four lines on the path already changed.
- The route: `AddThemAsync` holds, runs the three ends, releases in `finally`, then opens. `IObsidianWorld.HoldAnswer`. The queue and `Install` take `riding`; a test's settings give the pass their list and door.

## Runs (VM A)

- Tests first 350a20402: `UndoFigureAddOnsStepTests` 5 of 19 red (E9 1, 3, 4, 5, 6); E9 2 green there (today's press already makes one Settings step when nothing is added), kept as the guard for must-fail row 3.
- Head 8902a14ee: `UndoFigureAddOnsStepTests`, `UndoSettingsStepTests`, `ObsidianFigureAddOnsTests`, `UndoWriterScanTests`, `ObsidianOpenRouteTests`, `UndoReachTests`, `UndoReachCasesTests`, `AssistUndoIsEditUndoTests`: 138 passed, 1 skipped, 139. App project Compile target: no error in `ObsidianWorld.cs` (the rest is the target's usual XAML noise).

## Must-fail rows

`vm-tools/guest/949-e9-mustfail.json`, 6 rows, each `find` once (checked): 1 the answer not carried (Win-33 row 5); 2 stored as its own step as well; 3 the hold not made a step when no pass step; 4 not shown until the end; 5 the switch does not drop it (#1075); 6 another setting's save stores the held answer.

## E8 review LOWs (4b001607b)

1. `UndoReach` remarks corrected (the server reads it; only the app sets `Diagnostic`); the E8 notes' server line says none. 2. `UndoJournal.ReachedRoot` falls back to the step's path only for a journal a test builds (`TrustsItsOwnCanReach`, false for `UndoForThisProcess`). 3. `DriveIsConnected` dropped (Carries' `Directory.Exists` already passes such a drive over; the test says so); the Cancel reply asserted letter for letter. 4. `UndoReachCasesTests` in `SharedActivityState`.

## Set aside (very unlikely)

- Undo or Redo of an older add-ons answer step while a press holds the answer: the store's write replaces the held copy. Line: the trail's Undo line for that step.
- A Settings change refused (list held) after it dropped a held answer: the press's answer is lost; the switch shows the stored value. Line: the list's own refused line.
- The switch turned off in the instant the pass has taken the answer but not written it: the Settings step expects the old value and is refused. Line: the list's refused line.
- Another setting saved in the instant between the pass's step being made and the hold marked carried: the file briefly holds the old answer until the next save. Line: none.

## Parked

none

## Self-check

One invariant; tests first in their own commit, built and seen red; own classes only, VM A; no timed waits, no invisible controls, no interim compatibility; no Mac code; no interface change.

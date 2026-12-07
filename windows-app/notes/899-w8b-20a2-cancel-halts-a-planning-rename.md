# W8b-20a2: Cancel, or Course Settings going away, halts a rename that is only planning (#899, Windows #949)

Base: `origin/issue/899-w8b-20a1-the-plan-walk-has-its-own-thread` (64b08c450). Tests-first commit: 3e708a0f7 (compiles; a stub `FolderRenameRun` that halts nothing). Code: a77c275c1.

## Built

- `Plantoir.Core/Models/FolderRenameRun.cs` (the mac's `FolderRenameRun`), one per press of Rename:
  - `Start(workingFolder, courseCode, (claim, token) => …)`: takes the ONE claim (`BeginFolderRename`, refused with `renameFolderUnderWay`), registers the run, runs the rename with 20a1's token, and awaits `Task.WhenAny(work, halted)`. Halted: returns null at once, never waiting for the walk; the walk's late answer is dropped (`DropTheLateResult` observes its exception; nothing is written because the swap is refused to an ended claim and the token stops the plan). Otherwise the outcome, or the rename's exception. `finally` forgets the run and its claim.
  - `HaltIfStillPlanning()`: THE halt. Calls `CourseActivity.EndFolderRenameIfStillPlanning(claim, halting)`, which in ONE `lock (_gate)` entry refuses a claim whose swap has begun, else removes the claim (course given back, `FolderRenameChanged` raised outside the lock) and cancels the token. True when nothing runs or the run has ended.
  - `CancelIsEnabled` (→ `CourseActivity.FolderRenameCanBeHalted`, under the gate): true before, while planning and after the end; false from the swap's mark until the end.
  - `RunsUnderWay()`: the registry (the mac's `runsUnderWay`), for 20b1.
- `CourseSettingsView`:
  - The sheet's `Closing` (Result None: its Cancel, Escape, and Hide) calls `run?.HaltIfStillPlanning()`; refused (swap begun) → `args.Cancel = true`, the sheet stays.
  - The page's `Unloaded`, only when `!IsLoaded`, calls `_renameRun?.HaltIfStillPlanning()`. Not in `LetGo` (the window's close is 20b1's).
  - Cancel's drawn state: `ShowCancel()` sets the template's `CloseButton.IsEnabled` from `CancelIsEnabled` (its standard disabled look), from `ShowRenaming` and from the page's existing `OnFolderRenameChanged` (no new subscriber), which the swap's mark raises.
  - The press: a halted run says nothing (`sheetStaysUp = false; return`), as the mac's "said to no one"; `RenameFolderAsync` takes the run and starts through `run.Start` (still `OnItsOwnThread`), writes no trail line for a halt (the mac's `renameFolder` writes none).
- `RenameHoldingTheCourse` stays for its tests (19a1's); the view no longer calls it.

## The riding LOW (19a4 review 1, LOW 1)

No rename now goes on unseen. While planning, Cancel or Escape halts it: the course comes back, nothing is written. Once the swap has begun, Cancel is disabled and Escape is refused (`Closing` cancels), so the sheet stays up with its ring until the rename ends: a failure shows on the sheet's problem line with the field focused; a could-not-finish closes the sheet and shows the Put It Back alert (`renameOffer`, set before `Hide`). This is the mac's `StringListEditorView`: `cancelIsDisabled = !renameRun.canBeHalted`, `.interactiveDismissDisabled(isRenaming)`, and `reportRename`.

## Cancel during the press

No experiment was needed: since 19a4a the press holds no deferral (`args.Cancel = true` and returns), so Cancel is pressable while the rename runs; LOW 1 itself observed it closing the sheet. `RenameFolderCancelUiTests` presses it during a held plan.

## Platform lines followed

- Apple HIG, Progress indicators: "If people can interrupt a process without causing negative side effects, include a Cancel button." (planning: Cancel enabled; swapping: it is not, a halt would leave a part-way rename.)
- Apple HIG, Sheets: "Cancel (or Close) button dismisses a sheet without saving any changes."
- Microsoft Learn, Dialog controls: "Dialog controls are modal UI overlays … They block interactions with the app window until being explicitly dismissed." and, of the CloseButton: "This experience will happen when: The user clicks or taps on the CloseButton. … The user presses the ESC button on the keyboard." (hence the halt is in `Closing`, which both reach, and Escape is refused there while Cancel is disabled).

## Red lines (tests first, 3e708a0f7, VM A)

`FolderRenameHaltTests` 6 failed of 6: the held halt (outcome not null), the swap halt (not refused), Cancel's rule (true once swapping), the registry (run not held), the one-lock source test (`EndFolderRenameIfStillPlanning` absent), the callers source test (no halt in the view).

## Runs (a77c275c1, VM A)

- Unit: `FullyQualifiedName~Rename` (every rename class: `FolderRenameHaltTests`, `FolderRenameWalkTests`, `SpecialFolderRenamerTests`, `FolderRenameClaimTests`, `FolderRenameRefusalTests`, `FolderRenameShownTests`, `FolderRenameGreysTests`, `FolderRenameButtonsTests`, `UndoRenameFolderStepTests`, `RenameFolderHeldForTestsTests` and the other rename classes) 353 of 353; `NamedGapLedgerTests` 8/8; `UndoWriterScanTests` 5/5; `UndoOpKindsContractTests` 78/78; `DialogTitleScanTests` 7/7; `QuestionDialogScanTests` 16/16. (`winvm.sh suite` cannot pass a `|` filter through `prlctl`, hence one broad filter.)
- `774-app-build.ps1` Build succeeded. UI: `RenameFolderCancelUiTests` 1/1 (17 s), `RenameFolderUnderWayUiTests` 1/1 (21 s), `RenameFolderBusyUiTests` 1/1 (19 s).

## Must-fail

`vm-tools/guest/899-w8b-20a2-mustfail.json`, six rows, ASCII only, each `old` once at the head (checked): 1 the rename waits for the walk; 2 the claim's end and the cancel moved out of the lock; 3 the page's Unloaded does not halt; 4 the halt on any Unloaded, a late one included (the brief's "tied to Closing only" is row 3's break: with the page's call gone only Closing halts; row 4 instead breaks the `!IsLoaded` tie); 5 Cancel's rule left true; 6 (`suite: ui`) Cancel's `Closing` does not halt. Not run by me.

## Not built

The brief's UI test (b), leaving Course Settings for a section while the sheet is held: the sheet is modal over the window (Microsoft's line above), so the page cannot be left in its window while the sheet is up; the page's halt is pinned by the source test and its row. Parked question below.

## For the next piece (20b1)

The one halt is `FolderRenameRun.HaltIfStillPlanning()`; the registry is `FolderRenameRun.RunsUnderWay()`. A close that goes ahead calls the halt on each run; a false answer is a run whose swap has begun, to be waited for (`FolderRenameChanged` is raised when it ends).

## For the director

- Parked: with the Rename sheet modal over its window, how does a teacher leave Course Settings while a rename plans (the brief's UI (b))? Reachable perhaps only through the window's close, which is 20b1's.

## Self-check

1. One invariant; nothing out of scope (no close, no sentence, no contract, no ledger). Yes.
2. One halt function, `FolderRenameRun.HaltIfStillPlanning`; callers: the sheet's `Closing` (Cancel, Escape) and the page's `Unloaded` when `!IsLoaded`; `git grep` shows those two. Yes.
3. `EndFolderRenameIfStillPlanning` and `RenameSwapBegins` each decide in one `lock (_gate)` entry. Yes.
4. A halted rename writes nothing (tree compared byte for byte, no record); the late result dropped and its exception observed. Yes.
5. Cancel visible, enabled while planning, standard-disabled from the swap; no invisible control, no new sentence, no confirmation. Yes.
6. No sleep or timer: tests wait on events and tasks, the UI test on element states. Yes.
7. Tests-first commit compiles; 6 of 6 red; every must-fail `old` once. Yes.
8. No run left going; VM A's lock mine, released; VM A parked. Yes.

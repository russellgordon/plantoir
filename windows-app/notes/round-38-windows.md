# Round 38, Windows

Start 08:32, hard stop 10:22 (110 minutes). Branch int/40-round-38 from 043afcc27.

HIG, Alerts, read live 2026-12-18 (alerts.json): the title is "complete and specific", "describe what happened ... and why"; a full-sentence title takes its ending punctuation; tone "direct ... neutral", "avoid being ... accusatory". The new sentences are shown through the existing Undo refusal alert (title = first sentence, message = the rest, `EditUndoWording.Parts`); no new control.

## Job 1 (ffadaf7ef)
- `NamedGapLedger`: `removeCourseObsidianQuestionWithScheduledDeploys` joins #1092's hold (Windows has not built the Remove Course Obsidian question). The six Mac-only sentences (`editUndo/RedoCouldNotTellWhy`, `FileLocked`, `FileReadOnly`) held under #899, V200, `Reason899Round38MacOnly`. There was no existing Mac-only style in the ledger: these are held as `Owed`, so `publish.ps1 -Sign` would refuse the v2.0.0 cut while they stand (they are never owed). Needs a director's decision (a Mac-only list, or `appliesOn` in the contract).
- `undoRollOverNewWebsiteNotDeletedTitle`: Windows neither says nor tests the title (held for S7c); nothing to follow.

## Job 2 (Round 38 number 5)
- `TaskScheduling.CancelScheduledDeployAsAStep(..., out bool byTaskScheduler)` (true only when the thread-static `LastRemovalRefusal` was set by this cancel); `RemovalRefusedSentence`: Task Scheduler's "Windows would not remove the scheduled task: …", the Undo list's "The scheduled deploy could not be removed: …" (the Mac's words in `ScheduledDeploy.swift`; NO contract key holds them: the brief's "contract key the Mac uses" does not exist). Sidebar uses it. The assistant's reply ("That could not be cancelled: …") is unchanged.
- Tests: `UndoDeployLaterStepTests` 12, 13 (the list made unwritable: a file where its folder would be), 14 (source).

## Job 3 (Round 38 number 1, Windows only)
- Today: an in-use refusal (`FileIsInUse`, Win32 32/33 and every rename/delete failure not room or permission) of a teacher's page says Round 33's "“page” could not be changed" (kept); of any other file said nothing. Round 37 number 7's "OneDrive is using" was never built on Windows.
- Now: an in-use refusal naming a file that is not a teacher's page or folder says `editUndo/RedoInUseByAProgram` when Windows names one program, else `…InUseByAnotherProgram`; a Settings change's plain item says them with "this change". An in-use refusal naming no file (the door's "another change under way") still says nothing.
- `IProgramUsingAFile` seam; real `ProgramUsingAFileByRestartManager` (RmStartSession / RmRegisterResources / RmGetList / RmEndSession; session ended in `finally`; no changeable static). Named only when every holder (Plantoir's own process left out) gives the same non-empty `strAppName` (several processes of one program are one program); none, two different names, a nameless holder, or any failure: "another program". `EditUndoMenu` asks it off the UI thread just after the refusal, with the file under the working folder.
- Real test: in-process `FileShare.None` handle, counted with `countsThisProcess: true` (not a child process); the app's look-up leaves Plantoir out.
- Not written: an end-to-end Choose with a held non-page file (EditUndoFolder makes pages only).

## Set aside
1. `Classify` in UndoSwap calls every rename/delete failure that is not room or a read-only file "in use": such a file now says "another program is using…" (support log: "<file> is in use by another program").
2. Only Plantoir itself holds the file: "another program" (support log the same).

## Questions for Russell
(none new; the ledger point above is the director's)

## Fix round (09:16, hard stop 10:46), after `2026-12-18-review-round-38-win.md`
- MEDIUM 1: `UndoRefusal.SharingViolation` (Win32 32/33: the check's read via `UndoDoor.RefusalOf`, the swap's re-read, the identity check, `RefusalFor`). `IProgramUsingAFile.WhoHolds` answers `FileHolders` (none or cannot tell / holders but no one name / one name, plus `OnlyPlantoir`). An in-use sentence only for a sharing violation or a holder other than Plantoir (`EditUndoWording.ShownInUse`); every other case says what it said before (a file of Plantoir's own: nothing; the trail line names the file).
- MEDIUM 2: the six Mac-only keys left the ledger; `UndoWordingHeldHereTests.SaidOnlyOnTheMac` (kept out of `GapsIn`, asserted in the contract and never said here).
- LOW 1: named only for RmMainWindow / RmOtherWindow; a service, Explorer or critical process is "another program"; any holder whose name starts "Plantoir" (the runner, plantoir-mcp) is Plantoir's own.
- LOW 2: only Plantoir held it: what was said before, and the refusal's trail line ends " (only Plantoir held it when asked)". With a sharing violation too (a holder that let go before the look-up): also what was said before, as the director ruled.
- LOW 3: `ProgramUsingAFileByRestartManager.Judge` tested over made-up holders. NOT written: a behavioural test through `EditUndoMenu.Choose` with a fake look-up (no swap seam found that refuses a non-page file as in use within budget).
- LOW 4: parked (the teacher's own page in use).

## Questions for Russell (fix round)
1. On Windows, when Windows refuses an Undo for lack of permission and no program has the file open, or for a reason Plantoir cannot tell, what should Undo say? (Candidates: the Mac's "Plantoir could not undo Save Course Settings. Choose Edit > Undo again.", or a Windows form of the read-only sentence.)
2. On Windows, when OneDrive or another program is using one of the teacher's own pages, Undo still says "“Unit 1, Day 1” could not be changed. Wait a moment, …". Should it name the program, as Round 37 number 7 and Round 38 number 1 suggest?

## Where the fix round stands (wind-down, 2026-12-18)
- Done in code at f276cc2e0: MEDIUM 1, MEDIUM 2, LOW 1, LOW 2. LOW 3 half done (naming rules tested; no behavioural test through EditUndoMenu.Choose). LOW 4 parked as a question.
- Unproven: f276cc2e0 not yet shown to compile; run r38f-1 (VM A) was going at wind-down, result in `vm-tools/runs/r38f-1.proof.txt`. The SharingViolation flag at the UndoSwap sites has no test of its own.
- Must-fail rows: 7, 8, 9 changed; 10 to 13 added (vm-tools 51f2d04); rows 1 to 6 unchanged. None run.
- r38f-1 (VM A, f276cc2e0): builds; 262 passed of 264, 1 skipped, 1 failed: `UndoSwapTests.AHolderThatDoesNotShareDeleteIsRefusedNamedAndTheEarlierSwapsReversed` (line 77 compares the whole refusal record; the swap now sets `SharingViolation = true`, so record equality fails). Next agent: expect `{ SharingViolation = true }` there (it is a 32 sharing violation, so the flag is right), then re-run that class. Not fixed: wind-down.

## Resumed 12:42 (hard stop 14:42): fix round finished, Round 39 numbers 1 and 2, #1105
- Merged origin/dev 164792a1d: no conflicts.
- Step 1: UndoSwapTests line 77 expects the flag (line 156, MoveFileEx under a delete-sharing holder, is error 5: no flag, left as it was). The Edit menu's refusal path is driven with a fake look-up (a page held with FileShare.None: `TheEditMenuAsksItsLookUpAndSaysTheProgram`, `OnlyPlantoirHoldingItIsSaidInTheTrail`). The flag at the check (`TheChecksInUseCarriesTheSharingViolation`) and at the swap (UndoSwapTests line 77).
- Step 2: `UndoRefusal.AccessDenied` (Win32 5). A teacher's page shown in use: the page sentences; a file not the teacher's, not shown in use: access denied or a write refused for permission says read-only with File Explorer, every kept name taken or any other cause the plain fallback. A teacher's page NOT shown in use (access denied, no holder) keeps Round 33's sentence: Round 39 number 2 replaces it only for a page in use. Contract keys added (Windows only): editUndo/RedoPageInUseByAProgram, editUndo/RedoPageInUseByAnotherProgram, editUndo/RedoFileReadOnlyOnWindows, object windowsRound39 (why); inUseProgram.why changed: CouldNotTellWhy now both platforms. CouldNotTellWhy left SaidOnlyOnTheMac.
- Step 3 (#1105): UndoStackContractTests.MacOnlyCases (the next-login row), ContractTests.SaidOnlyOnTheMac (undoScheduleStartsAtTheNextLogin); both owed entries and Reason899NoNextLoginOnWindows deleted; two sentences in contracts/README.md under Named gaps. Sweep: no other reason is "never"; Reason873R5wNoAssistantSafetyCopy ("nowhere on Windows that says it yet", #1069) left as owed.
- r38g-2 (VM A, fe6e861e3): 697 passed of 698, 0 failed, 1 skipped. (r38g-1 at 8f51b03f9: UndoSwapTests line 156 is access denied, now expected.)

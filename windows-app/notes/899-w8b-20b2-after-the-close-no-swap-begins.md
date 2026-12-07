# W8b-20b2: once the close goes ahead no rename starts or begins its swap (#899, Windows #949)

Base: `origin/issue/899-w8b-20b1-the-close-waits-only-for-a-swap` (d97116259; `origin/dev` already in it). Tests-first commit: 85ac46807 (compiles; stubs: a notice never raised, a Rename rule that ignores the quit, the swap hold's Debug members never called). Code: af4a28da3.

## Built

- **THE flag at the swap's one moment.** `CourseActivity.RenameSwapBegins` reads `QuitGoingAhead.Shared.HasGoneAhead` first inside its one `lock (_gate)` entry, before the restore check and `MarkSwappingLocked`; refused, it marks nothing and the rename throws `NothingWasChanged` with the cancellation's text (the existing refusal), writing nothing. The mac's `FolderRenameRun.swapBegins`. No second flag. Why one entry is enough: the close sets the flag (`pass.GoAhead()`) on the window's thread BEFORE `CloseWaitsAfterHaltingWhatOnlyPlans` asks, under the same gate, whether a swap is under way; so a swap either marked itself before that question (and is waited for) or enters the gate after it and reads the flag set (refused). `HasGoneAhead` is now backed by a `volatile` field, since a rename's thread reads it.
- **The notice: one per fact.** `QuitGoingAhead.HasGoneAheadChanged` (new, instance event), raised by the flag's setter only when the value changes: set by `GoAhead`, cleared by a pass ending taken back. 19b1's `FolderRenameChanged` is not raised for it (a different fact).
- **The sheet's Rename.** `FolderRenameRun.RenameCanStart(renaming, quit)` (Core, the mac's `canStart`): `!renaming && !quit.HasGoneAhead`. The sheet's `ShowRename()` sets Rename through `DialogButtons.EnablePrimary` from that rule and the name's check; `Recheck` and `ShowRenaming` both call it. The sheet subscribes to `QuitGoingAhead.Shared.HasGoneAheadChanged` while it is shown (`+=` before `ShowAsync`, `-=` in `finally`), enqueuing `ShowRename` on its thread: no poll. The press refuses on the same rule before it makes a run (`if (!FolderRenameRun.RenameCanStart(renaming, QuitGoingAhead.Shared)) return;`). Rename is the ContentDialog's own primary button in its standard disabled state; no new sentence, control or confirmation.
- **The held swap (Debug only).** `--rename-folder-holds-its-swap-for-tests <release file>` in `App.xaml.cs`'s `#if DEBUG` block sets `SpecialFolderRenamer.HoldsItsSwapForTestsUntil`; `HoldTheSwapForTests()` (inside `#if DEBUG`, as 19a4a's) is called in `Rename` right after `swapBegins()` answered true and before `record.RenameIsStarting` and `step.Make()`, and waits on a `FileSystemWatcher` for the file (no sleep, no poll); `SwapIsHeldForTests` is its probe.
- **`RenameFolderCloseUiTests`** (new): (a) plan held, last window closed: the process ends (within 30 s, waited on the process), no question, folder keeps its old name and its page; (b) swap held (Cancel greys first), window closed: the process does not end within 5 s and the only dialog up is the rename's sheet; release file made; the process ends; `Ideas` holds the page, `Concepts` is gone, `course_config.json` names `Ideas` and not `Concepts`. The 5 s in (b) is the one bounded wait: a check that the app has NOT ended has no event to wait on.

## Where the brief's plan did not fit this base

- The brief's line numbers were stale; everything was found by name. Nothing else differed: 20b1 had already put the close's wait and the halt in place, so this piece adds only the refusal, the rule, the notice and the hold.
- The hold sits before `record.RenameIsStarting` (the interrupted-rename record), not just before `step.Make()`: the swap is marked, nothing is written yet. The source test pins swap question < hold < `step.Make()`.

## Platform lines followed (read 2026-12-07)

- Apple HIG, Buttons: "System buttons offer a range of styles that support customization while providing built-in interaction states, accessibility support, and appearance adaptation." and (visionOS) "buttons use different visual styles to communicate four different interaction states" (one of them Unavailable). Hence the sheet's own Rename in its built-in unavailable state, not a hidden or custom control.
- Microsoft Learn, Dialog controls: "Using the built-in buttons will position the buttons appropriately, ensure that they correctly respond to keyboard events, ... and will make the dialog look consistent with other dialogs." `ContentDialog.IsPrimaryButtonEnabled`: "Gets or sets whether the dialog's primary button is enabled." (`DialogButtons.EnablePrimary` sets it.)

## Red lines (85ac46807, VM A, `~Rename`)

7 failed of 369: `FolderRenameCloseTests` `RenameSwapBeginsReadsTheFlagInsideItsOneLockEntry`, `TheQuitRaisesItsNoticeWhenTheFlagChangesAndOnlyThen`, `TheSheetsRenameMayBePressedOnlyWhileNothingRunsAndNoQuitIsGoingAhead`, `WithTheQuitGoneAheadASwapIsRefusedMarksNothingAndTheRenameWritesNothing`, `TheSheetsRenameFollowsTheQuitsNoticeAndThePressStartsNothingWhileItGoesAhead`; `RenameFolderHeldForTestsTests` `AHeldSwapHasBegunWritesNothingAndFinishesWholeOnceTheReleaseFileExists` (30 s, never held), `TheSwapsArgumentAndHookExistOnlyInADebugBuildAndHoldAfterTheMarkBeforeTheMake`. `WithTheQuitTakenBackANewRenamesSwapBeginsAndFinishes` passes on the stub by design (it pins what must not change).

## Runs (af4a28da3, VM A)

- Unit: `FullyQualifiedName~Rename` 369 of 369 (`FolderRenameCloseTests`, `RenameFolderHeldForTestsTests`, `FolderRenameHaltTests`, `FolderRenameClaimTests`, `SpecialFolderRenamerTests` and every other rename class); `QuitGoingAhead` 9/9; `QuitConfirmation` 5/5; `NamedGapLedger` 8/8; `UndoWriterScanTests` 5/5; `UndoOpKindsContractTests` 78/78; `DialogTitleScanTests` 7/7; `QuestionDialogScanTests` 16/16.
- `774-app-build.ps1` Build succeeded. UI, once each: `RenameFolderCloseUiTests` 2/2, `RenameFolderCancelUiTests` 1/1, `RenameFolderBusyUiTests` 1/1, `RenameFolderWindowCloseUiTests` 1/1, `RenameFolderUnderWayUiTests` 1/1. VM A parked (suspended) and unlocked.
- `git grep -n "rename-folder-holds-its-swap-for-tests"`: `App.xaml.cs` (inside `#if DEBUG`) and `RenameFolderCloseUiTests.cs` only.

## Must-fail

`vm-tools/guest/899-w8b-20b2-mustfail.json`, five rows, ASCII only, each `old` once at af4a28da3 (checked, edits in order): 1 `RenameSwapBegins` without the flag; 2 the flag read before the lock; 3 `RenameCanStart` ignoring the flag; 4 the swap argument read after `#endif`; 5 (`suite: ui`) the close's wait for a swap removed (`waitsForSwaps = false`, the halt kept), so `RenameFolderCloseUiTests` (b) sees the app end while the swap is held. Not run by me.

## For documentation 12

The close and a Rename folder (20b1, 20b2): when the last window's close goes ahead (THE flag, `QuitGoingAhead.HasGoneAhead`), every rename still planning is halted through the one halt and the close goes through; a rename whose swap has begun is waited for, asking nothing, on `CourseActivity.WhenEveryFolderRenameSwapEnds`. From the flag until it is taken back no rename starts (Rename disabled on `HasGoneAheadChanged`, the press refuses) and none begins its swap: `RenameSwapBegins` reads the flag in the same gate entry as its restore check and mark, so a swap lands either before the close's question (waited for) or after it (refused, nothing written). Windows differs from the mac only in that a window opened while the close waited takes the quit back (#928) and Rename comes back.

## For the director

- Window B is complete with this piece. Left: the parked questions of 20a2 and 20b1 (session end during a swap, the Put It Back alert during the close's wait, a non-last window closed mid-swap) and STATE-2026-11-27-2150 section 6 item 4 (the refusal's `{said}`); nothing new owed by 20b2.
- Parked: a rename sheet open in a window while the close waits for another window's swap cannot arise on Windows today (the waiting close is the last window's); if #928's "a window opened while the close waited" is opened and shows a sheet, its Rename stays disabled until the quit is taken back, which happens when that close finds it no longer quits. Is that right? (A teacher reaches it by opening a new window during the close's wait for a swap and opening Rename folder there.)

## Self-check

1. One invariant; nothing out of scope (no close decision, no halt, no `{said}`, no contract, no ledger). Yes.
2. THE flag read at the swap's one moment, first inside `RenameSwapBegins`' one lock entry; refused, nothing marked or written (unit test compares the tree byte for byte, no rename record). Yes.
3. Rename visibly disabled while the flag is set, on `HasGoneAheadChanged`; no poll; no invisible control; no new sentence; no confirmation. Yes.
4. Both Debug arguments only inside `#if DEBUG` (source tests); their holds wait on file-watcher events. Yes.
5. Tests-first commit compiles; 7 red, named above; every must-fail `old` once at af4a28da3. Yes.
6. No run left going; VM A's lock was mine and is released; VM A parked. Yes.

## 20b review 1, LOW 1 (8809036ad red, 3f620314c fix)

- The Rename sheet's quit notice is held in `_followTheQuit` and dropped by `StopFollowingTheQuit()`, called from the sheet's `finally` and from `LetGo()` (Unloaded, `MainWindow.Closed`), safe twice. Red at 8809036ad: 3 of 32 (`FolderRenameButtonsTests` both let-go pins, `FolderRenameCloseTests.TheSheetsRenameFollowsTheQuitsNotice...`). Must-fail row 6 added.
- VM A at 3f620314c: `~Rename` 369/369, `~QuitGoingAhead` 9/9, `774-app-build.ps1` Build succeeded, `RenameFolderCloseUiTests` 2/2; parked and unlocked.

# #899 Win-27: Rename Course under way, off the UI thread (Windows copy of pm-5)

Writer: Opus, 2026-12-13, started 19:55, hard stop 21:35 (the prompt's 100 minutes); wound down early on the director's word. Base: Win-26's head 17b4e8682 (one stack). Branch `issue/899-wu4d-pm5-rename-course-under-way`.

Commits: riders 33a24ba3f; tests first b657350a0 (with compile stubs); code d67fa6179.

## Riders (Win-26 review LOWs)

- Win-26's notes: item 9 now lists the `reading.NotSet` change (LOW 2); the "settings file that is a link" line corrected: not followed (LOW 3).
- `NamedGapLedger.cs`: the `renameCourseWithASchedule` hold names both things owed, the `{plist, script}` value AND the stand-apart rule (`Reason899W7U3b`) (LOW 1).
- `UndoRenameCourseStepTests.ASettingsFileInTheAppsOwnSpellingComesOutAsTodaysWriteForTheNewCode` (LOW 4): passes.

## Old path, kept or dropped (from Return to the course under its new code)

1. Obsidian quit question and "Obsidian didn't close" refusal: KEPT, unchanged, before anything else.
2. Refusals before planning (validator's problem, same code, "There is already something called {newCode} in this working folder."): KEPT, same words, same order; now on the UI thread before any claim (`CourseRenamer.RefuseBeforePlanning`), and taken again inside `Rename` (same answer).
3. The step (`CourseRenamer.Rename`, Win-26's, unchanged): KEPT; now run by `Task.Run` inside `CourseRenamer.RenameUnderWayAsync`.
4. `RegisterVault`, `Workspace.Reload`, `ApplyState`, selection of the new code, `Refresh`: KEPT, on the UI thread after the await.
5. The notice (`NoticeAfterRenaming`): KEPT, after the claim is given back.
6. Any failure: "Could not rename course" with its message through `ShowError`: KEPT, after the claim is given back.
CHANGED only: the thread, and the claim (taken before the first wait, given back after `Refresh` or before `ShowError`).

## Claim kind (chosen as the Mac did)

Reused the Rename folder store: `CourseActivity.BeginCourseRename(folder, old, new)` adds TWO `FolderRenameClaim`s (`IsCourseRename`, `IsSwapping` from the start) in one turn of the gate; `CourseRenameClaim.Dispose` ends both. So every reader of `CourseIsRenamingAFolder` greys or refuses under either code, and `WhenEveryFolderRenameSwapEnds` (Quit) waits. Words chosen by kind: `RenameMenuReason` (in `BusyReason`, `CopyAPageWaits`, `StartOfYearGroupWaits`), `FolderRenameRefusal`, `WorkUnderWay`. Refused (null, nothing taken) when either code is claimed, a whole-course restore holds either, or the close has gone ahead. The three `undo.wording` keys are literal in `SpecialNames`; the ledger's `UndoWordingHeldHere` row and `Reason899RenameCourseUnderWay` removed.

## Interface

The ring is the Rename folder's existing `ProgressRing` on the course row (indeterminate, its tooltip and automation name the work's words), refreshed by `FolderRenameChanged`. HIG progress-indicators page NOT read live this run (wound down before it); nothing new was drawn, only the words of an existing ring change. Owed by the next writer: read it and quote the lines in these notes.

## Runs (VM B; commit line checked after each sync)

- b657350a0 (tests first), `899-wu4d-pm5-classes.ps1 Own`: 6 failed, 8 passed of 14; red as meant (thread id equal; ring null; sentences empty; sidebar source; claims); `ARefusedRenameTakesNoClaim` green before, as the Mac's was.
- d67fa6179, `All` (21 classes: the brief's, every class calling `BeginFolderRename`/`CourseIsRenamingAFolder` or `CourseRenamer`, `SpecialFolderRenamerTests`, `NamedGapLedgerTests`, `UndoWordingHeldHereTests`): 424 passed, 0 failed.
- App project build (`899-wu4d-pm5-build-app.ps1`): FAILED before compiling, on VM B's vendor runtime check (#965, no Visual C++ runtime beside node.exe), not on this code. `SidebarPane.xaml.cs` is therefore NOT compile-proven: owed (PC suite or a VM with a fetched runtime).

## Must-fail rows (written, not run)

`vm-tools/guest/899-wu4d-pm5-mustfail.json`, 4 rows, each `old` once at d67fa6179 (checked by script), ASCII, each `new` read to compile: (1) the step made on the UI thread; (2) the claim under the old code only; (3) the claim not given back after a failure; (4) the row's ring with the folder's words.

## Left (for a fresh writer)

- Compile-prove the app project (`SidebarPane.xaml.cs`).
- The UI class for the row (brief: "the one UI class for the row in the VM only", under `SCREEN.lock`): not written.
- HIG page read and quoted (above).
- Proof: `vm-tools/win-proof.sh vma wu4d-pm5 d67fa6179 CourseRenameUnderWayTests,FolderRenameClaimTests,FolderRenameGreysTests,FolderRenameShownTests,AssistantRefusesDuringARenameTests,CopyAPageRenameGreysTests,UndoRenameCourseStepTests,UndoWriterScanTests,UndoOpKindsContractTests --red b657350a0 --red-classes CourseRenameUnderWayTests --mustfail vm-tools/guest/899-wu4d-pm5-mustfail.json`

## Parked (for Russell)

- The line keeps the OLD code with the ring while it renames, not the typed code greyed: Windows renames through a dialog, not on the line, and the row's `Title` is the course's key. Should the Windows line show the typed code, greyed, while it renames? (The brief says yes; not built: needs a shown title apart from the key.)
- As on the Mac (its parked item): non-menu reasons still say the folder's words while a COURSE renames: `SectionButtons` (section's greyed reason), `SettingsSaveState` (Course Settings' Save line), a whole-course restore's refusal (`CourseRestorer`), and a Rename folder refused at its click (`FolderRenameRun`/`SpecialFolderRenamer`). The items are held; only the words differ.

## Set aside

- The step's `FinishRecord` sets the in-memory course's code on the worker thread (Win-26's code); a page reading that `Course` object in the same instant could see either code. Reached only by a read in the moment the step lands; the reload replaces the object straight after.
- A course renamed while a second copy of the app has the same working folder open: the claim is per process; the other copy does not grey (ORDER section 7).
- Rename Course started after a quit has gone ahead: refused, nothing taken, and it says the course's sentence. Reached only by Return in the moment of a quit.

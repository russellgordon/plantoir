# #912 F (Windows): Back Up Now names the file another program holds open and offers Try Again

Brief: `vm-tools/briefs/2026-12-12-912-F-back-up-now-names-the-open-file-and-offers-try-again.md`. Writer: Opus 5.5.

## Base

`origin/dev` 1a9a99139. Branch `issue/912-F-back-up-now-names-the-open-file`. Tests first 9241c7f60, product 7c2e03291, then these notes.

## Russell's words (as given in the prompt)

The director's answer (Russell, 2026-12-12): UNHELD. A standard alert (WinUI's usual dialog; "The paragraphs are enough."). Title "The backup could not be saved." Message set as three paragraphs with a blank line between ("not as a giant blob of text. Use extra blank lines to make the message well formatted."): "“{file}” is open in another program, so Plantoir could not back up {course}." / "Nothing in {course} has changed." / "Close “{file}”, then choose Try Again." Buttons Try Again (default, Enter) and Cancel (Esc).

Carried letter for letter, curly quotes included; `{file}` is written `{NAME}` and `{course}` `{CODE}`, the placeholders the contract's neighbouring sentences use (`safetyCopyBlockedByAnOpenFile`). The three paragraphs are joined by `\n\n`, which a `ContentDialog`'s string content shows as a blank line.

## Built

- `Plantoir.Core/Models/CourseArchiver.cs`: `AlertForAFailedBackUpNow` now returns `BackUpNowAlert(Title, Message, OffersTryAgain)` (a record with a two-part `Deconstruct`, so every `(title, message) =` caller reads as before). A `FileHeldOpenException` gives `backupCouldNotBeSavedTitle` over `SharedMediaWording.HeldByAnotherProgram(code, Path.GetFileName(held.FilePath))` and `OffersTryAgain: true`. The trail line is written first, as before, for every error that is not the store's, the held file included. Every other failure is said as #912 W9 left it.
- `Plantoir.Core/SharedMedia/SharedMediaWording.cs`: `BackUpNowHeldByAnotherProgram` (the contract's sentence), `NamePlaceholder`, `BackUpNowTemplateFor(key)`, `HeldByAnotherProgram(code, name)`. The literal lives only here (the file `SharedMediaWordingContractTests.NoReasonIsWrittenInCode` exempts).
- `Plantoir/Views/SidebarPane.xaml.cs` `BackUpCourse`: when the alert offers Try Again, `AskToTryAgainAfterAHeldFile(alert.Title, alert.Message)` (Restore's existing alert: Try Again primary and default, Cancel as the close button, waits for the slot); Try Again runs `await BackUpCourse(course)` at once. Otherwise `ShowError` as today.
- The copy mark: the inner `finally` removes the zip key and calls `ApplyMenuEnablement` before the `catch` runs, so Back Up Now is not greyed while the alert is up, and Try Again's own run marks it again. Checked by reading the method.

## The contract change

`contracts/course-management.json` → new `backups.backUpNow` with a `note` (Windows only, why, which title and button keys the alert reuses) and `wording.heldByAnotherProgram`. One key and its note; nothing else in `contracts/`.

Mac check: `git grep -n '"backups"' -- mac-app/Tests` finds ten reads (`CourseManagementContractTests` 254, 692, 709, 736, 748; `NoBackupShowsASizeTests` 144; `ObsidianFigureAddOnsTests` 1050; `OneSectionRestoreContractTests` 278; `RestoreWholeCourseContractTests` 705; `SharedMediaContractTests` 758). Each reads a named child (`restoringOneSectionsKeys`, `assistantKept`, `pruneCases`, `deleteCases`, `sizeIsLogical`, `restoreOneSection`, `restoreWholeCourse`, `sharedMedia`; `ObsidianFigureAddOns` reads a different file's `backups`); none enumerates every child of `backups`. The key is not in `sharedMedia.wording`, which `SharedMediaContractTests` 324 to 331 holds key for key. On Windows, no test enumerates `backups`' children either (`NoBackupShowsASizeTests` 188 checks one absent key). The Mac gate still runs at the merge window.

## Tests first, red

New `Plantoir.Tests/BackUpNowHeldFileTests.cs`, committed with seams only (an empty sentence, `OffersTryAgain` always false, the view unchanged):

1. `AHeldFileIsNamedAndOffersTryAgain`: red (message is the approved pair).
2. `NothingIsLeftAfterAHeldFile`: guard.
3. `EveryOtherFailureIsSaidAsToday`: guard.
4. `TheTrailLineIsAsToday`: guard.
5. `TheHeldFileSentenceIsTheContractsOwn`: red (empty Windows sentence).
6. `BackUpNowsHeldFileAlertIsRestoresAlert`: red (no `.OffersTryAgain`, no `AskToTryAgainAfterAHeldFile(` in the catch).

## Runs

VM B only (lock `912-F-writer`), sound device cut on wake; never the PC, VM A, a gate, the app or any UI class.

- `vm-tools/guest/912-w8a-full-fetch.ps1` at 9241c7f60: `FULL-FETCH-EXIT 0`, `BUILD-APP-EXIT 0`.
- Tests-first 9241c7f60: `BUILD-EXIT 0`; `BackUpNowHeldFileTests` 3 failed of 6 (1, 5, 6 red; 2, 3, 4 pass).
- Product 7c2e03291, `vm-tools/guest/912-f-classes.ps1` (the brief's 13 classes plus every source-scan file, 80 files with the new one; 88 class names in all): **1205 passed of 1205**, 0 skipped, 4 m 51 s.
- UI classes: none named by the brief; none run (teacher's order for this run: no UI tests).

## Must-fail rows

`vm-tools/guest/912-f-mustfail.json`, ASCII only, each `old` found exactly once in its file at 7c2e03291 (counted: 1, 1, 1, 1). Not run by the writer.

- R1 (`CourseArchiver.cs`): the held-file branch never taken (`&& courseCode == null`): test 1 red.
- R2 (`CourseArchiver.cs`): the message gets `held.FilePath`, the full path: test 1 red (`DoesNotContain("\\")`, contract sentence).
- R3 (`SidebarPane.xaml.cs`): the `OffersTryAgain` block removed, so every failure shows `ShowError`: test 6 red.
- R4 (`CourseArchiver.cs`): the trail note skipped for `FileHeldOpenException`: test 4 red.

## HIG

- Microsoft Learn, "Dialog controls" (read live 2026-12-12): "Ensure that your dialog has at least one button corresponding to a safe, nondestructive action like "Got it!", "Close", or "Cancel". Use the CloseButton API to add this button." CloseButton fires when "The user presses the ESC button on the keyboard." DefaultButton: "The button will respond to the ENTER key automatically." "The "do it" action button(s) should appear as the leftmost buttons." Restore's existing alert already does all of this (Try Again primary and default, Cancel as close); nothing new is drawn.
- Apple HIG "Alerts" (read live through its JSON, 2026-12-12): "Avoid using OK as the default button title unless the alert is purely informational." Cancel is chosen by "Pressing Escape (Esc) or Command-Period (.) on an attached keyboard". "If you need to add an informative message, keep it as short as possible, using complete sentences". Try Again, not OK, is the default.

## For documentation 12

Back Up Now refused by a file held open in another program names that file (its own name) and offers Try Again, as Restore does (#912 F); macOS has no such refusal, so the sentence is `backups.backUpNow`, Windows only.

## For PROGRESS

#912 F: Back Up Now names a file held open by another program and offers Try Again (Windows only).

## Set aside

- A file still held after Try Again. Reached by choosing Try Again without closing the file. The same alert comes again, as Restore's does; nothing goes wrong beyond a second alert.
- A held file inside `.merged_output` or another folder left out of archives. Reached only if a skipped folder were read; the walk never enters one, so no alert would name it. Nothing goes wrong today.
- A file name too long to read in the alert. Reached with a very long file name; the dialog wraps it, and a name could push the buttons down. Nothing is lost.

## Parked

None.

## Self-check

1. Tests-first commit 9241c7f60 built in VM B after the full fetch, before any push: yes.
2. Russell's words letter for letter in the contract (`backups.backUpNow.wording.heldByAnotherProgram`) and as the one Windows constant read by key (`SharedMediaWording.BackUpNowHeldByAnotherProgram`, pinned to the contract by test 5); no other literal.
3. `git diff --stat origin/dev -- mac-app` empty; `contracts/` one key and its note (6 lines).
4. Must-fail rows ASCII, each `old` once.
5. Edge cases only in "Set aside".

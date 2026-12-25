# #1068: the join of the two Try Agains (223-H with 225-K and 225-L)

`issue/1068-try-again-when-another-change-is-made` a26b60db0 with `issue/1068-deploy-offers-try-again-win` d8b75baf8, which holds the Mac half b8ed130af. `int/75-sixteenth-window` 430c88d3f was already inside the first.

**Invariant: at Deploy as everywhere else, one backup of the course belongs to a change, however often it is refused, and it is never one saved before another change finished.**

## Conflicts (8 files), both sides kept

| File | Resolved as |
|---|---|
| `contracts/README.md` | 223-H's first row with the counts read again from the joined JSON: 13, 7, 2, 4, 9, 2, 25, 4, 3. 225's second row: 30, 5, 3 |
| `AssistAgent.cs` (`IHearsTheMenu`) | 223-H's string `TheNextCallsTryAgain`, and 225-L's `TheNextCallsHideWhatWasUnticked` |
| `AssistWorkspace.cs` | 223-H's two values of the Try Again key, then 225-L's `HidesWhatWasUntickedAtDeploy` and its key |
| `SectionVerbs.cs` (2 places) | `string? tryingAgain = null, bool untickedAtDeploy = false`; both forgotten after the call |
| `Plantoir.Mcp/Program.cs` | 223-H's reading of the key, then 225-L's |
| `McpClient.cs` | The string sent as it is, then the unticked key |
| `SectionVerbDialog.cs` (2 places) | All three fields; the call carries both, and the copy saved is noted after it |
| `QuestionDialogScanTests.cs` | `reportsAProblem: true` is 10, counted in the joined tree: 223-F's `AnotherProgramChangedAPageDialog` and 225-L's `HideStoppedAtDeployDialog` are both there |

`contracts/shared-rules.json` joined without a mark. Read again: `theCopyOfTheCourse` is 223-H's (3 cases) and `whenAnotherProgramChangedAPage` is there.

Tree sixteen moved meanwhile and was taken in again at 04e6cb835: one conflict, `contracts/README.md`, the tree's two `renameUnitWord` rows and this join's two `undo.savesOfSeveralPages` rows. Every count was read again from the JSON, `reportsAProblem: true` is still 10, and every must-fail `find` is still there once.

## Changed beyond the marks

The rule itself is 223-H's and is not written again: the old backup is replaced in `AssistToolRunner.backUpOnceForThisConversation` and `CourseArchiver.backUpCourse` on the Mac, in `AssistWorkspace.MenuCopy` and `CourseArchiver.BackUpCourse` on Windows. Deploy had only to say what kind of Try Again it is.

- **Mac, `LaterClassesAtDeployAnswer.hideWhatWasUnticked`:** `isTryingAgain || wasStoppedForAnotherChange`, as `goAhead` has. Without it: another change stops the hide, the new backup cannot be made, and the next Try Again forgets the first backup and leaves it over. It is here and not in `tryAgain`, where the review named it, because both of Deploy's ways to try again pass here, the one after the table too, and a test can run it.
- **Windows, `ClassesDatedLater.HideUntilAnswered`:** it tells the hide null, "yes" or "newCopy", by the rule `SectionVerbDialog.RunChange` has: nothing until a copy was saved; after another change "newCopy", until a copy is saved; after a page, "yes".
- **Windows, `MainWindow.HideClassesForTheDeploy`** takes that string. `SectionDetailView`'s call reads the same and needed no change.
- **Windows, `SectionVerbDialog.ShowTheHideLeftPartWay`:** the dialog of the table is a new one, so 223-H's `_hasSavedACopy` was false in it, and Try Again there would have saved a second copy and left Deploy's over. It is now told that the hide at Deploy saved one. Not named in the review.
- **`DeployOffersTryAgainTests` on Windows:** its menus' server and helpers take the string, and its server reads "newCopy" as `Program.cs` does.

## A fault of 223-H's, mended here

Its first Windows build stopped at `ReferenceReplacer.cs` 107 (CS0123): `World.BackUp` held `CourseArchiver.BackUpCourse` as a method group, which no longer fits since `BackUpCourse` takes `replacing`.

- It is now a lambda that passes no `replacing`. The contract settles it: `referenceCourses.replacing.rule` (2) says the backup made before a reference course is replaced is "never pruned", and that a failed replace deletes nothing of the old course. So nothing is deleted there, as before.
- `BackupOccasionTests` reads `BackUpCourse`'s declaration and would have been red: it now expects the fourth parameter. The occasion still has no default.
- Every other use of `BackUpCourse` in `windows-app/`, tests and window tests included, is a call, and fits. So do the uses of the other members whose signatures 223-H or this join changed: `MenuBackup`, `HeldPaths`, `StartTheirPasses`, `StartOfYearWithoutItsCourse`, `HideUntilAnswered`, `HideClassesForTheDeploy`.

## Tests

- Mac: `DeployOffersTryAgainTests.testOneBackupBelongsToTheHideHoweverOftenAnotherChangeStopsIt`. Windows: `DeployOffersTryAgainTests.OneCopyBelongsToTheHideHoweverOftenAnotherChangeStopsIt`. Each: another change stops the hide twice, then the new backup cannot be saved, then it works. One backup at every step, the newest.
- Must-fail rows, in `vm-tools/guest/`: `225-k-mustfail.json` row 14 follows the new line, rows 21 and 22 are new. `225-l-win-mustfail.json` rows 4 and 5 follow the new lines, rows 23 to 25 are new. `223-h*` stand as they were. Every `find` is in its file once.
- Windows is written, not built: `join-1068-win-proof.json` has both lists' classes and all 47 rows.
- Mac run, 2026-12-25, 02:28 to 02:39, this Mac, Debug: rows 14, 21 and 22 each red on the named test, then both pieces' 38 classes, 717 tests, 1 skipped, 0 failures. The other rows of the two Mac lists were not run again after the join. Run again at c6db501f0, with the newer tree sixteen, 02:41 to 02:52: the three rows red, then the same classes, 719 tests, 1 skipped, 0 failures.

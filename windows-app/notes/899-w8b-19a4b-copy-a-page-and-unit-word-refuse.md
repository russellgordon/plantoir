# W8b-19a4b: Copy a Page into the course and Rename Unit Word refuse while a folder is renamed (#899, Windows #949)

Brief: `vm-tools/briefs/2026-12-06-899-w8b-19a4b-copy-a-page-and-unit-word-refuse.md`. Base: 19a4a b91868b86 (already holds `origin/dev` 986fa1187). Tests first fb029d5b5; code 78e575611.

## Built

- **Copy a Page into the course** (`CopyAPageDialog.cs`). `PrimaryPressed`, stage Ask: `CourseActivity.FolderRenameRefusal(_workspacePath, destination.Code)` is asked before `CoursePageCopy.MakePlan`; refused, nothing is planned. `CopyNow`: asked again first of all, before the deploy question (`IsDeploying`), before "Saving a copy first" and before `Task.Run(() => CoursePageCopy.Copy(…))`; refused, nothing is written and no backup is taken (the backup is inside `Copy`). Both show the sentence through a new `ShowRefusal(sentence)`, which is the result stage's refusal branch lifted out unchanged (the sentence as text, Copy Another and Done); `ShowResult`'s own refusal branch now calls it too.
- **Rename Unit Word** (`CourseSettingsView.xaml.cs` `OpenRenameUnitWordDialog`, the sheet's Rename press): the one function first, before the preview-or-deploy check; refused, the sentence on the sheet's `problem` line (`renameUnitWordProblem`), `args.Cancel = true`, `running` never set, nothing written.
- **Low 1** (19a2 review 1 LOW 3): `AskWhichRestore`'s rename case is now `case FolderRenameUnderWay when CourseActivity.FolderRenameRefusal(folder, item.CourseCode) is { } renaming:` and shows `renaming`, as the assistant-hold case beside it does.
- **Low 2** (19a2 review 2 LOW 2): the guard's header regex is `MemberHeader`: the name is the last word before the declaration's first `(` or `=>`, a tuple return type's parentheses stepped over whole. Checked in Python against every busy call in `Plantoir/` and `Plantoir/Views/`: every owner is named the same as under the old regex.
- **Why the Copy a Page refusal stays in the view, not in Core:** `CoursePageCopy.Outcome.Refusal` carries a Copy a Page wording key that `ShowResult` says through `Say`; the rename refusal is a finished sentence from another table (`SpecialNames.RenameFolderUnderWay`, through the one function). Carrying it in Core would need a second refusal field of another shape on the one outcome. The view asks before `Copy` is called, so no backup is made either way; the source-reading rows are its test.
- Interface reading. Apple HIG, Alerts: "Use alerts sparingly. Alerts give people important information, but they interrupt the current task to do so." and "If you need to provide only information, prefer finding an alternative way to communicate it within the relevant context." Microsoft Learn, Dialog controls: "There can only be one ContentDialog open per window at a time." Followed: no new dialog or alert; each refusal is said in the dialog or sheet the act is already in, where that act already says its deploy refusal. No new surface, button, question or confirmation; nothing is lost (the teacher presses again once the rename ends).

## For PROGRESS

W8b-19a4b: Copy a Page into the course and Rename Unit Word refuse with `renameFolderUnderWay` through the one function while a Rename folder holds the course; both are entry points of `FolderRenameRefusalTests`.

## For documentation 12

- Copy a Page: refused at the press (before the plan) and again before the write, in the dialog's result place, when a Rename folder holds the destination course.
- Rename Unit Word: refused at the sheet's Rename press, on the sheet's problem line, when a Rename folder holds the course; the sheet stays open.

## Tests first, red

At fb029d5b5 (VM A), `FolderRenameRefusalTests` 3 failed of 19:
- `EveryEntryPointAsksTheOneRefusalBeforeItAsksOrWrites` (the four new rows: `PrimaryPressed` before `CoursePageCopy.MakePlan(`; `CopyNow` before `Task.Run(` and before `CourseActivity.IsPublishing(`; `OpenRenameUnitWordDialog` before `CourseActivity.IsPreviewing(`).
- `AskWhichRestoreSaysTheRenameSentenceTheOneFunctionReturned` (low 1).
- `TheGuardNamesAMemberByItsOwnName(line: "    private bool X => Foo(", name: "X")` (low 2).

## Must-fail lines

`vm-tools/guest/899-w8b-19a4b-mustfail.json` (vm-tools 731cda5), five rows, each `old` found exactly once at 78e575611, each tested by `FolderRenameRefusalTests`: the press asks after `MakePlan`; `CopyNow`'s ask removed; Unit Word's two checks swapped; `AskWhichRestore` back to `FolderRenameIsUnderWay`; the regex back to lazy. Run by the clerk.

## Runs (VM A)

- 78e575611, unit: `FolderRenameRefusalTests`, `FolderRenameClaimTests`, `CopyAPageTests`, `CopyAPageClearsTheLockTests`, `UnitWordRenameContractTests`, `NamedGapLedgerTests`, `UndoWriterScanTests`, `UndoOpKindsContractTests`, `DialogTitleScanTests`, `QuestionDialogScanTests`: 159 passed of 159.
- 78e575611, app (`774-app-build.ps1`, x64 Debug): Build succeeded.
- VM parked on its 02 and suspended; lock released (it named this branch).

## Parked questions

None beyond the ORDER file's question 1 (Copy a Page FROM a course being renamed), built nothing for it.

## Self-check

1. One invariant; the Links offer, Get Ready, the source course, greying, the UI class and the Mac untouched.
2. One function: `PrimaryPressed`, `CopyNow`, the Unit Word press and `AskWhichRestore` call `CourseActivity.FolderRenameRefusal`. `git grep CourseIsRenamingAFolder` shows only `CourseActivity.cs` (the function and 19a1's calls).
3. Rename asked before the deploy: `CopyNow` before `IsPublishing` (a row), Unit Word before `IsPreviewing`/`IsPublishing` (a row), the press has no deploy question.
4. The sentence by key through the function; no new wording.
5. Shown where each act shows its deploy refusal (Copy a Page: the result stage's refusal place; Unit Word: the `problem` line); no new surface, no invisible control, no confirmation.
6. The tests-first commit compiles (it ran); its red tests are named above.
7. Every must-fail `old` occurs exactly once at 78e575611 (checked by script).
8. Both riding lows fixed, each with a test.
9. No run going; only my own lock taken and released; VM A parked.
- No ledger row, no `contracts/` change, no Mac change.

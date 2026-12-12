# #912 W3 (Windows): the store's sentences come from the contract

## Base

`origin/issue/912-w2-a-list-reads-and-writes-as-the-format-says` at d5e98d41d. Tests-first commit 7b9ddb084; product commit 709a6486f.

## Mac files copied

- `mac-app/QuartzTeachers/Models/SharedMedia/SharedMediaWording.swift` 1 to 111 (the 19 templates, the four placeholders, `filled`, `withBackup`, `shownInBackups`, `withPath`, `withCount`) into `Plantoir.Core/SharedMedia/SharedMediaWording.cs`, plus `TemplateFor(key)` so a test reads each template by its contract key.
- `SharedMediaStore.swift` 46 to 115 (`Problem` and `errorDescription`) and 230 to 248 (`ProgramResult.whatWentWrong`: a program's words are trail text) into `Plantoir.Core/SharedMedia/SharedMediaProblem.cs`.
- Tests: `SharedMediaContractTests.swift` 306 to 470 (minus 337 to 354, W9's) and its helpers 650 to 755 (`notReadKeys`, `backUpNowKeys`, `lowercaseWords`, `contractKey`, `everyProblemSample`) into `Plantoir.Tests/SharedMediaWordingContractTests.cs`.

## Where C# differs

- `ShownInBackups` takes the `_shared-media` ending off by `SharedMediaNames.IsSmallBackupName` and `SmallBackupEnding` first, then reads the name with today's `BackupItem.From`, which still refuses every `_shared-media` name (W11 changes it). The mac's `BackupItem.from` reads a small name itself, so the mac has no such step; the result is the same.
- `{COUNT}` is filled with `count.ToString("N0")`, this computer's own number format, as the mac's `count.formatted()`. Not written as `CultureInfo.CurrentCulture`, which W2's folder scan bars by token.
- `Problem` is a sealed `SharedMediaProblem : Exception` with a `Case` (enum `SharedMediaProblemCase`), `Named` (file name or path), `Count`, and `ProgramWords`, made by one static function per case. `Message` is overridden and built only from the templates.
- `ProgramWords` is set only for `CouldNotSave` and `CouldNotKeepForUndo`, the two mac cases whose value is "for the trail only". Every other case carries what the mac's carries (a file name or a path) and no program words.
- Test 7 (`NoReasonIsWrittenInCode`): the mac bars `couldNotSave("` in `SharedMediaStore.swift`, so no throw hands a sentence of its own. Translated as: no ordinary string literal in `Plantoir.Core/SharedMedia/*.cs` outside `SharedMediaWording.cs` holds a space and ends in `.`, comments left out, whichever case it would be handed to. A small self-test (`TheScanFindsASentenceAndSkipsAComment`) pins the literal reader. Green at the tests-first commit (the stubs hold no sentence) and after it; it guards the rule for W4 to W7.

## Problem cases

- `notASmallBackupName(String)` → `NotASmallBackupName(fileName)`
- `nameAlreadyTaken(String)` → `NameAlreadyTaken(fileName)`
- `mediaUnreadable(String)` → `MediaUnreadable(path)`
- `mediaNameCannotBeKept(String)` → `MediaNameCannotBeKept(path)`
- `mediaChangedWhileBeingSaved(String)` → `MediaChangedWhileBeingSaved(path)`
- `storeCopyDidNotMatch(String)` → `StoreCopyDidNotMatch(path)` (key `copyDidNotMatch`)
- `mediaHasTooManyEntries(Int)` → `MediaHasTooManyEntries(count)` (key `tooManyEntries`)
- `couldNotSave(String)` → `CouldNotSave(programWords)`
- `backupFolderUnreadable` → `BackupFolderUnreadable()`
- `backupDidNotReadBack` → `BackupDidNotReadBack()`
- `restoreFolderUnreadable` → `RestoreFolderUnreadable()`
- `couldNotMakeAFolder(String)` → `CouldNotMakeAFolder(path)`
- `listUnreadable(String)` → `ListUnreadable(fileName)`
- `couldNotKeepForUndo(String)` → `CouldNotKeepForUndo(programWords)`
- `mediaNotPutBack(String)` → `MediaNotPutBack(fileName)`

## Runs

VM B, `vm-tools/guest/912-w3-classes.ps1` (W2's script with W3's classes).

- Tests-first 7b9ddb084 (before push): tests built, UI test build exit 0; `SharedMediaWordingContractTests` 6 failed of 8 (tests 1 to 6 red; `NoReasonIsWrittenInCode` and the scan self-test green). The app build failed on the Visual C++ runtime (#965); `refetch-runtime.ps1` was run in VM B after it.
- Product 709a6486f: app build 0, UI test build 0; `SharedMediaWordingContractTests` 8 of 8, `SharedMediaListContractTests` 8 of 8, `SharedMediaSweepRuleContractTests` 41 of 41, `BackupsContractTests` 3 of 3, `MachineWordContractTests` 4 of 4, `NamedGapLedgerTests` 8 of 8, `DialogTitleScanTests` 7 of 7, `UndoWriterScanTests` 5 of 5, `UndoOpKindsContractTests` 78 of 78, `FolderRenameButtonsTests` 18 of 18.
- Contract keys now said here: all 19 of `backups.sharedMedia.wording`, letter for letter (`backupCouldNotBeSavedTitle` and `backupCouldNotBeSaved` held as templates only; their door is W9's).

## Must-fail rows

`vm-tools/guest/912-w3-mustfail.json`, not run by the writer. `grep -c` of each `old` in its file: 1, 1, 1, 1. ASCII only.

- R1 (`"Try again."` in `CouldNotSave` becomes `"Please try again."`): `EveryStoreSentenceIsTheContractsWording` red.
- R2 (`ShownInBackups` no longer takes the ending off; `From` then refuses the name): `ASmallBackupIsNamedAsItsWholeTwin` red (the time reads as `whenNotRead`).
- R3 (`CouldNotSave`'s `Message` appends `ProgramWords`): `AProgramsWordsNeverReachTheSentence` red.
- R4 (`WithBackup` skips the `{WHEN}` fill): `EveryProblemsSentenceIsItsTemplateFilled` red (`{` left, sentence not the template filled).

## For documentation 12

- W3: every sentence the shared Media store can show is a `backups.sharedMedia.wording` template in `SharedMediaWording`, filled with what the Backups list shows (a small backup named as its whole twin); `SharedMediaProblem` carries the mac's 15 cases, its `Message` built only from the templates.
- A program's or the system's words travel in `SharedMediaProblem.ProgramWords`, for the trail only; nothing raises a `SharedMediaProblem` until W4 to W7, and no trail event is added here.

## Self-check

1. Tests-first commit 7b9ddb084 built in VM B (tests and UI tests) before push.
2. 19 of 19 keys said, letter for letter (test 1 green).
3. No message carries a program's words; `ProgramWords` does (test 6).
4. `git diff --stat` on `windows-app/Plantoir.Core/Models` (with `BackupItem.cs`), `contracts/` and `mac-app/` against the base: empty.
5. Must-fail rows ASCII, each `old` once.
6. No new sentence outside the contract; no timed wait; no interim sentence.

## Parked

None.

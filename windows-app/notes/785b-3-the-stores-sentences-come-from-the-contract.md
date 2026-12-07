# 785b-3: the store's sentences come from the contract (#785, F3)

Branch `issue/785b-3-the-stores-sentences-come-from-the-contract`, stacked on piece 2 (`ae051c4d2`). Tests first `7136de4d8`; implementation `022907ac5`. `origin/dev` merged in before the last run: already up to date (piece 2's base holds it), so no merge commit.

## For PROGRESS

- `contracts/course-management.json` → `backups.sharedMedia.wording`: sixteen keys, one per `SharedMediaStore.Problem` case, plus `wordingWhy`. Placeholders `{NAME}`, `{PATH}`, `{COUNT}`, `{REASON}`, `{ID}`.
- Mac: new `Models/SharedMedia/SharedMediaWording.swift` holds the templates; `Problem.errorDescription` fills them and nothing else.
- `zipFailed(String)` is renamed `couldNotSave(String)` and carries only the system's (`strerror`) or the zip and unzip programs' own message. Plantoir's own reasons became cases: `backupFolderUnreadable` (the store's group folder), `backupDidNotReadBack` (both "list inside the zip" checks), `restoreFolderUnreadable` (the restore's payload folder), `couldNotMakeAFolder(path)` (a Media folder while putting Media back).
- Piece 2's `SharedMediaStoreTests.assertRefusal` now looks for the path in quotation marks (the sentence quotes it).
- Documentation 09, "Small backups": one sentence naming `backups.sharedMedia.wording` and its pin.

## For documentation 12

Windows shows the store's sentences from `backups.sharedMedia.wording`, by key, never retyped; `{REASON}` takes only the system's or a program's own message, and each reason Plantoir writes itself is its own key.

Windows check: `grep -rn "course-management.json" windows-app/Plantoir.Tests | grep -i wording` has no hit. The `wording` readers in `BackupsContractTests.cs` (144) and `ContractTests.cs` (58) read `assist-wording.json`, not this file, and nothing enumerates every `wording` object of `course-management.json`. `backups.sharedMedia` has no Windows reader (`NamedGapLedger.cs` 600). No row held; `NamedGapLedger.cs` unchanged.

## HIG

"Writing", read live on 2026-12-06 (developer.apple.com, the page's JSON). Guidance used:
- "Write clear error messages … avoid blame, and be clear about what someone can do to fix it": every sentence says what did not happen ("no backup was saved", "nothing was changed") and, where there is one, the one thing to do ("Try again.", "Rename it, then try again.").
- "Choose simple, plain language … avoiding jargon": no machinery word; the barred list is pinned word by word.
- "Be clear … If you can use fewer words, do so": `mediaNameCannotBeKept` drops "a name a backup cannot keep, because"; `tooManyEntries` drops the clause about links.
- "Avoid using we": no sentence does.
- Quotation marks round a name or path, as `restoreWholeCourse.wording.leftAsItWasLocked` does.

## Must-fail lines

All four RED of 4; full lines in `windows-app/notes/785b-3-mustfail.log`, each file restored byte for byte by the script.
- M1 (`nameAlreadyTaken` template "called" to "named" in Swift): `testEveryStoreSentenceIsTheContractsWording` fails at 275, message ending `nameAlreadyTaken`.
- M2 (`mediaUnreadable` branch as interpolation): same test, 275, `mediaUnreadable`.
- M3 ("zip" put into `backupDidNotReadBack` in the contract): `testNoStoreSentenceNamesTheMachinery` 292 `backupDidNotReadBack says "zip"`, and the pin at 275.
- M4 (`backupDidNotReadBack` thrown back as `couldNotSave("the list inside the zip did not read back")`): nothing failed until `testNoReasonIsWrittenInSwift` was added (scans `SharedMediaStore.swift` for `couldNotSave("`); with it, 319 `SharedMediaStore.swift:665 writes its own reason`.

## Runs

- Red on the base (tests-first commit, wording absent): SharedMediaContractTests 9 tests, 3 failures, each `XCTUnwrap failed … No backups.sharedMedia.wording` at 313 (`testEveryPlaceholderIsFilled`, `testEveryStoreSentenceIsTheContractsWording`, `testNoStoreSentenceNamesTheMachinery`). `testNoStoreSentenceNamesTheMachinery` is red there only because the block is absent.
- Final, on `022907ac5`: SharedMediaContractTests 10, SharedMediaStoreTests 67, UndoWriterScanTests 20, SharedRulesContractTests 22, RestoreRecoveryTests 6: 125 tests, 0 failures. `UndoWriterScanTests` needs no entry: `SharedMediaWording.swift` writes nothing to disk.

## Left for the next piece

- The callers (5b, 6a, 6b, 6d) choose when a sentence is shown.

## Parked

1. `{NAME}` is filled by the store with the zip's file name, which ends in the `_shared-media` suffix (`nameAlreadyTaken`, `notASmallBackupName`, `notASmallBackup`, `listUnreadable`, `mediaNotPutBack`), so a sentence shown as built would show the suffix (THE MODEL, lines 1 and 4). Proposed: the callers fill `{NAME}` with the backup's name as the Backups list shows it; nothing built here.
2. `listUnreadable` is thrown at two places with the name of the file inside the backup (`.plantoir-backup.json`), not the backup's. Proposed plain wording stays "\"{NAME}\" could not be read, so nothing was changed.", with the caller putting in the backup's name as the list shows it.
3. `notASmallBackup` is never thrown anywhere; it keeps a key and a plain sentence. Remove the case?
4. `couldNotSave` is also what `writeWhole` throws when an Undo step's hold is written (store line 856), where "The backup could not be saved" is not the action. Proposed for that path: Undo's own failure sentence; reached only by a disk failure.

## For the director

Every sentence, one per line, with its key:

- `notASmallBackupName`: No backup was saved, because "{NAME}" is not a name a backup can have.
- `nameAlreadyTaken`: A backup called "{NAME}" is already there, so nothing was written over it.
- `mediaUnreadable`: "{PATH}" could not be read, so no backup was saved.
- `mediaNameCannotBeKept`: "{PATH}" has a backslash in its name, so no backup was saved. Rename it, then try again.
- `mediaChangedWhileBeingSaved`: "{PATH}" changed while the backup was being saved, so no backup was saved. Try again.
- `copyDidNotMatch`: The copy of "{PATH}" did not match the original, so no backup was saved. Try again.
- `tooManyEntries`: The course's Media folder holds more than {COUNT} files and folders, so no backup was saved.
- `couldNotSave`: The backup could not be saved: {REASON}
- `backupFolderUnreadable`: A folder the backup needs could not be opened, so no backup was saved. Try again.
- `backupDidNotReadBack`: The backup did not read back correctly, so no backup was saved. Try again.
- `restoreFolderUnreadable`: A folder the restore needs could not be opened, so nothing was changed.
- `couldNotMakeAFolder`: The restore could not make the folder "{PATH}", so nothing was changed.
- `notASmallBackup`: "{NAME}" could not be read as a backup, so nothing was changed.
- `listUnreadable`: "{NAME}" could not be read, so nothing was changed.
- `badUndoStepID`: "{ID}" does not name a step that can be undone.
- `mediaNotPutBack`: The pictures in "{NAME}" were not put back, so nothing was changed.

`{PATH}` arrives with `Media/` first (for example `Media/Unit 1/diagram.png`), so no sentence adds "in the course's Media folder". `contracts/` is touched: both gates, batch A.

## Self-check

1. Tests-first commit `7136de4d8` compiles and was seen red; failing lines quoted under Runs. Yes.
2. Sixteen cases, sixteen keys; `contractKey(for:)` has no `default`, and the test checks the sampled keys equal the contract's keys. Yes.
3. `grep -n "zipFailed(\"\|couldNotSave(\"" SharedMediaStore.swift`: empty. Yes.
4. HIG "Writing" read live; guidance named above. Yes.
5. House-style grep over the new lines: empty; MARK sections in `SharedMediaWording`. Yes.
6. Windows check above; no row held. Yes.
7. No caller, alert or trail line changed (`SharedMediaTrail.swift` untouched); no edge case built. Yes.

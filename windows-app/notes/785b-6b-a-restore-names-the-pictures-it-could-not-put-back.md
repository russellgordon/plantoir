# 785b-6b (#785): what a whole-course restore tells a teacher is Plantoir's own sentence, and names the pictures it could not put back

Branch `issue/785b-6b-a-restore-names-the-pictures-it-could-not-put-back`, base 915c6ee50 (6a). Tests first 702382138, implementation 280790411. `contracts/` touched: both gates, batch B. Merge of `origin/dev` before the last run: already up to date.

## For PROGRESS

- `WholeCourseRestore.sentenceForWhatWasKept` adds `RestoreWholeCourseWording.picturesNotPutBack(paths:)` after the kept-folder sentences when `restored.picturesNotPutBack` is not empty, so the alert titled `restoredTitle` names them (shown for that alone when nothing was kept). Each path is shown inside Media (`Media/` dropped), in double quotes, joined by the existing `MultiDestinationDeployRunner.joinedWithAnd` (now `nonisolated`, a pure function, so the nonisolated wording enum can call it).
- A new `RestoreSwap.Failure.unpackerFailed(unpackerSaid:)`, thrown by `unpack` when `ditto` fails (after `saysTheDiskIsFull`, which still reads the real words first). Chosen over a second value on `.unreadable` so Plantoir's own reasons ("it does not contain …") and the unpacker's words can never be confused at a call site, and the two exhaustive switches (`noteLeftAsItWas`, `problem(for:)`) are forced by the compiler to handle it. `problem(for:)` maps it to `archiveUnreadable(RestoreSwap.reasonWhenTheUnpackerFails)`; `noteLeftAsItWas` passes the words as `detail:` to the trail line `course restore left as it was`. 6c only calls `RestoreSwap.reasonWhenTheUnpackerFails` (a `static let` beside `listBusyReason`).
- Contract: `restoreWholeCourse.wording.picturesNotPutBack`; `wording.joins` says where and how it is joined; one `reasonCases` row with an `unpacker` error; one clause in `reasonWhy`; `sharedMedia.restoreRule` names the key. Doc 09 "Small backups": one sentence on the 6a bullet.

## For documentation 12

- `backups.restoreWholeCourse.wording.picturesNotPutBack` ("Some pictures from the backup could not be found, so they were not put back in the Media folder: {PICTURES}."): Windows' whole-course restore says it in its restored alert after the kept-folder sentences, `{PICTURES}` each path inside Media in double quotes joined "a", "b" and "c" (#912 owed item 5).
- `reasonCases` row "the unpacker's own words, which name the backup's file, are not shown" (error `{"unpacker": …}`, reason "it is damaged or incomplete"): Windows' unpacker words go to the trail, the teacher gets the fixed reason.
- Grep `git grep -n "reasonCases\|restoreWholeCourse" -- windows-app`: only `FolderRenameRefusalTests` reads `refusalCases`; no Windows test reads `reasonCases` or `restoreWholeCourse.wording`, so nothing there turns red.

## HIG

Read live on 2026-12-06 (developer.apple.com JSON of both pages).
- Alerts: "Include informative text only if it adds value ... keep it as short as possible, using complete sentences, sentence-style capitalization, and appropriate punctuation"; "describe what happened, the context in which it happened, and why"; "be direct, and use a neutral, approachable tone ... avoid ... masking the severity". The sentence says what happened (not put back), why (could not be found), and where (the Media folder), names each picture, one complete sentence, no blame.
- Writing: "Be clear. Choose words that are easily understood ... If you can use fewer words, do so"; "Write for everyone ... simple, plain language ... avoiding jargon"; "Avoid using we". The sentence uses the teacher's own folder name (Media) and no word of the mechanism; no "we". The brief's suggested "in the backup" became "from the backup" (the pictures are not in the zip, which is THE MODEL's own business; "from" is true either way) and "in the Media folder" was added so the paths read as places the teacher can look.
- Unpacker reason "it is damaged or incomplete": completes the existing "The archive could not be opened: …" without a program's words or a path (Writing: plain language, no jargon). No new alert, sheet, control, question or confirmation.

## Every error that reaches the alert

Catch at `WorkspaceModel` about 2970 (`backupProblem = error.localizedDescription`):
- `CourseArchiver.archiveCourse` (archiving the live course first): names the course and `_archived`, never a file under `courses/_backups/`. Not changed.
- `CourseRestorer.Problem.refused` (third refusal): contract sentence. Safe.
- `RestoreSwap.Failure` through `problem(for:)`: `.unreadable` (Plantoir's own "it does not contain <payload name>", the course code folder, not the zip; and `checkPayload`'s "its course settings could not be read"): safe. `.unpackerFailed`: FIXED here (was `ditto`'s words). `.noSpace`, `.leftAsItWas` (reason through `reasonWithoutStagingPaths`: POSIX words, or a Foundation message about a move inside the course and staging, which never touches `_backups`), `.stoppedPartWay`, `.anotherRestoreHoldsTheCourse`: contract sentences, safe.
- `SharedMediaStore.Problem` from `putMediaBack` / the guard: built only from `SharedMediaWording`; a backup is named through `shownInBackups` (code and date as Backups shows them); `couldNotMakeAFolder` names a folder inside Media; `restoreFolderUnreadable` fixed. Safe.
- Foundation errors thrown inside the restore (`fill`'s `createDirectory` of the payload in `courses/.internal/restoring`, `SharedMediaStore.list` reading the unpacked staging): name staging, not `_backups`, and are reached only by a failing disk. Not an ordinary restore: parked below.
- `Process.run()` of `ditto` (the unpacker itself missing): words name `/usr/bin/ditto`, not a backup. Not reached on a working Mac.

## Must-fail lines

Full lines in `785b-6b-mustfail.log`; each built, run (`WholeCourseRestoreDoorTests`, `RestoreWholeCourseContractTests`), restored by `git checkout` (0 tracked files changed after each). 4 of 4 RED.
- M1 (sentence left out of `sentenceForWhatWasKept`): `WholeCourseRestoreDoorTests.swift:232` "the restored alert is shown".
- M2 ("in the store" put in the Swift sentence AND the contract template): `RestoreWholeCourseContractTests.swift:560` "THE MODEL line 4: no store"; `WholeCourseRestoreDoorTests.swift:240` "no store in: …".
- M3 (`unpack` throws `.unreadable(ditto's words)` again): `WholeCourseRestoreDoorTests.swift:285`, `:288` (twice: "no ditto", "no PKZip" in "The archive could not be opened: ditto: Couldn't read PKZip signature"), `:295` (trail lacks the words).
- M4 (each path written to the trail from `noteWhatWasKept`): `WholeCourseRestoreDoorTests.swift:245` "no picture's name on the trail".

## Runs

- Red, tests-first commit 702382138 with empty stubs so it compiles (`.dd/run-red.log`): 19 tests, 3 failures: `RestoreWholeCourseContractTests.swift:550` (XCTUnwrap `picturesNotPutBack`), `WholeCourseRestoreDoorTests.swift:284` (XCTUnwrap the contract's unpacker reason), `:232` ("the restored alert is shown"). Guard `testAllPicturesPutBackSaysNothingAboutPictures` green on the base.
- Final, 280790411 (`.dd/run-impl.log`): WholeCourseRestoreDoorTests, RestoreWholeCourseContractTests, CourseRestorerStagedTests, RestoreRecoveryTests, SharedMediaContractTests, SharedMediaStoreTests, StartOfYearRestoreOfferTests, BackupProblemTitleTests: 124 tests, 0 failures. Classes that pin `RestoreWholeCourseWording` or `courseRestoreLeftAsItWas` (grep): RestoreRecoveryTests, CourseRestorerStagedTests, WholeCourseRestoreDoorTests, RestoreWholeCourseContractTests, all in the run.
- Test 3 drove `WorkspaceModel.restoreBackup` directly: the listing and the space check let the non-zip through to the unpack (its trail line holds `ditto`'s words).

## Left for the next piece

- 6c: `CourseRestorer.unpack` (section restores) calls `RestoreSwap.reasonWhenTheUnpackerFails` the same way.

## Parked

- A Foundation error naming a staging path from inside the restore (`fill`'s `createDirectory`, a list read in staging) reaches the alert raw: reached only by a failing or full disk mid-restore, not an ordinary course. Build nothing unless Russell asks.

## For the director

New sentences a teacher can see, word for word:
1. "Some pictures from the backup could not be found, so they were not put back in the Media folder: "unit 2/graph.png"." (several: `"diagram.png", "unit 2/graph.png" and "c.png"`), under the existing title "<CODE> is restored".
2. "The archive could not be opened: it is damaged or incomplete" (the existing Swift template, now with the contract reason in place of `ditto`'s words), under "Could not restore <CODE>".

Self-check: 1 yes (tests-first compiles with empty stubs; 3 red, guard named, lines above); 2 yes (one sentence in `contracts/` and `RestoreWholeCourseWording`, pinned, the contract test asserts none of THE MODEL line 4's words); 3 yes (read live, named above); 4 yes (listed above; no program's words reach it in an ordinary restore); 5 yes (the trail keeps the count; the test asserts neither picture name; only `ditto`'s words added, to the existing left-as-it-was line, which already names the backup's file); 6 yes (house-style grep over added lines empty; no new type authored); 7 yes (no Windows file changed apart from these notes; no edge case built).

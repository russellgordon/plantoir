# 785b-6c (#785): a section restore reads a section from a small backup as from its whole twin, and names no backup's file

Branch `issue/785b-6c-a-section-restore-reads-a-small-backup-as-whole`, base 48da5171f (6b). Tests first ed0d577f7, implementation 619f2bb06. `contracts/` NOT touched. Merge of `origin/dev` before the last run: already up to date.

## For PROGRESS

- Proof: Restore Section N from Backups (`CourseRestorer.restoreSectionFromTheMenu`), the assistant window's Restore Section N… (`AssistSectionRestore.restoreSayingWhatWasKept` → `restoreSectionSayingWhatWasKept`) and the offer (`OneSectionRestore.readFacts`) already read a small backup exactly as its whole twin: three guards, green on the base and after. The small zip's marker sits at the zip's root (hidden name, one path part), so `unpack` finds the payload by name and `readFacts` never counts it. No section door calls `SharedMediaStore`; the course's own Media is left as it is.
- Code: `CourseRestorer.unpack` (shared by both section doors and the Archived restore's `extract`) throws `archiveUnreadable(RestoreSwap.reasonWhenTheUnpackerFails)` when `ditto` fails, never `ditto`'s words. "it does not contain …" stays.
- Trail: no section door, and not the Archived restore, writes any trail line when it does not go ahead, and the brief forbids a new event; `courseRestoreLeftAsItWas`'s line says "a whole-course restore", so using it would mislead. The unpacker's words are therefore dropped, not kept. Parked below.
- Doc 09 "Small backups": one bullet after 6b's.

## For documentation 12

- Windows' section restores (`CourseRestorer`, the assistant window's and the menu's) read a small backup as its whole twin, with no Media step: the marker at the zip's root is neither a section nor the settings. The unpacker's words never reach the teacher: the fixed reason from 6b's `reasonCases` row ("it is damaged or incomplete") is shown instead. No new contract key.

## Every error that reaches a teacher

Menu restore (`WorkspaceModel` catch, `backupProblem = error.localizedDescription`):
- `CourseArchiver.archiveCourse` (archive first): names the course and `_archived`, not `_backups`. Safe.
- `Problem.courseMissing`, `sectionNotInCourse`, `sectionMissingFromBackup`, `namingChangedSinceTheBackup`, `foldersChangedSinceTheBackup`, `sectionRestoreStoppedPartWay` (path inside the working folder, a kept folder, not a backup file), `ReferenceCourseIsFrozen`: Plantoir's own sentences. Safe.
- `archiveUnreadable`: `unpack`'s `ditto` words: FIXED. "it does not contain <code>" and "its course settings could not be read": Plantoir's own. Safe.
- `sectionLeftAsItWas(listBusyReason)`: fixed. `sectionLeftAsItWas(error.localizedDescription)` (CourseRestorer about 997): a Foundation move error between the section and staging under `courses/.internal/restoring`; never a `_backups` path. Safe.
- `CourseConfiguration(contentsOf:)` of the LIVE settings, `createDirectory` of staging: Foundation words naming the live course or staging, reached only on a failing disk. Not `_backups`.
- `Process.run()` of `ditto` missing: names `/usr/bin/ditto`. Not reached on a working Mac.
Assistant window (`AssistSession.restoreProblemText`): the same `CourseRestorer` errors plus `AssistSectionRestore.Problem` (`unreadableBackup` names through `BackupItem.nameAsShown` since 5a-2, `nothingToRestore`, `noWorkingFolder`, `folderRenameUnderWay`): safe.
Archived restore (`WorkspaceModel` about 2399): a section's `extract` → `unpack` FIXED; `putSectionBack` and the whole course's `WholeCourseRestore.restore` (6b's `problem(for:)`, whose `.unreadable(reason)` at `WholeCourseRestore.swift:607` carries only Plantoir's own reasons). Safe.

## Must-fail lines

Full lines in `785b-6c-mustfail.log`; each built, run, restored by `git checkout` (0 tracked files changed after each).
- M1 (`unpack` throws `ditto`'s words): RED, `CourseRestorerTests.swift:132` and `:140` ("no ditto in: The archive could not be opened: ditto: Couldn't read PKZip signature").
- M2 (menu restore copies the payload's `Media` over the course's): RED, `OneSectionRestoreTests.swift:596` (Media/diagram.png differs between the twins), `:597`, `:598` (not the live picture).
- M3 as written (a one-part entry counted as `section1`): GREEN, and it cannot go red: both backups already hold section1, so the set is unchanged. Variant M3b (the marker counted as section 3): RED, `OneSectionRestoreTests.swift:615` (`[1, 2, 3]` against `[2, 1]`) and `:616`.
3 of 3 red (M3 through its variant).

## Runs

Classes: OneSectionRestoreTests, OneSectionRestoreContractTests, OneSectionRestoreOrderTests, AssistSectionRestoreTests, CourseRestorerTests, SectionRestoredTrailTests, RestoreWholeCourseContractTests, SharedMediaContractTests. The grep for `archiveUnreadable|restoreProblemText|The archive could not be opened` in the tests names OneSectionRestoreTests and RestoreWholeCourseContractTests, both in the run.
- Red, tests-first ed0d577f7 (`.dd/run-red.log`): 105 tests, 4 failures, all in `testAnUnreadableBackupIsNotNamedByTheUnpackersWords` (`CourseRestorerTests.swift:132` ×2, `:140` ×2, "got: The archive could not be opened: ditto: Couldn't read PKZip signature"). Guards (green on the base): `testTheMenuRestoresASectionFromASmallBackupAsFromItsWholeTwin`, `testTheOfferReadsTheSameSectionsFromASmallBackup`, `testTheAssistantWindowRestoresASectionFromASmallBackup`.
- Final, 619f2bb06 (`.dd/run-impl.log`): 105 tests, 0 failures.

## Left for the next piece

- None from this door.

## Parked

- No section restore (nor the Archived restore) writes a trail line when it does not go ahead, so `ditto`'s words are now dropped rather than kept; should a section "did not go ahead" line exist? (Reached by a damaged backup zip.)
- A full disk while a section restore unpacks now says "it is damaged or incomplete" (before, `ditto`'s words); the whole-course restore checks `saysTheDiskIsFull` first. Reached only on a nearly full disk.

## For the director

Changed sentence a teacher can see, word for word (no new sentence; the existing template with 6b's reason in place of `ditto`'s words):
1. Restore Section N from Backups and Archived's restore, under "Could not restore <CODE>" / the Archived alert: "The archive could not be opened: it is damaged or incomplete"
2. Assistant window: "Nothing was put back: The archive could not be opened: it is damaged or incomplete"

HIG: "Writing" read live 2026-12-06 ("Choose simple, plain language … avoiding jargon"; "Check each word to be sure it needs to be there"): the reason is plain and names no program or path.

Self-check: 1 yes (tests-first compiles, 4 red lines quoted, 3 guards named); 2 yes (no `SharedMediaStore` in product diff, test fixture only); 3 yes (`unpack` and `RestoreSwap.unpack` share `reasonWhenTheUnpackerFails`; `grep archiveUnreadable(reason` hits only `WholeCourseRestore.swift:607`, Plantoir's own reasons); 4 yes (listed above); 5 yes (house-style grep over added lines empty; new fixture has MARK sections); 6 yes (nothing new on screen, no Windows code, no edge case built).

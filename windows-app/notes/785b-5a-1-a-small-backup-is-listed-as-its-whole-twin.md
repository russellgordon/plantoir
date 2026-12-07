# 785b-5a-1 (#785): a small backup is listed exactly as its whole twin

Branch `issue/785b-5a-1-a-small-backup-is-listed-as-its-whole-twin`, stacked on piece 4 (8a9bd00e5). Touches `contracts/`: both gates, batch B.

## For PROGRESS

- `BackupItem.from` takes `SharedMediaStore.smallBackupEnding` off a small name (by `SharedMediaStore.isSmallBackupName`) and reads the rest as today, so a small backup lists, sorts and prunes as its whole twin.
- `BackupItem.isSmall`: computed, `nonisolated`, from the file name by the store's rule; read by no app code in this piece (5b and 6a will).
- `SharedMediaWording.shownInBackups` calls `BackupItem.from` on the name as given; its own ending strip is gone. Piece 4's fallback (`codeNotRead`, `whenNotRead`) kept.
- Contract: every `backups.sharedMedia.nameCases` entry has `listedAs` (whole twin's name, or null for the placeholder and the `.writing-` name); `nameEndingWhy` gains one sentence. `zipNames` unchanged.
- Doc 09, "Small backups": one sentence added in the "Where and what" bullet; the earlier "the small backup's ending taken off" (about `shownInBackups`) corrected to say `BackupItem` reads it as its whole twin. Grep for "unlisted" in the section: none.
- No word on screen changed, so the HIG "Writing" page was not needed; nothing new is drawn.

## For documentation 12

#912's owed item 1 closes on this rule: `BackupItem.From` lists a small name as its whole twin (the name without `_shared-media`, read as today), `IsSmall` from the name, once Windows writes, restores and sweeps the store. Until #912 lands the row is held by #912's existing reason in `NamedGapLedger.cs`. Windows grep: no Windows test reads `backups.sharedMedia.nameCases` or its `listedAs` (the `listedAs` in `UndoCheckContractTests.cs` and the `nameCases` in `DoorCourseHoldTests.cs` are other contracts' keys); `zipNames` has no diff; no Windows file changed.

## Must-fail lines

Full lines in `windows-app/notes/785b-5a-1-mustfail.log`. 5 of 5 red, each restored byte for byte.
- M1 (`from` keeps the ending): `testTodaysParserListsASmallBackupAsItsWholeTwin` ... `ICS3U_backup_2026-11-13_183800_assistant-section1_shared-media.zip: listed exactly when the contract says`; also the listing and pruning tests.
- M2 (`isSmall` always false): `... _shared-media.zip: small, read by code only` (three small cases).
- M3 (subtitle adds " · small"): `("Backed up November 13, 2026 at 6:38 PM · made by you · small") is not equal to (... made by you")`.
- M4 (small maker read as `.teacher`): `testSmallAndWholeAssistantCopiesArePrunedTogether` ... `_shared-media.zip: the five newest are kept, small or whole` (nothing pruned); also the maker assertion.
- M5 (strip back in `shownInBackups`, gone from `from`): `testASmallBackupIsShownInSentencesAsItsWholeTwin` stays green (it guards `shownInBackups` only); the today-lists test, the listing test and the pruning test go red.

## Runs

- Tests first (256b99763) on the base: compiled; 168 tests, 6 failures, all the new ones: `BackupTests.swift:544` (one listed, not two), `CourseArchiverTests.swift:68` x2 (the two oldest small copies kept), `SharedMediaContractTests.swift:57` x3 (each small case "listed exactly when the contract says"). `testASmallBackupIsShownInSentencesAsItsWholeTwin` green on the base, as a guard for step 4. The tests-first commit compiles without `isSmall`: it was compared only in the implementation commit (one line added there).
- Implementation (41ecb6a83): SharedMediaContractTests, BackupTests, BackupRowSortTests, CourseArchiverTests, SharedMediaStoreTests, SharedRulesContractTests, RestoreRecoveryTests, CourseManagementContractTests: 168 tests, 0 failures, exit 0.
- `origin/dev` merged before the last step: already contained in the base (`git merge origin/dev`: "Already up to date"), so no merge commit.

## Left for the next piece

- Sentences naming a backup's file (5a-2); writing small backups (5b); restores of small backups through `ReferenceReplacer`, `AssistSectionRestore`, `StartOfYearPreparation` (6a to 6d), which now receive small names from `BackupItem.from`.

## Parked

- A small name with an upper-case `.ZIP` is not small by the store's rule and has four pieces, so it is unlisted. A teacher reaches it only by renaming a backup in Finder. Build nothing?

## For the director

Self-check:
1. Tests-first commit compiles and was seen red (lines above); `isSmall` compared only in the implementation commit.
2. `grep -rn "shared-media\|smallBackupEnding" mac-app/QuartzTeachers`: the ending is spelled only in `SharedMediaStore.swift` (three doc-comment examples in `SharedMediaTrail.swift`, untouched); `BackupItem` and `SharedMediaWording` call the store.
3. `title`, `subtitle`, `keptDescription`, `symbolName`, `findBackupItems`, `pruneBackups`: no diff.
4. `FrozenBackupNames`: no diff.
5. House-style grep over added lines: empty; `isSmall` sits under `BackupItem`'s existing "Computed properties" MARK.
6. `zipNames` unchanged; Windows grep above; no Windows file changed.
7. Nothing a teacher sees differs between a small backup and its whole twin; no edge case built.

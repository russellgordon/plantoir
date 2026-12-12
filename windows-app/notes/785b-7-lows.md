# 785b-7 lows (fixer F1, 2026-12-08)

Brief: `vm-tools/briefs/2026-12-08-785b-7-9-FINISH.md`, section F1. Review: `2026-12-07-785b-7-9-review-1.md`, LOWs 1, 2, 4, 5. Branch `issue/785b-9-help-and-documentation-say-what-a-teacher-needs`, from 866b688f5. Tests first at 9ec06bc6a (red), fix at a634a2fd5 (green).

Built to the recommended answer of Q2 (the trail loses sizes and the words of how pictures are kept), which is **awaiting Russell**.

## Every trail line before and after

| Event | Before | After |
|---|---|---|
| assistant backed up a course | `assistant backed up the course as {backup} ({MB} MB, {seconds} s)` | `assistant backed up the course as {backup} ({seconds} s)` |
| section menu backed up a course | `the {menu} menu backed up the course as {file} ({MB} MB, {s} s)` | `the {menu} menu backed up the course as {file} ({s} s)` |
| backup kept its Media files once | `{course} · saved {backup}, keeping its Media files once: {n} already kept, {m} added ({size})` | `{course} · saved {backup}: {n} pictures already saved, {m} added` |
| shared backup Media swept (removed) | `removed {n} files no backup needs from the backups' shared Media ({size}), and {k} lists that kept nothing any more[; removed {j} left by a backup that stopped part way]` | `removed {n} pictures no backup needs[; removed {j} left by a backup that stopped part way]` |
| shared backup Media swept (kept all) | `kept every file in the backups' shared Media: {why}` | `removed no pictures: {why}` |
| why: a backup could not be read | `the list in {backup} could not be read` | `{backup} could not be read` |
| why: busy (writes no line) | `a backup or a restore was using it` | `a backup was being saved or put back` |
| backup Media not found | `… {n} of {total} Media files could not be found in the backups' shared Media or in the course` | `… {n} of {total} Media files could not be found` |
| reference course replaced | `… the old one held {sections}, {files} files, {pages} and {size}, and is in the backup {backup}` | `… the old one held {sections}, {files} files and {pages}, and is in the backup {backup}` |

The backup's file name stays as it is on disk (`…_shared-media.zip` included). `bytesAdded` and `bytesFreed` stay in `SharedMediaStore`'s results for #1063; only the trail stopped printing them. `AssistToolRunner.sizeOnDisk` went (its only reader was the trail line). `ReferenceReplacer.trailLine` lost its `bytes:` parameter; the backup check still counts bytes for its own comparison.

Contract (`shared-rules.json`, `activityTrail.mustRecord`): `line` and `carries` of all six events above say what the Mac writes; the kept-media `why` no longer claims "by how much". LOW 2: `course-management.json` `backups.note` now says sizes are not shown and the space is #1063's cap; `referenceCourses.importing.wording.machineryCheck` says a size is said on Windows only.

LOW 5: `testTheDeleteQuestionNamesNoSize` makes two 5 MB zips, so "5 MB" or "10 MB" would appear if a size were shown. LOW 4: M6's note in `785b-7-mustfail.md` says it proves the token scan only and that `ReferenceImportTests` guards the row.

## For the Windows twin

No ledger hold added: no Windows test compares a changed `line` with the contract. `SubjectMenuLayoutContractTests.TheMenusCopyLineNamesTheRealMenu` checks only `startsWith` ("… .zip ("), which Windows' MB line still meets; `SectionMenuServerTests` (126, 146) reads Windows' own trail by prefix; the three shared-Media events are held by `Reason912`, and "reference course replaced" by `Reason826`. Windows owes the same lines: drop the MB from `AssistWorkspace.MenuBackedUpLine` and the assistant's backup line (`AssistWorkspace.cs` about 3496 to 3540), and write the shared-Media and replace lines in the new words when it builds them (`2026-12-07-windows-no-backup-shows-a-size.md`).

## For PROGRESS

785b-7 lows (F1): the activity trail names no backup size, no reference course size and no word of how pictures are kept; counts, file names and seconds stay. Awaiting Russell's Q2.

## Must-fail lines

Log: `785b-7-lows-mustfail.log`. Each change made in place, `NoBackupShowsASizeTests` run, file restored and checked byte for byte.

- T1: `(\(seconds) MB, \(took) s)` back in `assistantBackedUpLine`: red, `testNoTrailLineNamesASizeOrHowPicturesAreKept` ("MB" in the assistant line). Restored.
- T2: "from the backups' shared Media" back in `sharedMediaSweptLine`: red, same test ("shared"). Restored.
- T3: "and \(ReferenceImportWording.size(…))" back in `ReferenceReplacer.trailLine`: red, same test ("KB"/"MB"). Restored.

## Runs

Mac, `xlock.sh`, `-derivedDataPath .dd`, at a634a2fd5: AssistBackupOffTheMainActorTests 12, CourseManagementContractTests 18, NoBackupShowsASizeTests 7, ReferenceImportTests 33, ReferenceReplacerTests 22, SharedMediaStoreTests 32, SharedMediaSweepDoorTests 9 (added: two of its asserts counted the old swept line), SharedRulesContractTests 67, SubjectMenuLayoutTests 10. 210 tests, 0 failures. Red first at 9ec06bc6a: the new test failed on every line (log in the commit's run). Windows not built or run (no Windows code changed).

## Parked

- An older trail file still holds lines with sizes and the old words; is that left as it is? (Not touched.)

## Self-check

1. Tests-first commit 9ec06bc6a red (new test failed), fix a634a2fd5 green: yes.
2. `grep -n "MB\|shared Media\|Media files once\|lists"` over the changed functions: nothing a line prints (only doc comments).
3. Every changed `shared-rules.json` line matches the Mac's output: yes (table above).
4. Every Windows test that reads a changed line is green by reading or held by name: yes, by reading; no new hold.
5. T1 to T3 red: yes.
6. No edge case built: yes.

## Review 2 fixes (fixer, 2026-12-08)

Findings: `vm-tools/briefs/2026-12-08-785b-7-9-review-2.md`. Tests first 2ed9b0b3e (did not compile: it names `ActivityTrail.sweptLineIsWritten`, which the fix adds; the new and widened asserts were not run red separately), fix 4e94194f5.

- MEDIUM 1: `sharedMediaKeptWords` names no folder or file inside what Plantoir keeps. `.aListCouldNotBeRead` and `.theStoreCouldNotBeRead` (whatever their name: `lists/…json`, `lists`, `files/<ab>`, `_backups/<code>`, `pending`, or the system's words, which can name `.shared-media`) both write "removed no pictures: something Plantoir keeps for backups could not be read". `.aBackupCouldNotBeRead` keeps the backup's FILE name. `testNoTrailLineNamesASizeOrHowPicturesAreKept` now feeds the real shapes and also forbids "small backup", "files/", "_backups", "pending", ".json"; a new test pins the exact sentence. Contract `carries` of `shared backup Media swept` says the same. **Awaiting Russell:** naming no part means a problem report no longer says which part could not be read (the parked question below); built to "say only that something could not be read".
  - Side effect: the kept line is written once per working folder per LINE per run (`kept()` keys on the line text), so two different unreadable parts now write one line, not two. Bounded and true; no test counted them apart.
- MEDIUM 2: `WholeCourseRestore.DidNotGoAhead.mediaNotPutBack` is now "the backup's pictures could not be put back" (it is used when the list names pictures and none can be found); `course restore left as it was` `carries` in `shared-rules.json` says the same; the new test scans that line.
- LOW 1: the sweep writes its line only when pictures or leftovers went (`ActivityTrail.sweptLineIsWritten(filesDeleted:leftoversRemoved:)`, tested); the event's `why` says so.
- LOW 2: `backup Media not found` `carries`: "could be found neither among the pictures Plantoir keeps for backups nor in the course's current Media".
- LOW 3: no action (noted in the review).

Windows: no file changed. No Windows test or ledger row reads a changed value (Windows does not write `mediaNotPutBack`'s phrase; the three shared-Media events stay held by `Reason912`; no Windows test reads a `carries` or a `why`).

Parked: a sweep that could not read a part of what Plantoir keeps: should the trail name which part (useful in a problem report) or only say that something could not be read? (Built to the second, as directed.)

Runs (review 2 fixes, Mac, `xlock.sh`, own derived data): the eleven classes once: 253 tests, 1 failure, in the new scan itself ("store" inside "restore" in the refused restore's line); the scan now drops "restore" before checking. `NoBackupShowsASizeTests` then alone: 9 tests, 0 failures. Per class in that run: 18, 9 (the one red), 33, 22, 11, 32, 9, 67, 10, 30 (xcodebuild order). The tests-first commit also misplaced one assert (fixed in the same commit as the "restore" change).

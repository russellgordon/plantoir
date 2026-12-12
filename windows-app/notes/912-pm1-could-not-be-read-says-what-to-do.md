# #912 pm-1: "could not be read" says what to do next, Mac and Windows

Branch `issue/912-pm1-could-not-be-read-says-what-to-do`, base `origin/dev` 4c9d8a990.
Tests first: 6dd837941. Code: 174b49567.

## For PROGRESS

The safety-copy refusal `mediaUnreadable` now reads, on both platforms, the reason as before, a blank
line, then Russell's next step (RULINGS, "The "could not be read" safety-copy message, final"):

```text wrap
"{PATH}" could not be read, so no backup was saved.

Wait for the working folder to finish syncing, then try again. If it happens again, open "{PATH}" to check that the file is not damaged.
```

Both `{PATH}` are the same placeholder, filled by the one `withPath`/`WithPath` call (`replacingOccurrences`,
`Replace`, every occurrence), so the two paths in one message can never differ. The reason keeps its straight
quotes, as today; no surface shows it with curly quotes, so the new paragraph uses straight ones too.
`tooManyEntries` is untouched.

## For documentation 12

Changed: `contracts/course-management.json` → `backups.sharedMedia.wording.mediaUnreadable` (the text above,
`\n\n` between the two paragraphs) and the Windows constant `SharedMediaWording.MediaUnreadable`
(`windows-app/Plantoir.Core/SharedMedia/SharedMediaWording.cs`), changed in this branch to match byte for
byte. `SharedMediaProblem.Message` fills it through `WithPath` unchanged. The trail stays one line by
construction (`ActivityTrail.cs`, `SafeTrailLine(..., keepingLineBreaks: false)`). Windows test that pins it:
`SharedMediaWordingContractTests.CouldNotBeReadGivesTheReasonThenTheNextStep` (new; red against the old
constant). No ledger row is needed: Windows implements it in this branch.

## Interface

Text only. HIG Alerts, read live 2026-12-12 (alerts.json): "If you need to add an informative message, keep it
as short as possible, using complete sentences, sentence-style capitalization, and appropriate punctuation."
And: "be complete and specific, without being verbose. As much as possible, describe what happened, the
context in which it happened, and why." The added paragraph is two complete sentences in Russell's words.
No layout, control or title changed.

## Surfaces that show the sentence (each now shows both paragraphs)

Mac:
- Assistant and Section/Classes menu writes that save a safety copy first (`AssistToolRunner.savingACopy`):
  the thrown error reaches the refusal of the calling tool, for example `back_up_course`'s
  "{CODE} could not be backed up: {sentence}" and the unit write's "Nothing was changed: {sentence}".
  The prefix and the first paragraph share a line, the next step follows after the blank line.
- Links checklist publish (`LinksChecklistPublisher`, "Nothing was changed: {sentence}" and
  `publishStoppedPartWay(... problem:)`).
- Back Up Now's alert (`CourseArchiver.alertForAFailedBackUpNow` / `sentenceForAFailedBackUp`): a store case
  keeps its own sentence under "Could not back up {CODE}"; today Back Up Now never uses the store, so no
  teacher reaches it there (the comment in `isAPlainBackUpFailure` says so).
- `ReferenceZipSource` maps every store case except `mediaNotPutBack`/`listUnreadable` to its own
  zip-could-not-be-opened sentence: `mediaUnreadable` is not shown there.
- Activity trail: `assistantCouldNotBackUpLine` / `sectionMenuCouldNotBackUpLine` carry the sentence, and
  `ActivityTrail.note` writes it as ONE line (`safeTrailLine(..., keepingLineBreaks: false)`).

Windows: `SharedMediaProblem.Message` wherever a `SharedMediaProblem` is shown; the same trail rule.

## Runs

- Red (tests-first commit 6dd837941, `SharedMediaContractTests`): 22 tests, 6 failures, all in
  `testCouldNotBeReadGivesTheReasonThenTheNextStep`:
  - `SharedMediaContractTests.swift:363: XCTAssertEqual failed: ("Optional("\"{PATH}\" could not be read, so no backup was saved.")") is not equal to (... "\n\nWait for the working folder ...")`
  - `:364` the Swift constant, the same; `:368 ("1") is not equal to ("2") - the path, quoted, twice`;
    `:369 ("0") is not equal to ("2") - one blank line, no other break`; `:370 ("0") is not equal to ("1")`; `:371 XCTAssertTrue failed`.
  - The guard `testARefusedSafetyCopyForAnUnreadablePictureWritesOneTrailLine` passed (guard: green before
    and after, it holds by construction; it puts the line through `ProblemReportStore.safeTrailLine`, since
    `ActivityTrail.line` alone does not flatten, `note` does).
- Green: see "For the director".
- Windows: not run by me; both VMs were locked by the int6fix pre-check and proof at 13:5x. The clerk proves it.

## Must-fail lines

`windows-app/notes/912-pm1-could-not-be-read-mustfail.json`, 3 rows; every `find` occurs exactly once at the
head (checked by script).

## Set aside

none

## Parked

none

## For the director

Mac green at 174b49567: 143 of 143 tests, 10 classes (SharedMediaContractTests, BackUpNowCouldNotBeSavedTests, SharedMediaStoreTests, CourseArchiverTests, and the six that read course-management.json's backups keys: CourseManagementContractTests, NoBackupShowsASizeTests, OneSectionRestoreContractTests, RestoreRecoveryTests, RestoreWholeCourseContractTests, CourseRestorerTests). The `zip I/O error` lines in the log are the store tests' own refused-write fixtures.

`day12/integration-6` also touches `SharedMediaWording.cs` and `course-management.json`: not merged at 13:55; `origin/dev` still 4c9d8a990 (merge: already up to date, no merge commit). `git merge-tree` of this head with `origin/day12/integration-6` is clean.

## Self-check

1. One invariant; only the contract key, the two constants, two test files, and these notes changed.
2. Tests-first commit compiles and was seen red (lines above).
3. Own classes only, once green; no gate, no whole suite, no UI class.
4. Must-fail rows in the JSON, every `find` unique; none run by me.
5. House style: no GCD, map, filter, reduce or `$0` in the added Swift; the new tests sit in the existing class's sections.
6. No interim state; the final sentence, built once; no link code; the only teacher-visible change is the sentence.
7. The contract row is the one both suites already read; Windows implements it here, no held row.
8. Set aside: none.

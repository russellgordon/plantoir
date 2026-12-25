# An assistant stops without a backup (ruling 224.2; packet 224-E)

**An assistant's How I Teach page, and on a Mac its class dates, are not saved when the backup made first could not be, and it says so.** Written 2026-12-24 on the tree's b024d5292. Mac built and tested; Windows written, not built.

What an assistant says, as drawn on page ten, question 2, choice a:

- How I Teach, both platforms: "ICS3U could not be backed up, so the page was not changed."
- Class dates, on a Mac: "ICS3U could not be backed up, so no dates were changed."
- Under each: "Make sure your working folder is available and has free space, then try again."

Sentences only, with no buttons. No new words: all are the contract's.

## Premise check

The packet's assumptions hold on b024d5292.

- Mac: `writeHowITeach` and `rememberTimetable` (`AssistToolRunner.swift`) used the backup's answer only for the note that one was made. 223-A's `refusedWithoutABackup` was there to use.
- Windows: `WriteHowITeach` (`AssistWorkspace.HowITeach.cs`) had an empty `catch`. `RememberTimetable` makes no backup and stays as it is.
- The activity record's "with no backup, because one could not be made" was read by nothing else on either platform. It is gone.

## What changed

- Contract, one commit: `course-management.json` → `backups.stoppedByTheBackup` has two more `places`, `writeHowITeach` (both platforms) and `classDatesFromAnAssistant` (the Mac's alone), and its note takes both in. `shared-rules.json` → `howITeachPage.tools.backedUpFirst` says that nothing is saved without the backup.
- Both platforms: the stop comes straight after the backup fails, before the page is planned as a step or a file is touched. No Undo entry and no "How I Teach page written" line.
- A backup this conversation has already still counts. A page already written, and dates already remembered, are still answered first, with no backup asked for.
- Windows: `RefusalForACopyThatStopped`, so a refusal with words of its own keeps them, and a file another program holds is named as it is for every other change.
- The course's name is the one the sidebar shows (`displayCode` on a Mac; its code on Windows).

Not touched: Class Dates in the window, and Windows' `RememberTimetable`. A full disk met while the page itself is being saved is 222-K's.

## Apple's guidelines, read live 2026-12-24

- Feedback, Best practices: "Show people when a command can’t be carried out and help them understand why."
- Alerts, Best practices: "Avoid using an alert merely to provide information." An assistant answers in the conversation; no alert or sheet opens, so nothing on screen changes its look.

## Set aside

- An assistant saves a How I Teach page with the words it has already, and the backup fails: it is told that the page was not changed, as for any other save. Neither platform compares the words before the backup.

## Tests

- Mac: `HowITeachTests` (three new), `SectionTimetableTests.testAnAssistantsClassDatesAreNotSavedWithoutABackup`, `NoChangeWithoutItsBackupTests` (two more ways of asking, 19 in all; its check of `places`), `BackupStoppedTests`.
- Windows: `HowITeachTests` (four new), `BackupStoppedTests.EachPlaceSaysTheRuledMessage` (`writeHowITeach`, from the window's assistant and an outside one; the Mac's two rows left out by name).

On this Mac: red before the code (56 tests in four classes; `testThePageIsNotSavedWhenTheBackupCannotBeMade`, `testAnAssistantsClassDatesAreNotSavedWithoutABackup` and `testEachChangeStopsWhenItsBackupCannotBeMade` failed, the last only at the two new places), then green: 313 tests in eleven classes, 0 failures.

Must-fail rows, not run: `vm-tools/guest/224-e-mustfail.json` (Mac, 5) and `224-e-win-mustfail.json` (Windows, 5), the second in `224-e-win-proof.json`.

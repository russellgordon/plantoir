# 222-J: a club and a class folder by their own names (#1031; rulings 222.13 and 222.14)

Started 2026-12-24, 20:08. Branch `issue/1031-club-rename-and-class-folder`, from `int/74-fifteenth-window` 470044627.

**A message about a course, a club or its class folder calls it by its own name.**

## Premise check

- Both held on both computers: one title in code, "Could not rename course", and a class sentence that named All Classes whatever the folder was called. 224-F, B2c and 222-H had changed neither.
- The packet names `CourseConfiguration.isClub` on the Mac as what tells a club by its code. It does not ask the course-name list, so it calls every British Columbia course a club (MTEL-12), and any code under four characters. The contract's `courseCode.clubDetection` is `ClubCodeRule.isClub` on the Mac and on Windows; both titles use that.
- Windows asks its refusals before the dialog under another title, "Course is busy." No ruling changes it; see below.

Apple, Alerts, Content, read live 2026-12-24: "Write a title that clearly and succinctly describes the situation." The look of the alerts is as it was; only words changed.

## What changed

- **Contract.** `problemMessages.messages`, `couldNotRename`: `saysForAClub`. `specialNames.classFolderBlocked`: `reason` takes `{folder}`, and its `folder` note says both sentences do.
- **Mac.** `renameProblem` is a `CourseRenamer.CouldNotRename`, made from the course being renamed in all three places, so a selection that has moved on changes nothing. `SpecialNames.classFolderBlocked` names the row's folder for both words.
- **Windows (written, not built).** `CourseRenamer.CouldNotRenameTitleFor(code, catalog)`; `SpecialNames.ClassFolderBlockedFor` fills `{folder}` for both words. The rename's failure now waits its turn (`DialogGate.ShowInTurnAsync`, through `ShowError`): the window is live while a course renames, and a dialog opened meanwhile would have dropped the message.

## Run

2026-12-24, through `xlock.sh`. Red first over five classes, with a club titled "course" and "All Classes" typed into the class sentence: 123 tests, 12 failures, all of the new or changed checks. Then thirteen classes green: 218 tests, 0 failures, none skipped. No picture was taken.

## Must fail

Mac, `vm-tools/guest/222-j-mac-mustfail.json`:

| Row | Broken | Test |
|---|---|---|
| 1 | A club is told "course" | `CourseRenamerTests/testAClubThatCouldNotBeRenamedIsCalledAClub` |
| 2 | A course (MTEL-12) is told "club" | the same |
| 3 | The title is chosen by the word for a meeting | `CourseRenamerTests/testTheTitleIsForTheOneBeingRenamedNotTheOneSelected` |
| 4 | The alert says "course" whatever was renamed | `AlertLookTests/testTheTwoSharedTitlesAreTheTables` |
| 5 | "All Classes" is said of Lessons | `SpecialFoldersProtectionTests/testTheClassFolderIsBlockedByItsOwnName` |
| 6 | "next-class button" is back | `SharedRulesContractTests/testSpecialNamesSentencesMatchContract` |

Rows 1 and 5 were seen red in the run above. Windows: eight rows in `vm-tools/guest/222-j-win-mustfail.json`, run by `222-j-win-proof.json`.

## For the owner

- On a PC, a club that is previewing or deploying when you choose Rename reads "Course is busy." Ruling 222.13 covers only "Could not rename course". On a Mac the same refusal is titled "Could not rename club" now.

## Set aside

- A club made by ticking "This is a club" on a course's own code (ADA1O): it is told "Could not rename course", since a club is known here by its code.

## Seen, not changed

- `CourseConfiguration.isClub` on the Mac also decides whether Course Settings offers the club's short label, so a British Columbia course is offered it. Windows asks the course-name list.

## Owed

- Help, `rename-remove.md`, line 84, names the alert "Could not rename course". A club's title is not there.

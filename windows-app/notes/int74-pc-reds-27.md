# The 27 reds of the whole Windows suite on the PC (37cd42fbc)

Read from `vm-tools/runs/int74c-pc.test.utf8.log`. Written on a machine that builds nothing: **not built, not run.** Branch `fix/int74-pc-reds-27`, from `int/74-fifteenth-window` at 63f05f020. None was fixed since on that tree: `UndoSwap.cs`, `ListTablesSourceTests` and `RemoveAndRestoreAskNothingTests` had not changed, and the later changes to `ClubWordsTests` and `PageTickTreeTests` do not touch the failing lines. Started 15:31, hard stop 16:51.

| Test | Cause | Product or test | What changed |
|---|---|---|---|
| The 18 with "The path is empty" (`UndoDeployWebHostTests`, `UndoOpKindsContractTests`, `UndoFirstDeployStandInTests` x5, `RolloverWebsiteTests`, `UndoDeployLaterStepTests` x2, `UndoRenameCourseStepTests`, `UndoRolloverStepTests` x3, `UndoStepContractTests.EveryStepCase`), those that expected `StillScheduledException` (`ScheduledDeployCancellationTests`, `UndoRemoveCourseStepTests` x3), and group F, `RemoveAndRestoreAskNothingTests` | The read-only check of #1160 (552477ede, in by e5e57cebd) asks for the attributes of the refused change's file. A deploy set for later, a website or a setting has no file: its path is `""` (`UndoCheck`, `UndoOp.External`), and Windows throws. | **PRODUCT** | `UndoSwap.IsReadOnly`: an empty path is never read-only |
| `ContractTests.AssistWording_MatchesContract` | 34 keys with no member. Windows said the sentences, inline or by `PartWay`, except the three of pages added. The test stopped before its next check, which would also have named `PartWay` and `NothingNamedForAMeeting` as members with no key. | Both | A member per key, used where the sentence is said; each compared by hand. The two keyless members are in `WindowsOnlyWording` with their reasons |
| the same, `undoneAdded…` | Undoing added class pages said "added 1 class pages to Unit 2 of ICS3U Section 1"; the Mac names one or two pages and counts more. | **PRODUCT** | `ApplyAddClasses` uses the Mac's words, naming only pages really written; the list of recent changes still says the section |
| `ClubWordsTests` x3 | The keys are inside `wording`; the test read the top of the file. No key moved. | TEST | Reads `wording` |
| `PageTickTreeTests` x2 | Each call has a new id. | TEST | The id is checked and taken off; the rest is compared whole. By reading, the names go in the pages' order however they were ticked, so the product writes the same |
| `ListTablesSourceTests` | 8e8e0d248 put the keyboard back in the table after Delete, so one line became three. The rule still holds: with − greyed, Delete stops first. | TEST | Pinned to the three lines, in order |

## What the teacher would have met

On this unreleased tree only. When Task Scheduler refused to let go of a deploy set for later (removing or renaming a course, removing a section, cancelling), or a web host refused during Undo, the alert read "The path is empty. (Parameter 'path')", and what the step had already moved or changed was **not put back**: the section was gone while its deploy was still set.

## The newer merges

Every key of `assist-wording.json` and every member were compared by a script that reads the source. No key is without a member, no member without a key or a reason, and every constant is the contract's word for word. The method sentences changed by ruling 132 were read by eye and agree.

## For the clerk

Build, then these classes: `ContractTests`, `ClubWordsTests`, `ClubNounTests`, `PageTickTreeTests`, `ListTablesSourceTests`, `RemoveAndRestoreAskNothingTests`, `ScheduledDeployCancellationTests`, `RolloverWebsiteTests`, `UndoDeployWebHostTests`, `UndoOpKindsContractTests`, `UndoFirstDeployStandInTests`, `UndoDeployLaterStepTests`, `UndoRemoveCourseStepTests`, `UndoRenameCourseStepTests`, `UndoRolloverStepTests`, `UndoStepContractTests`, `UndoAndLockedFilesTests`, `UndoAddClassesStepTests`, `UndoAcrossToolsTests`, `NewClassesTests`, `AssistAgentTests`.

Must-fail rows: `vm-tools/guest/pcreds27-mustfail.json`, 4 rows.

# #1175, packet 223-C: Re-date Classes, Roll Over and Get Ready move the front page too (rulings 223.4 and 223.5)

**Invariant: when Re-date Classes, Roll Over or Get Ready moved the pages and the front page could not follow, the teacher is told which class it still shows and why, and Try Again changes the front page only.**

## Premise check (tree 126473aff)

- The words were in the contract already: `class-planning.json`, `sectionIndexPointer.whenItCannotFollow.sentences`, `reDated`, `rolledOver` and `madeReady`, each with its three endings, and cases for them.
- `repointIndex` answers what 222-F says: followed, nothing to change, or refused with the cause and the class shown. The three callers kept only the file.
- A rollover goes through the re-date's own path. What became of the website is in its answer, which the sheet shows on its last step.

## Interface (Apple's HIG, read live 2026-12-25)

- Alerts, Content: "Write a title that clearly and succinctly describes the situation." The ruled title, the same for all three.
- Alerts, Buttons: "Always place the default button on the trailing side of a row or at the top of a stack." Try Again is the default; Done is Escape.
- Sheets, Best practices: "Display only one sheet at a time from the main interface." The alert is over the command's own sheet. Done leaves that sheet, so the answer is still read: the website after Roll Over, the backup after Get Ready.

No new control, no confirmation, no explaining line.

## What was built

- **Words:** `FrontPageStillShows.Change` has three more cases. A club reads "meetings"; Roll Over and Get Ready name the course as the sidebar shows it.
- **Re-date Classes and Roll Over:** `SectionReDatePlanner.apply` hands back how the front page followed; the runner says it (`reDateForTheFrontPage` tells the two apart) over the answer from the menu, and under it from an assistant.
- **Get Ready:** the sheet is done, with the alert over its answer. Its Try Again is `StartOfYearPreparation.tryTheFrontPageAgain`: the front page alone, no Undo step, and a running preview started again only when the page was written. Done leaves the sheet.
- **Undo** of each still puts the front page back; `UndoSectionFrontPage` is untouched.
- **Asked again from an assistant**, in the same conversation: the front page is tried before "already" or "nothing to do". A rollover also says what became of the website, first. Get Ready's plan carries its plan code, which the change asks for.

## What Windows must match (223-D)

Places are on 126473aff.

| What | Mac | On Windows |
|---|---|---|
| The words, nine sentences | `Models/FrontPageStillShows.swift` `Wording.reDated`, `rolledOver`, `madeReady` | `Plantoir.Core/Assist/FrontPageStillShows.cs` 43 (`After` is only hidden or not, several or not), 65 `WhatWasDone`, 106 `ToJson` and 117 `FromJson`, which must carry the new changes |
| Re-date Classes and Roll Over, told apart | `Models/Assist/AssistToolRunner.swift` `reDateClasses`, `reDateForTheFrontPage` | `Plantoir.Core/Assist/AssistWorkspace.cs` 4264 to 4266, after `MakeTheRolloverStep`; `isARollover` tells which |
| The website's answer stays, the message comes over it or after it | the end of `reDateClasses` | the same function's result, and `Plantoir/Views/SectionVerbDialog.cs` 2011 |
| Get Ready, and its own Try Again | `Models/StartOfYear/StartOfYearPlanner.swift` `apply`; `StartOfYearPreparation.tryTheFrontPageAgain`; `Views/Section/StartOfYearSheet.swift` | `Plantoir.Core/Assist/AssistWorkspace.StartOfYear.cs` 289 to 292; `Plantoir/Views/StartOfYearDialog.cs` 408 |
| Asked again from an assistant, and the plans | `reDateClasses` and `planReDateClasses` where nothing changes; `prepareForStartOfYear`, `planPrepareForStartOfYear` | `Plantoir.Mcp/PlantoirTools.cs` 420, 425, 1298, 1420, 2745 |
| The contract's cases | `FrontPageStillShowsTests` runs 10 | `Plantoir.Tests/FrontPageStillShowsTests.cs` 109 skips these three, and 123 counts 5 |

The contract's `note` gained the last rows' rule and lost "from the day each platform's half is in".

## Set aside

- **Roll Over chosen a second time from the menu**, when the first one left the front page behind and Done was pressed: the dates are right already, so only the website is changed, and the front page stays behind with nothing said. Publishing or re-dating later puts it right.
- **Re-date Classes chosen again from the menu after Done** says every page is already on its day, and the front page stays behind: the same as Publish Pages, which is already with the owner.
- **An outside assistant re-dates onto a new website in one step, and the front page follows only later:** its own undo puts the front page back with the website, one undo before the dates. After both undos everything is as it was.
- **Get Ready with the first class hidden:** there is no class for the front page to show, so nothing is said, as 222-F has it.

## Help sentences owed

None is written: no ruling gives the words. The places are `help/pages/redate.md` ("If it does not work", and line 40, which says the front page is pointed at the newest class), `help/pages/roll-over.md` and `help/pages/start-of-year.md`. Each owes that the front page may still show an older class, with the alert's own steps, which Help can quote from the contract.

## Tests

- `FrontPageStillShowsTests` (eight new, and the contract's words and cases for all seven changes) and `StoppedChangeAlertTests.testGetReadysAnswerStaysUnderTheFrontPagesAlert`.
- With the three changes silent, the nine new tests failed. With them said, nineteen classes on this Mac: Executed 567 tests, with 0 failures.
- `vm-tools/guest/223-c-mustfail.json`: 17 rows, all 17 seen red. Row 7 first stayed green; the test now asks that the website is in Roll Over's answer. Row 5 of `222-f-mustfail.json` and row 11 of `222-h-mustfail.json` have longer or shorter text to find, because lines here moved; they were not run again.

NOT measured: macOS 15, VoiceOver, a page really held by another program (its folder locked stands in for it).

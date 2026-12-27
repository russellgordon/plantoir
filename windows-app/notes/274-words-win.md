# The words of rulings 274.4, 274.5 and 274.6 on a PC (#1212, #1213, #1179)

Invariant: each sentence the owner chose on page thirty-one is shown on a PC from the contract, word for word.

Written 2026-12-27 on a Mac with no Windows machine: NOT BUILT, no test run. The contract, the shared Python and the Mac's half came first (`issue/ruling-274-words-mac`).

| Ruling | Contract | Where |
| --- | --- | --- |
| 274.4 | `unitPlanning.share.words.addressNotChecked` | `PlanSharingWording.AddressNotChecked`; `PlanShareRunner.WhyItFailed`; `FailureExplainer.PlansPutBackExplanation` |
| 274.5 | `sectionProblems.theFrontPage` | `SectionProblemsWording.PageColumn`, `SpokenName`; the row's item and hover text come from the shared Python |
| 274.6 | `scheduledPublishStopped.onlyOnWindows.sentencesInPlaceOfTheShared` | `ScheduledPublishOutcome.Sentence`, which the section and the notification share |

- The three paragraphs are one text with a blank line between them, in the dialog's one line for the reason (`planShareExplanation`). `PlanShareDialog` is not touched: the mark beside what did not happen goes with ruling 273's branch.
- `ScheduledRunAnnouncementTests.Expected` compared the notification with the app's own sentence. It now reads the contract's.

## To look at in a VM

- `PlanShareUiTests.AShareWhoseAddressCouldNotBeCheckedSaysWhyAndWhatToDo` and `ProblemsTabUiTests.TheFrontPageIsCalledFrontPage`, with their pictures `274-address-not-checked` and `274-front-page-in-problems`.
- The notification of a deploy that was too late: whether Windows shows the whole sentence, which is longer than it was.

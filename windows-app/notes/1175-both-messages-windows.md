**Invariant: when a front page was refused AND another program's version of a page was kept, the teacher reads both, one after the other.**

# #1175, piece H, Windows

Written, not built: nothing here has been compiled or run.

Settled in page fourteen's facts, "Candidate 2": when the front page's message ends, by Done or because Try Again worked, the other message is shown, then the answer. No new words, and nothing in the contract's JSON changed.

`SectionVerbDialog.RunChange` keeps the page another program saved in `_toldNext`, and `ShowWhatFollowsTheFrontPage` shows it, from the dialog's `Closing` (Done, Escape) and from `TryTheFrontPageAgain`. Both are steps of the one dialog, as each was, so no second dialog waits for a place. Everything is on the window's own thread.

Apple's Human Interface Guidelines, "Alerts", read live on 2026-12-25. The page says nothing of one alert after another. What was relied on: "Encourage people to pay attention to your alerts by making certain that each one offers only essential information and useful actions." So each message stays an alert of its own, with its own buttons, and the two are not joined.

| Path | Both at once? | What the teacher reads |
|---|---|---|
| Publish or Hide of one page, a unit with one page left, Publish Class for a Date | Yes | the front page, then the other program, then the answer. Built here |
| The hide at Deploy | Yes | both already: the other program in a dialog of its own, then the front page before anything is deployed |
| Finish or Put Everything Back, in a sheet or on the banner | No: neither looks at the front page, but at Deploy | the version kept; at Deploy the front page's message then follows its OK |
| Get Ready | No: Go never finishes a race itself, so another program's save is "only partly ready", with no front page said | one |
| Re-date Classes, Roll Over, Make Room, Add Class | No, for the same reason | one |
| An assistant | Yes | both already, as sentences |

Tests: `FrontPageStillShowsTests` (`TheMenusWindowIsToldOfBoth`, `TheDialogSaysTheOtherProgramOnceTheFrontPageIsOver`) and the window test `ChangeLeftPartWayTableUiTests.AReadOnlyFrontPageAndAnotherProgramAreBothSaid`.

**Narrator's name for the second message (2026-12-26).** `SectionVerbDialog` showed the next message inside the dialog's `Closing`. The new title was drawn, but the dialog kept the earlier title as its name in UI Automation, which is what Narrator reads. `OnceItStaysOpen` now shows it in the next turn of the window's own queue; nothing closes the dialog in between.

**Invariant: when a front page was refused AND another program's version of a page was kept, the teacher reads both, one after the other.**

# #1175, piece H, Mac

Settled in page fourteen's facts, "Candidate 2": when the front page's message ends, by Done or because Try Again worked, the other message is shown, then the answer. No new words, and nothing in the contract's JSON changed.

`SectionVerbSheetModel.show(finished:)` keeps the page another program saved in `anotherProgramToSayNext`; `leaveTheStop` (Done) and `tryTheFrontPageAgain` (once it has followed) say it. The alert acts on a button only once it has gone (`StoppedChangeAlert.actOnTheAnswer`), so the second follows the first's own dismissal and nothing is timed. With the sheet gone it is not said: nobody is there to read it.

Apple's Human Interface Guidelines, "Alerts", read live on 2026-12-25. The page says nothing of one alert after another. What was relied on: "Encourage people to pay attention to your alerts by making certain that each one offers only essential information and useful actions." So each message stays an alert of its own, with its own buttons, and the two are not joined.

| Path | Both at once? | What the teacher reads |
|---|---|---|
| Publish or Hide of one page, a unit with one page left, Publish Class for a Date | Yes | the front page, then the other program, then the answer. Built here |
| The hide at Deploy | Yes | both already: the front page over the question, the other program on the window once the sheet has gone |
| Finish or Put Everything Back, in a sheet or on the banner | No: neither looks at the front page, but at Deploy | the version kept; at Deploy the front page's message then follows its OK |
| Get Ready | No: Go never finishes a race itself, so another program's save is "only partly ready", with no front page said | one |
| Re-date Classes, Roll Over, Make Room, Add Class | No, for the same reason | one |
| An assistant | Yes | both already, as sentences |

Tests: three in `AnotherProgramChangedAPageTests`, on the real sheet and real pages. `DeployOffersTryAgainTests.testEachButtonOfTheTableDoesWhatTheContractSays` reads the contract's five `classesDatedLater.leftPartWay.cases`.

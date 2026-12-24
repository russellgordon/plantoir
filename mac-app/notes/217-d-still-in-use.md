**The invariant.** When Plantoir on a Mac cannot put a stopped share back because part of that share is still running, the sheet says so and says to restart the Mac, and says once, in that same sentence, that it tries again.

# A stopped share that is still in use, on a Mac (#992, rulings 217.9 and 217.10)

Started 2026-12-24, 11:20; hard stop 12:50. Branch `issue/992-mac-still-in-use`, from `int/74-fifteenth-window` 6c54036da.

HIG, Alerts, read 2026-12-24: "As much as possible, describe what happened, the context in which it happened, and why." "If you need to add an informative message, keep it as short as possible, using complete sentences".

## What changed

- `PlanSharing.notPutBackNotice` takes the cause (`NotPutBackCause`: Cloudflare, the website builder, still in use), as Windows does. For `stillInUse` the sheet says `PlanSharingWording.notPutBackStillInUse` in place of both the Cloudflare advice and "Plantoir also tries again every few minutes while it is open.".
- `PlanShareRunner.whyItIsNotPutBack` asks the website builder's own trouble first, as before: its words follow in the sheet.
- The password's line stays above the sentence. The share bar in the Planning tab says the same for every cause, as before. Done and Try Again are as they were.
- Contract: `stopPutsBack.macWording.stillInUse`; the end of `windowsWording.note` and `outcomes.notPutBack` corrected; `quittingWhileWorkIsUnderWay.whileTheQuestionIsOpen` (217.10, no code: `AppDelegate.quitAlert` builds the rows once, and `applicationShouldTerminate` asks again after the answer).

## What the packet had otherwise

- The sentence is not in `PlanSharingWording.byKey`. That list is compared, key for key, with `unitPlanning.share.words`, which both platforms say; a Mac's own sentence there would turn both red. `PlanSharePutBackTests` compares it with `macWording` instead.
- The tests are in `mac-app/Tests/QuartzTeachersTests`.

## Windows

No C# changes. `PlanShareWindowContractTests` reads `windowsWording.stillInUse` and the names under `outcomes`, both as they were; `QuitConfirmationTests` reads none of what was added. Both were read, not run.

## Run

2026-12-24, through `xlock.sh`: red first (5 failures in 3 tests), then six classes green, 179 tests: `PlanSharePutBackTests`, `PlanSharingTests`, `PlanShareTablesTests`, `QuitConfirmationTests`, `ContractTextShapeTests`, `SharedRulesContractTests`. The builder-trouble test passed before the change as well: it holds the order, and must-fail row 3 breaks it.

## Set aside

None.

**The invariant.** Every sentence a teacher reads about a page being published or hidden uses ruling 132's words, from the contract, the same on both platforms.

# Published and hidden, never draft or visible (rulings 131, 132, 211.F2)

Branch `fix/start-of-year-says-hidden`. The words are page four's, section L, accepted whole in ruling 132; the review is `vm-tools/briefs/2026-12-24-review-draftwords.md`.

## What changed

- **Get Ready for the Start of the Year:** the sheet, its button (Hide These Pages), its answer and `writeFailed`; the two tool descriptions; the activity record's lines; the website's picture and its words.
- **Re-date Classes:** the card, and the table's Why column (`menuWhyItBecomesADraft` and its club form).
- **Publish Pages…, Hide Pages… and the assistant's plan:** "already published", "will be published", "will be hidden", "stays published", in the What changes column, the summary, the checkbox and the card.
- **Undo:** "Keep Front Page" replaces "Hide Today's Class", the same for a club.
- **The assistant's examples:** "Hide Unit 2, Day 3", "Hide Unit 4", heading "Publishing pages". Both sentences are read in code, as "Unpublish …" still is.
- The key names (`planWillBecomeVisible`, `menuWhyItBecomesADraft`) are unchanged: nobody reads them.
- Windows holds the class form of "no day of their own" once, in `AssistWording.Meetings.cs`.

## Not changed

- `stoppedPartWay`: replaced by drawings 26 and 26b (#1068, B2c).
- `linkedOnlyFromHiddenClassesWhatToDo` and its club form: page eight, question 5, is with the owner.
- `add_next_class`'s and `unpublish_pages`' descriptions, and research files: what the built-in model is shown was measured.

## Windows: written, not built

A clerk builds the app and runs, in `Plantoir.Tests`: `ContractTests`, `StartOfYearTests`, `ClubNounTests`, `AssistPlanParityTests`, `AssistTests`, `PlanTableTests`, `PublishPlanNamingContractTests`, `PublishFollowsLinksTests`, `UndoMenuAnswerCasesTests`, `AssistPromptShelfTests`, `AssistAgentTests`, `AssistSurfaceContractTests`, `RollOverLastStepTests`, `UndoStartOfYearStepTests`, `ToolAnswerTests`.

Must-fail rows: `vm-tools/guest/draftwords-mustfail.json`, 1 to 3 and 7 to 11 Mac, 4 to 6 and 12 to 16 Windows.

## Run

2026-12-24, through `xlock.sh`: seventeen classes red first (42 failures in 398 tests), then green on the merged branch: `StartOfYearTests`, `AssistContractTests`, `RollOverLastStepTests`, `ClubWordsTests`, `ClubNounTests`, `StartOfYearRestoreOfferTests`, `AssistPromptShelfTests`, `PublishPlanNamingContractTests`, `PublishPlanTableTests`, `PageTablesSheetTests`, `AssistToolRunnerTests`, `UndoMenuAnswerTests`, `AssistToolDescriptionContractTests`, `ContractTextShapeTests`, `HideIsUnpublishCardTests`, `SharedRulesContractTests`, `AssistScenarioTests`. Help 0 failures, its 210 tests pass. The must-fail rows were not run.

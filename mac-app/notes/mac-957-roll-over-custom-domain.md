# #957: Roll Over asks what to do with the custom domain (Mac)

Started 15:45 on 2026-12-23; hard stop 18:35. Stacked on `batch/1c2-roll-over-960-958` (e4221db50).

CONTRACT COMMIT 540af5f09

## What was built

- **Step 2** (`RollOverDomainStep.swift`, rule in `RollOverCustomDomain.swift`): after "A new address", one step for each host the course deploys to now that holds a domain, the primary first. Remove it is preselected. Change it opens an empty box with the cursor in it. Back keeps every choice.
- **The list of what will change** has a line for each domain, joined from the step's own accepted words.
- **The choice is the only thing that changes `custom_domains`.** Nothing is set aside. Keep writes nothing.
- **One Undo step**: an `editJSON` in the rollover's own step.
- **Undo after a deploy** (review 1c, H2): the domain goes with the website records (`UndoOp.goesWithTheWebsiteRecords`). When they are left apart, so is it; Delete Website puts both back. No new op kind.
- **Course Settings open meanwhile** (review 1c, H1): `followWrite` re-bases a copy with unsaved edits on the file, address by address, instead of skipping it; `SettingsAutosave` takes the file's domains as the last good ones when something else wrote the file.
- **Assistants** do not guess. A rollover onto a new website of a section with a custom domain is refused, plan and change alike, with nothing changed. No ruled sentence fits, so `rollOverDomainNeedsTheMenu` is PROPOSED.
- **Words**: "Roll Over…", the sheet's title without "to a new year", step 1's question and choices, and the "last year" sentences of ruling 165.
- Cancel is at the leading edge on every step of this sheet, as drawn.

## Waiting for Russell, so not changed

- C7, C8, C13, C14, C15 (they name an internal file), and `rolloverIsOnANewWebsite`, which is only ever said as the first sentence of C13 to C15.
- "Undo Roll Over to a New Year" and "Redo Roll Over to a New Year".

## For Windows

- `assist-wording.json`: the changed sentences and 16 new keys (`menuRollOverNewWebsiteLine`, `menuRollOverKeepWebsiteLine`, `rollOverDomain…`).
- `rollOverSheet.customDomain` in `shared-rules.json`: run `asksCases`, `goesOnCases`, `settingsCases`; build `oneStep`, `openSettings`, `assistants`. Buttons in Windows' order: Continue, Back, Cancel.
- The menu's title "Roll Over…" and `undoRollOverNewWebsiteMessage`, `undoFiles.websiteGivenUp`.
- Words that are in code only: the plan's new-website and same-website lines, and the change's name "set aside the old record of published pages".
- `custom_domains` is a key the menu's call alone carries; an assistant that sends it is refused as if it had not. Settings that cannot be read stop the rollover.
- Undo: the `editJSON` of `custom_domains` is skipped when the step's `moveApart` group is left apart, in both directions; Delete Website puts that host's domain back.
- Course Settings: the three cases of `openSettings` (no cursor, cursor in a box, another section's domain half typed).
- The tool description of `re_date_classes` ("the old site", "the old address").

## HIG, read 2026-12-23 (the pages' own JSON)

- Sheets: "The Back button lets people navigate to a previous step in a multi-step flow or to a parent view in a hierarchy. It isn't intended to dismiss a sheet." "Display only one sheet at a time from the main interface."
- Sheets: "Avoid showing all three buttons — Cancel, Done, and Back — together." This sheet has Cancel, Back and Continue, as Russell accepted it; it has no Done until it has finished, when the other two are gone.
- Radio buttons: "Consider using radio buttons if you need to present a set of more than two mutually exclusive options."
- Text fields: "The appropriate time to check the data depends on the context: when entering an email address, it's best to validate when people switch to another field". "it can also be useful to include a separate label describing the field".

## After the review (2026-12-23-pm-review-957)

- **M1**: an assistant hands every rollover onto a new address to the menu, also when the Cloudflare name is from this calendar year (`anAssistantNeedsTheMenu`, contract `assistantsCases`).
- **M2**: it is refused on the first turn, before any date moves, so "Nothing was changed" is true and no new words are needed. "The same address" still goes through.
- **LOW 1**: an answer names the domain it was about (`was` in the call). When the settings hold another by Continue or Roll Over, the sheet shows that domain's step again and says nothing (`mustLookAgain`, contract `changedUnderTheSheet`).
- **LOW 4**: a box holding only "https://" is marked when it is left. **LOW 5**: documentation 09. **LOW 6**: the missing tests, except two services with one deployed, whose outcome is a question for Russell.
- **LOW 2 and LOW 3 not built**: each needs words. A domain Delete Website could not put back is only on the trail; the change's name and the trail lines that say "last year" or "to a new year".
- **Re-review, 2 LOW**: a step and its box are held by the service (`domainShowing`), not by a place in the list, and each question knows whether its step was gone on from (`isAnswered`). A first domain emptied while its step shows is followed by the second one's step, never passed over as "Remove it"; a box drawn once more after its domain has gone finds nothing of another's.
- Windows copies the same: `assistantsCases`, `changedUnderTheSheet`, `was`.

## Tests

- `RollOverCustomDomainTests` (23: 12 before the review, 21 after it, 2 for the re-review): green. Written beside the product code, so seen red afterwards: with the settings, undo and assistant fixes taken out, 5 of the first 12 fail; with only the Delete Website fix taken out, its own test fails.
- Also green: the Undo step, writer scan, sweep, Edit menu, contract, settings autosave, two-window, menu layout and voice, and other Roll Over classes; Help's own checks.
- **Nobody has looked at the sheet on screen.** Measured in a view 520 points wide with the box and its red line showing: the step is 252 points tall, and each choice's grey line is whole (Keep it wraps to two).

Must-fail rows, one at a time against `RollOverCustomDomainTests`:

| Take out | Goes red |
|---|---|
| `SettingsAutosave.takeWhatChanged`: `followTheFilesDomains()` | `testSettingsOpenWithTheCursorInADomainBox…` |
| `WorkspaceModel.followTheFile`: `rebaseOnTheFile` | `testSettingsOpenWithADomainHalfTyped…` |
| `UndoCheck.plan`: the `goesWithTheWebsiteRecords` skip | `testAfterADeployAnUndoLeavesTheDomainWithTheNewWebsite` |
| `afterTheUndo`: `putTheDomainBack` | `testDeleteWebsitePutsTheDomainBackAndKeepWebsiteLeavesIt` (seen red alone) |
| `domainsOfTheRollover`: the `surface != .menu` block | `testAnAssistantNeverGuessesAndNothingIsChanged` |

The first three and the last were seen red together, not one by one.

## Set aside

- A host with a domain and no website yet, on a course whose other host has one: its step still says the domain "still opens the old website". Reached by adding a second host and typing its domain before the first deploy there.
- The same domain typed under Change it: allowed, and nothing changes.
- A club: "The new class's pages" and "Which address should the new class use?" say class.
- Two new websites deployed at once, then Undo: Plantoir already offers no Delete Website there, so both domains stay as chosen.

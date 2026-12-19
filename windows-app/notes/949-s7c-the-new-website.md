# #949 S7c1 (Windows): after Undo of Roll Over, "Delete the new website too?", and its failure

Writer's notes. Started 20:48 on 2026-12-18; hard stop 22:28 (100 minutes). Brief: `vm-tools/briefs/2026-12-17-win-S7c-the-new-website.md`.

## Base

Branch `issue/949-s7c1-delete-the-new-website-too` from 1fceab3a4 (S7b3 fix round), then a plain `--no-ff` merge of `origin/int/47-deploy` (e8e92b859) as the first commit: no conflict.

## What was built

- `Plantoir.Core/Undo/UndoNewWebsiteAfterRollOver.cs` (new): finds the new website from the Roll Over step's own `moveApart` ops and the outcome's `LeftApart` (the mac's `newWebsite`), asks, deletes through the seam, then renames last year's record over the new one (`File.Move` with overwrite: one rename, the place never empty), and writes one trail line under "undid or redid a change". The failure alert loops on Try Again; one host is made for the question and all its Try Agains. `AskThenOfferToDeploy` puts the question before E6's offer for both ways in (the Edit menu awaits it; the assistant window's reply is not held for it, as `OfferWithoutWaiting` was not).
- The seam: one member, `IUndoWebsiteHost.WhyTheSiteWasNotDeletedAsync`, with a default body ("the host did not delete it", no call); `UndoNoWebsiteHost` answers "did not answer"; `FakeWebsiteHost` and the read-ahead wrapper are unchanged.
- `UndoWebsiteHostOverHttps.WhyTheSiteWasNotDeletedAsync`: DELETE with no body to `LiveAddress` through `SendAsync`; `WhyNotDeleted` gives the mac's reasons letter for letter; 2xx and 404 are deleted. The token goes only into the Authorization header.
- `EditUndoChoice` and `EditMenuChoice` carry `NewWebsiteQuestion`, as E6 carries `DeployOffer`.
- The window (`MainWindow.EditMenu.cs`, `AskAboutTheNewWebsiteHere`): the question has Delete Website as Primary and Keep Website as Close, then `DialogButtons.AskWithNoDefault` (no default, focus on Keep Website, Escape is Keep Website). The alert follows E6's offer: `ComeForwardIfHidden`, Try Again as Primary with `DefaultButton = Primary`, Keep Website as Close. Automation ids are `undoRollOverNewWebsite` and `undoRollOverNewWebsiteNotDeleted`.
- Every word comes from the contract. The ledger rows under `Reason899U7_28` and `Reason899MacBS7c` are let go, and `UndoNewWebsiteAfterRollOverTests` checks each word against `undo.wording`.

## Placement

The contract puts Try Again "on the trailing side" and Keep Website "on the leading side". That is the Mac's placement. ContentDialog draws Primary leftmost and Close rightmost, so on Windows Try Again is on the left and Keep Website on the right. Nothing else was built for this.

## Microsoft guidance (read live 2026-12-18; page updated 2026-07-17)

From learn.microsoft.com, "Dialog controls - Windows apps":
- "CloseButton - Required - Represents the safe, nondestructive action that enables the user to exit the dialog. Appears as the rightmost button." It fires when "The user presses the ESC button on the keyboard."
- "PrimaryButton - Optional - Represents the first "do it" action. Appears as the leftmost button."
- "By default, no default button is set." A default button "will respond to the ENTER key automatically".

Windows has no destructive button style.

## Set aside (very unlikely; not built)

- The section was deployed since to two new websites at once (Netlify and Cloudflare both new): nothing is asked, as on the Mac. Support log: the Undo's "undid or redid a change" line with no "the new website" line after it.
- The window closes, or another dialog is open, when the question or the alert would show: the answer counts as Keep Website. Support log: "Undo Roll Over to a New Year: the new website offered, kept", with "could not be shown" in the diagnostics log when a dialog threw.
- The rename of last year's record fails after the host deleted the website. Support log: "action met an error" with "putting last year's website record back".
- u7-28's four cases are not asked about: no deploy since, a folder-only section, a record that names last year's site, and a record that names no site. Support log: no "the new website" line after the Undo's line.

## Owed

The real host's two DELETE calls go to `verify-deploy.ps1` on throwaway sites (Round 33 number 4). The writer never contacts a real host.

## int/48 fix round: the four whole-suite failures (2026-12-18 evening)

Started 22:31, hard stop 23:31. Base e39d582d7 (`origin/int/48-rollover-older-record`). Branch `issue/949-int48-fix-whole-suite`. No words, no dialogs and nothing a teacher sees changed; the contract untouched; no HIG reading needed, since nothing an eye sees changed.

1. `DialogTitleScanTests.EveryDialogIsCounted`: S7c1's two dialogs already have plain-string titles (`UndoNewWebsiteAfterRollOver.Title` and `NotDeletedTitle`, constants) and their messages under `FormBuilders.DialogExplanation`. Checked, then the census for `MainWindow.EditMenu.cs` went from 3 to 5.
2. `QuestionDialogScanTests.EveryQuestionWithNoDefaultUsesTheHelper`: the question is already asked through `DialogButtons.AskWithNoDefault(dialog)`; the scan counts the helper's uses per file, so `MainWindow.EditMenu.cs` is counted 1. Words, buttons, order and no default unchanged.
3. `UndoDeployOfferWiringTests.TheMainWindowOffersAfterShowingTheResult`: the product's order is right for both ways in (Edit > Undo: `ShowTheResult(choice);` then `AskThenOfferToDeploy`; "undo that": `UndoResultShown.ShowTheResult` then `OfferWithoutWaiting`, which calls it; inside, `AskAsync` then `OfferInTheChosenWindow`). The test's text search was stale; it now proves result, then the ordered call, and inside the call question before offer.
4. `AssistScenarioTests` (the second-turn website scenario): S7b3a (ba22ac3de, piece head fc8093e07) brought in the mac's round-four rule that a record naming no site is not a website (`PlanTheRecords`, `if (marker == current && netlifySite is null) continue;`). The Windows scenario fixture wrote `{"name": ...}` only, so the second turn found nothing to cut loose. The product is right (it follows the mac); the fixture now names its site as deploy.py writes one and as the mac's fixture does (`{"id": "last-year", ...}`). The contract's scenario unchanged.

Must-fail rows: `vm-tools/guest/949-int48fix-mustfail.json` (4 rows, not run by the writer). VM A (the director moved this piece off `vmb`).

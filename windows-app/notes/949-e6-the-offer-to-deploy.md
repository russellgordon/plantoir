# #949 E6 (Windows): after Edit ▸ Undo, the offer to deploy

Writer started 13:00 on 2026-12-17; hard stop 14:50 (110 minutes, the prompt's).
Branch `issue/949-e6-the-offer-to-deploy` from E4's head 988159de7. Copies the
mac's U6a (`UndoDeployOffer`) and u7-15 (`WorkspaceModel+UndoDeployOffer`,
`EditUndoCommands.readBefore`).

INTERIM-OK: Russell never uses an unfinished build; nothing here is interim.

## What landed

- Core `Undo/UndoDeployOffer.cs`: `Decide` (the mac's per-section rule over
  `UndoWebsite.Answer`; a page inside `section<N>/` of N only, any other of
  every section; a deploy's own step never), `ReadBefore` (the step and its
  pages, from the list's own folder), `AfterTheMove` (the course read again,
  each section's `UndoWebsite.Inputs`, the pages read again),
  `OfferInTheChosenWindow` over `IWindowOfferingToDeploy` (no UI type in Core),
  the trail line "undo offered to deploy" in the mac's words for every case
  with a section out of step. Words from `undo.deployOffer` letter for letter.
- The seam: `EditUndoMenu.Move`, the one path every move takes (the Obsidian
  close included), reads before `UndoLeaseTaking.Move`; the decision rides on
  `EditUndoChoice.DeployOffer` → `EditMenuChoice.DeployOffer`.
- Window: `MainWindow.ChooseEditItem` offers after `ShowTheResult` (and after
  any refusal said), in that window only, only while it still shows the step's
  folder. `OfferToDeployHere`: one ContentDialog (Deploy primary and the
  default, Cancel the close button, so Esc), Deploy selects the section as a
  row click does and calls `SectionDetailView.PressDeploy` (which asks
  `DeployButtonIsEnabled` again). Greyed beforehand by
  `SectionDetailView.DeployIsGreyedFor` (the button's own inputs and
  `SectionButtons.Deploy`; withheld for a reference course): no dialog, trail
  line only.
- `ActivityTrail.Event.UndoOfferedToDeploy`; the ledger's nine
  `UndoDeployOfferCases` and the event row let go, `Reason899U6` gone.

## Interface guidance

Microsoft's ContentDialog page was not read live for this piece (token budget):
the default button and Esc follow the existing pattern (`DefaultButton =
ContentDialogButton.Primary`; the close button answers Esc). Owed by the
reviewer: quote the page with its date.

## Tests

`UndoDeployOfferTests` (4: the nine cases replayed, words, place rule, ops
rule), `UndoDeployOfferWiringTests` (11). Run in VM A with `EditUndoCommandsTests,
UndoWebsiteContractTests, ActivityTrailWiringTests, NamedGapLedgerTests,
EditUndoMenu*, EditMenuWindowTests, UndoEveryWindowShowsItTests`: 97 of 97.
App built x64 Debug in VM A: succeeded. Tests-first commit not run RED by the
writer (the clerk's `--red`).

Must-fail: `vm-tools/guest/949-e6-mustfail.json`, 8 rows (not run by the writer).

## Not done

- The look at the dialog in the VM, and E4's owed look (two windows, Save
  Course Settings, Undo): not done; the writer's token budget was spent on the
  code and both halves. Both are owed to the clerk or director.

## Set aside (very unlikely; not built)

- The chosen window pointed at another working folder while the Undo ran: no
  dialog and no trail line (as the mac). Trail line that shows it: "undid or
  redid a change" with no "undo offered to deploy" after it.
- Deploy chosen after the section's Deploy became greyed while the dialog was
  up: nothing is pressed; the answer line still reads "chose Deploy". Trail
  line: "undo offered to deploy … chose Deploy" with no deploy line after it.

## E6's review fixes (2026-12-17, in E5's branch)

- MEDIUM 1: `TheOffersDefaultButtonIsDeploy` reads only `AskToDeploy`'s dialog; must-fail row 7 now names it.
- MEDIUM 2: `IWindowOfferingToDeploy.ADialogIsOpen` (the window answers from `DialogGate.IsOpen`): another dialog up offers nothing, one line "...; another dialog was open, so nothing was offered". `AskToDeploy` answers Deploy, Cancel or NotShown; a throw writes "the dialog could not be shown, so nothing was chosen", never "chose Cancel". Rows 9 to 11. No wait-and-show-after: not in the brief.
- LOW 1: `PressDeploy` and `SelectAndPressDeploy` say whether they pressed; Deploy chosen but greyed by then writes "..., but its Deploy was greyed by then, so nothing was pressed". The Mac has the same gap (for when Mac work resumes).
- LOW 2: `Move` returns its read before the move with the outcome (`MoveResult`); the `_readBefore` field is gone.
- LOW 3: each of `ReadBefore`, `DecideTheOffer` and `CheckObsidian` has its own summary.

Microsoft's guidance, read by E6's reviewer on 2026-12-17 (Microsoft Learn, "Dialog controls" and the ContentDialog API pages):
- "Ensure that your dialog has at least one button corresponding to a safe, nondestructive action like "Got it!", "Close", or "Cancel". Use the CloseButton API to add this button. Use the DefaultButton API to differentiate one of the buttons."
- CloseButtonText: "The dialog's close button is also invoked when the user performs a Cancel action, like pressing the ESC key or pressing the system back button."
- DefaultButton: "By default, no default button is set."

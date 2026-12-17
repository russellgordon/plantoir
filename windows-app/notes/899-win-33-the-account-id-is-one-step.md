# #899 Win-33: the Account ID is one step at its commit; the same choices outside Settings are steps (Windows copy of the mac's U4d-7b second half and U4d-78fix's Settings half)

Base: Win-32's head 9931354c1. Branch `issue/899-win-33-the-account-id`. Started 23:44, hard stop 00:59. Brief edited by W2 of `2026-12-16-undo-per-folder-ORDER.md`: the commit's step joins the frontmost folder (Win-32's `ChangeAsAStep` already does). Shadow struck (Round 25).

HIG, "Text fields", read live: "Validate fields when it makes sense. ... when entering an email address, it's best to validate when people switch to another field". The Account ID's problem line still shows as typed (unchanged); the commit, and its trail line, happen when the teacher leaves the field.

## What landed

- `AppSettings.TypeCloudflareAccountId(id)`: the box's TextChanged. Changes the ID in memory only and gives `CloudflareAccountIdChanged` (a wizard waiting on it still enables Create at once). Remembers the stored ID (`_accountIdAtLastCommit`) at the first letter. Nothing stored, no step.
- `AppSettings.CommitCloudflareAccountId()`: ONE `changeSetting` step through Win-32's `ChangeAsAStep`, from the ID at the last commit to the typed one; returns `AccountIdChange(Before, After)`, or null when nothing changed (no step, no line) or the step was refused (the box keeps the typed text, the store is unchanged, the next commit tries again). Replaces `ChangeCloudflareAccountId` (which saved on every letter).
- The commit moments: `DeployingSettingsPane.NoteTheChange` now commits. It is called on Return (KeyDown Enter on the box), the box's LostFocus, the Settings window leaving the Deploying section, the window deactivating, the window's Closed, and at quit. Windows has no "Use This ID" button (the instructions are inline beside the box), so that moment has no Windows control.
- The trail line comes only from the commit's change: `DeployingSettings.TrailLine(change.Before, change.After)`; `_idWhenNoted` (the pane's remembered value) is gone. Today's three sentences, unchanged.
- The box follows the store only when an Undo or a Redo wrote the stored ID: `FollowTheStore(CloudflareAccountId)` clears the pending commit and raises the new instance event `AccountIdFollowedTheStore`, which the pane listens to while the box is loaded. Another member's Undo writes only that member, so typing is left alone.
- `Save()` of any other member while an ID is typed writes the stored ID, not the typed one (`SpelledAsStored`), so the commit is never refused as changed since.
- Outside Settings: a stop question's "Don't ask again" already went through `ChangeAsksBeforeStopping` (Win-32; now tested). The figure add-ons offer's answers (`ObsidianFigureAddOnsAnswer` setter, used by `ObsidianWorld.Answer`: "Add Them" and "Not Now" with "Don't ask again") now go through `ChangeAsAStep`; they no longer call `Save()`. The assistant's stop-asking offer: Windows has none that changes the setting (`AssistWindow` only mentions the switch, `ConfirmationMentioned`), so there is nothing to route.
- Extra (its own commit ed73aa712): `SettingsOfItsOwn` in `UndoTestSupport.cs`, a plain `AppSettings` with a store file and Undo list of its own. Used by every test that changes a Settings choice on a plain `new AppSettings()`: `StopQuestionsContractTests` (three tests: the contract cases, both questions kept, the change announced), `ObsidianFigureAddOnsTests.TheAnswerCasesAndTheToggle`, `CloudflareAccountInSettingsTests.ChangingTheId_...`. None writes this machine's `settings.json` or Undo list now.

## Old path, kept or dropped (rule 1)

- Box: the per-letter `Save()` is dropped (as the Mac's). Kept: the change notice per letter (displays follow), the problem line per letter, the trail line at the commit moments, `CloudflareAccountInSettingsTests`' one-writer rule (regex now `Type|CommitCloudflareAccountId`).
- Figure add-ons answer: the `Save()` is replaced by the step; the answer is still set at once.

## Not done (for the director)

- "Add Them" carried as an external op of the add-ons pass's step (Win-21's `addFigureAddOns` step), and a step of its own only when the press ends with no pass step. Here "Add Them" is ALWAYS a step of its own, made at once, so an "Add Them" that adds is two steps (the answer, then the pass). Riding it needs the answer threaded through `ObsidianOpenRoute.AddAsync` → the queue → `ObsidianFigureAddOns`' step; left for a follow-up piece rather than rushed in this one.

## Tests

`UndoSettingsStepTests`, 8 new: typed letter by letter is one step at its commit; the pane's moments (source) and a second commit makes nothing; a commit with nothing changed (typed back; after an Undo) makes no step; the trail line from the commit's change; the box follows only the ID's Undo; a save while typing keeps the stored ID; a refused commit keeps what was typed; each outside caller is one step.

Tests first 8895bbd73 (stubs: `TypeCloudflareAccountId` = the old saving write, `CommitCloudflareAccountId` returns null).
Seen red in VM A: 8 of 17 in `UndoSettingsStepTests` failed (all eight new tests; the nine of Win-32 passed).

At the head bd77c1474, VM A, once (`vm-tools/guest/899-win-33-classes.ps1`, 99 classes: Win-32's 92 plus `AssistTests`, `ContractTests`, `HeadlessCloudflareDeployTests`, `LauncherRunnerCaptureTests`, `MultiDestinationDeployRunnerTests`, `ScheduledRunTests`, `UndoFigureAddOnsStepTests`; it holds every class `git grep -l "cloudflareAccountID\|AccountId"` finds and every class that reads the source of a file changed here): 1300 of 1300 passed. The Deploying pane's UI class is the clerk's (not run).

## Must-fail rows

`windows-app/notes/899-win-33-mustfail.json`, 7 rows, each `old` once at the head (checked by script), ASCII. Not run by me. Brief row 5 ("Add Them" dropped from the pass's step) is not possible, as the riding is not built (above); rows 5 to 7 are an unchanged ID's step, the box told on every Undo, and a save writing the typed ID.

## Set aside

- Plantoir quits while an ID is typed and not committed: the quit path commits it (`NoteBeforeQuit`); a crash loses it (not remembered). Support log: none.
- An Undo of the ID while a new one is typed: the typed text is replaced by the stored ID. Support log: none (no line is written).
- `DeployedFolderOffer`'s `Save()` from a worker thread during typing could read the ID mid-swap in `SpelledAsStored`. Support log: none.
- Plantoir quits while "Add Them"'s reopen question is up.

## Parked

None.

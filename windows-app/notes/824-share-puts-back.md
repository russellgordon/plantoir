# Sharing unit plans on Windows, first part: the launcher and the rules (#824, #1153)

Written 2026-12-24, not built. Branch `issue/824-share-puts-back-win`, on `batch/mac-1153-1151`.

**Premise.** Windows had only the question's words and the quit question. No plans flag, credential, marker reader, dialog or bar, so nothing could be stopped or put back.

| The Mac's list | Before | Now |
| --- | --- | --- |
| #1153 item 1: one sentence for all three | two sentences | done |
| #1153 item 2: `deploy.ps1`'s order, `handedOver`, `--new-password-not-saved`, the password deleted when `--put-back` finishes a stop | none | done |
| #1153 item 3: the dialog's rule, phase `stopping`, step `handedOver` | none | the rule (`PlanShareProgress`); no dialog |
| #1153 item 4: the ledger | held | `stopPutsBack`, `barCases`, `planPutBackCases` now read |
| #992: put back after Cancel, at Quit Anyway, at the next opening, every three minutes | none | the launcher, its arguments and what is due; nothing starts one |
| #1087: the watch, the still-open notice, `lookAgain` | none | none |

## Not written

- The share bar, its dialogs and tables, the earlier years, `openShareLists`, the warning.
- The runner: ending the process tree, then `--put-back`; the publish lease; Quit Anyway; the rounds every three minutes; filling `UnderWay.Shares`, `Stops`, `PasswordChanges` and `SharesPastTakingBack`.
- `PLANTOIR_PLAN_*` lines kept out of the console, and the four trail events.
- `interruptionCases`, `watchedAddresses`, `lookAgain`, `courseRowMark`, `stillOpenSheet` (held in `NamedGapLedger`).
- `verify-deploy.ps1`'s plans leg; the marker moved aside by a reference copy; the app's own check of a typed password (`passwordCheck`).

## For whoever writes the dialog

- `PlanShareProgress` answers `CancelIsGrey` and `AfterCancel`. End the run's whole tree and wait for its exit before starting `PutBackArguments`: the launcher refuses while the old one is still in the process table.
- `NothingRuns`: close without a failure. A putting back that printed `tooLateToCancel` leaves the dialog open to say how it ended.

## Set aside

- Change Password ended by the app in the instant between the password being saved and the record going: `--put-back` puts the marker back while the new password is saved. The Mac shuts its stop out there; a Windows process cannot. Rare.

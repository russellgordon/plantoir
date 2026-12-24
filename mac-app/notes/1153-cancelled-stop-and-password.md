# A cancelled Stop Sharing or Change Password is put back (#1153)

Started 2026-12-24, 00:06; hard stop 02:36. Ruling 205. Built on #992 (`992-a-stop-puts-back.md`): `issue/992-1087-share-puts-back-win` 199086dad, both halves, is merged into this branch, because `dev` has no putting back yet.

**The promise.** A cancelled action leaves every file, the website and the saved password exactly as they were before it began.

## What was wrong

- Cancel of either sent only SIGTERM to the launcher. That never reaches the website builder (measured for #992), so a Stop Sharing went on and stopped the sharing.
- Change Password saved the new password at once, then started the website builder. A Cancel in between left a new password nobody was told about.
- Stop Sharing cancelled before its delete could leave the marker saying `stopping` for a site still shared.

## How it works

The rule and its cases: `contracts/shared-rules.json` → `unitPlanning.share.stopPutsBack.otherPlanWork`.

- **Stop Sharing** writes nothing until Cloudflare is about to be told to delete. Then `.before` says `stopping`, `tooLateToCancel` is printed, the marker is written and the delete goes. Cancel is grey from there: what Cloudflare deletes cannot be put back. A Cancel that met that moment is answered by `--put-back`, which finishes the stop.
- **Change Password**: the year's marker first, the Keychain second, then the record that could take the marker back is removed. ^C and SIGTERM are not heard between the last two.
- **`handedOver`** is printed by the launcher just before the website builder gets the work. A Cancel before it runs nothing more: the sheet closes. Otherwise cancelling at "Choose a username" would start the website builder only to say that nothing changed.
- A record an earlier share left waits in `plans-<year>.before-kept` and comes back byte for byte.
- `end_what_is_left` ends a Stop Sharing or a Change Password only after a Cancel, never for a later try.

## What Windows must copy

Shared Python and its tests come across unchanged. Windows shares no unit plans until #824, so only item 1 can be built now. Until it is, `StopQuestionsContractTests` is red there, so both halves merge as one tree.

1. `StopQuestions.cs`: remove `MessageForOtherPlanWork`; `StopQuestionsContractTests.cs` line 55 with it. `ShareMessage` is the sentence for all three. `stopQuestions.questions.share.messageWhy` replaces the contract's two keys.
2. With #824, `deploy.ps1`: the order of a Change Password (marker, saved password, record; `--new-password-not-saved` when it cannot be saved; `markers.passwordSaved` passed on only after the save), `handedOver`, and the saved password deleted when `--put-back` finishes a stop.
3. With #824, the dialog: `otherPlanWork.cases` (5), phase `stopping`, step `handedOver`; Cancel of all three goes the same way.
4. `StoppedSharesOwedTests` and the `NamedGapLedger` entry under #824 should name `otherPlanWork`.

## Owed

- `verify-deploy.sh` (`deploy.sh` changed), and one real Stop Sharing and one real Change Password cancelled on the test account.

## Set aside

- A Mac that loses power in the instant between the marker and the Keychain: the Planning tab says a new password is not in use yet, while the old one is still saved. The next Share Again clears it.
- Stop Sharing cancelled while an earlier share was still to be put back or finished: the putting back does that earlier work at once, which the next try would have done within three minutes.
- A cancelled Stop Sharing that cannot be ended in the website builder: the details (not the sheet) use a share's words, "The new version may be open".

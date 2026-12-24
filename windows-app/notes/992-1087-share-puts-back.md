# A stopped share is put back, and the still-open notice: the Windows half (#992, #1087)

Written 2026-12-23, not built. Branch `issue/992-1087-share-puts-back-win`. Copy lists: `mac-app/notes/992-a-stop-puts-back.md`, `mac-app/notes/1087-still-open-notice.md`.

**Windows shares no unit plans until #824.** `deploy.ps1` has no `-Plans`, and there is no share bar, sheet, marker reader or watcher. So only what a teacher meets today is built.

## Built

- Stop question (item 1): `StopQuestionWording.ShareMessage`; the same sentence for Stop Sharing and Change Password since #1153.
- Quit (item 6, and the words of item 7): `QuitConfirmation.UnderWay` holds names; a row for each kind when two or more run; the trail names every kind. One thing alone now has the contract's title and, for a deploy, its sentence; Windows said "A deploy is still going". The preview's and the copy's sentences are as they were.
- `FactsQuestion.cs` and `FactsQuestionDialog.cs` are byte for byte those of `issue/1002-f-questions-on-the-sheet-win`. **When that branch merges:** show the quit dialog through its `DialogButtons.ShowAsync`, add `MainWindow.xaml.cs` = 1 to `AskedWithFacts`, and keep one comment in each scan list.
- HIG read live: Alerts ("avoid overly long titles that wrap to more than two lines"; "Append a custom view if it's necessary to provide additional information").
- `share_plan.py`, `deploy.py` and their tests came with the Mac branch, unchanged (item 9, shared half).

## Held in `NamedGapLedger`

`StoppedShareRules` (#824: `stopPutsBack`, `interruptionCases`, `barCases`, `watchedAddresses`, `lookAgain`, `courseRowMark`, `stillOpenSheet`, `planPutBackCases`), `--put-back` under `DeployLauncherExtras` (#824), `QuitKindsNotRecordedHere` (#824 and #903).

## For the writer of #824: item 10, what the Mac got wrong at first

From the review of the Mac half (R-992, 2026-12-23), fixed there at 6563af1f1 (`PlanShareRunner.isPastTakingBack`, `lookAgain`, `aLaterTryHasTheCourse`). All of it is behaviour of a share, so none is built here.

1. **Past taking back is read from the file as well as the step.** A share is past taking back when `tooLateToCancel` was printed OR the year's `plans-<year>.before` says `closing`. The file counts only while the run is a putting back, or once it has printed `sending`: before that it may be an earlier share's. A later try finishing such a share has printed nothing yet. Fill `UnderWay.SharesPastTakingBack` from both; Cancel's grey, the status lines and Quit Anyway follow the same answer.
2. **An open dialog follows a later try and a later look.** When a try ends or a notice is cleared, the dialog reads its year's file and marker again; when nothing is left to say it closes by itself, showing no failure as it goes. Its Try Again is grey while a later try holds that course.
3. **A share never proved and put back says so in its dialog**: `words.putBackAfterStopping`, not "Something went wrong" (the failure explainer lifts it). When the website builder could not be used, the not-put-back dialog leaves out `notPutBackAdvice` and shows the builder's own words. A later try after a failed one is recorded only if it succeeds.
4. Quit Anyway ends the whole process tree first, then runs `--put-back --cancelled --do-not-wait` outside it, before the app closes; never at a sign-out.
5. Two rows have long labels ("Changing the password for the unit plans of 2 courses"): the label column of `FactsQuestionDialog` does not wrap, so look at it.
6. **A copy that refuses the secure handshake** (`watchedAddresses`, `handshakeRefused`, 2026-12-24) is closed only when stopping, only for a copy, only when Cloudflare's service answers 404 about the project in the same turn (its record is not enough), and only when the marker's `createdOn` is 150 s past. A `createdOn` that is missing or cannot be read is never old enough. `share_plan.py` has it already and writes `createdOn`; the app's own look must do the same (`lookAgain.cases`; every look there begins at `looksAt`). Count only the server's own TLS alert `handshake_failure`, never a certificate, a reset or a cut connection.

`deploy.ps1` is unchanged, so `verify-deploy.ps1` gains no leg until #824.

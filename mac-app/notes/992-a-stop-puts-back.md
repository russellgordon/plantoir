# A stopped share of unit plans is put back (#992, piece a)

Written 2026-12-23. Rulings: 191 (all six choices of prototype page seven). The measurement it rests on is `992-0-stopped-share.md` on `issue/992-0-measure`.

**The promise.** A share ends in one of two states, fully shared or exactly as before it began. Plantoir says so whenever it has not got there yet.

## How it works

- `share_plan.py` keeps `plans-<year>.before` beside the year's marker from before its question until it ends. Its `phase` says what a stop at that moment calls for: `asking` (put the marker's text back), `sending` (put everything back), `closing` (past the point of no return: finish it), `putBack` (done).
- After a stop, `deploy.sh <CODE> --plans --put-back` runs a second time and does it. It relies on nothing the stopped share did on its way out.
- A copy is taken back only when it carries this share's own message at Cloudflare. Another computer's copy is never touched.
- A share that fails before its point of no return is put back by the share itself.
- The rules, words and cases: `contracts/shared-rules.json` → `unitPlanning.share.stopPutsBack`, `words`, `barCases`, `interruptionCases`; `app-rules.json` → `deployArguments.planPutBackCases`.

## The seam for the later tries

`PlanShareRunner.putBack(course:folder:year:cloudflareAccountID:showsTheSheet:)` is the one function a later try calls. A course and year are due when `PlanShareBefore.all(courseDirectory:)[year]?.phase` is `.sending` (put back) or `.closing` (finish). One in `.putBack` is worth one call at the next opening too: it looks once for a copy that came late.

## Joined with #1087, and finished (2026-12-23, night)

Branch `issue/992-1087-share-puts-back`.

- **Quit Anyway** (choice 5): `PlanShareRunner.putBackEveryShareForAQuit`, `--do-not-wait`. In the seconds after a share's point of no return the quit does not take it back or wait: the next opening finishes it, and the question keeps the sentence it had (nobody has ruled words for those seconds).
- **Later tries** (ruling 197): `PlanShareLaterTries`, before each of `PlanShareWatcher`'s rounds. A year still due is not looked at.
- **Never proved within a minute** (ruling 204): `share_plan.py` raises `NotProved` and puts it back; `closing` therefore always means proved. The before file is not marked `cancelled`, so the Planning tab says `putBackAfterStopping`.
- **Two or more kinds of work** (ruling 207, page ten 3a): a row for each, in the alert's accessory view (`FactsQuestionFacts`). Chosen by the writer: several of ONE kind (two shares) is one kind, and keeps the one-thing form; the trail now names every kind.
- **Help** (4a, 5a): `share-plan.md`, `quitting.md`. "Check that this computer is online…" is quoted through its `{{say:}}` token, because Help's own check refuses a retyped sentence. Two sentences of `quitting.md` that said a deploy hides a preview were taken out; no words were ruled for the rows.
- HIG: Alerts, as read live for page ten the same day.

## After the review (2026-12-23, started 21:10, hard stop 22:40)

Review: `vm-tools/briefs/2026-12-23-night-review-992-1087.md`.

- M1: `isPastTakingBack` also reads the year's `.before`, but only while the run is a putting back or has printed `sending`: before that the file may be an earlier share's.
- M2 and its #1087 twin: `PlanShareRunner.lookAgain`, called by the share bar when `triesEnded` or `noticesCleared` moves. The ended run's exit code is forgotten as the sheet closes, or it would say "Something went wrong" on its way out. Try Again is grey through `aLaterTryHasTheCourse`.
- L2: `FailureExplainer` lifts `putBackAfterStopping`. L3: with the website builder in trouble the sheet leaves out the Cloudflare line and shows `BuilderTroubleView` under the notice. L4: `ScriptRunner.isRecordedOnlyIfItSucceeds`. L5: the untrue sentence is out of `quitting.md`.
- Left: L1 (what a quit says of a try nobody asked for: no words, and Russell's question).

## What Windows must copy (4b-2)

Nothing in `windows-app/` was changed. The contract merges as one tree, so Windows' own tests go red until the first item is done.

1. `StopQuestions.ShareMessage` becomes `stopQuestions.questions.share.message`; add `messageForOtherPlanWork` for Stop Sharing and Change Password. `messageOnceAllOrNothing` is gone (the comment in `StopQuestions.cs` names it).
2. `deploy.ps1 <CODE> -Plans`, when it is built: `--put-back`, `--cancelled` and `--do-not-wait`, passed on to `share_plan.py`; it asks for no password, and refuses them with a flag that shares or stops. After a share that failed, save a newly typed password only when the marker changed and `plans-<year>.before` is not at `sending`.
3. The whole process tree must be ended before `--put-back` starts, and `--put-back` must run outside that tree: on Windows `share_plan.py` reads Windows' own process list and ends what outlived that (a share whose app was itself ended, or `wrangler` once its parent has gone).
4. `planPutBackCases`, `barCases` with `before`, `stopPutsBack.steps`, `phases` and `outcomes`, and the thirteen new `words`.
5. The sheet: `statusLines`, Cancel grey (`cancelIsGrey`), the question closing at `tooLateToCancel`, the sheet closing by itself, and the not-put-back words with Windows' own order of buttons (page seven, drawing e3: Try Again, then Done).
6. **Quit, now** (Windows deploys, previews and copies already): `quittingWhileWorkIsUnderWay.whileUnitPlansAreShared` → `words.severalThingsTitle`, `severalThingsMessage`, `rows`, `howItIsAssembled`, 18 `cases` (`expectRows`, `given.sharesPastTakingBack`, `given.assistantsBeingSetUp`); `whatCountsAsUnderWay` and `whileAnAssistantIsSetUp.how`. It needs each section's and course's name, where `QuitConfirmation.cs` has counts. Page ten's drawing: Quit Anyway, then Cancel, a colon after each label. The trail names every kind.
7. **Quit, with sharing:** `shareMessage`; Quit Anyway ends the process tree, then `-PutBack -Cancelled -DoNotWait`, before the app closes; never at a sign-out.
8. `stopPutsBack.laterTries` (5 cases): at the folder's opening and every three minutes, before each look; the bar greyed for that course meanwhile.
9. `share_plan.py` (ruling 204) and `test_share_plan.py` come across unchanged; `refusals.notAnsweringYet` is now `words.putBackAfterStopping`, printed after the putting back. A failed share whose `.before` still says `sending` shows the not-put-back words in its dialog.
10. **From the review.** "Past taking back" is the printed step OR the file's phase `closing`, the file counting only while something is put back or after `sending`. An open dialog follows a later try and a look: it reads the file and the marker again, and closes by itself once nothing is left to tell, without showing a failure as it goes; its Try Again is grey while a later try has the course. The failure explainer lifts `words.putBackAfterStopping`. When the website builder could not be used, the not-put-back dialog leaves out `notPutBackAdvice` and shows the builder's own words. A later try after a failed one is recorded only if it succeeds. In `quitting.md` one untrue sentence is gone (shared Help).
11. Tests to mirror: `PlanSharePutBackTests` (the last section, "what is still true", for item 10), `QuitConfirmationTests` (`testSharingUnitPlansIsAskedAboutInTheContractsWords`, `testTheAlertHoldsARowForEachThing`).

**The invariant.** Quitting or cancelling while plans work runs tells the teacher only what will really happen to each thing they started: a share that can still be taken back is taken back, one that cannot is finished the next time Plantoir opens, and work Plantoir began by itself is never asked about.

# Quit and Cancel while unit plans are shared (#992, #1153)

Started 2026-12-24, 07:27; hard stop 09:27. Rulings 209.11, 209.12, 209.13, 209.24G, 209.24I and 211.2. Branch `issue/992-quit-and-cancel`, from `int/71-twelfth-window`.

HIG, read 2026-12-24. Alerts: "Use alerts sparingly"; "Always use "Cancel" to title a button that cancels the alert's action". Sheets: "The Cancel (or Close) button dismisses a sheet without saving any changes". The Launching page says nothing of quitting with work under way.

## What changed

- **Two or more kinds** are a row each at every moment. The joined title and "part way shared" are gone (`rejected`).
- **A share alone past its point of no return** has `shareMessagePastTakingBack`.
- **A later try** carries a mark from its start (`isALaterTry`), so a quit does not ask about it, list it, wait for it or record it. Only `Kinds.now()` leaves it out: `UpdateGate` reads all the publishes, so an update still waits for it, as before.
- **Try Again** is the teacher's own press, and is asked about as a share.
- **Cancel** asks by the choice the sheet shows now (`stopQuestions.planWork`). The panel sets the question as Cancel is pressed, because the sheet can go on from a Change Password to Share Again without closing.
- **A program of the run that would not end** has its own sentence: in the dialog on Windows (`stopPutsBack.windowsWording.stillInUse`), and since ruling 217.9 in the sheet on a Mac (`macWording.stillInUse`, `217-d-still-in-use.md`). It says "It tries again by itself", so `notPutBackKeepsTrying` is not said after it. The share bar is unchanged.

## Windows

Written, not built. Classes to run: `QuitConfirmationTests`, `StopQuestionsContractTests`, `PlanShareRunnerTests`, `PlanShareDialogStepTests`, `PlanSharePutBackTests`, `PlanShareWindowContractTests`, `StoppedSharesOwedTests`, `MachineWordContractTests`, `PlanAddressLookTests`, `FolderRenameCloseTests`, `StartOfYearCloseTests`, and the updater's. No window test class was added.

## For the Help integrator

`help/pages/quitting.md` is written here, and `help/v2-text` rewrites the same page. Keep these:

- Under "What the question says" (ruling 209.24G, word for word): "When more than one thing is running, the question lists each one, and what happens to it if you quit."
- In the unit plans' list, in place of `help/v2-text`'s "Near the end of a share, it says that the plans could be part way shared.", which is no longer true: "Near the end of a share, the message is different:" and then `{{say:shared-rules#quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words.shareMessagePastTakingBack}}`.
- In `help/v2-text`'s list of rows, after the row for unit plans being shared: "Near the end of a share: {{say:shared-rules#quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words.rows.shares.ifYouQuitPastTakingBack}}".
- Under "When Plantoir does not ask": "Plantoir also does not ask while it is putting a stopped share of unit plans back by itself. It quits, and finishes putting the plans back the next time it opens."

`share-plan.md` there is right as it is about Cancel.

## Set aside

- Two shares at a quit, only one of them past taking back: the shared row says the sentence for the one past it.
- Replace and Restore are listed as "Saving a copy of ICS3U" (review L2): the contract has no words for either.
- On the Mac, a program of the share still in the way has no sentence of its own: the sheet leaves the Cloudflare advice out and says that Plantoir tries again. (Built since: ruling 217.9, `217-d-still-in-use.md`.)

## Fix round (review M1), 2026-12-24, 08:15; hard stop 09:05

`share_plan.py` says `cause:stillInUse` on `PLANTOIR_PLAN_PUT_BACK:` when a program of the stopped share would not end, or what runs could not be read, and leaves the Cloudflare advice out of its printed words. Windows then says the ruled sentence after Try Again too. The Mac had the same hole, and now leaves the untrue advice out.

## Run

2026-12-24, 08:08 to 08:11, through `xlock.sh`: six breaks at once, each caught (four classes, 25 failures), then twelve classes green (278 tests, 23 opt-in key tests skipped). The base did not compile for tests (`TodaysClassOnTheFrontPageUITests`), so tree thirteen's own fix, f7ff90dc0, is picked here.

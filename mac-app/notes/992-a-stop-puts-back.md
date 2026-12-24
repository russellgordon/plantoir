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

## Not built here

1. **Nothing makes the later tries yet**: not at the working folder's next opening, and not every few minutes. Until then the notice's "tries again every few minutes" is not true, so this piece must not ship without the retry of `issue/1087-still-open-notice` calling the seam.
2. **Quit (choice 5).** The quit question still says what it said, and Quit Anyway does not put back first. The words are in the contract (`words.quitDuringShareMessage`), and so is the flag (`--do-not-wait`).

## What Windows must copy (4b-2)

Nothing in `windows-app/` was changed. The contract merges as one tree, so Windows' own tests go red until the first item is done.

1. `StopQuestions.ShareMessage` becomes `stopQuestions.questions.share.message`; add `messageForOtherPlanWork` for Stop Sharing and Change Password. `messageOnceAllOrNothing` is gone (the comment in `StopQuestions.cs` names it).
2. `deploy.ps1 <CODE> -Plans`, when it is built: `--put-back`, `--cancelled` and `--do-not-wait`, passed on to `share_plan.py`; it asks for no password, and refuses them with a flag that shares or stops. After a share that failed, save a newly typed password only when the marker changed and `plans-<year>.before` is not at `sending`.
3. The whole process tree must be ended before `--put-back` starts, and `--put-back` must run outside that tree: `share_plan.py` ends leftovers only where there is a `/proc`.
4. `planPutBackCases`, `barCases` with `before`, `stopPutsBack.steps`, `phases` and `outcomes`, and the thirteen new `words`.
5. The sheet: `statusLines`, Cancel grey (`cancelIsGrey`), the question closing at `tooLateToCancel`, the sheet closing by itself, and the not-put-back words with Windows' own order of buttons (page seven, drawing e3: Try Again, then Done).

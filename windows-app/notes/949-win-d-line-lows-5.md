# 949 Windows D line lows, part 5 (wdlows5, branch issue/949-d-line-lows-5, base 14e36f706)

Started 22:18; hard stop 00:48. VM A.

- D5b LOW 1: DONE. `MainWindow.EditMenu.cs` counts coming to the front only when `Activated` is not `Deactivated`; the menu is still judged again on both.
- D5b LOW 2: DONE. A last `catch (Exception)` in `UndoRedoHostAsking.Ask`: one diagnostic line with the exception's type only.
- D5b LOW 3: DONE, and THE HANG EXPLAINED. It was a defect of the tried prune, not of the test. The prune ran when an ANSWER landed, and dropped every other state's `_asked` mark. In `ALateAnswerForAnotherStateChangesNothing` the late answer for the earlier list state forgot the asking about the state offered now, so the next judging asked the host again; that third reading was held by the test's host, and `HostAnswered` waited for it for ever. In the app each such judging would have been one more host request. Now only the refresh that is kept prunes (`RefreshKept(now)`, inside the menu's lock), and only earlier states of the offered Redo's OWN list; another list's answer stays, so at most one is kept for each list. Test `ALateAnswerForAnEarlierStateDoesNotAskAboutTheOneOfferedAgain` pins it. This was reasoned from the code, not seen by running the old attempt again (it was never pushed).
- D4c3 LOW 1 (one-read read-back): DONE. `IUndoWebsiteHost.ReadBack` / `ReadBackAsync` return `UndoWebsiteReadBack` (what is live, and whether it carries the one page's message) out of one read, and replace `OnePageLive`. The watcher notes a read-back that failed. The settling keeps the read-back as the site's reading, so the read-ahead does not read a second time without the message. Netlify is still never asked for a message.
- Fix D LOW 1: DONE. A step left in flight because an old page is only in the held place says how many files it put back, with the existing "finishing a folder deploy's move" line; nothing at the next start, when there is nothing to put back. LOW 2: DONE, in the same test (the refusal, the folder it names, the trail count).
- Fix C LOW 1: DONE. A settle refused at the rename into the held place names the held file, so the program holding it is looked up. LOW 4: DONE, must-fail row 9.
- Fix C LOW 2 (two true trail lines for each refused choosing): left, for the director to accept or fold. LOW 3 (the other item's action named): NOT BUILT, it changes what an alert says; parked.
- D3b LOW 1: DONE. The menu's move reads every cut-off website step ahead of the lock. LOW 2: DONE. A step left for a file in use waits on the schedule though the host answered. LOW 4: DONE. An unforeseen failure of the settling goes on the schedule. The Mac still has LOW 1 and LOW 2 as they were (issue owed).
- D3b LOW 3 (one click refused while a settling holds its leases): NOT DONE. It needs a choice about whose leases count, or the settling started after the move; not a small change.
- D3b LOW 5: the third-deploy and site-gone rows DONE (they pass on the code as it was). NOT DONE: a test of the `Begin` trigger, and moving the other deploy classes into `SharedActivityState`.
- D4a1 L2: DONE. A held-place file in use is "in use", and a file that cannot be read is "cannot tell" (new `Holding.NotRead`), in the move's judging and in recovery's file by file; neither clears the list.
- D4a1 L3 (a file in the held place described as "one of the website's files"): NOT BUILT, it is a question of words; parked.
- Row 2 of `vm-tools/guest/949-e3g2-mustfail.json`: rewritten as briefed.
- Must-fail rows: `vm-tools/guest/949-wdlows5-mustfail.json`, not run by this writer.
- One VM test run stuck at "Determining projects to restore" (22:28, no test had started); ended by process id and run again. Cause not looked for.

# A3: Windows tests that were missing or unsteady (#1134, #1135, #1150, #770)

Branch `issue/a3-win-tests`, from `int/74-fifteenth-window` d795897f6. Written, not built. Started 10:09 on 2026-12-24.

**#1134. Invariant: the "asked about classes" line is written only once the hide is known, and a hide that failed reads "cancelled".** The choice of line is now `ClassesDatedLater.LineWhenTheHideFailed` in Core; `SectionDetailView.xaml.cs` calls it in `AskAboutClassesDatedLaterAsync` (one condition and one line there; nothing else in that file, and no change in what the app does). Tests, both in `ClassesDatedLaterAtDeployTests`:
- `AHideThatFailedIsWrittenAsCancelled`: real pages on the disk, one of two left published, then both hidden, then no answer.
- `TheAnswerIsWrittenOnceTheHideIsKnown`: the window's order, read from its source, as the Mac's test does.

**#1135. Invariant: a link that leads nowhere counts as inside the working folder, at the place itself or above it.** `UndoLeavingPlaceNamedTests.ALinkThatLeadsNowhereCountsAsInside`, with a junction, so it runs in the VMs too. The same link is outside while its folder is there. Test only; no link code added.

**#1150. Invariant: the Account ID's box is told of an Undo of the ID, once, and of no other Undo.** A fault of the TEST, not of the Settings box, by reading (not seen in a run):
- The listener was added under xUnit's own context. After an `await` the test may go on elsewhere; `ListenersOnTheirThreads.Raise` then POSTS the notice, and the count was read before it came.
- `UndoEveryWindowShowsItTests.TheSettingsNoticeReachesEachListenerOnItsOwnThread` already proves the posting, so no second proof was written.
- Commit 19cd9ad65 (after the red run) cured three other tests of the same shape with `ListeningFromNoThread`, and missed this one. It now uses it: the notice is heard before `Undo()` returns. The brief asked for a wait on a completion; this is better here, because the test also asserts that NO notice came (0), which a posted notice could slip past.
- The same shape elsewhere: every test that listens to one of the seven `ListenersOnTheirThreads` events was read. The others either listen from no thread, or count before any `await`.

**#770. Invariant: a key pressed under a confirmation opens nothing.** Items 2 and 3 were done before. Item 1's test already closes the second window only once it shows its courses (0fc153803); nothing changed here. Owed: ten runs on one VM. Ten green closes it. A red saying "the second window would not close" means the likely cause was not the cause: report it, do not retry it away.

## For the clerk

Unit: ClassesDatedLaterAtDeployTests, UndoLeavingPlaceNamedTests, UndoSettingsStepTests (twenty times), UndoEveryWindowShowsItTests.

Window (a VM, never the physical PC, nothing else running): AcceleratorUnderDialogUiTests (ten times), LaterClassesAtDeployUiTests (once; the app's code beside the question changed).

Must-fail rows 1 to 7: `vm-tools/guest/a3-win-mustfail.json`.

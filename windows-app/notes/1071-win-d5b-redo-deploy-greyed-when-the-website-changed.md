# #1071 D5b (Windows): Redo Deploy is greyed when the website was changed after the Undo

Copies the Mac's D7 (`1071-d7-redo-greyed-when-changed.md`). Base D5a2's head 005ff39a9. Started 22:13, hard stop 23:53.

## What landed
- `Plantoir.Core/Undo/UndoRedoChangedSince.cs` (new): `UndoRedoAsked` (list folder, step seq, list state), `UndoRedoHostAnswer`, `UndoRedoChangedSince` (candidate, ask, reason from the host, applied) and `UndoRedoHostAsking`, the owner of the kept answers and the askings.
- The host is read only through `UndoMovePlaces.ReadAheadAsync` and each leg judged by `UndoDeployStep.RedoVerdictOf`, the move's own reading and verdict; the line is `GreyedReason(..., ChangedAfterTheUndo: true)`, the contract's `redoGreyedChangedSince` by its key. A leg the host did not answer for (`CannotTell`) is offered. `stoodIn` is passed null: D4c2 passes it.
- List state: Windows' fold has no newest position. The key uses what the fold gives: `UndoFolded.Highest` (the highest seq in any line) and `UndoFolded.Lines` (the count of lines); any line written changes the count.
- `EditUndoMenu.Refresh`: the judging is unchanged and never waits for the host. After it, when Redo is enabled, the Redo offered is read (thread pool, no lock) and, if it is a deploy with a web-host leg and the same seq, its kept answer is applied; then, if not asked yet, the asking starts on the thread pool. When an answer lands that is new, newest for its key, and for the Redo still judged, the menu refreshes and raises `JudgedAgainByTheHost`; the window draws on its own thread.
- Asked once per key; `NoteCameToTheFront` (the window's `Activated`, the Mac's `didBecomeActive`) makes the next kept refresh forget every asking, so each Redo is asked again. An older asking landing after a newer one is dropped; the same answer again changes nothing (no refresh loop).
- The askings are owned: each is kept by number until it ends and removes itself (a finished one is never kept, by construction, even if it ends before it is recorded); every failure the asking can meet (list, file, network) is no answer, so Redo stays offered. `HostAnswered()` lets a test wait without a clock.
- The assistant window's judging (`ForFolder`) shares the same `UndoRedoHostAsking`, so its Redo is greyed alike.
- Under the test host the app's menu asks no host (`ForTheApp`: `asksTheHostForRedo: !UndoDeployFacts.IsTheTestHost`); a menu with no host given asks none.
- Thread-safety: no new static; one lock per object, never held across an await.

## Flaky test, first commit
`UndoDeployGreyedTests.TheFactsAreReadOffTheUiThread` now starts the refresh on `OneThreadContext`, a stand-in window thread the test owns (not a pool thread), and asserts no fact was read on that thread. Under xUnit the pool may reuse the test body's thread, which made "not the caller's thread" unsound; a dedicated thread cannot be a pool thread.

## Interface
Nothing drawn new: the reason rides D5a2's `EditMenuItemShown.LineUnder`. Apple's HIG, Menus (read for this piece; paraphrased): an item that cannot be used now stays in the menu, dimmed, rather than being removed or refusing when chosen. Redo Deploy stays titled and is dimmed with its line.

## Refresh points
Unchanged from D5a: activated, folder or state changed, a lock given back, the network change. Activation now also notes "came to the front". The host is never asked when the menu opens and never on a timer.

## Set aside (the Mac's)
- The website changed between the host's answer and the Redo: refused when chosen; the trail's `undo or redo refused` line.
- Plantoir stays in front while the website is changed elsewhere: Redo offered, refused when chosen; the same line.

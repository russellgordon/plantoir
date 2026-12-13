# #1077: a waiting take of the Undo lock is not refused at once (Windows)

Invariant: a take of the Undo lock that may wait is never answered "busy" before its wait is over; a take that may not wait (a shadow try-once) is answered at once, as before.

## Premise (read on origin/dev 3b31a91e7)

- `Plantoir.Core/Undo/UndoLock.cs`, `Take`: one `LockFileEx(LOCKFILE_EXCLUSIVE_LOCK)` on an overlapped handle. A FALSE return with `ERROR_LOCK_VIOLATION` (33) was mapped straight to `LockBusy` "The list is busy.", on the reading that only a try-once (`LOCKFILE_FAIL_IMMEDIATELY`) can get 33.
- The PC failures (`runs/pc-d12-int6.pc.txt`, `pc-d12-int7`, `pc-d12-int8`) say "the waiter was answered without being queued: The list is busy." In the test, `whenQueued` runs before `AwaitTheGrant`, and the only other "busy" throw is after it; so the waiter's `LockFileEx`, WITHOUT `LOCKFILE_FAIL_IMMEDIATELY`, returned FALSE with 33 at once. The issue's cause holds: the early answer is that call, error 33, not a timing fault in the test. Why the system answers so (a filter driver, Defender or the OneDrive cloud filter, holding the file a moment) is not proven, and the fix does not depend on it.
- The Mac (`mac-app/QuartzTeachers/Models/Undo/UndoLock.swift`, `blockUntilGranted`): a waiting take is a blocking `flock(LOCK_EX)` on a thread of its own, and an `EINTR` is asked again at once, never answered as a refusal. "Wait" there means: not refused until the deadline in `waitForGrant(until:)`.

## Change

`Take` asks again while it may wait: a request refused at once with 33, when the take is not a try-once and its wait (a `Stopwatch` from the take's start) has not run out, is re-issued (`Thread.Yield`, then `LockFileEx` again with the event reset). No fixed sleep: the re-issued request is normally queued by the system and then waits on the grant's own event for what is LEFT of the wait (`AwaitTheGrant` with `wait - elapsed`). A take refused at once until its wait runs out is answered busy then, and in shadow notes that its wait ran out. A try-once is still refused on its one request. As the mac's EINTR loop, it is a re-request, not a poll on a timer.

Test seam: `Take(..., refuseAtOnce: Func<int, bool>)`, given the request's number, answers that request as the PC's fault did (33, without asking the system). Tests only.

No contract change: `undo.rule.oneLock` ("LockFileEx on undo\.lock without LOCKFILE_FAIL_IMMEDIATELY", 2 s live, 50 ms in shadow) still says what Windows does.

## Tests (UndoLockTests)

Tests-first commit 5361cd61a (the seam, behaviour unchanged). Red there, by design:
- `AWaitingTakeRefusedAtOnceAsksAgainAndIsWokenByTheRelease`: first request refused at once; must be queued and woken by the release. Red: "the refused-at-once take was answered without asking again: The list is busy."
- `AWaitingTakeRefusedAtOnceEveryTimeIsBusyOnlyAfterItsWait`: every request refused; busy no sooner than its 300 ms wait. Red: refused after about 0 ms.
- `ATryOnceRefusedAtOnceIsNotAskedAgain`: guard, green before and after: a try-once makes exactly one request.

## Set aside

- A request that IS queued and then completes with an error (the event fires, `GetOverlappedResult` FALSE) is still answered busy at once, as before. Not seen on any machine; a teacher would reach it only through the same unknown filter fault, and would see "busy" during an Undo or an edit rather than a short wait. Nothing built for it.
- A filter that refuses every request for the whole wait makes the take re-ask continuously (yielding the thread between asks) for up to 2 seconds live; the CPU is busy for that time. Not seen; nothing built.

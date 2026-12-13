# #912 n9w: closing the last window waits for the whole of Go and for the assistant's run, asking nothing (Windows)

Branch `issue/912-n9w-quit-waits-for-the-whole-of-go`, from `origin/day13/integration-14` aaf3f727b (dev with the Mac's n2c and n1a); `origin/dev` merged (nothing new). Round 7 Q8 (Russell, 2026-12-12): "Quit waits for the whole of Go, the copy included, asking nothing. (The "still saving a copy" question on Quit goes for Go and for the assistant's run.)"

## Invariant

On Windows, closing the last window while the Get Ready sheet's Go or the built-in assistant's `prepare_for_start_of_year` is under way, at any moment of it, its copy included, asks nothing and waits until it has ended, then closes.

## Premise check (at aaf3f727b)

- **False for Go: Windows never asked during Go's copy.** The quit question counts only the window's own zips (`SidebarPane.CopiesBeingSaved`, `_zipping`: Back Up Now, the one-section restore, the whole-course restore's archive). Go's copy is `CourseArchiver.BackUpCourse` inside `AssistWorkspace.PrepareForStartOfYear`, under no `_zipping` mark, and the sheet's `StartOfYearGoing.Begin()` already sits before the copy (`StartOfYearDialog.cs`, before `Task.Run(GoAndSayWhereItStopped…)`). So during Go's copy the close already asked nothing and waited (#912 C). Pinned by a guard test so it stays so.
- **True for the assistant:** the built-in assistant drives `plantoir-mcp` over stdio (`Services/McpClient.cs`); its `prepare_for_start_of_year` was not marked at all, so a close during it neither asked (its copy is a `WorkLease.Copying` lease, not a `_zipping` mark) nor waited. Now `McpClient.CallTool` holds `StartOfYearGoing.BeginForTool(name)` for the whole call: from before it is sent (so before its copy) until its answer is back (write and trail line done; the tool rebuilds no preview, so the span ends where the Mac's eve-B ends it). The plan tool is not marked.
- An outside assistant (Claude Code driving its own `plantoir-mcp`) is another process: never asked about and not waited for (`quittingWhileWorkIsUnderWay.whatIsNeverAskedAbout`), unchanged.
- Windows ending the session: unchanged (no wait).
- Contract: the Mac's n2c changed one sentence of `whatCountsAsUnderWay`, no case or key; nothing on Windows was red for it, and nothing here touches `contracts/`.

## Other actions that still use "A copy of a course is still being saved" (unchanged)

Back Up Now; the one-section restore's copy; the whole-course restore's archive (the three `_zipping` marks in `SidebarPane.xaml.cs`).

## HIG

Nothing a person sees changes on Windows (Go's question was never shown; the assistant's close now waits instead of closing). No HIG page applies; no control added.

## Tests

`StartOfYearCloseTests`: `TheAssistantsRunIsMarkedForExactlyItsCall` (red), `TheBuiltInAssistantsCallIsMarkedFromBeforeItIsSent` (red), `ARunsOwnCopyIsNeverCountedByTheQuitQuestion` (guard, green). No new UI test: the Go hold already proves the wait (`StartOfYearCloseUiTests`), and the assistant's run needs a model to drive it; its marking is proved at the call.

## Runs

See the hand-back (tests-first a0366dac6; head).

## Must-fail lines

`vm-tools/guest/912-n9w-mustfail.json`, 4 rows (Go's copy counted again; the assistant's run unmarked; the call not marked; the wait skipped); every `find` occurs once. None run by the writer.

## Set aside

- The built-in assistant's call sent in the instant after a close has gone ahead but before its wait begins: it could run after the window decided not to wait (the same case #912 C and the Mac's eve-B set aside).

## Parked

None.

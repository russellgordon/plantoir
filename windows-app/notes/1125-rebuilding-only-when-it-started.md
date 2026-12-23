# #1125: "rebuilding" is said only of a preview that started (Windows)

`rebuild_preview` is answered "rebuilding" when `RebuildPreviewFor` returns null.
Null now means one thing: a build is under way. In `RunTheAutomatedStart` it is
answered after `_previewRunner.Run`, from `LaunchProblem`, or when the press met
this window's own start. Every other way out answers a refusal: its own sentence
where the window has one, otherwise `previewDidNotBuild` (the Mac's answer in
#1033), from the `finally`. The same holds for the ways out of
`RebuildPreviewAsync` and `RebuildPreviewFor` (the window replaced or closing, the
folder still getting ready, an exception).

The answer now also waits for `WaitForStopsToFinish` (at most 20 seconds), since
a start parked there may still start nothing.

Proven in the window: a run that cannot start (`RebuildPreviewThatStartsNothingUiTests`).
Not reachable by a UI test: a request during the window's own stop (Rebuild Preview
is greyed then; only the assistant can ask), tested at the answer it is given; an
exception during the start (nothing in it is known to throw), held by a source test.

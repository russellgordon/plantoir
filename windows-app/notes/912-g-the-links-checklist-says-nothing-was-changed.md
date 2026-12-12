# #912 G (Windows): the links checklist says "Nothing was changed:" when its safety copy fails

## Base

`origin/day12/integration-7` at 7ef5a6525 (holds pm-1 and #912 C, E, F; `dev` not yet fast-forwarded, per the director). Branch `issue/912-G-the-links-checklist-says-nothing-was-changed`.

## Russell's words

Round 9: "both Mac and Windows save a safety copy before Publish changes any pages; when it cannot be saved the checklist shows "Nothing was changed:" with the reason and what to do. The Mac gains the copy (new Mac piece); Windows gains the refusal." Settled for the unreadable file by the morning ruling "The could not be read safety-copy message, final": G shows "Nothing was changed: " followed by whatever the shared sentence says (pm-1's two paragraphs).

## Built

- `AssistWorkspace.PublishAndRemember`: the safety copy sits in a `try`. An `AssistRefusal` passes through unchanged; any other exception becomes `AssistRefusal(NothingWasChangedForACopy(error))`. Nothing else in the press moved: the copy still comes before the Undo recording, the plan and the step, so a refusal writes no page, record or Undo step.
- `AssistWorkspace.Menu.cs`: `NothingWasChanged(string sentence)` beside the existing `NothingWasChanged(Exception)`, which now calls it, so the prefix is written once. `NothingWasChangedForACopy(error)`: a `SharedMediaProblem`'s own `Message` (built only from `backups.sharedMedia.wording`), else `SharedMediaWording.CouldNotSave`.
- `PublishAndRemember`'s `<exception>` comment names the copy's refusal.
- Unchanged: the dialog (`LinksChecklistDialog` already catches `AssistRefusal` and returns `ForTheTeacher`), the trail line "assistant could not back up the course: ..." (written in `AssistantBackup` before it rethrows), and `BackUpOnceForThisConversationHeld` (a failed copy is never remembered, so the next Publish copies again). Nothing under `contracts/` or `mac-app/`.

## Tests first, red

Commit 0d73d0e14, `Plantoir.Tests/LinksChecklistRefusedCopyTests.cs`. Expected text is read from the contract keys (`couldNotSave`, `mediaUnreadable`), never copied.
1. `APublishWhoseCopyIsRefusedSaysNothingWasChanged`: red on the base (the store's `SharedMediaProblem` escapes).
2. `NothingIsWrittenWhenTheCopyIsRefused`: guard for the writing half (green on the base: the copy already came first).
3. `AnUnrecognisedFailureSaysTheStoresPlainSentence`: red. The store turns every error inside its copy into its own `CouldNotSave`, so the test reaches `PublishAndRemember` another real way: the store seam's factory throws `InvalidOperationException("raw words")`, which `CourseArchiver.BackUpCourse` calls outside the store's catch.
4. `ThePublishAfterARefusedCopyCopiesAgain`: guard.
5. `TheChecklistShowsTheRefusal`: guard (source read of `LinksChecklistDialog.cs`).
6. `AnUnreadablePictureSaysTheSharedSentenceWithItsBlankLine` (the rider): a Media picture held with `FileShare.None`; the refusal is "Nothing was changed: " + `mediaUnreadable` filled with `Media/graph.png`, blank line kept. Red on the base.

## Runs

VM A, after `912-w8a-full-fetch.ps1`, class script `vm-tools/guest/912-g-classes.ps1` (the 12 named classes plus every class in the 84 source-scan files, 104 class names). On the tests-first commit 0d73d0e14, `LinksChecklistRefusedCopyTests`: 3 of 6 failed (tests 1, 3, 6, the red ones), 3 passed. At the head: 1256 of 1257 passed; the one failure is `LauncherRulesContractTests.TheContractCasesPassAgainstTheLaunchers`, "the launcher rules runner did not finish within 300 s" (a timeout of the launcher runner under the VM's load; this piece touches no launcher, script or contract), explained and unrelated.

## Must-fail rows

`vm-tools/guest/912-g-mustfail.json`, ASCII, each `old` found exactly once at the head (counts 1, 1, 1). Not run by the writer.
- R1 (try removed): tests 1 and 3 red.
- R2 (unrecognised failure says `error.Message`): test 3 red.
- R3 (prefix dropped for a store problem): test 1 red.

## HIG

- Apple HIG, Alerts (read live): "If you need to add an informative message, keep it as short as possible, using complete sentences, sentence-style capitalization, and appropriate punctuation."
- Microsoft Learn, Dialog controls (read live): "Clearly identify the issue or the user's objective in the first line of the dialog's text."
Nothing new is drawn; the refusal is shown by the caller's existing dialog.

## For documentation 12

The links checklist's Publish refuses with "Nothing was changed: " and the safety copy's own sentence (or `couldNotSave`) when its copy cannot be saved, writing nothing.

## For the Mac piece

The Mac's links checklist gains the safety copy (pm-8) and then this same refusal: "Nothing was changed: " + the store's sentence, `couldNotSave` for any other cause.

## Set aside

- The trail line says "assistant" when the teacher pressed Publish (predates #912).
- Publish runs with the window free and no sign that it is working (W13b review).
- A copy that fails part way on a course whose Media is very large leaves the teacher waiting before the refusal shows; how a teacher reaches it: Publish on a course with many pictures and a full disk; what goes wrong: a long wait, then the refusal, with no sign of progress meanwhile.

## Parked

None.

## Self-check

1. Tests-first commit 0d73d0e14 built in VM A after the full fetch, before push. 2. No system words can reach the refusal (test 3, and R2 proves it). 3. `git diff --stat` on `mac-app/` and `contracts/` empty. 4. Must-fail rows ASCII, each `old` once. 5. Edge cases only in "Set aside".

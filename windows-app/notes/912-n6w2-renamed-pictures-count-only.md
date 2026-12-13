# #912 night2-6w: the record line for pictures renamed on a restore gives a count, no names

## The one invariant
The activity record line a Windows restore writes when it renamed pictures names no picture: it gives how many, in Russell's words; nothing else about the restore changes.

## Russell's words (2026-12-12 pm round 7 Q5)
- Two or more: "renamed 2 pictures whose names Windows does not allow while restoring ICS3U; the pages that show them were changed to match".
- One: "renamed 1 picture whose name Windows does not allow while restoring ICS3U; the pages that show it were changed to match". His words for one stop at "allow…"; "show it" completes the ellipsis in the singular ("them" would be wrong English for one picture). Not a question.

## What changed
- `PictureNamesWindowsAllows.RenamedLine`: a count, two forms (one, many). Nothing else in the restore changed (renaming, link rewriting, when the line is written).
- What counts: one per entry in `_renames`, which holds renamed FILES and renamed FOLDERS inside Media (`partIsFolder`, line 175). A renamed folder counts as one; the line still says "pictures" (his words, which name no folder).
- `contracts/shared-rules.json` → `activityTrail.mustRecord`, "pictures renamed for Windows": `carries` (a count, never which), `line` (both forms), `why` (names off the record: a picture can be named after a student and the record goes with problem reports; as #785's amendment 5 did for "backup Media not found"). `appliesOn: windows` unchanged; the Mac records no such event.
- No interface change: the line goes only to the activity record, so no HIG page applies.

## Tests (tests-first commit 62c20dcee)
`PictureNamesWindowsAllowsTests`: `TwoRenamedPicturesWriteTheCountLine`, `OneRenamedPictureWritesTheOnePictureLine`, `TheRecordLineNamesNoPicture` (each red at the tests-first commit: the old line lists names and has no count). `OneActivityRecordLineNamesTheRenaming` (pinned the names) is replaced by them. The two "no line" tests now look for the part every form holds ("Windows does not allow while restoring"), so they cannot pass for want of the old wording.

## Must-fail
`vm-tools/guest/912-n6w2-mustfail.json`: 3 rows (a name back in the line; count off by one; "pictures" for one).

## Set aside
none

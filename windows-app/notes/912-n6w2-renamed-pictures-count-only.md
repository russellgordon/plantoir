# #912 night2-6w: the record line for pictures renamed on a restore gives a count, no names

## The one invariant
The activity record line a Windows restore writes when it renamed pictures names no picture: it gives how many, in Russell's words; nothing else about the restore changes.

## Russell's words (2026-12-12 pm round 7 Q5)
- Two or more: "renamed 2 pictures whose names Windows does not allow while restoring ICS3U; the pages that show them were changed to match".
- One: "renamed 1 picture whose name Windows does not allow while restoring ICS3U; the pages that show it were changed to match". His words for one stop at "allow…"; "show it" completes the ellipsis in the singular ("them" would be wrong English for one picture). Not a question.

## What changed
- `PictureNamesWindowsAllows.RenamedLine`: a count, two forms (one, many). Nothing else in the restore changed (renaming, link rewriting, when the line is written).
- What counts (fix round, review LOW 1): pictures whose landed path differs from the backup's, `_picturesMoved`, filled in `Landed` for files only: a picture renamed, or a picture inside a renamed folder, each once (keyed by course folder and backup path). A folder itself is never counted, since his words name pictures only: a renamed folder "unit: 2" holding three pictures Windows allows says "renamed 3 pictures …". `_renames` still drives the link rewriting. A restore whose only rename is a folder holding no picture writes no line (no picture moved; a "renamed 0 pictures" line would be false).
- `contracts/shared-rules.json` → `activityTrail.mustRecord`, "pictures renamed for Windows": `carries` (a count, never which), `line` (both forms), `why` (names off the record: a picture can be named after a student and the record goes with problem reports; as #785's amendment 5 did for "backup Media not found"). `appliesOn: windows` unchanged; the Mac records no such event.
- No interface change: the line goes only to the activity record, so no HIG page applies.

## Tests (tests-first commit 62c20dcee)
`PictureNamesWindowsAllowsTests`: `TwoRenamedPicturesWriteTheCountLine`, `OneRenamedPictureWritesTheOnePictureLine`, `TheRecordLineNamesNoPicture` (each red at the tests-first commit: the old line lists names and has no count). `OneActivityRecordLineNamesTheRenaming` (pinned the names) is replaced by them. The two "no line" tests now look for the part every form holds ("Windows does not allow while restoring"), so they cannot pass for want of the old wording.

## Must-fail
`vm-tools/guest/912-n6w2-mustfail.json`: 4 rows (a name back in the line; count off by one, its `find` moved to `_picturesMoved.Count`; "pictures" for one; a folder counted instead of its pictures). Each `find` occurs once.

## Fix round tests (tests-first commit 57b8f68aa)
`ARenamedFolderCountsThePicturesItHolds` (red on b9f693fd0: it says 1, for the folder), `ARenamedPictureInARenamedFolderCountsOnce` (red on b9f693fd0: it says 2).

## Set aside
none

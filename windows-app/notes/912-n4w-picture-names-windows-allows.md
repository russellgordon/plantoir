# #912 night-4w: a picture whose name Windows does not allow is renamed on restore

## Base

`origin/dev` 7ef5a6525. Branch `issue/912-n4w-picture-names-windows-allows`.

## Built

- `Plantoir.Core/Models/PictureNamesWindowsAllows.cs`: Russell's rule (pm round 3). `NameWindowsAllows` turns each of `\ / : * ? " < > |` and every control character into a hyphen, drops a full stop or space at the very end, and puts "-picture" before the extension of a reserved name (CON, PRN, AUX, NUL, COM1 to COM9, LPT1 to LPT9, compared without the extension, case ignored). `Untaken` goes the Finder's way ("graph- unit 2 2.png"). `Landed` applies both to every part of a path inside Media, **folder names included** (a folder "unit: 2" becomes "unit- 2"), and remembers each renamed folder so every file in it lands in the same place. `ChangeThePagesAndNote` rewrites the links in every `.md` page of the course being put together and writes the one activity record line.
- The unpack door: `RestoreSwap.UnpackBesideTheCourses` maps each entry under `<course>/Media/` through `Landed` BEFORE `Path.GetFullPath` (a `:` used to throw there and refuse the whole backup as "will not unpack"). Whole-course restore, Restore Section N and Import for Reference all unpack there. Pages are rewritten in the unpacked tree before the swap, so the restore stays whole or absent.
- The store door: `SharedMediaRestore.Fill` (reached through `SharedMediaStore.PutPicturesBack`) maps each list folder and file through `Landed` for the target only; the list's names and the store's files are never changed.
- Links: no second rewriter. `FolderPathRewriter` gained `RewrittenFileName`, the same three passes (wikilink, angle, Markdown) and the same spelling rule as `Rewritten`, over a link's LAST segment. Folders inside Media go through `Rewritten` as they are. A bare target that is the old name and nothing else ("graph: unit 2.png") is the file itself, though its colon reads as a URL scheme.
- Activity record: `ActivityTrail.Event.PicturesRenamedForWindows` ("pictures renamed for Windows"); line `PictureNamesWindowsAllows.RenamedLine`, Russell's words (pm round 5, Q-N3) letter for letter, every renamed picture listed, ", " between them.
- Contract: `course-management.json` → `backups.picturesWindowsDoesNotAllow` (Windows only, the rule); `shared-rules.json` → `activityTrail.mustRecord` "pictures renamed for Windows", `appliesOn: ["windows"]`. So the Mac gate at the merge.

## Tests first, red

`PictureNamesWindowsAllowsTests` at the tests-first commit c2480f0ee (a stub class that renames nothing): `TheNamingRule` (the rows that change a name), `ATakenNameGoesTheFindersWay`, `AWholeZipLandsThePictureUnderANameWindowsAllowsAndItsLinksFollow` (the unpack throws on the colon), `ASmallBackupLandsThePictureUnderANameWindowsAllowsAndItsLinksFollow`, `OneActivityRecordLineNamesTheRenaming` red; `ABackupWithOnlyAllowedNamesRestoresAsToday` green.

## Runs

VM A; see the hand-back for the counts.

## Must-fail rows

`vm-tools/guest/912-n4w-mustfail.json`, four rows, each `old` found exactly once at the head: R1 rename skipped in the unpack, R2 links not rewritten, R3 reserved names not handled, R4 a taken name overwrites. Written, not run (the clerk runs them).

## HIG

Nothing a teacher sees changes: the rename is silent by Russell's ruling, so no HIG page applies.

## For documentation 12

A Mac backup may hold names Windows refuses; a Windows restore renames them by the rule above and rewrites their links before the swap; one trail line. The Mac is unchanged (a Windows-made backup never holds such a name).

## Set aside

- (Fixed by the lows fix, below: a renamed picture and a real one of the same name now both land, in either order, on both doors.)
- A link whose target STARTS with a renamed folder name holding a colon, outside "Media/" ("![[unit: 2/graph.png]]"): read as a URL scheme and left alone. Unlikely; the Mac's embeds name the file or start at Media.
- The activity record line is written when the pages are rewritten in staging, before the swap; a restore that then fails still leaves the line.

## Parked

- A file named only of disallowed characters or of full stops and spaces (":.png" lands as "-.png"; "..." would land as an empty name): what should it be called?

## Lows fix (the review's LOW 1 to 3)

- LOW 1: `PictureNamesWindowsAllows.CountAsTaken` counts every name the restore writes as the backup spells it (a name Windows allows) as taken before the first picture lands, keyed by course folder and parent as spelled, case ignored; a rename's own new name is counted too. The unpack door (`RestoreSwap.UnpackBesideTheCourses`, a first pass over the entries) and the store door (`SharedMediaRestore.Fill`, a first pass over the list's folders and pictures) both call it. "a*b.png" and "a-b.png" now land as "a-b 2.png" and "a-b.png" in either order; the links follow. A renamed folder and a real folder of the same name no longer merge (the renamed one goes " 2").
- LOW 2: `UnpackBesideTheCourses(..., picturesReachTheCourse)`; the section restores' `RestoreStaging.Unpack` passes false, so Restore Section N writes no line. The section's pages are still rewritten, and whether Restore Section N goes ahead is unchanged (parked for Russell).
- LOW 3: test 2 asserts the restore's message (`RestoreWholeCourseWording.WhatWasKept`) is exactly today's: the one "What was in the ICS3U folder ... is kept" sentence any restore over a live course says, and nothing more. (First written as null at eb2bd7434, which was wrong for a restore over a live course; corrected in the fix commit.)
- Tests first eb2bd7434: the two order theories (both doors) and `RestoreSectionWritesNoRenamingLineSinceNoPictureReachesTheCourse`. Must-fail rows R5 (unpack door), R6 (store door), R7 (section line).

## Self-check

One invariant; no GCD/timed waits (C#, follows the file); no `contracts/` change beyond the brief's entry (plus the trail's mustRecord entry the trail rule requires); one link rewriter (`FolderPathRewriter`); no interim state; no UI.

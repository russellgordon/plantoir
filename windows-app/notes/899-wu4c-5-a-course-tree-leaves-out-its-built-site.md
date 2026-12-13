# #899 W-U4c-5: a course's own folder is listed without its built site

The Windows copy of the mac's U4c-5 ("For documentation 12", items 1 to 3 of
`899-u4c-5-a-course-tree-leaves-out-what-plantoir-rebuilds.md`). Writer: Opus,
2026-12-13. Started 13:50, hard stop 15:15.

## The invariant

Every reader of a tree op's listing uses the rule the op's PATH gives: for a
course's own folder (`courses/<name>`, exactly two parts, the second not
empty) an item named `.merged_output` directly at its top is never walked,
hashed or stored; anywhere deeper, and in every other tree, it is listed.
Switch off; nothing a teacher sees changes; no word changes.

## What changed

- `UndoOpKinds.cs`: `UndoListingRule` (`EveryItem`, `CourseFolder`) and
  `UndoListingRules` (`BuiltSiteName`, `ForPlace`, `LeavesOut`).
  `UndoTreeReading.Read(fullPath, rule, ...)`: the rule is REQUIRED, no
  default anywhere; the walk passes over a left-out name before it looks at it.
  A folder's move (`UndoMoveSides`) reads every item (a course folder's move is
  U4d-6x's).
- `UndoActionStep.TakeInTree`: rule from the place's path inside the working
  folder (never the staged name's). `MoveFolder`: every item.
- `UndoCheck` (the plan's check of where a step stands): `ForPlace(op.Path)`.
- `UndoSwap`: `MakeTree` and the take-in's first read ask only "is anything
  here" (every item); the placed folder after the take-in rename and both
  take-out reads (aside, and the place when no kept name was free) read by
  `ForPlace(target.RelativePath)`, which is the op's path.
- Recovery: `UndoRecovery.AsideListings` records `UndoAsideListing(ListingSha,
  Rule)` per place; `PutBackOrKeepVisibly` reads the folder set aside by that
  rule; `WhatChanged` reads by `ForPlace(place)`.
- Every test and harness caller of `Read` names `UndoListingRule.EveryItem`
  (none of them reads a course's own folder holding a built site).

## Tests

`UndoCourseListingTests` (six): the built site not listed nor stored; a built
site made since does not stop the Undo; a page beside it is still a change;
the same name deeper is listed; another tree lists it; recovery judges a course
set aside by the same listing and says nothing of a folder found set aside
(a step taking in two courses, its Undo stopped by a gone process before the
second swap: an Undo of ONE tree removes the folder inside the swap, so no
stop point leaves it aside; the test was reshaped after the red run, commit
4e9f69c6f). The Mac's tests 7 and 8
are row 1's LOWs, which Win-1 built.

`UndoOpKindsContractTests.EveryListingCase` now reads `place` (the tree is made
at that path and read by its rule) and `recordedTree` (its listing must be the
same listing). A held listing case's gap is now either the old "a key this
replay does not check" or "the listing this reader makes differs".

## Ledger

- Removed: the four `Reason899U4c` `UndoListingCases` rows (byte-for-byte check
  below).
- `Reason899U4d` (U4d-5b3, links checklist): "a links checklist in a
  .publish_state deeper down in a course's own folder is listed" and "a tree
  that is not a course's own folder lists a links checklist in its
  .publish_state" list as Windows lists today, so they come off. "a course's
  own folder: the links checklist a build writes in .publish_state at its top
  is never listed" and "... the answered links checklist beside it is listed,
  with its folder" still differ (U4d-5b3's piece) and stay held.
- The comment that sat above Rename Course's held sentences ("U4c-5 ...") now
  names them.

## Runs (VM B, writer's own; the proof is the clerk's)

- Tests first b13497830, `UndoCourseListingTests` + `UndoOpKindsContractTests`:
  5 of 93 red, as meant (tests 1, 2, 6 and contract rows 1 and 4).
- Fix f840ef81c, my eight classes plus all 88 source-scan classes, two halves
  (one filter is over the 4,000-character command line): 758 of 758, and 872
  of 873 (the recovery test, reshaped); then 4e9f69c6f `UndoCourseListingTests`
  6 of 6. The first half's first try returned `PrlJob_GetResult: Invalid
  argument` and ran nothing; it was run again.
- A run with an empty filter (my script's fault) started the whole unit suite
  for about a minute; it was stopped on the Mac and in the guest before any
  result.

## Must-fail rows

`vm-tools/guest/899-wu4c-5-mustfail.json`, five rows, each `old` found once at
the fix head; NOT run by the writer (the clerk's).

## Set aside

- A course folder whose path is spelled with a different case (`Courses/ICS3U`)
  or a built site spelled `.Merged_Output`: listed, as on the Mac (ordinal
  match). A teacher reaches it only by renaming folders by hand in Explorer;
  at worst an Undo of that course is refused as changed since after a preview.

## Parked questions

None.

# #899 U4c-5: a course's own folder is listed without the site Plantoir builds into it (Mac)

Branch `issue/899-u4c-5-a-course-tree-leaves-out-what-plantoir-rebuilds`. Base: window A had NOT merged into `origin/dev`, so this is built on row 4's pushed head `origin/issue/899-u4c-4-a-locked-tree-is-taken-out-whole` (ee19321d0, rows 1 and 4), as the brief allows. `origin/dev` (6b50bb2fd) merged in: 9bb99ead4. Row 4 is not yet reviewed; this piece touches none of row 4's lines (the `-gone` flag lifting in `UndoSwap.removeAFolderTakenOut` and `tidyLeftovers`' `-gone` branch are unchanged).

Commits: tests first abf0c59dd; code 04f250524; merge of `origin/dev` 9bb99ead4; notes and documentation after.

## For PROGRESS

- A `createTree` whose path is exactly `courses/<name>` is read by `UndoTreeListing.Rule.courseFolder`: `.merged_output` at the folder's top is never walked, hashed or stored, and goes with the folder when it is taken out (the take-out renames the folder aside whole, unchanged). Deeper down, and in every other tree, the name is listed.
- The rule is a value made once from the op's path (`UndoTreeListing.Rule.forPlace(_:)`); `UndoTreeReading.read(at:rule:keepingContents:)` has NO default, so every reader names it. Tree-op readers: planning (`JournaledStep.takeInTree`, rule from the destination's path inside the working folder; `recordableTrees` refuses to record a tree whose op path gives another rule), the plan's check (`UndoCheck.wholeState`, `.createTree/.removeTree`), the swap (`UndoSwapChange.takeTree(listingSha:rule:)` and `takeInTree(from:listingSha:rule:)`, the rule made by `wholeTarget` from `op.path`, or from the plan in `makeWithoutARecord`), recovery (`UndoRecovery.asideListings` now gives `UndoAsideListing(sha:rule:)` per place, read by `UndoSwap.tidyLeftovers`; `whatChanged` reads by the place's rule). Presence-only readers and a folder's move name `.everyItem` explicitly.
- Riding, row 1's review LOW 1: `UndoFiles.copyDurably` throws `UndoFiles.SourceIsGone` when the source does not exist; `writeBlob(copying:)` turns it into `UndoBlobFileChanged`, so the step answers `refused(.changedSince)`. Any other open failure is `couldNotStoreContent` as before.
- Riding, LOW 2: the take-in swap reads the placed folder ONCE after the rename; `.cannotRead` renames it back and refuses `cannotTellNow`; a different listing renames back with `changedSince`; a failed rename back is `cannotTellNow` as before.
- Tests: a test-only extension `UndoTreeReadingEveryItem.swift` gives the old `read(at:keepingContents:)` (every item) so existing tests read as before; the app target has no such overload.

## For documentation 12

What Windows must do (the Windows copy of U4c):

1. Give the tree reader (`UndoTreeReading.Read`) a required rule: every item, or a course's own folder. A course's own folder is decided from the tree op's PATH inside the working folder alone: split on `/`, exactly two parts, the first `courses`, the second not empty. In that rule, an item named `.merged_output` directly at the folder's top is skipped before it is looked at (never walked, never hashed, no blob), as `.DS_Store` is skipped at any depth. Anywhere deeper, and for any other path (for example Add folder's `courses/<name>/<folder>`), it is listed.
2. Every reader of one tree op's listing uses the rule from that op's path: the plan that records the listing when a staged folder is taken in, the check of where a step stands, the swap's take-out and take-in (before and after the rename), and recovery's judgement of a folder set aside (record the rule with each place's listing). A reader that only asks "is anything here" may read every item.
3. The take-out is unchanged (rename aside whole, delete), so the built site goes with the course. Redo makes the course from blobs without it.
4. LOW 1: a staged file that is gone when its bytes are copied into the content store is a change since (the step is refused `changedSince` before its begin), not "could not record".
5. LOW 2: after the take-in rename, read the placed folder once; cannot read it: rename back, `cannotTellNow`; reads differently: rename back, `changedSince`.

Contract keys added or changed:

- `file-formats.json` → `undoJournal.opKinds.createTree`: one clause beside the `.DS_Store` clause (text only, no new key).
- `shared-rules.json` → `undo.listingCasesHow`: says what `place` and `recordedTree` mean.
- `shared-rules.json` → `undo.listingCases`: four rows with the new key `place` (one also `recordedTree`): "a course's own folder (courses/<name>): .merged_output at its top is never listed"; "the same name deeper down in a course's own folder is listed"; "a tree that is not a course's own folder lists .merged_output at its top"; "a course's own folder whose only difference from its recorded listing is a .merged_output: unchanged".
- Windows: `UndoOpKindsContractTests.EveryListingCase` stops at `OnlyKeys` ("a key this replay does not check: place") for those four. They are held by exact name in `NamedGapLedger.cs` under a new area `UndoListingCases` ("shared-rules.json → undo.listingCases") with reason `Reason899U4c` (new, with the comment line "the Windows copy of U4c"). Holding needed the area constant AND a small change to `UndoOpKindsContractTests.cs` (see "For the director"). Checked by script: the four held names equal the contract's names byte for byte.
- `scripts/make_undo_traces.py` (`listing_text`/`listing_sha` take the op's place) and `scripts/test_make_undo_traces.py` (replays `place` and `recordedTree`): `undo-traces.json` regenerated, byte for byte unchanged.

## Runs

- Tests first (abf0c59dd), `UndoCourseListingTests` alone: compiles, 8 tests, 15 failures. Red: test 1 (`UndoCourseListingTests.swift:161: XCTAssertFalse failed - .merged_output is listed`, `:165: XCTAssertNil failed: "24 bytes" - .merged_output/index.html is in the content store`), test 2 (`:178: ... ("refused(...changedSince(firstPath: "courses/ICS3U", others: 0), clearedTheList: true)") is not equal to ("undone(seq: 1, ...)")`), test 6 (`:245: ... refused(...changedSince...) is not equal to ("stoppedByATest")`), test 7 (`:268: failed - not refused: couldNotRecordTheStep`), test 8 (`:293: ... ("refused(...changedSince(firstPath: "courses/ICS3U", others: 0))") is not equal to ("refused(...cannotTellNow(path: "courses/ICS3U"))")`). Green as expected: 3, 4, 5 (they guard what must not change).
- At the code commit, before the merge: `UndoCourseListingTests`, `UndoTakeInTreeTests`, `UndoLockedTreeTests`, `UndoJournalContractTests`, `UndoWriterScanTests`, `UndoOpKindsTests`, `UndoCourseSettingsStepTests`, `ReferenceCreationTests`: one failure, `UndoWriterScanTests` (`UndoJournal.swift has 28 writing calls; the list allows 27`), from a second `removeItem` in a new catch; restructured to one catch, count back to 27.
- After the merge of `origin/dev` (head): the eight classes above, 118 tests, 0 failures, `** TEST SUCCEEDED **` (`UndoCourseListingTests` 8 of 8).
- `python3 scripts/test_make_undo_traces.py`: OK (38 tests); `python3 scripts/make_undo_traces.py`: wrote the same `undo-traces.json`.
- Classes chosen: the brief's four, plus `UndoWriterScanTests` and `ReferenceCreationTests` (read changed files as source text), `UndoOpKindsTests` (its call sites changed, and it reads the replay), `UndoCourseSettingsStepTests` (Add folder; `JournaledStep.swift` changed). No gate, no whole suite, no UI class.

## Must-fail lines

`windows-app/notes/899-u4c-5-mustfail.json`, four rows, every `find` checked by script to occur exactly once at the head. Not run by the writer (the clerk runs them):

1. The leave-out at every depth → `testTheSameNameDeeperDownIsListed`.
2. The leave-out for every tree under `courses/` → `testATreeThatIsNotACoursesFolderListsTheName`.
3. The plan's check (`UndoCheck.wholeState`) reads by `.everyItem` → `testABuiltSiteMadeSinceDoesNotStopTheUndo`.
4. A gone source left as could-not-store → `testAStagedFileRemovedAfterPlanningIsAChangeSince`.

## Set aside

- A teacher who keeps their own files in a folder they named `.merged_output` at a course's top: reached only by hand in Finder; Undo of making the course would take those files away with it.
- A build writing `.merged_output` in the same instant as the take-out rename: the folder goes with the course, and the build fails as it would for a course archived mid-build.
- An in-memory `makeTree` (Add folder's door) at a course's own folder whose files include `.merged_output/…`: reached by no caller today (Add folder makes folders inside a course); its listing would name files the readers then leave out, so its Undo would be refused as changed since.
- A `createTree` at `courses/.internal` or any other two-part path under `courses/` that is not a course: read by the course rule; reached only if a later piece makes such a tree; the only effect is that a `.merged_output` at its top would not be listed.
- In the real app `.merged_output` is a symbolic link to the builds folder (CLAUDE.md, "How the toolchain ships"); it is skipped by name before it is looked at, so this adds no link code, and a course whose `.merged_output` is a link is now listable at all (before this, a link inside made a listing that could never be made from blobs).

## Parked

None.

## For U7

None found.

## For #1071

Deploy-written files at a course's top, `.netlify_sites/` and `.cloudflare_sites/` and the published-pages record, are listed like any other item (no leave-out, ruling 3); a course deployed after it was made is therefore changed since by this listing until #1071 decides. The old Netlify place inside `.merged_output/` goes with the course only because the whole folder does.

## For the director

- **A Windows test file changed beyond the ledger.** COMMON allows only held rows in `NamedGapLedger.cs`, but `undo.listingCases` had no ledger area and its Windows replay (`UndoOpKindsContractTests.EveryListingCase`) never consulted the ledger, so the four rows could not be held by name without it. The change copies `UndoRecoveryContractTests`' pattern exactly: a `StillNamed` fact, and a held case must still stop at "a key this replay does not check" (`HeldCaseStillStopsAtItsGap`); the old body moved unchanged into `CheckListingCase`. Not compiled here (no .NET on this Mac): the PC run of window B must build it.
- **`Reason899U4c` may already exist on rows 2 and 3's branches** (window A). If so, the merge will have two `private const string Reason899U4c`; keep one (either text) and point this entry at it.
- Row 7 and row 8 branch off this one; row 8 should read through `UndoTreeReading.read(at:rule:)` with `UndoTreeListing.Rule.forPlace(op.path)`.

## Self-check

1. One invariant (one rule, every reader), plus the two riding LOWs. Files outside the brief's list: `SpecialFolderRenamer.swift` and `JournaledStep.swift` (one-word call-site changes forced by the reader having no default; `JournaledStep.takeInTree` is planning, which the invariant names), `scripts/make_undo_traces.py` and its test (the Python replay of `listingCases`), test call sites, the test-only reading shim, and `UndoOpKindsContractTests.cs` (see "For the director").
2. Tests-first commit abf0c59dd compiles and was seen red (lines quoted under "Runs").
3. Own classes only, once green after the merge; no gate, no whole suite, no UI class.
4. Must-fail rows written to the JSON, every `find` unique; none run by me.
5. House style: `git diff` of the Swift I changed shows no `DispatchQueue`, `.map {`, `.filter {`, `.reduce(` or `$0` on added lines; MARK sections in `UndoTreeListing.Rule`, `UndoAsideListing`, `UndoFiles` (Stored properties added), the test class and the shim.
6. Switch off, nothing offered; no interim state; no link code (skipping by name happens before the item is looked at); no teacher-visible change, so no trail line changes.
7. The four new `listingCases` rows run in the Mac's replay (`UndoJournalContractTests`) and in `test_make_undo_traces.py`; held on Windows by exact name under `Reason899U4c`, checked byte for byte by script.
8. "Set aside" filled.
9. `git grep -n "UndoTreeReading.read(" -- mac-app/QuartzTeachers` shows no call without a rule (one call spans two lines; its rule is on the second).
10. `UndoCourseSettingsStepTests` unchanged and run (`JournaledStep.swift` changed): green.

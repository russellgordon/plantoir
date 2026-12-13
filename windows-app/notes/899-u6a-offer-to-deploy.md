# #899 U6a: offer to deploy after an undo (Mac)

Branch `issue/899-u6a-offer-to-deploy-after-an-undo`, base `origin/dev` 731944ff4. Tests-first commit 141c78e9d.

## For PROGRESS

After a live Undo that leaves ONE section's website showing what was undone, the Mac shows one alert in Russell's words (round 6 Q3, 2026-12-12): "Section 1’s website still shows what you undid." / "Deploy section 1 now to bring its website up to date?", Deploy (default, Return) and Cancel (Esc). Deploy presses that section window's own Deploy; Cancel changes nothing. Built behind `WorkspaceModel.afterUndoMove`, which U7g calls; nothing offers until the switch is live.

## For documentation 12

- Contract: `shared-rules.json` → `undo.deployOffer` (words; `{number}` the section), `undo.deployOfferCasesHow`, `undo.deployOfferCases` (10 rows), `activityTrail.mustRecord` → `undo offered to deploy`, and `undo.laterPieces.U6` rewritten (what U6a landed, what #1071 owes).
- The rule, for Windows to copy: after a live Undo or Redo, for each section whose website the step's pages are on (a page inside `section<N>/` is on section N's website alone; any other page of the course, `shared/` included, on every section's; a section none of the pages is on is not asked), build `UndoWebsite.answer` inputs (each page the step's ops name, `.md` under `courses/<CODE>/`; visibility before and after for THAT section by the hide rule, from the page text taken before the move and read after it; `changesMoreThanVisibility` = any op that is not a `recompute` or an `editLine` on a visibility key; the section's published-pages record, destinations of the course's `allDeployDestinations`, site markers). Keep the sections answered `offerToDeploy`. Shadow (switch off): nothing. Step action key `deploySection`: nothing.
- One section after an Undo: a ContentDialog, title and message from the contract, Deploy the primary (default) button, Cancel the close button. Deploy presses the section's own Deploy (its questions and refusals as today); Cancel nothing. Trail: `offered to deploy Section 1 of ICS3U after an undo; the teacher chose Deploy` (or `Cancel`); with no window showing that section on the Mac, `; no window shows that section, so nothing was deployed` is added.
- A Redo with one section, or any move with two or more: no dialog, one trail line (`Section 1 of ICS3U no longer matches its website after a redo; nothing was offered`; `Sections 1 and 2 of ICS3U no longer match their websites after an undo; nothing was offered`, at the course, no section).
- Held in `NamedGapLedger.cs` under `Reason899U6` (new; comment "the Windows copy of U6"): every `undo.deployOfferCases` row by name (`UndoDeployOfferCases`) and the trail event `undo offered to deploy` (`ActivityTrailEvents`).

## HIG (read live, 2026-12-13)

- Alerts: "Always use the title “Cancel” for a button that cancels an alert’s action. Note that you don’t want to make a Cancel button the default button." Deploy is the default; Cancel is `role: .cancel` with `.cancelAction`.
- Alerts: "Always place the default button on the trailing side of a row or at the top of a stack" (SwiftUI places it). "Pressing Escape (Esc) or Command-Period (.)" cancels: the Cancel button carries Esc; any other dismissal is the teacher's Cancel.
- Alerts: "Aim for a one- or two-word title that describes the result of selecting the button": Deploy.
- Undo and redo: "Show the results of an undo or redo… it’s crucial to highlight the result of each undo and redo": the alert says the website still shows what was undone.
- No invisible control: both keys belong to the alert's visible buttons.

## Runs

- Red at 141c78e9d (`UndoDeployOfferTests`, 9 tests, 9 failed), e.g. `XCTAssertEqual failed: ("nothing") is not equal to ("offer(section: 1)")`, `("") is not equal to ("Deploy")`, `("[]") is not equal to ("[1, 2]") - two sections out of step`.
- Green: `UndoDeployOfferTests`, `UndoWriterScanTests`, `ActivityTrailWiringTests`, `SharedRulesContractTests` and every class that reads `WorkspaceModel.swift`, `SidebarView.swift` or `SectionDetailView.swift` as source (46 classes, 671 tests, 23 skipped by their own opt-in switches); the one failure on the first run (`SectionRunsTests`: `.onAppear` must never contain `startDeploy(`) was fixed by handing `startDeploy` over by reference, then that class and `UndoDeployOfferTests` re-run green.
- `python3 scripts/test_make_undo_traces.py`: OK (no trace stale).

## Must-fail lines

`windows-app/notes/899-u6a-mustfail.json`, 8 rows, each `find` once at the head (checked by script): cannotTell offers; shadow offers; a deploy's step offers; Cancel deploys; the title's words changed; a Redo shows the alert; (fix round) a section-1 page asked of every section; Deploy ignoring the presented offer once the model is cleared. Not run by the writer.

## Set aside

- A section whose window has been closed between the alert appearing and Deploy being pressed: the trail line says nothing was deployed; the section's Deploy is still there.

## Parked

1. One Undo that changes a page sections 1 and 2 both show (a page in the course's shared folder). Should Plantoir then show one alert titled "The websites of sections 1 and 2 still show what you undid." with "Deploy sections 1 and 2 now to bring their websites up to date?", Deploy and Cancel? Recommended: yes. Built today: no alert, one trail line.
2. A Redo that leaves a section's website out of step. Should Plantoir show the same kind of alert, titled "Section 1’s website does not show what you redid." with "Deploy section 1 now to bring its website up to date?", Deploy and Cancel? Recommended: yes. Built today: no alert, one trail line.
3. Deploy pressed in the alert when no window shows that section (Edit ▸ Undo from another section's window). Should Plantoir open that section and press its Deploy there? Recommended: yes. Built today: nothing is deployed and the trail line says so.

Clubs: a club's class pages are "meetings" (`ClassNoun`), but its sections are still "Section N" in the sidebar, so the words hold for a club; no question.

## For U7

For U7g: before each live move take `UndoDeployOffer.pageTexts(of: step, workingFolder:)` of the step about to move, make the move with `undoNewestAndRederive` / `redoNewestAndRederive`, then call `workspace.afterUndoMove(outcome, step: step, pageTextsBeforeTheMove: texts)` once.

## For the director

- `contracts/` touched: both gates (window N4).
- #1071 still owes: a deploy as a step, its Undo, and whether a Redo of it offers. U6a's guard (`deploySection` never offers) is in the contract's note and a row.

## Self-check

1. One invariant; files: `UndoDeployOffer.swift` (new), `WorkspaceModel+UndoDeployOffer.swift` (new), `WorkspaceModel.swift` (three stored properties), `SidebarView.swift` (the alert), `SectionWindowControllers.swift` and `SectionDetailView.swift` (`pressDeploy`), `ActivityTrail.swift` (event), contract, ledger, notes, documentation 09. Yes.
2. Tests-first commit compiles and was red (quoted above). Yes.
3. Own classes and source readers only, through `xlock.sh`; no gate, no whole suite, no UI class. Yes.
4. Must-fail rows written, every `find` unique, none run. Yes.
5. House style: no GCD, no map/filter/reduce/`$0`; MARK sections present. Yes.
6. Switch off: `afterUndoMove` offers nothing in shadow; nothing calls it until U7g. Yes.
7. Every new contract row replayed on the Mac and held by exact name on Windows. Yes.
8. "Set aside" filled. Yes.

## Fix round (2026-12-13, review `2026-12-13-u6a-review.md`)

- HIGH 1: `UndoDeployOffer.decide` now asks each section only about the pages on its website (`UndoDeployOffer.isOnTheWebsite(ofSection:place:)`: a place whose first folder is `section<N>` belongs to section N alone; any other place to every section); a section none of the step's pages is on is skipped. New contract row "a page inside section 1's folder is asked of section 1 only: an undo of a later unpublish offers nothing though section 2 is deployed", held on Windows by exact name under `Reason899U6` (whose text now says the rule).
- LOW: `answerTheDeployOffer(_ offer:deploy:)` acts on the offer the alert was shown with (as `removalRequest`, `restoreRequest`, `backupRestoreRequest` do); the alert's binding setter only clears the model, so dismissal order can never turn Deploy into Cancel. No new sentence, no change to what a teacher sees; HIG Alerts unchanged from the quotes above ("Always use the title “Cancel” for a button that cancels an alert’s action.").
- Tests first (114b94169), red: `testAnUndoOfALaterUnpublishInSectionOneOffersNothingWhenSectionTwoIsDeployedToo` `("offer(section: 2)") is not equal to ("nothing")`; `testASectionOnePageIsAskedOfSectionOneOnly` `("severalSections([1, 2])") is not equal to ("offer(section: 1)")`; `testEveryDeployOfferCaseReplays` `("[2]") is not equal to ("[]")` on the new row. Executed 13 tests, 4 failures.
- Green: `UndoDeployOfferTests`, `SharedRulesContractTests` and every class that reads `SidebarView.swift` as source (14 classes, 195 tests, 0 failures). `python3 scripts/test_make_undo_traces.py`: OK.
- Parked 1 to 3 unchanged: nothing built for them (they wait for Russell).

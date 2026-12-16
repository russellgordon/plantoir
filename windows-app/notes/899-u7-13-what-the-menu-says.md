# #899 u7-13: what Edit ▸ Undo and Redo say (Mac)

Branch `issue/899-u7-13-what-the-menu-says` from `origin/issue/899-u7-11b1-planners-await` (f21f7c195). Started 03:18 (`date`), hard stop 05:20, refresh points due by 04:50: done by 03:40.

## For PROGRESS

One value, `UndoMenuAnswers` (`Models/Undo/UndoMenuAnswer.swift`), says what Edit ▸ Undo and Edit ▸ Redo show for the front window: enabled or greyed, and the title. Computed off the main actor (`UndoMenuReading.answers`, `@concurrent`) from `UndoJournal.availability` (u7-12's `heldElsewhere`, `inThisCopy`) and the move's own read-only checks; kept by `UndoMenuState` (`Models/UndoMenuState.swift`, `@Observable`) and refreshed at the refresh points (a change to the list in this copy, becoming the active app, another window in front). No menu wiring (u7-14 makes the state and wires the items).

## Premise check (re-done at f21f7c195)

- `undo.reachCases` now EXISTS (u7-18: where a step's working folder is found). The brief's `undo.reachCases` for the menu's greyed reasons would collide, so the menu's cases are `undo.menuAnswerCases` (new); `undo.menuTitleCases` as the brief says.
- `UndoJournal.availability(_:inThisCopy:)` (u7-12) already answers `heldElsewhere(step)`: reused, not rebuilt.
- No content check existed for the menu; `UndoMadeFolderCheck` covers `createTree` only. Not widened: the menu runs `UndoCheck.plan` itself (read-only, as the move's step 2), which already judges every op kind, made folders included (the made-folder check says its answer is exactly the plan's).
- `JournaledStep.makeOffTheMainActor` (u7-11) and `CourseActivity.sectionIsBeingUndone` (u7-12b): not needed by this piece; `UndoHoldsInThisCopy.now()` (main actor) is read before the hop, as u7-12 does.
- Restore Section N (u7-6b) shares the whole restore's key `restoreFromBackup` and carries its section: named "Restore Section N" from the step's section. The assistant window's Restore Section N… makes no step today (`UndoRestoreSectionStep` header).
- Action keys found: the 42 of `undo-action-steps.json` plus `deleteBackup`, `deleteArchive`, `changeSetting`, `removeCourse`, `removeSection`, `restoreFromArchive`, `deploySection`, `restoreFromBackup`, `replaceReferenceCourse`: 51 keys, 52 rows (one with a section).
- `laterPieces.U7` in `shared-rules.json` still lists `menuTitleCases` and the greyed menu among U7's: left for the director's sweep (not this piece's sentence).

## Human Interface Guidelines, read live 2026-12-16 03:18

- Undo and redo (`undo-and-redo.json`): "Help people predict the results of undo and redo as much as possible." "If you provide undo and redo menu items, you can modify the menu item labels to identify the result. For example, a document-based app might use menu item labels like Undo Typing or Redo Bold." Followed: every title names the action; plain only where a ruling says so.
- Menus (`menus.json`): "Show people when a menu item is unavailable. An unavailable menu item often appears dimmed and doesn't respond to interactions." "In general, label a menu item that initiates an action using a verb or verb phrase that describes the action". Followed: greyed (dimmed), never hidden, never offered and then refused (grey out before refusing); every title begins with the verb.
- No invisible controls: nothing here is drawn; the items and their ⌘Z and ⇧⌘Z stay the visible Edit items (u7-14).

## The title table (`undo.menuTitleCases`)

| Action key | Undo | Redo | Words |
|---|---|---|---|
| `newCourse` | Undo New Course | Redo New Course | ruled: 2026-12-11 ruling 5 |
| `installExampleCourse` | Undo Install Example Course | Redo Install Example Course | ruled: 2026-12-11 ruling 5 |
| `keepACopyForReference` | Undo Keep a Copy for Reference | Redo Keep a Copy for Reference | ruled: 2026-12-11 ruling 5 |
| `importForReference` | Undo Import for Reference | Redo Import for Reference | ruled: 2026-12-11 ruling 5 |
| `replaceReferenceCourse` | Undo Replace Reference Course | Redo Replace Reference Course | ruled: 2026-12-11 ruling 5 |
| `newReferenceGroup` | Undo New Group | Redo New Group | ruled: 2026-12-11 ruling 5 |
| `renameReferenceGroup` | Undo Rename Group | Redo Rename Group | ruled: 2026-12-11 ruling 5 |
| `moveToReferenceGroup` | Undo Move to Group | Redo Move to Group | ruled: 2026-12-11 ruling 5 |
| `removeReferenceGroup` | Undo Remove Group | Redo Remove Group | ruled: 2026-12-11 ruling 5 |
| `startReferenceGroupsAgain` | Undo Start the Groups Again | Redo Start the Groups Again | ruled: 2026-12-11 ruling 5 |
| `addSection` | Undo Add Section | Redo Add Section | ruled: Q-T, 2026-12-12 |
| `copyAPage` | Undo Copy a Page | Redo Copy a Page | ruled: Q-T, 2026-12-12 |
| `renameUnitWord` | Undo Rename Unit Word | Redo Rename Unit Word | ruled: Q-T, 2026-12-12 |
| `renameCourse` | Undo Rename Course | Redo Rename Course | ruled: Q-T, 2026-12-12 |
| `preview` | Undo Preview | Redo Preview | ruled: Q-T, 2026-12-12 |
| `changeSetting` | Undo | Redo | ruled: Q-T, 2026-12-12 (a Settings change: "No, just Undo.") |
| `deleteBackup` | Undo Delete Backup | Redo Delete Backup | ruled: round 6 Q2 |
| `deleteArchive` | Undo Delete Archive | Redo Delete Archive | ruled: round 6 Q2 |
| `publishPages` | Undo Publish Pages | Redo Publish Pages | derived, waiting for Russell |
| `hidePages` | Undo Hide Pages | Redo Hide Pages | derived, waiting for Russell |
| `publishClassForADate` | Undo Publish Class for a Date | Redo Publish Class for a Date | derived, waiting for Russell |
| `addNextClass` | Undo Add Class | Redo Add Class | derived, waiting for Russell |
| `addNextClassInANewUnit` | Undo Add Class | Redo Add Class | derived, waiting for Russell |
| `duplicateAsTheNextClass` | Undo Add Class | Redo Add Class | derived, waiting for Russell |
| `addClasses` | Undo Add Class | Redo Add Class | derived, waiting for Russell |
| `duplicateClass` | Undo Add Class | Redo Add Class | derived, waiting for Russell |
| `reDateClasses` | Undo Re-date Classes | Redo Re-date Classes | derived, waiting for Russell |
| `makeRoomForClasses` | Undo Make Room for Classes | Redo Make Room for Classes | derived, waiting for Russell |
| `rollOver` | Undo Roll Over to a New Year | Redo Roll Over to a New Year | derived, waiting for Russell |
| `getReadyForTheStartOfTheYear` | Undo Get Ready for the Start of the Year | Redo Get Ready for the Start of the Year | derived, waiting for Russell |
| `scheduleDeploy` | Undo Schedule Deploy | Redo Schedule Deploy | derived, waiting for Russell |
| `cancelScheduledDeploy` | Undo Remove Scheduled Deploy | Redo Remove Scheduled Deploy | derived, waiting for Russell |
| `deploySection` | Undo Deploy | Redo Deploy | derived, waiting for Russell |
| `setSchoolYear` | Undo Set School Year | Redo Set School Year | derived, waiting for Russell |
| `saveCourseSettings` | Undo Save Course Settings | Redo Save Course Settings | derived, waiting for Russell |
| `restoreFromBackup` | Undo Restore from Backup | Redo Restore from Backup | derived, waiting for Russell |
| `restoreFromArchive` | Undo Restore from Archive | Redo Restore from Archive | derived, waiting for Russell |
| `removeCourse` | Undo Remove Course | Redo Remove Course | derived, waiting for Russell |
| `removeSection` | Undo Remove Section | Redo Remove Section | derived, waiting for Russell |
| `rememberTimetable` | Undo | Redo | parked: no command names it yet; plain until Russell names it |
| `addCurriculumMentions` | Undo | Redo | parked: no command names it yet; plain until Russell names it |
| `writeHowITeach` | Undo | Redo | parked: no command names it yet; plain until Russell names it |
| `startHowITeachPage` | Undo | Redo | parked: no command names it yet; plain until Russell names it |
| `showTodaysClassOnTheFrontPage` | Undo | Redo | parked: no command names it yet; plain until Russell names it |
| `notTodayOnTheFrontPage` | Undo | Redo | parked: no command names it yet; plain until Russell names it |
| `answerTheLinksChecklist` | Undo | Redo | parked: no command names it yet; plain until Russell names it |
| `keepClassesDatedLater` | Undo | Redo | parked: no command names it yet; plain until Russell names it |
| `addFolder` | Undo | Redo | parked: no command names it yet; plain until Russell names it |
| `renameFolder` | Undo | Redo | parked: no command names it yet; plain until Russell names it |
| `addFigureAddOns` | Undo | Redo | parked: no command names it yet; plain until Russell names it |
| `repairSiteHealth` | Undo | Redo | parked: no command names it yet; plain until Russell names it |
| `restoreFromBackup (section 2)` | Undo Restore Section 2 | Redo Restore Section 2 | derived, waiting for Russell (Restore Section N from Restore from Backup..., u7-6b; the assistant window's Restore Section N... makes no step today, and would take the same title if it made one) |

Derived titles are the menu command (or button) the teacher used without its ellipsis, read from `mac-app/Tests/Goldens/menu-bar.txt` and the contract's button words; an assistant's step is named for the same action. For the UI review page: ruling 11's example "Undo Publish 3 Pages (ICS3U)" reads "Undo Publish Pages (ICS3U)", uncounted, because Publish Pages… carries no count; `deploySection` reads "Undo Deploy" after the Deploy… command, while D2's design text says "Undo Deploy Section 1"; a course whose noun is Meetings still reads "Undo Publish Class for a Date", "Re-date Classes", "Make Room for Classes" and "Add Class" (the menus say Meeting there).

## For documentation 12 (Windows)

- `shared-rules.json` → `undo.menuAnswerCases` (15 rows, new, `menuAnswerCasesHow`) and `undo.menuTitleCases` (52 rows, new, `menuTitleCasesHow`). Windows' copy: one value for the front window computed off the UI thread from the list's availability and the head step's own read-only checks; greyed plain for nothing, unreadable, unreachable, under way, or what the move would call not available, and for a dropped redo; greyed and titled for a held lease or anything changed since; otherwise enabled and titled, " (CODE)" when the step's course or working folder is not the front window's (or no window is in front). Refreshed when the list changes in this copy, when the app is activated, and when another window comes to the front; the last answer stays shown until the new one is ready; never a timer.
- Held on Windows by exact name: `NamedGapLedger.UndoMenuAnswerCases` (by `name`) and `NamedGapLedger.UndoMenuTitleCases` (by `action`, with " section N" for the row with a section), under the new `Reason899U7_13`; `UndoMenuAnswerCasesTests` keeps both in step (checked by script: 15 of 15, 52 of 52).

## Runs

- Tests first, 119958c36, real build, RED: 5 of 6 tests failed, 143 failures, among them:
  - `testEveryActionKeyHasATitle`: `XCTAssertNotNil failed - no title for the action key deleteBackup`
  - `testBecomingActiveRefreshes`: `("UndoMenuAnswer(isEnabled: false, title: "Undo")") is not equal to ("UndoMenuAnswer(isEnabled: true, title: "Undo Add Section")")`
  - `testAnUndoRefreshes`: `Exceeded timeout of 30 seconds, with unfulfilled expectations: "answered after the Undo"`
  - `testEveryMenuAnswerCase`, `testEveryMenuTitleCase` failed; `testTheAnswerIsComputedOffTheMainActor` passed (the stub already ran off the main actor).
- At the head: see the hand-back line (own class and the source-scanning classes, one run).
- `python3 scripts/test_make_undo_traces.py`: 40 tests OK (no trace stale).

## Must-fail lines

`windows-app/notes/899-u7-13-mustfail.json`: 9 rows, every `find` exactly once at the head (checked by script); none run by the writer.

## Set aside

- A page edited in another program while Plantoir stays the active app (an outside assistant writing through its own process, a sync service): no refresh point fires until the next step, Undo, window change or activation, so the item may stay enabled; how reached: the teacher keeps Plantoir in front while a sync lands an edit; what goes wrong: ruling 13's choose-time refusal answers instead of the grey (the backstop).
- Another Plantoir process writing the list (a second copy): this copy is not told until it is activated; how reached: two copies open at once; what goes wrong: the title is one step old until activation.

## Parked (for Russell, one line each)

- Should Undo be greyed plain or greyed with its title while another change is still under way (a step being made or undone, seconds long)? Built: greyed plain (no ruling names it); recommended: plain.
- With the step's working folder in front but no course selected in the sidebar, should the title carry " (ICS3U)"? Built: yes (the window does not show that course); recommended: yes.
- The twelve parked keys (rememberTimetable, addCurriculumMentions, writeHowITeach, startHowITeachPage, showTodaysClassOnTheFrontPage, notTodayOnTheFrontPage, answerTheLinksChecklist, keepClassesDatedLater, addFolder, renameFolder, addFigureAddOns, repairSiteHealth) have no command whose words name them: plain "Undo" until named.

## For the director

- `UndoMenuState` is not made by the app yet: u7-14 makes one with `UndoJournalLocation.standardJournal()`, calls `startListening()`, and binds the Edit items to `answers`.
- Contracts touched: both gates.

## Self-check

1. One invariant; files: `UndoMenuAnswer.swift` (new), `UndoMenuState.swift` (new), `UndoJournal.swift` (the post when the lock is given back), contract, Windows ledger and its test, notes, documentation 09.
2. Tests-first commit compiles and was seen red (lines above).
3. Own class and the source-scanning classes once; no gate, no whole suite, no UI class.
4. Must-fail rows written, every `find` unique; none run.
5. House style: no DispatchQueue, map, filter, reduce or `$0` in the diff; MARK sections present; no timer, no polling, no timed sleep.
6. Switch off; nothing offered; nothing a teacher sees changes until u7-14 wires the menu.
7. Every new contract row is replayed on the Mac and held on Windows by exact name.
8. Set aside filled.

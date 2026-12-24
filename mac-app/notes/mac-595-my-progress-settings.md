# Mac #595: My progress in Course Settings (piece 3k-1)

Started 13:58 on 2026-12-23; hard stop 17:18. Base `origin/dev` 7eb114a4c. Rules: `contracts/shared-rules.json` > `myProgress.settings`; keys: `documentation/08-course-config-reference.md`.

HIG, read live 2026-12-23:
- Lists and tables: "If you don't include a column heading in a single-column table view, use a label or a header to help people understand the context." The list has its label above and no column heading.
- Toggles: "Clearly identify the setting, view, or content the toggle affects." The switch is the form's own toggle, as every other switch in Course Settings.
- Settings: "Minimize the number of settings you offer." Nothing beyond the switch and the list.

How it is built:
- `SuccessCriteriaHeadings` holds the rules (order, repeats, blank); `SuccessCriteriaHeadingsList` the rows, the selection and the row being typed in; `MyProgressSettingsView` draws them.
- What is typed goes into the settings at each keystroke already in its place, so closing the window or quitting mid-row writes a tidy list. `SettingsAutosave` holds the setting back until the edit ends; the table tells it, because told from the box in the cell (`writtenWhenTheEditEnds`) a keystroke was written (run `595-green-1`). The other rows stay where they were until the edit ends.
- Several rows may be selected (Round 43 rulings 59 and 71, which the brief did not name). Rows that come back from outside the list are selected, which is how Undo highlights them.
- The list is greyed while the switch is off, as "Explain the map on the page" is.

## Fix round 1 (review at a7a82ebe1; `vm-tools/briefs/2026-12-23-pm-review-595.md`)

Started 14:24 on 2026-12-23.

- **An edit belongs to the settings file it was begun in (H1).** `Edit` holds the course; everything that reads or changes the list is handed the course on the page and asks `edit(in:)`, which has nothing for another file (`Course.hasTheSameSettingsFile`, the rule `SettingsAutosave` already used, now in one place). When the page changes course the edit and the selection are dropped; `SettingsAutosave` has by then written what was typed to its own course. The course read again from the same file keeps the edit.
- **The box fits its row (M1).** Measured on macOS 26.6: a row with the bordered box grew from 24 to 32 points, 4 above and 4 below the 24-point box. That space is given back, so no row moves.
- **The box takes the keyboard once it is in its window.** Measured in the app: asked in `onAppear`, a box that keeps its own `@FocusState` in a table's cell was left without the keyboard after + every time; asked on the run loop's next turn, it had it. The unit tests' window did not show this.
- **Grey while the switch is off (M2).** Measured: a disabled `Table` does not dim its text, whatever its colour. HIG, Color, macOS system colours, read live 2026-12-23: "Unavailable control text color: The text of a control that's unavailable." That is the colour used (`disabledControlTextColor`). A selected row's highlight goes with the switch too: the grey text could not be read on it. The list's label stays black, as a switch's own label does in a greyed form row.
- **A click on another row ends the edit and selects the row clicked (M3)**, as the Finder does. The table following the row being typed in is not a click. Measured with a real click in the app and in a small program (a posted click held 0.15 s): the table follows the mouse in `NSEventTrackingRunLoopMode`, and being drawn again meanwhile puts its highlight back to the row typed in, so the click selected nothing or the row that had moved there. So the box keeps to itself whether it has the keyboard (`SuccessCriteriaHeadingBox`: the table is not drawn again), and losing it ends the edit only once the run loop is back in its ordinary mode. A box also says its text again as it takes and loses the keyboard; the list takes no notice of text it already has, for the same reason. `testHoldingTheMouseButtonOnAnotherRowSelectsThatRow` holds the button down by keeping the run loop in the table's own mode between the press and the row; a real click was measured by hand only.
- **The row menu's Remove ends the edit first (M4)**, telling the autosave at once, so the new name and the removal are a step each.
- HIG, Context menus: "Hide unavailable menu items, don't dim them": the row menu is not there while the list is greyed.

Looked at in a build of its own on this Mac (macOS 26.6, `IsolatedLaunch`, the example course), light appearance: + and typing three headings, a double-click on the middle one, a real click on another row, the switch off. Only the lower edge of the keyboard's blue ring is thin on the last row, where the table ends; the box itself is whole.

The other settings that are typed (course name, a club's short label, the school's name for printing, custom domain, footer) were tried the same way, a key and Escape after the page moved to another working folder's course: none has H1's fault. Each box shows the new course's own text at once, and what was typed is in the first course's file (run `fix595-red`, a throwaway probe).

### Which tests have been seen red

Run `fix595-red` (the old behaviour put back) is good for these only: `testAnEditBelongsToTheFileItWasBegunIn`, `testTheBoxFitsInItsRow`, `testTheHeadingsLookGreyWhileTheSwitchIsOff` (its text colour), `testRemoveFromTheRowMenuWhileTyping`, `testChoosingAnotherRowTooSelectsBoth` and `testClickingAnotherRowWhileTypingSelectsThatRow` (in an earlier shape).

It was NOT a valid red for `testAnotherWorkingFoldersCourseNeverTakesAHeadingBeingTyped`, `testTheCourseReadAgainKeepsTheHeadingBeingTyped`, `testClosingTheWindowWritesTheHeadingBeingTyped`, `testQuittingWritesTheHeadingBeingTyped`, `testSwitchingAppWritesTheHeadingAndTheRowGoesOn`, `testEscapeInTheRowGivesBackWhatWasThere` and `testAddingWhileARowIsSelectedKeepsTheNewRow`: they stopped before the row was open, or before a row was selected, because a click in the test did not arrive. They open the row from its menu now.

Those seven have never been seen red for their own reason. Nor have the later ones: `testWhatHappensWhileTypingLeavesWhatTheContractSays`, `testTurningTheSwitchOffWhileTypingKeepsTheName`, `testEscapeAfterSwitchingAppWritesWhatWasThere`, the two undos in `testRemoveFromTheRowMenuWhileTyping`, and "no row is highlighted" in the grey test. The steps of `testHoldingTheMouseButtonOnAnotherRowSelectsThatRow` were seen red against the broken version (the edit ended at once: C selected, not B) and green against the fix in a small program built from the real view and list files with a stand-in `Course`, not yet as the test itself.

### What Windows must copy, complete

Start from this branch's head. Everything is in `contracts/`; nothing here is a rule of its own.

1. `shared-rules.json` → `courseSettingsWording`: `myProgressHeader`, `myProgressInclude`, `myProgressHeadingsLabel`.
2. `myProgress.settings`, all of it: `where`, `switch`, `list`, `gestures` (nine parts), `whenAnEditEnds`, `whatEndsAnEdit`, `whoseEditItIs`, `removingTheLast`. Run as tests: `order.cases`, `cases`, `whileTypingCases`, and `myProgress.headings.cases` for what counts as the same heading.
3. `CourseConfiguration.SuccessCriteriaHeadings` answers the three defaults when the teacher has none. The list needs a reader of his own rows only, or it writes Plantoir's three as his.
4. The switch shows `IncludesMyProgress(1)` and writes ONE plain boolean, not the per-section way `include_curriculum_coverage` is written.
5. `savingSettings.whenAChangeIsWritten` for the list's key: held while a row is typed in; `leaving` for closing, switching app, quitting and another working folder. An edit that changes nothing leaves an absent key absent.
6. Tests of the same shapes as `MyProgressSettingsTests`' window tests: another working folder's course with the same code (a key, and Escape, after the change); the course read again keeps the row; a click on another row, then −; Remove from the row menu while typing (two steps); + with a row selected; close, quit and switch app mid-row; the switch turned off mid-row; Escape in the box, and Escape after switching app (it writes); the press on another row and its release apart; the box inside its row; the headings grey while the switch is off, in the platform's own disabled text colour.
7. Undo of a removal selects the rows that came back; Redo removes the same ones.
8. Stale text to change with it: the "#595" comments in `CourseConfiguration.cs` and `documentation/12-windows-app.md` ("read-only … the switch and the list are #595"). No `NamedGapLedger.cs` row names #595.

## A heading already in the list stays, marked (ruling 188, 2026-12-23)

Built from `vm-tools/briefs/2026-12-23-page6-FACTS.md`, section B. The rule is `myProgress.settings.whenItRepeats`; the sentence `courseSettingsWording.myProgressHeadingRepeated`.

- **When it is marked.** Only when the edit would have ended. HIG, Text fields, read live 2026-12-23: "The appropriate time to check the data depends on the context: when entering an email address, it's best to validate when people switch to another field". Entering data: "provide feedback as soon as you detect a problem"; so the mark goes at the keystroke that puts it right. Lists and tables says nothing about a wrong cell. Feedback: "When status feedback is available near the items it describes, people get important information without having to take action", so no alert.
- **The sign.** The one mark (`RefusedEntry`, #1154); see the last part of this file.
- **VoiceOver.** The sentence is announced when the mark comes and is the box's hint; the sign itself is hidden from it.
- **Not saved.** A repeat has never reached the settings (`renaming`, `adding` leave the list as it was), so closing and quitting have nothing to write. `closeTheEdit()` is for whatever cannot leave the row open.
- What happens when another row is acted on: see the next part (ruling 207, 1a).

What Windows must copy, besides the list above:

1. `courseSettingsWording.myProgressHeadingRepeated`, with the OTHER row's spelling in it.
2. `myProgress.settings.whenItRepeats`, all of it, and the changed `whenAnEditEnds`.
3. `cases` with `marked`, and `whileTypingCases` with `marked`, `returnFirst`, `clickFirst`, `type` and `goesAway` (how: `casesHow`, `whileTypingCasesHow`).
4. The one mark (#1154) in the box, and the sentence under the list; the sentence announced when it comes, and as the box's help text for a screen reader.
5. The setting is held only while a row is being TYPED in. A marked row does not hold it, or the removal beside it would not be written.
6. Tests of the shapes of `testAHeadingAlreadyInTheListStaysMarkedAndIsNotSaved`, `testRemovingOtherRowsBesideAMarkedOne`, `testAddingBesideAMarkedRow`, `testAMarkedRowSavedLetsAnotherBeSaved`, `testAMarkedRowWaitsForTheSwitchAndIsDroppedWithTheWindow` and `testVoiceOverHearsWhyTheRowIsMarked`.

## A marked row waits, and the one mark (rulings 206 and 207; #595, #1154; 2026-12-23, evening)

Started 21:23, hard stop 01:23. HIG, Entering data, read live 2026-12-23: "When you verify values as soon as people enter them — and provide feedback as soon as you detect a problem — you give them the opportunity to correct errors right away."

- **Several rows may be open** (`SuccessCriteriaHeadingsList.openRows`): one being typed in at most, the others marked. After each change of the list every marked row is asked again; what repeats nothing is saved as Return saves it, a step after the act's own. The list tells `SettingsAutosave` itself, so the steps come apart.
- **One sentence for each heading repeated**, not for each row: two rows repeating one heading say it once.
- **The binding asks the list for the text**, not the value the box was drawn with: with the drawn value, Return straight after typing gave the old name back (run g1, two tests red).
- **The mark** is `RefusedEntry`: a modifier for the box and a plain red sentence. It announces its sentence when it appears or changes.
- **Decided here:** what is typed in a box that can be marked starts at the leading edge (a form sets it against the trailing end, where the mark is), always, so nothing jumps when the mark comes. Course code was so already.
- **Not marked**, because no change to the box puts it right: a rename, copy, group or section that failed when tried, a busy course, a copy already in the school year, a service that did not answer, a token not saved. These keep the stop sign.
- **Custom domain** (page five, item 3): the box keeps what was typed (`CustomDomainField`); the setting goes back to the last good one as before.
- **Roll Over's box is not here**: it is on `issue/957-roll-over-custom-domain`. When that line and this one meet, `RollOverDomainStep` takes `.refusedEntry` on its box and `RefusedEntry.sentence` under it, and a row in `RefusedEntryTests`. `assist-wording.json` > `rollOverDomainNotPossible` and `courseSettingsWording.customDomainNotPossible` are the same words.
- Seen red with the product broken (run `red`): the contract's while-typing cases, `testRemovingOtherRowsBesideAMarkedOne`, `testAMarkedRowSavedLetsAnotherBeSaved`, `testTheRealDomainFieldKeepsWhatWasTypedMarked`, the outline in `testTheMarkIsDrawnInTheBox`. The other new tests have only been seen green.

What Windows must copy, besides the lists above:

1. `myProgress.settings.whenItRepeats` and `gestures` as they are now, and `whileTypingCases` with `waiting`, `finishes` and `switchOff`.
2. `refusedEntry`: one shared style for every box in `boxes`, and `notMarked`. Narrator says the sentence. Boxes: those of the Mac, by the same list.
3. `savingSettings.customDomainAtTheEndOfAnEdit`: the changed `rule`, and `markedCases`. `cases` and `canBeAnAddress` are unchanged. A Windows test that expects the BOX to show the last good address must change.
4. `courseSettingsWording.customDomainNotPossible`.
5. Cloudflare Account ID: the mark in place of the caution.

Looked at in a scratch build with its own state folder (dark appearance): New Course with a code already there; in Course Settings "I can" renamed to "learning goals", marked, the old "Learning goals" clicked, then −: the list and the file hold "learning goals". The other boxes were not looked at.

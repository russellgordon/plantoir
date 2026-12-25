# #1068, packet 223-E: every change left part of the way (rulings 223.6 and 223.8)

**Invariant: whatever change stopped part of the way, the teacher reads its own title, what is done and what is left, and has Not Now, Put Everything Back and Finish.**

## Premise check (tree 1d27d6e22)

- B2c is in. `ChangeLeftPartWay.title(of:)` answered nil for everything but a whole unit and Get Ready; `rows(of:standing:)` already counted for the other four; the banner reads the same title. As the packet says.
- `saidFor` and its note ("before the owner") were as the packet says.
- **One thing the packet does not say:** `UndoLeftPartWay.standing` counted FILES. A page Make Room gives a new name to is two files when the unit's numbers have a gap, and a file already taken away read as still to do.
- When the step could not be found again on its list, these changes still said "Only part of …" with a hidden file's name, or "Nothing was changed". They now say the title alone, as Get Ready does.

## Where the pages are named: ONE place

- **The view:** `mac-app/QuartzTeachers/Views/Helpers/ChangeLeftPartWayMessage.swift`, `ChangeLeftPartWayMessage`, given the change and nothing else. `StoppedChangeAlert`'s `message:` shows it.
- **The list of names:** `ChangeLeftPartWay.rows`, each a `Row` whose `says` is `.pages([String])`, `.count(Int)` or `.words(String)`. It is a list of names until it is said.
- **The words:** `ChangeLeftPartWay.Row.value`, the only place that joins the names ("Unit 3, Day 1 and Day 2"), for the view and for an assistant.

(Answered since: ruling 224.1, a table, packet 224-A.) If page ten's question 1 is answered "counts": `rows(of:standing:)` gives `.count` for published and hidden, one line. If "a table": the view draws `Row.says`' names. The system's alert shows only text in its message, so a table needs a sheet of its own or the alert's accessory view; the names are ready for either. Nothing of a table is designed here.

## Interface (Apple's HIG, read live 2026-12-24)

- Alerts, Content: "Write a title that clearly and succinctly describes the situation." Each change has a title of its own. "If the title is a complete sentence, use … appropriate ending punctuation." Each ends with a full stop.
- Alerts, Content: "alerts display a title, optional informative text, and up to three buttons." Three, unchanged.
- Alerts, Buttons: "Always place the default button on the trailing side of a row or at the top of a stack." Finish, as B2c has it.
- Sheets, Best practices: "Display only one sheet at a time from the main interface." The alert is over the command's own sheet, as before; no new sheet.
- Lists and tables, Best practices: "Prefer displaying text in a list or table. … the row-based format is especially well suited to making text easy to scan and read." This speaks for the owner's point about names run together; it is his to answer (page ten).

No new control, no confirmation, no explaining line.

## What was built

- The titles, from the contract, in the course's own word. The model reads the class form, as for every other answer.
- A page is counted once, by the name it will have. It is done when that file holds what the step wrote and its old name is gone (`UndoFileChange.newPlace`, said by `JournaledStep.remove(_:nowAt:)`; no op and no line of the Undo list changes).
- Put Everything Back and Finish needed no change. The tests compare every page of the section with what it was, and with a course where the change never stopped.

- **A hidden file that is gone is never named** (`2026-12-24-review-b2c-win.md`, M1). "Only part of …" is gone for the changes of 223.6 and 223.8. It is still said for one page by itself, the links checklist and Roll Over, and Plantoir's own tries can have tidied away the hidden file it names. The error now names only files still there (`UndoLeftPartWay.namingOnlyWhatIsThere`, in `makeTryingAgain`, which every such change goes through); the contract's sentence without `undo.wording.keptBesideIt` is what is left. Nothing coined.

## What Windows owes (223-G copies from here; if B2c's Windows half has not started, it builds these from the first)

`contracts/shared-rules.json`, `undo.savesOfSeveralPages.whenPuttingBackFails`:

| Key | Mac | To do on Windows |
|---|---|---|
| `wording`, nine new keys: `onlySomeTickedPublished`, `onlySomeTickedHidden`, `onlySomeNamedPublished`, `onlySomeNamedHidden`, `onlyPartlyDuplicated`, `roomOnlyPartlyMade`, `onlySomeReDated`, `onlyPartlyAdded`, `severalOnlyPartlyAdded` | `ChangeLeftPartWay.Wording` | Key by key |
| `saidFor`, `titleCases` (16) | `ChangeLeftPartWay.title(of:noun:)` | Run the cases. One page by itself has none: it is 223.7 |
| `rows`, four new: `duplicated`, `madeRoom`, `reDated`, `added` | `rows(of:standing:)` | Done, Still to do, Likely cause; counted |
| `countCases` (5), `countCasesHow`, `rows.note` | `UndoLeftPartWay.standing` | Count pages, not files. The planner must say where a renamed page went |
| `saidForNote`: a step not found again | `AssistToolRunner.refusedWhenTheSaveStopped` | The title alone |
| `asSentences.cases`, a third | `asSentences`, `inTheClassForm` | The model reads the class form |
| `windowsUntilItsHalf` | None | Take the object out |
| None: M1 of the Windows B2c review | `namingOnlyWhatIsThere` | Name no hidden file that the tries have tidied away, in one page by itself and `AssistWorkspace.LinksChecklist.cs` 357 |

Places: `AssistWorkspace.cs` where `PartWayWhat` is used for Publish, Hide, Make Room, Re-date and Add Class; `AssistWorkspace.MenuDuplicate.cs`. `assist-wording.json` `publishStoppedPartWay` stays until one page by itself (223-F and 223-G) is done, and for the changes neither ruling names (curriculum mentions, Class Dates, How I Teach, the links checklist).

## Where this met 222-H (`issue/1068-the-backup-could-not-be-saved`)

- `StoppedChangeAlert.swift`: the two lines of `message:`. 222-H changes the `.alertLook(…)` line just under them, so git may ask: keep both.
- `AssistToolRunner.swift`: only inside `refusedWhenTheSaveStopped`, where 222-H has nothing. `SectionVerbSheetLastStep.swift` is not touched.
- `shared-rules.json`: other blocks.

## For the owner

- **Links to Hidden Pages, left part of the way.** Its press still says "Only part of the pages you ticked was changed before this stopped: …" with a hidden file's name, and Done. Ruling 223.6 names Publish Pages, Hide Pages and an assistant. Proposed: the same message, "Only some of the pages you ticked were published.", with its rows and buttons. Not built.

## Set aside

- "The class was only partly added." and Duplicate from the menu are changes of one file, so a stop part of the way needs the file system itself to fail at one moment; the words are there, and are tested as words.
- The plan of Make Room passes over a page whose new name is taken: it is no page of the change, so no row counts it (#1151 names it).

## Tests

`ChangeLeftPartWayTests` (eight new, five changed). Rows that must fail: `vm-tools/guest/223-e-mustfail.json` (16).

Seven of the eight seen red, then green; `testOnePageByItselfHasNoTitleHere` pins what was already so. Last run: 172 tests in ten classes, 0 failures, 1 skipped. `ClubWordsTests`, `StoppedChangeAlertTests`, `AlertIconShownTests`, `AlertLookTests`, `MakeRoomForClassesTests` and `UndoMakeRoomLinkedPageTests` were green in the run before the hidden-file fix, and not run after it. No picture was taken: the alert's rows are read from the alert itself in `testTheAlertHasItsThreeButtons`.

NOT measured: a drive really taken out, macOS 15, VoiceOver.

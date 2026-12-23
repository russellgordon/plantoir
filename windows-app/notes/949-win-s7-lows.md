# 949 Windows S7 lows (ws7lows)

Started 22:18; hard stop 00:18 (120 minutes). Base 14e36f706.

1. S7c1 LOW 1: DONE. `UndoNewWebsiteAfterRollOver.QuestionAfter` returns null when the judged answer names no course (Mac: `EditUndoCommands.swift` 920). The fallback to the step's own course is gone: the judged course is the step's.
2. Re-dating review LOW 1 and "noted": DONE. A rollover from the menu is named "rolled the section over to a new year", whatever the website answer; every other re-date "re-dated N classes and what they use" (1: "class"; 0: "re-dated what the classes use"), counting classes whose date was written.
3. LOW 2: DONE. From the menu with the dates already right, one entry under that same name. Beyond the item as written, following the Mac (`onlyTheHalvesMovedAway`, `AssistToolRunner.swift` 6060): both menu paths leave the kept copies of the website's records and leftovers out of the entry. The window keeps both halves.
4. LOW 3: DONE. The comment in `UndoRolloverStepTests` states the rule, and the test asserts the timetable still holds the new meetings.
5. Sweep of tree 48 (the trail when the question could not be shown): PARKED, nothing built. The Mac has no line for it: `showTheNewWebsiteQuestion` (`EditUndoCommands.swift`) is an app-wide `NSAlert.runModal()`, which answers Delete or Keep, and its trail has four words only (`UndoNewWebsiteAfterRollOver.Answer`). Windows still writes "offered, kept", beside its diagnostic line when `ShowAsync` throws; a closed window or no XamlRoot leaves no other line.

Review follow-up (started 22:37):
- LOW 1: DONE. `ApplyReDate`'s reply counts only pages whose date was written, classes and the pages they use alike; two `reportedCounts` cases are run through the tool ("every class moves", "only hidden").
- FOUND by running the other three, not changed (the plan, not the count; Windows' tests only ever fed these cases' counts to the sentence):
  - Order. Windows takes the classes in order of their PRESENT dates (`ClassPages`, `AssistWorkspace.cs` 343-349, used by `PlanReDate`); the Mac by unit and day (`numberedClasses`). In "some classes already on their days" (Day 1 on 2026-09-08, Days 2 and 3 still on last year's dates) Windows gives Day 1 the LAST meeting, 2026-09-14, and re-dates all three; the contract expects Day 1 to stay. "the reported failure's shape" fails the same way.
  - Pages a class brings. Windows moves one by its class's own shift (`ShiftMaterials`), the Mac to its class's day (`SectionReDatePlanner.swift` 200-236). In "classes already on their days, a page one brings moves" Windows moves nothing.
- LOW 2: DONE. A re-date's line in `list_recent_changes` ends " in ICS3U Section 1"; "undo that" keeps the bare clause.
- Seen, not changed: when every date was DECLINED, Windows says "Every page ... is already on the day it should be." before the declined sentence; the contract (`reportedCounts`, last case's why) and the Mac (`sayingWhatWasReDated`, `anyDeclined`) say the declined sentence alone.

Must-fail rows: `vm-tools/guest/949-ws7lows-mustfail.json`, 9, not run by the writer.

Proof (vmb, 565814b46): seen red on 9ae200ffb, 12 of 73; then every class that touches today's undo, a rollover or a re-date, 793 passed, 1 skipped, 0 failed; the app project builds.

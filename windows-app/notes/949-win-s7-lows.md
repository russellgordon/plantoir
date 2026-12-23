# 949 Windows S7 lows (ws7lows)

Started 22:18; hard stop 00:18 (120 minutes). Base 14e36f706.

1. S7c1 LOW 1: DONE. `UndoNewWebsiteAfterRollOver.QuestionAfter` returns null when the judged answer names no course (Mac: `EditUndoCommands.swift` 920). The fallback to the step's own course is gone: the judged course is the step's.
2. Re-dating review LOW 1 and "noted": DONE. A rollover from the menu is named "rolled the section over to a new year", whatever the website answer; every other re-date "re-dated N classes and what they use" (1: "class"; 0: "re-dated what the classes use"), counting classes whose date was written.
3. LOW 2: DONE. From the menu with the dates already right, one entry under that same name. Beyond the item as written, following the Mac (`onlyTheHalvesMovedAway`, `AssistToolRunner.swift` 6060): both menu paths leave the kept copies of the website's records and leftovers out of the entry. The window keeps both halves.
4. LOW 3: DONE. The comment in `UndoRolloverStepTests` states the rule, and the test asserts the timetable still holds the new meetings.
5. Sweep of tree 48 (the trail when the question could not be shown): PARKED, nothing built. The Mac has no line for it: `showTheNewWebsiteQuestion` (`EditUndoCommands.swift`) is an app-wide `NSAlert.runModal()`, which answers Delete or Keep, and its trail has four words only (`UndoNewWebsiteAfterRollOver.Answer`). Windows still writes "offered, kept", beside its diagnostic line when `ShowAsync` throws; a closed window or no XamlRoot leaves no other line.

Review follow-up (started 22:37):
- LOW 1: DONE. `ApplyReDate`'s reply counts only pages whose date was written, classes and the pages they use alike; the `reportedCounts` cases are run through the tool, all but "classes already on their days, a page one brings moves" (next line).
- FOUND, not changed: that case expects the page to move to its class's day; Windows leaves it, since `ShiftMaterials` moves a page by its class's own shift (0 days here), where the Mac dates it to the class (`SectionReDatePlanner.swift` 200-236). No Windows test ran the case before.
- LOW 2: DONE. A re-date's line in `list_recent_changes` ends " in ICS3U Section 1"; "undo that" keeps the bare clause.
- Seen, not changed: when every date was DECLINED, Windows says "Every page ... is already on the day it should be." before the declined sentence; the contract (`reportedCounts`, last case's why) and the Mac (`sayingWhatWasReDated`, `anyDeclined`) say the declined sentence alone.

Must-fail rows: `vm-tools/guest/949-ws7lows-mustfail.json`, 9, not run by the writer.

Proof (vmb, 565814b46): seen red on 9ae200ffb, 12 of 73; then every class that touches today's undo, a rollover or a re-date, 793 passed, 1 skipped, 0 failed; the app project builds.

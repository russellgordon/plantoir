# 949 Windows S7 lows (ws7lows)

Started 22:18; hard stop 00:18 (120 minutes). Base 14e36f706.

1. S7c1 LOW 1: DONE. `UndoNewWebsiteAfterRollOver.QuestionAfter` returns null when the judged answer names no course (Mac: `EditUndoCommands.swift` 920). The fallback to the step's own course is gone: the judged course is the step's.
2. Re-dating review LOW 1 and "noted": DONE. A rollover from the menu is named "rolled the section over to a new year", whatever the website answer; every other re-date "re-dated N classes and what they use" (1: "class"; 0: "re-dated what the classes use"), counting classes whose date was written.
3. LOW 2: DONE. From the menu with the dates already right, one entry under that same name. Beyond the item as written, following the Mac (`onlyTheHalvesMovedAway`, `AssistToolRunner.swift` 6060): both menu paths leave the kept copies of the website's records and leftovers out of the entry. The window keeps both halves.
4. LOW 3: DONE. The comment in `UndoRolloverStepTests` states the rule, and the test asserts the timetable still holds the new meetings.
5. Sweep of tree 48 (the trail when the question could not be shown): PARKED, nothing built. The Mac has no line for it: `showTheNewWebsiteQuestion` (`EditUndoCommands.swift`) is an app-wide `NSAlert.runModal()`, which answers Delete or Keep, and its trail has four words only (`UndoNewWebsiteAfterRollOver.Answer`). Windows still writes "offered, kept", beside its diagnostic line when `ShowAsync` throws; a closed window or no XamlRoot leaves no other line.

Seen, not changed: `ApplyReDate`'s sentence to the teacher counts a class that was only hidden (its date already right) as re-dated (`classes`, `AssistWorkspace.cs`); the Mac counts only dates written (`SectionReDatePlanner.swift` 326-333).

Must-fail rows: `vm-tools/guest/949-ws7lows-mustfail.json`, 7, not run by the writer.

Proof (vmb, 565814b46): seen red on 9ae200ffb, 12 of 73; then every class that touches today's undo, a rollover or a re-date, 793 passed, 1 skipped, 0 failed; the app project builds.

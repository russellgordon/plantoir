# #1146: the window test

`NewCourseClubBoxUITests` (UI target, real keys, `IsolatedLaunch`; not opt-in):
- `testTheClubBoxFollowsTypingAndAPickedSuggestion`: "chem" ticks the box, SCH3U typed unticks it, "chem" ticks it again, SCH3U picked from the list unticks it.
- `testATeachersOwnTickOfTheClubBoxIsKept`: a teacher's tick stays while ICS3U and "chem" are typed and when SCH3U is picked.

Product code unchanged: the fix (the tick worked out, never a copy) was already in dev.

- Run 2026-12-24 on macOS 26, the teacher's Plantoir closed: once, then ten times in a row, 20 of 20 passed. The old fault did not show.
- Seen red with the rule broken by hand (`ClubCodeRule.isTicked` answering false for the code; `changeCourseCode` forgetting the teacher's choice): both tests failed. Not in the must-fail rows, because `mac-proof.py` runs the unit target only.
- Outside the gate, as the whole UI target is.

# #1146 on Windows: the club box, tested through the window with real keys

- Follows typing and a picked suggestion: `NewReferenceCourseUiTests.InNewCourseTheClubBoxFollowsTheCodeTypedAndPicked`, on `issue/827-reference-shelf-seen-win`. Not repeated here.
- A teacher's own tick kept through typing a course's code and picking one: `NewCourseClubBoxUiTests.ATeachersOwnTickOfTheClubBoxIsKeptThroughTypingAndPicking`.
- No product change. The code box tells the panel a moment after the last key, so each check that the box did NOT move waits first for the names of the code just typed.

Written, not built.

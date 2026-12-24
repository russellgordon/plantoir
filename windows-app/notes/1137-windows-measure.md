# #1137 on Windows: an Undo pressed just after entering a box is not lost

A measurement on `dev` 7eb114a4c, 2026-12-23, in VM B with the Mac under heavy load. No code changed. The probe is `vm-tools/guest/win-1137-measure.ps1`.

**How.** The box is entered with Shift+Tab, then End, a, Left, Right, b, Ctrl+Z. At 0 ms all of it is one `SendInput` call, so nothing can come between; otherwise the keys follow after 20, 50 or 100 ms. Right is the box showing the first letter only. A lost Undo would show both letters.

| Box | 0 ms | 20 ms | 50 ms | 100 ms |
|---|---|---|---|---|
| Course Settings, Course name | 20 of 20 | 20 of 20 | 20 of 20 | 20 of 20 |
| New Course, Course name | 20 of 20 | 20 of 20 | 20 of 20 | 20 of 20 |

At the end `course_config.json` held what the box showed, and so did the course New Course made.

**Entered by a click instead** (New Course, same rounds): 20 of 20 right after 20 ms and after 50 ms. At 0 ms 5 of 20 were right, and in the other 15 the box still showed its first text: no Undo was lost with its typing kept. Most likely the keys were handled before the click and went to the control left (not looked into). In Course Settings the click at 0 ms gave that 20 times of 20; its later delays were not measured by click, because the box had scrolled off the screen.

**Why not here.** The text box's own Undo handles Ctrl+Z, and nothing of Plantoir's has to start listening first.

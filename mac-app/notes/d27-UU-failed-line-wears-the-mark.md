# A line that says something failed wears the red circle (ruling 282.2)

Replaces ruling 221.2's "without the sign". Contract: `shared-rules.json` → `savingSettings.refusedEntry.notMarked` (the key keeps its name: such a line marks no BOX).

- Mac: `StatusColour.blocking.sentence` before the words, as one `Text` (it wraps as a sentence, VoiceOver hears the words alone); `FailedLine` where the words can be selected and copied (Class Dates, and Schedule a Deploy when the course's settings could not be read), the circle beside them.
- Windows: `StatusColour.WithItsMark(line)`; `WithItsMarkWhenItFailed(line)` for a line that says other things too, with `SayItFailed` or `WearThatItFailed`. The circle is `RefusedEntry.Mark`, two glyphs in InfoBar's own two colours; it no longer grows with Windows' text size, which cut it off.
- No sign, as before: a refused entry's sentence, said again beside Create Course or not; "Tick a course" in the import; why a deploy cannot be scheduled as chosen; on Windows also Class Dates' three "Please…" sentences and New Course while the folder is being got ready.
- Windows, Rename Unit Word: "Looking over the course's pages…" is quiet grey in a line of its own, as on the Mac.
- Apple, read live 2026-12-27, Color, Inclusive color: "Avoid relying solely on color to differentiate between objects, indicate interactivity, or communicate essential information."
- Must-fail: `d27-UU-mustfail.json`.

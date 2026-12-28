# The messages that say a whole part cannot be shown wear the red circle (#1229, ruling 288.5)

Written, not built: no machine. One invariant: "Unit Plans Can't Be Shown", "The Map Can't Be Shown" and "Help Can't Be Shown" wear the shared red circle above their title, alike on both computers (`shared-rules.json` → `problemMarks.kinds`).

- The circle is `StatusColour.MarkAboveATitle`: `RefusedEntry.Mark` at 40, centred, so its colours in light, dark and a contrast theme, and its silence for Narrator, are the other circles'.
- Planning and Help: `PlanningTabView.CannotBeShown`, which is `Words` with the circle put first. The Help window's sentence is therefore the third part (`CannotShowSentence`), and is still what Narrator is told as it appears.
- The map: the Coverage tab has one title for "No Coverage Map Yet" too, so its circle shows only while `FaceKind.CannotShow`.
- Changed knowingly: `HelpCannotBeShownTests.TheWordsWearNoMark` (ruling 274.1's drawing) is now `TheRedCircleIsAboveTheTitleAndTheSentenceIsWhatIsTold`.

Proof: `vm-tools/guest/e28-1229-proof.json`. The pictures it takes: `unit-plans-cannot-be-shown` (and `-in-light`, `-in-dark`, `-in-a-contrast-theme`), `the-map-cannot-be-shown`, `help-cannot-be-shown`.

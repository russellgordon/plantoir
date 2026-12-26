# Which subject tip, and when (#1194, piece LM), the mac's logic

2026-12-25. Contract: `shared-rules.json` → `tips.subjectTips`, rulings 235.1 to 235.4 and 237. No view: nothing on screen tells `TipsModel` of a subject tip's place yet, so none comes until piece VM.

## What was built

- `PlantoirTip`: the eleven after the eight, `Audience.subject`, their words and buttons, and `waitsFor` on the four whose feature is not finished.
- `SubjectTips.tip(forCourseCode:)`: the whole code is found in a province's list first, and only then is a table asked. British Columbia's codes are looked up whole. One letter or number after a complete Ontario code is a school's ending.
- `SubjectTips.tipWithItsPlaceReady(in:)`: which subject tip's place is ready in a window. Not for a club, a course kept for reference, or a tip that waits. VM fills in a `SubjectTips.Window` and gives the answer to `.tipPlace`.
- `TipRules.tipToShow`: the general tips first, then a subject tip. It no longer returns early for a teacher of neither audience, which is every teacher at 2.1 who began before it.
- `tipToFollow` did not change: a subject tip is followed as any other.

## When a feature that a tip waits for is finished

Take its `waitsFor` out of the contract and its case out of `PlantoirTip.waitsFor`. The place loop in `TipsContractTests` changes nothing: it takes the waiting tips from the contract.

## Windows must match

- The whole code is found before its first three letters are used: BAND, CHEM and ICS9U get none, and British Columbia's MDMD-12 is not mathematics.
- A school's ending is Ontario's only: MSTAT12E gets none.
- A subject tip is asked about after the general ones say none, a teacher at 2.1 included.
- A new teacher's subject tip waits until the quick start tip was seen or its feature used.
- A tip with `waitsFor` never has its place ready; the general rule itself does not ask.
- French is "in French already" when Language and region begins with `fr`.
- The word "Python" stands in one tip's text, approved; a test that scans the tips' words has to leave that one tip out. No mac test scans them.

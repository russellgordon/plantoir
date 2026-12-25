# The assistant adds to the connection the page has (#1070, rulings 145 and 234, piece S, Mac)

How it works: `documentation/09-mac-app.md`, "What the assistant adds".

- `CurriculumConnectionPage.adding` and `hasAConnection` follow `with_expectations` in `scripts/test_folded_curriculum_connection.py` step for step, over the rewrite's own lines. The searches for `%%curriculum-start%%`, `%%curriculum-end%%` and `## Things to do` anywhere on the page are gone (`### Things to do` was cut in two).
- Both tools refuse a class page in `AssistWording.curriculumConnectionsGoOnActivities`, on the page's place in the course, before the page's text is read for the plan and before any copy.
- "They are wrapped in the curriculum markers..." is said only when a connection was made.
- `assist-wording.json` has the sentence, with a `staysClass` reason; Windows' `WindowsOnlyWording` row went in the same commit.
- The tools' names, descriptions and arguments do not change, nor does `undo-action-steps.json`. The support log has no new line.

**Under judgement, nothing built.** A marked block that opens with other words, such as "Today's work points here:", or with the expectations straight under the marker. Before: the expectation was added at the end of that block, because the Mac looked for the end marker. Now: the contract's rule does not count it as a connection, so the page gets a connection of its own and the old block stays. Windows does the same.

**Differs from Windows.** Nothing in what is written or said. The plan carries the course's form, read with the course at the call; the plan made again after the copy is the one written.

**Rejected.** Looking for the markers as well: a second test of what a connection is.

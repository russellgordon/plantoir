# The assistant adds to the connection the page has (#1070, rulings 145 and 234, piece S, Mac)

How it works: `documentation/09-mac-app.md`, "What the assistant adds".

- `CurriculumConnectionPage.adding` and `hasAConnection` follow `with_expectations` in `scripts/test_folded_curriculum_connection.py` step for step, over the rewrite's own lines. The searches for `%%curriculum-start%%`, `%%curriculum-end%%` and `## Things to do` anywhere on the page are gone (`### Things to do` was cut in two).
- Both tools refuse a class page in `AssistWording.curriculumConnectionsGoOnActivities`, on the page's place in the course, before the page's text is read for the plan and before any copy.
- "They are wrapped in the curriculum markers..." is said only when a connection was made.
- `assist-wording.json` has the sentence, with a `staysClass` reason; Windows' `WindowsOnlyWording` row went in the same commit.
- The tools' names, descriptions and arguments do not change, nor does `undo-action-steps.json`. The support log has no new line.

**With the owner (Review 18, finding 49): the lists that open "Today's work points here:".** Plantoir for Windows wrote them up to v1.9.3, and the contract's rule does not count one as a connection. The Mac adds inside such a list, above its end marker, as it did before, and that is unchanged until he answers: `CurriculumConnectionPage.hasAnOlderList`, for that exact line straight under a start marker, on a page with no connection. Windows' half starts a connection of its own there.

**Changed behaviour to know of.** Any other marked block with no connection's heading (a list of links, the Ministry's own words, an expectation straight under the marker) was added to, because the Mac looked for the end marker. Now the page gets a connection of its own and the block stays, as on Windows.

**Differs from Windows.** The older list, above. Nothing else in what is written or said.

**Rejected.** Looking for the markers as well: a second test of what a connection is, and the example content has over a hundred marked blocks that are something else.

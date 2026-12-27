# The assistant adds to the connection the page has (#1070, rulings 145 and 234, piece S, Windows)

**Written on a machine that builds nothing: not built, not run.** How it works: `documentation/12-windows-app.md`, "What the assistant adds".

- `CurriculumConnectionForms.HasAConnection` and `WithExpectations` follow `with_expectations` in `scripts/test_folded_curriculum_connection.py` step for step, over the rewrite's own `PageLines`. The search for `%%curriculum-start%%` and `%%curriculum-end%%` is gone.
- An empty line now stands between two expectations added at once, as on the Mac.
- A new connection goes in front of a LINE that begins `## Things to do`, not wherever those words stand (`### Things to do` was cut in two).
- The class page test is made on the page's place in the course, as Course Settings' rewrite makes it, so a class page of another section named by its path is refused too.
- The answer says the expectations are in the curriculum markers only when a connection was made: one that was there may have none.
- One code typed two ways ("a2.2, A2.2") is added once, as on the Mac.
- The tools' names, descriptions and arguments do not change. The support log has no new line.

**The Mac must match**
- The rewrite's own test of a connection, for the plan's `hasBlockAlready` and for the write. No search for a marker.
- After the connection's last line; `>` lines and `> ` in a box; above the end mark; a page's last line with no line end.
- `## Things to do` at the start of a line only (`thingsToDoHeading` is found anywhere today).
- The class page test before the page is read, on its place in the course; the same answer from both tools, with no copy, step or write, and no Go.
- "They are wrapped in the curriculum markers…" (`AssistToolRunner.addCurriculumMentions`) only when a connection was made.
- `AssistWording.curriculumConnectionsGoOnActivities`, so that `assist-wording.json` gets that key, and a reason in `staysClass`. Then, in the same commit: delete Windows' `WindowsOnlyWording` row of that name (`ContractTests.cs`), and `assistant.onAClassPageIs` in `shared-rules.json` no longer says the words are held there until then.
- `contracts/README.md`'s "until then the assistant writes a connection listed in full even into a folded course" goes when both halves are in.

**No `NamedGapLedger` row.** The pieces file had the Mac first, with a row Windows then removes. Windows came first, so the sentence is held against `shared-rules.json` by `CurriculumMentionsTests`, and the row in `WindowsOnlyWording` goes red the day the Mac's key arrives.

**Changed behaviour to know of.** A marked block that opens with other words, such as Windows' own "Today's work points here:" from before #1039, was added to; the contract's rule does not count it as a connection, so such a page now gets a connection of its own and the old block stays.

**Rejected.** Looking for the markers as well, for those old blocks: a second test of what a connection is, and the example content has marked blocks that are lists of links or the Ministry's own words.

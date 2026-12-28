# The handouts skill: which ruling each changed line rests on (#859, #896)

Branch `help/859-handouts-skill`, started 2026-12-25 06:46 (hard stop 08:46).
"November" is the owner's comment on #859 with his rulings of 2026-11-15 and
16 (parts A, B, C). "December" is his comment there with rulings 1 to 14, of
2026-12-20 to 23. "Measured" is the comment on #896 of 2026-11-13. His
comments of 2026-12-18 and 2026-12-20 were already in the skills (7a244fdc3).

## `plantoir-handouts/SKILL.md`

| Section | What changed | Ruling |
|---|---|---|
| 2 | Solutions never on the site, never in `Media`, never a `printPdf`, at any time; the unit plan may hold them; practice-test full solutions are for students | November A1 |
| 3, 13 (Warmup) | The key's pages match the question copy's; `\answerroom` | December 9 |
| 6 | The marking key in grey: `\markflag`, `\markernote` | December 11 |
| 6 | Two files; what full solutions are | November A2, A3 |
| 6 | Side notes in full solutions are red: `\stepnote` in `Quiz.tex`, with an example; the handout's `\sidenote` stays blue | November A3 |
| 7 | Three roles; the audit; the reviewer's brief | November C |
| 8 | Tectonic's installer described; a refusal by Windows; the Fontconfig line; no network; the join's extra download; `python` or `py`; `pdfinfo` | Measured on #896; the refusal in one plain sentence is his ruling of 2026-11-14 there; "try at home" is his ruling 3 of 2026-11-13 on #859 |
| 12 | The arch's "feet" is gone (also in `plantoir-math-graphs`) | November B6 |
| 13, Task cards | Graph first; "Which one fits?"; the five rules for an answer | November B2, B3; B1, B4, B5, B6, December 14 |
| 13, Warmup | Room before page count; the same look each day | December 7, 8 |
| 13, Summary | Short; two or four pages; no large blanks, sections may split; tables kept; varied numbers; the thing named | December 1 to 6 |
| 13, Exercise | "a one-page warmup" is no longer an example of a page limit | December 7 |
| 15 | The formula and the solid's name; layout shown, each result under its drawing; notes set one way | December 13, 12, 10 |

The other skills: `plantoir-test-authoring` (November A1, A2, C),
`plantoir-page-authoring` (November A1, C6; December 1, 4),
`plantoir-printing` (November A1). Help: `test-authoring` and
`handouts-with-assistant` name the second file and the "never, even after".

## Where two rulings meet

- November B7 (each page of a summary holds a whole topic) and 2026-12-20 (no
  section split) both give way to December 3, which says it replaces the rule.
  B7's lone table carried over to the next page is still a fault.
- December 3 names `\needspace`; the skill says `\roomfor`, the starters' form
  of it, because `\needspace` ends pages early on a ragged bottom.

## The starter and the checker

- `Quiz.tex`: question 1 now has room to work, each answer sits in a slot,
  and both copies are one page and line up (looked at, 80 dpi).
- `check_handout.py`: `solutions-on-page` and `full-solutions` are new;
  `answers-in-media` knows full solutions. A file is taken for a quiz's or
  test's solutions by its name alone (November A1: "whose name marks it as a
  test's solutions"), so one that says worksheet, exercise, homework, handout,
  warmup, review or practice is let through unless it also says test, quiz or
  exam. A practice test's full solutions pass; its marking key does not.
- Tests: `scripts/test_handout_starters.py`, two new; seen red against
  `origin/dev`'s skills (the pins and the macros).

## Not done here

- #859's rulings of 2026-11-13 on the programs (Plantoir sets Tectonic up on
  the teacher's yes; its own page viewer in place of Poppler) are app work and
  are not on `dev`. Section 8 keeps its routes for both programs.
- The ` ```tikz left scale=1.5 ` form waits for #1116 and #1117, both open.
- #896: Smart App Control's verdict on a fresh Windows machine.

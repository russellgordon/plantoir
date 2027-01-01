# The skills say the tint ruling and both arrowheads (#859, a part)

**Invariant: `plantoir-handouts` and `plantoir-math-graphs` say that every axis has an arrowhead at both ends and that a tint must still show inside an answer box, and every axis they show an assistant obeys the first.**

- **The axes** (the owner, 2026-12-31: "the axes (everywhere) should have arrows on both ends"): `plantoir-handouts` section 12 and `plantoir-math-graphs` section 4. The `gridgraph` style in `starters/Handout.tex` and the two patterns that repeat its preamble drew one arrowhead (`-latex`); it is now `latex-latex`, and the axes run 0.25 cm past the grid at both ends. The two `axis` examples in `plantoir-math-graphs` had no arrow setting.
- **Not ruled:** the axes of a graph that models a context and starts at the origin. The skills say to ask the teacher; `contextgraph` is unchanged.
- **The tint** (2026-12-28): `plantoir-handouts` section 16 and `plantoir-math-graphs` section 3. The three reserved tints are unchanged: the shipped blue, `#BED7F5`, is deeper than the `#CFE0FB` the ruling measured inside an answer callout.
- **A `tikz` fence only:** functionplot draws its own axes, so pattern A (the parabola beside its parent) was checked and cannot carry the rule.
- **On a page:** `plantoir-page-authoring`, "Colours that mean something", says the tint ruling in one sentence.
- **What holds it:** `printablePages.agentGuidance.mustSay`, which now has a `plantoir-math-graphs` key; both apps' suites read it against both written homes, so there is no new code on either platform. `test_every_axis_shown_has_an_arrowhead_at_both_ends` in `scripts/test_handout_starters.py` reads every axis the skills show; `test_the_graphs_skills_tint_is_the_handouts_skills` holds the blue in `plantoir-math-graphs` to the handouts skill's.

# Batch J: assistant skills (#1057, #1061)

Started 2026-12-22 23:51, hard stop 00:36.

**#1057.** `plantoir-page-authoring` section 5: an exercise page's solutions go
in a folded `> [!answer]- Answers`, each answer starting with its question
number in bold; never a title of only numbers. The kind is `answer`, as in the
teacher's rule, not `solution`. A page with `printable: true` keeps the printing
skill's untitled box under each question or part, because the answer key labels it by
number. Section 22 points at the rule. Three phrases in
`printablePages.agentGuidance.mustSay`. The new example has its claim in
`verify.sh` 6n, which fails on an example without one.

**#1061.** Section 16 gains "Screenshots of software" with the issue's figures
(1150 points wide, panes hidden, no wrapped code, label sizes, `|400` or `|300`
for a small window, the 720-pixel check). Section 9 says a line of code fits
about 85 characters. The figures are the issue's; none was measured again here.
Four phrases in `mustSay`. No new example, so no new claim in 6n.

No build and no screen used. The pins were seen missing, then present, by a
script that folds white space as `mustSay.rule` says. The Mac
(`PrintablePagesTests`) and Windows (`AgentGuidanceSkillPinsTests`) tests read
the same key at run time; neither was run here.

**6n's first gate run failed on the new claim.** The example was right; the
check was wrong. The site builder writes a callout's own title with a space
after it (`<p>Answers </p>`), and the check looked for `<p>Answers</p>`. It now
allows the space. Proved on the examples built with Quartz in
`quartz-teacher:dev-test`: the old check fails on example 5, the new one passes.
That build had none of the launcher's settings, so nine other examples fail in
it, before and after alike; the whole of 6n is the gate's.

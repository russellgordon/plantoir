# The plot block is taught (#1093, piece F)

**Invariant: every sentence about plots in Help and in the assistants' skill is true of the code, and every block shown is one Plantoir draws.**

- **The assistants' skill** (`support/agent_guidance/skills/plantoir-math-graphs/SKILL.md`, section 11): which block for which plot, all ten kinds with a pattern, every setting, a CSV file, how quartiles and outliers are found, when to write `data: hide` and `outliers: no`. `plantoir-page-authoring`, `plantoir-printing`, `CLAUDE.md` and `AGENTS.md` point at it. Both apps carry the whole of `support/agent_guidance`, so there is nothing to build for Windows.
- **Help:** a page of its own, `help/pages/statistical-plots.md`, whose id is the one the tip Show a statistical plot opens (#1194). `figures`, `diagrams-from-text` and `subject-mathematics` link to it. The outline has 106 pages and one more picture to take, `statistical-plots-1`.
- **The ready-made course MDM4U:** Two-Variable Statistics has a scatter plot with its line of best fit and the residual plot of the same eight students, the data that Regression and Inference Practice already uses, so its equation (3.54x + 49.2) and its residual at 7 hours (about -4) agree on both pages.
- `scripts/test_plots_are_taught.py` reads every plot out of the skills, Help and all the ready-made courses, works each out, and draws each when the engine is there (`PLANTOIR_VENDOR_DIR`). It also holds that every kind and every setting is named in the skill and on the Help page, so a new one cannot be left out of either.

The tip still has `waitsFor: "#1093"` (the contract, `PlantoirTip.swift` and its Windows twin). It does not show until that mark comes off, on both platforms together.

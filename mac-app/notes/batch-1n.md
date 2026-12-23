# Batch 1n: assistant skills (2026-12-23)

- **#1080** `plantoir-app-recordings`, new: skill, five Swift tools, both root
  files, page-authoring section 16, contract `appRecordingsSkill` and pins.
  Test: `scripts/test_app_recordings_skill.py`, red without the contract and
  routes (6 errors). `frames` was run on a made-up video. `rec` was rewritten
  without its semaphore; `rec`, `mouse`, `nudge` and `backdrop` were compiled
  only, not run, because they take the screen.
- **#859** the owner's rulings of 2026-12-18 and 20, in six skills, the
  starters and two patterns. Tests: `scripts/test_handout_starters.py` (the
  pins, the macros, `test_no_shipped_working_runs_along_one_line`), red first.
- No app code on either platform. The pins for page-authoring and
  test-authoring are read by `PrintablePagesTests` and
  `AgentGuidanceSkillPinsTests`; checked here by a script, not by those suites.

## Fix round 1 (started 13:44, 2026-12-23)

- **H1**: `rec` records one window by its number and `rec windows <pid>`
  lists them; the skill describes only that. New tests seen red first.
- **M1**: three one-line workings in page-authoring (the reviewer's two and
  the slope in section 8) are one step per line; a test walks every skill.
- **L1 to L5**: backdrop order; `frames` writes the last frame whole; the
  tints and macros are in `Quiz.tex`; the tints' values are checked; the
  heading shade is named as not one of the three.
- **Real takes** on this Mac, a small app of our own, five short takes. The
  first failed (the window server assertion, now fixed). Then: only the
  window in every frame looked at, with a magenta window over it and one
  behind it; pointer, clicks and final state show; sheet, popover and menu
  show; the sharing badge replaces the window's buttons.
- Not tried: hiding every other app (section 4 step 2), macOS 15.

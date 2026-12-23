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

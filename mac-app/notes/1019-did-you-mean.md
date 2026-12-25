# #1019, M6 with S3: "Did you mean ICS2O?" (B4b)

- New Course offers a code typed with 0 for O, or 1 for I or L, or the reverse, corrected; `CourseCodeSlip`, `course-management.json` → `courseCode.didYouMean` (19 cases). Nothing changes a code by itself.
- `deploy.sh` and `preview.sh` ask about a zero only when `courses/<CODE>` is not there. So a course such as ICS20 previews, deploys and stops (`--stop`) again.
- The refusal under `--non-interactive` no longer says "once from Plantoir, where you can answer it": nothing there answers it.
- `ICS2O` and `MPM1D`, the drawing's own two codes, are not in the course list (Ontario replaced them); `formerCodes` holds just those two. A question for the owner.
- Not built: New Course without the pump (it needs S5 and S6); a code with a school's ending (MPM2DE), which has no issue.
- `NewCourseQuestionLinesTests`: a real New Course of two sections through the app's runner and its pump, `setup_course.py` run on this Mac by a stand-in `setup.sh`, no website builder. It does not cover the real `setup.sh` or the line passing through `docker exec`: a New Course by hand in the app (or `NewCourseCreatorIntegrationTests` with `INTEGRATION_WORKSPACE`) still owes that, and a first deploy.

## Windows owes
1. `CourseCodeSlip` in Core (swaps, former codes, one code fits, one character meant) with a test that runs the 19 cases, and the sentence with its button directly under New Course's code box, the code in bold; the button does what choosing from the list does.
2. `deploy.ps1` 1173 and `preview.ps1` 209: the zero guard only when there is no folder `courses\<CODE>`. In `preview.ps1` the guard runs before the script moves to its own folder: look under `$PSScriptRoot`. Then the "I see setup data" line needs only its first half.
3. Both: "… once from Plantoir, where you can answer it." goes from the zero question; `Assert-CanAsk` prints no line for an empty one.
4. Tests: the folder is there, not asked, by the app and by hand and with `-NonInteractive`; `preview.ps1 ICS30 1 --stop` with the folder there sweeps ICS30's section.

## Owed
`verify-deploy.sh`, `win-precheck`. Must-fail rows: `1019-did-you-mean-mustfail.json`.

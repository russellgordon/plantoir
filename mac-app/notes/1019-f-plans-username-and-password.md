# #1019, piece F: the unit plans' username, password and last name (Mac)

- `PlanShareSheetStep.usernameAndPassword` shows both boxes while the launcher waits at `unitPlanUsername`. Continue sends the username and hands the password to `ScriptRunner.holdAnswer`, which types it when `unitPlanPassword` is asked. Asked for again, the step opens again, with the username greyed.
- `PlanShareSheetStep.lastName` comes before the launcher runs, and before the course is held: no last name is saved, and the year's marker names no project (`PlanSharing.asksForTheLastName`). The name is held for `teacherSurname`; `deploy.py` saves it, never the app. Try Again uses the name already given.
- What is typed is on `PlanShareRunner`, never in a step. `forgetWhatWasTyped` lets go of it, held answers too, on Cancel, at the end of a run and before the next.
- `deploy.sh` turns the terminal's echo off before it names the username, when the app runs it. `read -s` prints its question first and turns echo off after, so a password typed at once was echoed: 388 of 500 runs, measured. With the change, none of 1,500. The terminal is the run's own, so a Cancel leaves nothing to give back.
- Tests: `PlanShareAnswersTests` (the real `ask_for_the_plan_credential` and Python's `getpass`, each on a real pseudo-terminal), `PlanShareSheetTests`, and `scripts/test_script_questions.py`.

# #1019 I on Windows: no box to answer a script in, and no guessing

- Written, not built. Base: the contract, 335cf1b95.
- **Only a name raises a question.** `ScriptRunner.TakeTheNamedQuestion` reads the script's `PLANTOIR_QUESTION:` line. The three quiet seconds, `QuestionParser` and `CredentialRequests.MatchPrompt` are gone. New Course has its own prompts (`NewCourseCreator.LooksLikePrompt`) and is not part of this.
- **Which dialog.** `ScriptRunner.HasADialogFor`: the task panel's questions by default (`HasADialogInATask`: the two addresses, GitHub's name, the tokens and the account ID), a share's own (`HasADialogInAShare`) from `PlanShareRunner`. `CredentialRequests.For` gives the words by the name.
- **None.** An unknown name, a row nobody answers, or the last name with nothing held: `EndAtAQuestionWithNoDialog` ends the run as a failure. A place of a deploy (`IsPartOfADeploy`, its build included) then says `scriptQuestions.deployWithNoSheet`, through `FailureExplanation`, which is also what keeps the details closed. A preview or a share says what any failed one does. The end's line on the trail has the question's name.
- A question nobody answers exits 3 by itself, so its line can be the last one read, after the run is over, or left without its line end: both are read.
- With `--non-interactive` the line is passed over: the launcher refuses in its own words.
- **A held password** is typed when its prompt is whole on the line being written: the colon `Read-Host` adds to any words. There is no second look after a silence: if PowerShell did not take what was typed, the share waits, and Cancel is there. `PlanShareRunnerTests.TheUsernameAndThePasswordAreAskedForOnce` is the test of that, in the real console.
- **The details** keep Stop, at the right, under the output.

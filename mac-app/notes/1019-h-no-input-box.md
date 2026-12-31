# #1019 H: no box asks a teacher to answer a script (Mac)

- `Scripting/NamedQuestion.swift`: `answeredIn` says which sheet answers each question, by its id; `DeployWithNoSheetWording` is what a deploy says when none does.
- `Scripting/ScriptRunner.swift`: `rememberTheNamedQuestion` opens, types a held answer, or stops. The three quiet seconds, `looksLikeQuestion`, `separateDefaultAnswer`, `mayBeWaitingForInput` and `CredentialRequest.matching` are gone; `CredentialRequest.asked(by:)` goes by name.
- `Views/Console/TaskProgressView.swift`: one `.sheet(item:)` for every kind of question. `Views/Console/TaskConsoleView.swift`: Stop stays; the box and Send are gone.
- `Scripting/MultiDestinationDeployRunner.swift`: a leg stopped at such a question ends the whole deploy, so the panel stays on it.
- The share: `PlanShareSheetStep.plainQuestion` is gone; its file tables are made when `unitPlanLists` is named.
- Tests: `NoInputBoxTests`, `NamedQuestionTests`, `WebsiteAddressAtDeployTests.testAQuestionWithNoSheetStopsTheWholeDeploy`.

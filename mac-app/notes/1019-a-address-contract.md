# #1019, piece A: the contract for the address sheets (both platforms)

- `contracts/shared-rules.json` → `websiteAddress`: the words, which sheet has which buttons, when it is asked, the last name, `suggestedCases` (10), `typedCases` (12), what happens during a deploy.
- `unitPlanning.share.usernameAndPassword`: the one step for the plans' username and password.
- `app-rules.json` → `scriptQuestions.alreadyHeld`, on three rows: `teacherSurname`, `siteName`, `unitPlanPassword`. Ids, facts and scripts are unchanged.
- `classesDatedLater.order` names the address sheet's place, before its own question.
- `scripts/test_website_address.py` runs the cases against `deploy.py`. The apps' own tests come with their sheets.
- No length limit: `deploy.py` has none for a Netlify name.

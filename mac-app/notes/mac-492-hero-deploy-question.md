# #492: the hero's app window answers Deploy's question

Started 2026-12-25, 07:13; hard stop 08:43.

**Ruled** (comment on #492, 2026-10-09): "Russell, 2026-10-09: **option 1** —
the harness presses Keep All and Deploy when the question appears, then
photographs the deploy. Retake the hero in both appearances;
`test3Deploying`'s comment says why the question cannot appear a second time
(the demo folder keeps the record)."

Setting the demo dates ahead was option 2 on the issue, and was not chosen.

**Premise check, on `dev` f6936af5e.**

- `capture.py --app --only test3Deploying` runs
  `MarketingScreenshots.test3Deploying`, which pressed Deploy and waited only
  for the progress. When the wait failed it still saved the picture, so the
  question was filed as `hero-plantoir`.
- The Keep All and Deploy button no longer exists. #694 (2026-10-25) removed
  it because every class now starts ticked and Return, "Deploy Ticked", does
  the same: every listed class is recorded as kept and deployed
  (`shared-rules.json` → `classesDatedLater`). The ruling's effect is built
  with that button.

**Built.** `keepAllClassesDatedLaterIfAsked` (`DeployQuestion.swift`) watches for the question and the
progress together, presses Return if the question comes, and waits for the
sheet to go. Each of its three waits fails with its own message, and then no
picture is saved. Nothing in
`capture.py`, `shots.json` or `folders.json` had to change.

`testReturningToASectionMidDeployShowsTheDeploy` looked for the removed Keep All
button; it now uses the same function.

**Tests.** `website/shots/test_demo_folders.py`, class `DeployPicture`, five
tests that read the source; red before the change, green after. The UI test
files were compiled on the second Mac (run `492-build2`), not run.

**The Cancel at the end (review, 2026-12-25).** Since #988 the test's closing
Cancel click meets "Stop Deploy?". The test did not answer it, so the light
pass's deploy could run on into the dark pass. It now presses Stop Deploy and
waits for the progress to go.

**Known, older than this change, left as it is.** A deploy that ends inside
the four-second wait for a better step is photographed as "Done", and the test
passes. Look at both pictures.

**Owed, with a build and the screen, after the last interface merge.**

1. `python3 website/shots/capture.py --app --only test3Deploying`, on a demo
   folder whose ENG2D section 1 has no `later-classes-kept.json`, so that the
   light pass meets the question and the dark pass does not. This really
   deploys the demo site.
2. `python3 website/shots/capture.py --hero`, and both appearances looked at.
3. The UI test `testReturningToASectionMidDeployShowsTheDeploy`, run once.

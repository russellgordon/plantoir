# The record after Cancel at Deploy (#1068, ruling 240.3)

- **What was missing.** Classes unticked at Deploy are hidden first, and Cancel over a front page that could not follow publishes them again. The activity record said that they were hidden, then "cancelled", whether they came back or not.
- **One event, two sentences:** `unticked classes after Cancel at Deploy` in `activityTrail.mustRecord`, with nine cases. How many were published again; or how many are still hidden, and which, named by `ClassesDatedLater.placesLine` as for a scheduled deploy.
- **Where.** `takeBackTheHide` in `LaterClassesAtDeployAnswer.swift` is the one way a hide is taken back there, so the line is written there, before the question's own line.
- **The pages are read again first.** A taking back can fail because somebody else published one of the classes. Only those students cannot see are counted and named; with none, nothing is written.

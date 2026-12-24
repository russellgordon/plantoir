# #870, the Mac half: a folder Plantoir cannot list counts as changed

Invariant: a folder that cannot be listed counts as changed, so a deploy never trusts a stale build.

## Built
- `deploy.sh`, `pages_or_clock_ask_for_a_build`: the walk's `find` failing is `pages`.
- `ScheduledDeploy.oneShotCommand`: the same in the scheduled deploy's shell. The issue did not name this reader; the contract's `readers` does, and it had the same fault.
- `BuildFreshness.newestChangeDate`: an error handler on the enumerator; the answer is then `Date.distantFuture`. `changedSince` is also asked by the Coverage tab, which therefore reads such a course as changed too.
- Not one: a hidden folder that cannot be listed, a course folder that is not there, a folder gone since its parent was read. No link code.

## Tests, seen red first (all three readers answered "reuse")
- `ReuseTheLastBuildTests.testAFolderThatCannotBeListedCountsAsChanged`, `.testAHiddenFolderThatCannotBeListedIsPassedOver`
- `scripts/test_build_freshness_reuse.py`, `DeploySHAsksTheSameQuestion`: `test_a_folder_that_cannot_be_listed_is_a_change`, `test_a_hidden_folder_that_cannot_be_listed_is_not_one`, `test_a_course_folder_that_is_not_there_is_not_one`

The folder is closed BEFORE the build starts: closing it changes its own change time, so closing it afterwards builds with or without the fix.

## The shared contract case: NOT added, for the merge
`windows-app/Plantoir.Tests/FreshnessCases.cs` `Apply` throws on a `do` it does not know, so the case would turn `ReuseTheLastBuildTests.TheAppsAnswerIsTheContracts` red until Windows has the new verb. The Windows rule itself is already held by `ReuseTheLastBuildTests.AFolderThatCannotBeListedCountsAsChanged`.

The case, for `contracts/app-rules.json`, `buildFreshness.reuseTheLastBuild.cases`, before "never built":

```json
{
  "name": "a folder that cannot be listed",
  "changes": [ { "when": "beforeTheBuildStarted", "do": "denyListing", "path": "notes" } ],
  "expect": "build",
  "because": "pages",
  "why": "What is in it is unknown, so the last build is not trusted (#870). Denied before the build started: denying it afterwards changes the folder's own change time, which builds anyway."
}
```

With it, in the same tree:
1. `casesShape`: add "denyListing (the folder's permission to be listed taken away; the runner gives it back before it cleans up)".
2. `knownLimits`: the sentence "No case here holds it yet; each reader has a test of its own." goes.
3. `FreshnessCases.cs` `Apply`: `case "denyListing"`, the deny rule `AFolderThatCannotBeListedCountsAsChanged` makes, removed again before `Dispose`.
4. `scripts/freshness_cases.py` and the Swift `apply` already know the verb by `chmod 0`. On Windows `chmod` does not stop a listing: the Python runner there needs `icacls <folder> /deny <user>:(RD)` or a skip that says why.
5. The two Swift every-case tests must give the permission back (`setAttributes` 0o755) before `tearDown`, or the scratch folder stays.
6. The count of cases, if the README census gives one.

## Owed
`verify.sh` and `verify-deploy.sh`: `deploy.sh` changed.

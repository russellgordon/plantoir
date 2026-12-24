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

## The shared contract case: added with the Windows half
"a folder that cannot be listed" in `contracts/app-rules.json`, `buildFreshness.reuseTheLastBuild.cases`, with the verb `denyListing` in `casesShape`. Each runner takes the permission away, asks, and gives it back.
- Mac (`ReuseTheLastBuildTests.swift`) and Python (`freshness_cases.py`): `chmod 0`. Skipped, saying so, as root; Python also on Windows, where `chmod` does not stop a listing.
- Windows (`FreshnessCases.cs`): a deny rule on listing. The case runs in `ReuseTheLastBuildTests.TheClosedFolderCasesAreTheContracts`, skipped where a deny rule does not stop the account (an administrator over SSH, as on the PC): run it in a VM. `BuildFreshness` has no seam for its listing, so nothing stands in for it there.

## Owed
`verify.sh` and `verify-deploy.sh`: `deploy.sh` changed.

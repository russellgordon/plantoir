# Batch 1c: Roll Over tells the truth (#957, #960, #958)

## #957: a new website does not take last year's address

- Rule and cases: `contracts/file-formats.json` → `customDomainSetAside`. Code: `CourseConfiguration.settingTheAddressesAside`, planned into the rollover's one step by `AssistToolRunner.planTheAddressesAside` as an `editJSON` of `custom_domains`.
- **Set aside, not deleted:** the address moves to `custom_domains.set_aside.section<N>`. Nothing reads it; it is kept because the ruling says "set aside", and Undo's own list does not last for ever.
- **By destination.** Only the address of a website the section LEAVES goes. A Cloudflare address typed ahead of the first Cloudflare deploy is for the new website, and stays.
- Nothing is said about it to the teacher: no words were ruled.

## #960: a record of a host no longer used

- `DeployCommand.sectionIsPinned` counts only hosts in `allDeployDestinations`; cases in `rollOverSheet.recordsThatCount`. The contract's old case (a stale record still asks) is replaced, since the ruling reversed it.
- A folder-only course sends "same", so its stale record stays in place. A course on another web host sends "new", and the record is set aside with the rest.
- A stale record that cannot be read or moved is not reported: "deploying it will still replace last year's website there" would be untrue.

## #958: not built, because the fault is gone

Measured 2026-12-23 (`RollOverLeavesItsWebsiteTests.testAFragmentThatCannotBeMovedNeverLeavesLastYearsPagesCounted`), on `dev` before this batch:

- A LOCKED fragment refuses the whole rollover, because the rollover is one step since #899 U3b. Nothing changes, and the reply is: "Nothing was changed: The file “20260601T120000Z-netlify.json” couldn’t be saved."
- A fragment that cannot be READ is skipped, as the issue says, but every reader of the record skips it too, so its pages are not counted.

So the approved banner ("Section 1 may still count last year's pages as published.") has no state to show in. Showing it would mean letting a rollover go ahead without the fragment, and keeping a note of which one is owed.

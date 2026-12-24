# #957 on Windows: Roll Over asks what to do with the custom domain

Started 18:59 on 2026-12-23; hard stop 20:29. VM B. Base: `issue/957-roll-over-custom-domain` 2b5542126 (the Mac half and the contract) with `batch/1c2-roll-over-960-958-win` ad3285231 merged in.

## Already done before this

- Course Settings open meanwhile: `CourseConfiguration.RebaseOn` and `KeepOnlyTheAddressesTyped` (#949 E4) take the file's addresses one at a time, and `SettingsAutosave.PutRight` puts a half-typed box back to the FILE's domain. Tests only here.
- `SetCustomDomain` carries an older bare string on. Removing one left an empty entry for the section; `RollOverCustomDomain` takes that out too.

## Built

- `RollOverCustomDomain` (the rule) and `RollOverSteps` (which step is showing, held by its service), the Mac's rule for rule.
- The dialog (`SectionVerbDialog`): Continue, Back, Cancel in Windows' order (primary, secondary, close).
- The menu's tools run in another process, whose binder drops an argument no schema declares: `Program.cs` reads `custom_domains` from the call for the length of one call, as it does a copied class's source, and only the menu's server uses it.
- That other process writes the settings, so the window reads the course again in every window on the folder: after the rollover, and after Delete Website put a domain back.
- `roll_over_section` is refused the same way, before the copy.
- Undo: the `editJSON` of `custom_domains` is skipped with the website records, both ways.

## Waiting for Russell, so unchanged

"Undo Roll Over to a New Year", the trail's "last year" lines, `rolloverIsOnANewWebsite` and the sentences that name an internal file, as on the Mac.

## The contract still owes

`ClubNounTests.EveryClassSentenceInTheContractHasAClubFormOrAReason` is red: `rolloverWebsiteQuestion` and `menuRollOverKeepWebsiteLine` say class, with no club form and no reason in `staysClass`. The Mac has the same test. Two club sentences (or two reasons) settle it; then `RollOverWords` takes them by the noun.

## Window tests

`SectionVerbsUiTests.RollOverOntoANewAddress…` is new. The older `RollOverAsksAboutTheWebsite…` had gone stale before this: its record named no site (a record needs one since #949 S7b3a), and the copy's file name now ends `_shared-media`. `AddClass…` in the same class looks for the copy by the same old name and was not run.

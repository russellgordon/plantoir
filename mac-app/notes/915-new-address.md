# #915: a new address when rolling over (piece 3l-3)

Started 05:29 on 2026-12-24, hard stop 07:49.

**Invariant:** a class rolled over to a new address never deploys onto a website that already exists.

## Premise
The question, both answers and the custom domain step had already merged (1c, 1c2, 3h). What was missing: the word's box, the deploy path, and the guard's removal. The guard's case `aNewWebsiteWouldReuseItsAddress` and its sentence are gone.

## Choices made while building
- The **whole name** is stored with the word, not the word alone: the app cannot see the surname `deploy.py` would add, and the address shown must be the address made. The name also holds if the deploy happens in January.
- The box is drawn under A new address and before The same address, as drawing i1 has it, so where a word is needed the two choices are two one-button radio groups.
- A section with no record but whose next deploy would go on with an old website by its name is now asked the question (it was told "a new website is made", which was not true).
- HIG read live, "Text fields" (tutorials/data/design/human-interface-guidelines/text-fields.json): "it can also be useful to include a separate label describing the field" (label above, grey example inside); "match the size of a text field to the quantity of anticipated text"; "when creating a user name or password, validation needs to happen before people switch to another field" (a used word is marked at once).

## What Windows must build (3l-4)
Contract: `shared-rules.json` -> `subjectMenus.rollOverSheet.addressWord` (new), `cases` and `factKeys` (new fact `aNewNameIsWaiting`), `websites` (one fewer), `customDomain.assistantsCases`, `lastStep.cases`; `assist-wording.json` (four keys in, `menuRollOverANewWebsiteWouldReuseItsAddress` out); `assist-cases.json` (first `parsed` family, `address_word` in `re_date_classes`); `course-management.json` (one row of files outside the section); `file-formats.json` (`firstDeployMarkers.theNameForANewWebsite`).

1. `Core/Assist/RollOverFromTheMenu.cs`: the four-fact rule; drop the reuse value, its count and `RollOverLastStep.cs`'s and `RollOverCustomDomain.cs`'s use of it; read each record's `name` AND `word`, the current one first, then those set aside, the newest first.
2. A twin of `Models/RollOverAddressWord.swift`: settled, base, name, used, address, the file's place and text.
3. `Views/SectionVerbDialog.cs`: the box under A new address, letters and digits only as typed, at most 12, example, address line, the one mark for a used word; the go button grey until the word can be used; judged again at the go button and at the plan, since a deploy may have happened meanwhile.
4. `AssistWorkspace` / `UndoNewWebsiteAfterRollOver`: write or remove the file in the rollover's ONE step (rules `file` and `goesAway`), so Undo takes it back.
5. `Plantoir.Mcp/PlantoirTools.cs`: `address_word` on `re_date_classes`; without a usable one, the three paragraphs in `assistants`; the built-in window's sentence with a comma.
6. `ReferenceCopier.cs` removes the copy's file; `OneSectionRestore.cs` has the new row, left as it is.
7. `deploy.py` is shared: nothing to do.

Red on Windows until then: `RollOverFromTheMenuTests`, `RollOverCustomDomainTests`, `RollOverLastStepTests`, `ContractTests` (wording keys, tool surface, phrasings, files outside the section), and any test naming `MenuRollOverANewWebsiteWouldReuseItsAddress`.

## A real publish check (`verify-deploy.sh`, Cloudflare)
Not run. Deploy a section; set its record aside as a rollover does; leave `section<N>.address.json` with `<old name>-fall`; deploy again with `--non-interactive`. The upload must go to the new project, the old address must still show the old page, and the new record must carry `word`. Both projects must be removed afterwards.

## Set aside
- A host taken away and added back within the year without a rollover: the deploy goes on with the old Cloudflare website by its name (already documented for #960).
- A same-named project made on another computer, or for a course removed and made again (accepted known limit).
- Cloudflare may give a project a `pages.dev` address with extra letters when the name is taken by another account: the address shown is then not exact.
- A custom domain that is kept: "Students will open ...pages.dev" shows the website's own address, before the next step asks about the domain.

## Ruled since (ruling 209, 2026-12-24)
- 209.5, the assistants' reply when a word is needed and none usable was given: the three sentences now in `rolloverNeedsAWord`, `rolloverSayTheWord` and `rolloverUntilAWordIsChosen`.
- 209.6, Help: the second website, in "What the name is made from" of `help/pages/site-address.md`.

## Questions for Russell
The assistants' reply when the word is already used, as built and not ruled: "This section already has a website with that word. Choose another." / "Say “roll this section over onto a new website, winter”." / "I have not changed which website this section deploys to — deploying it will still go to the old website. Ask me to roll it over again if you would like to choose." The example is the next unused one of fall, winter, spring, summer, fall2.

## Proof
Python: the new class seen red without the `deploy.py` change (four of six), then green. Mac: the listed classes green on this Mac; the first Mac tests were written after the code and were not seen red, so `vm-tools/guest/mac-915-mustfail.json` is owed a run; the tests for the review's findings were seen red first (2026-12-24, 06:07), the reference copy's and the kept waiting word's excepted, which pin what already held. The sheet was drawn in a test and looked at in three states; that caught a one-button radio group losing its grey line, which `fixedSize` in `rollOverChoices` puts right.

## Changed after review: Windows must match

Review: `vm-tools/briefs/2026-12-24-review-915.md`. All in `shared-rules.json` unless named.

- `subjectMenus.rollOverSheet.addressWord.assistants`: once a word is taken the reply is `rolloverStartedANewWebsiteFromTheMenu`, or `menuRollOverNotDeployedYet` for a section on no website; the example is no longer always "fall".
- `...addressWord.exampleWords`, `exampleCases` (new).
- `...addressWord.saidCases` (new), and `assist-cases.json`, the first `parsed` family (`fills.address_word`, `becauseNotThis`): a closing "please" is never the word.
- `...addressWord.goesAway`: The same address removes the file when the course no longer deploys to Cloudflare.
- `...addressWord.domains` (new): custom domain choices are carried out for a section on no website too.
- `...addressWord.trail` (new): "; a short word in its address"; `activityTrail.mustRecord`, "section started a new website", `carries`.
- `...addressWord.layout`, `fullCases` (new): a full box refuses the new letter where it is typed.
- `...addressWord.settledCases`: one row more, a letter and a separate accent (both dropped).
- `savingSettings.refusedEntry.boxes`: "Roll Over: the short word for a new address".
- `contracts/README.md`: four facts, 9 cases.

Changed again for ruling 209.5 and the ",please" fault:

- `assist-wording.json`: `rolloverNeedsAWord`, `rolloverSayTheWord` (both fill `{example}`), `rolloverUntilAWordIsChosen` (new). `rolloverWebsiteNotDecided` stays for its other uses and for the used-word reply.
- `...addressWord.assistants`: the reply with no usable word is those three; the used-word reply is unchanged.
- `...addressWord.saidCases`: two rows more, ",please" (no word) and ",fall,please" ("fall"), with no space after the comma.

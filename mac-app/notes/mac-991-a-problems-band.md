# #991, the Mac half: the band, and Help's item

**Invariant.** No build, deploy or opened section raises the new-problems alert or the Links to Hidden Pages list by itself; a band at the top of that section's page says so.

## Apple's Human Interface Guidelines, read live on 2026-12-23
- Alerts: "Use alerts sparingly." and "Avoid using an alert merely to provide information." The new-problems alert and the Help item's alert both only informed.
- Feedback: "Consider integrating status feedback into your interface. When status feedback is available near the items it describes, people get important information without having to take action or leave their current context."
- VoiceOver: "Inform VoiceOver when visible content or layout changes occur." Each line is announced once, when it appears or its words change.
- The menu bar: an item without dots, since the Help item asks for nothing more.

## How it works
- `SectionFindingsBand` draws two lines from two sentences. `SectionDetailFindings.swift` says where they come from and what the buttons do.
- Problems line: `SectionProblems.unansweredCount`, memory only, worked out when a record is read. A row is new until an answer covered it, so the line stays when the next build finds the same problems (R43-60). What an answer covered is `seen` in the answers file (`sectionProblems.band`, with `sequences` for both platforms).
- Hidden pages line: the offer on disk less an answer that covers it (`linksChecklist.offeredWhen.bandCases`). Not Now answers nothing (R43-61). Dismiss writes the answered file, one Undo step as Not Now's was.
- The count and the list are the same rows because the shared builder now offers only hidden pages that a page students can see links to (R43-62, R43-66). `dependsOn` is always empty; the apps' code for rows under rows (#385) is no longer reached by a new build.
- The links checklist's marker comes after the problems marker in a build, so it moves `markersArrived` too: the band follows any run in the app.
- The one alert left on that view for this is a repair's outcome, after a press on the Problems tab.

## Rejected
- Keeping "new" as the last build's `changed.new`: the line would vanish at the deploy after an ignored preview.
- Comparing `firstSeen` with the time of the last answer: a deploy's refusal lands in the same record, with the same time, and would never show.
- Dropping indirect pages in each app: two copies of one rule, and the marker's count would disagree with the list.

## Fix round 1 (started 15:25 on 2026-12-23, hard stop 17:25)

The review is `vm-tools/briefs/2026-12-23-pm-review-991.md`.

- **M1.** Dismiss is a step of its own, `dismissHiddenPagesLine`. After its Undo or Redo the window shows the section's page (`EditUndoCommandsModel.itsResultIsOnTheSectionsPage`), and every page on the folder reads the line again (`undoResultsShown`). HIG, Undo and redo, read live 2026-12-23: "Show the results of an undo or redo." and "highlight the result of each undo and redo to keep people from thinking that the action had no effect".
- **M2.** Review… and the menu bar's item ask one rule, `SubjectMenuRules.startOfYearGroupWaits`, through `WorkspaceModel.startOfYearGroupWaits`. The section row's own menu item keeps its reason line; it has no line for an Undo under way, so for that moment the row's item alone is live, as before.
- **M3.** The count lives in `SectionProblems.shared.hiddenPagesLinked`, beside `unanswered`. A page opened again, or a second window, starts from the line it had, so nothing is announced twice.
- **M4.** `testNothingABuildFindsOpensByItself` holds that `reviewTheHiddenPages` is named in `Views` only where it is defined and as the band's button; `testOpeningTheSectionAndABuildOpenNoList` drives the real page.
- **L1 and ruling 161.** The assistant's sentence: "A line on {course} Section {section}'s page offers to publish them."
- **L2 to L5.** Doc 09, the contract's prose, the README row and the builder's comment no longer describe an alert.
- **Ruling 152.** Edit reads "Undo Dismiss" and "Redo Dismiss"; Publish keeps `answerTheLinksChecklist` and its name.

Rejected: a reload in each window with the count still in the view (the first body would again report no line, and VoiceOver would hear it again); renaming the shared key (a real Publish would read "Undo Dismiss").

## What Windows must copy

The contract is changed in the branch's two contract commits. Change nothing under `contracts/`.

1. **Words.** `sectionProblems.words` loses `alertTitleOne`, `alertTitleSeveral`, `alertMessage`, `alertAlsoGoneOne`, `alertAlsoGoneSeveral` and gains `bandOne`, `bandSeveral`, `dismiss`. `linksChecklist.wording` gains `band`, `bandOne`, `review`. Red until then: `SectionProblemsWording.cs`, `SectionProblemsContractTests.cs`, `ProblemsTabUiTests.cs`, `WindowRules.cs`.
2. **The assistant's sentence** (ruling 161): `AssistWording.LinksIntoHiddenPagesWillBeOffered` in `AssistWording.Meetings.cs`. Red until then: `ContractTests.cs`, `LinksIntoHiddenPagesWordingTests.cs`.
3. **The problems line.** `sectionProblems.band` (was `alert`): `cases` (6), `sequences` (8). `ProblemsAcknowledgements.cs` gains `seen`, read and written with the other two lists under its `Gate`.
4. **The hidden pages line.** `linksChecklist.offeredWhen.bandCases` (7). Not Now answers nothing; Dismiss answers the whole offer; Publish answers what the list showed. Today `AssistWorkspace.NotNow` (`AssistWorkspace.LinksChecklist.cs`, 743) writes the answer as an `answerTheLinksChecklist` step: it must stop. Not Now writes no answer and makes no Undo step, only its trail line (`NoteLeftHidden`); Dismiss takes over the write, under `dismissHiddenPagesLine`, and doc 12's words about Not Now change with it.
5. **Undo of Dismiss** (ruling 152). Action key `dismissHiddenPagesLine`, made by `sheet`, one `writeFile`: `undo-action-steps.json` (last step), `undo-traces.json` (6 new traces at the end), `undo.menuTitleCases` (1 row). Add it to `UndoMenuAnswer.cs`, to the steps list and own-JSON table in `UndoActionStepsOnWindowsTests.cs` (the same members as `answerTheLinksChecklist`), and give `LinksChecklist.cs` a second key beside `AnsweredActionKey`. Publish in the list keeps its key.
6. **Where Undo and Redo of Dismiss go.** The section's page, never the course's settings (`UndoResultShown.cs`, as a deploy's step does), and the line comes back or goes at once in every window on the folder.
7. **When the lines are read.** Both build markers from any run in the app, a run ending, the section shown, the window activated, the list closed, and an Undo or Redo. Never while drawing. The counts are kept for as long as the app is open, not by the page.
8. **Greying.** Review… is greyed by the rule its menu item is: any section of the course deploying (from a window or by the assistant), a rename of a folder, of the course or of the word for a unit, a restore of the course, an Undo or Redo moving part of it. Dismiss is never greyed.
9. **Narrator.** One announcement per line, when it appears or its words change; not when the section is opened again, nor for a second window.
10. **Remove, do not adapt.** `RaiseTheProblemsAlertIfDueAsync` and its queue, `ClaimTheAlert`, `ReleaseTheAlert`, `TheChecklistWaits`, `TheChecklistGoesAtOnce` and the ten-second wait, `OfferTheLinksChecklistIfWaiting`, `ChecklistsWaiting`, `FolderProblemsDialog.NewProblems`. Keep the dialog for what a repair did, and today's-class question.
11. **Trail.** "answered the line about new problems: {answer}", with Show or Dismiss; the list's occasions are "from the band" and "from the menu"; pages left hidden say Dismiss, Not Now or some unticked.
12. **The offer.** `dependsOn` is always empty in a new build; the shared Python brings it. `publishCases` v. is answered with Publish.
13. **Publishing and Deploying (HIG D14).** The Help item stops opening a dialog and opens Help's page, with no dots in its name: `ExplainPublishingAndDeploying` and its menu line in `MainWindow.Menus.cs` (148, 744), automation id `publishingAndDeployingExplained`, `MenuBarUiTests.cs` (102 to 108), doc 12's two lines. The page is `publish-and-deploy` in `help/outline.json`. Windows' Plantoir Help opens `https://plantoir.app/support/`, not a page of Help, so its writer must find that page's address in the web copy (`help/README.md`: plantoir.app at `/help/`) and see that it is live before the release. Once nothing reads `publishingAndDeployingExplained`, it leaves the contract and both apps in the merged tree.
14. **Help's own files.** `linksReview`, `newProblemsShowButton`, `newProblemsDismissButton` in `help/controls.json`, and the item in `help/menu-paths.json`, are `windows: null`: fill them.
15. **Tests to match by name of what they hold.** Undo and Redo of Dismiss stay on the section and move the line; heard once over three openings; a build and an opening open no list (the press is given only to the button); Review… waits whenever its menu item does; the contract's cases and sequences.

### Runs of fix round 1
Red with the review's behaviour put back: M1, M2, M3, the menu names, the recorded step and the M4 source check in one run (22 failures); the M4 page test and the assistant's sentence in a second. Green: 219 tests in 17 classes. Must-fail rows 13 to 18 in `vm-tools/guest/mac-991-a-problems-band-mustfail.json`, not run.

### Set aside
- The row's own menu item is live for the moment an Undo moves part of the course, while the menu bar's and Review… are greyed.
- The review's own list stands, unbuilt.

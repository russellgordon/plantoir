# Batch 1h: Mac menus and alerts (#1008, #525, #1025)

Started 13:30 on 2026-12-23, hard stop 16:50. Branch `batch/1h-mac-menus-alerts`
from `origin/dev` 7eb114a4c. The how and why are in
`documentation/09-mac-app.md` ("Waiting for Obsidian to close (#1008)",
"Left where they are", and D48's paragraph for #1025).

HIG pages read live before the work: Alerts, Sheets, Progress indicators,
Menus, Context menus, Lists and tables.

## Fix round 1 (from 14:43, hard stop 17:13)

The review is `vm-tools/briefs/2026-12-23-pm-review-1h.md`. Rulings 143, 144
and 157.

- Obsidian not running and the course cannot be added: no link is handed over
  (`FolderActions.open` answers `.notAdded`); the tries and the alert follow.
- The column test drags only once the window has said it has updated, and fails
  by name if it has not.
- One wait in a window (`ObsidianWait.state`): Cancel, a later press and
  Obsidian closing each stop the sheet that is not yet up.
- Ruling 157: after Cancel, Obsidian is opened again only if it closes within
  60 seconds.
- The rename's write of Obsidian's list is atomic; a list whose `vaults` is not
  an object is refused, never replaced.
- Remove Scheduled Deploy has an icon of its own in the row's menu.
- A test drives a quit that comes during the wait's first look.
- Ruling 143: action key `changeDeployTime`, "Undo Change Deploy Time".
- Ruling 173: the activity record line `openedAgainAfterCancel` is kept as
  written; since ruling 157 it is written only when Obsidian closed within the
  60 seconds.
- Ruling 174: Help's "Schedule a deploy for later" has the ruled line. The two
  steps it replaces (remove the deploy, then schedule again) and the clause
  that the right-click menu offers only the command that cancels are gone,
  since #525 made them false.

## What Windows copies (complete; replaces the first list)

Contract, copied as one tree:

- `shared-rules.json` → `obsidianNeverClosedUnasked`: `waiting` (new);
  `couldNotOpen` (six words, a note and `factsRule`; `didNotClose`, `notAdded`
  and `ok` are gone); `afterClosing` (5 tries, 0.5 seconds apart,
  `reopensWithinSecondsOfCancel` 60, the rule, fourteen cases, with the new
  `closes` value `notRunning` and the new key `closesAfterCancelSeconds`);
  `trail.openedAgainAfterCancel` and the trail note; `rule` part (2).
- `shared-rules.json` → `activityTrail.mustRecord`, "asked to close Obsidian to
  open a course": `carries` and `why` (prose).
- `shared-rules.json` → `undo.menuTitleCases`: the row `changeDeployTime`.
- `undo-action-steps.json`: `scheduleDeployReplacing`'s `action` is now
  `changeDeployTime`.
- `shared-rules.json` → `subjectMenus`: the item `changeDeployTime` in `items`,
  in `layout.menus` between scheduleDeploy and cancelScheduledDeploy, and in the
  one case with a schedule; `layout.reservedPlaces` is empty;
  `layout.changeDeployTime.title`.

The app, Obsidian (#1008):

1. MOST SERIOUS: `RegistryJsonAfterRegistering` (`Plantoir/Views/FolderActions.cs`)
   catches a parse error and starts a new list, so a list that is cut short is
   overwritten and every course in it is lost. It also drops everything when
   `vaults` is not an object. Both must refuse and leave the file as it is.
2. `RegisterVault` swallows every failure and writes with `File.WriteAllText`.
   It must report failure, and write a file beside the list and swap it in. It
   must also leave a course already in the list alone.
3. Its other callers, the rename (`SidebarPane.xaml.cs`) and Edit > Undo
   (`MainWindow.EditMenu.cs`), must each handle a failure.
4. `OpenInObsidian` with Obsidian not running registers, ignores the outcome and
   opens the link. It must hand over no link when the course was not added:
   that open is the first try, four more follow, then the alert with Try Again.
   Nothing is opened again, since nothing was closed. The assistant's press
   waits for the tries, and says nothing was opened when they all fail.
5. After "Close Obsidian and Open": wait on the end of every Obsidian process,
   with no limit, listening before the first look; the sheet after five seconds
   (ruling 144); Cancel; five tries; the alert.
6. After Cancel (ruling 157): Obsidian is opened again only if it closes within
   60 seconds; at 60 seconds the wait is dropped. One cancellable wait in a
   window, ended by the quit or by the 60 seconds, whichever is first.
7. One wait in a window: a later press takes the earlier one's place, and
   Cancel, a later press or Obsidian closing also stops the five seconds of a
   sheet not yet up. Test two presses with Cancel between them.
8. Trail: `notAdded` also when Obsidian was not running; `notNeeded` only once
   the course has opened (after the tries, if any); no line of this event when
   the tries succeed and nothing was asked.

The app, Change Deploy Time (#525):

9. The item in the Section menu, live only with a deploy set and not on a course
   kept for reference; the row's command loses its time. `SubjectMenuLayout.cs`,
   `SubjectMenuRules.cs`, `MainWindow.Menus.cs`, and `SidebarPane.xaml.cs` near
   line 1276, whose comment there becomes false: change it too. Build it in the same tree or hold it in `NamedGapLedger`. Its row
   icons are already apart.
10. The Undo name: `UndoMenuAnswer.cs` gains `changeDeployTime`, "Change Deploy
    Time"; `TaskScheduling.Step.cs` writes the key "scheduleDeploy" itself, so it
    takes the key from its caller, and `SidebarPane.xaml.cs` near line 1495
    passes `changeDeployTime` when the sheet was opened by Change Deploy Time….
    The assistant and an outside assistant stay `scheduleDeploy`.

Tests that change or go red:

- `ObsidianNeverClosedUnaskedTests`: four (the alert's words, 4 keys become 6
  and `factsRule` skipped, in the machinery-words test as well; the trail lines;
  `CloseAndRegisterWritesNothingUnderAnObsidianThatStayed`, whose
  `CloseAndRegisterAsync` goes). `ObsidianOpenRouteTests`. Add the fourteen cases.
- `SubjectMenuLayoutContractTests` and the `subjectMenus.cases` test.
- `UndoMenuAnswerCasesTests`; `UndoStepContractTests` (line 135) and
  `UndoActionStepsOnWindowsTests` expect `scheduleDeploy` for a replacing step.
- `documentation/12-windows-app.md` says Windows owes #525, and
  `contracts/README.md` that it owes #1008: change both when built.

Help is shared: the line about Change Deploy Time… comes with the tree
(`help/pages/schedule-deploy.md`), so Windows must have the command by release.

#1025 is the Mac's table alone; no contract.

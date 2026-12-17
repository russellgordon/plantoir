# #949 E1d (Windows): a Settings change never waits on the interface's thread

Writer started 04:06 on 2026-12-17; hard stop and hand-back 05:40. Base
`day16/win-next` c92e26dd4 (E1f). Branch `issue/949-e1d-settings-off-the-window`.

## The design (the mac's u7-11, copied)

Every Settings change goes through one door, `AppSettings.ChangeInOrderAsync`:
its turn comes when the change begun before it has ended (a chain of tasks,
`_lastChangeInHand`); then, on the caller's thread, it reads this copy and plans
the change (null: already stored, nothing made); reads the frontmost folder on
the caller's thread (the app's answer looks at windows); makes the step on a
thread of its own (`TaskCreationOptions.LongRunning`, so a wait of up to the
list's live wait never holds a pool thread); then shows it back on the caller's
thread. No GCD-like queue, no polling, no timed wait.

- The public changes are now `...Async` and answer `Task<bool>` (the Account
  ID's commit `Task<AccountIdChange?>`); `ObsidianFigureAddOnsAnswer` is read
  only, stored by `AnswerObsidianFigureAddOnsAsync`; the Obsidian world's
  `Answer` setter became `StoreAnswerAsync`; `StopQuestionWording.SetAskedAsync`;
  `StopQuestionAsking.ChooseStop` answers the change's task (the panel stops the
  task at once and does not wait for the setting).
- The panes await: the control shows the choice at once (the teacher moved
  it); a refused change puts the control back as before (the door writes the
  list's own line, as before); the trail line follows the made change.
- Leaving Settings: `AppWindow.Closing` commits a typed ID, then, with a change
  in hand, cancels the close, awaits `WhenTheChangesInHandEnd()`, and closes.
  Quitting: `AskBeforeQuittingThroughWork` commits a typed ID and waits for a
  change in hand as it waits for a Rename folder's swap (`_waitingForSettings`).

## Runs (VM B)

- Tests first, b68065bea (the door in place, the step still made on the
  caller): the three `SettingsChangeOffTheWindowTests` red (the first change
  refused after the list's live wait: `TwoChangesAreMadeInTheOrderBegun`
  "Assert.True() Failure"; the other two failed the same way). Three
  `StopQuestionsContractTests` deploy-leg tests also failed in that run
  (`ACancelOnceALegIsAnnounced...`, `ACancelBetweenTwoDestinationsAsks...`,
  `AStopOnceTheLastDestinationHasFinished...`, local-folder deploys); they
  passed in the green run with no change to them: not this piece's.
- Green, 52055b75a, 66 classes (the four the prompt names, every class that
  reads a changed file's source, the whole-tree scanners): 783 passed,
  1 skipped, 0 failed of 784.
- The last commit's classes (EndedByItselfTests, EditUndoMenuTests,
  ReportOfferTests, ContractTests, NamedGapLedgerTests, DateTextTests,
  CourseSettingsHeldFileTests), e7c1271dd: 111 passed, 0 failed of 111.

## The extras

- **The coordinator's correction, E1f's row 2.** The test now shows first that
  the step is on the list and is the one Undo takes (offered, enabled, named),
  then rewrites only that step so that its ACTION carries an argument this
  version cannot read (its ops stay readable), and that exactly one line was
  rewritten. The guard that answers first is the list's own offer:
  `UndoOffer.cs` `if (blocked || newest is { Readable: false })` (a newest
  step that cannot be read: not available). `UndoMenuAnswer.cs`'s
  `if (!step.Readable)` is a second guard behind it, unreachable from a real
  list; no one-edit row can turn the menu's answer red. The test also asserts
  the offer's answer, and row 4 of `949-e1d-mustfail.json` is aimed at the
  offer's guard.
- **The Settings change row** (`Reason949E1Judge`'s last): driven over a real
  list in `EditUndoMenuSettingsStepTests` (SharedActivityState; `PathOverride`
  and `Current` set to a file of its own and put back). Let go from the
  ledger; `Reason949E1Judge` removed; the replay count is `cases.Count - 1`.
- **1083 L2:** two of `Run`'s catch sites driven (a stopped step this version
  cannot read; a stopped step whose working folder is gone), each one line.
- **E1a's LOW 1:** the Mac writes no support-log line for a caught error of
  the Edit menu's reading (`UndoMenuAnswer.swift`, `UndoMenuState.swift`,
  `EditUndoCommands.swift` write none); handed back, nothing written.
- **1084 L1** (the cap keeps the newest run whole while that run alone is
  within it), **L2** (a run opened before Windows started is judged from its
  opening: a later stamped line is another writer's), **L3** (the happened
  paragraph spelled en-US whatever Windows' language; the culture parameter
  removed): done, each with a test and a row.
- **1084 L4** (the report offer takes the one dialog slot before the launch's
  own dialogs): NOT done; it is an order of dialogs at launch and wants a look
  in the running app.

## Must-fail rows

`windows-app/notes/949-e1d-mustfail.json`, 10 rows, each `old` found once
(checked by script); not run by me.

## Parked

- None for Russell. For the director: the panes' trail lines now follow the
  made change (after the await); a teacher who toggles twice quickly gets two
  lines in order, as before.

## Set aside

- A teacher keeps typing in the Account ID box during the moment a commit is
  in hand (Return, then typing at once while another change holds the list):
  the step's own set writes the committed ID into the running copy, so the
  letters typed in that moment are replaced. Reached only with the list held
  elsewhere at that instant; no support-log line shows it.
- Quitting through a path that does not pass the last window's close
  (`QuitForUpdate`, a session ending): `QuitTime` still begins the ID's commit
  and does not wait for it, as the copy's wait is skipped when Windows ends
  the session. No line shows it.

## Self-check

1. One invariant plus the extras named at 04:05 and the coordinator's
   correction. 2. Tests first, seen red (quoted above). 3. VM B only, own
   classes, no suite, no PC. 4. Rows written, each `old` once, none run.
5. No timed wait (the tests' 60 s is a limit, never a settle). 6. No words
   for teachers added. 7. No contract change.

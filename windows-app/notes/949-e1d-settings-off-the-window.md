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

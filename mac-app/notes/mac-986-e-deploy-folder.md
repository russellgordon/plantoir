# #986 e, Mac: the deploy folder is chosen, never typed

Started 00:23 on 2026-12-23, hard stop 02:23. Rule and cases: `contracts/app-rules.json` →
`configurationRules.deployFolderRow`; the sentence: `shared-rules.json` →
`courseSettingsWording.deployFolderGone`.

- **One way in.** `DeployFolderChoice` opens the system's chooser as a sheet. It does not write the
  answer: it leaves it in `picked`, and the view on screen then takes it (`takeTheChosenFolder`). So a
  course read again while the chooser was open (Edit > Undo builds a new `Course`) gets the answer, and
  a page that has gone gets nothing.
- **One change.** The destination and its folder are set in the same turn, so whatever watches the
  settings sees one change: with 986-a's autosave, one Undo step.
- **The menu.** While the chooser is open the menu (or the additional switch) shows the new choice from
  `folderChoice.asking`, never from the settings; Cancel clears `asking` and the menu goes back.
- **The trail** is `FinderPathBarView`, the working folder's own, with a questioned last crumb
  (`folder.badge.questionmark`). Show in Finder and Open Folder are greyed on a crumb that is not there.
- **Deploy.** `DeployFolderWatch` looks at the SAVED destinations when the saved settings change, when a
  window becomes key, and when a drive is mounted or unmounted. No timer. The button's help says the
  same sentence. The press still asks again (`deployRefusalReason`), and the refusal's words are
  unchanged for the assistants and scheduled deploys.
- **The missing Account ID** is said only in the new-course window (`CloudflareDetailFields.saidProblem`).

Interface guidance read live on 2026-12-23:
- Path controls: "Use a path control in the window body, not the window frame."
- File management: "Use the default file browser unless you have an important reason to create a custom one."
- Pop-up buttons: "Use a pop-up button to present a flat list of mutually exclusive options or states."

Merging with 986-a: that branch puts `settingKey` and `.writtenWhenTheEditEnds` on the folder's text
field in `PublishingChoiceView.swift`. The field is gone here, so take this branch's
`LocalFolderDetailFields` whole. That also closes LOW 6 of its review for the folder (the
additional destination's switch no longer waits for a typed folder). Its contract's list of typed
settings loses the deploy folder.

Until 986-b, Save's own "held back" line still names a missing Account ID or folder; 986-b removes it.

Seen in a running build on 2026-12-23 (own test folder, own state folder): the missing folder's row, the
menu showing the folder entry while the chooser is open and going back on Cancel with the file unchanged,
Deploy greyed for the missing folder and enabled once it was made. Not seen: a folder that cannot be
written to in the real chooser, and whether a greyed folder can still be opened there to reach a writable
one inside it (`/Users`, for example); Apple's page for `panel(_:shouldEnable:)` does not say.

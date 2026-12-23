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
- **What the chooser greys.** Only a folder that cannot be opened. A greyed folder cannot be gone through
  (measured by the review in a real chooser), so greying every read-only one shut the teacher out of
  their own folder on a school server whose top folder is read-only. `DeployFolderChooserRule` refuses a
  folder that cannot be written to when Choose is pressed, with `deployFolderProblem`'s sentence.
- **Looking at the folders.** `DeployFolderLooks` holds one answer per folder for the whole app; the
  settings row, the section's Deploy and the offer after an Undo read it. The disk is asked off the main
  actor, because a network drive that stopped answering can take half a minute. One look at a folder runs
  at a time, the last answer stands meanwhile, and an event during a look is followed by one more. Until
  the first answer a folder counts as usable: the press still asks for itself (`deployRefusalReason`).
- **Deploy.** `DeployFolderWatch` has the SAVED destinations looked at when the saved settings change, when
  a window becomes key, and when a drive is mounted or unmounted. No timer. The button's help says the
  same sentence. The refusal's words are unchanged for the assistants and scheduled deploys.
- **The missing Account ID** is said only in the new-course window (`CloudflareDetailFields.saidProblem`).

Interface guidance read live on 2026-12-23:
- Path controls: "Use a path control in the window body, not the window frame."
- File management: "Use the default file browser unless you have an important reason to create a custom one."
- Pop-up buttons: "Use a pop-up button to present a flat list of mutually exclusive options or states."

Merging with 986-a (fd72e04a1), from the independent review's `git merge-tree`; two files conflict:
- `PublishingChoiceView.swift`, four hunks: take this branch's side of all four. Neither `settingKey` nor
  `writtenWhenTheEditEnds` is left in the file.
- `contracts/shared-rules.json` → `courseSettingsWording`: keep both sides.
- 986-a's contract loses nothing: `whenAChangeIsWritten` already has the deploy folder as `chosenFolder`.
- With no conflict to warn of it: take the row `(key: "deploy_folder_path", holds: "/Sites/Robots")` out of
  `SettingsAutosaveTests.testEveryTypedSettingOnTheFormWaitsForItsEditToEnd`, and row 19 out of
  `mac-986-a-writes-as-it-changes-mustfail.json`.
- LOW 6 of 986-a's review is closed for the folder by this.

Until 986-b, Save's own "held back" line still names a missing Account ID or folder; 986-b removes it.

Seen in a running build on 2026-12-23 (own test folder, own state folder): the missing folder's row, the
menu showing the folder entry while the chooser is open and going back on Cancel with the file unchanged,
Deploy greyed for the missing folder and enabled once it was made. Not seen: Choose
refusing a folder that cannot be written to in the real chooser (the rule's own answer is tested).

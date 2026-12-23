# #986 e, Windows: the deploy folder is chosen, never typed

Started 01:08 on 2026-12-23, hard stop 03:08. The Windows half of
`mac-app/notes/mac-986-e-deploy-folder.md`; the rule and its cases are
`contracts/app-rules.json` → `configurationRules.deployFolderRow`.

- **One way in.** `Services/DeployFolderPicker.cs` shows Windows' own folder
  picker (the common item dialog, the one the WinRT `FolderPicker` shows).
  Asked for directly, because only `IFileDialogEvents.OnFileOk` can refuse a
  choice: a folder that cannot be written to is refused when Select Folder is
  pressed, with `DeployFolderProblem`'s sentence, and the picker stays open, so a
  usable folder inside a read-only one can be reached. Windows cannot grey a
  folder in its picker; one that cannot be opened is refused by Windows itself.
  It runs on a thread of its own, so a slow drive never holds the window's.
- **Where the answer goes.** To the settings page on screen when the picker
  answers (`MainWindow.CourseSettingsOnScreen`): an Undo in another window may
  have read the course again and made its page anew. A page that has gone gets
  nothing. The folder and the destination are set before `Changed` is raised, once.
- **The trail** is `Views/FolderTrail.xaml`, now the only `BreadcrumbBar` in the
  app: the main window's and the picker view's own copies are gone. A folder that
  cannot be used ends in a folder with a question mark; the menu items of a crumb
  that is not there are greyed.
- **Looking at the folders** (`Core/Models/FolderLooks.cs`, `DeployFolder.cs`): off
  the window's thread, one look per folder at a time, the last answer kept, one
  more look when asked during one. Until the first answer a folder counts as
  usable. `TakesFiles` asks Windows for the right to add files and writes nothing:
  `DeployFolderProblem`'s write-and-delete would set a synced folder working each
  time the window came to the front. The Deploy press still asks for itself.
- **When:** the page showing, its window coming to the front, a drive coming or
  going (`Services/DriveChanges.cs`, WM_DEVICECHANGE), after an Undo. No timer.

Interface guidance read live on 2026-12-23:
- Microsoft, BreadcrumbBar: "Use a BreadcrumbBar when the path taken to the current position is relevant."
- Microsoft, `IFileDialogEvents::OnFileOk`: "If the application prevents the dialog
  from closing, it should display a UI to indicate a cause."
- Apple's File management page gave no text to the reader used here; its
  sentences are quoted, read live the same day, in the mac's notes.

Merging with 986-a's Windows half (65ba52ad4), from `git merge-tree`:
- `Views/PublishingChoiceView.cs` conflicts: take this branch's side throughout.
  `FollowTypedFolders`, `_followTypedFolder` and `_additionalFolderBox` go.
- With no conflict to warn of it: `CourseSettingsView.xaml.cs` calls
  `_publishingChoice.FollowTypedFolders(…)`, which goes (it will not compile), and
  `SettingsAutosaveTests` pins that call and its two lines in
  `PublishingChoiceView.cs` (657 to 660): those assertions go too.
- `Changed` is raised once, after folder and destination are both set, and
  986-a's `MarkChanged` hears it: one written change, one Undo step. Read, not run
  on a merged tree.
- 986-a's `RefreshDirtyState` still calls `SettingsSaveState.Decide`, which asks
  the disk on the window's thread while an edit moves the destination. Older than
  this piece on both branches.

Seen in a VM on 2026-12-23 through the real window: Cancel putting the menu back
with nothing changed; the picker refusing an unwritable folder and staying open;
a folder inside it chosen; the missing folder's sentence; Deploy greyed for it and
back when the window came to the front. Not seen: a drive connected or
disconnected, a network drive that stopped answering, and the question-marked
folder looked at by eye.

Fix round, 2026-12-23, started 01:50, hard stop 02:40 (after
`2026-12-23-review-986-e-win.md`):
- **The greyed Deploy says why to a mouse too.** A disabled WinUI button opens no
  tooltip (#1017), so Deploy's is on `DeployFrame`, the `Border` round it; the
  words stay on the button as its help text for Narrator. Preview's tooltip is
  still on Preview itself: an older fault, not touched here.
- **The trail looks at its folders again** when asked for the folder it already
  shows, when a drive comes or goes, and as its window comes to the front. Only
  each crumb's picture, menu and double-click change; the trail is not drawn again,
  so the keyboard keeps its place. A folder that goes loses its icon for the plain one.
- **Two unit tests were not in the first red run.** `LookingAtAFolderWritesNothingInIt`
  passed against the skeleton; it was seen red on 2026-12-23 with `TakesFiles` made to
  call `DeployFolderProblem` (must-fail row 5): the folder's date moved.
  `TheFolderChosenGoesToTheCourseReadAgainMeanwhile` tested its own closure, not the
  app; `TheFolderChosenGoesToTheSettingsPageOnScreen` replaces it, a check of the
  source, with row 22. It was never red by itself: the code it reads was there.
- **The window test that failed once** was
  `DeployIsGreyedForAFolderThatIsGoneAndComesBackWithIt` ("Deploy did not come back
  with its folder"), at 489de15a5. The test's fault: to leave the front it gave the
  taskbar the focus, and Plantoir evidently was never told it had come forward
  again, so it did not look. Minimising and restoring the window instead passed
  with the app's code unchanged (`git diff 489de15a5 daf032b73` holds only that test).
- `FolderTrailUiTests`: the main window's trail and the picker view's, each read crumb
  by crumb, reached with Tab and the arrows, not opened by a click or Enter, and
  its menu. Both passed before this round's change, so they hold what the replaced
  copies did; rows 23 to 26 are their proof, not yet run.

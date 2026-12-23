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

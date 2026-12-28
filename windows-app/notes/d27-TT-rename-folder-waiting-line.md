# Rename Folder says why Rename waits, in grey (ruling 282.1)

- `CourseActivity.FolderRenameWaits`: the mac's five reasons, words and order (a folder, the course, a restore, the Unit word, a copy here or in another program).
- The sheet (`CourseSettingsView.OpenRenameFolderDialog`): Rename is greyed while it gives one, with the line `renameWaits` in the place of a rename that failed, through `StatusColour.SayWhyItWaits`; the box is not marked meanwhile. It follows `FolderRenameChanged`, `UndoHoldsChanged` and `LeaseWatcher.Changed` while it is open.
- The keyboard leaves Rename before it greys, for the name's box (`DialogButtons.MoveTheKeyboardOffPrimary`); in a window that is behind another it goes there as the window comes back.
- A rename that was pressed and failed is as it was.
- Written, not built.

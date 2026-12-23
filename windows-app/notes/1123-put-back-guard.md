# #1123: a put-back never replaces or deletes another program's change (Windows)

The Windows half of #1049. In `UndoSwap.cs`, `Reverse()`:

- An original goes back only while its place still holds what the swap wrote
  (over it), or holds nothing (by a rename that replaces nothing). Otherwise it
  stays Hidden under its kept name and the step is `LeftPartWay`.
- A new page is deleted only while it holds what the swap wrote.
- A new folder (`MakeTree`, `TakeInTree`) is taken back by
  `TakeBackAFolderMade`: listed in its place, renamed aside to the `-orig` name,
  listed again, then renamed to where it is removed from. The Mac renames to
  `-new` at once. Windows goes by `-orig` because a program that opens a file in
  the folder stops the rename back, and recovery deletes a `-new` folder but puts
  an `-orig` one back or keeps it visibly.

Recovery puts back through the same swap; it needed no change of its own. Words:
the ones already there (`undo.recoveryCases`, the `interrupted` line). No contract
change.

Not covered: a write in the instant between the look and the rename or delete.

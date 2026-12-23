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

The aside name is the first free one (`-orig`, then `-2-orig` and on), as for a
folder taken out; a folder already under one is never replaced or deleted.

Not covered (set aside):

- A write in the instant between the look and the rename or delete.
- A folder whose put-back is stopped after the rename aside, when its place is
  taken in that instant or a program holds a file in it: it stays under its
  hidden `-orig` name until recovery puts it back or keeps it visibly.


## A place taken just before the rename (ruling 54)

Something another program puts at a place in the instant before Undo or Redo
puts a page or folder there (error 80 or 183) is "changed since", never "in use":
a page made again or put back, a file back from the Recycle Bin, a folder made,
moved or taken in. Nothing is replaced. An Undo then clears the list; a Redo
drops what could be redone (ruling 20). A file a program holds open (32, 33) stays
"in use" and keeps the list. All of it is `IsAPlaceTaken` in `UndoSwap.cs`.

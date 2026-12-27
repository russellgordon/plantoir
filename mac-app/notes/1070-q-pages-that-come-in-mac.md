# A page that comes into a course takes that course's form (#1070, ruling 234.1, piece Q, Mac)

- `PagesThatComeIn` has the two rewrites: a copied page's text, and the pages of a section's unpacked copy. Both use Course Settings' own rewrite and leave class pages. Nothing is said, and the support log's lines stay as they were.
- **Copy a Page:** the source's text, before it is made hidden and judged, so what is judged is what is written. The step holds the page's bytes, so Undo and Redo need nothing new. When the course's settings cannot be read, the form is the one the window knew, as the section numbers are.
- **A section that comes back** (Restore from Backup…, the assistant's window, Archived over the section there, Archived in its empty place): the pages of the unpacked copy, before the step lists them. The backup, the archive and the pages the sections share are not written.
- **Redo makes a section from a zip and checks it against the step's record of it**, so the zip must hold the pages as they came in. The assistant's window and Archived over a section already made such a zip from the unpacked copy. The menu and the empty place name the backup or the archive while nothing was rewritten, as before, and a zip of the unpacked copy in the held place when something was. The menu's zip has the section's files outside its folder from the backup, because its restore brings those back too.
- **The held zip's life:** deleted at once when no step was made; otherwise with the step, when it leaves the list. In the empty place the archive is not named by `heldBy` then, and is let go of by its own move.
- **Off the main actor:** the assistant's window restores there, and `CourseConfiguration` belongs to the main actor, so `PagesThatComeIn` reads the three settings from the file itself.
- A page or folder of the unpacked copy that cannot be read stops the restore before anything moves, with the system's own error.

**Rejected.** Rewriting after the section is in place: two writes, and a kill between them leaves the wrong form. Rewriting again at Redo: the course's form may have changed since, and Redo brings back what came in.

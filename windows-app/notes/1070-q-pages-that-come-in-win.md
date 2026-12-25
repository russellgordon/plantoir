# A page that comes into a course takes that course's form (#1070, ruling 234.1, piece Q, Windows)

**Written on a machine that builds nothing: not built, not run.**

- `PagesThatComeIn` has the two rewrites: a copied page's text, and the pages of a section's unpacked copy. Both use Course Settings' own rewrite and leave class pages. Nothing is said and the support log has no new line.
- **Copy a Page**: before the page is made hidden and judged, so what is judged is what is written. The step keeps the page's bytes, so Undo and Redo need nothing new.
- **A section that comes back** (Restore from Backup…, the assistant's window, Archived over the section there, Archived in its empty place): `CourseRestorer.PutInTheCoursesForm`, on the unpacked copy, before the step begins. The backup, the archive and the pages the sections share are not written.
- **Redo makes a section from a zip and checks it against the list's record of it**, so the zip must hold the pages as they came in. The assistant's window and Archived over a section already made such a zip from the unpacked copy. The menu's restore and Archived in its empty place name the backup or the archive while nothing was rewritten, as before, and a zip of the unpacked copy in the held place when something was. The menu's zip has the section's files outside its folder from the backup. It goes when the step leaves the list. The archive still goes back to Archived on Undo.
- **Archived in its empty place, stopped part way:** the zip is deleted at once only when the step was never asked for or was itself refused. After any other error the step may still be on the list and be finished later, so the zip stays, and the list deletes it with the step.
- Settings that cannot be read refuse the restore, in the words the menu's restore already had.

**Rejected.** Rewriting after the section is in place: two writes, and a kill between them leaves the wrong form. Rewriting again at Redo: the course's form may have changed since, and Redo brings back what came in.

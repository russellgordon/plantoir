# U4d-1: Copy a Page lands as one step (#899, Mac): STOPPED before any code

Base: `origin/issue/899-u4c-8-undo-of-a-made-folder-greys-when-it-would-remove-content` (96d81bb91, holds `c7ca20711`). No source file changed; no test written; no `contracts/` change.

## For the director

**The door cannot write a name as the bytes Copy a Page uses today, so the invariant ("each page a `writeNew` at the exact byte name the copy uses today") cannot be built without breaking an existing must-fail test.**

- Today's copy writes every page and picture by raw name bytes (`ReferenceTreeCopier.create`, `copyFile`), on purpose: a picture name typed precomposed (é as `c3 a9`) must land precomposed, or the page's `![[…]]` embed no longer matches on a volume that compares names as bytes (the builder's Linux side) and the picture vanishes from the site with no error. `CoursePageCopyTests.testAPicturesNameIsCarriedAsBytes` pins it for both spellings and is marked MUST-FAIL.
- The door re-spells precomposed names as decomposed. It names every file by a relative path from `JournaledStep.relativePath` (`canonicalPath`, which starts from `standardizedFileURL`), rebuilds the target as `root.appendingPathComponent(path)` (`UndoCheck.swift` 467, 630, 2437) and renames through `withUnsafeFileSystemRepresentation`.
- Measured on this Mac (macOS 26, APFS) with three small Swift programs: a URL made from a String (`URL(fileURLWithPath:)`, `appendingPathComponent`) gives `65 cc 81` for `c3 a9` in `.path` and in its file-system form, and `Data.write` and `rename` land the decomposed name. A URL made with `URL(fileURLWithFileSystemRepresentation:)` from the precomposed bytes keeps `c3 a9` in `.path` and in `withUnsafeFileSystemRepresentation`, and `renamex_np(RENAME_EXCL)` lands it precomposed. `standardizedFileURL` of that URL decomposes it again.
- So every `writeNew` for a page or picture, and `makeTree` of a missing Media folder, would land an accented name decomposed. Pages and pictures with accents are likely (French and FSL courses), not a set-aside edge.
- What it would take (not built; a door piece of its own, and Windows must be asked whether its door re-spells): plan places and rebuild targets from name bytes (relative paths taken without `standardizedFileURL` on the parts below the working folder, targets made with `URL(fileURLWithFileSystemRepresentation:)`), and the same for a tree's members and for Redo. Then U4d-1 can be built as briefed.
- The same loss already applies to anything the door makes from a typed name (U4a's Add folder `makeTree`, Redo of any `writeFile`); not checked further here.

## Parked

- Q-D1 (for the director, not Russell): build a byte-faithful door first (recommended), or accept decomposed names for copies made through Undo (would turn `testAPicturesNameIsCarriedAsBytes` red, and accented embeds could stop resolving in the built site)?

## Set aside

- The brief's two lines stand, unbuilt: a page of the same name made in the instant between plan and step refuses the whole copy; a very large picture's bytes held in memory until the step is made.

## Self-check

1. Nothing outside the notes changed. 2 to 4, 7: not reached (no code). 5: no Swift. 6: switch untouched, nothing teacher-visible. 8: filled.

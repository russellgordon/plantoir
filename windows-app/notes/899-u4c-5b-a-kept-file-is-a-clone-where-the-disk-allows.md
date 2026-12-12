# #899 U4c-5b: a kept file is a clone where the disk allows (Mac)

Branch `issue/899-u4c-5b-a-kept-file-is-a-clone-where-the-disk-allows`, built on row 5's head `origin/issue/899-u4c-5-a-course-tree-leaves-out-what-plantoir-rebuilds` (993eed0b1). The director's option B (ORDER, disk-space paragraph). `origin/dev` fetched before hand-back: no commits beyond what row 5 already merged (9bb99ead4), so there is no new merge commit.

Commits: tests first 2e2ea4ba4; code d17f9590a; notes, must-fail rows and documentation 09 after.

## For PROGRESS

- `UndoJournalWriter.writeBlob(copying:)` (row 1's take-in blob) first tries `UndoFiles.cloneDurably(from:to:)`: `copyfile(..., COPYFILE_CLONE_FORCE)` into the store's `.tmp-` name, then `fchflags(0)`, `fchmod(0o644)`, every extended attribute taken off (best effort), `fsync`, and the SHA-256 read back from the clone. Nil (the disk refused the clone, or the flag or mode could not be changed, or the clone cannot be read) leaves nothing at the temporary name and the caller falls back to `copyDurably`, unchanged. `ENOENT` from the clone is `SourceIsGone`, which `writeBlob` already turns into a change since (row 5's LOW 1).
- Everything after is as before: the hash is checked against the step's name for the bytes, the exclusive rename into `blobs/`, the fallbacks for a volume without it.
- Test seam: `UndoKillPoints.cloneIntoTheStoreRefused: ((URL) -> Int32?)?` answers an error number to refuse the clone without calling it.
- `UndoWriterScanTests`: `UndoJournal.swift` 27 → 32 writing calls (copyfile, fchflags, fchmod, fremovexattr, and one removeItem for a clone that could not be finished), reason text extended to say so.

## For documentation 12

Nothing for Windows to build. Windows keeps its plain copy into the content store: NTFS has no file clone, and ReFS block cloning (`FSCTL_DUPLICATE_EXTENTS_TO_FILE`) is optional and on few teachers' machines. That is the intended state, not a gap. No contract key added or changed; no ledger row; no Windows test turns red. If ReFS is ever wanted, the rule to copy is: clone or fail (never a copy that carries the file's settings), give the clone a plain file's settings, hash the clone, and check it against the step's name exactly as a copy is checked.

## Runs

- Tests first (2e2ea4ba4), `UndoKeptCloneTests` alone: compiles, 4 tests, 3 failures. Red: test 1 (`UndoKeptCloneTests.swift:155: XCTAssertEqual failed: ("1621020971008") is not equal to ("1621020643328") - the content of media/diagram.png was copied, not cloned`, and the same for `section1/index.md`), test 4 (`:222: XCTAssertEqual failed: ("0") is not equal to ("2") - a clone was not tried for every file`). Green as expected: test 2 (a copy stays whole too) and test 3 (a plain copy already carries none of the file's settings; it guards the clone, proven by must-fail rows 2 and 3).
- At the code commit d17f9590a: `UndoKeptCloneTests`, `UndoWriterScanTests`, `UndoTakeInTreeTests`, `UndoCourseListingTests`, `UndoJournalContractTests`: 46 tests, 0 failures, `** TEST SUCCEEDED **` (`UndoKeptCloneTests` 4 of 4; `UndoWriterScanTests` green at the stated 32).
- Classes chosen: the new class, the scan (reads `UndoJournal.swift` and `JournaledWrite.swift` as source text), and the three that exercise the take-in's blobs. No gate, no whole suite, no UI class.
- A probe in the scratchpad, before writing (APFS, macOS 26): `copyfile(COPYFILE_CLONE_FORCE)` of a file with mode 600, `UF_IMMUTABLE` and an extended attribute gave a clone with mode 600, flags 2 and the attribute; the clone's first block (`F_LOG2PHYS`) equals the source's; `rename` of the locked clone: -1, `EPERM`.

## Must-fail lines

`windows-app/notes/899-u4c-5b-mustfail.json`, four rows, every `find` checked by script to occur exactly once at the head. Not run by the writer:

1. The clone always answers `EXDEV` → `testAKeptFileIsACloneOfTheFile`.
2. The clone's mode left as the file's → `testAKeptCloneCarriesNoneOfTheFilesOwnSettings`.
3. The clone's extended attributes left on → `testAKeptCloneCarriesNoneOfTheFilesOwnSettings`.
4. A refused clone not copied → `testWhereACloneIsRefusedTheFileIsCopied`.

Test 2 (a kept clone stays whole when the file changes or goes) has no row: what it judges is the file system's copy-on-write, not a decision in the code.

## Set aside

- A file carrying a system flag (`SF_IMMUTABLE`, set only by root): reached only by `sudo chflags` in Terminal; the clone's flag cannot be lifted and the clone cannot be removed either, so a `.tmp-` file is left in the content store and the copy then fails with "could not record".
- An extended attribute the system will not let a user remove (`com.apple.provenance` and the like): stays on the kept clone; the bytes kept are the same, and only a few bytes of metadata differ from a plain copy.
- A large resource fork or other big extended attribute on a course file: taken off the clone, so it costs nothing; noted only because a plain `COPYFILE_CLONE` would have kept it.
- The source changed in the instant between the clone and the hash: the hash is read from the clone, so the bytes kept and their name always agree, and a clone that no longer matches the step's name is refused as a change since, as a copy is.

## Parked

None.

## For U7

None found.

## For the director

- No contract touched: Mac gate only.
- The fallback is judged per file, so a course on one volume with the list on another simply copies every file, as before this piece.

## Self-check

1. One invariant; changed only `UndoJournal.swift` (`writeBlob(copying:)` and `UndoFiles`), one seam in `JournaledWrite.swift`, the new test class, the scan entry's count, notes, documentation 09.
2. Tests-first commit 2e2ea4ba4 compiles and was seen red (lines quoted under "Runs").
3. Own classes only, once green; no gate, no whole suite, no UI class.
4. Must-fail rows written to the JSON, every `find` unique; none run by me.
5. House style: `git diff origin/dev -- '*.swift' | grep -n "DispatchQueue\|\.map {\|\.filter {\|\.reduce(\|\$0"` empty on added lines; MARK sections in the new test class; `UndoFiles` keeps its sections.
6. Switch off, nothing offered; no interim state; no link code (`copyfile` follows a link at the source as the old `FileHandle` read did; `O_NOFOLLOW` only on the clone the code itself just made); no teacher-visible change, so no trail line.
7. No contract row new or changed.
8. "Set aside" filled.

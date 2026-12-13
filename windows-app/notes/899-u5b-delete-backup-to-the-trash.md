# #899 U5b: Delete Backup moves the backup to the Trash as one Undo step

## Step 0: the real Trash, proved in a fresh guest (PROVED)

Why not a unit test: this Mac's shell holds Full Disk Access (`ls ~/.Trash` exits 0), and a test host started by `xcodebuild` from it may borrow that. The guest's own sshd also has it (`ls ~/.Trash` over SSH exit 0 in the guest), so the app was started with `open`, making it its own responsible process.

Seam: `mac-app/QuartzTeachers/Models/Undo/UndoRealTrashProof.swift` (whole file `#if DEBUG`), called from `PlantoirMain.main` inside `#if DEBUG`. `UndoRealTrashProofSeamTests` pins both as source text (no Release symbol can exist: the file compiles to nothing outside Debug). `UndoWriterScanTests` gains its entry (1 call, notAStep: its report file).

Commands (2026-12-12):

```text wrap
vm-tools/tartvm.sh fresh 26                      -> mac26-work ready at 192.168.64.54: macOS 26.6.2, Gatekeeper: assessments enabled
xcodebuild ... -configuration Debug -derivedDataPath ../.dd build   (through xlock.sh, BUILD SUCCEEDED)
ditto -c -k --keepParent .dd/Build/Products/Debug/Plantoir.app Plantoir-step0.zip
vm-tools/tartvm.sh copy 26 Plantoir-step0.zip /Users/admin/Plantoir-step0.zip
tartvm.sh ssh 26: ditto -x -k Plantoir-step0.zip ~/ ; U=$(uuidgen); echo "proof file $U" > ~/proof-$U.txt
tartvm.sh ssh 26: open -W -n -a /Users/admin/Plantoir.app --args --prove-the-real-trash ~/proof-<uuid>.txt /Users/admin/proof-report.txt
tartvm.sh stop 26; tart delete mac26-work
```

Report, word for word (guest macOS 26.6.2):

```text wrap
control listing: REFUSED (NSCocoaErrorDomain 257: The file “Trash” couldn’t be opened because you don’t have permission to view it.)
identity before: file(QuartzTeachers.UndoFileIdentity(size: 48, fileNumber: 103139, modified: 1797136111920681327))
trash: OK at /Users/admin/.Trash/proof-7D08028C-1ECA-4592-8316-599A0954B397.txt
identity in the Trash: file(QuartzTeachers.UndoFileIdentity(size: 48, fileNumber: 103139, modified: 1797136111920681327))
identity read: OK (matches before)
pair state after the trash: after
rename back: OK
identity back at the path: file(QuartzTeachers.UndoFileIdentity(size: 48, fileNumber: 103139, modified: 1797136111920681327))
result: PROVED
```

Reading: the control says the listing WAS refused, so the app ran without Full Disk Access; the trash call, the `lstat` identity read at the returned place, the pair judgement (`after`) and the `renamex_np(RENAME_EXCL)` back all succeeded, and the file came back with the same identity. Without Full Disk Access a process may not LIST `~/.Trash`, but it may `lstat` and rename a named item in it. Proof holds for macOS 26.6.2; macOS 15 and 27 were not run.

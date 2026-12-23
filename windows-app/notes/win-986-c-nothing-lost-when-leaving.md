# Windows #986 c: closing, switching app and quitting lose nothing

Started 05:38 on 2026-12-23; hard stop 07:08. Base 1b1de9a4c of the Mac's branch; the rule is `savingSettings.whenAChangeIsWritten.leaving`. Nothing under `contracts/` or `mac-app/` changed.

## What each way of leaving did before this piece
| Way of leaving | Before | Evidence |
| --- | --- | --- |
| Closing the window | kept | `AChangeIsInTheFile...`, the last step (986-a) |
| Quitting (closing the last window) | kept; the quit waits | the same, and `AQuitWaitsForTheFieldStillBeingTypedIn...` (986-a) |
| Quitting to install an update | a write in hand was not waited for: that quit raises no Closing | red, by the source |
| Closing or quitting during a restore, a Rename folder or a Rename Unit Word | LOST | red, three cases |
| Closing when the write fails | Plantoir went (window test, green before) but the close began the failed write again each time it came back | red in the model |
| Switching app | written | `SwitchingAppWritesTheName...` |
| Switching app with an address that cannot be one | not written, but taken out of its box | red in a real window |
| Another course, "Settings for" | kept | 986-a and 986-g's tests |
| File > Reload Courses, a section added | kept: the page keeps its earlier copy of the course, whose write the new copy then reads | `SwitchingAppWritesTheName...`, second half |
| Edit > Undo | in this window the menu ends the edit first; from another window, going there did | by reading |
| Another working folder's course of the same code | the page goes first, so never reached; the re-read compared codes alone | red in the model |

## How it works now
- `TakeTheWaitingChangesAsTheyAreNow` holds a setting back only when it was typed in since the change was lined up.
- `EveryEditEnded(afterTheWait: true)`: the close that comes back begins only what was typed since.
- `App.FinishWhatIsTypedInEveryWindow` runs before an update's installer starts. It also commits an Account ID typed in the Settings window and waits for its write.
- Courses read again keep only the address typed here; another section's address comes from the file (`CourseConfiguration.RebaseOn`).
- On switching app `PutRight` leaves a half-typed address in its box (`_staysHalfTyped`), as the Mac does. Enter or leaving the field shows the good one. An emptied course name still fills with its title, as the contract says.

## Not proven
- The box that keeps a half-typed address when the form is drawn again (`BuildFormKeepingTheField`) has no test.
- An update's quit with text still typed has no window test; the source test pins the order. The offer is a dialog and takes the keyboard from the field first, but an update held for work under way installs by itself once the work ends (`AppUpdater.InstallWhenFreeAsync(askedAgain: true)`), with no new offer, so a teacher can be typing then. To be tried by hand at the next update rehearsal.
- Log out and restart: by reading, the same Closing path.

## Set aside
- A course renamed from a second window while a change to it waits: written to the old path, so it fails with the trail line.

## One failure not explained
`SwitchingAppWritesTheName...` failed once, on the tests-first commit, in the first window run after the VM woke: ten seconds after the window was minimised the name was not in the file. The same commit then passed four times and the finished code seven. That run's trail was not kept; the test now prints the trail's end when it fails.

# #1068, rulings 223.6 and 223.8, the Windows half: every change left part way

Written, not built. No Windows machine was used: nothing here has been compiled or run.

**Invariant:** on a PC, whatever change stopped part of the way, the teacher reads its own title, what is done and what is left, and has Not Now, Put Everything Back and Finish.

## Premise check

- The dialog, the banner, the tries and the wire from `plantoir-mcp` to the window were built for a whole unit and Get Ready (B2c), and take any change that has a title. So no view was changed.
- Publish, Hide, Duplicate, Make Room, Re-date Classes and Add Class all answer through `PlantoirTools.Refusing`, and their dialog is `SectionVerbDialog`.
- The Undo list holds a page with a new name as two files, and nothing on it says they are one page.
- A hidden file that is gone was already never named, for any change (`UndoStepLeftPartWayException.AfterItsTries`, B2c).

## What was built

| Contract, `whenPuttingBackFails` | Here |
|---|---|
| `wording` (nine new), `saidFor`, `titleCases` | `ChangeLeftPartWay.TitleOf(change, noun)` |
| `saidForNote`, the title alone | `AssistWorkspace.RefusalForAChangeLeftPartWay` |
| `asSentences`, the model's class form | `ChangeLeftPartWay.InTheClassForm` |
| `rows`, `countCases` | `UndoActionStep.Remove(path, nowAt)`, `UndoLeftPartWay.NewNames`, `UndoDoor.StandingOf` |

- **The window gets the same.** The answer's `_meta` now carries which change, several or a unit, how many classes, the noun, and the new names.
- **No new dialog.** `SectionVerbDialog` says it in place, in the dialog that asked. That dialog is already open, so there is nothing to wait its turn through `DialogGate.ShowInTurnAsync`.
- **Hiding classes at Deploy** says the title and rows as text and leaves the banner, as before for a unit.
- **`windowsUntilItsHalf` is gone** from the contract, and the row in `contracts/README.md` says it runs on both. No Mac code or test reads it, so the Mac has nothing to copy.
- `PartWayWhat` keeps its members: the contract still has their words, and the Mac pins them. Four are no longer said by a change on Windows.

**Buttons.** Unchanged: Finish, Put Everything Back, Not Now. Read live on 2026-12-24, learn.microsoft.com, Windows apps, "Dialog controls". General guidelines: "The \"do it\" action button(s) should appear as the leftmost buttons. The safe, nondestructive action should appear as the rightmost button." The three dialog buttons: "CloseButton ... Appears as the rightmost button." CloseButton: "The user presses the ESC button on the keyboard."

## Left for 224-B

`ChangeLeftPartWay.Row` keeps a row's pages as a list (`Pages`). `Row.Value` is the only place that puts names into a sentence. The dialog gets its rows from `AsQuestion`; an assistant from `AsSentences`.

## Left for 224-D

- One page published or hidden by itself has no title (`TitleOf` gives null) and keeps `publishStoppedPartWay`.
- A page kept under another name.

## Read closely

- `UndoDoor.StandingOf`: a page whose folder is not there (its drive) counts as one that cannot be read, never as taken away.
- The tests' door, `EverythingStaysInUse`, now also refuses the name of a page not yet made, and holds one the step made. `StartOfYearTests` uses it too.
- `EveryOtherChangeIsPutBackOrFinished` and `APageUnderBothItsNamesIsCountedOnce` rest on the order the step writes its files, read in the code and not seen running.

## Classes to run

`vm-tools/guest/223-g-win-proof.json`. Must-fail rows, written and never run: `vm-tools/guest/223-g-win-mustfail.json`.

## Set aside (not built)

- Links to Hidden Pages left part way still says its old sentence (`RefusalForAPressThatStopped`): the owner's question, as on the Mac.

# #1068, packet 224-B: a row for each page, on Windows (ruling 224.1)

**Invariant: when only some of the pages of Publish Pages or Hide Pages were changed, each page is a row of a table that says what it is now, and no sentence a teacher reads runs their names together.** Written, not built: no Windows machine was used, and nothing here has been compiled or run. Started 21:47 on 2026-12-24.

## Premise check (d86aed9ef)

- `ChangeLeftPartWay.Row` already kept the names as a list; only `AsQuestion` joined them for the dialog.
- At Deploy the question's dialog has closed before the unticked classes are hidden, so on Windows the table is in a dialog that follows it, not in the question's own.
- The table at Deploy was joined names and OK, with the banner at once.

## What was built

| Contract, `whenPuttingBackFails` | Here |
|---|---|
| `wording.pageColumn`, `nowColumn` | `ChangeLeftPartWay.PageColumn`, `NowColumn` |
| `table.cases`, the order | `ChangeLeftPartWay.PageRows`, `IsSaidInATable` |
| `table.mostRowsShown.windows`, 8 | `PageTableLayout.MostListRows`, 280 high with rows of 32 |
| `table.note`, a step of the same dialog | `SectionVerbDialog.ShowThatItIsLeftPartWay`, `ChangeLeftPartWayDialog.PutTheTableIn` |
| `table.note`, at Deploy | `SectionVerbDialog.ShowTheHideLeftPartWay`, through `DialogGate.ShowInTurnAsync`; the deploy waits, and Finish goes on with it (ruling 228.2) |
| `buttons.notNow`, the window closed | `SectionVerbDialog.TheWindowWent`, also while a button is at work |

- **For 224-D: `PageListTable(identifier, headings, rows)`**, one heading or two. The missing pictures' dialog now uses it too; its look and automation ids are meant to be as they were.
- **Return** is Finish while the list has the focus: the list keeps that key, as in `ShowPlanTable`.
- **A short window, or large text:** the rows give way, never the buttons (`PageTableLayout.ListMostTall`). At the smallest window fewer than eight rows show.
- **"Put Everything Back"** takes a second line where its third of the dialog is too narrow. Get Ready's dialog has the same button and gets this too.
- **At Deploy, put back by another window meanwhile:** the ordinary stop, whose Try Again hides the classes again. The deploy waits for it (ruling 228.2).
- **For the tests, a Debug build only:** `--menu-change-stops-part-way-for-tests <file>` makes the window's own server stop part way and hold two pages until a button is pressed.

## Guidance, read live 2026-12-24

- Microsoft, Dialog controls, General guidelines: "The "do it" action button(s) should appear as the leftmost buttons. The safe, nondestructive action should appear as the rightmost button." Finish, Put Everything Back, Not Now.
- The same, Show the dialog: "There can only be one ContentDialog open per window at a time." So the table is a step of the dialog already open.
- The same, DefaultButton: "If the user has placed Keyboard Focus on a control that handles ENTER, the Default Button will not respond to ENTER presses". So Return on the list is passed to Finish.
- Microsoft, Collections and lists, List view: "Display a collection that primarily consists of text-based items, where all of the items should have the same visual and interaction behavior."

## Joins

- **223-F and 224-D (the review's J1).** When a button HAS worked and another program's version was kept, `SettleWhatIsLeft` in `SectionVerbDialog.cs` must not show the table again. It needs BOTH parts (the property's name is 224-D's to choose):

  ```csharp
  finally
  {
      if (now is { WasPutBackElsewhere: false, AnotherProgramsVersion: null }) ShowThatItIsLeftPartWay(now, change!);
  }
  ...
  else if (now is { AnotherProgramsVersion: not null }) { _left = null; /* 224-D's message, OK */ }
  ```

  Without the second part neither branch below takes the change, and the dialog stays at "Working..." with no button and no Escape. `StartOfYearDialog.SettleWhatIsLeft` needs the same two parts if 224-D's message can come from there.
- **`IsSaidInATable`** asks here what was asked for (several, or a whole unit); the Mac asks whether there are page rows. When 224-D gives one changed page a message of its own (224.G3), a whole unit in which only one page changes must stop being a table here too.

## Tests to run

`vm-tools/guest/224-b-win-proof.json`; must-fail rows `vm-tools/guest/224-b-win-mustfail.json` (14, never run; 13 and 14 are window tests). `ChangeLeftPartWayTableUiTests` is new and measures the dialog at 3, 8, 9 and 40 rows, at the smallest window, and at 200% text.

NOT covered by a window test: the table at Deploy and the window closing (read from source only), and Narrator.

## For the owner

At Deploy the title says "the pages you ticked", and those classes were unticked. The contract's words are kept.

## Set aside

- Two pages of one name in different folders are two rows that read the same.
- A page changed by hand while the table is up: its row says what it was when the table came.
- The section's front page is a row, "Front page".

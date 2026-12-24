**Invariant: a unit's box ticks exactly the unit's own class pages that are in view, reads as mixed whenever only some of the unit is ticked, and Continue sends exactly the ticked pages.**

# #900: publish or hide a whole unit (Mac half)

Branch `issue/900-publish-a-unit`, from `int/73-fourteenth-window` a3d8ac20e, with
`origin/issue/900-unit-checkboxes` eeb4771a6 merged in. Started 09:10, 2026-12-24.

## What the Mac does

- Publish Pages… and Hide Pages… list their pages as a tree: units by number,
  Other classes, then folders. Each group has a box and "n of m ticked".
- The current unit opens unfolded and every other group folded (Russell,
  2026-11-14). `PageTickTree.openAtFirst` and `currentUnit`; the day comes from
  `SectionVerbSheetModel.choosingPages(…today:)`.
- A group's box tells VoiceOver on, off or mixed. The branch had put the count in
  the box's value description, which is read in place of the state; it is now only
  the row's Date cell.
- The Folder and Date columns are still draggable (#1025).

## Conflicts of the merge

1. `contracts/README.md`: this branch's table rows kept; the one #900 row added.
2. `contracts/shared-rules.json`: `ran from a menu`: the newer text kept, with
   #900's "N by a group's box" added to `carries` and `line`.
3. `Views/Section/SectionVerbSheet.swift`: four places in `pickerTable`. The tree's
   rows, with today's column widths and `DraggableTableColumns`.

## Premises that had changed

- `PageTickTree.groupsStartFolded` (every group folded) was a question; it was
  answered on 2026-11-14 and is gone.
- `assist-wording.json` had never been given the seven `menuPageGroup…` and
  `menuTickedButNotShown…` keys. They are written now (`--write-contracts`).
- The Help page's title was already the ruled one. One sentence of its step 3 was
  untrue ("Classes come first, by date…") and is corrected.

## The rule where nothing was ruled

Built as the brief says: between units, the next; before the first class, the first;
after the last, the last; no dates, every group folded. Following from the ruling's
own words: a current unit with no page to offer leaves every group folded. Ruled since
(220.8): a numbered course, a club among them, starts with its one group of classes open.

## Windows: what to build, in order

Read `contracts/class-planning.json` → `pagesToTick` whole first: it is the rule.
The Mac's `Models/PageTickTree.swift` is the reference and has no interface in it.

1. **`Plantoir.Core/Models/PageTickTree.cs`** (new, pure). From
   `PageTickTree.swift`: `Groups`, `Rows` (for a search), `State`, `Count`,
   `Clicking`, `TickedButNotShown`, `NamesToSend`, `CurrentUnit`, `OpenAtFirst`.
   - Read a unit with `ClassPageNaming.Parse` on the FILE name (the last part of
     `MenuPage.Name`), never `Title`; name it with `ClassPageNaming.UnitName`.
   - `MenuPage.Folder` is "" for a page at the course's root: its group is the
     course code.
   - Sort and search ignoring case; use ordinal comparison, as the Mac's does not
     depend on the language of the computer.
2. **`Plantoir.Core/Assist/AssistWorkspace.Menu.cs`**: beside `PagesToOffer`, a
   `ClassesOfTheSection(courseCode, section)` returning every class page as a
   `MenuPage`, offered or not. Share the loop; do not read the files twice.
3. **`Plantoir.Core/Assist/AssistWording.Menu.cs`** and `AssistWording.ClubForms.cs`,
   words from `assist-wording.json` → `wording`: `menuPageGroupOtherClasses`,
   `menuPageGroupAllClasses` (each with its `…ForAMeeting`),
   `menuPageGroupTickedCount`, `menuTickedButNotShown`,
   `menuTickedButNotShownOnePage`. `ContractTests` goes red on the merged tree until
   these exist: it asks for every key of `wording`.
4. **`Plantoir/Views/SectionVerbDialog.cs`**, `BuildChecklist`, `UpdateContinue`,
   `Ticked`, `Counts`. Keep one `HashSet<string>` of ticked names; the boxes are drawn
   from it, and `Ticked()` is `NamesToSend(pages, ticked)`. Today `_rows` keeps the
   ticks in the boxes themselves, which a folded or searched row cannot do.
5. **`Plantoir/Views/TickTable.cs`**: do not turn it into a `TreeView`: that has no
   columns, and its `Multiple` selection would decide for itself what a mixed box
   does. Give the picker group rows in the same `ListView`:
   - a group row: a fold button (a visible chevron, named by the group, with
     `ExpandCollapse` state for Narrator), a `CheckBox`, and the count in the Date
     column; child rows indented one step per level;
   - the group's `CheckBox` has `IsThreeState = true` and its `IsChecked` is SET from
     `State` (`null` is mixed). Handle `Click`, call `Clicking` with the SHOWN pages,
     then set every box again, so WinUI's own three-step cycle never decides;
   - Space on a group row does what its box does (`TickWithSpace` flips
     `IsChecked` itself: give it the action instead); Right and Left unfold and fold;
   - `Status(...)` says "ticked" or "not ticked" for a page; a group's says its count;
   - Later classes at Deploy uses the same class and must not change.
   - `TickTable.TickWithSpace` is also called by `Views/SectionProblemsView.cs` (line
     143), and `SectionProblemsSourceTests.cs` (line 149) pins that exact call: add an
     action beside it, and leave its shape alone. `PageTablesTests.cs` (lines 125 to 137)
     pins `PageTableLayout.PickerRows`: pass it pages plus groups.
6. Folding: open `OpenAtFirst(...)` with today's date. While the search has text every
   group it shows is open; clearing it puts back what was open. The height is counted
   from every page and every group (`PageTableLayout.PickerRows`).
7. Under the table, `menuTickedButNotShown` only while the search hides a ticked page.
8. The trail (`Counts()`): ", N by a group's box" after "N pages ticked", as
   `SectionDetailVerbs.swift` (`counts`) and `tickedByAGroupsBox` do: only pages the
   box itself ticked, less any touched by hand since.
9. `help/controls.json`: `pageGroupOtherClasses` and `pageGroupAllClasses` have
   `"windows": null`; name the C# file.

Tests, seen red first:
- `PageTickTreeContractTests` (new, Core): every `pagesToTick.cases` (15) and every
  `pagesToTick.whenTheSheetOpens.cases` (12). Swift's versions are
  `PageTickTreeTests.testEveryCaseIsTheContracts` and
  `testTheCurrentUnitOpensAsTheContractSays`.
- One unit's box sends the same `publish_pages` call as its pages one by one, and is
  one Undo step, which one Undo takes back to the byte
  (`testAUnitsBoxWritesWhatTickingItsPagesOneByOneWrote`).
- `ContractTests`, `ClubNounTests`, `SectionVerbsTests`, `ClassPlanningContractTests`.
- `PageTablesUiTests` and `SectionVerbsUiTests` tick a page by its row: with the tree
  they must unfold its group first (or type in Find a page). Add: a mixed box, clicked,
  ticks the unit.
- Must-fail rows: the same eight breaks as `vm-tools/guest/900-mustfail.json`.

## Proof (4bd03cae1; only this note has changed since)

- Main Mac, 12:55, 2026-12-24: 94 tests, 0 failures (`PageTickTreeTests` 15,
  `PageTablesSheetTests`, `AccessibilityTreeTests`, `SectionVerbsTests`,
  `AssistContractTests`, `ClassPlanningContractTests`).
- A real mouse click on a unit's box, through the window and the table, ticks the unit.
  The product was never at fault: the first test clicked past the end of the box's title,
  where a checkbox takes no click. Space, Right and Left work on a unit's row. One Undo
  takes a unit's change back to the byte, for Publish and for Hide.
- Must-fail rows (`vm-tools/guest/900-mustfail.json`): 8 of 8 red (the eighth is ruling
  220.8's).
- Owed: a listen with VoiceOver, and a UI test in the real window.

## Set aside

- Two units with a class on the same day: the tree's own order decides.
- Option-click on a triangle to open everything inside a folder (Apple's guideline for
  outline views) was not checked.

## Ruled since (2026-12-24, ruling 220)

- 220.7: the seven phrases stand, letter for letter as they are in the contract.
- 220.8: a club's one group of meetings starts open. Built.

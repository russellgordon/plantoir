# #1088: a menu letter is drawn on the row it presses

Branch `fix/1088-course-menu-letters` from `origin/dev` 303eab6b5, 27 December 2026. Windows only: the Mac's menus have no such letters.

**Invariant:** every access-key letter is drawn on the menu row it opens, whichever rows are greyed or hidden.

## The cause

Nothing in Plantoir said where a letter goes, so WinUI chose (`KeyTipPlacementMode.Auto`). Read in its source, `dxaml/xcp/components/AccessKeys/KeyTips/KeytipAutomaticPlacementAlgorithm.cpp` (`microsoft/microsoft-ui-xaml`): below, above, left, right and centre are priced by what the letter would cover. Something that can take the keyboard costs 1, something with a letter of its own 10. A greyed row is neither, so covering it costs nothing. The things priced include what lies BEHIND the menu.

So Keep a Copy for Reference…'s K had no free place at its sides with a course selected (a sidebar row on the left, the Course name box on the right), and went above, onto the greyed Move to Group. In the menus whose letters were right, the sides were free or the neighbouring rows were live.

The rule is read from the source; that it was the cause is shown by the two tests, red on the app before the mend and green after it, with nothing else changed.

## The mend

`DrawTheLetterBesideTheRow` in `MainWindow.Menus.cs` sets `KeyTipPlacementMode.Right`, called in the two places where a menu row gets its letter or number (`GiveItsLetter`, `NumberTheName`), so for every menu and submenu. The seven titles are left to WinUI: below them is where it puts the letters, and nothing is there to cover.

Rejected: Left. Beside the File menu, at the window's left edge, the screen's edge can push the letter in over the words.

## The tests

- `MenuAccessKeyUiTests.EveryLetterIsDrawnOnItsOwnRow` (a section selected; all seven menus and Open Recent) and `EveryLetterIsDrawnOnItsOwnRowWithACourseSelected`: UI Automation gives each letter's text and place, compared with the row that has that access key.
- `MenuAccessKeysTests.TheWindowTakesEveryLetterFromTheRule`: both places also say where it is drawn.

Proven in Windows VM A, 27 December: on the tests' own commit, 9805124cf, both window tests fail ("K is drawn at 409, and its row, Keep a Copy for Reference…, is 423 to 452"; B and W too with a section selected). On bd9c2bef5 `MenuAccessKeyUiTests` passes, 11 of 11; `MenuAccessKeysTests` 17, `HelpMenuWordsTests` 1, `HarnessSourceRuleTests` 7. Looked at as well: every menu, dark and light, and the Course menu with a section and with a course selected; each letter is at the right-hand end of its own row.

In the pictures View and Edit have no letters, since every row is greyed. Move to Group's numbers go through the same code as Open Recent's and were not opened.

The 11 of 11 is a run of the whole window class at bd9c2bef5, started by hand in VM A at 00:44. Its summary, kept here because `1088-letters-1.proof.txt` holds only the unit classes and the three rows: `Dark Total tests: 11 Passed: 11 00:55`.

**Changed after that run, at the review, and neither compiled nor run since:** `EveryLetterIsDrawnOnItsOwnRow` and `EveryLetterIsDrawnOnItsOwnRowWithACourseSelected`, through the helper they share, `EachRowHasItsLetter` (was `EachLiveRowHasItsLetter`). It now also asks that the letter starts at or past its row's right-hand end, within a row's height of it; that a greyed row shows no letter, so View, all grey, is checked too; and that some row was looked at. Owed: `MenuAccessKeyUiTests` with the tree's window classes, and row 3 of `guest/1088-letters-mustfail.json`. No product code changed.

## Help

`help/pages/right-click-menus.md`, a `{{windows}}` run beside the Mac's line on the Control key. The words are not a ruling's: they were proposed by the tester who saw each step in the window (night E, 26 December), with "of the menu bar" added here, because this page is about another menu. For the reviewer, who asked for two more: a greyed item has no letter, and no letters show after a click in the preview. The second was asked for as "If you have just clicked in the preview"; Help refuses "just", so it reads "If you last clicked in the preview". It rests on the key table in `documentation/12-windows-app.md` (with the keyboard in the page, no key of the app arrives); Alt itself was not tried there.

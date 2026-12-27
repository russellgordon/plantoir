# #1088: the menus open from the keyboard

Branch `issue/1088-access-keys-win` from `origin/int/74-fifteenth-window` e18dcf0e6. Started 17:57, 2026-12-24; hard stop 19:37. WRITTEN, NOT BUILT. Windows only: the Mac owes nothing. No sentence, contract or accelerator is changed.

**Invariant:** every menu title and every named item in the menu bar has one letter, unique where it is shown, that stays the same while the item's own words change, and pressing it never does what a click could not.

## What was built

- `Plantoir.Core/Models/MenuAccessKeys.cs`: the rule (`Letters`) and, for each menu, every title each item can show (`Menus`). Initials, then consonants, then vowels; Cut is T; an earlier item moves when a later one would have none. A menu that cannot be filled fails.
- `MainWindow.Menus.cs`: `Add` and each submenu give the letter by AutomationId (`GiveItsLetter`); the bar's seven follow the course's noun (`LetterTheBar`); Open Recent's folders and the menu bar's Move to Group are 1 to 9 (`NumberTheName`). A press is the item's own Click, so `Invoke` still asks the dialog gate and the rule.
- `MainWindow.Modifier.cs`: the Preview button's title is read again when the letters come or go.

The letters, worked out by a copy of the rule on the Mac, to be compared with the picture:

| Menu | Letters, top to bottom |
|---|---|
| Bar | F E C S L V H; in a club F E C S M V H |
| File | O R N C I F L S U |
| Edit | U R T C P |
| Course | A C R S M K G V B F W O I T D L E |
| Section | P V U O S F B H T D C N M W I E L R |
| Classes | A D R M O G |
| View | B F R |
| Help | P A R B |
| Revise With | C D G L |

## Read live

Microsoft, "Access keys design guidelines" (updated 2026-06-25), and WinUI's source (`microsoft/microsoft-ui-xaml`, main). The app takes the newest 1.x package, so the source read may be a little ahead of it. Two things in it changed the piece from the brief:

1. **Alt+C pressed together would have opened Course with no letters live** (`ScopeTree.h`, `ProcessNormalKey`: the mode is kept only when the element pressed is a scope). Each title and submenu is therefore an access key scope.
2. **The release of Alt that shows the letters raises no KeyUp** (`KeyboardInputProcessor.cpp`), so the Preview button would have kept the title Alt gave it. The window listens to `AccessKeyManager.IsDisplayModeEnabledChanged` as well. This is read, not measured: if either Alt test of `PreviewStartPageUiTests` is red, the piece is not joined.

Also read: the letters show when Alt is pressed and LET GO, not while it is held.

## The review's fixes (R-WC4), written, not built

- **M1:** while a dialog is open the seven titles have no letter, so Alt and the letters do nothing to the menus. Taken on `FocusManager.GettingFocus` (`KeyboardMoving`) and refused by `LetterTheBar` while `DialogGate.IsOpen`; given back when the dialog's popup raises `Closed` (`DialogGate.WhenFreeAsync`). No timed wait.
- **L1:** a click made with Alt held is remembered, and the letters that Alt's release then brings are taken away again.
- **L2:** Help is among the menus that re-read the keyboard as they close.

## The window reds of VM C, 2026-12-24 21:20, are not this branch's

That run was of ca87d3e26, which is `issue/1139-real-presses`. Neither commit of this branch is in it, and no access key is in its app. So it says nothing about the letters, for or against: this branch has still never been built. Nothing was changed here because of it. The tree (11d788380) is merged; the 19 rows still match once each.

The clerk's list is `vm-tools/guest/1088-win-proof.json`. `RealPressUiTests` is not in it: that class is only on #1139's branch.

## For the clerk

Unit: `MenuAccessKeysTests HelpMenuWordsTests SubjectMenuLayoutContractTests SubjectMenuLayoutTests SubjectMenusContractTests AcceleratorDialogGateTests EditMenuTakenBoxTests EditMenuWindowTests ReviseWithPresenceTests ReferenceGroupRowTests HarnessSourceRuleTests`.

Window: `MenuAccessKeyUiTests PreviewStartPageUiTests MenuBarReachUiTests MenuGreysUnderADialogUiTests OpenRecentUiTests SectionAndClassesUiTests AcceleratorUnderDialogUiTests`.

Rows: `vm-tools/guest/1088-mustfail.json`, 19. Rows 1 to 16 and 18 are `MenuAccessKeysTests`; rows 17 and 19 (`"suite": "ui"`) are `MenuAccessKeyUiTests`: 17 is M1 in the real window, 19 is L1. A row 17 or 19 that stays green says WinUI does not do what its source was read to do: report it.

Pictures, with `PLANTOIR_UI_CAPTURE_DIR` set: `access-keys-bar`, `access-keys-course`, `access-keys-section`. An open menu can be a window of its own and be missing from them; say so if it is.

Look, and write down what is seen, repairing nothing:
- With a dialog open, tap Alt: no letters on the bar behind it. Close it, tap Alt: they are there.
- After Alt+click on Preview, no letters are left on the bar once Alt is let go (a flash is worth writing down).
- After Alt+H, then Escape twice, the Preview button reads its plain title.
- F10: what it does. Nothing is promised.

## Known

With the keyboard in the preview's page no key of the app arrives (measured earlier), so the letters do not either. Plantoir Help owes one line on the letters once they are proven; its words are the Help writer's.

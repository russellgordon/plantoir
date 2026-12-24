# #886, the Windows Help window

**The invariant of D9a (this piece):** every page of Help that is for Windows is built from the repository alone into the `Help` folder beside Plantoir.exe, and nothing in it is the Mac's name for a thing: a name Windows has no words for yet is empty, counted, and stops a signed release.

Branch `issue/886-help-window-win` from `origin/int/74-fifteenth-window` 3f7350714. Written, not built: no Windows machine. The Python half was run on the Mac (all of `help/tests`, green).

## What was found first (2026-12-24)

- The brief says the Mac's Help window is the model. The Mac has none of its own: the book opens in Apple's Help Viewer, and it is not in the app yet (`PlantoirHelpPage.open` still opens plantoir.app). What D9b copies is Help Viewer's shape: one window, contents, one search box, Back and Forward.
- `help/controls.json` carries Windows labels for 31 of 473 entries; `help/menu-paths.json` had 4 of 67. This piece filled every menu path and key Windows has (60 more, checked against the menu bar). 430 control labels used on pages are still empty.
- The issue's older plan showed a visible mark for a missing name; `help/README.md` (#1007, newer) says it shows nothing. The newer rule is built.
- `verify.sh` does not run `help/tests/test_platforms.py` or the two `test_backups_page_*` files. Not changed here; Windows' suite finds them by itself.

## What was built

- `help/helpbook/windowsbook.py` (new), `help/build_help.py` (`--windows`, `--release-windows`), `help/helpbook/render.py`, `web.py`, `checks.py`, `tokens.py`; `help/menu-paths.json`.
- `Plantoir.csproj`: `BuildPlantoirHelp`, `PublishPlantoirHelp`. `publish.ps1`: the check before a signed build, and the check of the published folder.
- Tests: `help/tests/test_windows_form.py`, `HelpMenuWordsTests.cs`, `HelpShipsWithTheAppTests.cs`. `verify.sh` runs the first.

## The review of D9a, answered (M1 and L1 to L5)

- **M1.** `MAC_WORDS` also holds Trash, the Command, Option, Control and Return keys, Dock, Get Info, Quick Look, Keychain, Spotlight, Launchpad, Activity Monitor, Time Machine, Force Quit, Applications folder, Apple menu, the Plantoir menu, and Desktop & Documents. "Command or Ctrl", "Command Prompt", "menu bar", Escape and Delete are allowed. A page with a `{{mac}}` run and no `{{windows}}` run is refused by name and line, unless its front matter says `windowsNeedsNoRun: <why>`.
- **L1.** The Windows search index says PC for Mac in keywords and questions. **L2.** An unsigned `publish.ps1` says in yellow what Help still lacks. **L3.** `RELEASING.md` names Help. **L4.** The csproj's comment names the Swift sources. **L5.** `--web` and `--release-web` print no Windows line; `--check` keeps it.
- Must-fail rows 9 to 13, each seen red on the Mac against `test_windows_form.py`.

## For the clerk

1. App build of `windows-app/Plantoir` with a runtime fetched. Then `Help\index.html`, `Help\pages.json` (105 ids) and `Help\assets\search-index.js` exist beside Plantoir.exe, and the build reports no warnings from Help's lines. Build again with nothing changed: `BuildPlantoirHelp` is skipped. Touch `help\pages\deploy.md`: it runs.
2. Classes: `HelpMenuWordsTests`, `HelpShipsWithTheAppTests`, `PythonToolchainTests` (it finds `test_windows_form.py`), `CompiledPythonStaysOutTests`, `NamedGapLedgerTests`.
3. `publish.ps1` unsigned: the published folder has `Help\`, and so do the zip and an installed copy.
4. Must-fail rows: `vm-tools/guest/886-win-mustfail.json`.
5. Pictures: none, this piece shows no window.

## Installer

No line is needed to install Help: `installer.iss` line 123 takes the publish folder whole. One line is owed, in `[InstallDelete]` after line 120, so that a page a later release removes does not stay on a PC that updates:

    Type: filesandordirs; Name: "{app}\Help"

## The pieces after this one, step by step

**D9a2, the PC's names for controls (`help/controls.json`; no window, no machine).** Invariant: every label Help shows a PC's teacher is one Windows draws in the place the page describes.
1. `python3 help/build_help.py --release-windows <scratch>` prints every empty name with the pages that use it.
2. For each page, open the Windows dialog or view it describes and fill `windows`: `{"say": …}` where Windows reads the same contract key, else `{"label": …}`. A label found somewhere in the C# proves nothing about the place: 394 of the 430 Mac labels occur in Windows' source as whole strings, so most will be the same word, but each is read in its own dialog.
3. 36 occur nowhere in the app's own source, so look at these first: the print and quiz buttons and My Progress (the website's own, the same on both), Show in Finder (Show in File Explorer), Other Assistants' set-up (#903, not on Windows), "on this Mac" labels, and the names of alerts.
4. Add a C# test beside `HelpMenuWordsTests`: every `label` with no `say` is a string in `windows-app/Plantoir` or `Plantoir.Core`.
5. Three menu names stay empty until ruled or built: Quit Plantoir, and Set Up an Assistant… twice (#903). Two keys Windows does not have are typed on shared pages: Add Section's (`add-section.md` 24) and Preview at Last Viewed's (`preview.md` 85).

**D9a3, the pages' Windows passages (Help's writer, not a Windows writer).** 18 pages have a `{{mac}}` run and no `{{windows}}` run: set-up-assistant, schedule-deploy, share-plan, deploy-failed, revise-with, rename-remove, class-dates, quick-start, right-click-menus, deploy, assistants, preview, synced-folder, code, updates, local-assistant, copilot, working-folder. `help/drafts-windows/` holds nine drafts to start from. `--release-windows` also lists eight pages that still show a Mac word through a contract sentence or label (schedule-deploy, course-folders, special-folders, unit-word, working-folder, slow-first-build, updates, report).

**D9b, the window.** Invariant: Help is one window that shows only the installed `Help` folder.
1. `Plantoir.Core/Models/HelpBook.cs`: the folder beside the exe (`AppContext.BaseDirectory`, `Help`), the ids from `pages.json`, `Address(id)`, `SearchAddress(words)` (`index.html?q=` with `Uri.EscapeDataString`), and `Decide(uri)`: a page of the book is shown; an `https` link opens in the browser through `ExternalLinks.Open`; anything else is refused. Plain unit tests.
2. `Plantoir/HelpWindow.xaml(.cs)`: read how `PlanningTabView.cs` guards its WebView2 and reuse it. Map the folder with `CoreWebView2.SetVirtualHostNameToFolderMapping` to a `.invalid` host with `CoreWebView2HostResourceAccessKind.DenyCors`; decide in `NavigationStarting` and `NewWindowRequested`; block every other request in `WebResourceRequested`. `CoreWebView2.Profile.PreferredColorScheme` follows the app's theme (the pages follow `prefers-color-scheme` already).
3. Title bar row: Back and Forward (greyed from `CanGoBack` and `CanGoForward` on `HistoryChanged`), Contents, and an `AutoSuggestBox` whose words are `interface-words.json`'s `searchLabel`, "Search Help". Alt+Left, Alt+Right and Ctrl+F; Escape in the box clears it. Each has a Narrator name; F6 moves between the row and the page.
4. One window for the app, brought forward when asked again, as the Settings window is.
5. `MainWindow.Menus.cs`: only `OpenPlantoirHelp` and `OpenPublishingAndDeploying` change; F1 is already Plantoir Help's. `PlantoirHelp.cs` loses its two web addresses; `SettingsUiTests.PlantoirHelpUiTests` and `ReviewWaitsAsItsMenuItemTests` (line 218) follow, with one window test. Re-take `DialogTitleScanTests`' census.
6. The trail: `activityTrail.mustRecord` "opened Plantoir Help" says the page's id once the app carries the book. Contract unchanged; the line's wording is "opened Plantoir Help at the page <id>", the Mac's.

**D9c, Help buttons and F1 in a dialog.** After D9b. The round "?" in the dialog's bottom-left corner (ruled 2026-11-20), named "Help", F1 for the same page; which dialog opens which page is the outline's `opensFrom` and the Mac's list.

**D9d, Windows' pictures**, last: the files `help/pictures/windows/<scene>-light.webp` and `-dark.webp`, and `"windows": true` on the scene.

## Set aside (not built)

- A developer's build after only a file under `support/` changed keeps the old count of ready-made courses on a page; a publish always rebuilds.
- Help open in a running copy while a developer builds again: the folder's swap can fail, as the exe's own copy does.

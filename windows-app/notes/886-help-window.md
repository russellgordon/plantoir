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

No line is needed to install Help: `installer.iss` line 123 takes the publish folder whole. `[InstallDelete]` empties `{app}\Help` first (D9b), in `installer.iss` and in `installer-tests/harness.iss`, which must match.

## The pieces after this one, step by step

**D9a2, the PC's names for controls: DONE (2026-12-24).** All 473 entries of `help/controls.json` are filled, each read in the Windows app's source.

- 425 have the app's words and the `file` that holds them, with `say` beside them where the contract has the same words. Every Help build refuses one that drifts.
- 21 have `say` alone: 16 the website draws, 4 put together from parts, 1 a folder's name on disk. `test_windows_form.py` holds that list.
- 27 are `{"none": "<why>"}`: Windows has no such control. A page may name one only in a `{{mac}}` run.
  - #903: the Other Assistants pane and its eleven buttons (`otherAssistants…`, `plantoirSettingsOtherAssistantsPane`).
  - `newCourseSheetAdvanced`, `assistantWindowTitle`, `deployAt`, `howLateSetting`, `classDatesBack`, `courseSettingsClassPagesPart`, `openWorkingFolderPanelOpenButton`, `importForReferenceSheetChooseSharedFolderButton`, `accountIDHelpSheetTitle`, `accountIDHelpSheetUseThisID`, `folderListRemove`, `folderListRenameMenuItem`.
  - No page uses `removeScheduledDeployQuestion`, `…Button` and `…Cancel`.
- 20 say other words than the Mac. File Explorer for Finder (3) and PC for Mac (3) are as they should be. For the director, the other 14, Mac then Windows:
  - School year: Set School Year, **Save**.
  - The surname and website address questions: Continue, **Save and Continue**.
  - After an import, and after Get Ready for the Start of the Year: Done, **OK**.
  - Settings, Deploying: Account ID, **Cloudflare Account ID**.
  - New Course, a club: Short label, **Short label beside emoji (≤ 12 characters)**.
  - The coverage map's second switch: Explain the map on the page, **Include explanations on Curriculum Coverage page**.
  - Alerts: Could not rename, **Could not rename course**; There is nothing to report yet, **Nothing to report yet**; The report could not be saved, **Could not save report**.
  - All Backups, one chosen: Delete Backup, **Delete 1 Backup** (no page names it).
  - The preview's three toolbar buttons, by their pointer names: Back, Forward, Reload; **Go back a page, Go forward a page, Reload this page**.
- Three menu names stay empty until ruled or built (Quit Plantoir, and Set Up an Assistant… twice, #903), and three keys (Quit's, Add Section's, Preview at Last Viewed's).

**D9a3, the pages' Windows passages (Help's writer, not a Windows writer).** `--release-windows` lists 78 things: 6 stubs, 24 pages with a Mac word, 18 pages with a `{{mac}}` run and no Windows one, 24 controls Windows does not have, 6 menu names and keys. By page (M: a Mac word shown; R: `{{mac}}` runs with no twin, by line; C: a control or key Windows lacks):

| Page | What to write |
|---|---|
| add-section | C: the key at 24 |
| archive | M: the Trash |
| assistants | R: 57 |
| backups | M: the Trash, Return |
| class-dates | M: Return. R: 49. C: Back at 47 |
| cloudflare | C: the sheet and its button at 56; on Windows the steps fold down in the pane |
| club | C: the Class Pages part at 59 |
| code | M: Return. R: 65 |
| copilot | R: 34, 77 |
| copy-a-page | Step 8 names Show in File Explorer; the Windows dialog has no such button (no check sees this) |
| course-folders | M: Mac, in the contract's sentence. C: the right-click menu at 49 and 64 |
| course-settings | M: Return. C: How late at 53, the Class Pages part at 62 |
| deploy | R: 41 |
| deploy-failed | R: 84 |
| deploy-tokens | M: Return |
| fix-with | C: Set Up an Assistant… at 66 |
| import-for-reference | C: 77, a folder arranged in the older way, which Windows does not read |
| local-assistant | M: Return. R: 36, 122. C: the window's title at 43 |
| media, my-progress, set-up-assistant, share-plan | M: Return (Enter on a PC) |
| new-course | C: Advanced at 103 |
| obsidian-addons | M: Return, in a contract sentence |
| preview | M: Option, twice in prose and in the contract's `optionNote`. R: 65. C: the key at 85 |
| printing | M: Command-P |
| quick-start | R: 40, 58, 86 |
| quitting | M: Command-Period, Return. C: Quit Plantoir and its key at 26 |
| rename-remove | R: 31, 38 (38 is a numbered step) |
| report | M: the Finder, Force Quit |
| revise-with | R: 41, 55 |
| right-click-menus | R: 26, 68, 97, 127. C: Set Up an Assistant… at 73 |
| schedule-deploy | M: macOS. R: 49. C: Deploy at (46, 105), How late (89) |
| set-up-assistant | R: 122. C: the whole Other Assistants pane (#903) |
| share-plan | R: 117 |
| slow-first-build, unit-word | M: Mac, in a contract sentence |
| special-folders | M: Finder |
| synced-folder | M: Return, Desktop & Documents. R: 64 |
| updates | M: Mac and the Plantoir menu, in a contract sentence. R: 59 |
| working-folder | M: Finder, Trash, System Settings. R: 61. C: the folder picker's button at 42 |

A Mac word inside a contract sentence needs the sentence Windows itself shows, not a rewording. `help/drafts-windows/` holds nine drafts to start from. "A sheet opens" is on many pages; Windows' own drafts say "dialog". No check looks for it.

**D9a3, first pass: DONE (2026-12-24, branch `help/v2-windows-passages`).** `--release-windows` went from 76 things to 30. Written from the Windows code on `origin/int/74-fifteenth-window` 925f2bd2b, by reading; no app was built or run. The Mac book is the same but for lists that now break at a run (`<ol start>`), and the web copy still builds.

- Finished (29 pages): quick-start, working-folder, new-course, preview, deploy, deploy-failed, rename-remove, right-click-menus (but for the line under #903), class-dates, schedule-deploy, course-folders, course-settings, club, unit-word, special-folders, media, printing, code, my-progress, deploy-tokens, backups, synced-folder, updates, report, add-section, cloudflare, import-for-reference, share-plan, local-assistant; and the body of archive.
- How it was written: a whole paragraph or list is repeated in a `{{mac}}` and a `{{windows}}` run where one word differs (Return and Enter, the Trash and the Recycle Bin, Finder and File Explorer), so the Mac's text is untouched. A sentence the PC shows in words of its own that no contract holds is described, never retyped.
- Left, 30 things:
  - 6 stubs (`tips`, `github-pages`, `music-notation`, `circuits`, `models-3d`, `subject-music`): pages to write, not passages.
  - #903, not built on Windows (17): `set-up-assistant` whole (12 controls, 2 menu names, Return, its run), and the pointer to it on `assistants`, `copilot`, `revise-with`, `fix-with` and `right-click-menus`. `copilot`:77 (Homebrew) and `revise-with`:55 (Terminal or iTerm) need nothing on a PC, so once #903's passages are in, those pages are done. On `right-click-menus` and `fix-with` the name sits in an `{{assistant}}` run or a shared list; a run for one platform cannot go inside an `{{assistant}}` run.
  - `quitting` (2): Quit Plantoir and its key wait for the owner's ruling on the review's sentence.
  - `archive` (1): the page's `description:` says "the Trash", and a description takes no run. It needs a description that names neither, which changes the Mac's text.
  - `obsidian-addons` (1): the Windows app itself says "pressing Return" in Settings (the contract's `settingFooter`, shared with the Mac), so the page shows a PC what the PC shows. Step 1 says Return of Obsidian's own question too; Obsidian on Windows was not read.
  - `slow-first-build` (1): the page is about the Mac's website builder being set up. Windows builds with what it carries and has its own lines (`TaskMilestones.cs`); whether a PC's first preview is slow at all was not measured. Needs a decision: a Mac page, or a Windows half written after a measurement. `quick-start`, `preview` and `updates` link to it.
  - Pictures: none taken; every scene marker is as it was.
- Passages that say nothing in place of a Mac run, because a PC has nothing there: the line at the foot of the sidebar and the first-time wait (`quick-start`), Control-click (`right-click-menus`), Desktop & Documents in iCloud (`synced-folder`), the earlier macOS (`updates`), Apple silicon (`local-assistant`), the free space for Swift (`code`: the contract gives a PC only the download's size).

**For the director: where Windows differs from the Mac (found while reading; none written round).**

1. Settings ▸ Obsidian on Windows says "pressing Return" (shared contract sentence); a PC's key is Enter.
2. Three sentences the PC shows have no contract key, so Help cannot quote them: the Preview pane's Alt note (`PreviewStartPage.AltNote`), and the rename folder and rename unit word explanations, which say "on this PC" where the contract says "on your Mac" and has no `{machine}`.
3. Course Settings' folder lists on Windows have no right-click menu and no double-click to rename; only the pencil button renames.
4. Class dates on Windows has no Back; the dates and the plan are on one page.
5. Schedule a deploy on Windows: the words are above the day and time, with no "Deploy at" label. They do not say that anything written before then goes out, nor what happens when the PC is asleep at the time; the assistant's plan says the second. Nothing on Windows says "switched off", and the page's shared "How late" part does.
6. The scheduled deploy's notification on Windows: a code comment says a click on it was never proven ("Unproven on a real click as of bundle 8"). The page's shared text says a click opens the section.
7. A question with no default opens on Windows with Cancel focused, so Enter cancels (#979); on the Mac Return does nothing. The pages say each.
8. New Course on Windows has no Advanced fold-down (Language and region is in Basics); a club's settings have no Class Pages part; the Account ID help folds down and has no Use This ID; import does not read a folder arranged in the older way; Add Section and Preview at Last Viewed have no key.
9. Windows' Open Recent has three reasons, the Mac five (no Recycle Bin or privacy reason).
10. The review's note that Windows has no control for "How late a scheduled deploy may still run" is out of date: `CourseSettingsView.xaml.cs` draws it. `CopilotLauncher.cs` is in the tree too, so `help/drafts-windows/set-up-assistant.md`'s line about GitHub Copilot is out of date.
11. Shared text says "sheet" throughout; the Windows runs say "dialog" or avoid the word.

**D9b, the window: WRITTEN (2026-12-27), not built.** Invariant: Help ▸ Plantoir Help opens Plantoir's own Help in one window of the app, with no network. What it is: documentation 12, "886c: the Help window". Where it differs from the steps first written here:

- The folder is not mapped to a host. `GuardedSite`, written since for the plans, serves each file itself and has the proxy that goes nowhere; the window uses it with one new option, `PagesArePlantoirsOwn` (the book's script files run, the web view keeps its own keys).
- `pages.json` is not read: every id the app opens is written in the app and held to `outline.json` by a test.
- No Contents button. "Contents" is in no contract and not in `interface-words.json`; every page's first line, "Plantoir Help", is a link to the contents.
- No F6. No key of the app arrives while the keyboard is in the page (measured, `MenuAccessKeyUiTests`), so it could only go one way. Tab goes both ways.
- Tips' buttons and Settings ▸ Other Assistants' links open the window too: `PlantoirHelp` has no web address any more. The Help link in the deploy token's dialog is left for D9c.

Read live, 2026-12-27:
- HIG, The menu bar, Help menu: "The Help menu — located at the trailing end of the menu bar — provides access to an app’s help documentation." and, of YourAppName Help, "When the content uses the Help Book format, opens the content in the built-in Help Viewer." Offering Help says nothing of where help opens.
- Microsoft, Navigation history: "We recommend that you place the back button in the upper left corner of your app." That page hides a Back that cannot act; here it is greyed, as the preview's and the plans' are, since Forward stands beside it.
- Microsoft, Auto-suggest boxes: "to make the AutoSuggestBox look like a typical search box, add a 'find' icon". Microsoft, `AreBrowserAcceleratorKeysEnabled`: the keys it stops include "Special keys for browser functions, such as Back, Forward, and Search".

For a VM (the proof list is `vm-tools/guest/d27-886-help-window-win-proof.json`), looks owed:
1. The contents page and a page, in light, in dark and in a contrast theme; and a change of light and dark while the window is open.
2. Keyboard: F1; Tab from the row into the page and out again; Alt+Left and Alt+Right in the row and in the page, one step each; Ctrl+F in the row (the box) and in the page (find on the page); Escape empties the search box.
3. Narrator: its first words as the window opens ("Plantoir Help"), and after a search.
4. A second Help ▸ Plantoir Help with the window minimized, and behind the main window.
5. A link to the web opens the browser. An installed copy, with the network off, opens Help; an update over an older copy leaves no old page.
6. The window at its smallest and at Windows' largest text.

Contract: `activityTrail.mustRecord`, "opened Plantoir Help", `carries` and `why` reworded, in a commit of its own.

The review of D9b (clean, six lows): L1, L2, L4 and L6 mended, L5's reason corrected in documentation 12. L3 waits for the owner's sentence: when the page cannot be shown the window closes, and the trail and the tip have already said Help opened.

**D9c, Help buttons and F1 in a dialog: WRITTEN (2026-12-27), not built.** Invariant: every Help button and Help link in the app, and F1, opens the page about the thing on screen, in the one Help window; none opens the website. What it is: documentation 12, "886e: the dialogs' Help buttons".

Every place, and the page it opens:

| Place | Page |
|---|---|
| Help > Plantoir Help, and F1 with no dialog up (D9b) | the contents |
| Help > Publishing and Deploying (D9b) | publish-and-deploy |
| A tip's button (D9b) | the tip's own page |
| Settings, Other Assistants: Show Me How; GitHub's page for teachers, in the set-up's confirmation (D9b) | set-up-assistant; github-education |
| Settings, Deploying: Add or Change a token (its Help link is gone; it opened the website) | deploy-tokens |
| Settings, Other Assistants: the set-up's confirmation | set-up-assistant |
| A deploy's questions: Cloudflare token and Account ID; Netlify token; surname, website address, address taken | cloudflare; netlify; site-address |
| Add Class; Publish Pages and Hide Pages; Publish Class for a Date | add-next-class; publish-pages; publish-class-for-date |
| Publish Linked Pages; a refused Rebuild Preview | links-checklist; preview |
| Roll Over to a New Class; All Backups; Rename a course | roll-over; backups; rename-remove |
| Restoring a backup (both questions); the pictures a restore could not find | backups |
| Settings, Deploying: a new token and the class websites; removing a token | deploy-tokens |
| Settings, Other Assistants: removing one; Settings, Assistant: removing a download | set-up-assistant; local-assistant |
| Stopping a share | share-plan |
| A course folder that could not be opened | deploy-failed |
| Another program's versions of several pages, kept (one version is an alert on the Mac, with no page) | undo |
| Waiting for Obsidian to close | write-in-obsidian |
| Classes dated later, at Deploy, and what its hide said | later-classes |
| Schedule a deploy; Class Dates; Re-date Classes; Make Room | schedule-deploy; class-dates; redate; make-room |
| Get Ready for the Start of the Year | start-of-year |
| New Course or Club; New Reference Course | new-course; import-for-reference |
| Add a Section; rename a folder; the folders Plantoir treats specially; rename the word for a unit | add-section; course-folders; special-folders; unit-word |
| Keep a Copy for Reference; Set School Year; Import Courses for Reference (its three dialogs) | keep-for-reference; school-year; import-for-reference |
| Copy a Page; New Group and Rename Group; a reference course's name is taken | copy-a-page; reference-groups; replace-reference-course |
| An update held back; an update that needs an administrator | updates |
| Quitting while work is under way (both forms) | quitting |
| Report a Problem: what to include, nothing to report, could not be saved, saved | report |
| After Undo of a roll-over: delete the new website too; it was not deleted | roll-over |
| Close Obsidian before Undo or Redo; Undo or Redo could not go ahead | undo |
| The question about a guidance file (Revise With) | revise-with |
| Share unit plans, at every step | share-plan |

Not Help, and left as they are: About's website and email links, the saved report's email link, the services' own pages a credential names, live site addresses. "What else does Plantoir use my folders for?" in Course Settings opens the app's own dialog, as the Mac's does; its "?" is in that dialog.

A dialog the outline gives no page has no button, and F1 does nothing in it (as before).

Read live, 2026-12-27:
- HIG, Buttons, Help buttons: "Help buttons are circular, consistently sized buttons that contain a question mark."; "When possible, open the help topic that’s related to the current context."; "Include no more than one help button per window."; "Avoid displaying text that introduces a help button."; for a dialog with dismissal buttons, "Lower corner, opposite to the dismissal buttons and vertically aligned with them".
- Microsoft, Keyboard accelerators: "Accelerators typically include the function keys F1 through F12"; its own example puts the key in the tooltip, "Rename (F2)", and here "Help (F1)".

The review of D9c (one medium, four lows): labels wrap in every dialog with Help; Roll Over, All Backups and Rename a course have their pages, by three lines in the outline; Help stays while a dialog works; it is there from the dialog's first layout; the website's comment is corrected.

Its confirmation (one medium): Help is a tab stop always, and each answer puts the focus on its own button, in section commands, Copy a Page and New Course. Microsoft, Keyboard interactions: "All interactive controls should have tab stops (unless they are in a group)".

The second confirmation (one medium): an answer that comes while another window is in front moves the focus only when the dialog's window comes back, or WinUI would bring Plantoir over the Help being read.

The ten lines the Mac's half of #886 added to the outline (piece LL, 2026-12-27) have their buttons here too, WRITTEN, not built; none is Mac only. Six alerts (updates, quitting, the report) had theirs already; the five the Mac added after its review (two after Undo of a roll-over, two of Undo and Redo, the report saved) have them now. Proof list: `vm-tools/guest/d27-886-alerts-and-sheets-win-proof.json`. Looks owed in a VM, since no window test reaches them: those five; the token's two questions, several versions kept, and the wait for Obsidian (Help beside its one button; it still goes by itself while Help is open).

Left of D9c, now ruled (274.2) and built below: the Settings panes.

For a VM (`vm-tools/guest/d27-886-help-buttons-win-proof.json`), looks owed:
1. The button in light, dark and a contrast theme: round, "?" centred, level with the others, not cut off at the left.
2. Dialogs with one, two and three buttons (the special folders; Add a Section; Class Dates), and at the smallest window with Windows' largest text: the other buttons are 44 narrower between them. **Class Dates ("Remember These Dates") and Import Courses for Reference's first dialog ("Choose a Backup or Archive…")**: each label whole, on two lines if it needs them, and Help level with the others. Look at Share Unit Plans ("Share Without a Password") too.
3. No jump as a dialog opens: the button should be there in the first picture.
4. Section commands: Help stays while the dialog works, once and not twice, a click on it and F1 still open Help, and the box does not change size (#655). Tab reaches Help while it works. At the answer, Enter presses Done and does not open Help; the same at the end of Copy a Page (Copy another) and New Course (Close). With the Help window in front when the answer comes, it stays in front.
5. Keyboard: the first focus of each question is where it was (Cancel in Get Ready and in the quit question); Tab reaches Help last; Enter and Space on it open Help; F1 in the Settings window's token dialog. Narrator says "Help, button".
6. The Help window comes in front of the dialog's window, and the dialog is still there behind it.

**D9e, Help that cannot be shown, and Settings' Help buttons (rulings 274.1, 274.2, 271, 273): WRITTEN (2026-12-27), not built.** Invariant: asking for Help always leaves the teacher with Help or a plain way to it, and every pane of Settings has its Help button. What it is: documentation 12, 886c and 886f.

1a was built, by reading. Can a browser open the installed pages? Yes, as far as reading can tell. The Windows book was built on the Mac (`build_help.py --windows`): each page loads `assets/tokens.css` and `assets/help.css`, the contents page two classic scripts too, all by relative names; no module, no fetch, no font or picture from elsewhere, no policy in the page. `search-index.js` is a script so that it works from a `file:` address (its own comment). The press is the Planning tab's (`WindowsDefaultBrowser`), which hands over `file:` addresses already. Nobody has pressed it on a PC.

| Pane | Page | The outline's line |
|---|---|---|
| General | none: `tips` is not written | settings: the tips switch (#851) |
| Assistant | local-assistant | was there |
| Preview | preview | was there |
| Obsidian | obsidian-addons | was there |
| Deploying | deploy-tokens | was there |
| Backups | backups | added |
| Other Assistants | set-up-assistant | was there |

**Owed:** General's button, with the page `tips`. The day `help/pages/tips.md` lands, `SettingsHelpPagesTests` fails until `SettingsHelpPages` has the pane.

**What the Mac needs:** the same button at the lower right of each pane of its Settings, opening the page in the table, by the outline's "settings:" lines; General waits there too. Nothing of 274.1: the Mac has no Help window of its own, and `plantoirHelp.whenHelpCannotBeShown` says so.

Read live, 2026-12-27:
- HIG, Buttons, Help buttons: "When possible, open the help topic that’s related to the current context. For example, the help button in the Rules pane of Mail settings opens the Mail User Guide to a help topic that explains how to change these settings."; the place, for "Settings window or pane": "Lower-left or lower-right corner"; "Use a help button within a view, not in the window frame."
- HIG, Writing: "An empty screen can be daunting if it isn’t obvious what to do next, so guide people on actions they can take, and give them a button or link to do so if possible."
- HIG, Feedback: "Show people when a command can’t be carried out and help them understand why."

For a VM (`vm-tools/guest/d27-886-cannot-show-and-settings-win-proof.json`), looks owed:
1. The words and the button in the Help window: light, dark, a contrast theme; the window at its smallest with Windows' largest text (it scrolls). Set `WEBVIEW2_BROWSER_EXECUTABLE_FOLDER` to an empty folder before starting Plantoir.
2. Open in Browser pressed for real, outside a test run: Edge shows the page with its look, its links work, and a search typed after `index.html?q=` works. This is what decides 1a.
3. Narrator as the words appear: the two sentences, then "Open in Browser, button". A search while they show: they stay.
4. Each pane of Settings: the "?" at the lower right, clear of the scroll bar, not over the pane's last row at the window's smallest size; light, dark, contrast. General has none.
5. Tab in Settings: the list, the pane, Help last. Enter and Space open the page; F1 from the list and from a field. With the token dialog up, F1 opens the dialog's page once.

The review of D9e (one medium, four lows): the outcome is the view's `NavigationCompleted`, so a page that is missing or did not load ends in the words too; the view is made inside the `try`; the line is about the page the app asked for, whatever is searched for meanwhile. Microsoft, `CoreWebView2.Navigate`: "this operation starts a navigation and the corresponding NavigationStarting event is raised sometime after Navigate runs." Its confirmation (one high): the app's own load is told by its page. Microsoft, `IsUserInitiated`: "Navigations initiated via WebView2 APIs are considered as user initiated."

**D9d, Windows' pictures**, last: the files `help/pictures/windows/<scene>-light.webp` and `-dark.webp`, and `"windows": true` on the scene.

## Set aside (not built)

- A developer's build with no runtime fetched has no `Help` folder: the window says Help cannot be shown, and Open in Browser says the page could not be opened. `publish.ps1` refuses such a bundle.
- Plantoir run from a network folder (`\\server\...`): the guard gives such a folder no address, so the window says Help cannot be shown, and Open in Browser opens it.
- A link clicked while the page asked for is still loading: the teacher has gone on, so the trail has no line for that page unless they go back to it.
- Open in Browser after a search that could not be shown opens the contents page, not the results: a `file:` address is handed on without its `?`, as a plan's is.
- A developer's build after only a file under `support/` changed keeps the old count of ready-made courses on a page; a publish always rebuilds.
- Help open in a running copy while a developer builds again: the folder's swap can fail, as the exe's own copy does.

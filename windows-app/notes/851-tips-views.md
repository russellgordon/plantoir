# Tips on Windows: the views (#851)

Rulings 233.1 to 233.5, page eighteen questions 1 to 5, choice a. The logic: `851-tips-logic.md`.

- `App.Tips`: one `TipsModel` for the run, made when the first window asks, after the launch has settled the first release. Held under `--state-dir` or `--stage-scene`, unless `--ui-test-show-tips` (the Mac's name) is given.
- `Views/WindowTips.cs`, one a window: draws what `TipsModel.ShowingIn` answers as TeachingTips, and asks for a tip only in front with no dialog up. `Views/TipPlace.cs`: a control, whether it stands, whether it is ready. `MainWindow.Tips.cs`: every place.
- A tip stays when its control is greyed or its tab chosen. It goes when the control leaves the screen: another page, a collapsed tab, a closed window; for Revise With, no section selected.
- `Views/GeneralSettingsPane.cs`: first in Settings, the switch alone. Settings opened for the first time opens there, as on the Mac.

## A proposal, not ruled

**Show Tips Again in the Help menu**: after Report a Problem…, between two lines, About Plantoir staying last. The owner sees it on a page. It is one line in `MainWindow.Menus.cs`, marked there; to move it, move that line and the separator under it.

## Waiting

- **Revise pages with an assistant** comes once Section ▸ Revise With holds an item titled "Set Up an Assistant…". #903 adds it in `AddReviseWith`; nothing else changes. `TheMenuOffersToSetUpAnAssistant` looks for that title.
- **Print a page as a handout**: its use is not noticed (`TipsOwed`).

## Two at once

The first tip an earlier teacher sees comes with "Tips can be turned off". Both point at one control, and WinUI would lay one over the other. So the second opens under the first by a `PlacementMargin` of the first's laid-out height, top and bottom, since WinUI uses only the side it puts the tip on, without an arrow, and moves up when the first is closed. The height comes from the first's popup, found by its title. If that is not found, the second has no target and WinUI puts it at the window's foot.

## For the window checks (`TipsUiTests`)

- The close button takes a tip away, and it does not come back.
- The two stand apart, at 100% and 150%, and at larger text.
- The keyboard stays where it was when a tip opens; F6 reaches the tip, and of two at once the second also. Escape with the keyboard in a tip closes it: Plantoir's own handler on what the tip draws, since a TeachingTip knows F6 and no other key.
- Narrator says the title and the text when a tip opens: both are in its name, the only thing WinUI has it say.
- A short window: a tip's fit is worked out without the margin, so the second could run off the foot.
- A dialog opened over a tip, and a tip over the preview (a WebView2).

## Guidance, read 2026-12-25

- HIG, Offering help, Creating tips: "people who've already used a feature won't appreciate viewing a tip that describes it"; "Display a popover tip when you want to preserve the content flow"; once every 24 hours.
- HIG, Popovers: "Use a Close button for confirmation and guidance only." And "Show one popover at a time.": the first pair is ruled otherwise.
- HIG, Settings: "Put general, infrequently changed settings in your custom settings area."; "Restore the most recently viewed pane."
- HIG, Toggles: "Within a grouped form, consider using a mini switch to control the setting in a single row."
- HIG, The menu bar, Help menu: "Use a separator between your primary help documentation and additional items".
- Microsoft, Teaching tips: "By default, a standard "X" close button is shown next to the title"; "No close button will appear on light-dismiss enabled tips", so a click elsewhere leaves a tip here; "Try to avoid showing teaching tips too often."; "Keep tips succinct"; "PlacementMargin has four values – left, right, top, and bottom – so only the relevant values are used."

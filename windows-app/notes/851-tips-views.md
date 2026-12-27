# Tips on Windows: the views (#851)

Rulings 233.1 to 233.5 (page eighteen), 235.6, and 237.1 to 237.3 (page twenty-three). The logic: `851-tips-logic.md`.

- `App.Tips`: one `TipsModel` for the run, made when the first window asks, after the launch has settled the first release. Held under `--state-dir` or `--stage-scene`, unless `--ui-test-show-tips` (the Mac's name) is given.
- `Views/WindowTips.cs`, one a window: draws the one tip `TipsModel.ShowingIn` answers as a TeachingTip, and asks for a tip only in front with no dialog up. `Views/TipPlace.cs`: a control, whether it stands, whether it is ready. `MainWindow.Tips.cs`: every place.
- A tip stays at a click elsewhere (237.2) and when its control is greyed. It goes when it is closed, its feature is used (237.3), or its control leaves the screen: another page, a collapsed tab, a closed window; for Revise With, no section selected. An Undo that makes a course's page anew hands the Planning tip to the new page's tab (`WindowTips.ThePlaceIsNow`), so it stays, as on the Mac.
- `Views/GeneralSettingsPane.cs`: first in Settings, the switch alone. Settings opened for the first time opens there, as on the Mac.
- Show Tips Again: in the Help menu after Report a Problem…, in a group of its own, About Plantoir last (235.6, `tips.helpMenu.orderOnWindows`).

## Waiting

- **Revise pages with an assistant** comes once Section ▸ Revise With holds an item titled "Set Up an Assistant…". #903 adds it in `AddReviseWith`; nothing else changes. `TheMenuOffersToSetUpAnAssistant` looks for that title.
- **Print a page as a handout**: its use is read from the pages, which is #1194's to build (`tips.subjectTips.usedInPages`).

## One after the other (237.1)

"Tips can be turned off" opens where an earlier teacher's first tip was, once that has been closed, its button pressed or its feature used. The model shows it at once; the window keeps the place and opens it when the tip before it has left the screen, so two are never on it.

A tip the window takes away is removed from the tree, and its Unloaded says it has left (`TipOnScreen`, in Core, holds the order). Closed is not enough: WinUI sets `IsOpen` back to true when a tip is closed during its opening animation, about 0.3 s, and raises no Closed for one closed before its first frame. This costs the closing animation; the close button keeps its own. The close button or Escape pressed during the opening animation is undone by WinUI too, and has to be pressed again.

How a tip went, from a TeachingTip's Closed: the reason CloseButton is the teacher. Programmatic is the teacher when Plantoir's own Escape handler closed it (`_closedByEscape`), and otherwise the control going, after which nothing follows.

## For the window checks (`TipsUiTests`)

- The close button takes a tip away, and it does not come back.
- The second opens where the first was, after the close button and after Escape.
- Choosing Coverage takes its tip away, and the second follows.
- The keyboard stays where it was when a tip opens; F6 reaches the tip. Escape with the keyboard in a tip closes it: Plantoir's own handler on what the tip draws, since a TeachingTip knows F6 and no other key.
- Narrator says the title and the text when a tip opens: both are in its name, the only thing WinUI has it say.
- A dialog opened over a tip, and a tip over the preview (a WebView2).

## Guidance, read 2026-12-25

- HIG, Offering help, Creating tips: "people who've already used a feature won't appreciate viewing a tip that describes it"; "Display a popover tip when you want to preserve the content flow"; once every 24 hours.
- HIG, Popovers: "Use a Close button for confirmation and guidance only." And "Show one popover at a time.": so the first pair come one after the other.
- HIG, Settings: "Put general, infrequently changed settings in your custom settings area."; "Restore the most recently viewed pane."
- HIG, Toggles: "Within a grouped form, consider using a mini switch to control the setting in a single row."
- HIG, The menu bar, Help menu: "Use a separator between your primary help documentation and additional items".
- Microsoft, Teaching tips: "By default, a standard "X" close button is shown next to the title"; "No close button will appear on light-dismiss enabled tips", so a click elsewhere leaves a tip here; "Try to avoid showing teaching tips too often."; "Keep tips succinct".

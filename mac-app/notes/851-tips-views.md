# Tips on screen (#851), the mac's views

Started 2026-12-25, 09:51; hard stop 12:41. Contract: `shared-rules.json` → `tips`, rulings 233.1 to 233.5.

## What was built

- The switch: `AppSettings.tipsAreOn`, a key of `keysThatAreSteps`, so a change is one step on the frontmost folder's Undo list. `TipsModel` reads it and is told of every change, an Undo's too: off takes away the tip that is showing.
- `GeneralSettingsView`, first in Settings: "Show tips", nothing else. Settings now opens there until a pane has been chosen.
- Help ▸ Show Tips Again, last, after a line. When tips were off it turns them on by the switch's own step, so Undo turns them off again and does nothing more.
- `used` is kept with `seen`. It is noticed where the feature is used, whether tips are on or off.
- `Views/Tips/TipPlace.swift`: `.tipPlace(_:)` on a control, and `TipsAtTheFootOfTheSidebar`. `TipDrawing.swift` is the only file that knows TipKit.

## How a tip comes, stays and goes

- A place tells the one `TipsModel.shared` when it comes on screen, goes, or can or cannot be used. The model asks once everything changing in that moment has changed, so the contract's order decides and not which view appeared first.
- It asks again when a window becomes key, a sheet ends, tips are turned on, and after Show Tips Again. Not on a clock.
- A hidden sidebar keeps its views and tells them nothing, so the split view is asked (`SidebarVisibility`): no tip comes there, and one there goes.
- A tip belongs to one place in one window. `showWhatIsDue` does nothing while one is showing, so nothing replaces it. Its place going closes it; its control merely greyed does not.
- Every showing is a new `Tip.id`: TipKit never draws a closed tip again.

- It stays until its close button or its own button is pressed, its feature is used, its place goes or tips are turned off. A click elsewhere closes nothing: `.interactiveDismissDisabled()`, of which Apple says "On macOS, disabling interactive dismissal in a popover makes the popover nontransient". Seen in the stand-in app on macOS 26.7.3: the same click, sent through the app's own events, closes a plain popover and leaves this one, as do Escape and another app in front. Not seen on macOS 15.
- It comes only in the key window, while Plantoir is the active app; a window that becomes key asks again.
- VoiceOver is told of each tip as it comes, at a control too: a popover does not take the keyboard's focus (seen in the stand-in: the main window stays key).

## One after the other (237.1)

- `TipRules.tipToFollow` says what opens where a tip has just gone: "Tips can be turned off", once, for an earlier teacher, when the tip was closed, its button pressed or its feature used. Not when its place went. No clock: `close` shows it in the same turn.
- It is a new showing in the same popover, which takes its size (seen in a stand-in app: 115 to 139 points high). `.id(showingID)` makes it a view of its own; without that VoiceOver is told only of the first.
- There is never a second popover, so there is none to close first.

## A click elsewhere, Tab and Escape, seen in the stand-in app (macOS 26.7.3; not on 15)

- Two clicks on the page, counted on the page itself, leave the tip: `vm-tools/runs/851-tips-stay-after-a-click-elsewhere.png`. The clicks go through the app's own event queue.
- Tab does not reach a popover that is not transient, not after a click in it either: it never becomes the key window. So Escape closes a tip that points, from the page (`EscapeClosesTheTip` on the window's content), unless something in the page takes the key first. Not while the focus is on the toolbar or on nothing.
- Tab reaches a tip at the foot of the sidebar, and Escape closes it only while the keyboard is in it.

## The HIG, read live 2026-12-25

- Offering help, Creating tips: "Display a popover tip when you want to preserve the content flow, or an inline tip when you want to ensure that surrounding information is visible." Popovers at the controls, inline at the sidebar's foot.
- Same: "people who've already used a feature won't appreciate viewing a tip that describes it"; "set the display frequency so tips display at a reasonable cadence — for example, once every 24 hours"; "Buttons can take people directly to the settings where they make adjustments."
- Offering help, Best practices: "make it easy for people to dismiss or avoid the help if they don't need it".
- Popovers, Best practices: "Show one popover at a time." and "If you need to show a new popover, close the open one first.": there is one, and the second tip comes when the first has gone. "Otherwise, a popover generally closes when people click or tap outside its bounds": differs, as ruled (237.2), because each tip comes once. "Make sure a popover's arrow points as directly as possible to the element that revealed it." A tab's arrow is at the tab, not at the bar.
- Settings, General settings: "Put general, infrequently changed settings in your custom settings area."; macOS: "Restore the most recently viewed pane."
- Toggles, Switches: "Within a grouped form, consider using a mini switch to control the setting in a single row." The grouped form draws it.
- Menus, The menu bar, Help menu: "Use a separator between your primary help documentation and additional items".
- Sidebars, macOS: "Avoid putting critical information or actions at the bottom of a sidebar." Differs, as ruled (233.3): nothing critical is in a tip.

## `SidebarView.swift`: seven lines, for the piece that is changing it too

- `TipsAtTheFootOfTheSidebar()` and a blank line, above the `Divider()` over `bottomBar`.
- `.tipPlace(.newToPlantoir, …)` after `.accessibilityIdentifier("addCourseButton")`.
- `TipsModel.shared.noteUse(ofTheFeatureOf: .revisePagesWithAnAssistant)`: in `reviseWithClaude`, `reviseWithCodex` and `reviseWithCopilot` before their `return` on success, and in `reviseWithLocalAssistant` before `openWindow`. The menu bar calls the same four.

## Owed

- The printable page's use: read from the pages, whoever marked one (235.5), in the pieces S and PM. Until then its tip can come to a teacher who has marked a page.

# Which alerts show the caution triangle (ruling 219, packet 219-A)

- `contracts/shared-rules.json` → `problemMessages`: 65 rows for the 53 alerts; the backup alert is ten rows, the preview's four. One is critical: `deleteTheNewWebsiteToo`.
- Three rows wait for the owner and stay not critical (`awaits`): `deleteABackupForGood` and `deleteAnArchiveForGood` (his question 4), `quitWhileWorkIsUnderWay` (question 5). To answer one with yes: take `awaits` off, set `critical` true, add the case to `ProblemMessage.isCritical`.
- `Views/Helpers/AlertLook.swift` is the one place that applies a row: `alert.wearLook(of:)` on the line after `NSAlert()`, `.alertLook(…)` straight after a SwiftUI alert. A new alert needs a row, a case and that line, or `AlertLookTests` fails.
- A message that is not critical applies nothing in SwiftUI. If question 4 is answered "the triangle", `SidebarView`'s two questions need a view of their own first, as `MainWindowView`'s `offerHost`; `testTheTriangleReachesNoOtherAlert` says so.
- The three `informational` styles became the default, `warning`; the two look the same.

## Measured, 2026-12-24, macOS 26, main Mac (question 1; NOT applied)

A small program with Plantoir's icon, not Plantoir itself, one window per picture by `plantoir-shot.sh`. Pictures and program: `vm-tools/runs/219-alert-look/`.

- A SwiftUI alert on a window, or over a sheet, shows no icon. `.dialogIcon(Image(nsImage: NSApp.applicationIconImage))` brings the large icon back in both.
- `.dialogSeverity(.critical)` alone on such an alert shows the triangle WITHOUT the app's icon on it. With `.dialogIcon` too, it is the triangle with the small icon at its corner, the same as an `NSAlert` that stands alone.
- So the icon and the severity are both needed for ruling 219.2's look on a window's alert. "Delete the new website too?" stands alone and has both today.
- The trap is real: a severity after two alerts on a chain gives the triangle to the FIRST as well. An alert added after the severity does not take it.
- The icon and the words stand at the leading side when there is smaller text, centred when there is only a title.

## Windows
- Copy nothing but the table: no icon in any of these dialogs (`onWindows`), which is 219-C.

# Plantoir's icon on every alert (rulings 221.1, 221.4, 221.5, packet 221-A)

- `Views/Helpers/AlertLook.swift` alone: `wearLook(of:)` also sets the `NSAlert`'s `icon`; `alertLook(_:)` puts `.dialogIcon` on every SwiftUI alert, and the severity as well on a critical one. No word, button, order or key changed.
- The icon may reach a neighbour (they all have the same one); the severity still may not, and `testTheTriangleReachesNoOtherAlert` still guards it.
- `contracts/shared-rules.json` → `problemMessages`: the four `awaits` are gone; those rows have `ruled` ("221.4" or "221.5"), keep `couldBeLost`, and stay `critical` false. Only `deleteTheNewWebsiteToo` has the triangle.
- `AlertIconShownTests` reads the icon from the real alerts, off the displays: the sidebar's, one over the Get Ready for the Year sheet, "Stop the deploy?" with its box, an `NSAlert` on a window, and a critical one, whose picture must be the one an alert that stands alone has.

## Measured, 2026-12-24, macOS 26, main Mac, the app built from this branch

- `SidebarView.body` type-checks in 398 ms after, 435 ms before (`-debug-time-function-bodies`). `alertLook` hands back `some View`, so the chain does not see what is in it; it was not split.
- Pictures, light and dark, by `plantoir-shot.sh`: `vm-tools/runs/221-a-alert-icon/` (`all.png` has the twelve). The large icon is on every one; the critical one, on a window and alone, is the triangle with the small icon at its corner; "Don't ask again" is still there. The icon has the BETA ribbon because it is a Debug build. "critical-alone" is stretched by the picture program, not by Plantoir.
- The unit host keeps its windows off the displays, where `screencapture` cannot take one: the pictures needed a scratch change to `UnitTestHostWindows`, not committed. The scratch test is beside the pictures.
- NOT measured: macOS 15, which Plantoir still supports (it needs that boot volume; run `AlertIconShownTests` there), and what VoiceOver reads for the icon.

## Windows
Nothing to copy but the table: no icon in any of these dialogs (`onWindows`). No C# reads `awaits`.

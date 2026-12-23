# #1000: the question sheet's layout (Mac)

Started 23:02 on 2026-12-22; hard stop 01:02. Ruling: Round 42 items 26 and
27, choice 3 of the preview page (version 1797998370-8abd).

HIG read live, 2026-12-22 (the site's page data): Alerts ("macOS automatically
displays your app icon in an alert, but you can supply an alternative icon or
symbol"; no default button when it must be read; "Cancel buttons are typically
on the leading side of a row"), Typography ("Adjust font weight, size, and color
as needed to emphasize important information"; "macOS doesn't support Dynamic
Type"), Layout ("Align elements to make them easier to scan"), Sheets.

- Symbol: the page drew a backup's picture for a backup and named none for the
  other questions, so every question shows the app icon. Ruled by Russell
  (Round 42 item 44, 2026-12-22): Plantoir's icon on every question sheet, no
  symbol per question.
- Text styles give the sizes: title2 17, body 13, callout 12 (measured).
- Every height is its text's own (`fixedSize` vertically), no fixed heights but
  the icon, so larger text grows the sheet instead of clipping it.
- Contrast of the words on the tint: computed in `FactsQuestionTests` for each
  background, in Light and Dark. The two Increase Contrast rows were removed
  after review: `NSAppearance(named: .accessibilityHighContrastAqua)` comes
  back as plain Aqua with the same values, so they tested the ordinary colours
  twice. Both colours are the system's own and follow the setting; not seen on
  screen with it on.
- Seen red: 70 failures against the old layout (first commit).
- Pictures: `vm-tools/runs/1000-sheet/built/`, drawn by a throwaway test with
  the suite's in-app capture, not `plantoir-shot.sh`: the suite keeps its
  windows off every display (`UnitTestHostWindows`), where that script takes
  nothing. They show the sheet's content on a flat grey, not the window's own
  material. The BETA icon is the development build's.

Words on the tint (WCAG), by the sheet's own background:

| Light FFFFFF | ECECEC | E0E0E0 | Dark 1E1E1E | 2D2D2D | 3C3C3C |
|---|---|---|---|---|---|
| 13.02 | 11.52 | 10.46 | 9.90 | 8.31 | 6.80 |

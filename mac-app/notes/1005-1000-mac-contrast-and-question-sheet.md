# #1005: readable "Done" labels and Deploy button (Mac)

Started 22:47 on 2026-12-22; hard stop 01:17. #1000 (question sheet) was in
the same brief and was stopped by the director before any edit: Russell
prefers the sheet as it is. Nothing of it is in this branch.

HIG pages read live, 2026-12-22 (the site's own page data):

- Accessibility: "Up to 17 pts | All | 4.5:1"; "make sure to check the
  minimum contrast in both light and dark appearances"; "Prefer
  system-defined colors."
- Color: "Make sure all your app's colors work well in light, dark, and
  increased contrast contexts"; "If you define a custom color, make sure to
  supply light and dark variants, and an increased contrast option";
  "Avoid relying solely on color".
- Dark Mode: "no lower than 4.5:1. For custom foreground and background
  colors, strive for a contrast ratio of 7:1".

Ratios (WCAG):

| Pair | Before | Light | Light, IC | Dark | Dark, IC |
|---|---|---|---|---|---|
| Finished green on FFFFFF / E0E0E0 (Dark: 1E1E1E / 3C3C3C) | 2.22 / 1.68 in Light | 006B26: 6.71 / 5.08 | 005A1E: 8.46 / 6.41 | 30D158: 8.25 / 5.46 (unchanged) | 4AD968: 9.06 / 6.00 (the system's own) |
| White on the Deploy tint | 2.31 Light, 2.23 Dark | A84300: 6.06 | 983C00: 7.04 | A84300: 6.06 | 983C00: 7.04 |

- "Cancelled", "Waiting for your answer…", "Cancelling…": the primary label
  colour (neither red nor orange, as drawn on the preview page). Secondary
  was not used: black at 50% is 3.95:1 on white.
- The scan in `StatusColourTests` now covers green and has no exemptions.
- Not named by #1005 and not changed: a destination that is deploying shows a
  system blue symbol (3.52:1 on white, a symbol, not text); the plan gate's
  "Go" button is the accent colour (white on 007AFF, 4.02:1); "Stopped" and
  other secondary text (3.95:1 on white).

# #1028 (Mac): Plantoir's Settings window takes the size each pane needs

Started 00:25 on 2026-12-23, hard stop 02:25. Base `origin/dev` 14e36f706.

## Done
- `SettingsPane.width`: Assistant 600, Obsidian 580, Other Assistants 560, Preview and Deploying 540. The one constant is gone.
- The keep-on-screen rule works across the screen too: `leftAfterResize`, `rightEdgeIsShown`, `SettingsWindowLift.owedAcross`.
- `WholePointsTall`: a pane's height is rounded up. Found in the running app: Obsidian at 580 asked for 151.5 points, the window gave 151, and a scroll bar stayed.
- `documentation/09-mac-app.md` brought up to date.

## Widths measured (height of each pane in points, by width)
| Width | Assistant | Preview | Obsidian | Deploying | Other Assistants |
|---|---|---|---|---|---|
| 500 | 689 | 159 | 180 | 543 | 476 |
| 520 | 674 | 159 | 180 | 543 | 444 |
| 540 | 674 | 159 | 167 | 530 | 444 |
| 560 | 674 | 159 | 167 | 530 | 428 |
| 580 | 659 | 159 | 152 | 530 | 428 |
| 600 | 659 | 159 | 152 | 530 | 428 |
| 620 | 659 | 113 | 152 | 530 | 428 |
| 640 | 644 | 113 | 152 | 530 | 428 |

The drawing's 540 left "have them" (Obsidian) and "courses." (Other Assistants) on a line of their own; 580 and 560 do not. The five pane buttons fit in 540 with room at both sides.

## Apple's guidance, read live
- Settings: "because a settings window accommodates the size of the current pane, people don't need to expand the window to see more."; "Restore the most recently viewed pane."
- Windows: "people can reposition them", "The system remembers window size and placement even when an app is closed."
- Safari's own Settings window was not opened: it is Russell's Safari, in use on this Mac.

## Seen in the running app
Each pane change is one resize, with no size in between (window list sampled about every 4 ms), so nothing animates and Reduce Motion has nothing to stop. Reduce Motion itself was not switched on. Near the right and bottom of a real display, Assistant moved the window on screen and the next pane put it back. Pictures: `vm-tools/runs/1028/`.

## Finding, not from this change
On a SECOND launch with the same `--state-dir`, pressing a pane button does not change the pane. A build without #1028 does the same; a first launch is fine. Not checked with a teacher's ordinary preferences (that would touch Russell's own).

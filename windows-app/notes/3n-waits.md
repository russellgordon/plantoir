# 3n: Windows waits on events (#1022 item 2, #1126)

Branch `issue/3n-win-waits`, from `origin/int/74-fifteenth-window` 3f7350714. Written, not built: no machine. No contract change, no new words.
Row numbers are those of `vm-tools/reference/1016-windows-timed-waits.md`.

## 3n-1, the dialog slot

**In my own words:** a window has room for one dialog. Whoever finds the room taken stands in one line for that window, and the CLOSING of the dialog before it, not a clock, lets the next in; each comes up once, in the order it began to wait, and one that is no longer wanted when its turn comes never shows.

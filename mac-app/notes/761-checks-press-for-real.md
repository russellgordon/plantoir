# #761: the browser checks press for real

A scripted `.click()` runs a control's handler wherever the control lies, so
a check that used one passed on a button no pointer could reach (#755, #759).
`browser-checks/lib/real_press.mjs` is the press every DevTools-driven check
now uses: the control is brought into view, the pointer moves to its centre,
the browser is asked what a pointer there hits, and only then is it pressed,
with CDP Input events. A control that is missing, not drawn, greyed out,
outside the window, covered or at opacity 0 fails the check, naming what lies over it.
`browser-checks/lib/test_real_press.mjs` pins it in a real Chrome.

## What was found, check by check

| Check | Was scripted | Now |
| --- | --- | --- |
| `code_runner` | Run, Stop, Reset, End input; the input box's `value`; `focus()` on the editor and the waiting field; a page link | a real press for each; the input box pressed and typed into |
| `swift_runner` | Run, Stop; the input box's `value` | the same |
| `quiz_check` | Check, Show answer, Start again; every choice's `checked`; every blank's `value`; Run inside a choice and an explanation | the choice itself pressed, the blank pressed and typed into, every button pressed |
| `task_boxes` | one box before printing; the Print menu and Questions only; the other clicks were real, with no hit test | all pressed, all hit-tested |
| `print_fallback` | Questions only, with the menu still closed | Print pressed, then Questions only |
| `print_handout` | Print, Landscape, Questions only | the same three, pressed |
| `geogebra_applet` | Open on every sketch but the first, the quiz's choice, Check, Start again | pressed |
| `sidebar_page_marker` | the folder's chevron (a made-up `MouseEvent`) | pressed |
| `my_progress` | nothing scripted, but real presses with no hit test: task boxes, the unit, class and row markers, three links | hit-tested first |
| `text_wrap` | the folded callout's title, the quiz's choice and Check (the copy button was done in #759) | pressed |

Already real, left alone: `rendered_features` (Playwright's own click, which
hit-tests). Nothing pressed in them: `graphs_draw`,
`heading_anchor`, `maths_offline`, `mermaid_draws`, `picture_heights`,
`print_plain_page`, `video_players`, `wasi_run`.

## Left as they are, on purpose

- `beforeprint` and `afterprint` dispatched by a check: the browser sends
  these, not a student, and headless Chrome opens no print window.
- `code_runner`'s `setCode`, which puts a whole program in the editor as the
  setup of a case. Its keyboard steps press the editor and type in it.
- `code_runner` sets the input box's `value` once, on a page that asks as it
  runs: the box is not shown there, so nobody can press it.
- `quiz_check` puts the focus on a folded quiz's title before pressing Enter:
  the step is about the keyboard, and a press would open it.
- `code_runner`'s paste event: a page cannot be given a real paste without
  the clipboard, and the field it goes to is pressed in a later step.
- Reading a sketch's values through GeoGebra's API: the drags are real
  (#755), the API only reads what they did.

## Shown to matter

On a copy of the built site whose controls had `pointer-events: none` (no
pointer can reach them, a scripted `.click()` still can), the old
`sidebar_page_marker`, `text_wrap`, `code_runner`, `swift_runner`,
`quiz_check`, `print_fallback` and `print_handout` all passed. The new ones all fail there,
each naming the control and what a pointer hits instead, and `task_boxes` and
`geogebra_applet` with them.

## Not done here

- Windows: the UI harness has its real click (`DrivenApp.ClickMiddleOf`);
  most window tests still use UI Automation's `Invoke`, which is the same
  shortcut. None were changed.

## Kept that way

`scripts/test_browser_checks_press_for_real.py` reads every source under
`browser-checks/`, and `verify.sh`, and fails on a new scripted press: a
`.click()`, a made-up pointer event, a box ticked or a fold opened by a script,
a form sent by one, or a Playwright press with `force: true`. `verify.sh`'s
discovery runs it. On the checks as they were before #761 it finds 34, in nine
files; now one, listed in its `ALLOWED` with the reason:
`lib/test_real_press.mjs:114`, which shows that a scripted click does press the
covered button the real press must refuse.

It does not read `website/shots/prepare/*.js`: those set up marketing pictures
and check nothing.

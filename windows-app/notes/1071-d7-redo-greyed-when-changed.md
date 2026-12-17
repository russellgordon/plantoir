# #1071 D7 (Mac line): Redo Deploy greyed when the website was changed after the Undo

Started 03:36 on 2026-12-17, hard stop 04:56 (80 minutes). Branch `issue/1071-d7-redo-greyed` from `origin/day16/mac-line` ec95496fb (holds D5's fixes).

## What landed

- `UndoRedoChangedSince` (new, `Models/Undo/UndoRedoChangedSince.swift`): when the Redo candidate is a deploy with a Netlify or Cloudflare leg, the host is asked through `UndoMovePlaces.readAhead` (no upload) and judged by the move's own `UndoCheck.websiteVerdict` (D4a), so menu and move agree; a `changedSince` leg gives `redoGreyedChangedSince` (`UndoDeployStep.greyedReason`). `@concurrent`, no lock held (the list read without its lock).
- `UndoMenuState`: asks once per `UndoRedoAsked` (list folder, step seq, list's state = `UndoFold.newestPosition`, new), again when `NSApplication.didBecomeActiveNotification` raised `UndoMenuFlag` before that refresh; never a timer, never on reading the menu. The answer is kept by that key and applied only while the Redo offered is still that key, so a late answer for another step or state changes nothing; an answer for the current one refreshes the menu. Until then, or with no answer: offered. Under the test host the app's host is nil (no real host).
- A Redo already greyed by D5 (offline, no token), or no Redo (a sibling deploy made inside Plantoir dropped it): no asking.
- The assistant window's Redo applies the same kept answer (`EditUndoCommands.chooseFromTheAssistantWindow`).
- A Redo chosen before the answer: the move refuses it as before (D4a) and its trail line is written (test D7-7).

## Runs

- d7-red: UndoDeployGreyedTests at the tests-first commit (reason stubbed): 8 failures in the D7 tests.
- d7-green: UndoDeployGreyedTests, UndoDeployWebHostTests, UndoMenuAnswerTests, EditUndoCommandsTests, UndoMenuFrontFolderTests: all passed. d7-scans: the seven source-scanning classes passed. d7-green2: UndoDeployGreyedTests (24) passed after D7-10.

## Must-fail rows

`windows-app/notes/1071-d7-mustfail.json`, 8 rows, each `find` exactly once at head; not run here.

## Windows

No contract change (`redoGreyedChangedSince` is D2's); nothing in NamedGapLedger. Windows copies the asking under `Reason899U7`.

## Not done

- The sweep's and reviews' open #1071 LOWs (D4d's launcher refusal line, Cloudflare upload line) are in D4d/D4e's files, another writer's; not touched.

## Set aside

- The website changed between the host's answer and the Redo (Round 12 already sets it aside): the move refuses it; the trail's `undo or redo refused` line shows it.
- Plantoir stays in front while the website is changed elsewhere (no new refresh point asks): Redo offered, refused when chosen; the same trail line shows it.

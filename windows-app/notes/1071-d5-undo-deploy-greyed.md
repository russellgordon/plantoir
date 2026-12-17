# #1071 D5 (Mac line): Undo Deploy greyed, with one line saying why

Started 02:56 on 2026-12-17, hard stop 04:46 (110 minutes). Branch `issue/1071-d5-undo-deploy-greyed` from `origin/day16/mac-line` cd72ceaac (holds D6b).

## First, commits of their own

- D4b fix review FL1: tests 90976a246 (seen RED at d5-fl1-red), fix 3bedd88fb. `settleTheLeftover` answers nothing, repaired or could not repair; on could not repair `move` returns the path (refused as could not write) with one trail line naming the leg ("could not finish a folder deploy's move that was cut off"), so the held copy is never removed. A folder leg's could-not-write has no alert words of its own (none ruled); the trail's refusal line shows it.
- D4c review L1, L2 (`deploy.py` `upload_one_page`): not done; the first deploy's one page is in another writer's hands.

## D5

Tests first: 7d9c7f395 (`UndoDeployGreyedTests`, compiling, the reason stubbed; seen RED at d5-red2: 9 of 12 failing, one skipped for a contract name, since fixed). Implementation in the commit after it.

- `UndoDeployGreying.reason(of:direction:facts:)` (new file `Models/Undo/UndoDeployGreying.swift`): for a `deploySection` step, the first web-host leg in op order with a reason gives the one line, by D2's `UndoDeployStep.greyedReason` (Russell's words, Round 9 Q2; Redo's, Round 12 R1, now ruled, so Redo carries its own line). A folder leg needs none of these.
- `UndoDeployFacts`: connected (the system's `NWPathMonitor`, iterated as an async sequence, its last answer kept; each change posts `UndoMenuReading.networkChanged`, a new refresh point), token present (`SecItemCopyMatching` for attributes only, never the secret, `kSecUseAuthenticationUIFail`, so a locked Keychain answers "cannot tell" at once), now. Nil means cannot tell and never greys. Read inside the menu's `@concurrent` judging, never on the main actor; no host is read (the fake host's call list is empty).
- `UndoMenuAnswer` / `UndoMenuJudgedAnswer` / `EditUndoItem` carry `reason`, set only by this; ruling 10's plain grey and round 4's titled grey keep none (test 7).
- Shown: `EditUndoButton`'s label holds a second `Text` when there is a reason, which macOS shows as the menu item's subtitle.

## HIG, read live 2026-12-17

- Menus: "Show people when a menu item is unavailable. An unavailable menu item often appears dimmed and doesn't respond to interactions." The page says nothing for or against a subtitle or second line under a menu item, so the line is built.
- Undo and redo: "If you provide undo and redo menu items, you can modify the menu item labels to identify the result." Followed: the greyed item keeps the step's title.

## Runs

- d5-fl1-red: UndoDeployFolderAndFirstTests, the FL1 test failing at 90976a246.
- d5-red2: UndoDeployGreyedTests failing (9 of 12), at the test commit.
- d5-green: 8 of 8 classes passed (UndoDeployGreyedTests, UndoDeployFolderAndFirstTests, UndoMenuAnswerTests, UndoWriterScanTests, EditUndoCommandsTests, UndoMenuFrontFolderTests, UndoWebsiteOpFormatTests, UndoDeployWebHostTests).

## Not done

- The one look at the open Edit menu in an app of my own build (screen lock): not taken, out of budget. Owed: it is the proof that macOS shows the second Text as the subtitle.

## Must-fail rows

`windows-app/notes/1071-d5-mustfail.json`, 10 rows, each `find` exactly once at head; not run here.

## Windows

No contract change (D2's `undo.websiteReachCases` already hold every row); nothing in NamedGapLedger. Windows copies it under `Reason899U7`.

## Parked for Russell

- Redo greyed because "Section 1's website was changed after you undid this deploy" can be known only by reading the host, which the menu never does. Such a Redo is offered and refused when chosen, with no words (D4a). Keep it so?

## Set aside (Round 30: the log line that would show each)

- A locked Keychain, or the system's first network answer not yet in: Undo Deploy offered, and the move finds the truth (the trail's refusal or failure line shows it).

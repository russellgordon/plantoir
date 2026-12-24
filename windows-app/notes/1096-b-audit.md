# 1096-b: values shared between threads, the other half (#1096)

Branch `issue/1096-b-thread-audit-win`, from `origin/issue/1096-3n5-one-change-at-a-time` 6cfe9086a. Written, not built: no machine. No contract change, no new words, nothing drawn.

**In my own words:** every value two threads can touch is a constant, belongs to one thread, or is only touched through its guard; and the interface never waits to get it.

"One thread" below also means one call that hands its object to a worker and awaits it before touching it again. Line numbers are of the branch. Values set only as an object is made (`readonly`, `init`) are constants and are not listed; nor are the structures Windows fills in.

## (a) The undo steps, `Plantoir.Core/Undo/`

| Field | Threads | Protection | Verdict |
|---|---|---|---|
| `EditUndoMenu` 107 to 125: `_last`, `_judgedFolder`, `_refreshes`, `_judgedRedo`, `_drawn` | interface, pool (the host's answer) | `_guard` | SAFE |
| **`EditUndoMenu.Landed`, 248: the window's `State` and `WorkspacePath`, through `frontWorkingFolder()`** | pool, while the interface changes them | none | **FAULT 1** |
| `UndoRedoHostAsking` 119 to 126: `_kept`, `_asked`, `_askings`, `_finishedBeforeKept`, `_newestAskingFor`, `_newestAsking`, `_cameToTheFront` | interface, pool | `_guard`, never held across an await | SAFE |
| `EditMenuUndo.ListGivenBack` 99, `JudgedAgainByTheHost`; `UndoJournal.LockGivenBack` 67 | raised anywhere | each listener hops to its window's thread (`MainWindow.EditMenu` 139, 146); the first is set up in a static constructor | SAFE |
| `EditMenuTakenBox` 17, 20: `_taken`, `_inTheMenus` | interface | one thread | SAFE |
| `UndoLists` 25: `_made` | any | `lock (_made)`; the process's own is a `Lazy` | SAFE (one line under Set aside) |
| `UndoJournal` 76, 77, 638, 765: `_lastRead`, `_cache`, `LastReadWasWhole`, `_canReadOn` | any | `_readGuard`; a fold handed out is never changed, the writer has a copy (`WithLock`, `Refold`) | SAFE |
| `UndoJournalWriter` 45 to 79: `_segment`, `_segmentNumber`, `_wroteSomething`, `RecoveredThisHold`, `LeftForALaterRecovery`, `Folded` | the one holder of the list's lock | made and let go inside `WithLock` | SAFE |
| `UndoFold`'s counts and states, 16 to 109 | the one reading or writer that is folding | one thread until handed out, unchanged after | SAFE |
| `UndoProcessMemory` (`UndoLock` 55, 56, 95 to 97): five collections | any | `_guard` | SAFE |
| `UndoLock` 218 to 220: `_handle`, `_overlapped`, `_event` | the holder; let go from any | `Interlocked.Exchange` decides who lets go | SAFE |
| `UndoActionStep` 146 to 206, 324, 327, 603: the plan's thirteen collections, `_door`, `_hasNoWorkingFolderByDesign`, `SettlesARace`, `RaceLanding`, `ScheduledDeployThatRan` | whoever makes the step | one call's own object; a deploy hands it to a worker and awaits it | SAFE |
| `UndoRestoreBackupStep` 47 to 54, `UndoRestoreSectionStep` 37 to 46 | the same | a local of one call of `CourseRestorer` | SAFE |
| `UndoHeldByZip` 41, `UndoSwap` 1807 and 1811, `UndoTrashOp` 481 and 652 to 654, `UndoRecovery` 1261 and 1262, `UndoScheduledDeployPlaces.LastRefusal` 45 | the move under way | locals of one call; the Recycle Bin's own thread is joined before its answer is read | SAFE |
| `UndoStandIns` (`UndoOnePage` 150 to 154), `UndoWebsiteReadings` (`UndoWebsiteHost` 104), `UndoWebsiteSecrets` (`UndoWebsiteHostOverHttps` 33), `UndoWebsiteAnswerWatcher` (`UndoWebsiteRecovery` 209) | interface, pool | `_guard` in each | SAFE |
| `UndoProcessTree._held` 395 | one run | never shared | SAFE |
| `UndoWebsiteRecovery` 20 to 26: `_makeHost`, `_diagnostic`, `_settling` | any | `_guard`; a settling begins only once it is on the list | SAFE |
| `UndoHeldLeases._held` 167 | the move | one call's own | SAFE |
| `UndoHeldByZip.ArchivesSaid`, `UndoKeptPlaceSweep.SweptLists`, `UndoReach.SaidNotReached` | any | concurrent; a line can be said twice at worst, a sweep done twice is the same | SAFE |
| `UndoReach.Recents`, `Diagnostic` | read anywhere | set once as the app starts. The Open Recent list itself is replaced whole at a change, never changed in place (`OpenRecentList` 40, 50) | SAFE |
| `UndoStepLease.AfterTheJudging`, `AfterTheTake`, `UndoMenuReading.ThreadSeam`, `UndoJournal.AfterTheSegmentsAreListed` | tests | null in the app | SAFE |
| `UndoForThisProcess`, `UndoDoor`, `UndoStoppedStep`, `UndoDeployStep`, `UndoDeployRecord` | any | nothing in them changes | SAFE |

**FAULT 1.** A teacher switches the window to another working folder at the moment Netlify or Cloudflare answers about a Redo Deploy, and Edit shows the folder just left for a moment. Very unlikely.

## (b) The deploy runners

| Field | Threads | Protection | Verdict |
|---|---|---|---|
| `ScriptRunner`: `_runNumber`, `_unfinishedRun`, `_fallbackTerminations` | interface, reader, watcher, pool | `Interlocked` | SAFE |
| `_isRunning`, `_endBeingTold` | the same | volatile; the second cleared by compare and exchange | SAFE |
| `_pendingOutput`, `_flushScheduled` | reader, interface | `_outputGate` | SAFE |
| all its others (what was asked, the milestones, the findings, the transcript, the preview's own lines, how it ended, `_process`, `_runEnded`) | interface | everything the reader, the watcher and the timers find goes through `Post`. In the app every runner that runs is made on the interface thread with its context (`SectionRuns.Deploy`, `NewCourseDialog` 273, `PlanShareLaterTries.TryOnce`, which is awaited from the window) | SAFE |
| `WasStoppedByUser`, `WasCancelled`, read by the watcher | interface, watcher | a yes or no, read once a second after a wait | SAFE |
| `ScriptRunner.OutputReading`: `_reads`, `_isWaiting`, `Ended` | reader, watcher | `Interlocked`, `Volatile`, an event | SAFE |
| `ConPtyProcess`: `_pseudoConsole` | interface, watcher | `_ptyGate` | SAFE |
| `ConPtyProcess`: `_somethingIsLeft`, `EndsItsTreeForTests` | reader, watcher, interface | volatile | SAFE |
| **`ConPtyProcess._processHandle`, 27, and the number it keeps** | the interface lets it go; the watcher waits on it; a stop's fallback acts on it from the pool | none | **FAULT 2** |
| `LauncherTree._job` | any | a safe handle; one let go is answered for | SAFE |
| `MultiDestinationDeployRunner` 39 to 77, 535, and its legs | interface | its awaits come back there; its one worker (569) is given its own list and awaited | SAFE |
| `SectionDeployRun` 60 to 158 | interface; `_claims` any | `lock (_claims)` | SAFE |
| `PerSectionStore`, `StopSweeps`, `QuestionAskers`, `PlanShareRunner.s_sharesUnderWay`, `PlanShareLaterTries._failedLastTime` and `_latestRound` | any | a lock each | SAFE |
| `PlanShareRunner` 85 to 164, `PlanShareLaterTries.CourseFolder`, `NewCourseCreator` 19 to 31 and 157 | interface | their awaits come back there | SAFE |
| `PlanShareRunner._progress` and `PlanShareProgress`'s four | interface, reader | volatile; the steps are a new array each time | SAFE |
| `PreflightReport`: `NamesNamedNow`; the held report and lines | any; the deploy's worker | `NamesGate`; `_heldGate` | SAFE |
| `PreflightReport`: `_wasHanded`, `_isFinished` | the run's own thread | one thread | SAFE |
| `LauncherRunner.RunningNow`; `OutputCapture`'s nine | the server's calls; two output handlers | `RunningGate`; `_gate` | SAFE |
| **the `Process` in each of `RunningNow`** | its own run; the server as it leaves | was none; now ended only under `RunningGate` while still listed | **FAULT 6** (the review's) |

**FAULT 2.** A teacher presses Stop, and at the end of its two seconds the build ends by itself in the same instant: the stop could act on a number Windows had already given to another program and end that one. Very unlikely, but it is the worst here: that program could be the preview started next.

**FAULT 6.** A teacher closes Claude Code in the instant its build ends by itself: the server could end another program. Very unlikely.

## (c) Scheduled work

| Field | Threads | Protection | Verdict |
|---|---|---|---|
| `TaskScheduling._list`, `_listTakenAt`, 425 | interface, pool | `ListGate` for each read and write, **but the list was asked for outside it and then remembered whatever had happened meanwhile** | **FAULT 3** |
| `TaskScheduling`'s four `...ForTests` | tests | null in the app | SAFE |
| `TaskScheduling.Step`, `ScheduledRun`, `ScheduledRunLegs`, `ScheduledRunAnnouncement`, `LeaseNotice` | the scheduled process's one thread, or one call | nothing in them changes | SAFE |
| `ScheduledPublishOutcome.Changed`, `ScheduledPublishWatcher.RecordsChanged` | raised on the pool | the sweep has `SweepGate`; the window's listener goes through its dispatcher | SAFE |
| `MainWindow`'s `refreshQueued` (227) | pool, interface | none; lowered before the records are read, so the worst is one drawing more | SAFE |
| `ScheduledPublishWatcher._watcher` | any | `Gate` | SAFE |
| `LeaseWatcher`: `Watches`, `_notices`, `Windows`, `Hold._done` | any | `Gate` | SAFE |
| `LeaseWatcher.FolderWatch`: `_holders`, `_looking`, `_lookOnceMore`, `_stopped`; `_heldByOthers` | pool, interface | `_own`; volatile, replaced whole | SAFE |
| `LeaseWatcher.Changed` | raised on the pool | its listeners go through `RedrawOnce` or the dispatcher | SAFE |
| `LeaseFiles.StillToRemove`; `OfATest` | any | `Gate`; per flow | SAFE |
| `ScheduledPublishNotifier._registered` | interface | registered at launch before any window; a click hops to the interface thread; the scheduled process has one thread | SAFE |

**FAULT 3.** A teacher cancels a deploy set for later just as another window draws its list, and that deploy goes on showing for up to two seconds. Unlikely.

## (d) The assistants' loop

| Field | Threads | Protection | Verdict |
|---|---|---|---|
| `AssistAgent` 117, 742 to 906, 1675 to 1962, 2359: the conversation, the approval waited for, the turn's marks, the window's callbacks | interface | no await in it leaves the thread, and the window lets one turn run at a time | SAFE |
| the conversation and tools handed to `LocalModel.Ask` | interface | copied before its first await | SAFE |
| `AssistToolRunner.TheLastUndoMovedAStep`, `PreviewFollowsAChange` | interface | one turn's own | SAFE |
| **`LocalModel._serverProcess`, and the program it names** | pool (the start), a worker (the window's close) | was none; now the field is exchanged whole and the program is looked at and ended only under `_ending` | **FAULT 4** |
| `LocalModel.Port` | pool, interface | written before the start is awaited | SAFE |
| `LocalModel._serverLog`, `_serverLogTotal` | output handlers, pool, interface | `_serverLogGate` | SAFE |
| `LocalModel.ModelDirectoryOverride` | tests | null in the app | SAFE |
| `WindowServers.s_entries`, `Registration._entry` | any | `s_gate` | SAFE |
| `McpClient`: `_nextId`, the menu's three, the two streams | interface | one window's own, one call at a time; its awaits come back there | SAFE |
| **`AssistWindow._tools`, 45** | interface, and the close's worker | none for tools that answer as the window closes | **FAULT 5** |
| `AssistWindow._engineLogMark`, `_engineLinesRecorded` | pool, interface | `_engineLogGate`; the loop's one look at the count without it only decides whether to look again | SAFE |

**FAULT 4.** A teacher closes the assistant's window while its engine is still starting: the start could meet an error, or the engine could stay behind, holding several gigabytes of memory until the computer restarts. Unlikely.

**FAULT 5.** A teacher closes the assistant's window in the instant its tools answer, and the course stays held ("an assistant working on this course already") until Plantoir quits. Very unlikely.

## What was done

1. `EditUndoMenu.Landed` applies the host's answer to what the list last said and asks no window. The window still draws it on its own thread.
2. `ConPtyProcess` keeps the program's handle as a safe handle: each call holds it open until it returns, a stop holds it until it has acted, and a question asked after the run let it go is answered instead of failing.
3. `TaskScheduling.All` does not remember a list that was asked for before a change.
4. `LocalModel` exchanges its engine whole; a start that does not succeed always ends the engine it started, and only that one.
5. `AssistWindow.Begin` ends tools that answered after the window closed, off the interface thread (`ToolsThatAnswerTooLate`, in Core).

**After the review (24 December).**
- Its MEDIUM: the engine's `Process` was still used by two threads. One gate, `_ending`, round every look at it and every ending; closing the window also waits there for an ending under way.
- `LauncherRunner.StopEverythingItStarted` ends a launcher only under `RunningGate` and while its run still lists it (fault 6).
- `AssistModelStore`: one lock, as the review describes. A download stopped in the instant it fails was stopped, and nothing says otherwise.
- A window closed while its engine starts no longer writes "the assistant's engine would not start" on the trail.
- The tests' clean-up ends a program by the handle opened as it started; the late tools have a test of behaviour.

`SharedStateScanTests`' list is unchanged: the one new static field (`TaskScheduling._listChanges`) is written under `ListGate`.

## Set aside

- A working folder's Undo list unused for more than sixty days is removed at launch. A change made in that folder in the instant between its lock being let go and its folder being removed would lose its Undo.
- A build an outside assistant starts in the instant plantoir-mcp is leaving is not ended with the others.
- A download stopped and begun again at once can meet the first one's part file and say that it did not finish.

## For a clerk

Build the app and the tests. Classes: ValuesBetweenThreadsTests (new), UndoRedoGreyedChangedSinceTests, UndoWebsiteRecoveryTests, ScheduledDeployCancellationTests, TaskSchedulingTests, UndoScheduledDeployPlaceTests, SharedStateScanTests, AssistModelStoreTests, AssistantModelRemovalContractTests, McpLeavingTests, LocalModelTests, LocalModelEngineLogTests, ConPtyRedirectedParentTests, ConPtyLongLineTests, LaunchFailureTrailTests, PlanShareRunnerTests, and every class that runs `ScriptRunner` with a real launcher.

Must-fail: `vm-tools/guest/1096b-win-mustfail.json`, thirteen rows (8 and 9 changed after the review, 10 to 13 new). Row 7 turns red after 30 seconds.

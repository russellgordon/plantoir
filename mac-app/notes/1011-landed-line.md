# #1011: the website builder says when a preview's site has landed

**Invariant.** The preview opens on the line, and a run that never prints it still opens.

Started 05:01 on 2026-12-24, hard stop 08:21. Base `origin/int/68-ninth-window` ce280ce0d.

## Premise, checked on that base
- Nothing was built: no marker in the contract, `build_site.py` or either app.
- The code had moved: the wait is `SectionDetailView.waitForPreviewServer` (2915), the reading of the built page 3081, the late reload 3252 (the brief said 3354 and 3506).
- Documentation 05 said Quartz listens and then builds. The builder's `cli/handlers.js` builds, then listens (read in the image). 05 is corrected.

## What replaced what (Mac)
| Before | Now |
|---|---|
| Phase 2 read the built `index.html` once a second, for up to two minutes | Woken by the landed line. One look at the file only when the line never came. |
| Phase 2 searched the transcript for "Started a Quartz server" once a second | Collected as it arrives, and it wakes the wait |
| Builds over two minutes fell through to asking the address once a second | They wait for the line |
| The late reload read the file only | It also comes on the line |

Left as they are, on purpose:
- The ask of the address after the line, a second apart while it does not answer: the forwarded address announces nothing. Measured: the first ask answered three times of three, in 0.01 to 0.04 s.
- The 45 seconds of quiet (#225), and the ten minutes.
- The page last viewed (#504), asked again after a second: it is about one page during a rebuild.
- The other timed looks in the app wait for something else, never for a build: `AssistToolRunner` (a window to open), `PreviewStopper` (programs to end), `FolderActions` (Obsidian to quit), `NewCourseCreator`.
- A deploy: it waits for its build's run to end. The builder prints no line for it.

## Decided
- The line comes after the copy to the section's built folder AND after the server accepts a connection inside the builder.
- An older launcher's preview opens 45 quiet seconds after its server starts; the reading used to find it in a second or two. Nothing tells an old launcher from a new one sooner without a guess. The app replaces a folder's launchers whenever it loads the folder's courses.
- No trail line: nothing a teacher sees changes.

## The review's lows (2026-12-24)
- LOW 1, measured with a scratch section of 388 MB, three previews: `index.html` changed at 13.56, 6.04 and 6.38 s; the line at 15.31, 7.91 and 7.79 s. 1.4 to 1.9 s later, so the order stands. Not measured on Windows, which used to open when the server answered.
- LOW 2: a failed copy is made again (`test_a_copy_that_failed_is_made_again_and_then_lands`). LOWs 3, 4 and 6: contract text. LOW 5: the quiet is counted again from the line.

## What Windows must write (3l-7)
Change nothing under `contracts/` or `scripts/`: the line is printed by the shared `scripts/build_site.py`, natively on Windows too.

The exact line, on a line of its own, flushed, once in a run, in a preview only:

    PLANTOIR_SITE_LANDED: {"course":"ICS4U","section":1}

1. `ScriptRunner.cs`: `HasAnnouncedSiteLanded`, set when a COMPLETE line contains `PLANTOIR_SITE_LANDED:` (colour codes out, an unfinished line carried over), cleared when a new run starts, raised through `PropertyChanged`, and in `StandingProperties` so `WatchTheStanding` wakes. ConPTY can hold a line's end back (`ServerStartedAt` reads the unfinished line for that reason); the contract's case "not finished yet" says a part of this line is not the line. If ConPTY is seen to hold this one back, report it, do not read half a line.
2. `PreviewReachability.NextStep` (or a rule beside it): the eight `cases`. The address is tried only on `askForTheSite`, or on `askWithoutTheLine` after 45 quiet seconds. Windows reads no built file, so `askWithoutTheLine` is one try of the address before `GiveUpSilence`: today `GiveUpSilence` comes at that same moment, so the try must come first or an older launcher's preview never opens.
3. `SectionDetailView.xaml.cs`, `WaitForPreviewServer`: `TryTheAddress` waits for the line; the `Task.Delay(1000)` stays only for an address that did not answer after it.
4. The console already hides every `PLANTOIR_` line (`TranscriptBuilder.cs`): a test for this one.
5. Any stand-in launcher in the Windows tests that serves a site must print the line after its server listens, or it opens 45 seconds late.
6. Documentation 12: the wait's table (the row "The server answers"), the paragraph "What changes for a teacher is small", and "Rejected: Replacing the HTTP tries". Row 20b of `reference/1016-windows-timed-waits.md`.

Tests: every `lineCases` and every `cases` entry of `app-rules.json` → `previewPorts.theSiteHasLanded`, by name; the line wakes the watch; a new run forgets it; the marker is the contract's.

Red on Windows until then: none is expected. Nothing there reads the new key by enumeration, so the gap is SILENT; add the two case lists to the tests in the same commit as the code. `PythonToolchainTests` runs the shared Python tests: `test_site_landed.py` has not been run on Windows.

## Tests
- `scripts/test_site_landed.py` (7; seen red before the code), `scripts/test_machine_line_length.py`.
- `PreviewLandedLineTests` (9), `PreviewWaitDependencyTests`, and the page-driving `CoverageRefreshInThePageTests`, whose stand-in prints the line. The Swift tests could not be seen red first: they do not compile without the code. Rows: `vm-tools/guest/mac-1011-mustfail.json`, not run.
- Not run: `MarketingScreenshotTests` and the other UI tests that use `StubLaunchers`, which now prints the line. A real preview through the app was not run; the real builder was, three times.

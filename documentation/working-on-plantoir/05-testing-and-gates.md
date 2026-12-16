# Testing: what gates what

Which command gates which change, what Windows does and does not get from `verify.sh`, and the test-ordering rules. Moved from [`CLAUDE.md`](../../CLAUDE.md) word for word.

## Testing — what gates what

| Change | Gate |
|---|---|
| Toolchain (launchers, `scripts/`, Dockerfile, patches, `contracts/`) | `./verify.sh` — builds a fresh `quartz-teacher:dev-test` image from the working tree, checks the baked files match, drives the real launchers, and (6h-r, #597) presses every kind of diagram, sketch, graph, quiz, task box and runnable program in Chrome for Testing AND Safari's engine, then proves each of those rows red on a sabotaged copy (the keys-while-lines-run sabotage in Chromium only at a gate; documentation 06 → R says why). An engine not on the Mac is a SKIP by name, and the summary's last lines count every SKIP of the run; `PLANTOIR_REQUIRE_ENGINES=chromium,webkit ./verify.sh` makes a missing engine a failure (RELEASING.md step 2 and the `direct-release` skill's merge gate run it that way). It does not cover the network: offline, the rows that need Google's fonts or cdnjs are SKIPs even then. The one exception is PhET's simulation (#674): with the variable set, a Mac with no copy in the dev cache and no network to fetch one FAILS, so fetch it once beforehand (`python3 browser-checks/lib/plant_phet.py fetch`). Needs a TTY; from a non-interactive shell: `script -q /dev/null ./verify.sh`. Seven shared tests (`test_coverage_tab`, `test_dates_follow_the_class`, `test_front_page_title_repair`, `test_links_checklist`, `test_links_into_hidden_pages`, `test_page_sources`, `test_unreadable_page_settings`) need python-frontmatter, and an eighth, `test_grove_colours`, needs Pillow (#1052); a Mac's own Python may lack either (Pillow is on some Macs, not all). Run directly on a Mac without the module, they print one line and exit 77, which means not run, not failed; `verify.sh` runs them in the image (`documentation/02-docker-image.md`, #907). **One run at a time per Mac**: a second run says which one holds `/tmp/plantoir-verify-<uid>.lock` and exits 1 — run it again when the first has finished. **Set `PLANTOIR_APP` to the `Plantoir.app` built from the same tree** (the Debug build in that checkout's DerivedData, named in full): without it the #850 crawl of a deployed folder through the app is SKIPPED, and its line says so — a skip is not a pass. **Never with `PLANTOIR_APP` set while Russell is at the keyboard**: the crawl starts the app binary headless, measured on 2026-11-13 not to become an application or take the front (3 of 3, `browser-checks/check_headless_modes.py`), but what took his key window that day is still unknown. |
| macOS app | `cd mac-app && xcodebuild -project Plantoir.xcodeproj -scheme Plantoir -configuration Debug test -only-testing:QuartzTeachersTests`. **4 skipped is the baseline** (measured 2026-10-08 on `dev` 152a9d51c and on #457's branch, the same four, all opt-in: `FolderIdentityTests.testCanonicalPathIsWhatBinPwdPrintsInEveryPlace` wants `PLANTOIR_TEST_EVERY_PLACE=1`, and `NewCourseCreatorIntegrationTests.testWizardDrivenCourseCreationMatchesCommandLine`, `ScriptRunnerIntegrationTests.testPreviewBuildMatchesCommandLineResult` and `ScriptRunnerIntegrationTests.testPreviewServeModeServesTheSite` want `INTEGRATION_WORKSPACE`; it said 3 until then); **more than 4 skipped: read the reasons** — the tests that read the real window skip when it is on a desktop that is not showing, when the screen is locked, or when another account is using the Mac, and the menu test skips when another app takes the front midway; each says so (`documentation/09-mac-app.md`, #249, #315, #846). |
| macOS app, **through the real interface** | `cd mac-app && xcodebuild -project Plantoir.xcodeproj -scheme Plantoir -configuration Debug test -only-testing:QuartzTeachersUITests`, **alone on a quiet machine**. Part of no gate. An agent never quits the teacher's own Plantoir to run it: the target never ends a Plantoir it did not launch, and a test fails, saying so, if a launch ever does (#978c); a copy open from the same build folder makes each launching test fail before it launches, saying so (`documentation/09-mac-app.md`). Every test launches through `IsolatedLaunch` with `--state-dir` (#154), so the app keeps its trail and preferences in a temp folder of its own, which `UITestFolders` removes with the test's fixture once it has quit the app (#978); launchers are NOT redirected, so these run stub launchers only, and the marketing captures are the named exception. `AssistantRolloverUITests` is opt-in (`PLANTOIR_UI_TESTS=1`, real weights). `documentation/09-mac-app.md` → "Testing: the UI target keeps its state in `--state-dir`". |
| Windows app | `cd windows-app && dotnet test Plantoir.Tests/Plantoir.Tests.csproj` — which since 2026-09-07 also runs every shared `scripts/test_*.py` through `PythonToolchainTests`, so a change to the shared Python is gated on Windows too — and, since #886, every `help/tests/test_*.py`, from the repository root as `verify.sh` runs them. Runs them on the fetched runtime's Python (3.14.10) when there is one, else on PATH's `python`, and says which; FAILS rather than skips with neither. **Judge it by the TOTALS line, never the exit code** — `dotnet test` exits 1 for a failing test, for a test host that DIED underneath the run, and for a project that did not compile, and only the output tells the three apart. `.\run-tests.ps1` (repo root) runs the same command and says which happened; a convenience, not a gate. What each looks like, measured, is in `documentation/12-windows-app.md` → "Reading a test run". **A green totals line may carry NAMED GAPS** — contract keys this app does not implement yet, held open by name rather than left red; `windows-app/Plantoir.Tests/NamedGapLedger.cs` lists them with the issue and milestone that own each, and `contracts/README.md` → "Named gaps" says when one is allowed (and `RELEASING.md` step 2 says to read the ledger before cutting). The suite holds each entry to the last release Windows SHIPPED, read from `website/site.json` and `updates/windows.xml`, never the csproj, whose `<Version>` names the release being built; `publish.ps1 -Sign` holds them to `<Version>` and refuses the cut (#862). |
| Windows app, **through the real interface** | `.\run-ui-tests.ps1`, **run from the repository root** (every other command in this table starts `cd windows-app`; this one does not), — launches the x64 Debug `Plantoir.exe` with `--state-dir` and drives it with UI Automation, for what a unit test cannot see: that a control can be REACHED, that clicking it opens something, that the RENDERED text is what the model said in the order the contract fixes, that a scrolling list is not cut off at the bottom, that a panel follows the course a teacher selected rather than going stale, and that a sentence the contract pins is actually RENDERED where a teacher can see it rather than merely held in a constant. **Opt-in and part of no gate**: every test that drives the window carries `[UiFact]` and skips unless `PLANTOIR_UI_TESTS=1`, so a plain `dotnet test` builds them and runs none of those — only `AssertAbsentRuleTests` (three) and `HeldKeysMessageTests` (one), plain facts that pin the harness's absence rule and its held-key message and need no desktop. The key-handling rules (`HarnessSourceRuleTests`, #638) run in the unit project `Plantoir.Tests` since #1035, so the merge gate runs them. It is in the solution, so a SOLUTION build compiles it — the per-project commands this table names do not, which is the honest limit of the compile-rot protection. Needs a desktop session and the foreground, takes minutes, and CLOSES a running Plantoir (saying so, and not reopening it). `--state-dir` moves the whole state folder for the run, the window's own `plantoir-mcp` included (#641) — but the launchers compute the builds root from the real environment themselves (#664); only their refusal trail lines follow the redirect, through `PLANTOIR_TRAIL_DIR`, since #682. **Since bundle 11 (2026-10-01) the suite runs them END TO END** — Russell lifted the old "never preview or publish from a test" rule, because nothing proved course import, reference courses, Copy a Page, preview or publishing through the window: the wizard-to-preview, import, Copy a Page and publish-to-a-folder tests build into the REAL `%LOCALAPPDATA%\Plantoir\builds\<id of the test's temp working folder>`, and `DrivenApp.Dispose` stops their serves with the launcher's own `--stop`, ends anything still naming the run's folders, and deletes that builds folder, failed test or not. No test schedules a deploy (that would register a real Task Scheduler task), and Netlify/Cloudflare stay with `verify-deploy.ps1`. `documentation/12-windows-app.md` → "Driving the real interface" says what a test that runs a launcher owes. |
| Assistant routing | **Nothing.** Measured by hand — see below. |
| Signing the updater into a release, and the mac's update feed (`mac-app/release/`, `publish.sh`, `website/update_feed.py`, `website/update_feeds.py`) | `python3 mac-app/release/test_release_signing.py` and `python3 website/test_update_feed.py` — macOS only, ad-hoc signatures and a throwaway key only, in NO suite. Run them when that path changes and before any `publish.sh -Sign` (RELEASING.md step 4). **The Windows feed (`website/updates/windows.xml`, since 1.4.2) is checked by `website/windows_feed.py`** inside every `build.py` run — both signatures against `AppUpdates.PublicKey`, newest by version — and `--deploy` refuses feed files that are not byte for byte the committed ones (#428); `python website/test_windows_feed.py` is its test, plain Python on either machine and likewise in no suite. The installed app's Check for Updates… stays the end-to-end proof (RELEASING.md → "The update feed (Windows)"). |
| Publishing (any destination, `deploy.sh`/`deploy.py`, the preview→publish path) | `./verify-deploy.sh` — publishes to a folder, Netlify and Cloudflare, and every primary+secondary pairing, then FETCHES EACH SITE BACK and reads it. Deliberately NOT part of `verify.sh`: it needs three credentials, the network, and it creates real sites. Run it when the publishing path changes, and at **every** release, since #597 opens each host's deployed site in Chrome for Testing and in Safari's engine (both required; `./browser-checks/fetch-browsers.sh` once per Mac): its Result block must say `checked` for Netlify and for Cloudflare Pages, never `FAILED` or `NOT REACHED` (a host with no credentials is now a failure), and it counts the expected failures #566 removes (what a deployed site still asks of Google and cdnjs). Per host it also checks #892's pair: a second deploy with nothing changed builds and uploads nothing, and the live front page's `og:image` is on the site's own host or the leg's custom domain. A release also runs `./verify-deploy.sh --first-publish` (new sites, deleted at its end — RELEASING.md step 2, #712). `--self-test` first, offline, about 2 minutes. |

`verify.sh` **does not run on Windows** (bash, and it builds a Docker image;
Windows has had no Docker at all since 2026-08-19). What Windows does
and does not get from that, corrected 2026-09-07 — this used to say toolchain
changes made there have "no automated gate" at all, which is no longer true:

- **The shared Python IS gated there now.** `PythonToolchainTests` runs every
  `scripts/test_*.py` — DISCOVERED rather than listed, so no count is kept in
  step by hand (fifteen when this was written on 2026-09-07, eighteen later
  the same week) — the same files `verify.sh` runs, inside `dotnet test`, in about
  eleven minutes alone now that there are 119 of them (10 min 41 s alone on
  2026-11-14; eight seconds when there were fifteen, five minutes at 93), and
  each file may run 600 s before it is stopped as hung (#916). They need no Docker, no network and no
  credentials, and until 2026-09-07 Windows ran none of them, so a shared file
  could be broken from that machine with every gate on it staying green.
  Plantoir Help's `help/tests/test_*.py` run there too since #886, also
  discovered (seven files, about two and a half minutes;
  `documentation/12-windows-app.md` → "Plantoir Help on Windows").
- **The IMAGE is ungated there, because Windows has no image at all**: it
  carries its own runtime and builds natively (since 2026-08-19,
  `documentation/12-windows-app.md` → "Nothing here runs in a container"), so
  a change to the Dockerfile or the baked files made from Windows is gated
  only when `verify.sh` runs on the mac after the next sync. (This said
  "verify those by driving a real publish through the app" until 2026-09-27,
  which on Windows exercises the bundled runtime, not the image; bundle B's
  review found that stale Windows-builds-an-image reading here had misled a
  brief.)
- **Publishing for real is `verify-deploy.ps1`**, the Windows counterpart of
  `verify-deploy.sh` in the row above and opt-in for the same reasons. No suite
  runs either of them; `.githooks/pre-commit` says so when a commit touches the
  publishing path, and `RELEASING.md` requires a run — with nothing skipped —
  for any release that changes it (on the mac, `verify-deploy.sh` runs at
  every release, since #597). It needs `windows-app\Vendor\fetch-runtime.ps1`
  to have been run, and refuses a runtime without `vendor\pyodide`. A release
  needs a `-FirstPublish` run as well as a plain one (`RELEASING.md` step 2,
  #630 and #623). `-SelfTest` proves its Cloudflare wait (#680) and its
  retry of a brand-new site's files (#743) offline, 13 cases in about 30 s;
  run it before a credentialed run.

**The mac suite runs its test classes one at a time, and that is load-bearing.**
The scheme sets `parallelizable = "NO"` on the test target. `PreviewLeaseTests`,
`CourseActivityTests`, `CourseActivityPublishOnlyTests` and
`QuitConfirmationTests` all reset process-wide statics
(`PreviewLeases.reset()`, `CourseActivity.reset()`) around individual methods,
so turning parallel testing on would let one class wipe the state another is
mid-assertion on — an intermittent failure that looks exactly like a
production bug and is not one. Windows hit precisely this, one run in three.
If you ever flip that setting, put those classes in a serialised group first.

**Windows tests touching process-wide state must not run in parallel.** Preview
leases and the publish registry are statics and xUnit parallelises test
*classes*, so any class touching them belongs in the shared serialized
collection (`SharedActivityState` in `ModelTests.cs`). Skipping that produces an
intermittent failure that looks exactly like a production bug and is not one.

**Assistant changes** are covered by the mac unit suite for everything provable
without a model — the tier ladder, the server flags, the tool surface, the
approval gate. Nothing gates ROUTING: whether the model still picks the right
tool is measured by hand against a local `llama-server`, with the suites and
results in [`research/ai-assist/`](../../research/README.md).

**Launchers are snapshots.** Working folders copy them at setup; the app
refreshes any that differ from its bundled copies. A launcher fix reaches folders
through the app bundle — rebuild the app to test it end to end.

# A site draws its diagrams with its own Mermaid (#566, first piece)

**Invariant: a built site asks no other website for what draws its diagrams, and carries that file only while a page students can see has a diagram.**

- Premise: the issue says the image's Quartz already has mermaid in `node_modules`. It does not (v4.5.0's lockfile), so Mermaid is vendored and pinned as function-plot is.
- The version stays 11.4.0, the one Quartz asked cdnjs for, so diagrams look as they did. One file, `mermaid.min.js` (about 743 KB gzipped, fetched once and only on a page with a diagram), not the lighter modules: a school's web server that does not know `.mjs` would leave every diagram as its text.
- The rule and its 14 cases: `contracts/shared-rules.json` -> `mermaidDiagrams`. How it works: documentation/06, C2-41; the vendor folder: documentation/02.
- The `preconnect` to cdnjs, on every page of every site, is gone from `patches/Head.tsx`. cdnjs stays among the hosts an isolated page may use, for a teacher's own pictures.
- When it cannot be done (ruling 232.1): one of three messages, in the build's own output only, after a second try: the engine into a fresh folder, the script from the builder's own copy of it. The words are `mermaidDiagrams.buildMessages`; one page reads "1 page". A failed look through the pages, a second try that worked, and a site without a diagram say nothing. "Patched mermaid.inline.ts to load Mermaid..." is no longer printed.
- The computer's own reason goes on a hidden line, `PLANTOIR_DIAGRAMS:` (`mermaidDiagrams.marker`), never into a message.
- Version: 11.4.0 stays for this release (ruling 232.2); looked at again with Quartz 5 (#512).
- Tests: `scripts/test_mermaid_assets.py`. Must-fail rows: `vm-tools/guest/566-mustfail.json`.

**What each app owes**

- Both apps: nothing for the three messages, since the task's details show the build's own text. The reader for `PLANTOIR_DIAGRAMS:` is written (branch `issue/566-diagram-reason-on-the-trail`): `DiagramsNotSetUpReport` on each platform, from the same places as `PLANTOIR_KEPT_BY_UNDO:` (Mac `ScriptRunner`, `ScheduledDeploy`; Windows `BuildMachineLines`), writes `marker.trail.line` on the activity trail, and the event is in `activityTrail.mustRecord`. Tests: `DiagramsNotSetUpReportTests` on each, `BuildMachineLinesTests`, and `test_the_reason_is_an_event_both_apps_must_record`. Must-fail rows: `vm-tools/guest/566-apps-mustfail.json`.
- Mac: its contract tests, and the image rebuilt (`verify.sh`, both engines, and the sabotages "mermaid engine" and "own host off its pin"). A deployed `verify-deploy.sh`.
- Windows, written and NOT run, on every machine that builds (the PC and each virtual machine; the build stops while the runtime's `manifest.json` has no `mermaid` key):
  1. `windows-app\Vendor\fetch-runtime.ps1`. New in it: `https://registry.npmjs.org/mermaid/-/mermaid-11.4.0.tgz` (SHA-256 `26f7d5d5498cd889b32f911349b3772d517d99cb7c021f6a9cadca0d19f20e12`), from which it keeps `runtime\vendor\mermaid\mermaid.min.js` (2,571,838 bytes, SHA-256 `1bca2e3c09f0e33ccc6e701e9c79d5cfa87d5e929b35d3a4aea4e1ec069dc87b`) and `LICENSE`, and writes `"mermaid": "11.4.0"` in the manifest. A runtime otherwise current has the whole of `runtime\vendor` made again and nothing else.
  2. `dotnet test` with `ToolchainContractTests`: `TheWindowsRuntimeRecipesVendorVersionsAreTheContracts` now holds `mermaid` (`$MermaidVersion`), and the class's tests over every pin read the new row of `toolchain.json`. Then `PythonToolchainTests`, for `test_mermaid_assets.py` and `test_machine_line_length.py`.
  3. `windows-app\audit-runtime.ps1`: the line `outputs["mermaid"] = synthesise(work / "mermaid", "mermaid", pins["mermaid"]["value"])` adds the sixth tree; it must end with six trees audited and no advisory outside `npmAudit.accepted`.
  4. The virtual machines' snapshots renewed after the merge.

**The rest of #566**, the fonts served from the site and a typed-in font downloaded once at build, was built on 2026-12-31: `documentation/05-build-pipeline.md`, "A site serves its own fonts (#566)".

**Set aside, not built:** a fence whose language is written with a character code (`merm&#97;id`); a page saved with old Mac line endings (CR alone); a diagram on a page kept inside the Media folder.

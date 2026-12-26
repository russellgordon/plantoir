# A site draws its diagrams with its own Mermaid (#566, first piece)

**Invariant: a built site asks no other website for what draws its diagrams, and carries that file only while a page students can see has a diagram.**

- Premise: the issue says the image's Quartz already has mermaid in `node_modules`. It does not (v4.5.0's lockfile), so Mermaid is vendored and pinned as function-plot is.
- The version stays 11.4.0, the one Quartz asked cdnjs for, so diagrams look as they did. One file, `mermaid.min.js` (about 743 KB gzipped, fetched once and only on a page with a diagram), not the lighter modules: a school's web server that does not know `.mjs` would leave every diagram as its text.
- The rule and its 14 cases: `contracts/shared-rules.json` -> `mermaidDiagrams`. How it works: documentation/06, C2-41; the vendor folder: documentation/02.
- The `preconnect` to cdnjs, on every page of every site, is gone from `patches/Head.tsx`. cdnjs stays among the hosts an isolated page may use, for a teacher's own pictures.
- Tests: `scripts/test_mermaid_assets.py`. Must-fail rows: `vm-tools/guest/566-mustfail.json`.

**What each app owes**

- Mac: no app code. Its contract tests, and the image rebuilt (`verify.sh`, both engines, and the sabotages "mermaid engine" and "own host off its pin"). A deployed `verify-deploy.sh`.
- Windows: `fetch-runtime.ps1` again on every machine that builds (the build stops while the runtime's manifest has no `mermaid`), then `ToolchainContractTests` and `audit-runtime.ps1`; the virtual machines' snapshots renewed after the merge.

**Still to come in #566:** Google Fonts served from the site, and a typed-in font downloaded once at build.

**Set aside, not built:** a fence whose language is written with a character code (`merm&#97;id`); a page saved with old Mac line endings (CR alone); a diagram on a page kept inside the Media folder.

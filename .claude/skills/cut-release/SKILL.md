---
name: cut-release
description: Cut a Plantoir GitHub release - drafts teacher-friendly release notes from the commits since the last tag, verifies the bundle's SHA-256 into the notes, tags, and publishes via gh. Run when the user says to cut/publish a release.
---

# Cutting a Plantoir release

You are drafting for TEACHERS, not developers. The release notes are the
only part of the process that needs judgement; everything else is
mechanical. `RELEASING.md` is the authoritative checklist —
this skill automates its steps 5–6 and the note-writing.

## Before anything else: has the interface changed?

If this release changes what a teacher sees (a new control, a moved one, a new or
changed sentence), the UI/UX review page comes BEFORE the cut: run the
[`ui-review`](../ui-review/SKILL.md) skill, take Russell through the page, and cut
only when what it found is fixed and his rulings are in. Standing practice since
v2.0.0 (Russell, 2026-11-13). The smoke test that follows covers only what a
picture cannot show.

## Gather

1. Last release: `git describe --tags --abbrev=0 --match 'v[0-9]*'` (if no
   tag exists, this is the first release — summarize the product, not the
   delta). `--match` passes over `mirror-geogebra-…`, the tag of a file the
   website builder downloads, which is no version of Plantoir (#1231).
2. The story since: `git log <last-tag>..HEAD --pretty=format:'%s%n%b%n---'`
2a. **`RELEASING.md` → "Warnings the release notes MUST carry".** Read it
   before drafting, and carry every row into the notes in the teacher's own
   words. These are things a teacher must DO — usually before updating — as
   against the things they gain, and drafting from the commits alone will
   summarise them away: a caution lives in a commit BODY, and a body is what
   gets compressed. Clear the list in the same commit that moves the version
   line, exactly as the "Landed since" table is cleared.
2b. **`ROADMAP.md`.** In that same commit, delete the released version's
   section (only what shipped, on a one-platform cut), update the "Last
   updated" line and current release number, and check its issue numbers
   against the open milestones (`RELEASING.md` → "Trim the roadmap").
2c. **The deployed sites, rendered (#597).** Every cut's `./verify-deploy.sh`
   runs (both the `--first-publish` and the plain run, `RELEASING.md` step 2)
   end with "Rendered in Chrome and in Safari's engine, per host": both lines
   must say `checked`, never `FAILED` or `NOT REACHED`. Paste those lines,
   the expected-failure count (what #566 removes), the "A second deploy
   with nothing changed, per host" lines (#892) and any "answered on
   retry" lines into the release's record, beside the gate's totals.
2d. **A Mac cut: `StateDirectoryUITests`, run alone (#985)**, at the commit
   being released, with no other Plantoir open and nothing building on that
   Mac. It must read passed, not skipped; no gate runs it.
3. The bundle(s) to attach:
   - `mac-app/dist/Plantoir-macOS.dmg` (freshly built & notarized by `mac-app/publish.sh -Sign`, with Xcode 27.2, the only one installed.
     Check the `Xcode:` line publish.sh prints in its step 3 says 27.2; `RELEASING.md` step 4, #745)
   - `windows-app/dist/PlantoirSetup.exe` (freshly built & signed by `publish.ps1 -Sign`,
     which refuses while any named-gap ledger entry is owed by this version or an
     earlier one, #862; never build the installer another way)
   - (Optional) `windows-app/dist/Plantoir-win-x64.zip` (portable edition)

   **A cut may carry one platform's assets only** — see step 5 and
   `RELEASING.md`, "Two platforms, one version series". The other platform's
   binary is added to the SAME release later, so nothing here needs redoing
   when it arrives.

   Confirm with the user that the SIGNED & NOTARIZED bundles exist; never attach
   an unsigned one to a public release. Compute each asset's hash yourself:
   `shasum -a 256 <asset>` or `(Get-FileHash <asset> -Algorithm SHA256).Hash.ToLower()`
   from the EXACT file being uploaded, never trusted from memory or logs.

   **When the asset is on the other machine** — the Windows bundle is built
   and uploaded from the PC — you cannot hash it here. Take the hashes from
   the cut sheet, SAY in your report that you did not compute them, and ask
   whoever uploads to re-hash on that machine and confirm. Never present a
   hash you did not compute as if you had.
   
   Asset names are LOAD-BEARING: `Plantoir-macOS.dmg` and `PlantoirSetup.exe`
   (and `Plantoir-win-x64.zip`), exactly — plantoir.app's download links resolve
   `releases/latest/download/<asset-name>`, so a renamed asset silently
   breaks the site. Refuse to attach an asset under any other name — in
   particular `Plantoir-macOS-REHEARSAL.dmg`, which `publish.sh
   --rehearsal-feed` writes for the #204 dress rehearsal and which must never
   reach a real release.
3a. **When a mac DMG is attached, the release test files must have passed
   BEFORE it was built with `-Sign`** (`RELEASING.md` step 4) —
   `python3 mac-app/release/test_release_signing.py` and
   `python3 website/test_update_feed.py` (macOS only, ad-hoc and throwaway
   keys only; no suite runs them). Ask; if nobody can say, run them now, and
   treat red as a stop that means the DMG is rebuilt after the fix. And decide
   `--required-warning` for the update feed now: pass it when "Warnings the
   release notes MUST carry" has a row for this release.

   The same evergreen URL is why a one-platform cut has to touch the site:
   the moment the new release becomes "latest", the missing platform's
   evergreen link 404s. See "Publish", step 2.
3b. **The marketing screenshots must be taken, committed and checked BEFORE
   anything is published — a stop, not a reminder.** `build.py --deploy`
   (Publish, step 2) refuses while any `website/shots.json` entry marked
   `awaiting_capture` lacks `site/img/<id>-light.png` or `-dark.png`
   (`release_readiness_refusal`). Step 2 runs AFTER the release is public (step
   1) and the feed is built (step 1a), so a refusal there leaves a published
   release, an update feed that is not live, and a site still offering the
   old version. So, before step 1:
   - run the `marketing-screenshots` skill (`python3
     website/shots/capture.py --scenes`, which takes every scene in BOTH
     colour schemes) against the build being released;
   - commit the promoted images on an issue branch and get them to `main`
     with everything else (CLAUDE.md rule 6 — the merge is Russell's);
   - `python3 website/build.py --check` must be clean, with **no
     awaiting-capture note** in its output — except a note ending
     "waiting on #<n>": a shot marked `waiting_on: "#<n>"` in shots.json goes
     out without its picture by decision (`--deploy` lets it through). Read
     that issue: if it is closed, the pictures should be there; if open, say
     in the release hand-over that the site ships without them (v1.4.0:
     #367, schedule and how-i-teach);
   - run `python3 help/build_help.py --release-web <scratch folder>`; it must
     succeed before the tag;
   - dry-run the refusal itself with the new version, from `website/`:
     `python3 -c 'import json,build; s=json.load(open("site.json"));
     s["version"]="<version>"; print(build.release_readiness_refusal(s,
     json.load(open("shots.json"))))'` must print `None`. (On 2026-09-27,
     before v1.4.0, it named eight shots.)
4. Confirm the version of every platform this cut ships matches the
   intended tag (step 5 says how), and that the working tree is clean. Confirm you are on
   `main` with `dev` fully merged in (`git log main..dev` is empty) — the tag
   and the website commit both land on `main` (CLAUDE.md rule 6). **A hotfix
   is the exception**: it is built on `hotfix/<version>` from what shipped,
   `dev` is NOT merged in, and the check is step 5's hotfix bullet. After the
   website push, merge `main` back into `dev` so the branches do not drift.
5. Check `MARKETING_VERSION` in `mac-app/project.yml` and `<Version>` in
   the csproj against the tag. **This step CHECKS the number; it does not
   raise it** (#861, 2026-11-13). Each number was raised on `dev` when work
   on the release started, right after the previous cut's merge back into
   `dev` (`RELEASING.md` → "When the number is raised"), so test builds say
   the release they are heading for. A mismatch between the two files is a
   QUESTION, not automatically a stop: the version names which CONTRACTS a
   build passes, and a platform that ships nothing in this cut ships no
   bundle under this tag.

   **Decide it from the ASSETS this cut attaches, never from what the two
   files say.** The list you gathered in step 3 is the whole input; do not
   ask which platforms are "involved", ask which binaries are going up. Then:

   - **Every platform whose asset is attached must ALREADY read the tag's
     number.** No exceptions and no judgement. A LOWER number is a stop and
     a question for Russell: the start-of-work raise was missed, and the
     platform's gate ran at the old number. Raise it, re-run that gate, and
     only then build the bundle. A HIGHER number is a stop too: it names a
     later release, and a bundle built from it would be mislabelled.
   - **A platform shipping no asset leaves its number where it is**, at,
     above or below the tag. Below means it has not started on a newer
     release; at or above means it is working toward one. Do not move it
     "so the files agree". Nothing reads it to decide what shipped: the
     download cards and `build.py --deploy`'s feed checks read `site.json`
     and the feeds (`build.shipped_version`).
   - **A hotfix is built from what SHIPPED and keeps its own number**
     (`RELEASING.md` → "When the number is raised" has the measured history
     and the whole procedure). `main` is not a hotfix base in general: since
     #861 every merge of `dev` into `main` between cuts brings `dev`'s raised
     number and unreleased code with it. **`<base>`** is the commit the
     platform's shipped bundle was built from: the tag for the mac (`v1.9.3`
     today), the catch-up merge for a platform that joined the tag later
     (8107d8723 for Windows; from `v1.9.3`, `-- windows-app/` prints 120
     files, all the catch-up's). Branch `hotfix/<version>` from `<base>` and
     raise that platform's number there only (1.9.3 to 1.9.4; `dev` keeps
     2.0.0). **Check on the branch, before building and before it merges:**
     `git rev-list --first-parent --merges <base>..hotfix/<version>` prints
     nothing, and READ
     `git diff --stat <base> hotfix/<version> -- mac-app/ scripts/ support/ patches/ contracts/ Dockerfile setup.sh preview.sh deploy.sh setup.ps1 preview.ps1 deploy.ps1 setup.bat preview.bat deploy.bat`
     (`windows-app/` in place of `mac-app/` for Windows), which must list
     only the hotfix's files and the version line. Then confirm
     `git diff --stat <base> main -- mac-app/ scripts/ support/ patches/ contracts/ Dockerfile setup.sh preview.sh deploy.sh setup.ps1 preview.ps1 deploy.ps1 setup.bat preview.bat deploy.bat`
     (likewise for Windows) prints nothing, so the tagged merge is the
     commit the bundle was built from. If it prints anything, or `<base>` is
     older than `main`'s last release, this procedure does not cover it:
     ask Russell. **As written today every mac hotfix goes to Russell**: from
     `v1.9.3` that command prints `10 files changed` (shared `scripts/`
     files from the Windows catch-up); from 8107d8723 the Windows one prints
     nothing. Merge the branch into `main` with `--no-ff`, put the TAG on
     that merge commit on `main` (CLAUDE.md rule 6), never on the branch,
     and make the website commit. Merge `main` back into `dev`: git stops on
     `project.yml` (`main` 1.9.4, `dev` 2.0.0) and it resolves to `dev`'s
     side, which keeps the next release's number; the csproj conflicts the
     same way since #862 raised `<Version>` on `dev`. The next cut's
     step 5 check confirms it. If the hotfix takes the number `dev` is
     heading for, `dev`'s release moves up with its milestone: ask Russell.

   **After the cut, each platform's number on `dev` is the next release THAT
   platform will ship.** Once `main` is merged back into `dev` (step 4),
   raise the number of each platform that SHIPPED in this cut to its next
   release's milestone number, in a commit of its own, and re-run `xcodegen
   generate` for the mac. A platform that shipped nothing keeps its number
   until its own cut. Check the text against the three cases:
   - Both ship 2.0.0: both read 2.0.0 now; after the merge back both go to
     the next milestone (say 2.1.0).
   - The mac ships 2.0.0 alone: `MARKETING_VERSION` goes to 2.1.0 and
     `<Version>` STAYS at 2.0.0, so the Windows catch-up joins v2.0.0 at the
     tag's number (the catch-up rule below). `<Version>` goes to 2.1.0 after
     that catch-up.
   - A 1.9.4 hotfix while `dev` says 2.0.0: nothing is raised on `dev`;
     the merge back keeps `dev`'s 2.0.0.

   `website/site.json`'s `version` is NOT raised then: it is the released
   version line, and it moves in this cut's website step.

   **The catch-up cut has its own rule, and it is the one people get wrong.**
   When the lagging platform later joins a tag that already exists, it is
   shipping an asset — so the first bullet applies in full: its
   `MARKETING_VERSION` must have been raised to that tag's number, with its
   gate run and its suite green, BEFORE the bundle was built. The signal to
   check is the bundle itself rather than the file: read
   `CFBundleShortVersionString` out of the built `.app` (or `--version` from
   the exe) and compare it with the tag, because `project.yml` can be edited
   after a bundle is signed and the file will then lie about the artifact.
   Done first for the macOS DMG joining v1.1.0, 2026-08-20.

   (`project.yml` is the source; the Xcode project is generated from it, so
   edit `project.yml` and re-run `xcodegen generate`. `CFBundleVersion` is
   NOT a version to check against the tag — it is the derived build number,
   `git rev-list --count HEAD`, applied by `publish.sh`; `project.yml`
   carries only a placeholder for local builds.)
6. **Confirm the release target repository (`russellgordon/plantoir`).**
   The remote `origin` and `website/site.json` (`repo_url`) both point to
   `github.com/russellgordon/plantoir`. Confirm this with the user, then pass
   `-R russellgordon/plantoir` explicitly on every `gh` call. Verify the target
   first with `gh repo view russellgordon/plantoir` — if that fails, stop and
   say so rather than publishing.

## Write the notes

Style rules, in order of importance:

- **Normie-friendly**: a teacher who has never read a commit message
  must understand every line. "The sidebar no longer folds up after you
  create a course" — not "Reconcile TreeView ItemsSource in place".
- Group under at most three headings, in this order, omitting empty
  ones: **New**, **Improved**, **Fixed**.
- One line per item, plain sentences, no jargon, no file names, no
  commit hashes, no PR references.
- SKIP internal work entirely: refactors, test infrastructure, CI,
  release machinery, doc reshuffles, anything a teacher cannot observe.
  Many commits produce NO line — that is correct behaviour.
- Merge related commits into one line (three commits fixing the same
  sidebar bug are one bullet).
- **v2.0.0: the release notes, on both platforms, say nothing about symbolic
  links (or "linked" pages or folders).** Russell, 2026-11-27: symbolic links
  in a course's working folder are not supported; the handling built and then
  removed during the sprint (#899, #1055) is never described. Before showing a
  draft, search it for "symbolic link", "symlink" and "linked page".
- **Keep the app's two words apart** (#443, v1.4.4): DEPLOY is putting a
  site online — Netlify, Cloudflare or a folder; PUBLISH is only marking a
  page so that the next deploy includes it, and nothing leaves the
  computer. "Deploy a section to more than one place at once", never
  "Publish a section to…". (This skill's own "publish a release" is about
  GitHub releases, a third sense, and stays.)
- Cover BOTH platforms when the release carries both assets; label
  platform-specific items "(Windows)" / "(Mac)" only when they truly
  apply to one side.
- **When only one platform ships, say so in the first line, plainly** —
  "macOS: no changes", or the reverse, and where the other platform's
  download currently comes from. `RELEASING.md` requires that sentence:
  it is the entire cost of keeping one version series, and it is cheaper
  than every support conversation under two.
- End with a **Downloads** section listing each attached asset, its
  size, and its SHA-256 in a table:

  | File | Size | SHA-256 |
  | --- | --- | --- |
  | Plantoir-macOS.dmg | 49.0 MB | `5708cc…` |
  | PlantoirSetup.exe | 62.1 MB | `043a1c…` |

  Below the table, one line: "The SHA-256 lets your IT department verify
  the download is genuine."

Show the drafted notes to the user for approval BEFORE tagging or
publishing anything.

## Publish (after approval)

1. **Create GitHub Release as DRAFT and upload assets first.**
   This avoids the 404 race condition where Netlify deploys the website before
   GitHub finishes receiving the binary assets:

```bash
# Create draft release
gh release create v<version> --draft -R <owner/repo> \
  --title "Plantoir <version>" --notes-file <notes.md>

# Upload all assets
gh release upload v<version> <assets...> -R <owner/repo>

# Publish the release (un-draft)
gh release edit v<version> --draft=false -R <owner/repo>
```

   `gh release view v<version>` resolves a DRAFT by tag name, so the upload
   works from the other machine without a release id. A draft does not create
   the git tag; if the other machine needs a real tag to build or verify
   against, push an annotated one yourself and target the draft at it.

1w. **The Windows update feed — when this cut attaches `PlantoirSetup.exe`.**
   Since Windows 1.4.2 an installed copy asks
   `plantoir.app/updates/windows.xml` for new versions (#337). The feed is
   built and signed ON THE WINDOWS PC, from the exact installer being
   uploaded, with `netsparkle-generate-appcast` and the key in
   `%USERPROFILE%\.plantoir-release` — the command (it ADDS an item with
   `--reparse-existing`, its plain-text notes from
   `windows-app/release-notes/<version>.md`) and the signature checks are in
   `RELEASING.md` → "The update feed (Windows)". `python website/build.py
   --check` verifies both signatures, and `--deploy` refuses unless the
   newest item is the release `site.json` says Windows shipped in (its
   card's pin, else the version line, `build.shipped_version`) and
   `<Version>` is not below the feed's newest item (#861); confirm too that it carries this installer's
   length; if it does not, stop — a Windows release with a
   stale feed is offered to nobody. Never print the private key, and never let
   the feed's line endings change (`.gitattributes` keeps them).

1a. **Build the mac's update feed — only when this cut attached a mac DMG,
   and only NOW, after the release is published** (a feed deployed before its
   download exists offers every teacher an update that 404s):

```bash
python3 website/update_feed.py macos --version <version> \
  --dmg mac-app/dist/Plantoir-macOS.dmg --notes <approved-notes.md> [--required-warning]
```

   It must be the EXACT file you uploaded — hash it and compare with the
   Downloads table first. `--notes` is the SAME approved notes file: the
   generator drops, for the Mac's update window, the Downloads section with
   its checksum table, every line labelled "(Windows)", and the
   "Windows: …" sentence, whether it is a line of its own or a sentence in
   the first paragraph, plain or bold (#658; until then only the line of its
   own was dropped, and the notes of 1.4.4, 1.7.2 and 1.8.4 to 1.8.7 showed
   it to Macs) — which is one more reason to label platform-only lines as
   the style rules above say. Run it from the main checkout. Since
   2026-09-29 Sparkle's `generate_appcast` and `sign_update` there are on the
   `plantoir-macos` key's access list: "Always Allow", Russell's choice so a
   cut runs unattended. The trade-off he accepted is that those two tools can
   use the key without asking. So no Keychain prompt appears. From any other
   checkout or worktree it may still ask, once per tool (`generate_appcast`,
   then `sign_update --verify`). Answer **Allow** there, and never "Always
   Allow" for a second copy. If a prompt appears in the main checkout (after
   `fetch-sparkle.sh` replaced the tools, say), answer **Allow**, finish the
   cut, and tell Russell the grant needs renewing. Nothing prints the key. It writes
   `website/updates/macos.xml` and `website/updates/macos-notes.html`; commit
   both with the version line in step 2 (stage them by path). A cut with no mac
   DMG leaves both alone. See `RELEASING.md` → "The update feed (macOS)".

   **Deltas (#312).** When the feed already holds earlier builds, the run
   downloads their DMGs (up to three, ~410 MB each, from their own releases),
   makes a delta from each, puts every earlier item back as it was and signs
   the feed once more — so `sign_update` signs a third time — silently from
   the main checkout, or with a third prompt elsewhere (answer **Allow**). It prints each `.delta` it wrote beside the DMG.
   **Upload every one of them to THIS release now, before step 2 deploys the
   feed**:

```bash
gh release upload v<version> mac-app/dist/*.delta -R <owner/repo>
```

   A delta the feed names and the release lacks makes Sparkle fall back to the
   full download silently. `build.py --deploy` does NOT refuse it: the check
   runs AFTER the deploy (`update_feeds.verify_live`) and prints ❌ for a
   delta that does not answer, so upload first and read that line. The first release
   with Sparkle (v1.4.0) has none — nothing before it is in the feed.

2. **Update and deploy plantoir.app**:
   Set `version` and `released` in `website/site.json`, redraw brand images,
   rebuild, and push.

   **If this cut carries one platform only, pin that platform's download card
   in `website/site.json` → `downloads` in the same commit** — set its
   `pinned` to the last version that has the asset, which is the newest item
   in that platform's update feed and never its project file's number (that
   names the release being built, #861) (since v1.4.0 the cards are
   drawn from that list; `index.html` holds only `{{download_cards}}`). The cards use GitHub's
   evergreen `releases/latest/download/<asset-name>` URL, which starts
   resolving to the NEW release the moment it publishes — and the release has
   no asset for the lagging platform, so that button 404s for every visitor on
   that OS. Pin it to the last release that HAS the asset
   (`releases/download/v<older>/<asset-name>`) — the card then says
   "version <older>" by itself.

   **Then un-pin it in the release that catches the platform up** (`pinned`
   back to `null`). A pinned card keeps working forever, which is exactly why it is
   easy to forget: it serves an old version from a button that looks healthy.
   `site.json → downloads_note` says all of this too — first done for v1.1.0
   (Windows only), 2026-08-20.

   **And while the Windows card is pinned behind the mac, check
   `site.json → availability`**: each v1.4.0-and-later feature section says
   "On the Mac. The Windows version gets this in a later release." while its
   `windows` flag is false. Flip the flags for what the Windows installer being
   released actually has.

```bash
# Redraw brand images if needed
python scripts/brand_images.py --install-card

# Rebuild site
python3 website/build.py
python3 website/build.py --check

# Commit and push, then deploy — the Netlify site is NOT Git-connected,
# so pushing publishes nothing; the deploy is its own explicit step
git add website/site.json site/ brand/
git add website/updates/macos.xml website/updates/macos-notes.html   # only when step 1a ran
git add website/updates/windows.xml website/updates/windows.xml.signature   # only when step 1w ran
git commit -m "Update website for v<version> release"
git push origin main
python3 website/build.py --deploy
```

Before publishing, `--deploy` refuses if any picture a Mac visitor is shown,
or any of the Windows figures retaken natively (#380), lacks its window's own
corners (#375); that is a stop — retake the picture
(`marketing-screenshots` skill), never mask or crop it to pass.

`--deploy` fetches `https://plantoir.app` afterward on its own and confirms
the live version-note line matches `site.json` — watch its output for the
✅/⚠️/❌ line rather than assuming the push alone means teachers can see the
new version. A ❌ means the site did not pick up the deploy after several
retries; tell the user, point them at `https://app.netlify.com`, and do not
report the release as complete until `python3 website/build.py
--verify-deploy` comes back ✅ — which, since #204, also means every update feed
is live as committed and its newest download answers (a mac cut is not
complete while the feed line is ❌: teachers are either offered nothing or
offered a download that is not there). A ⚠️ (network problem reaching the site, not
a confirmed mismatch) is worth one retry of `--verify-deploy` before treating
it as a real problem.

3. **Tell Russell how many people are using Plantoir — the backwards-looking
   estimate (standing order, 2026-10-31, #510).** There is no census feature,
   by decision: the GitHub download count per release asset is the census.
   Since 1.4.0 every installed Mac fetches each new DMG or delta from the
   release itself through the updater, and since 1.4.2 Windows fetches the
   installer the same way, so a release that draws a steady 4–8 downloads
   within a day or two of shipping is installed copies updating, not
   curiosity clicks. After the release is public, run:

```bash
GH_TOKEN="$(gh auth token --user russellgordon)" gh api --paginate repos/russellgordon/plantoir/releases \
  --jq '.[] | "\(.tag_name)\t\(.published_at[:10])\t" + ([.assets[] | select(.name|test("dmg$|Setup.exe$|win-x64.zip$")) | "\(.name)=\(.download_count)"] | join("  "))'
```

   Then give him, in the hand-over, a short table of the last few releases
   per platform and ONE rough estimate of the installed base, saying what it
   cannot tell apart (his own machines, the cut's own verification downloads,
   deltas versus full DMGs, a download that was never installed). The first
   reading, 2026-10-31: Mac DMGs 4–8 per release through 1.8.x and 8 for
   1.9.0; Windows installers 19 and 16 in August 2026, then 3–13; estimate
   "a handful of real Macs, probably under ten, and a few Windows installs,
   most of them August trials". The estimate is for him, not for the notes.

**Redraw the brand images in the same commit as the version line.** After
editing `website/site.json` and rebuilding, and before tagging, run:

```
python scripts/brand_images.py --install-card
```

This draws the og:image, the profile photos and the Bluesky banner from
`mac-app/Plantoir.icon`, and installs the card to `site/social-card.png`
so the `--deploy` step publishes it with the rest of the site.

The output is deterministic, so **the normal outcome is no diff at all** —
`git status` stays quiet and you commit only the version line. Do not
report that as a failure or re-run it. Files change only when the icon,
the palette or the tagline moved since the last release — or when Pillow
changed underneath: a newer Pillow can re-encode an unchanged PNG or move the
wordmark a pixel (12.2.0, #446). Look at the pictures before calling that a stop.

If it does produce a diff, stop and show the user the changed images
before committing: `site/social-card.png` is a public, widely-cached
og:image, and a release push deploys it. Say plainly which files changed
and why you think they did. Commit them alongside the version line so the
card and the release ship together.

Stage by path — never `git add -A`. Other work may be in the tree.

See "Brand images" in `RELEASING.md`.

## Correcting the notes AFTER a mac release is public

Learned 2026-11-01 (v1.9.1): Russell reworded a paragraph of the notes
after the cut, and editing the GitHub release and `website/updates/
macos-notes.html` was NOT enough — the Mac's update window kept showing the
old text. **The feed `website/updates/macos.xml` embeds this release's
notes inside each item's `<description>` CDATA, and the feed is signed**, so
the only honest way to change what a Mac shows is to regenerate and re-sign
it from the SAME DMG. Three places carry the notes; change all three:

1. **The GitHub release body:** `gh release view v<v> --json body --jq .body
   > /tmp/body.md`, edit the paragraph, `gh release edit v<v> --notes-file
   /tmp/body.md` (the owner-account `GH_TOKEN` form).
2. **The feed, on `main`:** put the feed and its notes page back to the state
   BEFORE this release's feed run (`git checkout <website-commit>~1 --
   website/updates/macos.xml website/updates/macos-notes.html`, where
   `<website-commit>` is the "Update website for v<v>" commit), fix the
   paragraph in the approved notes file, and run step 1a again:
   `python3 website/update_feed.py macos --version <v> --dmg
   mac-app/dist/Plantoir-macOS.dmg --notes <notes.md>` — the DMG must be the
   exact uploaded one (hash it first). It rewrites both files, prepends the
   corrected section to the notes page, and remakes the deltas: **re-upload
   every `.delta` with `gh release upload v<v> mac-app/dist/*.delta
   --clobber`**, because the feed now names the regenerated files.
3. **plantoir.app:** `python3 website/build.py && python3 website/build.py
   --check`, commit `website/updates/macos.xml`,
   `website/updates/macos-notes.html` and `site/` by path on `main`, push,
   `python3 website/build.py --deploy`, then `--verify-deploy` ✅; merge
   `main` back into `dev`.

**Rewording MORE than the newest release (#841, 2026-11-13: 23 items at
once).** Do not use step 2: it would need every release's DMG and would remake
and re-upload every delta, only to change text that sits outside each
download's own signature. Instead, on `main`:

- Each item's `<description>` is the cumulative notes page as of that release.
  Render each release's approved notes with `update_feed.notes_section` (its
  version, build number and required warning as the item has them), and rebuild
  every item's description and `macos-notes.html` from those sections.
- First prove the rebuild: rendering the OLD notes must give the old feed back
  byte for byte. Then check that nothing but the notes changed: enclosures,
  deltas, lengths, download signatures and `criticalUpdate`.
- Sign the feed again as a whole with `sign_update`, and verify it against the
  app's `SUPublicEDKey`. Then steps 1 and 3 above, for every release reworded.
- Read the live feed back and compare every item with the approved text.

The Windows feed's signature covers its notes and its key is on the Windows
PC, so that feed is signed there (#857).

Check with a sentence from the OLD text, not a word count: `grep -c "<old
phrase>" website/updates/macos.xml` must be 0 and the new phrase 1 (an
earlier release's notes may share ordinary words). An open update window
keeps the old text until the app checks again; Check for Updates… refetches.

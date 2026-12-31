# How the toolchain ships, and its traps

How the toolchain reaches a working folder, and the two traps that cost real time when you edit it. Moved from [`CLAUDE.md`](../../CLAUDE.md) word for word.

## How the toolchain ships

There is no Docker Hub. The full build recipe (Dockerfile, `patches/`,
`scripts/`, `support/`, `contracts/`, launchers) is bundled inside the app and mirrored into
each working folder's `.toolchain/`. The launchers:

- tag the image `teaching-quartz:src-<hash>`, where the hash covers every file
  in the build context — a changed recipe means a new tag, a rebuild and a
  recreated container, with no update checks anywhere (this is about the
  IMAGE: the released app itself does check plantoir.app for a new version of
  the app once a day, #204);
- build with BuildKit (`docker buildx build --load`) — the legacy builder
  corrupts a layer, so don't remove that;
- name containers `teaching-quartz-<hash of /bin/pwd -P>`, one per working
  folder, after moving into `$(/bin/pwd -P)`. `/bin/pwd`, not bash's built-in
  `pwd -P`, which keeps the TYPED case and Unicode form and gave one folder
  two containers (#189). The Swift side derives the identical name through
  `FolderIdentity.canonicalPath` (`fcntl(F_GETPATH)`) — not `realpath`, which
  keeps a `/System/Volumes/Data` prefix `/bin/pwd` drops, and not Foundation's
  `resolvingSymlinksInPath()`, which strips `/private` — and compares folders
  with the same function, so don't swap one for the other;
- probe a free host port block per container (8081/8091/8101…, walking up
  through forty blocks and skipping any block another folder's container
  holds, stopped ones included, or anything on the Mac, in ANY account, is
  listening on — the kernel's `netstat` list joined to `lsof`, since #310 —
  `contracts/app-rules.json` → `previewPorts`,
  one block of code shared by all three launchers), mapping to
  fixed container ports 8081–8084 for sites plus 9081–9084 for Quartz's
  live-reload websockets (`--wsPort` = port + 1000 — without it, concurrent
  previews collide on the websocket even with distinct site ports);
- give the container **TWO** bind mounts, not one: `courses/` at
  `/teaching/courses`, and `~/Library/Application Support/Plantoir/builds/
  <folder id>` at **its own absolute path**. The second is where built
  websites live — `courses/<CODE>/.merged_output` is a symlink to it, so the
  link has to resolve to the same string on both sides. A container missing
  that mount is recreated, because a mount cannot be added to one that
  already exists — and, since #94, only once nothing is running in it: every
  recreation waits for a build or publish and refuses while a preview from
  the folder is open (`documentation/03-launcher-scripts.md`). Every launcher creates the same mount set; if one of them
  stopped, two launchers would recreate the container away from each other
  on alternate runs. The rule, and what was rejected, is in
  [`contracts/shared-rules.json`](../../contracts/shared-rules.json) →
  `buildOutputLocation`.

The image carries **wrangler**, Cloudflare's own deploy CLI, used by
`scripts/deploy.py` for the Cloudflare Pages destination (their upload protocol
— BLAKE3 hashing, short-lived JWT, batched uploads — is undocumented enough that
reimplementing it would break teachers' publishing whenever Cloudflare changed
it). It is pinned exactly, at 4.171.1 since #1066 (4.156.0 from #699, whose
miniflare pinned a ws with a high advisory), in a late layer of its own, and in
a project of its own, `/opt/wrangler`, whose `package.json` overrides ws (#667);
it was held at 4.80.0, below 4.87 (the first wrangler whose engines need
Node 22), until the image (#640) and Windows' runtime (#675) both ran Node
22.23.4, and that move retired the `mustStayBelow` ceiling on both platforms.
Since 4.108 wrangler sends an AI agent's deploy of a NEW static project to
Workers instead of Pages; `deploy.py`'s `--branch=main` and its API-made
project are what keep it on Pages, so do not drop either
(`documentation/07-deployment.md`). **If you raise Node, revalidate Quartz before chasing a
newer CLI.**

First-run bootstrap: if Docker isn't available, the launchers install pinned
static binaries (Colima, Lima, the Docker CLI, buildx) into `~/Library/
Application Support/Plantoir/tools` — no Homebrew, no admin rights. Since #312
the app CARRIES those helpers and the VM's starting disk, and hands them over
through `PLANTOIR_BUNDLED_HELPERS`; downloading them is only the fallback, for
a launcher typed at the command line or a copy the app does not have
(`documentation/03-launcher-scripts.md` → "Where the helper programs come from
(GitHub #312)"). The image lives inside the Colima VM's disk (`~/.colima`).

### Editing the toolchain: two traps that cost real time

A change to `scripts/`, `support/`, `patches/`, `contracts/` or a launcher does
**not** reach
a working folder until it has travelled through the app bundle. The app mirrors
its bundled copy into `.toolchain/` whenever it touches a folder, and the
launchers hash that folder to name the image. The chain is: edit → **rebuild the
app** → relaunch → next preview refreshes `.toolchain/`, changes the image tag,
recreates the container, and finally runs your change. Skip the rebuild and
everything downstream keeps running the old toolchain while looking perfectly
healthy.

**Trap 1 — Xcode may not copy your edit.** These are declared in `project.yml`
as folder references (`type: folder`), and Xcode tracks a folder reference by
the **directory**. On macOS, editing a file *inside* a directory does not change
that directory's modification time; only adding, removing or renaming an entry
does. An incremental build therefore decides the folder is unchanged and skips
the copy — the build succeeds and the app still carries the previous script.
Force it:

```bash
cd mac-app
xcodegen generate     # rewrites the project, so resources are re-copied
xcodebuild -project Plantoir.xcodeproj -scheme Plantoir -configuration Debug build
```

**Trap 2 — quit the running app first.** Xcode's Run only terminates an instance
*it* launched. If Plantoir is already running, ⌘R gives you a **second** instance
beside the first — and both rewrite `.toolchain/` whenever they touch a folder,
so a stale instance can overwrite the good scripts the new one just wrote.

```bash
osascript -e 'quit app "Plantoir"'; sleep 2
open ~/Library/Developer/Xcode/DerivedData/Plantoir-*/Build/Products/Debug/Plantoir.app
```

**Ask the app what it is actually carrying** rather than assuming — this settles
both traps in one line:

```bash
grep -c <something-from-your-edit> \
  ~/Library/Developer/Xcode/DerivedData/Plantoir-*/Build/Products/Debug/Plantoir.app/Contents/Resources/scripts/build_site.py
```

`0` means the resource copy was skipped and you are testing the old toolchain.
The same check works against a working folder's `.toolchain/`.

**A related rule for the build scripts.** Patches in `build_site.py` fall into
two groups: those inside `if full_rebuild or not output_dir.exists():` run only
when the Quartz scaffold is first copied; those in the ALWAYS section below it
run on every build. A fix that existing course folders must pick up has to go in
the ALWAYS section and be idempotent — otherwise it reaches new courses only,
and every folder built before the fix stays broken until someone passes
`--full-rebuild`.

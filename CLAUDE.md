# Working on Plantoir

**Start here.** This file is the entry point for anyone — human or AI — working
in this repository. It carries the rules that override default behaviour, the
traps that cost real time, and a map of where everything else lives. Deep dives
are in [`documentation/`](documentation/README.md); nothing here repeats them.

## What this is

A teacher writes course notes as Markdown in Obsidian. This project turns that
into a website per class section, using a patched [Quartz
v4.5.0](https://github.com/jackyzha0/quartz/tree/v4.5.0) inside a container the
teacher never sees. There are three surfaces over the same toolchain:

| Surface | Where | What it is |
|---|---|---|
| Launchers | `setup.sh` / `preview.sh` / `deploy.sh` (+ `.ps1`, `.bat`) | The command line. Everything else drives these. |
| macOS app | `mac-app/` — SwiftUI, product name **Plantoir** | The GUI most teachers use. Carries the toolchain inside its bundle. |
| Windows app | `windows-app/` — .NET 9 / WinUI 3 | The same product, built by somebody who cannot read the Swift. |

Shared logic lives in `scripts/*.py` and runs identically on both platforms.
Neither app contains toolchain logic of its own: they write the same
`course_config.json` and run the same scripts.

## Rules that override default behaviour

1. **The GUI never mentions the machinery.** No "toolchain", "script",
   "Docker" or "container" in user-facing text — plain words only ("Building
   your website builder…", "Getting this Mac ready…"). That includes the
   assistant's own plumbing: no model names, parameter counts, tokens, context
   windows or GPU talk. It says "the small assistant" and "the larger
   assistant", and a test enforces it.
2. **A new behaviour goes into the SHARED test suite, or its intent goes to
   the other side as an ISSUE. Never neither.** Every feature and every changed
   behaviour lands in one of two places, and which one is a judgement about
   portability, not about effort:
   - **It belongs in [`contracts/`](contracts/README.md)** if it is a sentence
     a teacher reads, a rule with inputs and expected outputs, or a sequence
     that must happen in order. Add the case, run it here, commit the diff —
     the other side then runs the identical case. Adding to `AssistWording` or
     to a contract's authored half is part of writing the feature, not a
     follow-up.
   - **It belongs in a [GitHub
     issue](https://github.com/russellgordon/plantoir/issues)** labelled for
     the OTHER platform — `windows` for work done on the mac, `mac` for work
     done on Windows — if it cannot be expressed as data: anything visual,
     anything with platform mechanics (WSL2, ConPTY, Colima, port leases),
     anything measured rather than asserted. Then write the INTENT and the
     desired behaviour, not just that it exists. `contracts/README.md`'s
     coverage table says what the contract deliberately cannot carry; if your
     change is on that list, an issue is where it goes.

     **An issue is an OBLIGATION**, so this fork is for things the other side
     must DO. Something they only need to KNOW — a shared decision, a frozen
     name, a trap — is not a third case slipping between the two: it goes in
     the `documentation/` page that owns its subject (rules 3 and 4), and an
     issue nobody can close is the thing that arrangement avoids.

   The failure this prevents is the quiet one: a behaviour that exists in one
   app, is described nowhere the other app's tests can reach, and is discovered
   months later as a difference nobody chose. **It binds both ways** — see
   rules 3 and 4 — and "the other side will notice" is not a plan: they will
   notice the sixth time a teacher reports it.
3. **Every macOS improvement is written up for Windows, as you go.** The
   Windows app is built from what this side learns, by somebody who cannot read
   the Swift or watch it being tested, so a change that exists only in Swift is
   one they will re-derive from scratch — usually after shipping the same bug
   once. A change is not finished until:
   - **the closing comment on the piece's OWN issue says what landed, what
     was measured, and which model did which review.** It is the record of
     the piece — so every NEW piece has an issue (open one if none exists,
     before the merge) and that issue carries the release milestone before
     it closes, or the piece drops out of the changelog below. Going forward
     only (Russell, 2026-10-08): nothing is opened for the 748 rows already
     logged. The `windows`
     issue two bullets down carries what Windows must do, and the
     `documentation/` section carries why. (Until 2026-10-08 this bullet
     asked for a `GUI-IMPROVEMENTS.md` row with a usable "Notes for Windows
     port" cell; the log is closed to new entries since then — #480 — because
     a row restated the closing comment and the section, and its numbering
     conflicted on every merge that landed two pieces.)
   - **anything architectural also has a section in the
     [`documentation/`](documentation/README.md) page that owns its subject** —
     the build pipeline in 05, publishing in 07, the assistant in 10, and so on.
     The closing comment records a decision; the deep dive explains it well
     enough to implement. Say what you measured and what you REJECTED: a
     behaviour can be read off the code, the reason for it cannot.
   - **a GitHub issue is opened, labelled `windows`, in the same session** —
     one short paragraph naming what the change is, what Windows inherits free,
     what they owe, and a pointer to the section that explains it. Give it a
     milestone if it is pinned to a release, and `decision` as well if it needs
     Russell to choose. Close it when it is done rather than editing the title;
     the issue keeps its own history that way.
   - **guidance the change made WRONG is corrected there too.** Stale advice is
     worse than none, because it gets followed.

   **The issue is not a duplicate of the section, and this is the part that
   gets skipped.** A Windows session is told to read the open `windows` issues
   first ([`WINDOWS-BOOTSTRAP.md`](WINDOWS-BOOTSTRAP.md)), so the issue is the
   INDEX — how they learn there is work at all — and the `documentation/` page
   it points at is the manual for doing it. Prose buried three hundred lines down that nothing
   points at is work they will not find, and a change written up beautifully
   and never opened as an issue is indistinguishable, from their side, from a
   change nobody wrote up. (This replaced a numbered list inside
   `WINDOWS-HANDOFF.md` on 2026-09-08; the list rotted because it mixed durable
   reasoning with perishable state, and every session had to re-read a thousand
   lines of struck-through items to find the five that were live.)

   Say what you measured, not just what you decided — numbers travel, taste does
   not. Write down the **reasoning**, not only the behaviour: a behaviour can be
   read off the code, the reason for it cannot, and a rule whose reason has been
   lost gets "simplified" back out by the next person who reads it. Record the
   options REJECTED and why, or they get proposed again and cost the same
   afternoon twice. This applies to decisions reached by discussion as much as by
   code, and it is not contingent on being asked.
4. **Every Windows improvement is written up for the mac, as you go — the
   same rule, pointing the other way.** This is not the smaller half. Windows
   has already been first on things the mac then copied: handing `deploy_section`
   back to the app's own button was their design, and the mac ran its own
   invisible script runner for weeks afterwards because nobody wrote it down
   here. A change made on Windows is not finished until:
   - **a GitHub issue is opened, labelled `mac`**, carrying: what was done,
     what it fixed, and — the part that travels — WHY, including what was
     rejected; numbers with the hardware they came from for anything measured;
     the file and test names to look at, which outlast commit hashes; and
     whether the mac must MATCH it or merely know. **A proposed contract case
     is an issue too**, so a red mac suite reads as a request rather than as
     damage; say in it which case was added and what the mac has to implement
     to make it pass.
   - **anything the MAC must merely KNOW, rather than do, goes in the
     `documentation/` page that owns its subject** — not an issue, because an
     issue nobody can close is one everybody learns to scroll past. Anything it
     must DO is an issue, opened in the same session. A change that creates an
     obligation for the other platform and opens no issue has, from their side,
     not been handed over at all.
   - **The record of what LANDED is the closing comment on the issue.** Said
     explicitly because the rule this replaced ended "entries are marked
     `✅ DONE` in place rather than deleted" in a ledger that no longer exists,
     and dropping that sentence without saying what took its place would leave
     nobody knowing where a finished piece gets written down.
   - **the piece's own issue — opened before the merge if none exists, as
     rule 3 says — carries the release milestone before it closes.** The
     closed issues, filtered by milestone, are the record of
     the product — of what a teacher can see on either platform in a release
     — and an issue closed without one is a change that release's record
     does not show. Before the cut, `RELEASING.md`'s "Landed since … ships
     in the next release" table says which platforms have each piece.
     (Until 2026-10-08 this bullet asked for a `GUI-IMPROVEMENTS.md` row for
     anything a teacher can see; the log is closed to new entries, #480.)
   - **anything measured is written with its NUMBERS and the hardware they
     came from.** The mac side cannot find out what a Windows teacher's
     machine does; "the Vulkan build was faster" is not usable, "43 tok/s
     against 11 on CPU, Intel Iris Xe" is.

   **The contract has a direction, and this is the one asymmetry to know.**
   `Plantoir --write-contracts` runs on the MAC, so Windows cannot regenerate
   the derived halves — but the AUTHORED halves (`scenarios`, `nearMisses`,
   `promptHistory`, and every case list in the other files) are preserved by
   the generator and can be proposed from either side. A case added on Windows
   will make the MAC suite fail until the mac implements it, and that is the
   feature working, not a break: open a `mac` issue saying so, so the failure
   is read as a request rather than as damage.
5. **A feature a teacher can see leaves a line on the trail — new or
   CHANGED.** Plantoir keeps a breadcrumb trail (`~/Library/Logs/Plantoir/
   activity.txt`; `%LOCALAPPDATA%\Plantoir\Logs` on Windows) so that a problem
   reported next week can be looked into without asking the teacher to
   reproduce it. Adding to it is part of writing the feature, not a follow-up:

   - **Name the event** in `ActivityTrail.Event` AND in
     [`contracts/shared-rules.json`](contracts/shared-rules.json) →
     `activityTrail.mustRecord`, with what it carries and WHY. A test pins the
     two lists against each other, so a missing event fails the suite on both
     platforms rather than being noticed months later.
   - **A changed behaviour changes its line too.** A line describing what the
     feature used to do is worse than no line, because it will be believed.
   - **Write the sentence a teacher would recognise**, not a function name:
     "started preview.sh COMP 1", never "runScript(preview.sh)".
   - **Never record what is written on a page**, and never a credential — see
     `LogRedactor`, whose rules are contract cases and which redacts on the way
     IN, so what is on disk is already safe to hand over.

   The failure this prevents has already happened here: a teacher built a
   preview, opened the assistant, asked for a report and was told there was
   nothing to report, because neither of the two things they had just done was
   among the things anybody had thought to record.

6. **Branch model: `main` + `dev` + issue branches.** Adopted 2026-08-19, the
   day v1.0.0 shipped, superseding the old "commit straight to `main`" rule —
   which said a later instruction to branch would supersede rather than
   contradict it, and this is that instruction. Before the first release,
   every commit was equally unshipped and a branch only added a merge; now
   `main` is what teachers have, and it needs protecting from work in flight.

   - **`main` is what shipped.** It stays releasable at all times: release
     tags point at `main`, and plantoir.app's download links resolve against
     its releases. Nothing lands there except a merge from `dev`, plus the
     release flow's own commits (the website version line). After anything
     lands on `main`, merge `main` back into `dev` in the same session, so
     the two never drift. (plantoir.app itself is NOT deployed by pushing —
     the Netlify site is not connected to GitHub. `python3 website/build.py
     --deploy` is the only way it updates, run from `main` so the live site
     matches what shipped.)
   - **`dev` is where work integrates — and NOTHING reaches it without
     Russell saying so.** Start sessions from `dev` and branch off it. The
     merge back is HIS call, every time: see "Autonomy moves with the
     model" below, which was narrowed on 2026-08-22 for exactly this.
     (One standing exception since 2026-11-10: a Fable director running
     release work does the merges itself. It is set out at the end of that
     same bullet.)
     A piece is ready to merge only with its tests green, its write-ups
     done (rules 2–5) and its documentation pass made (rule 11) — say it is
     ready and stop there.

     **The push rule now applies to the ISSUE BRANCH: work is not finished
     until `git push -u origin issue/<slug>` — push in the same session, as
     you go.** The reason is unchanged and was learned the hard way on
     2026-08-21, when a Windows session merged a hero-image fix into its
     local `dev`, reported it done, and a mac clone made from `origin/dev`
     minutes later had none of it, because the commits had never left the
     Windows machine. Work that stays on one machine is invisible to every
     other machine and every other session, and that is just as true of an
     unpushed issue branch as it was of an unpushed `dev`. If `git push` is
     rejected because the remote moved, `git fetch` and read what changed
     before merging or force-pushing anything — never push over work you
     have not looked at.
   - **One issue branch per coherent piece**, branched off `dev`: named
     `issue/<number>-<slug>` when a GitHub issue exists, `issue/<slug>` when
     not YET (rule 3: the piece gets its issue before the merge). "A coherent
     piece" keeps its old meaning — one thing a teacher
     could notice, with its tests and its write-up; not one file, and not a
     whole afternoon. When Russell approves the merge, merge with `--no-ff`
     so the piece stays one readable unit in history.
   - **Then DELETE the branch — local and remote — in the same session, as
     the last step of the merge.** Standing order from Russell, 2026-09-09,
     replacing the trailing clause "and delete the branch after it merges"
     that used to end the point above. Same instruction; it is its own step
     now because a clause at the end of a sentence about merge strategy was
     read as advice and skipped, and by the day this was written the remote
     carried **26 branches of which 25 were fully merged** — 0 commits
     ahead, nothing unique in any of them.

     ```bash
     git branch -d issue/<number>-<slug>                      # local
     git push origin --delete issue/<number>-<slug>           # remote
     ```

     Use `-d`, never `-D`: the lowercase form refuses a branch that is not
     fully merged, which is the check, not an inconvenience to work around.
     A branch it refuses is telling you something — go and look before you
     force it.

     **The cost is not tidiness.** A list where 25 of 26 entries are dead is
     a list nobody reads, so the one LIVE branch — somebody else's work in
     flight, on a repository where two agents and a session can be running
     at once — is invisible in it. That happened here the same day: this
     session read the eight most recently committed branches, called them
     live without checking, and warned Russell about a duplicate that did
     not exist. Every branch that survives its merge makes the next reader's
     answer worse.

     **Deleting the branch is not what finishes the WORK** — the issue's
     closing comment is (rules 3 and 4), and the branch goes after it, so a
     merged piece leaves exactly two traces: the `--no-ff` merge commit and
     the closed issue.
   - **Autonomy moves with the model, and it stops at the issue branch.**
     Committing as you go on the issue branch, and pushing that branch to
     `origin`, are the standing order — no per-session permission.
     **Merging into `dev` is NOT**, and asking is not a formality to be
     inferred past: wait for Russell to say so in this session, about this
     piece. Narrowed 2026-08-22, superseding the order that had merging and
     pushing `dev` in the standing set — which is why a session can find
     merge commits on `dev` dated before this rule and should not read them
     as precedent.

     The reason is what `dev` is FOR. It is the branch every other machine
     and every other session starts from, so a merge is not "saving work",
     it is handing work to everybody — including a Windows session that
     will build on it before anyone has looked at it. Work pushed to an
     issue branch is just as safe from being lost and costs nobody anything
     if it turns out to be wrong. So: finish the piece, push the branch,
     say it is ready and what it contains, and let him decide.

     Merging `dev` into `main` is PUBLISHING and was already his: do it
     during a requested release cut, or when he asks, never on your own
     initiative.

     **Widened 2026-11-10, for release work run by a Fable director (rule
     11).** Standing order from Russell: the director has authority to do
     all necessary Git operations. (On either platform since 2026-11-13,
     when he asked that the Windows session direct its release work the
     same way; the method is the `direct-release` skill.) That is committing, pushing, merging an
     issue branch into `dev` with `--no-ff`, merging `dev` into `main`
     during a cut, tagging, merging `main` back into `dev`, and deleting
     merged branches, without asking per piece. Three limits:

     - **The authority is the DIRECTOR's.** The Opus agents it spawns commit
       and push on their own issue branch and nothing else; they never
       merge, tag, or touch `dev` or `main`.
     - **It does not cover anything that discards work**: a force-push, a
       history rewrite, `git branch -D`. Those are still asked first.
     - **Working toward a release, and cutting one, still start with him
       asking.** The order removes the per-piece question, not the request.

     A piece still merges only with its tests green, its write-ups done and
     its documentation pass made; what changed is who performs the merge,
     not what a piece owes before it. A session that is not directing
     release work this way is bound by the paragraphs above, unchanged.

     The reason for the widening: under a director the pieces of a release
     are implemented and reviewed by agents in sequence, each building on
     the last, and a merge that waits for a person stops the whole run at
     every piece. The check the 2026-08-22 rule bought (somebody looks
     before `dev` hands work to everybody) is now the director's
     verification plus the Opus reviews plus the Fable sweep before the cut.

   End every commit message with the `Co-Authored-By` trailer naming the
   agent that did the work. Claude sessions use the trailer their harness
   supplies.

   **`.githooks/pre-commit` is committed rather than left in `.git/hooks`** so
   it reaches the Windows machine too — but hooks are not installed by
   cloning, so **each clone must opt in once**:

   ```bash
   git config core.hooksPath .githooks
   ```

   Do that on any machine that has not, and check `git config --get
   core.hooksPath` before assuming you are covered. The hook does two things,
   neither of which blocks: it says when a commit touches the publishing path,
   and — since 2026-09-08 — it says when a staged file carries carriage
   returns, this repository being LF. `.gitattributes` handles ordinary CRLF
   drift on its own; the hook exists for the shape it cannot, an editor
   writing CR CR LF, which git normalises only halfway and which once produced
   7,672 insertions for 264 lines of work.

   **A note on this repository's contributor list**, so nobody investigates it
   twice: seven commits from 2026-08-17 to 2026-08-19 carried the trailer
   `Co-Authored-By: Antigravity <antigravity@google.com>`, an address tied to
   an unrelated person's GitHub account, which credited them here. On
   2026-10-28 Russell had the history rewritten to change those trailers to
   `noreply@google.com`, which maps to no account. Every commit from
   2026-08-17 on has a new hash; hashes cited in files, commit messages and
   issues were updated to match, and the old-to-new list is
   `research/history-rewrite-2026-10-28/old-to-new-hashes.txt`. A clone made
   before that date must be re-cloned or hard-reset, never pulled: a pull
   merges the old history back in, and the next push brings the trailer back
   with it. The failure
   the commit-per-piece order prevents is unchanged: one session's worth of
   unrelated work in one working tree — forty files, a dozen decisions
   tangled together, no way to undo one piece without unpicking the rest —
   and (while the log was open) a `GUI-IMPROVEMENTS.md` row with no commit
   behind it.

7. **Colima is shared with other projects** on this machine (Supabase local dev,
   among others). Never `colima stop` unless `docker ps -q` comes back empty —
   **and the question has to have SUCCEEDED**, which is the half this rule used
   to leave out. `DOCKER_CONTEXT=default docker ps -q` exits 1 and prints
   nothing; so does a daemon that did not answer; and the old check read both
   as "the machine is empty". Ask the socket Colima owns
   (`DOCKER_HOST=unix://$HOME/.colima/default/docker.sock`), require exit 0 AND
   no output, and leave it alone otherwise.

   The launchers never stop it on purpose — with ONE exception worth knowing
   before you read a log and think the rule was broken: when the Docker daemon
   has already failed to answer, they force-cycle it (`colima stop --force`
   then `colima start`, in each launcher's `ensure_container_runtime` —
   `setup.sh:1421`, `preview.sh:1743`, `deploy.sh:2320` on 2026-09-30; grep the
   function name, since the line numbers drift),
   ungated, because at that point no Colima-based tool is working anyway.
   **The app's quit path is the other one, and as of
   2026-09-19 it does so for the first time** — it used to shell out to
   `docker` and `colima` without saying where they are, and on a teacher's Mac
   they are on no shell's PATH, so the whole path had never run (issue #220).
   It now also refuses while any launcher is running on the host, which is the
   window `docker ps` cannot see: building the image or starting the VM adds no
   container at all. What it frees, what it refuses to free and what was
   rejected is in `documentation/09-mac-app.md` → "Quitting: what it frees,
   what it refuses to free, and why". Keep it that way.

   The Colima VM only mounts `$HOME`, so a working folder outside the home
   directory cannot be handed to the container at all: since 2026-09-19 the
   launchers name their mounts in a form that REFUSES a source the VM cannot
   see (exit 125, `bind source path does not exist`), and the teacher is told
   to keep the folder inside their home folder — GitHub issue #221,
   `documentation/03-launcher-scripts.md`. Under the old `-v` form it mounted
   as an EMPTY folder at exit 0 and the build silently produced nothing, which
   is still what a container created the old way does until it is recreated.
   If you ever re-measure this, use a path the VM has never been given: `-v`
   CREATES its source inside the VM, so running it first makes the next
   `--mount` to the same path succeed, and that is how the first measurement
   of this came out backwards.
8. **Swift follows the project style rules; the C# deliberately does not.**
   The Swift in `mac-app/` avoids `map`/`filter`/`reduce`, uses `@Observable`
   (never `ObservableObject`) and `// MARK: -` sections, and prefers clarity
   over concision. Those rules live in Russell's MACHINE-WIDE instructions
   (`~/.claude/CLAUDE.md`), not in this repository, because they govern his
   Swift everywhere rather than this project in particular. There is ONE
   copy, and that is the point: the `~/.gemini/GEMINI.md` mirror this line
   used to name was removed on 2026-09-09 along with the agent that read it,
   and it had already drifted — 203 lines against 263, missing the rule
   against `DispatchQueue` entirely. A mirror nobody re-syncs is a second
   answer to the same question.

   **A Windows session is therefore not missing a rule set** — decided
   2026-08-17, when it turned out that machine has no global instructions
   configured and the agent there could see only a rule about a language it
   never touches. `windows-app/` is ordinary idiomatic C#, LINQ included
   (`Where`, `Select` and friends appear about 105 times in product code
   today), and that is the intended state, not drift to be tidied up. Do not
   "bring the C# into line" with the Swift rules, and do not propose it: the
   two apps are written by different hands in different languages, and one
   house style stretched across both would buy nothing a teacher can see.
9. **Driving the interface leaves the machine as you found it — and gives the
   terminal back.** Written for **macOS sessions**, where the setup is known:
   Russell works at this Mac with the session running in iTerm. (A Windows
   session owes the same courtesy to whatever terminal it was launched from,
   by whatever means that platform offers.)

   Verifying a change by driving the real app — activating it, sending
   keystrokes through System Events, taking screenshots — is encouraged: it
   has already caught bugs that every unit test passed. But when that stretch
   of work is done, not merely at the end of the whole task, **bring the
   terminal back to the front**:

   ```bash
   osascript -e 'tell application "iTerm" to activate'
   ```

   Russell watches progress at a glance from across the room, and an app left
   frontmost hides the transcript, so he has to walk over to find out what is
   happening. The same rule covers everything else a test borrowed: put the
   system appearance back if you toggled Dark Mode, restore another
   application's state if you changed it (Obsidian's vault registry, say —
   back it up first, and check afterwards that it matches), and leave no
   half-finished edit open in the app. Say what you touched and that you put
   it back.

10. **When you think the work is done, rebuild the app before you say so.**
    Not after every edit — at the point you believe the change addresses what
    was asked and you are about to report back. That is the moment Russell goes
    to test it, and his Dock icon points at the Debug build in DerivedData
    (`~/Library/Developer/Xcode/DerivedData/Plantoir-*/Build/Products/Debug/Plantoir.app`,
    the same bundle `xcodebuild` writes), so "rebuild it" and "make it ready to
    test" are the same act:

    ```bash
    cd mac-app
    xcodegen generate     # if files were added or removed, or project.yml changed
    xcodebuild -project Plantoir.xcodeproj -scheme Plantoir -configuration Debug build
    ```

    Then say plainly that it is ready. The cost of forgetting is not a wasted
    rebuild: he launches from the Dock, tests the OLD binary, and reports
    behaviour that was fixed an hour ago — which then gets investigated as a new
    fault. A report of "done" that leaves a stale binary behind is not done.

    Three things make this go wrong quietly, all of them met in practice:

    - **`xcodebuild test` is not a build you can leave behind.** It rebuilds the
      bundle as a TEST HOST, with XCTest frameworks inside it, and it TERMINATES
      any running copy — the test host is the app. So a plain `build` has to come
      *after* the last test run, not before it, and an app that was running when
      you started testing is not running when you finish.
    - **Do not verify the bundle with `strings` or `nm` on
      `Contents/MacOS/Plantoir`.** That file is a ~59 KB stub; the code is in
      `Plantoir.debug.dylib` beside it. Checking the stub reports zero matches
      for everything — including sentences that have shipped for weeks — which
      reads exactly like a build that did not take. Check the dylib, or check
      nothing.
    - **Rebuild, then LEAVE IT QUIT — do not relaunch it for him.** The reason
      is the same one behind rule 9: `open` ACTIVATES, so relaunching makes the
      app jump in front of whatever he is doing and steals focus from the window
      he was typing in. He opens it from the Dock when he is ready, and that
      launch is his. (This reverses an earlier standing authorisation to quit
      and relaunch every time; `MAC-BOOTSTRAP.md` step 5 and the `mac-app` skill
      have been corrected to match.) Quit any copy you were driving — but only
      after a build that SUCCEEDED and with the bundle confirmed present, since
      quitting his working copy to replace it with nothing is the one genuinely
      damaging move available here.

    The [`mac-app` skill](.claude/skills/mac-app/SKILL.md) carries the rest —
    when a plain rebuild is not enough, how to clean without leaving the Dock
    icon pointing at nothing, and what to tell him he must do to see the change.
    Invoke it rather than reconstructing its steps. Toolchain edits have a
    second, separate chain to travel besides ("Editing the toolchain: two traps
    that cost real time", below); rebuilding the app is the first link of it,
    not a substitute for it.

11. **How a piece of work is done here: implement, review each chunk, write up
    for Windows as you go, and finish with the documentation.** Standing order
    from Russell, 2026-09-05, after a session where every one of these paid for
    itself and the last one had to be asked for.

    - **Release work has a Fable director and Opus agents.** Standing order
      from Russell, 2026-11-10. The main session runs on Fable and DIRECTS:
      it plans, writes the briefs, verifies what agents report, decides, and
      does the Git operations (rule 6). It does not write the piece itself.
      **Implementation is done by Opus agents, and adversarial review by
      other Opus agents**, never the one that implemented. Spawn each with
      the model passed explicitly and never as a fork, which ignores the
      model override and would run on Fable. **There are two kinds of Fable sweep, and
      both are kept**: the per-piece sweep described below, on each piece
      before it merges, and one more of the whole release before the cut.
      The second does not replace the first (Russell, 2026-11-10): a cut
      can hold ten issues, and that is too much to sweep effectively all
      at once, so the release sweep looks for what only shows across
      pieces and relies on each piece having had its own. **The director is terse**: a line or two as
      each item completes, with the detail in the issue's closing comment,
      not the chat. The bullets below still say what each implementation
      and each review owes.
    - **Implement with the strongest model available.** In Claude Code that
      means Opus; on another harness, the most capable model you have. This is
      not a preference about style: the work in this repository is mostly
      judgement — which of three implementations is
      right, what a teacher would recognise, what a rule's REASON was — and
      that is exactly where a weaker model produces something that passes its
      tests and is wrong.
    - **Have each logical chunk checked by a genuinely independent reviewer
      before moving on. In Claude Code, use OPUS for those reviews** — a fresh
      context at the very least, because a reviewer that is the same mind
      with the same assumptions agrees with itself. **At least three reviews
      per coherent piece** (rule 6's sense of "piece"), and more if it has
      separable parts: the PLAN, then the implementation, then the fixes. A
      review of the finished thing arrives too late to change its shape, and
      the shape is usually what is wrong. Brief the reviewer adversarially —
      tell it to find where the work is wrong, incomplete, or has created a
      new problem, and tell it that "nothing to act on" is an acceptable
      answer, or it will invent findings to justify its existence.

      **Then ONE final sweep on FABLE, and only that one, right before "this
      is ready".** Standing order from Russell, 2026-09-10: **Opus for all
      subagent reviews; Fable only for the VERY FINAL pre-merge sweep.** The
      sweep is a fourth review, of the whole finished piece as it will be
      merged — after the fixes from the earlier reviews, after the
      documentation pass (below) and after the rebuild rule 10 asks for — so
      that the most capable model reads exactly what Russell will be asked to
      merge and nothing that will still change. It is a sweep, not a fourth
      round: brief it to look across the whole diff for what the chunk
      reviews could not see (a fix in one place that made a sentence
      elsewhere wrong, a contract case and a doc that disagree, a rule
      followed in three files and not the fourth). Findings it raises are
      fixed and re-run through the ordinary tests; they do not earn another
      Fable pass unless Russell asks for one.

      **Pass the model EXPLICITLY when spawning an agent** rather than relying
      on the default — the default subagent model is configured outside this
      repository, so a session that omits it cannot tell what it got. Say
      which model did which review in the closing comment on the issue
      (until 2026-10-08 in the log row, the way row 480 of
      `GUI-IMPROVEMENTS.md` does; the log is closed to new entries since
      then, #480).

      *(Superseded, kept because a session may meet its consequences. On
      2026-09-09 the order was FABLE for every subagent review, restoring the
      original "a DIFFERENT model where one is available" rule after a
      one-day order on 2026-09-08 to run subagent work on OPUS — that day a
      review agent had died mid-run with "You're out of usage credits … to
      keep using Fable 5.1", and the order said Fable would come back the
      moment it could run. It did, for a day: the piece for issue #100 on
      2026-09-10 ran all three of its reviews on Fable, and the rule above
      replaced that arrangement the same day. Reviews recorded as Fable
      before 2026-09-10 are not a breach of the rule above; they predate it.)*

      **Verify what a review claims rather than acting on it.** A reviewer is
      wrong often enough to matter, and a finding accepted without checking is
      just a second opinion with extra steps. Equally, when it is right about
      something you decided, say so plainly and change the decision — on the
      session this rule came from, a recorded decision about the activity
      trail was reversed on review and the reversal was correct.
    - **Write it up for the other platform AS YOU GO, not at the end.** This
      is rule 3 (and rule 4 pointing the other way); it is named here because
      it belongs to the rhythm of the work rather than to its ending. A
      write-up made at the end is made from memory, and the reasons — which is
      the part that travels — are what memory loses first.
    - **ALWAYS end with a documentation update, BEFORE asking to merge** —
      after the rebuild rule 10 asks for, since a documentation pass needs no
      further build. The last act before "this is ready" is to go looking for
      every place that describes what you changed, and fix the ones the change
      made wrong. Start with `documentation/`, which is the one most easily forgotten
      because nothing in the daily rhythm points at it: an issue and its
      closing comment get written because rules 3 to 5 demand them, and the
      deep dive gets written because somebody remembers. On the session
      this rule came from, four places in `documentation/` described the rule
      that had just been replaced, three of them wrongly, and one of them did
      not document a launcher flag the app has been calling for weeks.

      **Grep for the thing you changed rather than trusting your memory of
      where it is described.** A behaviour is usually written down in more
      places than the one you edited, and the copies that are now wrong are
      worse than no copy at all, because they will be believed. Two things
      are deliberately NOT updated: `GUI-IMPROVEMENTS.md` rows and completed
      `TODO.md` entries are append-only records of what was true on their
      day.

    Then say it is ready, say what it contains, and stop — rule 6 still
    decides what happens next, and the merge is his. (A Fable director on
    release work merges the piece itself and moves to the next one: rule
    6, "Widened 2026-11-10".)

## Setting up on a new machine

The command-line toolchain needs nothing built — the launchers download any
tools they are missing and build the Docker image locally on first run.

**macOS app.** The Xcode project file is generated, not committed, so a fresh
clone has no `.xcodeproj`: `mac-app/project.yml` is the committed source of
truth, and generated project files churn and merge badly.

```bash
brew install xcodegen
cd mac-app
./Vendor/fetch-llama.sh     # REQUIRED before generating — see below
./Vendor/fetch-sparkle.sh   # REQUIRED too, since #204 — see below
./Vendor/fetch-helpers.sh   # REQUIRED too, since #312 — ~470 MB, see below
./Vendor/fetch-obsidian-addons.sh   # REQUIRED too, since #495 — 12.9 MB, see below
xcodegen generate
open Plantoir.xcodeproj
```

Re-run `xcodegen generate` whenever `project.yml` changes, or when files are
added or removed (the file lists are directory-based).

`fetch-llama.sh` fetches the assistant's engine: 25 MB of llama.cpp build
output, macOS arm64, pinned to build `b10435`, deliberately not committed — this
repository ships recipes, not binaries. It is **not optional**: `project.yml`
declares `Vendor/llama` as a resource folder, so `xcodegen generate` fails with
"missing source directory" without it. Model weights are a separate matter
again; nothing in the repo or the bundle carries them, and the app downloads
them to `~/Library/Application Support/Plantoir/models` on a teacher's explicit
yes.

`fetch-sparkle.sh` fetches Sparkle 2.9.6, the framework a released Plantoir
finds and installs its own updates with (#204), pinned by version AND SHA-256
and refusing a mismatch. Also **not optional**: `project.yml` embeds
`Vendor/Sparkle/Sparkle.framework`, so generating without it fails. A Debug
build carries no update feed and never checks for anything —
`documentation/09-mac-app.md` → "Updating itself".

`fetch-helpers.sh` fetches the website builder's helper programs (Colima,
Lima, the Docker CLI, buildx) and the virtual machine's starting disk for
Apple silicon — **about 470 MB** — which the app carries so a teacher's first
run does not download them (#312). Also **not optional**: `project.yml` names
`Vendor/helpers` as a resource folder. It reads every version and checksum
from `setup.sh` and keeps its downloads in a cache OUTSIDE the repository
(`${PLANTOIR_HELPERS_CACHE:-~/Library/Caches/Plantoir-dev/helpers}`), so a
second clone or worktree costs a few seconds and no disk; the first costs the
download. Run `xcodegen generate` again after it replaces the folder (Trap 1).
`documentation/09-mac-app.md` → "What the app carries for the website builder".

`fetch-obsidian-addons.sh` fetches the two Obsidian add-ons the app offers to
add to a course with diagrams and graphs (TikZJax 0.5.2 and Functionplot
1.2.1, 12.9 MB with their licences, #495). Also **not optional**:
`project.yml` names `Vendor/obsidian-addons` as a resource folder. It reads
every version, size and SHA-256 from `contracts/shared-rules.json` →
`obsidianAddOnsForFigures.addOns` (a test fails if a hash is written into
the script), refuses a mismatch, and caches outside the repository
(`${PLANTOIR_ADDONS_CACHE:-~/Library/Caches/Plantoir-dev/obsidian-addons}`).
Run it once per clone or worktree, and `xcodegen generate` again after it
replaces the folder (Trap 1). `documentation/09-mac-app.md` → "Obsidian's
add-ons for diagrams and graphs (#495)".

`./browser-checks/fetch-browsers.sh` is **optional**, and only for
`verify.sh`: it installs Playwright's driver from
`browser-checks/package-lock.json` (playwright-core 1.63.0) and the WebKit
build that pin names (296 MB) into
`${PLANTOIR_BROWSERS_CACHE:-~/Library/Caches/Plantoir-dev/browsers}/playwright/`,
outside the repository, copying the engine from Playwright's own cache when it
is already there. It needs Node 22, npm and the network once. Without it the
rendered check in Safari's engine is a SKIP by name (#597), counted again in
`verify.sh`'s last lines; `documentation/06-quartz-customizations.md` → R.

`python3 browser-checks/lib/plant_phet.py fetch` is **optional** too, and also
only for `verify.sh`: it downloads the one PhET simulation the rendered check
and the page-authoring skill's example use (#674), refusing any file whose
SHA-256 is not the one `browser-checks/rendered_rows.json` pins, into
`${PLANTOIR_PHET_CACHE:-~/Library/Caches/Plantoir-dev/phet}`, outside the
repository (PhET's licence: the repository carries no PhET file). `verify.sh`
runs it itself when the copy is missing, so it needs the network once.
Without a copy, those rows are SKIPS by name; with `PLANTOIR_REQUIRE_ENGINES`
set, a missing copy is a FAILURE.

Debug builds are signed with a real "Apple Development" identity
(`DEVELOPMENT_TEAM` in `project.yml`) rather than ad-hoc — an ad-hoc signature
changes every rebuild, so macOS forgets permission grants (like Desktop access)
and re-asks every time. On a machine without that team's certificate, point
`DEVELOPMENT_TEAM` at your own or set `CODE_SIGN_IDENTITY: "-"` and live with
the prompts.

**Windows app.** Nothing is generated, the solution is committed, and the
prerequisites are the **.NET 9 SDK** and a Python: the fetched runtime's own
(`windows-app\Vendor\runtime`, or `PLANTOIR_RUNTIME`'s), which `dotnet test`
uses for the shared `scripts/test_*.py` files since #764, or a **`python` on
PATH** when no runtime is fetched; the suite FAILS rather than skips without an
interpreter, deliberately, because a suite that is green having run nothing is
the failure mode that change was made to close. Two more things a fresh
machine needs before its suite matches the development PC's (#964): the
**`python-frontmatter` package for PATH's `python`** (`CopyAPageFuzzTests`
asks the builder's own code on that Python, and fails naming the package
without it), and **Developer Mode** or another way to hold the symbolic-link
privilege (`scripts/test_site_files.py` fails with WinError 1314 without it);
`WINDOWS-BOOTSTRAP.md` §6. It targets `net9.0-windows10.0.19041.0` /
`win-x64` and ships self-contained, Windows App SDK included, so a teacher
installs no runtime.

```powershell
cd windows-app
.\Vendor\fetch-runtime.ps1            # once per clone (~600 MB, the website builder)
.\Vendor\fetch-obsidian-addons.ps1    # once per clone (12.9 MB) — the build REFUSES without it (#581)
dotnet build Plantoir/Plantoir.csproj -c Debug
dotnet test  Plantoir.Tests/Plantoir.Tests.csproj
```

The solution also holds `PtyDriver` (the ConPTY host the app shells launchers
through) and `Plantoir.Mcp`, a standalone MCP server; `publish.ps1` builds,
bundles and signs `plantoir-mcp.exe` beside the app. **Stop any running copy
before building** — a running app holds `Plantoir.Core.dll` open and the build
fails with `MSB3027 … file is locked by: "Plantoir"`, which reads like a corrupt
build rather than the app simply being open.

**An agent working on Windows may close a running Plantoir without asking, and
should.** Standing instruction from Russell, 2026-08-18: stopping to ask about
it every time has been a hassle, and the alternative — reporting a build failure
that is only an open window — is worse. It is his own development copy, it holds
no unsaved state of its own, and he relaunches it himself when he is ready.

```powershell
Get-Process -Name Plantoir -ErrorAction SilentlyContinue | Stop-Process -Force
```

Two conditions on it, and only two. **Say that you closed it**, in the same
message as the result, so he is not left wondering where his window went. And
**do not close it out from under work he can see happening** — a build, a
preview or a deploy running in the app's own console is work he is watching;
wait for it, or ask. Relaunching afterwards is HIS, the same way it is on the
mac (rule 10): a rebuild that reopens the app steals focus from whatever he has
moved on to.

**Standing order, added 2026-08-22: when a round of changes looks done, rebuild
for `x64` so his "PT - Dev" Desktop shortcut runs it.** The Windows mirror of
mac rule 10 below — "when you think the work is done, rebuild the app before
you say so." His shortcut points at
`Plantoir\bin\x64\Debug\net9.0-windows10.0.19041.0\win-x64\Plantoir.exe`,
which a plain `dotnet build` does not write to (see `WINDOWS-BOOTSTRAP.md` §6
for why and the exact command). Build with `-p:Platform=x64` before reporting
back, and say the build is ready at "PT - Dev" — still without launching it
yourself; that part stays his.

### Clean up after yourself, because a force-kill skips the app's own tidying

`Stop-Process` is not Quit. The app never runs its shutdown path, so anything
it would have released on the way out is still on disk — and the next agent, or
the next build, meets it as a fault with no obvious cause. Both of these have
already happened here, in one session:

- **Delete the lease files whose owner you killed.** Plantoir and
  `plantoir-mcp` announce what they are doing by writing
  `<COURSE>.<kind>.<pid>.lease` into
  `<working folder>/courses/.internal/activity/` — see `WorkLease`. A clean
  quit deletes them; a kill does not. They are *designed* to survive it (a
  lease whose process is gone is ignored, so nothing locks up), but a stale
  `preview` lease is still litter, and a recycled process id whose name happens
  to match is the one case the staleness check cannot see through. Remove the
  ones you orphaned:

  ```powershell
  Remove-Item "<working folder>\courses\.internal\activity\*.lease"
  ```

- **Leave no `plantoir-mcp` running.** Driving the server over stdio to check
  something — a genuinely good way to verify a tool's output without the GUI —
  leaves the process alive unless you close its stdin and wait for it to exit.
  A stray one holds `Plantoir.Core.dll` open, so the next build fails with the
  SAME `MSB3027 … file is locked by` error the running app produces. It reads
  as "the app is open" when the app is not open at all, and the fix is not the
  one the message suggests:

  ```powershell
  Get-Process -Name plantoir-mcp -ErrorAction SilentlyContinue | Stop-Process -Force
  ```

This is the Windows half of rule 9 — **driving the interface leaves the machine
as you found it**. Say what you cleaned up, the same way you say what you
closed.

## App name vs. module name

The user-facing name is **Plantoir** (bundle, binary, Dock, window title,
identifier `ca.russellgordon.Plantoir`). Internally the Swift module, source
folder and test imports are still **QuartzTeachers** — `PRODUCT_NAME: Plantoir`
plus `PRODUCT_MODULE_NAME: QuartzTeachers` in `project.yml`. Don't "fix" it:
renaming the module breaks every `@testable import QuartzTeachers` and buys
nothing a user can see. On first launch the app migrates preferences from the
old `ca.russellgordon.QuartzTeachers` domain.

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
  [`contracts/shared-rules.json`](contracts/shared-rules.json) →
  `buildOutputLocation`.

The image carries **wrangler**, Cloudflare's own deploy CLI, used by
`scripts/deploy.py` for the Cloudflare Pages destination (their upload protocol
— BLAKE3 hashing, short-lived JWT, batched uploads — is undocumented enough that
reimplementing it would break teachers' publishing whenever Cloudflare changed
it). It is pinned exactly, at 4.171.1 since #1066 (4.156.0 from #699, whose
miniflare pinned a ws with a high advisory), in a late layer of its own;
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

## The local assistant

Plantoir has an on-device assistant: the teacher types "publish tomorrow's
class" and the pages are published. It is on `main` in both apps and it has
SHIPPED: it is in v1.1.0 (2026-08-20), so a change to it is a change to
something teachers already use — not to a feature still waiting for its first
release. (This paragraph said "in no released version, because no release has
been tagged yet" until 2026-09-19, a month after that stopped being true.)

One sentence explains the architecture — **the model never does anything.** It
reads a sentence and answers with the name of a function and its arguments;
every rule, safety check and file written is ordinary code that would behave
identically if the model were replaced by a dropdown menu. The deep dive is
[`documentation/10-local-ai-assistant.md`](documentation/10-local-ai-assistant.md).
Code: `mac-app/QuartzTeachers/Models/Assist/` (with `Views/Assist/`), and
`windows-app/Plantoir.Core/Assist/` (with `windows-app/Plantoir/Views/AssistWindow.xaml.cs`).

**Both macOS and Windows run the model natively on the host.** Colima on macOS
and WSL2 on Windows are Linux VMs with no access to host GPU acceleration, where
a 3,411-token prompt took **~175 seconds in a container vs a few seconds natively**.
The mac spawns the bundled `llama-server` from `Resources/llama/` with Metal.
Windows spawns the bundled `llama-server.exe` from `llama\` with Vulkan GPU
offload (`--n-gpu-layers 999`), falling back to multi-threaded CPU. Neither
runs the model in a container. Do not put the local model back in Colima or WSL2.

Four things that cost a day each if you do not know them:

- **Thinking must be off, and that takes two flags.** `--reasoning-budget 0`
  alone does NOT stop a Qwen3 chat template opening a `<think>` block; it only
  caps how long the thinking runs once opened. Same prompt, same server: budget
  alone 16.08 s and 512 completion tokens, `--reasoning off` 8.35 s and 44.
  Across the 29-probe suite the identical weights score **97% with thinking off
  and 39% with it on**. `AssistServerHost.serverArguments` passes both flags and
  `AssistModelTierTests.testThinkingIsTurnedOff` asserts both. This shipped wrong
  for days because llama.cpp parses the thinking OUT of `message.content`: the
  answer looks clean and is merely slow, so the honest check is the
  completion-token count and the clock, never the text.
- **The tier ladder was measured, and two candidates were vetoed.** There is no
  3B rung. Qwen2.5-3B inverted polarity on 9 of 10 trials of one hide request;
  Llama-3.2-3B on 10 of 10 — two unrelated families, the same sentence, both
  publishing a page the teacher asked to hide. Zero inversions is a veto rather
  than a tiebreaker, because an inversion is the one failure that reports
  success. Changing a model, quant or context size means re-running the suite.
- **Steer the model with code, not with tool descriptions.** Adding one
  clarifying sentence to `publish_pages`' description, to fix a single typo
  probe, took the promise-card score from 110/110 to 90/110 and broke three
  probes that had been perfect. A small model reads a sentence naming another
  tool as a recommendation, not a boundary. The rule went into Swift instead.
- **Adding a tool is a routing change.** On the mac the local model is shown
  13 of the 23 tools that exist (`AssistToolRunner.localTools`; #610's
  `open_in_obsidian` is hidden from it because the routing measurement
  regressed, and the window reaches it through fixed phrasings instead); an MCP client
  is shown 38 (`.mcpTools`, the 23 plus fifteen: six that ask for judgement
  about meaning — the three curriculum tools and #209's three for the How I
  Teach page — #96's start-of-year pair, and seven more: `list_courses`, `explain_publishing`, `back_up_course` and the
  `add_classes` and `make_room_for_classes` pairs). The local 13's full digest is pinned
  (`scripts/test_tool_surface_digest.py`, made by `research/ai-assist/toolhash.py`). More choices is the classic way a router degrades, and
  that is true of the MCP list as well as the local one. **Windows'
  `plantoir-mcp.exe` serves 43: the mac's 38 plus five of its own** (42 until
  #690 served `open_in_obsidian` there, refusing it as the mac's server does) — so the two MCP surfaces are still not the same
  product, five tools wider on the Windows side; which five, and why, is in
  `documentation/10-local-ai-assistant.md` → "The two MCP surfaces are not the
  same product" (issue #66, now closed, is where the count was first measured).

On the mac the MCP server IS the app: `Plantoir --mcp-stdio <working-folder>`
serves the same tools to Claude Code, so there is no second binary to sign or
forget. Windows ships `plantoir-mcp.exe` instead.

## Example content and skeletons

`support/example_content/<CODE>/` holds ready-made course content, one folder
per Ontario course code (ADA1O is the template to copy; **39 codes** have
payloads today — count the folders rather than trusting a number). Each payload
is `manifest.json` plus `shared/` and `per_section/` trees, and the manifest is
the course's ENTIRE structure when a teacher pre-populates: the wizard asks no
structure questions, so a payload must be complete. Conventions the installer
relies on are in
[`.claude/skills/example-content/SKILL.md`](.claude/skills/example-content/SKILL.md)
— use that skill for any payload work rather than reasoning from scratch.

Adding a course code is pure content: drop in a payload, no code changes. The
wizard discovers it by the manifest's existence, and the payload retires that
code's skeleton only for a teacher who TAKES it — decline it and the course
starts from the subject's skeleton (#248), with the payload's curriculum
expectations installed into it so the coverage map still works (#251).

Every other Ontario code (~1,900 of them) gets a **skeleton** from
`support/skeletons/<family>/`: `families.json` maps 499 three-letter prefixes to
50 families, with a generic fallback. The skeletons are **generated, never
hand-edited** — `.claude/skills/example-content/generate_skeletons.py` holds
eleven shapes and writes ~1,950 pages; `lint_skeletons.py` is the gate. A
mistake there is a mistake in nineteen hundred courses.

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
results in [`research/ai-assist/`](research/README.md).

**Launchers are snapshots.** Working folders copy them at setup; the app
refreshes any that differ from its bundled copies. A launcher fix reaches folders
through the app bundle — rebuild the app to test it end to end.

## Where the truth lives, per kind of truth

The same rule used to be written in four places at once, and three of them
would drift — a sentence in the Swift that says it, in the test that pins it,
in the log row that specified it (while `GUI-IMPROVEMENTS.md` was open), and
in the issue telling Windows to copy it. So each kind of truth now has **one**
home, and everywhere else points at it rather than restating it:

| The question | The one place that answers it |
|---|---|
| What does the assistant SAY to a teacher? | `AssistWording` in the mac app → generated into [`contracts/assist-wording.json`](contracts/assist-wording.json). |
| What must HAPPEN, and in what order? | [`contracts/assist-cases.json`](contracts/assist-cases.json) — run by both test suites. |
| What is the launcher asked to do, what is a teacher told about what they typed, which progress markers are shared? | [`contracts/app-rules.json`](contracts/app-rules.json). |
| How is a teacher's list of class dates read? | [`contracts/schedule-rules.json`](contracts/schedule-rules.json). |
| Which page titles carry numbers, what is the next class called, what happens when room is made for one, does Preview offer today's class for the front page (#397), and which published classes are dated too far ahead to deploy unasked (#475)? | [`contracts/class-planning.json`](contracts/class-planning.json). |
| What are the backup and archive files called, what section number is offered next, and what may a course code be, at the app and at the command line (#402)? | [`contracts/course-management.json`](contracts/course-management.json). |
| What does a scheduled deploy refuse, what does the sidebar filter show, what is stripped from console output, what counts as a curriculum expectation, what is taken out of (and kept in) a problem report, **which events every feature must record on the trail**, when the report asks about the local AI assistant, **which local assistant a teacher may choose (and when one may be removed)**, **where a section's built website is kept — and what happens to a folder that already has one in the old place**, **when quitting asks the teacher first (and when it must never ask)**, **when the app may install a new version of itself, and what a quit does to one that is ready (#204)**, and **when the links checklist is offered, what it says, and what Publish writes from it (#379)**, and **where a teacher is asked about classes dated after the next class, in what order, and where nobody is (#475)**? | [`contracts/shared-rules.json`](contracts/shared-rules.json). |
| What keys does `course_config.json` carry, and what decides whether students see a page? | [`contracts/file-formats.json`](contracts/file-formats.json) — a FORMAT rather than a behaviour, and the one both apps write and the Python reads. |
| WHY is it that way, and what was rejected? | The [`documentation/`](documentation/README.md) page that owns the subject, for anything an implementer needs; a code comment for anything a reader of the code needs. |
| WHAT changed, WHEN, and what it cost | The closed [GitHub issues](https://github.com/russellgordon/plantoir/issues?q=is%3Aissue+is%3Aclosed), filtered by milestone — the milestone is the release, and the closing comment says what landed, what was measured and which model did which review. Before 2026-10-08, [`GUI-IMPROVEMENTS.md`](GUI-IMPROVEMENTS.md), a dated log now **closed to new entries** (#480) and kept as append-only history: a row records what was true that day, is not edited when the behaviour changes again, and is never quoted as the current wording. |
| How does the whole feature work? | [`documentation/10-local-ai-assistant.md`](documentation/10-local-ai-assistant.md). |
| What did we MEASURE? | [`research/`](research/README.md) — routing accuracy, model tiers, preview staleness. Never asserted in a test; each file states its own conditions. |
| Which rules override default behaviour? | This file. |

The practical rule that falls out of it: **if you are about to type one of the
assistant's sentences into a document or a test, don't — name it instead.**
`AssistWording.deployWasCancelled`, or `wording.deployWasCancelled` in the
contract. A quoted copy is the one that keeps passing after the product's
words change.

## Where the work is tracked, and where a session begins

**Work still to do is in [GitHub
issues](https://github.com/russellgordon/plantoir/issues), and nowhere else.**
Since 2026-09-08: a `mac` / `windows` / `toolchain` / `assistant` label says
which side it lands on, `decision` says it needs Russell to choose, and a
milestone pins it to a release. Start a session by reading the open issues for
your platform. Nothing is tracked in a Markdown list any more, and adding one
back is the thing this replaced.

**The two handoff documents are gone**, and this is deliberate rather than
lost. `WINDOWS-HANDOFF.md` and `MAC-HANDOFF.md` were deleted on 2026-09-08 and
their reference material moved into
[`documentation/`](documentation/README.md), each section landing in the page
that owns its subject: the assistant's design in 10, folder problems and the
build in 05, publishing races in 07, stopping a preview in 03, the config
writers in 08, the WinUI and ConPTY mechanics in 12, and so on. Write-ups for
work already shipped on the Windows port are archived in
[`13-windows-port-archive.md`](documentation/13-windows-port-archive.md).

The reason they went: each had become three things at once — a to-do list, a
changelog, and a manual — and only the third was worth keeping. The to-do list
is now GitHub issues, the changelog is the closed issues by milestone (it was
`GUI-IMPROVEMENTS.md` until that log closed on 2026-10-08, #480), and the
manual is `documentation/`, where somebody looking up how a thing works will
actually find it. **Do not recreate them.** A change written for the other
platform goes in the documentation page that owns its subject, and the issue
points at it.

(The old `AI-ASSIST-HANDOFF.md` went the same way earlier: it was a record of
how the assistant was built, and it now lives in
[`research/ai-assist/HISTORY.md`](research/ai-assist/HISTORY.md).)

**Starting work on the macOS app? Open
[`MAC-BOOTSTRAP.md`](MAC-BOOTSTRAP.md)** — how to add a feature here so it
reaches Windows as data rather than as a surprise, and how to take work that
came from Windows.

**Starting work on the Windows app? Open
[`WINDOWS-BOOTSTRAP.md`](WINDOWS-BOOTSTRAP.md) first** — it is the brief for
that session: what to read, what to do in what order, and the obligations back
to this side. It also carries the one rule that is not optional there: **outline
the plan before implementing anything**, then work autonomously once it is
agreed. What follows is the same reading order, in short:

1. **This file**, for the rules that override default behaviour.
2. **The open `windows` issues** — everything outstanding on that side.
3. **[`documentation/`](documentation/README.md)** — architecture, the config
   contract, and the reasoning behind the decisions, numbered 01–13. Read the
   page an issue points at rather than all of them.
4. **[`contracts/README.md`](contracts/README.md)**, then the JSON files — its coverage table says what is shared and what deliberately is not.
   These are the acceptance list: wire them into `Plantoir.Tests` and the
   assistant's behaviour is tested rather than eyeballed. **Do not retype the
   sentences or the scenarios into your test files** — deserialise them.
5. **[`GUI-IMPROVEMENTS.md`](GUI-IMPROVEMENTS.md)**, newest rows first, for
   what changed up to 2026-10-08 and why; it is closed to new entries since
   then (#480), and the closed issues by milestone carry what changed after.
   Read it as history; where a row and the contract disagree, the contract is
   what is true now.
6. **[`windows-app/PROGRESS.md`](windows-app/PROGRESS.md)** for where that app
   actually stands.

(The two contract cases once flagged here as known-failing — "deploy with a
preview running" and "deploy while that section is already busy" — are now
implemented and passing on both platforms; see `GUI-IMPROVEMENTS.md` rows
263, 282, 283, 317 and 318. Confirmed by adversarial review 2026-08-24.)

## Where everything else lives

| Read this | When |
|---|---|
| [`documentation/`](documentation/README.md) | How the toolchain works AND why, numbered 01–13: overview, image, launchers, course setup, build pipeline, Quartz customizations, deployment, config reference, mac app, local AI assistant, release strategy, Windows app, and the Windows-port archive. Since 2026-09-08 this is also where the reasoning behind a decision lives — what was chosen, what was rejected, what was measured. |
| [`GUI-IMPROVEMENTS.md`](GUI-IMPROVEMENTS.md) | The dated log of every GUI change up to 2026-10-08, rows 1 to 748 — **closed to new entries** since then (#480; the closing comment on the issue and the `documentation/` section carry what a row did). Read it as HISTORY: it used to be described as "the spec", and `contracts/` is what a test should be written against now. |
| [`MAC-BOOTSTRAP.md`](MAC-BOOTSTRAP.md) | **The brief for a macOS session**: adding a feature responsibly here, and taking work that arrived from Windows. |
| [`WINDOWS-BOOTSTRAP.md`](WINDOWS-BOOTSTRAP.md) | **The brief for a Windows session**: what to read, the order of work, the rules while working, and the plan-first rule. Point a Windows agent at this file. |
| [GitHub issues](https://github.com/russellgordon/plantoir/issues) | **Everything still to do**, on either platform. Labelled `mac`, `windows`, `toolchain`, `assistant`, `decision`; milestones pin an issue to a release. |
| [`documentation/13-windows-port-archive.md`](documentation/13-windows-port-archive.md) | Write-ups for Windows-port work verified shipped as of 2026-08-22, kept for the reasoning. **History, not a specification** — where it and a contract disagree, the contract is true. Closed to new entries. |
| [`contracts/`](contracts/README.md) | **The Plantoir contract**: what the two apps must agree on, as data both test suites run — the assistant's sentences and behaviour, launcher arguments, validation wording, failure explanations, date reading, class naming, file names, progress markers, preview ports. Three of the thirteen files are generated from the macOS app by `Plantoir --write-contracts` and must never be hand-edited, one more, `undo-traces.json`, is generated by `scripts/make_undo_traces.py` and is changed only by changing that script, and one, `undo-action-steps.json`, is written by the mac's `UndoActionStepsTests` from the real action code (#899, U3); the other eight — `shared-rules.json` and `undo-json-cases.json` among them — are AUTHORED, and can be proposed or corrected from either platform. `contracts/README.md` says which is which, and this line used to say "never hand-edited" of all ten, which sent a Windows session on 2026-09-08 to ask the mac for an edit it could make itself. Its coverage table says what is deliberately NOT shared, and why. |
| [`ROADMAP.md`](ROADMAP.md) | **What is planned, for teachers**, release by release in plain words — a view of the open issues' milestones, not a second tracker. Trimmed, never appended to: a released version's section is deleted at the cut (`RELEASING.md` → "Trim the roadmap"), and the issues stay the source of truth. |
| [`RELEASING.md`](RELEASING.md) | Cutting a release: signing, bundling, the frozen asset names both platforms depend on, and — since #204 — the mac's update feed, built and signed at the cut, the one-time dress rehearsal of the updater, and — since Windows 1.4.2 — the Windows update feed. |
| [`website/`](website/README.md) | **plantoir.app.** The marketing site's SOURCES — a layout, a stylesheet, one file per page, and the screenshot harness. `python3 website/build.py` writes `site/`, and `--deploy` deploys it to Netlify — the site is not Git-connected, so nothing deploys on push. `site/` is a build output and hand-edits to it are overwritten. The release version line lives in `website/site.json`. Screenshots are captured from the real app and the real class sites by `website/shots/capture.py`, in both colour schemes. |
| [`TODO.md`](TODO.md) | **Closed to new entries** since 2026-09-08 — deferred work is a GitHub issue now. What is left is append-only history like a `GUI-IMPROVEMENTS.md` row: an entry records what was true on its day and what the entry itself got wrong, and is not rewritten when the behaviour changes again. |
| [`AGENTS.md`](AGENTS.md) | How this file reaches an agent that looks for `AGENTS.md` rather than `CLAUDE.md`. It is a POINTER, four sentences long, and deliberately carries no rules of its own — a second copy of the rules is a second copy to keep in step, and the one that used to live beside it went stale exactly that way. |
| [`research/`](research/README.md) | Measurement records the code cites as evidence — the assistant's model choices, the preview-staleness findings. Not an automated gate; each file states its own conditions. |
| [`mac-app/README.md`](mac-app/README.md) · [`windows-app/PROGRESS.md`](windows-app/PROGRESS.md) | Per-app build, test and layout notes. |
| [`README.md`](README.md) | The repository's front page: sends teachers to plantoir.app and orients developers who want to fork. [`PRESENTATION.md`](PRESENTATION.md) is the 2025 workshop document it replaced, preserved as a historical artifact — leave it as it stands. |
| `.claude/skills/` | Task-specific procedures: `example-content` and `bc-example-content` (payloads and skeletons), `marketing-screenshots` (re-shooting plantoir.app's pictures), `mac-app` (building so it can actually be run), `cut-release`, `ui-review` (the review page before a cut that changes the interface), `direct-release` (how a release run is directed, on either platform). Invoke the skill rather than reconstructing its steps. |

# The rules in full

Every numbered rule of [`CLAUDE.md`](../../CLAUDE.md), word for word, with its reasons and history. The core file states each in a sentence or two; this page is the rest.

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
   - **It belongs in [`contracts/`](../../contracts/README.md)** if it is a sentence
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
     [`documentation/`](../README.md) page that owns its subject** —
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
   first ([`WINDOWS-BOOTSTRAP.md`](../../WINDOWS-BOOTSTRAP.md)), so the issue is the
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
     [`contracts/shared-rules.json`](../../contracts/shared-rules.json) →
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

    The [`mac-app` skill](../../.claude/skills/mac-app/SKILL.md) carries the rest —
    when a plain rebuild is not enough, how to clean without leaving the Dock
    icon pointing at nothing, and what to tell him he must do to see the change.
    Invoke it rather than reconstructing its steps. Toolchain edits have a
    second, separate chain to travel besides ("Editing the toolchain: two traps
    that cost real time", in [the toolchain page](03-toolchain-and-its-traps.md)); rebuilding the app is the first link of it,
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

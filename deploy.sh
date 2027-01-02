#!/usr/bin/env bash
set -euo pipefail

# Ensure we're in the same directory as this script
cd "$(dirname "$0")"

# ---- One spelling of this folder (GitHub #189) ------------------------
# Identical in setup.sh, preview.sh and deploy.sh, straight after the line
# above, and checked there by scripts/test_folder_spelling.py.
#
# The same folder can arrive here spelled several ways: through a link, as
# /tmp for /private/tmp, as /System/Volumes/Data/…, in the wrong case, or
# with an accented letter in the other Unicode form (the app hands a
# launcher é as e + accent whatever the disk stores). bash's own `pwd -P`
# keeps the case and the form it was HANDED; /bin/pwd asks the disk, and
# answers with the folder's own name — the same answer the app gets
# (FolderIdentity.canonicalPath). Moving into that spelling here means the
# folder's id, its workspace's name, the builds folder and the courses
# folder the workspace mounts all come from ONE spelling, whoever ran this
# and however they typed it. Without it, two spellings of one folder had
# two workspaces and two builds folders, and each cleared the other's.
#
# The id the spelling we were handed WOULD have had is kept, so the
# leftovers of that second copy can be cleared away (see
# clear_away_this_folders_other_spelling).
FOLDER_ID_AS_HANDED="$(pwd -P | shasum -a 256 | cut -c1-8)"
cd "$(/bin/pwd -P)"

# ---- One container per working folder --------------------------------
# The container's name is derived from THIS folder, so two working folders
# (this year's courses and last year's, say) each get their own container
# and never repoint each other's mounts. The same derivation is used by
# the macOS app; the trailing newline from pwd is part of the hashed
# input, so keep `/bin/pwd -P | shasum` exactly as written — /bin/pwd, not
# bash's own `pwd -P`, for the reason given at the top of this file.
WORKDIR_ID="$(/bin/pwd -P | shasum -a 256 | cut -c1-8)"
CONTAINER_NAME="teaching-quartz-${WORKDIR_ID}"

# >>> BUILD OUTPUT BLOCK >>> — identical in setup.sh, preview.sh and
# deploy.sh, and extracted between these two markers by
# scripts/test_build_output_link.sh, which runs the real thing against the
# states an existing teacher's folder can be in. Keep the markers, and keep
# the three copies the same.
# ---- Built websites live OUTSIDE this folder -------------------------
# A built site is DERIVED: every file in it comes from the teacher's notes
# and can be made again. It used to be written to
# courses/<CODE>/.merged_output, INSIDE the working folder — where a cloud
# service uploads every build and charges it to the teacher's quota, Time
# Machine backs it up, a zip or a Finder copy carries it, and Get Info
# counts it. It lives here instead, for EVERY working folder rather than
# only the synced ones: the benefit is not confined to syncing, and one
# code path is one code path.
#
# courses/<CODE>/.merged_output becomes a SYMLINK to this folder, so every
# script, every scheduled publish and every teacher at the command line
# still names the same path and still finds the site. Under $HOME on
# purpose: the container VM mounts only the home folder, so a builds
# folder anywhere else would appear EMPTY inside the container and every
# build would seem to vanish. It is bind-mounted into the container at the
# SAME absolute path, so the link resolves to the same place on both sides.
#
# The identical rule is in the app (BuildOutputLocation.swift) and written
# down in contracts/shared-rules.json -> buildOutputLocation. It is here as
# well because a teacher at the command line, and a publish scheduled with
# launchd, have no app to do it for them.
# ${HOME%/} rather than $HOME: a trailing slash would make this path differ
# from the one Docker stores (it cleans a mount destination), and the "does
# this container have the builds mount" check below would then be false on
# every run and recreate the container every time.
BUILD_ROOT="${HOME%/}/Library/Application Support/Plantoir/builds/${WORKDIR_ID}"

# Makes the folder the container mounts, and writes down which working
# folder it belongs to — the id is a hash and cannot be read backwards, so
# without this a builds folder left behind by a deleted working folder
# could never be recognised as abandoned.
ensure_build_root() {
  mkdir -p "$BUILD_ROOT" 2>/dev/null || true
  printf '%s\n' "$(/bin/pwd -P)" > "$BUILD_ROOT/working-folder.txt" 2>/dev/null || true
}

# Adds one line to the breadcrumb trail the app keeps, so that a move done by
# the command line — or by a publish launchd ran at six in the morning, weeks
# before the app is next opened — leaves the same line the app would have
# left. Without this the trail would record only the moves the GUI happened to
# make, which is the half a teacher never asks about.
#
# Same file, same shape as ActivityTrail: "YYYY-MM-DD HH:MM:SS · sentence".
# The app trims the file when it grows; nothing here needs to. Carries a
# course code and nothing else — never a path, never a credential.
#
# The append waits for the lock the app holds on the Logs FOLDER while it
# trims the file (GitHub #238), so a line added here can never land in the
# instant the app replaces the file with a shorter copy and vanish with the old
# one. `lockf -k` on the folder takes the same lock the app's `flock` does and
# creates no file. Where there is no lockf, or the volume refuses locks, the
# line is appended unlocked rather than dropped.
#
# The folder is the app's trail folder, which the app hands over in
# PLANTOIR_TRAIL_DIR (GitHub #664): an app started with --state-dir keeps its
# trail in that state folder while every launcher it starts still has the real
# HOME, so a line computed from HOME landed in the real trail. Only an ABSOLUTE
# path is taken; an empty or relative value falls back to the folder under
# HOME, so a stray value never writes a trail into the working folder. It moves
# the trail and nothing else: the builds root and the tools still follow HOME.
# contracts/app-rules.json -> launcherTrailFolder.
note_on_the_trail() {
  local trail="${HOME%/}/Library/Logs/Plantoir"
  case "${PLANTOIR_TRAIL_DIR:-}" in
    /*) trail="${PLANTOIR_TRAIL_DIR%/}" ;;
  esac
  mkdir -p "$trail" 2>/dev/null || return 0
  local trail_line
  trail_line="$(date '+%Y-%m-%d %H:%M:%S') · $1"
  if [ -x /usr/bin/lockf ] && /usr/bin/lockf -k "$trail" /bin/sh -c 'printf "%s\n" "$1" >> "$2/activity.txt"' note "$trail_line" "$trail" 2>/dev/null; then
    return 0
  fi
  printf '%s\n' "$trail_line" >> "$trail/activity.txt" 2>/dev/null || true
}

# The folder, beside a course's built sites, that holds the copies of
# geogebra.org sketches its pages name (scripts/geogebra.py CACHE_FOLDER).
# Unlike everything else under BUILD_ROOT it is NOT derived from the
# teacher's notes: each copy was fetched from geogebra.org, so a cleared copy
# can only come back while this Mac is online, and a sketch with no copy
# and no connection becomes a folder problem. Every copy is named by the
# key of the fence that asked for it, so a copy is right for any course
# whose page still carries that fence, however the course folder came to
# be here; that is why the copies survive every clear below while the
# built sites do not (GitHub #789; contracts/shared-rules.json ->
# buildOutputLocation.keptCopiesSurviveTheClear).
KEPT_COPIES_FOLDER=".geogebra-cache"

# Clears one course's builds folder, keeping its kept copies. The copies
# stay where they are, rather than being set aside somewhere and put back,
# so no step can leave them anywhere but their own place: a run stopped
# halfway leaves fewer built files, never fewer copies. A link or a file
# standing where the folder belongs is not a folder of copies and goes, and
# so does a KEPT_COPIES_FOLDER that is not a real folder (a file, a link,
# a link to itself): left standing, no build could keep a copy in it again,
# and a link would send the copies out of the builds folder. Only the link
# or the file itself is removed, never what a link points at.
clear_built_sites_keeping_copies() {
  local target="$1"
  [ -n "$target" ] || return 0
  if [ -d "$target" ] && [ ! -L "$target" ]; then
    if [ -L "$target/$KEPT_COPIES_FOLDER" ] || { [ -e "$target/$KEPT_COPIES_FOLDER" ] && [ ! -d "$target/$KEPT_COPIES_FOLDER" ]; }; then
      rm -f "$target/$KEPT_COPIES_FOLDER" 2>/dev/null || true
    fi
    find "$target" -mindepth 1 -maxdepth 1 ! -name "$KEPT_COPIES_FOLDER" -exec rm -rf {} + 2>/dev/null || true
  else
    rm -rf "$target" 2>/dev/null || true
  fi
}

# Moves the kept copies in folder $1 into folder $2, keeping $2's copy of
# any key both hold, then removes $1. Every entry moves, a name starting
# with a dot included, as the app's copy of this rule moves them. Answers 1,
# having removed nothing, when a copy could not be moved: every copy is
# then still in one of the two folders.
carry_kept_copies() {
  local from="$1" into="$2" entry
  [ -d "$from" ] && [ ! -L "$from" ] || return 0
  if [ ! -e "$into" ] && [ ! -L "$into" ]; then
    mv "$from" "$into" 2>/dev/null || return 1
    return 0
  fi
  [ -d "$into" ] && [ ! -L "$into" ] || return 1
  for entry in "$from"/* "$from"/.[!.]* "$from"/..?*; do
    [ -e "$entry" ] || continue
    [ -e "$into/${entry##*/}" ] && continue
    mv "$entry" "$into/" 2>/dev/null || return 1
  done
  rm -rf "$from" 2>/dev/null || true
  return 0
}

# Points courses/<CODE>/.merged_output at this course's folder under
# BUILD_ROOT, moving an existing built site out of the working folder on
# the way. Safe to run every time: when the link is already right this
# touches nothing.
#
# A course with NO link is a course whose build cannot be trusted.
# Archiving a course, restoring one from a backup, and replacing a course's
# contents all remove the link along with everything else in the folder —
# and each of them leaves content whose timestamps may be OLDER than the
# site standing outside. Reusing that build would let a restored course
# publish last month's pages while every check said it was up to date. So a
# build folder with no link pointing at it is CLEARED, never adopted. Its
# kept copies of geogebra.org sketches are the one thing the clear leaves.
link_course_build_output() {
  local course="$1"
  local course_dir link target current
  # A course code, not a path. Checked here rather than trusted, because
  # this runs before deploy.sh has validated its argument and `..` would
  # otherwise put a link at the top of the working folder and aim a
  # deletion at the builds root's own parent.
  case "$course" in
    ""|*/*|.|..) return 0 ;;
  esac
  course_dir="$(pwd)/courses/$course"
  [ -d "$course_dir" ] || return 0
  # A COURSE, not just any folder in courses/. `_backups` lives there too,
  # and setup.sh links every folder it finds — a link inside the backups
  # folder would be litter at best and a place to build into at worst.
  [ -f "$course_dir/course_config.json" ] || return 0
  link="$course_dir/.merged_output"
  target="$BUILD_ROOT/$course"
  ensure_build_root

  # EVERY step below may fail without stopping the run, and that is
  # deliberate: setup.sh and deploy.sh run under `set -e`, so an unguarded
  # ln, mv or mkdir would turn "the built website could not be moved" into
  # "publishing is broken", with no message. Whenever anything here fails
  # the course is left exactly as it was and the build writes a real
  # .merged_output folder inside it — which is what it did before any of
  # this existed, so the fallback is the old behaviour rather than a
  # broken one.
  if [ ! -d "$BUILD_ROOT" ]; then
    echo "⚠️  Could not use $BUILD_ROOT for built websites; keeping them inside your course folder."
    return 0
  fi

  # -L first: `-d` is true for a symlink pointing at a directory, so asking
  # the other way round would take every already-linked course down the
  # migration path and move the builds folder into itself.
  if [ -L "$link" ]; then
    current="$(readlink "$link" 2>/dev/null || true)"
    if [ "$current" = "$target" ] && [ -d "$target" ]; then
      return 0
    fi
    # A link pointing somewhere else: a course renamed outside the app, or a
    # course folder synced from ANOTHER Mac, where the path names a different
    # home folder.
    #
    # ADOPTING a build already sitting here was proposed and rejected. It
    # looks better — a teacher switching between two Macs would keep each
    # machine's build instead of rebuilding after every switch — but the
    # second Mac cannot tell "the folder came back unchanged" from "the
    # folder was archived and restored while I was shut", and in the second
    # case the pages it adopts a build for are OLDER than that build, so the
    # freshness check says up to date and the teacher publishes what they
    # undid. Clearing costs one rebuild, which is cheap and visible.
    rm -f "$link" 2>/dev/null || return 0
  elif [ -d "$link" ]; then
    echo "📦 Moving ${course}'s built website out of your working folder…"
    # The kept copies already beside the built sites go INTO the site being
    # moved first, so the clear below cannot reach them and every later
    # step carries them along: the move, and the put-back if the link fails.
    # The moved site's own copy wins where both hold one, because it is the
    # copy the course's builds have been using; the copies only the builds
    # folder holds are added to it. If any copy cannot be carried, nothing
    # is cleared and the built website stays where it is.
    # Only out of a REAL builds folder: when it is a link, the copies seen
    # through it belong to whatever it points at, which is left alone.
    if [ -d "$target" ] && [ ! -L "$target" ] && ! carry_kept_copies "$target/$KEPT_COPIES_FOLDER" "$link/$KEPT_COPIES_FOLDER"; then
      echo "⚠️  Could not move it; leaving the built website where it is."
      return 0
    fi
    rm -rf "$target" 2>/dev/null || true
    # If clearing failed — an unwritable subfolder under it — `mv` would put
    # the site INSIDE the surviving folder instead of at it, the link would
    # succeed, and the section would read as never built while the trail said
    # it had moved. Better to leave the built website where it is.
    if [ -e "$target" ]; then
      echo "⚠️  Could not move it; leaving the built website where it is."
      return 0
    fi
    if ! mv "$link" "$target" 2>/dev/null; then
      echo "⚠️  Could not move it; leaving the built website where it is."
      return 0
    fi
    if ln -s "$target" "$link" 2>/dev/null; then
      echo "✅ Built websites for this folder are kept in: $BUILD_ROOT"
      note_on_the_trail "moved ${course}'s built website out of the working folder, so it is no longer copied, synced or backed up with the course"  # contracts/shared-rules.json -> activityTrail.mustRecord."built site moved out of the working folder".line
    else
      # The move worked and the link did not. Put it back: a course with
      # its built site in the old place still builds and still publishes,
      # while a course with neither has lost its website for no reason.
      mv "$target" "$link" 2>/dev/null || true
      echo "⚠️  Could not move it; leaving the built website where it is."
    fi
    return 0
  elif [ -e "$link" ]; then
    rm -f "$link" 2>/dev/null || return 0
  fi

  # The built sites go and the kept copies stay: see KEPT_COPIES_FOLDER.
  clear_built_sites_keeping_copies "$target"
  mkdir -p "$target" 2>/dev/null || return 0
  ln -s "$target" "$link" 2>/dev/null || true
}
# <<< BUILD OUTPUT BLOCK <<<

# >>> CONTAINER MOUNT BLOCK >>> — identical in setup.sh, preview.sh and
# deploy.sh, and extracted between these two markers by
# scripts/test_container_mount.sh, which also checks that all three ask for
# their folders through it. Keep the markers, and keep the three copies the
# same.
# ---- Naming the folders the workspace is given -----------------------
# A teacher who types "Comm Tech 26/27" into Finder gets a folder macOS
# stores as "Comm Tech 26:27" — a name cannot hold a slash, and a colon is
# what is written instead. `-v A:B` splits its argument on colons, so that
# folder cannot be expressed with it AT ALL: the daemon reads
# "/teaching/courses" as the mode and refuses with exit 125 — after first-run
# setup has downloaded its tools, started the virtual machine and built the
# website builder. 147 seconds, and then one line of daemon text, on the real
# report this comes from (GitHub issue #221). `--mount` takes key=value
# fields parsed as ONE CSV record instead, so a field may be QUOTED and a
# literal quote inside it doubled.
#
# MEASURED 2026-09-19 against Colima/virtiofs, on both the pinned Docker CLI
# 29.7.2 and Homebrew's 29.7.1, under /bin/bash 3.2.57 and under zsh:
#
#   with -v               only ':' fails
#   with a PLAIN --mount  ',' and '"' fail instead — strictly worse, since
#                         "Comm Tech 26,27" is just as ordinary a name
#   with the form below   colon, comma, double quote, backslash, dollar,
#                         leading dash, trailing space, semicolon, equals,
#                         emoji, NFC and NFD accents, a tab, a bare CR and a
#                         bare LF all mount
#
# So: every name a teacher can type in Finder. ONE name still fails, and it
# is written down rather than rounded off — a name holding a CR IMMEDIATELY
# FOLLOWED BY an LF. Go's encoding/csv rewrites CR LF to LF inside a quoted
# field, so the daemon then looks for a path that does not exist and refuses
# (exit 125, and the sentence below). `-v` mounted that name, so this is a
# real regression rather than a gap: it is accepted because Finder's rename
# field will not accept a Return — it takes a script or a restored archive to
# make such a name — and because the failure is loud rather than silent.
#
# The quote must open the FIELD — `"source=/x"` — and never the value:
# `source="/x"` is refused for EVERY path, ordinary ones included, which is
# the one trap in this shape.
bind_mount_argument() {
  # bind_mount_argument <host source> <container target>
  local source_path="$1"
  local target_path="$2"
  local quoted_source="${source_path//\"/\"\"}"
  local quoted_target="${target_path//\"/\"\"}"
  printf '%s' "type=bind,\"source=${quoted_source}\",\"target=${quoted_target}\""
}

# What a teacher is told when the workspace could not be made. TWO sentences,
# because there are two different situations here and only one of them is
# about something that happened to the folder recently.
#
# These exist because a refusal otherwise says nothing a teacher can use.
# setup.sh and deploy.sh run under `set -e`, so the script ends there with the
# daemon's own sentence as the last thing on screen — exactly what the teacher
# in issue #221 was left with. preview.sh has NO `set -e` (measured
# 2026-09-19 while proving this, and the opposite of what the plan for it
# assumed), so it did something worse: it carried straight on past the
# refusal, said "No such container" twice, announced that it was building,
# and produced nothing. Both roads want a sentence and a stop.

# (1) The folder is not on this Mac where it was. Nothing to reach, so
# nothing to explain about reaching it.
say_this_folder_is_not_there() {
  echo "❌ Plantoir could not get this folder ready for building."
  echo "   Check that it has not been moved or renamed, then try again."
}

# (2) The folder IS on this Mac and the builder still could not be given it.
# The commonest way to arrange that is to keep the working folder somewhere
# the builder cannot see: it can only reach the home folder, so an external
# drive, a second volume or /Users/Shared cannot be handed over at all.
#
# MEASURED 2026-09-19 (virtiofs, fresh paths the virtual machine had never
# been given, three of three, plus /Users/Shared): this form refuses such a
# path with "bind source path does not exist". `-v` did NOT — it created the
# folder inside the virtual machine and started, so the build ran against an
# EMPTY folder, said it had succeeded and produced nothing. Loud beats
# silent, and the sentence can now name the rule because something finally
# enforces it. (A path the VM has already been handed by an earlier `-v` run
# succeeds and still mounts empty, which is what made an earlier measurement
# of this read the wrong way round: test it with a path nothing has used.)
#
# The same words the app says for the same trouble — contracts/app-rules.json
# -> failureExplanations, the case matched on "bind source path does not
# exist" — so one sentence covers a teacher in Plantoir and a teacher at the
# command line, and there is one string to keep in step.
# scripts/test_container_mount.sh checks these lines against that case.
say_this_folder_cannot_be_reached() {
  echo "❌ Plantoir could not get this folder ready for building."
  echo "   Check that it is inside your home folder — on your Desktop or in"
  echo "   Documents, for example — and not on an external drive or in a"
  echo "   shared location, then try again."
}
# <<< CONTAINER MOUNT BLOCK <<<
# >>> PROCESS TABLE BLOCK >>> — identical in setup.sh, preview.sh and
# deploy.sh; scripts/test_port_blocks.py checks that the three copies match,
# and that nothing else in a launcher reads the process table. Keep the
# markers, and keep the three copies the same.
# ---- Who is running what: the ONE reader of the process table (#388) ----
# Two questions are asked of the live process table, and until #388 each had
# its own reader, which had already come to disagree:
#   - preview.sh's guard (#381): is this section being deployed right now?
#     (a_deploy_is_running_for, in the PREVIEW WHILE DEPLOYING GUARD);
#   - the look before a website builder is set up again (#378): has the
#     program that started this work gone? (the_owners_of_the_work, in the
#     PREVIEW PORT BLOCK);
#   - deploy.sh's guard and preview.sh's build-leg guard (#439): is this
#     section still being deployed by a scheduled script or another deploy.sh,
#     or built by another `preview.sh --build-only` (#729)?
#     (refuse_while_this_section_deploys, in the DEPLOY WHILE ITS SECTION
#     DEPLOYS GUARD).
# All three ask the_launchers_running, below, and each keeps its own POLICY —
# what counts, and which way to fail — because the two fail-safes point
# opposite ways on purpose (see each caller). What they share is how the
# table is READ: how a launcher, its course and section and its flags are
# recognised, how a publish set for later is recognised by its script name,
# which processes are this run's own family, and when the table counts as
# unreadable.
#
# This is its own block, straight after the CONTAINER MOUNT BLOCK, rather
# than inside the PREVIEW PORT BLOCK where the second reader lived: bash
# defines a function only when it reaches it, the PREVIEW PORT BLOCK comes
# late in each launcher, and preview.sh asks its guard long before that —
# before anything is changed (#381). A guard calling a function not defined
# yet would get "command not found", read it as an unreadable table, and let
# every preview through without a word.
#
# the_launchers_running PLACES [NAME] [ID]
#   PLACES  the places asked about, ";"-joined (an awk -v value cannot hold a
#           newline), each "<course> <section>" with "+" for a space in the
#           course (CourseCodeRule refuses a "+", and since #402 so does the
#           command-line setup; a course made before #402, or given a
#           course_config.json by hand, can still be "C++" and is then
#           misread — see whatCountsAsRunning.knownLimits). The course may be empty. The
#           caller answers work holding ";" or "\" itself: either would
#           shift the places' numbers (the_owners_of_the_work).
#   NAME/ID a website builder by its name and its id: a `docker exec` aimed
#           at it is reported too. Left out, none is.
# Prints one record per line, every field one word:
#   <pid> <origin> <what> <program> <flags> <folder> <places>
#   what     preview.sh, deploy.sh or setup.sh (the FIRST launcher named on
#            the line), scheduled, or exec. One process can print up to
#            three records — a launcher, a publish set for later and an exec
#            are looked for independently, as they always were.
#   origin   who started it: scheduled, claude, codex, assistant, window or
#            terminal (the_owners_of_the_work says how it is read).
#   program  1 when the launcher is the PROGRAM — the first word, or the
#            script a shell was handed before any word starting with "-" —
#            and 0 when the line merely names it (a `claude -p` prompt, a
#            `bash -c` wrapper whose own child is the launcher). For a
#            deploy set for later, 1 when its SCRIPT is the program the same
#            way — the wrapper the run started, `/bin/bash …/<label>.sh`,
#            which outlives a run ended by a re-set (#439) — and 0 for the
#            app's own `Plantoir --run-scheduled-deploy <script> …` line, an
#            editor, or `bash -x <script>`. The script's path may hold a
#            space ("Application Support"), so the word that ends in the
#            name is looked for, never word 2.
#   flags    the launcher's OWN words among --stop, --build-only,
#            --for-deploy, --builder-tag, --reset-token, --logout and --help
#            (-h), without their dashes, ","-joined; "-" when none.
#            --for-deploy (#729) is how a deploy's build leg, `preview.sh C S
#            --build-only --for-deploy`, is told from the assistant's rebuild,
#            which is the same line without it.
#   folder   for a publish set for later, the folder id in its label, or "-"
#            when the label carries none; "-" for everything else.
#   places   the 1-based numbers of the PLACES this record is for,
#            ","-joined, or "-". A launcher is for a place when its own
#            words, upper-cased and one space between them, BEGIN with
#            "<COURSE> <SECTION> " — so section 1 is not section 12, and AP
#            CALC 1 is not CALC 1. A publish set for later is for a place
#            when its label, `ca.russellgordon.Plantoir.deploy.<CODE>.
#            section<N>[.<folder id>].sh` (ScheduledDeploy.agentLabel), holds
#            that place: <CODE> as ScheduledDeploy.sanitizedCode writes it —
#            upper case, anything not A-Z or 0-9 as "-", and COURSE for an
#            empty code. The name must end ".sh": a `tail -f` of the
#            scheduled deploy's .log is somebody READING about it, not it.
# Returns 0 when it read the table, and 2 — printing nothing — when it could
# not: `ps` failed, or answered with a table that does not list this very
# run (#378 review N6: a `ps` answering 0 with nothing in it would otherwise
# make every program look gone). What 2 MEANS is each caller's to decide.
#
# This run, its ancestors and its descendants never count: a login shell
# wrapping this run, or a shell running `./deploy.sh C S; ./preview.sh C S`,
# carries the same words.
the_launchers_running() {
  local table
  table="$(ps -Ao pid=,ppid=,args= 2>/dev/null)" || return 2
  printf '%s\n' "$table" | awk -v self="$$" '$1 == self { found = 1 } END { exit !found }' || return 2
  printf '%s\n' "$table" | awk -v self="$$" -v places="${1:-}" -v name="${2:-}" -v id="${3:-}" '
    function base(word,    parts, n) { n = split(word, parts, "/"); return tolower(parts[n]) }
    # A course code as ScheduledDeploy.sanitizedCode writes it into a label
    # (contracts/shared-rules.json -> previewWhileItsSectionDeploys.labelCodeCases).
    function label_code(course,    s) {
      s = toupper(course)
      gsub(/[^A-Z0-9]/, "-", s)
      if (s == "") s = "COURSE"
      return s
    }
    # Who started process p: the first answer found walking up from it — a
    # publish set for later first (the scheduled runner has no --mcp-stdio,
    # so it must not be read as a window), then an assistant serving another
    # app (claude or codex above it, if either is), then the Plantoir app
    # itself, then claude or codex running the launcher directly, and
    # otherwise a command typed in Terminal.
    function origin_of(p,    q, steps, sched, mcp, app, claude, codex, w, n, word) {
      q = p; steps = 0; sched = 0; mcp = 0; app = 0; claude = 0; codex = 0
      while ((q in args) && steps < 64) {
        if (args[q] ~ /\/Plantoir\/scheduled\// || args[q] ~ /--run-scheduled-deploy/) sched = 1
        if (args[q] ~ /--mcp-stdio/) mcp = 1
        else if (args[q] ~ /\/Contents\/MacOS\/Plantoir([ \t]|$)/) app = 1
        n = split(args[q], word, /[ \t]+/)
        for (w = 1; w <= n && w <= 2; w++) {
          if (base(word[w]) == "claude") claude = 1
          if (base(word[w]) == "codex") codex = 1
        }
        if (parent[q] == q || parent[q] < 1) break
        q = parent[q]; steps++
      }
      if (sched) return "scheduled"
      if (mcp) return claude ? "claude" : (codex ? "codex" : "assistant")
      if (app) return "window"
      if (claude) return "claude"
      if (codex) return "codex"
      return "terminal"
    }
    function joined(list, item) { return (list == "" ? item : list "," item) }
    function or_dash(list) { return (list == "" ? "-" : list) }
    {
      pid = $1; parent[pid] = $2
      line = $0
      sub(/^[ \t]*[0-9]+[ \t]+[0-9]+[ \t]+/, "", line)
      args[pid] = line
      order[++count] = pid
    }
    END {
      # The places asked about. The section is the last word; the course is
      # everything before it, "+" read back as a space. It is compared two
      # ways: as the words a launcher is given, runs of blanks as one space
      # (a course typed "AP  CALC" is the course AP CALC to the launcher);
      # and as its label code, written from the course exactly as given, as
      # ScheduledDeploy writes it.
      asked = (places == "") ? 0 : split(places, place, ";")
      for (j = 1; j <= asked; j++) {
        usable[j] = 0
        if (!match(place[j], / [^ ]*$/)) continue
        course = substr(place[j], 1, RSTART - 1)
        wanted_section[j] = substr(place[j], RSTART + 1)
        if (wanted_section[j] == "") continue
        gsub(/\+/, " ", course)
        wanted_code[j] = label_code(course)
        spaced = toupper(course)
        gsub(/[ \t]+/, " ", spaced)
        sub(/^ /, "", spaced)
        sub(/ $/, "", spaced)
        wanted_words[j] = spaced " " wanted_section[j] " "
        usable[j] = 1
      }
      # This run and its ancestors.
      mine[self] = 1
      p = self
      while ((p in parent) && parent[p] != p && !(parent[p] in mine) && parent[p] > 1) {
        p = parent[p]; mine[p] = 1
      }
      for (i = 1; i <= count; i++) {
        pid = order[i]
        if (pid in mine) continue
        # ... and its descendants.
        q = pid; ours = 0; steps = 0
        while ((q in parent) && steps < 64) {
          if (parent[q] == self) { ours = 1; break }
          q = parent[q]; steps++
        }
        if (ours) continue
        n = split(args[pid], word, /[ \t]+/)
        # A launcher: the first one named on the line.
        for (w = 1; w <= n; w++) {
          if (word[w] !~ /(^|\/)(preview|deploy|setup)\.sh$/) continue
          # The program: the first word, or the script a shell was handed (a
          # path with spaces splits into several words, none of them a flag).
          program = (w == 1)
          if (w > 1 && word[1] ~ /(^|\/)(ba|z|da|k)?sh$/) {
            program = 1
            for (v = 2; v < w; v++) {
              if (word[v] ~ /^-/) program = 0
            }
          }
          # Everything after the launcher name, one space between words, and
          # the flags among its own words.
          after = ""; flags = ""
          for (a = w + 1; a <= n; a++) {
            after = after " " word[a]
            if (word[a] ~ /^--(stop|build-only|for-deploy|builder-tag|reset-token|logout|help)$/) {
              flag = substr(word[a], 3)
              if (index("," flags ",", "," flag ",") == 0) flags = joined(flags, flag)
            } else if (word[a] == "-h" && index("," flags ",", ",help,") == 0) {
              flags = joined(flags, "help")
            }
          }
          after = toupper(substr(after, 2)) " "
          for_places = ""
          for (j = 1; j <= asked; j++) {
            if (usable[j] && index(after, wanted_words[j]) == 1) for_places = joined(for_places, j)
          }
          print pid, origin_of(pid), base(word[w]), program, or_dash(flags), "-", or_dash(for_places)
          break
        }
        # A publish set for later, by the name of the script launchd runs.
        if (match(args[pid], /ca\.russellgordon\.Plantoir\.deploy\.[A-Za-z0-9-]+\.section[0-9]+(\.[0-9a-f]+)?\.sh([ \t]|$)/)) {
          label = substr(args[pid], RSTART + 33, RLENGTH - 33)
          sub(/[ \t]$/, "", label)
          sub(/\.sh$/, "", label)
          k = index(label, ".section")
          code = substr(label, 1, k - 1)
          rest = substr(label, k + 8)
          dot = index(rest, ".")
          if (dot > 0) {
            label_section = substr(rest, 1, dot - 1); folder = substr(rest, dot + 1)
          } else {
            label_section = rest; folder = "-"
          }
          for_places = ""
          for (j = 1; j <= asked; j++) {
            if (usable[j] && wanted_code[j] == code && wanted_section[j] == label_section) for_places = joined(for_places, j)
          }
          # Is the script the PROGRAM? The word that ENDS in its name (a path
          # with a space splits into several words, so not word 2), as the
          # first word or as the script a shell was handed before any "-" word.
          program = 0
          for (w = 1; w <= n; w++) {
            if (word[w] !~ /ca\.russellgordon\.Plantoir\.deploy\.[A-Za-z0-9-]+\.section[0-9]+(\.[0-9a-f]+)?\.sh$/) continue
            program = (w == 1)
            if (w > 1 && word[1] ~ /(^|\/)(ba|z|da|k)?sh$/) {
              program = 1
              for (v = 2; v < w; v++) {
                if (word[v] ~ /^-/) program = 0
              }
            }
            break
          }
          print pid, origin_of(pid), "scheduled", program, "-", folder, or_dash(for_places)
        }
        # A docker exec aimed at this website builder, by its name or its id.
        if (name != "" || id != "") {
          client = 0; asked_exec = 0
          for (w = 1; w <= n; w++) {
            if (base(word[w]) == "docker") client = 1
            else if (client && word[w] == "exec") asked_exec = 1
            else if (asked_exec && ((name != "" && word[w] == name) || (id != "" && (word[w] == id || word[w] == substr(id, 1, 12))))) {
              print pid, origin_of(pid), "exec", 0, "-", "-", "-"
              break
            }
          }
        }
      }
    }'
}
# <<< PROCESS TABLE BLOCK <<<

# ---- The image is built HERE, from this folder's own recipe ----------
# Same rules as setup.sh and preview.sh: the tag is a hash of the recipe's
# contents, built locally when missing. No registry involved.
OVERRIDE_IMAGE="${OVERRIDE_IMAGE:-}"

resolve_build_context() {
  if [[ -f "./Dockerfile" ]]; then
    echo "."
  elif [[ -f "./.toolchain/Dockerfile" ]]; then
    echo "./.toolchain"  # never shown to a teacher: the answer $(resolve_build_context) captures
  else
    return 1
  fi
}

toolchain_hash() {
  # Hash only what the recipe is made of. In a working folder the context
  # (.toolchain/) contains nothing else, so the prunes change nothing —
  # but in the repository the context is the repo root, and without them
  # this walked (and checksummed) courses/, node_modules, and the app
  # sources: many minutes of hashing, and a tag that changed on every
  # build because build outputs were part of it.
  # One shasum per file meant one PROCESS per file. With the example
  # content and the subject skeletons inside the recipe that is ~5,700
  # files (and growing), and
  # the spawning alone took 35 seconds before anything appeared on screen.
  # xargs batches them into a handful of invocations: same lines, same
  # order, byte-identical hash, under a fifth of a second.
  # Compiled Python is never part of the recipe (#747): a test run by hand
  # writes __pycache__/*.pyc beside the scripts, and one stray file renamed
  # the image, a full rebuild on every Mac for the same recipe (.pyo, Python
  # 2's name for the same thing, is skipped too). A context with none hashes
  # exactly as it did before these names were added. Anything else left in
  # the recipe folders, an editor's swap file say, is part of the hash.
  local context="$1"
  (cd "$context" && find . \
      \( -path './.git' -o -path './courses' -o -path './mac-app' \
         -o -name node_modules -o -name '.merged_output' \
         -o -name '.verify-export.*' -o -name '__pycache__' \) -prune \
      -o -type f -not -name '.DS_Store' -not -name '*.pyc' -not -name '*.pyo' -print0 \
    | LC_ALL=C sort -z \
    | xargs -0 shasum -a 256 \
    | shasum -a 256 | cut -c1-8)
}

# Defaults so help can expand under `set -u` before OS detection
SELF_CMD="./deploy.sh"
PREVIEW_CMD="./preview.sh"

usage() {
  cat <<USAGE
🧰 Usage:
  ${SELF_CMD} <COURSE_CODE> <SECTION_NUMBER> [--target netlify|cloudflare|github] [--account <ACCOUNT_ID>] [--diagnose] [--team <TEAM_SLUG>] [--reset-token|--logout] [--image REF] [--non-interactive]
  ${SELF_CMD} --token saved|status|save|remove --target netlify|cloudflare|github [--account <ACCOUNT_ID>] [--use-anyway]
  ${SELF_CMD} <COURSE_CODE> --plans [--protect|--remove-password] [--change-password [--password-only]] [--include-answer-keys] [--year <YYYY>] [--stop-sharing] [--put-back [--cancelled] [--do-not-wait]] [--account <ACCOUNT_ID>] [--image REF] [--non-interactive]

Examples:
  ${SELF_CMD} ICS3U 1
  ${SELF_CMD} ICS3U 1 --diagnose
  ${SELF_CMD} ICS3U 1 --team my-org-slug
  ${SELF_CMD} ICS3U 1 --target cloudflare

Notes:
- Deploys from /teaching/courses/<COURSE>/.merged_output/section<SECTION> inside the container.
- You must build first (the static site goes to 'public/' in that section folder).
- --target chooses where the built site goes: netlify, cloudflare or
  github (GitHub Pages: the files can be seen by anyone on GitHub). Without it
  (or --to-folder), the course's own settings decide, as the app's Deploy does.
- With --to-folder <path>, the site is deployed to <path>/section<N> on THIS
  computer instead of Netlify — an incremental copy (only changed files move),
  for teachers who upload to their own web host (e.g. over SFTP). A relative
  <path> is taken from this working folder.
- The Netlify Personal Access Token (PAT) is stored in the macOS Keychain and injected securely at runtime.
  Netlify, Cloudflare and GitHub tokens live under separate Keychain entries, so keeping all is fine.
- A Cloudflare token needs one permission: Account - Cloudflare Pages - Edit.
  The account is discovered from the token when it can be; --account supplies it
  when it cannot (a token scoped only to Pages cannot list its own account).
- Use --reset-token (or --logout) to remove the saved PAT and re-link on next run;
  combine it with --target cloudflare or --target github to clear that one instead.
- --token looks after the saved Netlify, Cloudflare or GitHub token without deploying
  anything (#696): status says whether one is saved and accepted and when it
  ends, save checks a pasted token (read from standard input) against this
  folder's class websites before keeping it, remove deletes it. Each answers
  with one line of JSON and never prints the token. With --non-interactive,
  save takes only a piped token: asked on a terminal it refuses (exit 3).
- --image REF deploys using a particular already-built image; normally the
  image is built locally from this folder's recipe when missing.
- If your course code ends with '0' (zero), you'll be prompted to correct it to 'O' for Open-level courses.
- With --plans in place of the section number, the course's unit plans
  (courses/<COURSE>/.internal/planning) are shared through Cloudflare Pages as
  a small website of their own for this school year (#709). --protect asks
  for a username and password before any page opens, and stays on until
  --remove-password; --change-password chooses a new one (with --password-only
  it is saved and nothing is shared until the next share); --include-answer-keys
  keeps answer keys in a share without a password; --stop-sharing deletes the
  year's site (--year chooses an earlier school year, by the year it began).
  --put-back, after a share that was stopped part way, puts the address, the
  password protection and Plantoir's record back as they were before it.
USAGE
}

# ---- Determine host OS for help text ---------------------------------
_detect_host_os() {
  local u
  u="$(uname -s 2>/dev/null || echo "")"
  case "$u" in
    Darwin) echo mac ;;
    MINGW*|MSYS*|CYGWIN*) echo windows ;;
    *) echo linux ;;
  esac
}
_DEPLOY_HOST_OS="$(_detect_host_os)"
if [[ "$_DEPLOY_HOST_OS" == "windows" ]]; then
  SELF_CMD=".\\deploy.bat"
  PREVIEW_CMD=".\\preview.bat"
else
  SELF_CMD="./deploy.sh"
  PREVIEW_CMD="./preview.sh"
fi
# ----------------------------------------------------------------------

# -------------------- Where the publishing tokens are kept --------------
# Defined here, above everything that is about a course, for the --token
# mode below (#696). Moved from beside the deploy's own token handling;
# token_check_answer's classifying half is now token_answer_word, so the
# --token mode's extra checks classify with the same code (#716).
KEYCHAIN_SERVICE="containerized-quartz-netlify"
TOKENS_FILE="courses/.internal/tokens.json"
KEY_FILE="courses/.internal/.key"

# BEGIN keychain_save
# A token saved to the Keychain without being written on a command line (the
# fix review on #696, N2). `security add-generic-password -w <token>` puts the
# token in the store tool's arguments, which `ps` shows to every program on
# the Mac while it runs; `security -i` reads its commands from standard input
# instead, so its arguments are only `security -i`. printf is a shell
# builtin, so the token is in no process's arguments at any point.
#
# Measured 2026-11-13 on macOS 26.6 against a throwaway keychain made for the
# purpose: with `ps` sampled while the store tool ran, 0 processes carried
# the token under `security -i` and 1 did under `-w <token>`; and 12 invented
# tokens, among them a space, a double quote, a backslash, a trailing
# backslash, a single quote, a dollar sign, a semicolon, a hash and a TAB,
# came back byte for byte with each backslash and double quote escaped and
# the whole wrapped in double quotes, as below. A failure inside comes back
# as the tool's exit status (45 for an item it would not write), so `set -e`
# stops on it as it did before. One line is one command, so a secret holding
# a line break is refused here; no token the paste rule lets through holds one.
# A vertical tab or a form feed is refused with them. `security -i` was
# measured to keep both inside a quoted argument, as it keeps a carriage
# return, so this is a second guard: the paste rule refuses every kind of
# whitespace already, and a password typed for the plans share has no paste
# rule in front of it.
# The escaping is done by sed on a pipe rather than by bash's ${…//…/…},
# whose handling of a backslash in the replacement changed in bash 5.2, and
# the text reaches sed on its standard input, never in its arguments.
#
# KEYCHAIN_COMMAND_LINE_LIMIT is the longest command line, in bytes before
# its line break, that keychain_save_secret hands on. `security -i` reads at
# most 4096 bytes as one line: measured 2026-11-13 on macOS 26.6 with lines
# of exactly 4080 to 4099 bytes, against a throwaway keychain, a line of
# 4096 bytes ran as one command and every line of 4097 or more was split,
# its tail run as a command of its own, so the first part would save the
# token cut short and report success. Half of that leaves room for the
# escaping and for a keychain named at the end of the line. A token is about
# 40 characters; a command line over the limit is refused before the store
# tool starts, and the caller sees the failure (Settings: couldNotSave).
KEYCHAIN_COMMAND_LINE_LIMIT=2048
keychain_command_escaped() {
  printf '%s' "${1:-}" | LC_ALL=C /usr/bin/sed 's/[\\"]/\\&/g'
}
# $1 the service, $2 the account, $3 the secret.
keychain_save_secret() {
  local LC_ALL=C
  local service="${1:-}" account="${2:-}" secret="${3:-}" store_line=""
  case "$service$account$secret" in
    *$'\n'* | *$'\r'* | *$'\v'* | *$'\f'*) return 1 ;;
  esac
  service="$(keychain_command_escaped "$service")"
  account="$(keychain_command_escaped "$account")"
  secret="$(keychain_command_escaped "$secret")"
  printf -v store_line 'add-generic-password -U -s "%s" -a "%s" -w "%s"' "$service" "$account" "$secret"
  secret=""
  if (( ${#store_line} > KEYCHAIN_COMMAND_LINE_LIMIT )); then
    store_line=""
    return 1
  fi
  printf '%s\n' "$store_line" | /usr/bin/security -i >/dev/null
}
# END keychain_save

get_token_keychain() {
  /usr/bin/security find-generic-password -s "$KEYCHAIN_SERVICE" -a "$USER" -w 2>/dev/null || true
}
set_token_keychain() {
  keychain_save_secret "$KEYCHAIN_SERVICE" "$USER" "$1"
}
delete_token_keychain() {
  /usr/bin/security delete-generic-password -s "$KEYCHAIN_SERVICE" -a "$USER" >/dev/null 2>&1 || true
}
# Does Netlify take this pasted token? Through http_answer (below), so the
# token reaches curl on its standard input, never in its arguments, where
# `ps` shows it to every program on the Mac (#696, review W3).
# Whether Netlify takes a token, through token_answer_word, the one classifier
# (#716, #923): 0 when it says yes, 1 when it says no, 2 when it could not be
# asked (no connection, or a network's own sign-in page answering 200).
validate_token() {
  local answer code body
  answer="$(http_answer "$NETLIFY_TOKEN_CHECK_URL" "${1:-}")"
  code="${answer##*$'\n'}"
  body="${answer%$'\n'*}"
  case "$(token_answer_word "$code" "$body" "$NETLIFY_TOKEN_ACCEPTED" "$NETLIFY_TOKEN_REFUSED")" in
    accepted) return 0 ;;
    refused) return 1 ;;
  esac
  return 2
}

# ---- Cloudflare credentials ------------------------------------------
# Cloudflare's token lives under its own Keychain name, so a teacher who
# deploys some courses to Netlify and others to Cloudflare keeps both
# without one clobbering the other. The remembered account ID gets its own
# entry too — a teacher should never be asked for it twice.
CF_KEYCHAIN_SERVICE="containerized-quartz-cloudflare"
CF_ACCOUNT_KEYCHAIN_SERVICE="containerized-quartz-cloudflare-account"

# Whether a token is saved, answered from the store alone (#1129): no request
# to the service, and the secret is never read (no -w), so nothing is asked
# for a password. Prints saved, notSaved, or unheard when the store itself
# did not answer. 44 is the store tool's "could not be found".
token_store_answer() {
  local service="$KEYCHAIN_SERVICE" status=0
  if [[ "$1" == "cloudflare" ]]; then service="$CF_KEYCHAIN_SERVICE"; fi
  if [[ "$1" == "github" ]]; then service="$GITHUB_KEYCHAIN_SERVICE"; fi
  /usr/bin/security find-generic-password -s "$service" -a "$USER" >/dev/null 2>&1 || status=$?
  case "$status" in
    0) echo "saved" ;;
    44) echo "notSaved" ;;
    *) echo "unheard" ;;
  esac
}
get_cf_token_keychain() {
  /usr/bin/security find-generic-password -s "$CF_KEYCHAIN_SERVICE" -a "$USER" -w 2>/dev/null || true
}
set_cf_token_keychain() {
  keychain_save_secret "$CF_KEYCHAIN_SERVICE" "$USER" "$1"
}
delete_cf_token_keychain() {
  /usr/bin/security delete-generic-password -s "$CF_KEYCHAIN_SERVICE" -a "$USER" >/dev/null 2>&1 || true
}
get_cf_account_keychain() {
  /usr/bin/security find-generic-password -s "$CF_ACCOUNT_KEYCHAIN_SERVICE" -a "$USER" -w 2>/dev/null || true
}
set_cf_account_keychain() {
  keychain_save_secret "$CF_ACCOUNT_KEYCHAIN_SERVICE" "$USER" "$1"
}
delete_cf_account_keychain() {
  /usr/bin/security delete-generic-password -s "$CF_ACCOUNT_KEYCHAIN_SERVICE" -a "$USER" >/dev/null 2>&1 || true
}

# GitHub Pages (#669): one entry, and no account beside it.
GITHUB_KEYCHAIN_SERVICE="containerized-quartz-github"
get_github_token_keychain() {
  /usr/bin/security find-generic-password -s "$GITHUB_KEYCHAIN_SERVICE" -a "$USER" -w 2>/dev/null || true
}
set_github_token_keychain() {
  keychain_save_secret "$GITHUB_KEYCHAIN_SERVICE" "$USER" "$1"
}
delete_github_token_keychain() {
  /usr/bin/security delete-generic-password -s "$GITHUB_KEYCHAIN_SERVICE" -a "$USER" >/dev/null 2>&1 || true
}

# The page GitHub's token is made on, with its form filled in, for a day
# written yyyy-mm-dd: shared-rules.json -> githubPages.token.link. The days
# run to the next 31 July at least 60 days away, and GitHub takes at most 366.
# BEGIN github_token_days
github_token_days() {
  local today="$1" year days
  year="${today%%-*}"
  days_until_31_july() {
    echo $(( ( $(date -j -u -f '%Y-%m-%d %H:%M:%S' "$1-07-31 00:00:00" +%s) - $(date -j -u -f '%Y-%m-%d %H:%M:%S' "$today 00:00:00" +%s) ) / 86400 ))
  }
  days="$(days_until_31_july "$year")"
  if (( days < 60 )); then days="$(days_until_31_july "$((year + 1))")"; fi
  if (( days > 366 )); then days=366; fi
  echo "$days"
}
# END github_token_days
# BEGIN github_token_link
github_token_link() {
  echo "https://github.com/settings/personal-access-tokens/new?name=Class%20websites&expires_in=$(github_token_days "$1")&administration=write&contents=write&pages=write"
}
# END github_token_link
# When that token ends, in the words of the first step. One that ends in June
# ends before the last classes, so it is not said to end after the school year.
# BEGIN github_token_ends
github_token_ends() {
  if [[ "$(date -j -u -v "+$(github_token_days "$1")d" -f '%Y-%m-%d %H:%M:%S' "$1 00:00:00" +%m)" == "06" ]]; then
    echo "next June"
  else
    echo "after your school year"
  fi
}
# END github_token_ends

# Does Cloudflare still recognise this token at all? Kept separate from the
# account lookup below, because the two can disagree: a token can be
# perfectly valid and still list no accounts. Through http_answer, so the
# token is on no command line (#696, review W3). A yes also leaves the
# token's end date in PASTED_TOKEN_ENDS ("none" for a token with none), so a
# deploy that was just given a token can say its end date without asking
# Cloudflare a second time (say_token_end, review M4). Not a subshell at its
# call sites, so the variable survives.
PASTED_TOKEN_ENDS=""
validate_cf_token() {
  # 0, 1 and 2 as validate_token's (#923).
  local answer code body ends
  PASTED_TOKEN_ENDS=""
  [[ -n "${1:-}" ]] || return 1
  answer="$(http_answer "$CLOUDFLARE_TOKEN_CHECK_URL" "$1")"
  code="${answer##*$'\n'}"
  body="${answer%$'\n'*}"
  case "$(token_answer_word "$code" "$body" "$CLOUDFLARE_TOKEN_ACCEPTED" "$CLOUDFLARE_TOKEN_REFUSED")" in
    accepted) ;;
    refused) return 1 ;;
    *) return 2 ;;
  esac
  # Accepted, and Cloudflare's own status says it has ended or is turned off:
  # refused, as Settings refuses it (token_settings_check).
  case "$(cloudflare_token_status_word "$body")" in
    expired|disabled) return 1 ;;
  esac
  ends="$(cloudflare_token_end "$body")"
  PASTED_TOKEN_ENDS="${ends:-none}"
  return 0
}

# What a SAVED token's check heard back, as one word (GitHub #716):
#
#   accepted  the service answered and took the token
#   refused   the service answered and said no: HTTP 400, 401 or 403 with
#             the service's own answer in the body
#   unheard   anything else — no answer at all (offline, a timeout, a name
#             that did not resolve), a captive portal's page or redirect, a
#             429, a 5xx, a 2xx that does not say yes, or a 400/401/403 that
#             is not the service's answer (a school web filter's block page,
#             a firewall's challenge in front of the API)
#
# Only "refused" may clear a saved token. Until #716 the check was the same
# yes/no probe the PASTE check uses, which throws curl's errors away, so a Mac
# on a captive portal or a school network that dropped for a moment lost a
# good token (and, for Cloudflare, its account) and was sent to make another.
# 400 is a refusal because Cloudflare answers a malformed token with it
# (measured 2026-11-01: a three-character token gets 400, code 6003 "Invalid
# format for Authorization header"; forty characters of nonsense get 401, code
# 1000 "Invalid API Token"), and a saved token that can never be accepted must
# not be kept for ever behind a sentence about the connection.
#
# The paste checks read the same classifier since #923 (validate_token,
# validate_cf_token): a paste nobody answered about is never called refused.
# Since #696 a paste is tidied first (tidy_pasted_token) and, for a section
# that has deployed before, checked against that section's own website
# before it is saved (site_reachability).
#
# Both bodies are checked because a page is not the service just because it
# came back over its address: a filter that inspects the school's traffic, or
# a firewall challenging a VPN, answers 403 with a page of its own, and a
# token must not be cleared on the word of something that never asked the
# service. Measured 2026-11-01 with made-up tokens: Cloudflare's refusals say
# `"success":false` (400 code 6003, 401 code 1000), Netlify's say
# `{"code":401,"message":"Access Denied"}`, and Netlify's yes is the account,
# which carries `"id"`.
#
# $1 the URL, $2 the token, $3 (optional) an extended regular expression the
# answer's body must match before a 2xx counts as accepted, $4 (optional) one
# it must match before a 400/401/403 counts as refused.
#
# The addresses and the four patterns are contracts/app-rules.json ->
# savedTokenCheck.services, written here as the contract spells them (#771).
# deploy.ps1 reads the same patterns with .NET, which takes a POSIX class
# such as [[:space:]] as a set of letters, so the shared spelling is a
# bracket holding a real space and a real TAB ($'…' makes the \t a TAB, and
# grep -E takes a backslash inside a bracket literally). They stay literals
# because a Mac has no host python3 to read the contract with at run time;
# scripts/test_deploy_token_refusal.py pins them to the contract and runs
# every case through token_check_answer, both cut from between the markers.
# BEGIN saved_token_check_rules
CLOUDFLARE_TOKEN_CHECK_URL='https://api.cloudflare.com/client/v4/user/tokens/verify'
CLOUDFLARE_TOKEN_ACCEPTED=$'"success":[ \t]*true'
CLOUDFLARE_TOKEN_REFUSED=$'"success":[ \t]*false'
NETLIFY_TOKEN_CHECK_URL='https://api.netlify.com/api/v1/user'
NETLIFY_TOKEN_ACCEPTED=$'"id"[ \t]*:'
NETLIFY_TOKEN_REFUSED=$'"code":[ \t]*4[0-9][0-9]'
GITHUB_TOKEN_CHECK_URL='https://api.github.com/user'
GITHUB_TOKEN_ACCEPTED=$'"login"[ \t]*:'
GITHUB_TOKEN_REFUSED=$'"message":[ \t]*"Bad credentials"'
# END saved_token_check_rules
GITHUB_REPOSITORIES_URL='https://api.github.com/user/repos'
GITHUB_TOKEN_NOT_ALLOWED=$'"message":[ \t]*"Resource not accessible by personal access token"'
# BEGIN token_check_answer
# The service's answer to a request made with the token: the body, then the
# status on a line of its own. -w puts the status after the body; curl
# writes it even when it gets no answer at all, as 000. No -f, so a 401 is
# READ rather than turned into an exit code that looks like a dropped
# network.
#
# The header reaches curl on its STANDARD INPUT (`-H @-`), never in its
# arguments (#696, review W3): a process's arguments are visible to every
# program on the Mac through `ps` for as long as it runs, up to the 20 s
# timeout, and until #696 every check showed the token there. printf is a
# shell builtin, so the token is in no process's arguments at any point.
http_answer() {
  printf 'Authorization: Bearer %s\n' "${2:-}" \
    | curl -sS --max-time 20 -w '\n%{http_code}' -H @- "${1:-}" 2>/dev/null || true
}
# $1 the status, $2 the body, $3 and $4 the two patterns described above.
# The one classifier: token_check_answer and the --token mode (#696) both
# read an answer with it.
token_answer_word() {
  local code="${1:-}" body="${2:-}" body_must_say="${3:-}" refusal_must_say="${4:-}"
  case "$code" in
    400|401|403)
      if [[ -z "$refusal_must_say" ]] || printf '%s' "$body" | grep -Eq "$refusal_must_say"; then
        echo "refused"
      else
        echo "unheard"
      fi
      ;;
    2[0-9][0-9])
      if [[ -z "$body_must_say" ]] || printf '%s' "$body" | grep -Eq "$body_must_say"; then
        echo "accepted"
      else
        echo "unheard"
      fi
      ;;
    *)
      echo "unheard"
      ;;
  esac
}
token_check_answer() {
  local url="${1:-}" token="${2:-}" body_must_say="${3:-}" refusal_must_say="${4:-}"
  local answer code body
  if [[ -z "$token" ]]; then
    echo "refused"
    return 0
  fi
  answer="$(http_answer "$url" "$token")"
  code="${answer##*$'\n'}"
  body="${answer%$'\n'*}"
  local word
  word="$(token_answer_word "$code" "$body" "$body_must_say" "$refusal_must_say")"
  # A deploy to Cloudflare asks for the token's end date with the same
  # answer rather than a second request (#696, review M4): with
  # TOKEN_CHECK_SAYS_THE_END set, an accepted answer is followed by the end
  # date, or "none". The call site reads the first word as before.
  if [[ "$word" == "accepted" && "${TOKEN_CHECK_SAYS_THE_END:-}" == "true" ]]; then
    local ends
    ends="$(cloudflare_token_end "$body")"
    echo "accepted ${ends:-none}"
    return 0
  fi
  echo "$word"
}
# END token_check_answer

# BEGIN github_token_check
# GitHub's answer, with the end date of the token on a line before the status
# (#1275): GitHub sends it as a header of every answer
# (deployTokens.endDate.reading.githubRule). $1 the address, $2 the token, $3
# what to send with it, if anything. The token goes as http_answer's does.
github_answer() {
  printf 'Authorization: Bearer %s\n' "${2:-}" \
    | curl -sS --max-time 20 -w '\n%header{github-authentication-token-expiration}\n%{http_code}' \
        ${3:+--data "$3"} -H @- "${1:-}" 2>/dev/null || true
}
# "accepted <end date, or none>", "refused" or "unheard".
github_token_check() {
  local answer code body word ends
  answer="$(github_answer "$GITHUB_TOKEN_CHECK_URL" "${1:-}")"
  code="${answer##*$'\n'}"; body="${answer%$'\n'*}"
  ends="$(github_token_end "${body##*$'\n'}")"
  word="$(token_answer_word "$code" "${body%$'\n'*}" "$GITHUB_TOKEN_ACCEPTED" "$GITHUB_TOKEN_REFUSED")"
  if [[ "$word" == "accepted" ]]; then echo "accepted ${ends:-none}"; else echo "$word"; fi
}
# Whether GitHub says this token may not make a repository, which every first
# deploy does (#1275, deployTokens.check). Its account check says yes to a
# token that may do nothing. It is asked for a repository with NO name: GitHub
# makes none without one, so nothing can change. Only GitHub's own refusal
# counts; any other answer says nothing of the token.
github_token_cannot_deploy() {
  local answer code
  answer="$(github_answer "$GITHUB_REPOSITORIES_URL" "${1:-}" '{}')"
  code="${answer##*$'\n'}"
  [[ "$code" == "403" ]] && printf '%s' "$answer" | grep -Eq "$GITHUB_TOKEN_NOT_ALLOWED"
}
# END github_token_check

# After migrating, remove just the 'netlify' entry from tokens.json (delete file if empty)
prune_legacy_netlify_entry() {
  [[ -f "$TOKENS_FILE" ]] || return 0
  python3 - "$TOKENS_FILE" <<'PY'
import sys, json, pathlib
p = pathlib.Path(sys.argv[1])
try:
    data = json.loads(p.read_text(encoding="utf-8"))
    tokens = data.get("tokens") or {}
    changed = "netlify" in tokens
    tokens.pop("netlify", None)

    # The plain form too: every key read_legacy_token_plain would read, or a
    # removed token would still be the one the next deploy uses.
    def without_plain_tokens(value):
        global changed
        if isinstance(value, list):
            return [without_plain_tokens(item) for item in value]
        if not isinstance(value, dict):
            return value
        kept = {}
        for key, item in value.items():
            named = "netlify" in key.lower() or key in ("NETLIFY_AUTH_TOKEN", "netlify_token", "token")
            if named and isinstance(item, str):
                changed = True
            else:
                kept[key] = without_plain_tokens(item)
        return kept

    data = without_plain_tokens(data)
    if not data.get("tokens"):
        data.pop("tokens", None)
    if changed and data:
        p.write_text(json.dumps(data, indent=2), encoding="utf-8")
    elif changed:
        p.unlink()
except Exception:
    pass
PY
}

# -------------------- Deploy tokens from Settings (#696) ---------------
# `deploy.sh --token saved|status|save|remove --target netlify|cloudflare
# [--account <ID>] [--use-anyway]` looks after the teacher's saved token
# without a course or a section: Plantoir ▸ Settings ▸ Deploying runs it to
# say whether a token is saved and accepted and when it ends, to change it
# (checked BEFORE it is saved, against every class website this folder has
# deployed), and to remove it. It answers with ONE line of JSON and nothing
# else, and it never prints, logs or passes on the token:
#
#   {"saved":true,"answer":"accepted","endsOn":"2027-07-01T00:00:00Z","problem":null,"unreachable":[]}
#
# The shape, every answer and problem word, the paste rule and the cases are
# contracts/shared-rules.json -> deployTokens; documentation/07-deployment.md
# -> "Deploy tokens in Settings, and a token checked before it is saved
# (#696)" says why, what was measured and what was
# rejected. It runs here, above every course-shaped step, so it never starts
# the website builder and answers in about the time two requests take.
#
# `save` reads the token from standard input (all of it), never from an
# argument or the environment, because both can be read by other programs
# while this runs, and every request below hands it to curl the same way
# (http_answer). The store's own writer, set_token_keychain, saves it through
# keychain_save_secret, which writes the store tool's command on `security
# -i`'s standard input, so the token is on no command line there either.

# The paste rule (deployTokens.paste): what is kept of what was pasted. Sets
# TIDIED_TOKEN, and TOKEN_PASTE_PROBLEM to tokenEmpty, tokenHasSpaces or
# tokenNotPlainText (and TIDIED_TOKEN empty) when it cannot be a token. No
# subshell, so the token is never in a command substitution's output.
#
# Whitespace of every kind is trimmed from both ends (spaces, tabs, line
# breaks, a no-break space, a zero-width space, a byte-order mark), and one
# leading "Bearer " in any case, which a page that shows the whole header
# invites copying. Whitespace left INSIDE is refused rather than removed,
# because a token never has any and a paste with some is two things pasted.
# Anything that is not printable ASCII (a curly quote, say), or a straight
# quote mark, is refused too, and so is "Bearer" with nothing after it.
# BEGIN token_paste_rule
tidy_pasted_token() {
  local LC_ALL=C
  local tidied="${1:-}" before=""
  local nbsp=$'\xc2\xa0' zwsp=$'\xe2\x80\x8b' bom=$'\xef\xbb\xbf'
  local stripped_bearer="false"
  TIDIED_TOKEN=""
  TOKEN_PASTE_PROBLEM=""
  while [[ "$tidied" != "$before" ]]; do
    before="$tidied"
    tidied="${tidied#[[:space:]]}"
    tidied="${tidied#"$nbsp"}"
    tidied="${tidied#"$zwsp"}"
    tidied="${tidied#"$bom"}"
    tidied="${tidied%[[:space:]]}"
    tidied="${tidied%"$nbsp"}"
    tidied="${tidied%"$zwsp"}"
    tidied="${tidied%"$bom"}"
    if [[ "$stripped_bearer" == "false" && "$tidied" =~ ^[Bb][Ee][Aa][Rr][Ee][Rr][[:space:]] ]]; then
      tidied="${tidied:7}"
      stripped_bearer="true"
    fi
  done
  # "Bearer" alone is the header's word with nothing after it.
  if [[ -z "$tidied" || "$tidied" =~ ^[Bb][Ee][Aa][Rr][Ee][Rr]$ ]]; then
    TOKEN_PASTE_PROBLEM="tokenEmpty"
    return 1
  fi
  if [[ "$tidied" =~ [[:space:]] || "$tidied" == *"$nbsp"* || "$tidied" == *"$zwsp"* || "$tidied" == *"$bom"* ]]; then
    TOKEN_PASTE_PROBLEM="tokenHasSpaces"
    return 1
  fi
  # Not printable ASCII, or a quote mark of any kind: no host's token has
  # one, and a token copied out of a document arrives inside them.
  local quotes="[\"'\`]"
  if [[ "$tidied" =~ [^!-~] || "$tidied" =~ $quotes ]]; then
    TOKEN_PASTE_PROBLEM="tokenNotPlainText"
    return 1
  fi
  TIDIED_TOKEN="$tidied"
  return 0
}
# END token_paste_rule

# What Cloudflare's token check says about the token itself
# (deployTokens.endDate.reading): its status word, and its end date exactly
# as Cloudflare wrote it, or nothing. Cloudflare documents both fields of
# GET /user/tokens/verify's `result`: `status` is "active", "disabled" or
# "expired", and `expires_on` is an optional date-time
# (developers.cloudflare.com/api/resources/user/subresources/tokens/methods/verify/,
# read 2026-11-13). An end date that is not an ISO 8601 date and time (with
# seconds, then Z or an offset written +hh:mm, the shape the apps read back)
# is dropped rather than guessed at. Netlify's answer names the account, not
# the token, so Netlify has no end date to read.
# BEGIN token_end_reading
cloudflare_token_status_word() {
  printf '%s' "${1:-}" | grep -Eo '"status"[ 	]*:[ 	]*"[a-z]+"' | head -n 1 \
    | sed -E 's/.*"([a-z]+)"$/\1/' || true
}
cloudflare_token_end() {
  local found
  found="$(printf '%s' "${1:-}" | grep -Eo '"expires_on"[ 	]*:[ 	]*"[^"]*"' | head -n 1 \
    | sed -E 's/.*"([^"]*)"$/\1/' || true)"
  if [[ "$found" =~ ^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]+)?(Z|[+-][0-9]{2}:[0-9]{2})$ ]]; then
    printf '%s' "$found"
  fi
}
# GitHub's header, `2027-01-09 00:30:58 UTC`, as the same instant in the
# shape the apps read back (deployTokens.endDate.reading.githubRule).
github_token_end() {
  local written="${1:-}"
  if [[ "$written" =~ ^([0-9]{4}-[0-9]{2}-[0-9]{2})\ ([0-9]{2}:[0-9]{2}:[0-9]{2})\ (UTC|([+-][0-9]{2}):?([0-9]{2}))$ ]]; then
    local zone="Z"
    if [[ "${BASH_REMATCH[3]}" != "UTC" ]]; then zone="${BASH_REMATCH[4]}:${BASH_REMATCH[5]}"; fi
    printf '%s' "${BASH_REMATCH[1]}T${BASH_REMATCH[2]}${zone}"
  fi
}
# END token_end_reading

# The service's answer about the token, as "<answer> <problem> <endsOn>",
# with "-" for nothing (deployTokens.check). The answer word comes from
# token_answer_word, the one classifier (#716); a Cloudflare token it
# accepts is then refused when Cloudflare itself says it has expired or been
# turned off, and, with an Account ID, when it cannot see that account's
# Pages projects. Without an Account ID that last check is not made: every
# deploy to Cloudflare from Plantoir needs one in Settings anyway (#668).
token_settings_check() {
  local target="$1" token="$2" account="${3:-}"
  local answer code body word status ends
  if [[ "$target" == "netlify" ]]; then
    answer="$(http_answer "$NETLIFY_TOKEN_CHECK_URL" "$token")"
    code="${answer##*$'\n'}"; body="${answer%$'\n'*}"
    word="$(token_answer_word "$code" "$body" "$NETLIFY_TOKEN_ACCEPTED" "$NETLIFY_TOKEN_REFUSED")"
    case "$word" in
      accepted) echo "accepted - -" ;;
      refused) echo "refused tokenRefused -" ;;
      *) echo "unheard - -" ;;
    esac
    return 0
  fi
  if [[ "$target" == "github" ]]; then
    # GitHub's answer names the account, not what the token may do: a save
    # asks that as well (github_token_cannot_deploy).
    word="$(github_token_check "$token")"
    ends="${word#accepted }"
    if [[ "$ends" == "none" ]]; then ends="-"; fi
    case "$word" in
      accepted*) echo "accepted - ${ends}" ;;
      refused) echo "refused tokenRefused -" ;;
      *) echo "unheard - -" ;;
    esac
    return 0
  fi
  answer="$(http_answer "$CLOUDFLARE_TOKEN_CHECK_URL" "$token")"
  code="${answer##*$'\n'}"; body="${answer%$'\n'*}"
  word="$(token_answer_word "$code" "$body" "$CLOUDFLARE_TOKEN_ACCEPTED" "$CLOUDFLARE_TOKEN_REFUSED")"
  if [[ "$word" == "refused" ]]; then echo "refused tokenRefused -"; return 0; fi
  if [[ "$word" != "accepted" ]]; then echo "unheard - -"; return 0; fi
  status="$(cloudflare_token_status_word "$body")"
  ends="$(cloudflare_token_end "$body")"
  case "$status" in
    expired) echo "refused tokenExpired ${ends:--}"; return 0 ;;
    disabled) echo "refused tokenDisabled ${ends:--}"; return 0 ;;
  esac
  if [[ -n "$account" ]]; then
    answer="$(http_answer "https://api.cloudflare.com/client/v4/accounts/${account}/pages/projects" "$token")"
    code="${answer##*$'\n'}"; body="${answer%$'\n'*}"
    case "$(token_answer_word "$code" "$body" "$CLOUDFLARE_TOKEN_ACCEPTED" "$CLOUDFLARE_TOKEN_REFUSED")" in
      accepted) ;;
      refused) echo "refused tokenCannotUseAccount ${ends:--}"; return 0 ;;
      *)
        # 404 is how Cloudflare answers an account the token does not name
        # (to be measured with a test token; a 403 is the other likely
        # answer, and both are read as "cannot use it" only when the body
        # is Cloudflare's own refusal).
        if [[ "$code" == "404" ]] && printf '%s' "$body" | grep -Eq "$CLOUDFLARE_TOKEN_REFUSED"; then
          echo "refused tokenCannotUseAccount ${ends:--}"
        else
          echo "unheard - -"
        fi
        return 0
        ;;
    esac
  fi
  echo "accepted - ${ends:--}"
}

# Can this token reach one class website deployed from this folder?
# Answers reachable, unreachable, unheard or unchecked
# (deployTokens.reachability). Netlify: GET /sites/{id} of the site the
# marker names. Cloudflare: GET the project the marker names in the account.
# "unreachable" is the service's own 401, 403 or 404, because that is what
# makes the next deploy create a NEW site at a new address and report success
# (deploy.py, where a 404 on the saved site starts "Creating a fresh Netlify
# site", and remake_pages_project_if_gone). A marker that cannot be read, or
# names its site in a shape no host gives, is unheard rather than passed over
# (review I2). "noSite" is a marker that names no site at all
# (marker_names_no_site, below), which every caller passes over. "unchecked"
# is a Cloudflare marker with no Account ID to look it up in; the caller
# decides what that means.
site_reachability() {
  local target="$1" token="$2" account="$3" marker="$4"
  local key url answer code body pattern
  if [[ "$target" == "netlify" ]]; then
    key="id"; pattern="$NETLIFY_TOKEN_REFUSED"
  elif [[ "$target" == "github" ]]; then
    key="owner"; pattern="$GITHUB_TOKEN_REFUSED"
  else
    key="name"; pattern="$CLOUDFLARE_TOKEN_REFUSED"
  fi
  # Top-level only: deploy.py and share_plan.py write the markers with
  # indent=2, and the app's own pretty-printing of a plans marker writes
  # `"name" : "…"`, so both spellings of the colon are read. A Netlify site
  # carries other "id"s further in, at a deeper indent.
  local value
  value="$(grep -E "^  \"${key}\"[ 	]*:[ 	]*\"[^\"]+\"" "$marker" 2>/dev/null | head -n 1 \
    | sed -E 's/^  "[a-z]+"[ 	]*:[ 	]*"([^"]+)".*$/\1/' || true)"
  if [[ -z "$value" ]] && marker_names_no_site "$marker" "$key"; then
    echo "noSite"
    return 0
  fi
  if [[ -z "$value" || ! "$value" =~ ^[A-Za-z0-9._-]+$ ]]; then
    echo "unheard"
    return 0
  fi
  if [[ "$target" == "github" ]]; then
    # A public repository answers anybody's token, so what is compared is the
    # account the token signs in as (githubPages.token.belongsTo).
    local signed_in_as
    answer="$(http_answer "$GITHUB_TOKEN_CHECK_URL" "$token")"
    code="${answer##*$'\n'}"; body="${answer%$'\n'*}"
    case "$(token_answer_word "$code" "$body" "$GITHUB_TOKEN_ACCEPTED" "$pattern")" in
      accepted) ;;
      refused) echo "unreachable"; return 0 ;;
      *) echo "unheard"; return 0 ;;
    esac
    signed_in_as="$(printf '%s' "$body" | grep -Eo '"login"[ 	]*:[ 	]*"[^"]*"' | head -n 1 | sed -E 's/.*"([^"]*)"$/\1/' || true)"
    if [[ "$(printf '%s' "$signed_in_as" | tr '[:upper:]' '[:lower:]')" == "$(printf '%s' "$value" | tr '[:upper:]' '[:lower:]')" ]]; then
      echo "reachable"
    else
      echo "unreachable"
    fi
    return 0
  fi
  if [[ "$target" == "netlify" ]]; then
    url="https://api.netlify.com/api/v1/sites/${value}"
  else
    [[ -n "$account" ]] || { echo "unchecked"; return 0; }
    url="https://api.cloudflare.com/client/v4/accounts/${account}/pages/projects/${value}"
  fi
  answer="$(http_answer "$url" "$token")"
  code="${answer##*$'\n'}"; body="${answer%$'\n'*}"
  case "$code" in
    2[0-9][0-9]) echo "reachable" ;;
    401|403|404)
      if printf '%s' "$body" | grep -Eq "$pattern"; then echo "unreachable"; else echo "unheard"; fi
      ;;
    *) echo "unheard" ;;
  esac
}

# Whether a marker names no site at all: it is a JSON object, and its top
# level carries no $2 (id for Netlify, name for Cloudflare), or carries an
# empty one. The fix review on #696 (N1) found the shape in use: the app
# writes a course's unit-plans marker holding only the teacher's choices
# (PlanSharing.writeChoices) before the share's question is answered, and a
# share that is cancelled or killed before share_plan.py's clean-up leaves it
# there. share_plan.py's own rule (forget_a_marker_that_never_shared) is that
# such a marker names no site, and deploy.py reads a section marker without
# an id or name as no site and makes one, so there is no website for a token
# to fail to reach. Before this, such a marker was unheard, and every
# Cloudflare Change Token… and every paste at a plans share was refused with
# "check that this computer is online", which no retry could change.
#
# Read with plutil, which ships with every macOS this runs on, because a
# shell cannot tell "not JSON" from "JSON without the key", and the first
# must stay unheard (review I2). A key that holds anything but a string
# (null, a number) is not this shape either, and stays unheard.
marker_names_no_site() {
  local marker="$1" key="$2" first kind
  first="$(LC_ALL=C tr -d ' \t\r\n' < "$marker" 2>/dev/null | head -c 1 || true)"
  [[ "$first" == "{" ]] || return 1
  /usr/bin/plutil -convert json -o /dev/null -- "$marker" >/dev/null 2>&1 || return 1
  if ! kind="$(/usr/bin/plutil -type "$key" -- "$marker" 2>/dev/null)"; then
    return 0
  fi
  [[ "$kind" == "string" ]] || return 1
  [[ -z "$(/usr/bin/plutil -extract "$key" raw -o - -- "$marker" 2>/dev/null || true)" ]]
}

# The markers of the class websites this folder has deployed to one
# destination, one path per line; with a course (and a section, or "plans"),
# only that deploy's own. A section's LIVE marker is `section<N>.json` and
# nothing else: a section cut loose for a new year keeps last year's as
# `section<N>.previous-<stamp>.json` (DeployCommand.releasedMarkerName,
# file-formats.json -> firstDeployMarkers), which no deploy reads, and a
# reference copy renames a plans marker the same way (review W1). A course
# whose folder name starts with a dot is being made, and the glob skips it.
#   Netlify: courses/<C>/.netlify_sites/section<N>.json, or, for a section
#     with none, the old place deploy.py still moves on the next deploy,
#     courses/<C>/.merged_output/section<N>/.netlify_site.json.
#   Cloudflare: courses/<C>/.cloudflare_sites/section<N>.json, and a
#     course's shared unit plans, courses/<C>/.cloudflare_sites/plans-<year>.json.
deployed_section_markers() {
  local target="$1" only_course="${2:-}" only_section="${3:-}"
  local marker name course section
  if [[ "$target" == "netlify" ]]; then
    for marker in courses/*/.netlify_sites/*.json; do
      [[ -f "$marker" ]] || continue
      name="${marker##*/}"
      [[ "$name" =~ ^section[0-9]+\.json$ ]] || continue
      if marker_is_wanted "$marker" "$only_course" "$only_section"; then printf '%s\n' "$marker"; fi
    done
    for marker in courses/*/.merged_output/section*/.netlify_site.json; do
      [[ -f "$marker" ]] || continue
      course="${marker#courses/}"; course="${course%%/*}"
      section="${marker%/.netlify_site.json}"; section="${section##*/section}"
      [[ "$section" =~ ^[0-9]+$ ]] || continue
      [[ ! -f "courses/${course}/.netlify_sites/section${section}.json" ]] || continue
      if marker_is_wanted "$marker" "$only_course" "$only_section"; then printf '%s\n' "$marker"; fi
    done
    return 0
  fi
  if [[ "$target" == "github" ]]; then
    for marker in courses/*/.github_sites/*.json; do
      [[ -f "$marker" ]] || continue
      [[ "${marker##*/}" =~ ^section[0-9]+\.json$ ]] || continue
      if marker_is_wanted "$marker" "$only_course" "$only_section"; then printf '%s\n' "$marker"; fi
    done
    return 0
  fi
  for marker in courses/*/.cloudflare_sites/*.json; do
    [[ -f "$marker" ]] || continue
    name="${marker##*/}"
    [[ "$name" =~ ^section[0-9]+\.json$ || "$name" =~ ^plans-[0-9]{4}\.json$ ]] || continue
    if marker_is_wanted "$marker" "$only_course" "$only_section"; then printf '%s\n' "$marker"; fi
  done
}

# "COURSE/SECTION" (or "COURSE/plans-<year>") for a marker's path.
marker_place() {
  local path="$1" course name
  course="${path#courses/}"; course="${course%%/*}"
  if [[ "$path" == */.netlify_site.json ]]; then
    name="${path%/.netlify_site.json}"; name="${name##*/section}"
    printf '%s/%s' "$course" "$name"
    return 0
  fi
  name="${path##*/}"; name="${name%.json}"
  if [[ "$name" == section* ]]; then name="${name#section}"; fi
  printf '%s/%s' "$course" "$name"
}

# Whether a marker belongs to the deploy asked about: every marker when no
# course is given; else that course's, and that section's (or, for
# "plans", the course's plans markers).
marker_is_wanted() {
  local marker="$1" only_course="$2" only_section="$3" place
  [[ -n "$only_course" ]] || return 0
  place="$(marker_place "$marker")"
  if [[ "$only_section" == "plans" ]]; then
    [[ "$place" == "${only_course}/plans-"* ]]
    return
  fi
  [[ "$place" == "${only_course}/${only_section}" ]]
}

# A token pasted at a deploy, tried against that deploy's own website(s)
# before it is saved (#696, review MUST 1). Prints nothing and returns 0 when
# it may be saved; prints the two lines and exits 1 when not.
check_the_pasted_token_for_this_deploy() {
  local target="$1" token="$2" account="$3" service marker reach
  if [[ "$target" == "netlify" ]]; then service="Netlify"; elif [[ "$target" == "github" ]]; then service="GitHub"; else service="Cloudflare"; fi
  local only="${SECTION_NUM}"
  if [[ "$PLANS_MODE" == "true" ]]; then only="plans"; fi
  while IFS= read -r marker; do
    [[ -n "$marker" ]] || continue
    reach="$(site_reachability "$target" "$token" "$account" "$marker")"
    case "$reach" in
      unreachable) say_token_not_saved tokenCannotReachSite "$service"; exit 1 ;;
      unheard|unchecked) say_token_not_saved siteNotChecked "$service"; exit 1 ;;
    esac
  done < <(deployed_section_markers "$target" "$COURSE_CODE" "$only")
}

# Whether this deploy has any website of its own to try a pasted token on.
this_deploy_has_a_marker() {
  local only="${SECTION_NUM}"
  if [[ "$PLANS_MODE" == "true" ]]; then only="plans"; fi
  [[ -n "$(deployed_section_markers "$1" "$COURSE_CODE" "$only")" ]]
}

token_mode_answer() {
  # $1 saved, $2 answer, $3 problem or -, $4 endsOn or -, $5 unreachable list,
  # $6 the list that gave no usable answer (#925)
  local problem="null" ends="null"
  [[ "${3:--}" == "-" ]] || problem="\"$3\""
  [[ "${4:--}" == "-" ]] || ends="\"$4\""
  printf '{"saved":%s,"answer":"%s","endsOn":%s,"problem":%s,"unreachable":[%s],"unchecked":[%s]}\n' \
    "$1" "$2" "$ends" "$problem" "${5:-}" "${6:-}"
}

# The one question token mode asks, on a terminal only (a piped token is
# read whole, below). Guarded at its own top and called directly, never in a
# $( ), so under --non-interactive the refusal reaches the screen and its
# exit 3 is the script's (#1034). The answer is left in
# TOKEN_TYPED_ON_THE_TERMINAL, which the caller takes and clears.
ask_for_the_token_on_the_terminal() {
  assert_can_ask settingsToken "Paste the token" "Save the token with Change Token… in Plantoir ▸ Settings ▸ Deploying."
  read -rsp "Paste the token: " TOKEN_TYPED_ON_THE_TERMINAL; echo >&2
}

# Try to decode the XOR+base64 obfuscated token using the per-user key file
read_legacy_token_xor() {
  [[ -f "$TOKENS_FILE" && -f "$KEY_FILE" ]] || return 1
  python3 - "$TOKENS_FILE" "$KEY_FILE" <<'PY'
import sys, json, base64, pathlib
tokens_path = pathlib.Path(sys.argv[1])
key_path    = pathlib.Path(sys.argv[2])
try:
    data = json.loads(tokens_path.read_text(encoding="utf-8"))
    entry = (data.get("tokens") or {}).get("netlify") or {}
    obf = entry.get("obf")
    if not obf:
        sys.exit(2)
    key = key_path.read_bytes()
    raw = base64.b64decode(obf)
    plain = bytes(b ^ key[i % len(key)] for i, b in enumerate(raw)).decode("utf-8")
    print(plain, end="")
except Exception:
    sys.exit(1)
PY
}

# Simple/older formats: pick any value under a key that mentions netlify/token
read_legacy_token_plain() {
  [[ -f "$TOKENS_FILE" ]] || return 1
  local line
  line="$(grep -Eoi '"[^"]*netlify[^"]*"[[:space:]]*:[[:space:]]*"[^"]+"' "$TOKENS_FILE" | head -n1 || true)"
  if [[ -z "$line" ]]; then
    line="$(grep -Eo '"(NETLIFY_AUTH_TOKEN|netlify_token|token)"[[:space:]]*:[[:space:]]*"[^"]+"' "$TOKENS_FILE" | head -n1 || true)"
  fi
  [[ -n "$line" ]] || return 1
  echo "$line" | sed -E 's/.*:[[:space:]]*"([^"]*)".*/\1/'
}

# The token a folder's old tokens file still holds, or nothing (#926): the
# one the next deploy to Netlify moves into the store and deploys with.
old_tokens_file_token() {
  local found
  found="$(read_legacy_token_xor || true)"
  if [[ -z "$found" ]]; then found="$(read_legacy_token_plain || true)"; fi
  printf '%s' "$found"
}

run_token_mode() {
  local action="" target="" account="" use_anyway="false"
  # Token mode is dispatched before the deploy's own flags are read, so it
  # reads --non-interactive itself: the paste question on a terminal then
  # refuses rather than waiting (#1034). status, remove and a piped token ask
  # nothing, and the flag changes nothing for them.
  NON_INTERACTIVE="false"
  while [[ $# -gt 0 ]]; do
    case "$1" in
      --non-interactive) NON_INTERACTIVE="true" ;;
      saved|status|save|remove) [[ -z "$action" ]] || { echo "❌ --token takes one of saved, status, save or remove."; exit 1; }; action="$1" ;;
      --target) [[ $# -ge 2 ]] || { echo "❌ Missing value for --target"; exit 1; }; target="$(printf '%s' "$2" | tr '[:upper:]' '[:lower:]')"; shift ;;
      --target=*) target="$(printf '%s' "${1#*=}" | tr '[:upper:]' '[:lower:]')" ;;
      --account) [[ $# -ge 2 ]] || { echo "❌ Missing value for --account"; exit 1; }; account="$2"; shift ;;
      --account=*) account="${1#*=}" ;;
      --use-anyway) use_anyway="true" ;;
      *) echo "❌ Unknown option for --token: $1"; exit 1 ;;
    esac
    shift
  done
  if [[ -z "$action" ]]; then echo "❌ --token takes one of saved, status, save or remove."; exit 1; fi
  if [[ "$target" != "netlify" && "$target" != "cloudflare" && "$target" != "github" ]]; then
    echo "❌ --token needs --target netlify, --target cloudflare or --target github."
    exit 1
  fi
  if [[ "$_DEPLOY_HOST_OS" != "mac" ]]; then
    echo "❌ This script targets macOS. On Windows, use: .\\deploy.ps1"
    exit 1
  fi
  account="$(printf '%s' "$account" | tr -d '[:space:]' | tr '[:upper:]' '[:lower:]')"
  # An Account ID that is not 32 letters and digits cannot name an account.
  # A Cloudflare SAVE refuses it, rather than saving the token unchecked
  # against the account and its projects (review I2); the status check makes
  # the checks it can without it, as Settings already says the ID is wrong.
  local account_is_whole="true"
  if [[ -n "$account" && ! "$account" =~ ^[0-9a-f]{32}$ ]]; then
    account=""
    account_is_whole="false"
  fi

  local saved_token="" checked answer problem ends
  if [[ "$action" == "remove" ]]; then
    if [[ "$target" == "netlify" ]]; then
      delete_token_keychain
      prune_legacy_netlify_entry
    elif [[ "$target" == "github" ]]; then
      delete_github_token_keychain
    else
      # The account entry is left alone: the Account ID belongs to Settings
      # since #457, and the next deploy saves it again from there anyway.
      delete_cf_token_keychain
    fi
    token_mode_answer false notSaved - - ""
    exit 0
  fi

  # Whether there is a token, with no network (#1129): what the app greys
  # Deploy by. A folder's old tokens file counts, as the next deploy uses it.
  if [[ "$action" == "saved" ]]; then
    answer="$(token_store_answer "$target")"
    if [[ "$answer" == "notSaved" && "$target" == "netlify" && -n "$(old_tokens_file_token)" ]]; then
      answer="saved"
    fi
    case "$answer" in
      saved) token_mode_answer true notChecked - - "" ;;
      notSaved) token_mode_answer false notSaved - - "" ;;
      *) token_mode_answer false unheard - - "" ;;
    esac
    exit 0
  fi

  if [[ "$action" == "status" ]]; then
    if [[ "$target" == "netlify" ]]; then saved_token="$(get_token_keychain)"; elif [[ "$target" == "github" ]]; then saved_token="$(get_github_token_keychain)"; else saved_token="$(get_cf_token_keychain)"; fi
    # A folder with only the old tokens file: the next deploy uses that
    # token, unless Netlify refuses it, and then there is none (#926).
    local from_the_old_file="false"
    if [[ -z "$saved_token" && "$target" == "netlify" ]]; then
      saved_token="$(old_tokens_file_token)"
      from_the_old_file="true"
    fi
    if [[ -z "$saved_token" ]]; then
      # A store that is locked or did not answer is not an empty one (#1129):
      # no line at all, which the app reads as "could not check just now".
      if [[ "$(token_store_answer "$target")" != "notSaved" ]]; then exit 1; fi
      token_mode_answer false notSaved - - ""
      exit 0
    fi
    checked="$(token_settings_check "$target" "$saved_token" "$account")"
    saved_token=""
    read -r answer problem ends <<<"$checked"
    if [[ "$from_the_old_file" == "true" && "$answer" == "refused" ]]; then
      token_mode_answer false notSaved - - ""
      exit 0
    fi
    # Never cleared from here, refused or not: Settings shows it refused and
    # leaves the change to the teacher.
    token_mode_answer true "$answer" "$problem" "$ends" ""
    exit 0
  fi

  # save
  local pasted=""
  if [[ "$target" == "cloudflare" && "$account_is_whole" == "false" ]]; then
    token_mode_answer false notSent accountNotValid - ""
    exit 0
  fi
  if [[ -t 0 ]]; then
    ask_for_the_token_on_the_terminal
    pasted="$TOKEN_TYPED_ON_THE_TERMINAL"
    TOKEN_TYPED_ON_THE_TERMINAL=""
  else
    # All of it, so a paste with a line break inside is refused by the
    # paste rule rather than cut at the break.
    pasted="$(cat)"
  fi
  if ! tidy_pasted_token "$pasted"; then
    pasted=""
    token_mode_answer false notSent "$TOKEN_PASTE_PROBLEM" - ""
    exit 0
  fi
  pasted="$TIDIED_TOKEN"
  TIDIED_TOKEN=""
  checked="$(token_settings_check "$target" "$pasted" "$account")"
  read -r answer problem ends <<<"$checked"
  if [[ "$answer" != "accepted" ]]; then
    pasted=""
    token_mode_answer false "$answer" "$problem" "$ends" ""
    exit 0
  fi

  # A GitHub token that may not make a website is said here, not when a
  # deploy stops (#1275).
  if [[ "$target" == "github" ]] && github_token_cannot_deploy "$pasted"; then
    pasted=""
    token_mode_answer false refused tokenCannotDoThis "$ends" ""
    exit 0
  fi

  # The second ruling on #696 (Russell, 2026-11-13): a token that cannot
  # reach this folder's existing class websites is not saved until the
  # teacher says so, because the next deploy would make each one again at a
  # new address and call it a success.
  if [[ "$use_anyway" != "true" ]]; then
    local marker reach unreachable="" unchecked=""
    while IFS= read -r marker; do
      [[ -n "$marker" ]] || continue
      reach="$(site_reachability "$target" "$pasted" "$account" "$marker")"
      # "unchecked" (a Cloudflare project with no Account ID to look it up
      # in) does not stop the save: every deploy to Cloudflare from Plantoir
      # refuses without an Account ID (#668), and the field saying so is
      # just above the token (deployTokens.rejected).
      if [[ "$reach" == "unreachable" ]]; then
        if [[ -n "$unreachable" ]]; then unreachable="${unreachable},"; fi
        unreachable="${unreachable}\"$(marker_place "$marker")\""
      elif [[ "$reach" == "unheard" ]]; then
        if [[ -n "$unchecked" ]]; then unchecked="${unchecked},"; fi
        unchecked="${unchecked}\"$(marker_place "$marker")\""
      fi
    done < <(deployed_section_markers "$target")
    if [[ -n "$unreachable" ]]; then
      pasted=""
      token_mode_answer false accepted tokenCannotReachSites "$ends" "$unreachable"
      exit 0
    fi
    if [[ -n "$unchecked" ]]; then
      pasted=""
      token_mode_answer false unheard sitesNotChecked - "" "$unchecked"
      exit 0
    fi
  fi

  if [[ "$target" == "netlify" ]]; then
    if ! set_token_keychain "$pasted"; then pasted=""; token_mode_answer false accepted couldNotSave "$ends" ""; exit 0; fi
  elif [[ "$target" == "github" ]]; then
    if ! set_github_token_keychain "$pasted"; then pasted=""; token_mode_answer false accepted couldNotSave "$ends" ""; exit 0; fi
  else
    if ! set_cf_token_keychain "$pasted"; then pasted=""; token_mode_answer false accepted couldNotSave "$ends" ""; exit 0; fi
  fi
  pasted=""
  token_mode_answer true accepted - "$ends" ""
  exit 0
}

# The saved Netlify token, from the store or the old tokens file, could not be
# checked: the deploy stops and the token stays (#716, #923).
say_netlify_was_not_reached() {
  echo "❌ Plantoir could not reach Netlify to check the saved token, so this section was not deployed there."
  echo "   The token is still saved. Check that this computer is online, then try again in a few minutes."
}

# What a deploy says when it does not save a token it was just given (#696):
# two lines, the first ending "saved as your token", which the app's
# FailureExplainer lifts and joins as it does #695's refusal. The words are
# contracts/shared-rules.json -> deployTokens.deployTimeRefusals, and
# scripts/test_deploy_tokens.py runs this function for every key.
# BEGIN token_not_saved_lines
say_token_not_saved() {
  local key="${1:-}" service="${2:-}"
  case "$key" in
    tokenEmpty)
      echo "❌ Nothing was pasted, so nothing was saved as your token."
      echo "   Copy the token from ${service}'s page, then deploy again and paste it."
      ;;
    tokenHasSpaces)
      echo "❌ What was pasted has a space or a line break inside it, so it was not saved as your token."
      echo "   Copy the token again from ${service}'s page, and paste only the token itself."
      ;;
    tokenNotPlainText)
      echo "❌ What was pasted has a character no token has, such as a curly quote, so it was not saved as your token."
      echo "   Copy the token again from ${service}'s page, and paste only the token itself."
      ;;
    tokenCannotReachSite)
      echo "❌ That token cannot reach this section's existing ${service} website, so it was not saved as your token."
      echo "   It may belong to another ${service} account: paste one from the account this section was deployed with. If the website was deleted on purpose, save the token with Change Token… in Plantoir ▸ Settings ▸ Deploying."
      ;;
    tokenNotChecked)
      echo "❌ Plantoir could not reach ${service} to check that token, so it was not saved as your token."
      echo "   Check that this computer is online, then try again in a few minutes."
      ;;
    couldNotSave)
      echo "❌ ${service} accepted that token, but it could not be saved as your token."
      echo "   Restart the Mac, then deploy again and paste it."
      ;;
    siteNotChecked)
      echo "❌ Plantoir could not reach ${service} to check that token against this section's website, so it was not saved as your token."
      echo "   Check that this computer is online, then try again in a few minutes."
      ;;
  esac
}
# END token_not_saved_lines

# The end date of the Cloudflare or GitHub token a deploy is using, for the app to
# keep and show (#696, first ruling: the course's Deploy screen warns when it
# is under 30 days away). One machinery line, which both apps keep out of the
# console: `PLANTOIR_TOKEN_ENDS: cloudflare <date-time>` (or github, #1275), or `none` for a
# token with no end date. Nothing at all when the date was not read, so a
# dropped connection never erases a date the app already has. Never the
# token. Netlify's answers carry no end date, so nothing is said for it.
#
# $1 is what the token's own check already read ("none", a date, or empty):
# the saved token's check (TOKEN_CHECK_SAYS_THE_END) or the paste's
# (validate_cf_token's PASTED_TOKEN_ENDS). No request of its own (review M4),
# so a test that stubs those checks reaches no host through this either
# (review W4). $2 is the service, cloudflare unless it is given.
say_token_end() {
  local ends="${1:-}"
  [[ -n "$ends" ]] || return 0
  echo "PLANTOIR_TOKEN_ENDS: ${2:-cloudflare} ${ends}"
}

# >>> NAME THE QUESTION >>>
# Run by the app (PLANTOIR_RUN_BY_APP=1), every question is NAMED on one line
# before it is asked, so the app never has to guess from its words which one
# it is (#1019). $1 is the id, then its facts as name and value pairs.
# Run by hand in Terminal it prints nothing.
# contracts/app-rules.json -> scriptQuestions. The three launchers carry this
# function word for word; scripts/test_script_questions.py holds them equal.
name_the_question() {
  [[ "${PLANTOIR_RUN_BY_APP:-}" == "1" ]] || return 0
  local id="$1" facts="" value backslash='\' quote='"'
  shift
  while [[ $# -ge 2 ]]; do
    value="$(printf '%s' "$2" | tr -d '[:cntrl:]')"
    value="${value//"$backslash"/$backslash$backslash}"
    value="${value//"$quote"/$backslash$quote}"
    [[ -z "$facts" ]] || facts="$facts, "
    facts="$facts\"$1\": \"$value\""
    shift 2
  done
  printf 'PLANTOIR_QUESTION: %s {%s}\n' "$id" "$facts"
}
# <<< NAME THE QUESTION <<<

# Called immediately before every question this script asks: $1 its id in
# contracts/app-rules.json -> scriptQuestions, $2 the question, $3 what to do
# instead (empty when nothing in Plantoir would), then the question's facts as
# name and value pairs. Under --non-interactive there is nobody to answer it —
# the publish was set to happen on its own, at half six, with the app closed —
# so it REFUSES and says which question it could not ask, rather than waiting
# for an answer that will never come or quietly taking a default.
#
# Exit code 3 means that and nothing else, matching deploy.py's
# NEEDS_AN_ANSWER. Every other exit in this script is 0 or 1.
#
# Run by the app, the question is named first, and one the app has no sheet
# for stops there with the same status: it can never sit waiting (#1019).
assert_can_ask() {
  local id="$1" question="$2" instead="$3"
  shift 3
  name_the_question "$id" "$@"
  if [[ "$NON_INTERACTIVE" != "true" ]]; then
    if [[ "${PLANTOIR_RUN_BY_APP:-}" == "1" ]]; then
      case "$id" in
        courseCodeZero|settingsToken) exit 3 ;;
      esac
    fi
    return 0
  fi
  echo ""
  echo "This deploy was set to happen on its own, so nobody is here to answer:"
  echo "   $question"
  if [[ -n "$instead" ]]; then echo " $instead"; fi
  echo " Nothing was deployed."
  exit 3
}

# Called immediately before each question about an account or a token. A
# deploy the app started is never stopped part-way to ask for one (#1129):
# they are added in Settings only, so it stops and says where. $1 is what is
# missing. contracts/shared-rules.json -> deployTokens.partWay.
assert_not_kept_in_settings() {
  [[ "$ACCOUNTS_FROM_SETTINGS" == "true" ]] || return 0
  echo ""
  echo "❌ Plantoir needs your $1 to deploy."
  echo "   Add it in Settings."
  exit 1
}

# >>> TOKEN MODE DISPATCH >>>
if [[ "${1:-}" == "--token" ]]; then
  shift
  run_token_mode "$@"
fi
# <<< TOKEN MODE DISPATCH <<<


if [[ $# -lt 2 ]]; then usage; exit 1; fi

COURSE_CODE="$1"; shift
# `deploy.sh <CODE> --plans …` shares the course's unit plans (#709) rather
# than deploying a section: --plans takes the section number's place, and
# every step below that is about a section's built site is skipped in this
# mode (PLANS_MODE). Everything else - the reference-course refusal, the
# Cloudflare token and account, the website builder - is the same code.
PLANS_MODE="false"
if [[ "$1" == "--plans" ]]; then
  PLANS_MODE="true"
  SECTION_NUM=""
  shift
else
  SECTION_NUM="$1"; shift
fi

# A course code may not begin with a dot, and the refusal is here rather than
# in a comment claiming it cannot happen. Plantoir builds a reference course
# under a HIDDEN folder inside courses/ and renames it into place as the last
# act; handed that hidden name, this script used to treat it as an ordinary
# course — the uppercased name still resolves on a case-insensitive volume —
# and during the copy there is no marker yet to refuse it. The app can never
# pass such a name, but a person or another program can type one.
if [[ "$COURSE_CODE" == .* ]]; then
  echo ""
  echo "❌ A course code cannot begin with a dot."
  echo "   Choose one of your courses — the codes in Plantoir's sidebar."
  echo ""
  exit 1
fi

# Normalize course code to uppercase
COURSE_CODE="$(printf '%s' "$COURSE_CODE" | tr '[:lower:]' '[:upper:]')"

# --non-interactive is looked for HERE, before the flag loop below, because the
# first question this script asks — the 'Open' course-code guard — comes before
# that loop. deploy.ps1 needs no such pre-scan: it parses its flags first and
# asks afterwards. The loop below also accepts the flag, so it is not reported
# as an unknown option; this pre-scan only makes it visible early.
NON_INTERACTIVE="false"
ACCOUNTS_FROM_SETTINGS="false"
for _early_arg in "$@"; do
  if [[ "$_early_arg" == "--non-interactive" ]]; then NON_INTERACTIVE="true"; fi
done

# assert_can_ask is defined above the --token dispatch, which asks a
# question of its own (#1034).

# Friendly guard: 'Open' course code ended with zero. A course of that very
# code is taken as typed: nothing is asked about it (#1019, S3).
if [[ "$COURSE_CODE" =~ ^[A-Z]{3}[0-9]0$ && ! -d "courses/$COURSE_CODE" ]]; then
  SUGGESTED="${COURSE_CODE%0}O"
  echo ""
  echo " It looks like you entered '${COURSE_CODE}' (ends with zero)."
  echo " Ontario 'Open' level course codes end with the LETTER 'O' (oh)."
  if [[ -f "courses/$SUGGESTED/course_config.json" ]]; then
    echo " I see setup data for '$SUGGESTED' on disk."
  fi
  assert_can_ask courseCodeZero "Fix course code to '$SUGGESTED'? [Y/n]" "" course "$COURSE_CODE" suggested "$SUGGESTED"
  read -rp " Fix course code to '$SUGGESTED'? [Y/n]: " _ans
  _ans="${_ans:-Y}"
  if [[ "$_ans" =~ ^[Yy]$ ]]; then
    COURSE_CODE="$SUGGESTED"
    echo "✅ Using corrected course code: $COURSE_CODE"
  else
    echo "ℹ️ Continuing with: $COURSE_CODE"
  fi
  echo ""
fi

# ---------- A course kept for reference is never deployed ----------
#
# HERE, before the flag loop, and that placement is the whole point: the
# --to-folder branch further down does its work with rsync on the HOST and
# exits 0 before the container is ever started, so `deploy.py`'s own refusal
# never runs on that path. A guard written only in the shared Python would
# leave the folder destination wide open — the same shape as the live-reload
# defect of 2026-09-05, which is why verify.sh greps this file AND deploy.ps1
# for it.
#
# PLAIN SHELL, with no host python3. Everything above this point, and the whole
# folder publish, needs no interpreter on the host, and this product's first-run
# promise is "no Homebrew, no admin rights" — adding one here would make a
# folder publish fail on a Mac with no Command Line Tools.
#
# FAILS CLOSED. A settings file that is there and cannot be read refuses and
# says so. A settings file that is ABSENT is not this check's business: the
# course-folder check further down says that in its own words.
#
# The sentence is a constant so a test can compare it with
# contracts/shared-rules.json -> referenceCourses.refusal.sentence; the
# launcher cannot read the contract here, because this runs before
# BUILD_CONTEXT is resolved and, under --image, it is never resolved at all.
REFERENCE_COURSE_REFUSAL="is kept for reference, so it is never deployed. Deploy the course you are teaching instead."
_course_config="courses/${COURSE_CODE}/course_config.json"
if [[ -f "$_course_config" ]]; then
  if ! _config_text="$(cat "$_course_config" 2>/dev/null)"; then
    echo "❌ Plantoir could not read ${COURSE_CODE}’s settings, so it could not tell whether the course is kept for reference. Nothing was deployed. Open Course Settings and check them."
    exit 1
  fi
  # ONE LINE, because `grep` works a line at a time and `[[:space:]]` cannot
  # span a newline. Without the `tr` a config whose key and colon sit on
  # different lines walked straight past this check — while the shared Python
  # called it a reference course — and the folder publish, which never enters
  # the container, went through at exit 0 saying "Published: 1 file(s)
  # updated." Found by review, 2026-09-20. PowerShell's own `-match` uses .NET
  # regex, where `\s` already matches a newline, so flattening here is also
  # what makes the two launchers agree.
  _flat_config="$(printf '%s' "$_config_text" | tr '\n' ' ')"
  # `"kept_for_reference": true`, in any case, unquoted. A real JSON false and
  # a missing key read as an ordinary course; EVERY OTHER spelling — the
  # string "true", the number 1, a key written with \u escapes — is refused
  # just above as "cannot tell", because the app reads a real JSON boolean and
  # nothing else, so it would treat those as ordinary and this is the only
  # place that stops them. The table of inputs all FOUR readers (this
  # launcher, deploy.ps1, the shared Python and the app) must agree on is
  # contracts/shared-rules.json -> referenceCourses.markerAgreement.
  #
  # "Nothing was deployed." — a site is DEPLOYED and a page is PUBLISHED
  # (Russell, 2026-09-20; every line uses each word only in its own sense,
  # 2026-10-03, #443). The sentence is asserted by two shared Python tests and
  # a contract case, so Windows' deploy.ps1 is red on it until it matches
  # (#441) — contracts/shared-rules.json -> whyTheLaunchersStillSayPublished.
  _reference_code="$COURSE_CODE"
  # A marker that is THERE with a value that is neither true nor false — `1`,
  # `"true"`, a key written with \u escapes. Somebody plainly meant it, and
  # the app reads a real JSON boolean and nothing else, so it would treat this
  # course as ordinary and deploy it. Refused as "cannot tell": it publishes
  # nothing and freezes nothing, which is the only direction that is safe
  # both ways. `"[^"]*ept_for_reference"` catches the escaped spellings and
  # cannot match an ordinary key.
  # An object KEY written with a \u escape, whatever the key is. A key escaped
  # ALL the way through is decoded by the app — which freezes and locks the
  # course — while a text reader like this one sees nothing at all, and the
  # folder publish below never enters the container. Measured: it deployed.
  # Every key Plantoir and the shared Python write is plain ASCII, so an
  # escaped key is never ours.
  #
  # KEYS ONLY. `json.dump` escapes non-ASCII in VALUES by default, so a course
  # name with an accent and every emoji setting carry \uXXXX legitimately. The
  # `[{,]` anchor is what tells a key from a value.
  _escaped_key='[{,][[:space:]]*"[^"]*\\u[0-9a-fA-F][0-9a-fA-F][0-9a-fA-F][0-9a-fA-F][^"]*"[[:space:]]*:'
  if printf '%s' "$_flat_config" | grep -Eq "$_escaped_key" \
     || { printf '%s' "$_flat_config" | grep -Eq '"[^"]*ept_for_reference"' \
       && ! printf '%s' "$_flat_config" | grep -Eq '"[^"]*ept_for_reference"[[:space:]]*:[[:space:]]*[Tt][Rr][Uu][Ee]' \
       && ! printf '%s' "$_flat_config" | grep -Eq '"[^"]*ept_for_reference"[[:space:]]*:[[:space:]]*[Ff][Aa][Ll][Ss][Ee]'; }; then
    echo ""
    echo "❌ Plantoir cannot tell whether ${COURSE_CODE} is kept for reference —"
    echo "   its settings say something other than true or false. Nothing was deployed."
    echo ""
    exit 1
  fi
  if printf '%s' "$_flat_config" | grep -Eq '"[^"]*ept_for_reference"[[:space:]]*:[[:space:]]*[Tt][Rr][Uu][Ee]'; then
    # The code a TEACHER reads, which for a reference course is deliberately
    # not the folder name. Falls back to the folder when there is none.
    #
    # `|| true` is load-bearing under `set -euo pipefail`: `grep -Eo` exits 1
    # when a config carries the marker and no course_code, `pipefail`
    # propagates it, and the script then died on this very assignment BEFORE
    # saying anything at all — exit 1 with no output. The whole design of "no
    # fourth exit code, matched on OUTPUT" rests on the sentence being
    # printed, so a silent exit here sends a scheduled deploy back to the
    # generic "did not finish" this was written to replace.
    _recorded_code="$(printf '%s' "$_flat_config" \
      | grep -Eo '"course_code"[[:space:]]*:[[:space:]]*"[^"]*"' \
      | head -n 1 | sed -E 's/.*"([^"]*)"[[:space:]]*$/\1/' || true)"
    if [[ -n "$_recorded_code" ]]; then _reference_code="$_recorded_code"; fi
    echo ""
    echo "❌ ${_reference_code} ${REFERENCE_COURSE_REFUSAL}"
    echo ""
    exit 1
  fi
fi

# Parse flags
# Every flag as typed, kept for the legs of a course with more than one
# destination (below), which run this script again once per destination.
DEPLOY_FLAGS_AS_GIVEN=("$@")
DIAGNOSE=""
TEAM_SLUG=""
RESET_TOKEN="false"
TO_FOLDER=""
# --keep-replaced-in <dir> (#1071 D1): a folder deploy keeps there every file
# it replaces or removes, so Undo Deploy can put the folder back. Only the app
# passes it (a hidden place it owns); never a default, so a deploy typed in
# Terminal keeps nothing and leaves nothing behind.
KEEP_REPLACED_IN=""
# #1071 D4c, Plantoir's own use: a folder holding the one page an Undo of
# a section's first deploy stands in for the class site. deploy.py uploads
# it to the section's recorded website and nothing is built or recorded.
ONE_PAGE=""
# #669, Plantoir's own use: Undo and Redo of a GitHub Pages deploy send the
# version kept in --keep-replaced-in again, while the website still shows the
# version given with --replacing. Nothing is built.
PUT_BACK_VERSION=""
REPLACING_VERSION=""
# --report-preflight-changes <file> (#1097), Plantoir's own use: a rebuild this
# deploy makes, here or in deploy.py, writes nothing inside the course and
# writes what it would have changed to that file (preview.sh's flag, passed
# on), so the app makes it part of the deploy's one step. A deploy typed in
# Terminal passes none, and its rebuild writes in the course as before.
REPORT_PREFLIGHT_CHANGES=""
TARGET="netlify"
# Whether --target was typed. Without it, and without --to-folder, the
# destination comes from the course's own settings (#668, below).
TARGET_WAS_GIVEN="false"
ACCOUNT_ARG=""
# Sharing unit plans (#709): every one of these is refused without --plans.
PLAN_PROTECT="false"
PLAN_REMOVE_PASSWORD="false"
PLAN_CHANGE_PASSWORD="false"
PLAN_PASSWORD_ONLY="false"
PLAN_KEYS_OPENLY="false"
PLAN_CRED_ASKED_NOW="false"
PLAN_CRED_TO_SAVE=""
PLAN_ANSWER_KEYS="false"
PLAN_STOP="false"
PLAN_PUT_BACK="false"
PLAN_CANCELLED="false"
PLAN_DO_NOT_WAIT="false"
PLAN_YEAR=""
PLAN_FLAG_SEEN=""
while [[ $# -gt 0 ]]; do
  case "$1" in
    --protect) PLAN_PROTECT="true"; PLAN_FLAG_SEEN="${PLAN_FLAG_SEEN:-$1}" ;;
    --remove-password) PLAN_REMOVE_PASSWORD="true"; PLAN_FLAG_SEEN="${PLAN_FLAG_SEEN:-$1}" ;;
    --change-password) PLAN_CHANGE_PASSWORD="true"; PLAN_FLAG_SEEN="${PLAN_FLAG_SEEN:-$1}" ;;
    --password-only) PLAN_PASSWORD_ONLY="true"; PLAN_FLAG_SEEN="${PLAN_FLAG_SEEN:-$1}" ;;
    --include-answer-keys) PLAN_ANSWER_KEYS="true"; PLAN_FLAG_SEEN="${PLAN_FLAG_SEEN:-$1}" ;;
    --send-answer-keys-openly) PLAN_KEYS_OPENLY="true"; PLAN_FLAG_SEEN="${PLAN_FLAG_SEEN:-$1}" ;;
    --stop-sharing) PLAN_STOP="true"; PLAN_FLAG_SEEN="${PLAN_FLAG_SEEN:-$1}" ;;
    --put-back) PLAN_PUT_BACK="true"; PLAN_FLAG_SEEN="${PLAN_FLAG_SEEN:-$1}" ;;
    --cancelled) PLAN_CANCELLED="true"; PLAN_FLAG_SEEN="${PLAN_FLAG_SEEN:-$1}" ;;
    --do-not-wait) PLAN_DO_NOT_WAIT="true"; PLAN_FLAG_SEEN="${PLAN_FLAG_SEEN:-$1}" ;;
    --year)
      if [[ $# -lt 2 ]]; then echo "❌ Missing value for $1"; echo; usage; exit 1; fi
      PLAN_YEAR="$2"; PLAN_FLAG_SEEN="${PLAN_FLAG_SEEN:---year}"; shift ;;
    --year=*)
      PLAN_YEAR="${1#*=}"; PLAN_FLAG_SEEN="${PLAN_FLAG_SEEN:---year}" ;;
    --plans)
      echo "❌ --plans goes straight after the course code, in place of the section number."; exit 1 ;;
    --target)
      if [[ $# -lt 2 ]]; then echo "❌ Missing value for $1"; echo; usage; exit 1; fi
      TARGET_WAS_GIVEN="true"
      TARGET="$(printf '%s' "$2" | tr '[:upper:]' '[:lower:]')"; shift ;;
    --target=*)
      TARGET_WAS_GIVEN="true"
      TARGET="$(printf '%s' "${1#*=}" | tr '[:upper:]' '[:lower:]')" ;;
    --account)
      if [[ $# -lt 2 ]]; then echo "❌ Missing value for $1"; echo; usage; exit 1; fi
      ACCOUNT_ARG="$2"; shift ;;
    --account=*)
      ACCOUNT_ARG="${1#*=}" ;;
    --to-folder)
      if [[ $# -lt 2 ]]; then echo "❌ Missing value for $1"; echo; usage; exit 1; fi
      TO_FOLDER="$2"; shift ;;
    --to-folder=*)
      TO_FOLDER="${1#*=}" ;;
    --keep-replaced-in)
      if [[ $# -lt 2 ]]; then echo "❌ Missing value for $1"; echo; usage; exit 1; fi
      KEEP_REPLACED_IN="$2"; shift ;;
    --keep-replaced-in=*)
      KEEP_REPLACED_IN="${1#*=}" ;;
    --one-page)
      if [[ $# -lt 2 ]]; then echo "❌ Missing value for $1"; echo; usage; exit 1; fi
      ONE_PAGE="$2"; shift ;;
    --one-page=*)
      ONE_PAGE="${1#*=}" ;;
    --replacing|--put-back-version)
      if [[ $# -lt 2 ]]; then echo "❌ Missing value for $1"; echo; usage; exit 1; fi
      if [[ ! "$2" =~ ^[0-9a-f]{40}$ ]]; then echo "❌ $1 takes a version, 40 letters and digits."; exit 1; fi
      if [[ "$1" == "--replacing" ]]; then REPLACING_VERSION="$2"; else PUT_BACK_VERSION="$2"; fi
      shift ;;
    --report-preflight-changes)
      if [[ $# -lt 2 || -z "$2" ]]; then echo "❌ Missing value for $1"; echo; usage; exit 1; fi
      REPORT_PREFLIGHT_CHANGES="$2"; shift ;;
    --report-preflight-changes=*)
      REPORT_PREFLIGHT_CHANGES="${1#*=}"
      if [[ -z "$REPORT_PREFLIGHT_CHANGES" ]]; then echo "❌ Missing value for ${1%%=*}"; echo; usage; exit 1; fi ;;
    --diagnose) DIAGNOSE="--diagnose" ;;
    --non-interactive) NON_INTERACTIVE="true" ;;
    --accounts-from-settings) ACCOUNTS_FROM_SETTINGS="true" ;;
    --team|--team-slug)
      if [[ $# -lt 2 ]]; then echo "❌ Missing value for $1"; echo; usage; exit 1; fi
      TEAM_SLUG="$2"; shift ;;
    --team=*|--team-slug=*)
      TEAM_SLUG="${1#*=}" ;;
    --reset-token|--logout)
      RESET_TOKEN="true" ;;
    --image)
      if [[ $# -lt 2 ]]; then echo "❌ Missing value for $1"; echo; usage; exit 1; fi
      OVERRIDE_IMAGE="$2"; shift ;;
    --image=*)
      OVERRIDE_IMAGE="${1#*=}" ;;
    --help|-h)
      usage; exit 0 ;;
    *)
      echo "❌ Unknown option: $1"; echo; usage; exit 1 ;;
  esac
  shift
done

if [[ -n "$ONE_PAGE" && ( -n "$TO_FOLDER" || "$TARGET_WAS_GIVEN" != "true" ) ]]; then
  echo "❌ --one-page goes to a website: give it with --target netlify, --target cloudflare or --target github. Nothing was uploaded."
  exit 1
fi
if [[ -n "$ONE_PAGE" && ! -f "${ONE_PAGE}/index.html" ]]; then
  echo "❌ No page to upload at ${ONE_PAGE}. Nothing was uploaded."
  exit 1
fi

if [[ "$TARGET" != "netlify" && "$TARGET" != "cloudflare" && "$TARGET" != "github" ]]; then
  echo "❌ Unknown deploy target '${TARGET}'. Use netlify, cloudflare or github."
  echo
  usage
  exit 1
fi

if [[ -n "${PUT_BACK_VERSION}${REPLACING_VERSION}" ]] \
   && [[ "$TARGET" != "github" || -n "$TO_FOLDER" || -z "$PUT_BACK_VERSION" || -z "$REPLACING_VERSION" || -z "$KEEP_REPLACED_IN" ]]; then
  echo "❌ --put-back-version, --replacing and --keep-replaced-in go together, with --target github. Nothing was uploaded."
  exit 1
fi

# ---- Sharing unit plans: what --plans may be given (#709) ----
# The refusals' sentences are contracts/shared-rules.json ->
# unitPlanning.share.refusals (netlifyNever, notToAFolder), written here as
# the contract spells them; scripts/test_deploy_sh_plans.py compares them.
if [[ "$PLANS_MODE" != "true" && -n "$PLAN_FLAG_SEEN" ]]; then
  echo "❌ ${PLAN_FLAG_SEEN} is for sharing unit plans: use it with --plans."
  exit 1
fi
if [[ "$PLANS_MODE" == "true" ]]; then
  if [[ -n "$TO_FOLDER" ]]; then
    echo "❌ Unit plans are shared through Cloudflare Pages, not to a folder."
    exit 1
  fi
  if [[ "$TARGET_WAS_GIVEN" == "true" && "$TARGET" == "netlify" ]]; then
    echo "❌ Unit plans are shared through Cloudflare Pages only, because Netlify's free plan cannot ask for a password."
    exit 1
  fi
  if [[ "$TARGET_WAS_GIVEN" == "true" && "$TARGET" == "github" ]]; then
    echo "❌ Unit plans are shared through Cloudflare Pages only, because GitHub Pages cannot ask for a password."
    exit 1
  fi
  if [[ "$PLAN_PROTECT" == "true" && "$PLAN_REMOVE_PASSWORD" == "true" ]]; then
    echo "❌ --protect and --remove-password cannot be given together."
    exit 1
  fi
  if [[ "$PLAN_STOP" == "true" && ( "$PLAN_PROTECT" == "true" || "$PLAN_REMOVE_PASSWORD" == "true" || "$PLAN_CHANGE_PASSWORD" == "true" || "$PLAN_ANSWER_KEYS" == "true" ) ]]; then
    echo "❌ --stop-sharing cannot be given with a flag that shares."
    exit 1
  fi
  if [[ "$PLAN_PUT_BACK" == "true" && ( "$PLAN_STOP" == "true" || "$PLAN_PROTECT" == "true" || "$PLAN_REMOVE_PASSWORD" == "true" || "$PLAN_CHANGE_PASSWORD" == "true" || "$PLAN_ANSWER_KEYS" == "true" || "$PLAN_KEYS_OPENLY" == "true" ) ]]; then
    echo "❌ --put-back cannot be given with a flag that shares or stops sharing."
    exit 1
  fi
  if [[ "$PLAN_PUT_BACK" != "true" && ( "$PLAN_CANCELLED" == "true" || "$PLAN_DO_NOT_WAIT" == "true" ) ]]; then
    echo "❌ --cancelled and --do-not-wait go with --put-back."
    exit 1
  fi
  if [[ "$RESET_TOKEN" == "true" || -n "$DIAGNOSE" || -n "$TEAM_SLUG" ]]; then
    echo "❌ --reset-token, --diagnose and --team are for deploying a section, not for --plans."
    exit 1
  fi
  if [[ -n "$PLAN_YEAR" && ! "$PLAN_YEAR" =~ ^[0-9]{4}$ ]]; then
    echo "❌ --year takes the year a school year began in, such as 2026."
    exit 1
  fi
  # --password-only (#833): Change Password saves the new username and
  # password and shares nothing; the app then offers Share Again
  # (unitPlanning.share.changePasswordCases).
  if [[ "$PLAN_KEYS_OPENLY" == "true" && ( "$PLAN_STOP" == "true" || "$PLAN_PASSWORD_ONLY" == "true" ) ]]; then
    echo "❌ --send-answer-keys-openly goes with a share, not with --stop-sharing or --password-only."
    exit 1
  fi
  if [[ "$PLAN_PASSWORD_ONLY" == "true" && ( "$PLAN_CHANGE_PASSWORD" != "true" || "$PLAN_STOP" == "true" || "$PLAN_REMOVE_PASSWORD" == "true" || "$PLAN_ANSWER_KEYS" == "true" ) ]]; then
    echo "❌ --password-only goes with --change-password, and with no flag that shares or stops sharing."
    exit 1
  fi
  # Unit plans go to Cloudflare Pages and nowhere else (Russell, 2026-11-12),
  # whatever the course's own settings say, so the saved-destination legs
  # below (#668) are never read in this mode.
  TARGET="cloudflare"
fi

# ---- Where this course deploys, when no destination was typed (#668) ----
# Russell, 2026-11-01: a deploy typed at the command line goes where the
# course's settings say, as the app's Deploy button does — so a course made
# for Cloudflare Pages (every new course since #668) is not quietly deployed
# to Netlify. Read only when neither --target nor --to-folder was given;
# either one still decides, exactly as before. The mapping is the app's
# (DeployCommand.arguments, contracts/app-rules.json -> deployArguments):
#   deploy_target absent, "" or "netlify"  -> Netlify, this script's default
#   "cloudflare_pages"                      -> --target cloudflare
#   "local_folder"                          -> --to-folder deploy_folder_path
# and additional_deploy_targets are deployed after it, one leg each, by
# running this script again with that leg's flag — the app's own shape
# (MultiDestinationDeployRunner), so every leg goes through every check
# below. A leg that fails does not stop the others; the run ends with the
# first failing leg's exit code.
#
# Read with plutil on a Mac (no host python3, the rule the reference-course
# check above keeps), and with a Python elsewhere, because the destination is
# a VALUE in nested JSON. A settings file that is there and cannot be read
# REFUSES rather than falling back to Netlify: falling back is exactly the
# silent wrong-host deploy this exists to stop.
# The rule is contracts/app-rules.json -> savedDestinations, whose cases
# scripts/test_deploy_sh_destination.py runs through the functions
# between the markers below, with each reader (#771). Keep the markers.
# BEGIN saved_destinations
# One value from the settings as plutil reads it, on one line: a tab, a
# carriage return or a line break in it becomes a space, AT ITS END TOO. A
# command substitution drops every line break at the end, the value's own
# included, so the x is written after plutil's output and taken off again;
# without it a kind of only a line break read as empty, which is Netlify
# (#771 review). An absent or null key, or a failed read, is empty.
the_saved_setting() {
  local value
  value="$(plutil -extract "$1" raw -o - "$2" 2>/dev/null && printf x)" || value=""
  if [[ "$value" == *x ]]; then
    value="${value%x}"
    value="${value%$'\n'}"
  fi
  printf '%s' "$value" | tr '\t\r\n' '   '
}

the_saved_destinations() {
  local config="$1" reader primary folder count index kind path
  # macOS: plutil reads JSON and is on every Mac, Command Line Tools or not —
  # the rule this script keeps for the reference-course check above (no host
  # python3; #668 review M1). A file it cannot parse fails, and the caller
  # refuses; a key that is absent, or null, reads as empty.
  # The settings must be an OBJECT, as the Python reader below requires. An
  # array such as ["netlify"] converts cleanly, every -extract on it fails,
  # and it used to read as a course naming no destination, so it deployed to
  # Netlify (#771, found by the contract's case). plutil writes the converted
  # JSON with no leading space, so a first character of { is an object.
  # The file's OWN first character is checked first: plutil reads a file of
  # only a line break, white space or a comment as an empty object, and an
  # XML or binary property list is not JSON at all (#771 review).
  # A tab, a carriage return or a line break in a kind becomes a space, as in
  # a path (the_saved_setting), so a kind is always one leg: split, it was
  # two, and the second deployed.
  if command -v plutil >/dev/null 2>&1; then
    [[ "$(LC_ALL=C tr -d ' \t\r\n' < "$config" 2>/dev/null | head -c 1)" == "{" ]] || return 1
    [[ "$(plutil -convert json -o - "$config" 2>/dev/null)" == "{"* ]] || return 1
    primary="$(the_saved_setting deploy_target "$config")"
    folder="$(the_saved_setting deploy_folder_path "$config")"
    printf '%s\t%s\n' "${primary:-netlify}" "$folder"
    count="$(the_saved_setting additional_deploy_targets "$config")"
    [[ "$count" =~ ^[0-9]+$ ]] || count=0
    index=0
    while [[ "$index" -lt "$count" ]]; do
      kind=""
      # Only a TEXT type names a destination, as the Python reader and
      # deploy.ps1 read it; a number or true is passed over, not refused.
      if [[ "$(plutil -type "additional_deploy_targets.${index}.type" "$config" 2>/dev/null)" == "string" ]]; then
        kind="$(the_saved_setting "additional_deploy_targets.${index}.type" "$config")"
      fi
      path="$(the_saved_setting "additional_deploy_targets.${index}.path" "$config")"
      if [[ -n "$kind" ]]; then
        printf '%s\t%s\n' "$kind" "$path"
      fi
      index=$((index + 1))
    done
    return 0
  fi
  # Elsewhere (a bash on Windows, Linux) a Python reads it, the same way.
  # A name that is found but cannot run is passed over: on a Windows machine
  # with no Python 3 installed under that name, Git Bash finds `python3` as
  # the Microsoft Store's stand-in, which says "Python was not found" and
  # exits 49, and every settings file read as unreadable (#1034).
  for reader in python3 python; do
    if command -v "$reader" >/dev/null 2>&1 && "$reader" -c "" >/dev/null 2>&1; then
      "$reader" - "$config" <<'PY' && return 0
import json, sys
with open(sys.argv[1], encoding="utf-8") as handle:
    settings = json.load(handle)
if not isinstance(settings, dict):
    raise SystemExit(1)
def text(value):
    if value is None:
        return ""
    return value if isinstance(value, str) else json.dumps(value)
def one_line(value):
    return value.replace("\t", " ").replace("\r", " ").replace("\n", " ")
def one(kind, path):
    print(one_line(text(kind) or "netlify") + "\t" + one_line(text(path)))
one(settings.get("deploy_target"), settings.get("deploy_folder_path"))
extras = settings.get("additional_deploy_targets")
if isinstance(extras, list):
    for extra in extras:
        if isinstance(extra, dict) and isinstance(extra.get("type"), str) and extra["type"]:
            one(extra["type"], extra.get("path"))
PY
      return 1
    fi
  done
  return 1
}

# The words a teacher reads for one saved destination.
destination_words() {
  case "$1" in
    cloudflare_pages) echo "Cloudflare Pages" ;;
    github_pages) echo "GitHub Pages" ;;
    local_folder) echo "a folder on this computer" ;;
    *) echo "Netlify" ;;
  esac
}

# The flag(s) that deploy to one saved destination, one per line, or a
# refusal on stdout and return 1.
flags_for_the_saved_destination() {
  local kind="$1" path="$2"
  case "$kind" in
    netlify) printf '%s\n' "--target" "netlify" ;;
    cloudflare_pages) printf '%s\n' "--target" "cloudflare" ;;
    github_pages) printf '%s\n' "--target" "github" ;;
    local_folder)
      if [[ -z "$path" ]]; then
        echo "${COURSE_CODE} deploys to a folder on this computer, but no folder is chosen in its settings."
        return 1
      fi
      printf '%s\n' "--to-folder" "$path" ;;
    *)
      echo "${COURSE_CODE}'s settings name a destination Plantoir does not know: ${kind}."
      return 1 ;;
  esac
}

# The destination a run with ONE saved destination deploys to, set from the
# kind flags_for_the_saved_destination has accepted. It must agree with
# those flags, which are what a leg of several is run with; the contract's
# cases are run through both (#771 review).
the_one_saved_destination() {
  case "$1" in
    cloudflare_pages) TARGET="cloudflare" ;;
    github_pages) TARGET="github" ;;
    local_folder) TO_FOLDER="$2" ;;
    *) TARGET="netlify" ;;
  esac
}
# END saved_destinations

if [[ "$PLANS_MODE" != "true" && "$TARGET_WAS_GIVEN" != "true" && -z "$TO_FOLDER" && -f "$_course_config" ]]; then
  if ! _saved_destinations="$(the_saved_destinations "$_course_config" 2>/dev/null)" \
     || [[ -z "$_saved_destinations" ]]; then
    echo ""
    echo "❌ Plantoir could not read where ${COURSE_CODE} deploys from its settings."
    echo "   Nothing was deployed. Choose one with --target netlify, --target cloudflare or --target github."
    echo ""
    exit 1
  fi
  _leg_count="$(printf '%s\n' "$_saved_destinations" | grep -c .)"
  if [[ "$RESET_TOKEN" == "true" ]]; then
    # Clearing a token deploys nothing, so only the main destination is asked.
    _leg_count=1
    _saved_destinations="$(printf '%s\n' "$_saved_destinations" | head -n 1)"
  fi
  if [[ "$_leg_count" -gt 1 ]]; then
    _self="$(pwd)/$(basename "$0")"
    _first_failure=0
    # The list is read on descriptor 3, never on stdin: every leg inherits
    # stdin, and a leg READS it — `docker exec -i` forwards it to the
    # container, and a token prompt waits on it — so a list on stdin was
    # eaten by the first leg and the others never ran (#668 review H1).
    # Each leg keeps the teacher's own terminal, and is not handed fd 3.
    while IFS=$'\t' read -r -u 3 _kind _path; do
      [[ -n "$_kind" ]] || continue
      if ! _leg_output="$(flags_for_the_saved_destination "$_kind" "$_path")"; then
        echo ""
        echo "❌ ${_leg_output} Nothing was deployed there."
        [[ "$_first_failure" -ne 0 ]] || _first_failure=1
        continue
      fi
      _leg_flags=()
      while IFS= read -r _flag; do _leg_flags+=("$_flag"); done <<< "$_leg_output"
      echo ""
      echo "🎯 Deploying ${COURSE_CODE} section ${SECTION_NUM} to $(destination_words "$_kind"), as its settings say."
      _leg_status=0
      # Through this shell rather than as a program, so a copy without its
      # execute bit (a fresh download, a test's copy) runs its legs too.
      "${BASH:-bash}" "$_self" "$COURSE_CODE" "$SECTION_NUM" ${DEPLOY_FLAGS_AS_GIVEN[@]+"${DEPLOY_FLAGS_AS_GIVEN[@]}"} "${_leg_flags[@]}" 3<&- || _leg_status=$?
      if [[ "$_leg_status" -ne 0 && "$_first_failure" -eq 0 ]]; then
        _first_failure="$_leg_status"
      fi
    done 3<<< "$_saved_destinations"
    exit "$_first_failure"
  fi
  IFS=$'\t' read -r _kind _path <<< "$_saved_destinations"
  if ! _leg_output="$(flags_for_the_saved_destination "$_kind" "$_path")"; then
    echo ""
    echo "❌ ${_leg_output} Nothing was deployed."
    echo ""
    exit 1
  fi
  the_one_saved_destination "$_kind" "$_path"
  # Not for --reset-token or --logout, which deploy nothing (#914).
  if [[ "$RESET_TOKEN" != "true" ]]; then
    echo "🎯 Deploying to $(destination_words "$_kind"), as ${COURSE_CODE}'s settings say."
  fi
fi

# --reset-token or --logout with a FOLDER destination is refused (#914, and
# #799 on Windows; Russell's ruling 2026-11-13): a folder has nothing to sign
# out of. The folder is a typed --to-folder, or the course's main saved
# destination, the only one these flags look at (above). The sentence is
# contracts/app-rules.json -> launcherFlags.deployExtras, "--logout" ->
# refusedWithAFolder, word for word; scripts/test_deploy_sh_destination.py
# compares them. Before this, the folder was copied and no token was cleared.
if [[ "$RESET_TOKEN" == "true" && -n "$TO_FOLDER" ]]; then
  echo "❌ A folder on this computer has no sign-in to clear, so nothing was deployed and nothing was cleared: to sign out of Netlify or Cloudflare, give --logout with --target netlify or --target cloudflare."
  exit 1
fi

# >>> DEPLOY WHILE ITS SECTION DEPLOYS GUARD >>> — identical in deploy.sh and
# preview.sh; scripts/test_deploy_while_its_section_deploys.py checks that the
# two copies match and runs every case against them. Keep the markers.
# ---- A section still being deployed is not deployed again (GitHub #439) ----
# Russell's decision on #439, 2026-10-04: a deploy of a section refuses while
# that section is still being deployed — including by a deploy set for later
# whose run was ended by setting the section again. Setting a section again
# boots its job out FIRST (#237's "never briefly two agents"; #409), and the
# job is the running app, so the run ends there; but the wrapper it started
# (`/bin/bash …/<label>.sh`) is a process group of its own and goes on building
# and uploading as a leftover. The ended run's work leases name a process that
# is gone, so they read as stale (workLeases.liveness) and nothing else stops a
# second deploy of the section overlapping it. This is the layer every caller
# reaches: the window's Deploy and an assistant's deploy (their build leg is
# `preview.sh --build-only --for-deploy`, then `deploy.sh`), the newly set
# run's own legs, and a deploy typed in Terminal. The rule and its cases are
# contracts/shared-rules.json -> deployWhileItsSectionDeploys.
#
# Asked by deploy.sh (not with --reset-token or --logout, which deploy
# nothing) and by preview.sh on a --build-only run only — a serving preview has
# #381's own guard, which counts every deploy — after the arguments are
# checked and before anything is changed.
#
# What counts, read from the LIVE process table, never a remembered process id
# or a lease file — so nothing left on disk can refuse a deploy for ever.
# Since #729 (Russell, 2026-11-12) that is ANY second build of the section as
# well as a deploy: two builds of one section clear and fill the same folder,
# and the first one fails.
#   - "later": a deploy set for later of C/S whose SCRIPT is running as the
#     program (`/bin/bash …/<label>.sh`; the reader's `program` field), with
#     this folder's id in its label or none (a label from before #237). A label
#     carrying ANOTHER folder's id is that folder's deploy (#237). The app's own
#     `Plantoir --run-scheduled-deploy …` line does NOT count on its own: a run
#     still WAITING for the course (up to ten minutes) has not started its
#     script, and counting it would refuse the window's own deploy leg half way
#     through while that run waits for the window. A run that is working holds
#     its leases as well, and its script is in the table.
#   - "another": `deploy.sh C S` as the program, working in THIS folder (its
#     working directory, asked of lsof; one that cannot be asked counts, as in
#     #381, while `ps -p` still finds it running - one that has ended since
#     the table was read does not, #737), and not only clearing a token or
#     printing its help.
#   - "another" as well: `preview.sh C S --build-only --for-deploy` as the
#     program, working in this folder by the same lsof and `ps -p` rule. That
#     is a deploy's build leg, run by a Plantoir app (the window, the in-app
#     assistant, an outside assistant's deploy_section) before its deploy.sh
#     starts (#729).
#   - "building": `preview.sh C S --build-only` WITHOUT --for-deploy, by the
#     same rule: the assistant's rebuild of the preview, or one typed in
#     Terminal. It is refused for the same reason as a deploy (#729, the
#     review's M7), in words that say "built", because it is not a deploy.
#     Never a serving preview (#381 is that rule, the other way round), and
#     never `preview.sh --stop`.
# This run, its ancestors and its descendants never count (the reader's
# family rule), so a scheduled run's own legs are never refused by its own
# wrapper, and deploy.sh's own rebuild (`preview.sh --build-only` under a
# folder deploy) is never refused by the deploy.sh that started it.
#
# A process table that cannot be read — `ps` fails, or its answer does not
# list this run — lets the deploy THROUGH. Not because something else covers
# it: for a leftover run nothing does, its leases name a process that is gone.
# Through because failing closed would refuse EVERY deploy, and every scheduled
# run's own legs, for as long as `ps` fails, which costs more than the rare
# overlap this guard exists for.
#
# Prints "later", "another" or "building" and returns 0 when the section is
# being deployed or built; returns 1, printing nothing, otherwise. "later"
# wins when more than one is seen: a leftover run's own deploy.sh is in the
# table beside its script. "another" wins over "building": a deploy.sh's own
# rebuild is a plain `--build-only` beside the deploy.sh that started it.
what_is_deploying_this_section() {
  local course="$1" section="$2" folder_id here records pid origin what program flags folder places cwd owner seen=""
  here="$(/bin/pwd -P)"
  folder_id="$(printf '%s\n' "$here" | shasum -a 256 | cut -c1-8)"
  # One place is asked about, so a record for it says "1".
  records="$(the_launchers_running "${course// /+} ${section}")" || return 1
  while read -r pid origin what program flags folder places; do
    [ "$places" = "1" ] || continue
    [ "$program" = "1" ] || continue
    case "$what" in
      scheduled)
        if [ "$folder" = "-" ] || [ "$folder" = "$folder_id" ]; then
          echo "later"
          return 0
        fi ;;
      deploy.sh|preview.sh)
        case ",$flags," in
          *,reset-token,*|*,logout,*|*,help,*) continue ;;
        esac
        # A preview.sh counts only while it BUILDS without serving: a
        # --build-only run that is not a --stop.
        if [ "$what" = "preview.sh" ]; then
          case ",$flags," in
            *,stop,*) continue ;;
            *,build-only,*) ;;
            *) continue ;;
          esac
        fi
        cwd="$(lsof -a -p "$pid" -d cwd -Fn 2>/dev/null | sed -n 's/^n//p' | head -n 1)"
        # Nothing from lsof: ask `ps -p` who owns the process. Nobody, so it
        # has ENDED since the table was read: skipped (#737). A deploy.sh that
        # exits between the two looks, in any folder, used to count. ANOTHER
        # ACCOUNT, which is why lsof could not say: skipped too, because a
        # folder that belongs to another account is not this one (#729 review,
        # L-a1; until then another account's build of the same course and
        # section refused this teacher's deploy, in every folder). THIS
        # account, and lsof still could not say: it counts, as #381 decided,
        # because a deploy or build of this very section is proved and only
        # its folder is not. `ps -p`, never `kill -0`, which also fails for
        # another account's process that is running.
        if [[ -z "$cwd" ]]; then
          owner="$(ps -p "$pid" -o uid= 2>/dev/null | tr -d ' ')"
          if [[ -z "$owner" || "$owner" != "$(id -u)" ]]; then
            continue
          fi
        fi
        if [[ -z "$cwd" || "$cwd" == "$here" ]]; then
          if [ "$what" = "deploy.sh" ]; then
            seen="another"
          else
            case ",$flags," in
              *,for-deploy,*) seen="another" ;;
              *) [ -n "$seen" ] || seen="building" ;;
            esac
          fi
        fi ;;
    esac
  done <<< "$records"
  if [ -n "$seen" ]; then
    echo "$seen"
    return 0
  fi
  return 1
}

# refuse_while_this_section_deploys COURSE SECTION LEG — LEG is "deploy"
# (deploy.sh), "build" (preview.sh --build-only) or "deploy-build" (preview.sh
# --build-only --for-deploy, a deploy's own build leg, #729). The sentences are
# contracts/shared-rules.json -> deployWhileItsSectionDeploys.sentences, and
# the trail lines that entry's launcherLines — both checked by
# scripts/test_deploy_while_its_section_deploys.py. Exit 1, as #381's.
refuse_while_this_section_deploys() {
  local course="$1" section="$2" leg="$3" who what_stops not_again not_while_built
  who="$(what_is_deploying_this_section "$course" "$section")" || return 0
  if [ "$leg" = "build" ] || [ "$leg" = "deploy-build" ]; then
    what_stops="build"; not_again="built"; not_while_built="built again"
    # A deploy's own build leg held up by another BUILD says what the
    # teacher pressed: "cannot be deployed" (#729 review, L-a3).
    if [ "$leg" = "deploy-build" ]; then
      not_while_built="deployed"
    fi
  else
    what_stops="deploy"; not_again="deployed again"; not_while_built="deployed"
  fi
  echo ""
  if [ "$who" = "building" ]; then
    echo "❌ ${course} section ${section} is already being built, so it cannot be ${not_while_built} until that has finished."
    echo "   Nothing was changed."
    echo ""
    note_on_the_trail "${course}/${section} · the ${what_stops} stopped before it started — this section was already being built"
  elif [ "$who" = "later" ]; then
    echo "❌ ${course} section ${section} is still being deployed by a scheduled deploy that is still running, so it cannot be ${not_again} until that has finished."
    echo "   Nothing was changed."
    echo ""
    note_on_the_trail "${course}/${section} · the ${what_stops} stopped before it started — this section was still being deployed by a scheduled deploy that was still running"
  else
    echo "❌ ${course} section ${section} is already being deployed, so it cannot be ${not_again} until that has finished."
    echo "   Nothing was changed."
    echo ""
    note_on_the_trail "${course}/${section} · the ${what_stops} stopped before it started — this section was already being deployed"
  fi
  exit 1
}
# <<< DEPLOY WHILE ITS SECTION DEPLOYS GUARD <<<

# ---- A course's unit plans being shared are not shared again (#709) ----
# The same reader as the guard above, asked about the place "<COURSE> --PLANS":
# a launcher's own words are compared upper-cased, so `deploy.sh C --plans …`
# is that place, and `deploy.sh C 1` is not (and the other way round, so a
# share never stops a section's deploy). Its own function, after the guard's
# block, because that block is kept identical in deploy.sh and preview.sh.
# The sentence is contracts/shared-rules.json -> unitPlanning.share.refusals
# .stillSharing; the trail line is the "unit plan share refused" event's.
refuse_while_these_plans_share() {
  local course="$1"
  what_is_deploying_this_section "$course" "--PLANS" >/dev/null || return 0
  echo ""
  echo "❌ These unit plans are already being shared, so they cannot be shared again until that has finished."
  echo "   Nothing was changed."
  echo ""
  note_on_the_trail "${course} · unit plans not shared: they were already being shared"
  exit 1
}

if [[ "$PLANS_MODE" == "true" ]]; then
  refuse_while_these_plans_share "$COURSE_CODE"
fi

# In plans mode the section is empty, which names no place, so this asks
# nothing of it; the block is kept as it was because
# scripts/test_deploy_while_its_section_deploys.py reads it whole.
if [[ "$RESET_TOKEN" != "true" ]]; then
  refuse_while_this_section_deploys "$COURSE_CODE" "$SECTION_NUM" deploy
fi

# >>> WORK LEASE BLOCK >>> deploy.sh only; scripts/test_deploy_sh_work_leases.py
# cuts these functions out and runs them, and drives the whole launcher.
# ---- A deploy typed in Terminal says so to the app (GitHub #829) ----------
# The app greys Deploy for a course another program holds a build, publish or
# preview lease on (#729, shared-rules.json -> returningToASectionMidDeploy
# .heldElsewhere), and an outside assistant and a deploy set for later hold
# back for the same leases (workLeases.declining). A deploy typed here held
# none, so the button stayed pressable and the press was refused only by the
# guard above, in words. So this run takes `<COURSE>.build.<pid>.lease` and
# `<COURSE>.publish.<pid>.lease` for its own process while it works, in the
# shape contracts/file-formats.json -> workLease describes, naming its one
# section (line 6), and gives them back on every way out.
#
# Taken whoever starts this run (#962): a deploy typed here, an outside
# assistant's own, and one the app started. The app holds both leases itself
# for a deploy it runs, and it reads these beside them as its own, because the
# process table says it started this run (ProcessLiveness.descends). When the
# app is ended and this run carries on (#439, a deploy set for later), the
# system hands this run to launchd, so it is nobody's child any more and its
# leases grey Deploy at once. A run whose app is ended before this script
# starts (while preview.sh --build-only builds) greys it from here on.
# Until #962 it took none while the app was running, so such a run usually
# held none for the rest of its life. The rule and its cases are
# contracts/shared-rules.json -> workLeases.launcherLeases and .ownDescendants.
#
# The start is written in WHOLE seconds: a shell cannot read its own start to
# the microsecond (`ps -o lstart` is to the second; macOS's sysctl tool does
# not answer kern.proc.pid), and workLeases.liveness compares a start with no
# point on its whole seconds. Both `ps` and `date` are asked in UTC: `ps`
# prints local time with no zone, and in the hour the clocks go back that
# text names two different seconds, so a local reading could be an hour off
# and the lease would read as gone. When the start cannot be read, no lease
# is taken: a lease with an empty start is judged on its name alone
# (workLeases.liveness), and any other bash handed this id later would then
# grey Deploy. A lease left by `kill -9`, which runs no trap, names a process
# that is gone, so every reader reads it as gone at once.
#
# Taking the leases and giving them back each leave a line on the trail
# (activityTrail.mustRecord, the "task started" and "task finished" events'
# launcher lines, named at the two calls below). A deploy the app started
# writes neither, because the app's own "started deploy.sh" line is that
# deploy's record: the app sets PLANTOIR_LEASES_HELD_BY to its own process id
# on every launcher it starts (HelperPrograms.environment), and the lines are
# left out while that process is running. When that process has ended by the
# time the leases are given back, the second line is written after all: this
# run was greying the section, and nothing else says it has stopped.
WORK_LEASES_TAKEN=()
WORK_LEASE_FOLDERS_MADE=()
WORK_LEASE_PLACE=""
WORK_LEASE_APP=""

# plantoir_started_this_run HELD_BY: 0 (yes) when HELD_BY is a process id that
# is running now.
plantoir_started_this_run() {
  local held_by="$1"
  case "$held_by" in
    ''|*[!0-9]*) return 1 ;;
  esac
  if [[ "$held_by" -le 0 ]]; then
    return 1
  fi
  ps -p "$held_by" >/dev/null 2>&1
}

# work_lease_start_of PID: when PID started, in whole seconds since 1970, or
# nothing when the table does not say. Both calls in UTC (TZ=UTC0), so the
# hour the clocks go back cannot make the text name the wrong second.
work_lease_start_of() {
  local started
  started="$(TZ=UTC0 LC_ALL=C ps -o lstart= -p "$1" 2>/dev/null | sed 's/[[:space:]]*$//')"
  [[ -n "$started" ]] || return 0
  TZ=UTC0 LC_ALL=C date -j -f "%a %b %e %T %Y" "$started" +%s 2>/dev/null || true
}

# take_the_work_leases COURSE SECTION HELD_BY: writes both leases atomically (a
# file beside them that is not a lease, then a rename). A failure never stops the
# deploy, as neither app's does: the guard above is what refuses an overlap.
take_the_work_leases() {
  local course="$1" section="$2" held_by="${3:-}" courses activity name moment started kind body made
  courses="$(pwd)/courses"
  # Only when courses/ is there, as the mac's own writer does.
  [[ -d "$courses" ]] || return 0
  # A course code, not a path: a lease is named after it.
  case "$course" in
    ''|*/*) return 0 ;;
  esac
  case "$section" in
    ''|*[!0-9]*) return 0 ;;
  esac
  # No start, no lease: an empty line 4 would be judged on the name alone.
  started="$(work_lease_start_of "$$")"
  case "$started" in
    ''|*[!0-9]*) return 0 ;;
  esac
  activity="${courses}/.internal/activity"
  if [[ ! -d "${courses}/.internal" ]]; then
    mkdir "${courses}/.internal" 2>/dev/null || return 0
    WORK_LEASE_FOLDERS_MADE+=("${courses}/.internal")
  fi
  if [[ ! -d "$activity" ]]; then
    mkdir "$activity" 2>/dev/null || return 0
    WORK_LEASE_FOLDERS_MADE=("$activity" "${WORK_LEASE_FOLDERS_MADE[@]+"${WORK_LEASE_FOLDERS_MADE[@]}"}")
  fi
  name="$(LC_ALL=C ps -o ucomm= -p "$$" 2>/dev/null | sed 's/[[:space:]]*$//')"
  [[ -n "$name" ]] || name="bash"
  moment="$(date -u +%Y-%m-%dT%H:%M:%S).0000000Z"
  body="$(printf '%s\n%s\n%s\n%s\n\nsections %s=%s' "$$" "$name" "$moment" "$started" "$section" "$moment")"
  for kind in build publish; do
    made="${activity}/$(printf '%s' "$course" | tr '[:lower:]' '[:upper:]').${kind}.$$.lease"
    if printf '%s\n' "$body" > "${made}.writing" 2>/dev/null && mv -f "${made}.writing" "$made" 2>/dev/null; then
      WORK_LEASES_TAKEN+=("$made")
    else
      rm -f "${made}.writing" 2>/dev/null || true
    fi
  done
  if [[ ${#WORK_LEASES_TAKEN[@]} -gt 0 ]]; then
    WORK_LEASE_PLACE="${course}/${section}"
    WORK_LEASE_APP="$held_by"
  fi
  if [[ -n "$WORK_LEASE_PLACE" ]] && ! plantoir_started_this_run "$held_by"; then
    WORK_LEASE_APP=""
    # contracts/shared-rules.json -> activityTrail.mustRecord."task started".launcherLineWhenADeployRunningOutsidePlantoirHoldsItsSection
    note_on_the_trail "${WORK_LEASE_PLACE} · a deploy running outside Plantoir is holding this section while it works"
  fi
  trap 'give_back_the_work_leases || true' EXIT
  # bash 3.2 runs no EXIT trap when a foreground command dies of a ^C sent to
  # the whole group (the token block below measured it, #835 review M1), so
  # ^C is made an ordinary exit with the status it would have given. SIGTERM
  # and SIGHUP are left untrapped, as that block explains: untrapped, bash
  # still runs the EXIT trap at once.
  trap 'exit 130' INT
}

# give_back_the_work_leases: removes this run's leases by their own paths, and
# the folders it made for them if nothing else is in them. Nothing here may
# fail: it runs from a trap under `set -e`.
give_back_the_work_leases() {
  local taken folder
  for taken in "${WORK_LEASES_TAKEN[@]+"${WORK_LEASES_TAKEN[@]}"}"; do
    rm -f "$taken" 2>/dev/null || true
  done
  WORK_LEASES_TAKEN=()
  for folder in "${WORK_LEASE_FOLDERS_MADE[@]+"${WORK_LEASE_FOLDERS_MADE[@]}"}"; do
    rmdir "$folder" 2>/dev/null || true
  done
  WORK_LEASE_FOLDERS_MADE=()
  # Once (the place is cleared after), for a run that wrote the first line or
  # one whose Plantoir has ended since.
  if [[ -n "$WORK_LEASE_PLACE" ]] && ! plantoir_started_this_run "$WORK_LEASE_APP"; then
    # contracts/shared-rules.json -> activityTrail.mustRecord."task finished".launcherLineWhenItLetsItsSectionGo
    note_on_the_trail "${WORK_LEASE_PLACE} · the deploy running outside Plantoir has ended, and this section is free again" || true
  fi
  WORK_LEASE_PLACE=""
  return 0
}
# <<< WORK LEASE BLOCK <<<

# refuse_a_course_folder_not_found: the refusal for a course code with no
# folder in courses/, said in one place for its two callers.
refuse_a_course_folder_not_found() {
  echo "❌ Course folder not found on host:"
  echo " $(pwd)/courses/${COURSE_CODE}"
  echo
  echo " Make sure you've run the course setup and/or preview steps."
  echo " Try: ${PREVIEW_CMD} ${COURSE_CODE} ${SECTION_NUM}"
  if [[ -d "$(pwd)/courses" ]]; then
    echo
    echo " Available course folders:"
    ls -1 "$(pwd)/courses" | sed 's/^/ - /'
  fi
  exit 1
}

if [[ "$RESET_TOKEN" != "true" && "$PLANS_MODE" != "true" ]]; then
  # A mistyped course code is refused HERE, before any lease is taken, so it
  # leaves no lease and no trail line (the Fable sweep of #829, F1: course
  # NOSUCH wrote NOSUCH.build.<pid>.lease and both trail lines). Only when
  # courses/ is there, because a run in a folder with no courses/ takes no
  # lease either and is refused later, where it always was.
  if [[ -d "$(pwd)/courses" && ! -d "$(pwd)/courses/${COURSE_CODE}" ]]; then
    refuse_a_course_folder_not_found
  fi
  take_the_work_leases "$COURSE_CODE" "$SECTION_NUM" "${PLANTOIR_LEASES_HELD_BY:-}"
fi

# Resolve IMAGE (same rules as setup.sh and preview.sh)
BUILD_CONTEXT=""
if [[ -n "$OVERRIDE_IMAGE" ]]; then
  IMAGE="$OVERRIDE_IMAGE"
else
  BUILD_CONTEXT=$(resolve_build_context) || {
    echo "❌ This folder is missing the recipe for its website builder."
    echo "   Open the folder in the app once to refresh it, or run from a"
    echo "   copy of the repository."
    exit 1
  }
  echo "🔎 Checking whether your website builder is up to date…"
  IMAGE="teaching-quartz:src-$(toolchain_hash "$BUILD_CONTEXT")"
fi

# -------------------- Did THIS version build the site? (#746) ----------
# A site is deployed as it was built, and nothing a teacher wrote had to
# change for the toolchain to change: 1.9.1's tick-box rule (#693) and quiz
# print rule (#733) were in the app, in .toolchain and in a freshly tagged
# image, and a section redeployed under 1.9.1 still served 1.9.0's
# stylesheet. The app went straight here (its pages had not changed since
# the last build), this script started the folder's EXISTING workspace —
# made from the 1.9.0 image, since only preview.sh and setup.sh remake a
# workspace whose image is out of date — and the one rebuild deploy.py made
# ran in it. Measured 2026-11-01: documentation/05-build-pipeline.md ->
# "Which toolchain built a site (#746)".
#
# Every build stamps the folder that holds public/ with the name of the
# image its workspace was made from (PLANTOIR_TOOLCHAIN_ID, set when the
# workspace is created). A stamp that is not this run's $IMAGE — or no stamp,
# which is every site built before 1.9.2 — means preview.sh --build-only
# first, which builds the image if it is missing, remakes the workspace from
# it (waiting for, or refusing over, work in it exactly as #94 says) and
# builds the site. Delegated rather than copied here, so the rules for
# remaking a workspace stay in the launchers that already own them.
# Plain string compare and no JSON: scripts/test_deploy_toolchain_stamp.py
# cuts this definition out of the launcher and runs it.
# BEGIN site_was_built_by_this_toolchain
# The stamp is trimmed at both ends and nowhere else, as Python's strip()
# reads it (toolchain_paths.toolchain_that_built). A stamp that cannot be read
# is a quiet rebuild: the redirection sits inside the braces so a refusal to
# open it never reaches the console.
site_was_built_by_this_toolchain() {
  local stamp_file="$1/.built-with-toolchain" stamp
  [[ -f "$stamp_file" && -r "$stamp_file" ]] || return 1
  stamp="$( { cat -- "$stamp_file"; } 2>/dev/null )" || return 1
  stamp="${stamp#"${stamp%%[![:space:]]*}"}"
  stamp="${stamp%"${stamp##*[![:space:]]}"}"
  [[ -n "$stamp" && "$stamp" == "$2" ]]
}
# END site_was_built_by_this_toolchain

# -------------------- Has anything changed since it was built? (#768) --
# A deploy reuses the last build only when nothing has changed since it was
# built, and builds again otherwise, however it was started: Deploy pressed
# in the app, a deploy set for later, or this script typed at a command line
# (Russell, 2026-11-12). Until #768 only the apps asked about the PAGES, so
# `./deploy.sh ICS3U 1` after an edit sent the last build and said it had
# succeeded, and after a page was DELETED the page stayed on the site (#741).
# The rule and its cases: contracts/app-rules.json ->
# buildFreshness.reuseTheLastBuild, which toolchain_paths.py explains part by
# part. scripts/test_build_freshness_reuse.py cuts this definition out and
# runs every case against it.
#
# Prints `clock` or `pages` when the course asks for a build, and nothing
# (exit 1) when it does not, or when the site has no front page (refused
# above, or a site deployed as it stands, as before #768):
#   * the reference is the start of the build that made the site
#     (.build-started), or its front page when that is earlier or there is
#     no marker — compared with `find -newer`, not `[ -nt ]`, because the
#     mac's /bin/bash 3.2 compares whole seconds and find the nanoseconds;
#   * a reference later than now is `clock`;
#   * the course folder itself, and every entry under it whose name does not
#     start with "." (a hidden folder is skipped whole, by its NAME, so a
#     working folder under a hidden folder is still read), modified (-newer)
#     or changed (-cnewer, which no copy can set back) after the reference,
#     is `pages`. Folders count: a deletion or a rename shows only there.
#   * `find -H`: a course folder that is itself a link is read through it,
#     as the build reads it. Without it find stops at the link and every
#     change behind it reads as built (the #768 review's M3). The link's
#     own times are read as well (a second find without -H), so pointing it
#     at another folder made before the build builds (the fix review's M1).
#     A link INSIDE the course is still not followed, by any reader.
#   * a folder that cannot be listed is `pages` too (#870): what is in it is
#     unknown, and building is the safe direction. find passes it over and
#     says so only by failing. A course folder that is not there is not one.
# BEGIN pages_or_clock_ask_for_a_build
pages_or_clock_ask_for_a_build() {
  local course="$1" section="$2" front since now changed
  front="$section/public/index.html"
  [[ -f "$front" ]] || return 1
  since="$front"
  if [[ -f "$section/.build-started" ]] && [[ -z "$(find "$section/.build-started" -newer "$front" 2>/dev/null)" ]]; then
    since="$section/.build-started"
  fi
  now="$(mktemp "${TMPDIR:-/tmp}/plantoir-now.XXXXXX" 2>/dev/null)" || now=""
  if [[ -n "$now" ]]; then
    changed="$(find "$since" -newer "$now" 2>/dev/null)"
    rm -f -- "$now"
    if [[ -n "$changed" ]]; then
      echo clock
      return 0
    fi
  fi
  changed="$(find -H "$course" -maxdepth 0 \( -newer "$since" -o -cnewer "$since" \) -print 2>/dev/null)"
  if [[ -z "$changed" ]]; then
    # Without -H: a course folder that is a link, by the link's own times.
    changed="$(find "$course" -maxdepth 0 \( -newer "$since" -o -cnewer "$since" \) -print 2>/dev/null)"
  fi
  if [[ -z "$changed" ]]; then
    if ! changed="$(find -H "$course" -mindepth 1 -name '.*' -prune -o \( -newer "$since" -o -cnewer "$since" \) -print -quit 2>/dev/null)"; then
      if [[ -d "$course" ]]; then
        changed="a folder that cannot be listed"
      fi
    fi
  fi
  [[ -n "$changed" ]] || return 1
  echo pages
}
# END pages_or_clock_ask_for_a_build

# -------------------- Is this site a preview's? ------------------------
# Serve mode bakes a live-reload client into every page it builds, and a site
# that carries it must never be published (the reasons are where it is used,
# below). The rule is contracts/app-rules.json -> buildFreshness.previewBuild,
# read by five other checkers too, and scripts/test_preview_build_detection.py
# cuts THIS definition out of the launcher and runs it against every case.
#
# What is looked for is the client's script TAG followed by its first
# statement, with only whitespace between (#291). The bare address
# "ws://localhost:" was the rule until 2026-09-26, and any page whose note
# MENTIONS it carries that too: one networking lesson, measured in a
# production build, carried it 20 times on 7 lines (title, meta tags,
# breadcrumb, heading, prose, code), so a folder publish of that course
# refused every time and every other publish rebuilt. A page's own words
# cannot produce the tag, because Quartz writes "<" as "&lt;" in text and in
# attributes alike.
#
# Two details are load-bearing:
#   -z         Quartz puts the tag and the statement on DIFFERENT lines, so
#              each page is read as one record rather than line by line.
#   LC_ALL=C   Under a UTF-8 locale BSD grep -z misses the client in a file
#              with a byte that is not UTF-8 anywhere BEFORE the client (in
#              practice nearly the whole page, since Quartz writes the client
#              at the end of <body>; measured: exit 1, and 0 under LC_ALL=C;
#              a bad byte after the client does not cause it), and a preview's page read as clean is a
#              preview PUBLISHED. #136 judged LC_ALL=C here "correct, but not
#              worth a publishing-path change" when the miss needed the byte on
#              the same line and erred safe; -z made it whole-file and unsafe,
#              so that choice is reversed.
# A basic regex, not -E: the pattern holds a literal "(".
LIVE_RELOAD_CLIENT_PATTERN=$'<script type="application/javascript">[[:space:]]*const socket = new WebSocket(\'ws://localhost:'
site_carries_preview_client() {
  LC_ALL=C grep -rzqs --include='*.html' -- "$LIVE_RELOAD_CLIENT_PATTERN" "$1" 2>/dev/null
}

# A preview's site first: it is not a site to deploy whatever else is true,
# and a preview never stamps its site, so a section only ever previewed would
# otherwise read as "Plantoir had been updated" (the #768 review's M1). Then
# the toolchain: its rebuild covers a page change as well, so one build at
# most, and its words are the more surprising. Then the pages and the clock.
# Not for --reset-token, which deploys nothing and exits further down.
#
# Asked HERE, before link_course_build_output below moves a built site out of
# a course that still holds one: the move puts a link in the course folder,
# whose own time then changes, and nothing students see has changed. The
# answer is acted on after the preflight, which refuses a section with no
# built site first. The paths are spelled out because COURSE_DIR_HOST and the
# rest are set only after the move.
#
# Prints the reason, or nothing (exit 1) to reuse the build. Its arguments are
# the course folder, the section's build folder and the image this run uses.
# scripts/test_build_freshness_reuse.py cuts this out with the three questions
# it calls and runs every case against it.
# BEGIN why_this_deploy_builds_first
why_this_deploy_builds_first() {
  local why
  if [[ -f "$2/public/index.html" ]] && site_carries_preview_client "$2/public"; then
    why="preview"
  elif ! site_was_built_by_this_toolchain "$2" "$3"; then
    why="toolchain"
  else
    why="$(pages_or_clock_ask_for_a_build "$1" "$2")" || return 1
  fi
  printf '%s\n' "$why"
}
# END why_this_deploy_builds_first
_REBUILD_FOR=""
if [[ "$RESET_TOKEN" != "true" && "$PLANS_MODE" != "true" && -z "${ONE_PAGE}${PUT_BACK_VERSION}" ]]; then
  _ASKED_COURSE="$(pwd)/courses/${COURSE_CODE}"
  _ASKED_SECTION="${_ASKED_COURSE}/.merged_output/section${SECTION_NUM}"
  _REBUILD_FOR="$(why_this_deploy_builds_first "${_ASKED_COURSE}" "${_ASKED_SECTION}" "$IMAGE")" || _REBUILD_FOR=""
fi
# Settled before the paths below are read: MERGED_DIR_HOST and everything
# under it resolve THROUGH the link, and a course still holding a real
# .merged_output folder has to be moved out before the preflight looks.
# Not for --plans: a share stages a folder of its own inside the website
# builder and never reads the course's build output.
if [[ "$PLANS_MODE" != "true" ]]; then
  link_course_build_output "$COURSE_CODE"
fi

# Host-side paths (bind-mounted into the container at /teaching/courses)
COURSE_DIR_HOST="$(pwd)/courses/${COURSE_CODE}"
MERGED_DIR_HOST="${COURSE_DIR_HOST}/.merged_output"
SECTION_DIR_HOST="${MERGED_DIR_HOST}/section${SECTION_NUM}"
PUBLIC_DIR_HOST="${SECTION_DIR_HOST}/public"

# ---- The site as a folder deploy copies it (#849) ----
# Every build for deploying makes a second form of the site beside public/
# (scripts/folder_site.py, contracts/shared-rules.json -> folderPageAddresses):
# each page is a folder's index page, so every link names a file that is there
# and the site works on a web host that adds no ".html". It is made by the
# build because this branch runs on the host, with no Python (above). Good
# only when it was made from the build public/ holds: its id is written last.
FOLDER_SITE_HOST="${SECTION_DIR_HOST}/folder-site"
# BEGIN folder_site_is_this_builds
folder_site_is_this_builds() {
  local built made
  [[ -d "$1/folder-site" && -f "$1/.build-id" && -f "$1/.folder-site-build-id" ]] || return 1
  built="$(tr -d '[:space:]' < "$1/.build-id")" || return 1
  made="$(tr -d '[:space:]' < "$1/.folder-site-build-id")" || return 1
  [[ -n "$built" && "$built" == "$made" ]]
}
# END folder_site_is_this_builds

# Detect host timezone offset in ±HHMM format
HOST_TZ_OFFSET="$(date +%z)"
echo "🕒 Host timezone offset: $HOST_TZ_OFFSET"

# Preflight checks
if [[ ! -d "${COURSE_DIR_HOST}" ]]; then
  refuse_a_course_folder_not_found
fi

if [[ "$PLANS_MODE" != "true" && -z "${ONE_PAGE}${PUT_BACK_VERSION}" && ! -d "${SECTION_DIR_HOST}" ]]; then
  echo "❌ Section directory not found on host:"
  echo " ${SECTION_DIR_HOST}"
  echo
  echo " You likely need to build the merged output first:"
  echo " ${PREVIEW_CMD} ${COURSE_CODE} ${SECTION_NUM}"
  if [[ -d "${MERGED_DIR_HOST}" ]]; then
    EXISTING_SECTIONS=$(ls -1d "${MERGED_DIR_HOST}"/section* 2>/dev/null | xargs -n1 basename || true)
    if [[ -n "${EXISTING_SECTIONS:-}" ]]; then
      echo
      echo " Existing merged sections for ${COURSE_CODE}:"
      echo "${EXISTING_SECTIONS}" | sed 's/^/ - /'
    fi
  fi
  exit 1
fi

_BUILT_FOUND="false"
# A share has no built site to wait for (#709).
if [[ "$PLANS_MODE" == "true" || -n "${ONE_PAGE}${PUT_BACK_VERSION}" ]]; then _BUILT_FOUND="true"; fi
for ((_i=0; _i<10; _i++)); do
  [[ "$_BUILT_FOUND" != "true" ]] || break
  if [[ -d "${PUBLIC_DIR_HOST}" && -n "$(ls -A "${PUBLIC_DIR_HOST}" 2>/dev/null || true)" ]]; then
    _BUILT_FOUND="true"
    break
  fi
  sleep 0.2
done

if [[ "$_BUILT_FOUND" != "true" ]]; then
  echo "❌ Built site not found at:"
  echo " ${PUBLIC_DIR_HOST}"
  echo
  echo " If you have just built, check this section still has its front page."
  echo " A section without one produces no website, so there is nothing to deploy."
  echo
  echo " Build first:"
  echo " ${PREVIEW_CMD} ${COURSE_CODE} ${SECTION_NUM} --build-only"
  exit 1
fi

# -------------------- Build first when something changed (#746, #768) ---
# What was asked above, before the built site could be moved, acted on now.
# A folder deploy also needs the folder's form of the site (#849). A site with
# none was built by an earlier Plantoir, which is what the toolchain's words say.
if [[ -z "$_REBUILD_FOR" && -n "$TO_FOLDER" ]] && ! folder_site_is_this_builds "$SECTION_DIR_HOST"; then
  _REBUILD_FOR="toolchain"
fi
if [[ -n "$_REBUILD_FOR" ]]; then
  # The words differ by reason; none of the new ones holds an anchor
  # windows-app's LauncherRulesContractTests reads (its toolchain pair is
  # matched once, so it is written once, here).
  case "$_REBUILD_FOR" in
    preview)
      # The folder deploy's own preview words below, letter for letter, so
      # Windows' anchor still finds one line.
      echo "🔁 This site was built by a preview, which adds live updating"
      echo "   that students' browsers would ask about. Rebuilding it before it is deployed…" ;;
    toolchain)
      echo "🔁 Plantoir has been updated since this site was built, so it is"
      echo "   building it again before it is deployed…" ;;
    clock)
      echo "🔁 This site's last build is dated later than now, so this computer's clock"
      echo "   has changed since and the site is being built again before it is deployed…" ;;
    *)
      echo "🔁 Something in this course has changed since its site was last built,"
      echo "   so the site is being built again before it is deployed…" ;;
  esac
  _TOOLCHAIN_EXTRA=()
  if [[ "$NON_INTERACTIVE" == "true" ]]; then _TOOLCHAIN_EXTRA+=(--non-interactive); fi
  if [[ -n "$REPORT_PREFLIGHT_CHANGES" ]]; then
    _TOOLCHAIN_EXTRA+=(--report-preflight-changes "$REPORT_PREFLIGHT_CHANGES")
  fi
  # The same image this run compares with, or the build would stamp another.
  if [[ -n "$OVERRIDE_IMAGE" ]]; then _TOOLCHAIN_EXTRA+=(--image "$OVERRIDE_IMAGE"); fi
  # `|| _rc=$?` for the reasons written at the preview rebuild below.
  _rc=0
  "${PREVIEW_CMD}" "$COURSE_CODE" "$SECTION_NUM" --build-only "${_TOOLCHAIN_EXTRA[@]+"${_TOOLCHAIN_EXTRA[@]}"}" || _rc=$?
  if [[ $_rc -ne 0 ]]; then
    if [[ $_rc -eq 3 ]]; then
      echo "❌ Could not rebuild this site before deploying it: it needed an answer."
      exit 3
    fi
    echo "❌ Could not rebuild this site before deploying it."
    exit 1
  fi
  # Written here, after the build succeeded, so a deploy typed in Terminal
  # is on the trail too: "why was this morning's deploy slow?" (#748 part 2).
  # contracts/shared-rules.json -> activityTrail.mustRecord."site built again
  # before deploying", one line per reason.
  case "$_REBUILD_FOR" in
    preview)
      note_on_the_trail "${COURSE_CODE}/${SECTION_NUM} · built the website again before deploying it — the last build was made by a preview" ;;
    toolchain)
      note_on_the_trail "${COURSE_CODE}/${SECTION_NUM} · built the website again before deploying it — Plantoir had been updated since it was last built" ;;
    clock)
      note_on_the_trail "${COURSE_CODE}/${SECTION_NUM} · built the website again before deploying it — its last build was dated later than now, so the computer's clock had changed" ;;
    *)
      note_on_the_trail "${COURSE_CODE}/${SECTION_NUM} · built the website again before deploying it — something in the course had changed since it was last built" ;;
  esac
fi

# -------------------- Publish to a local folder ------------------------
# The built site already sits on the host (the working folder is
# bind-mounted), so publishing to a folder is a host-side incremental
# sync — only changed files move, and files deleted from the site are
# deleted from the folder. Each section lands in its own subfolder so
# sections can never overwrite one another. Netlify is not involved.
# ---- #379: the published-pages record, for a folder publish --------------
# A folder publish never enters deploy.py, so it records here what deploy.py
# records after an upload: a copy of the build's own list of the pages the
# site shows, as a new fragment of the section's record
# (contracts/file-formats.json -> publishedPagesRecord). Only when the list
# belongs to the build the site folder holds (its buildId is .build-id's):
# a list from an earlier build is never taken for this site's. Plain cp and
# grep, no JSON handling in bash; any failure records nothing and publishes
# anyway, because the pages are already out.
# BEGIN record_published_pages
record_published_pages() {
  local built="$1" course="$2" section="$3" destination="$4"
  local listing="${built}/.visible-pages.json" id_file="${built}/.build-id"
  [[ -f "$listing" && -f "$id_file" ]] || return 0
  local current listed
  # `|| return 0` on both: under `set -euo pipefail` a list with no buildId
  # (grep finds nothing) or an unreadable .build-id would otherwise END the
  # launcher here — after the copy succeeded, before "Published" is said.
  current="$(tr -d '[:space:]' < "$id_file" 2>/dev/null)" || return 0
  listed="$(grep -o '"buildId": *"[^"]*"' "$listing" 2>/dev/null | head -n 1 | sed -e 's/^"buildId": *"//' -e 's/"$//')" || return 0
  [[ -n "$current" && "$current" == "$listed" ]] || return 0
  local folder="courses/${course}/.publish_state/section${section}.published-pages"
  mkdir -p "$folder" 2>/dev/null || return 0
  local name
  name="$(date -u +%Y%m%dT%H%M%SZ)-${destination}.json"
  if cp "$listing" "${folder}/.${name}.$$.tmp" 2>/dev/null; then
    mv -f "${folder}/.${name}.$$.tmp" "${folder}/${name}" 2>/dev/null || rm -f "${folder}/.${name}.$$.tmp"
  fi
  return 0
}
# END record_published_pages

# ---- What a folder deploy replaced (#1071 D1) ----
# The folder leg's PLANTOIR_DEPLOY_REPLACED: line, the same machine line
# deploy.py prints for Netlify and Cloudflare Pages: a folder has no
# versions, so before and after are null; `kept` is where the replaced and
# removed files were kept (null without --keep-replaced-in, or when keeping
# them failed, so a later Undo is refused rather than guessed), and `added`
# lists every file and folder the copy added, folders after their files.
#
# Kept by a dry run read BEFORE the copy, not by rsync's own --backup: on
# this Mac's rsync (openrsync, "rsync version 2.6.9 compatible", macOS 26)
# --backup makes --delete do nothing at all, measured 2026-12-13, so a page
# the teacher took down would have stayed published. The itemize codes
# differ too (openrsync `>f+++++++`, GNU rsync 3 `>f+++++++++`; openrsync
# "*deleting x", GNU "*deleting   x"), so both are read by shape.
_json_string() {
  local s="$1"
  s="${s//\\/\\\\}"
  s="${s//\"/\\\"}"
  s="${s//$'\t'/\\t}"
  s="${s//$'\n'/\\n}"
  s="${s//$'\r'/\\r}"
  printf '"%s"' "$s"
}

# keep_what_this_deploy_replaces <kept>: copies into <kept> every file the
# copy from FOLDER_SITE_HOST to TARGET_DIR is about to replace or remove, and
# makes every folder it is about to remove. Returns 1 if any of it fails.
# The globals by name, as the copy itself names them: test_coverage_tab.py
# holds every rsync here to copying the folder form alone into the target.
keep_what_this_deploy_replaces() {
  local into="${TARGET_DIR}" kept="$1" said line code path
  said="$(rsync -a --delete --itemize-changes --dry-run "${FOLDER_SITE_HOST}/" "${TARGET_DIR}/")" || return 1
  mkdir -p "$kept" || return 1
  while IFS= read -r line; do
    [[ -n "$line" ]] || continue
    if [[ "$line" == "*deleting"* ]]; then
      path="${line#\*deleting}"
      path="${path#"${path%%[! ]*}"}"
      if [[ "$path" == */ ]]; then
        mkdir -p "${kept}/${path%/}" || return 1
        continue
      fi
    else
      code="${line%% *}"
      path="${line#* }"
      case "$code" in
        ">f"*) ;;
        *) continue ;;
      esac
      # An added file has nothing to keep: every flag after ">f" is "+".
      if [[ "${code#>f}" =~ ^\++$ ]]; then continue; fi
    fi
    [[ -f "${into}/${path}" ]] || continue
    mkdir -p "$(dirname "${kept}/${path}")" || return 1
    cp -p "${into}/${path}" "${kept}/${path}" || return 1
  done <<< "$said"
  return 0
}

# print_what_the_folder_deploy_replaced <rsync's itemized output> <kept or "">
print_what_the_folder_deploy_replaced() {
  local said="$1" kept="$2" line code path added="" separator="" index
  local folders=()
  while IFS= read -r line; do
    [[ -n "$line" ]] || continue
    code="${line%% *}"
    path="${line#* }"
    if [[ "$code" =~ ^\>f\++$ ]]; then
      added="${added}${separator}$(_json_string "$path")"
      separator=","
    elif [[ "$code" =~ ^cd\++$ && "$path" != "./" ]]; then
      folders+=("${path%/}")
    fi
  done <<< "$said"
  # Deepest folder first, after every file, so taking them away in this
  # order empties each folder before it goes.
  for ((index=${#folders[@]}-1; index>=0; index--)); do
    added="${added}${separator}$(_json_string "${folders[$index]}")"
    separator=","
  done
  local kept_json="null"
  if [[ -n "$kept" ]]; then kept_json="$(_json_string "$kept")"; fi
  echo "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"local_folder\",\"before\":null,\"after\":null,\"kept\":${kept_json},\"added\":[${added}]}"
}

if [[ -n "$TO_FOLDER" ]]; then
  # A relative folder is taken from THIS working folder (line 5 already
  # cd'd here), and made a full path before anything reads it. Three
  # things go wrong with a relative one, all measured (GitHub issue #227):
  #   * rsync reads anything with a colon before its first slash as a
  #     REMOTE host: "out 26:27" became host "out 26", and "localhost:site"
  #     opened an ssh connection to this Mac — with a real host name it
  #     would copy the site to another machine. Both printed "Published".
  #   * mkdir reads a name starting with "-" as an option.
  #   * PUBLISHED_FOLDER= must be a path the app can open, and the app's
  #     own current folder is "/", not this one.
  # A full path starts with "/", so none of the three can happen to it.
  case "$TO_FOLDER" in
    /*) ;;
    *) TO_FOLDER="$(pwd)/${TO_FOLDER}" ;;
  esac
  TARGET_DIR="${TO_FOLDER%/}/section${SECTION_NUM}"
  mkdir -p "$TARGET_DIR" || {
    echo "❌ Cannot create the folder to deploy to:"
    echo "   $TARGET_DIR"
    exit 1
  }
  # A PREVIEW build must never reach a published site. Serve mode bakes a
  # live-reload client — new WebSocket('ws://localhost:<port>') — into every
  # page (how it is recognised: site_carries_preview_client, above), and on a
  # published site that script makes a student's browser ask
  # permission to "access other apps and services on this device".
  #
  # `deploy.py` already refuses this, but ONLY for Netlify and Cloudflare:
  # this branch publishes host-to-host and never enters the container, so
  # deploy.py never runs and the check was simply absent. The app's own
  # publish path is protected by BuildFreshness ("the built site was made by
  # a PREVIEW" forces a rebuild), which is why publishing to a folder from
  # the APP has always been safe and why this went unnoticed — but from the
  # command line, `./preview.sh CODE N` followed by `./deploy.sh CODE N
  # --to-folder …` shipped the live-reload client. Found 2026-09-05 by
  # publishing straight after a preview and looking at what came out: 230 of
  # 244 files carried it.
  # Detected across the whole HTML tree, not just the front page. Checking
  # only `index.html` was the asymmetry that made the guard incomplete: the
  # WAIT below already scans everything, precisely because a clean front page
  # can sit in front of stale preview pages — and detection reading only the
  # front page meant that exact state never triggered a rebuild at all, and was
  # published. Found by review on 2026-09-05, after the mixture had been
  # written up as real in the documentation without anyone noticing the
  # trigger could not see it.
  if site_carries_preview_client "${PUBLIC_DIR_HOST}"; then
    # Plain words (rule 1, #407): this said "bakes in a live-reload script".
    # deploy.ps1 took "adds live updating" first (#296); "before it is
    # deployed" rather than "for publishing", because publishing is marking a
    # page for the website, and this is the deploy.
    echo "🔁 This site was built by a preview, which adds live updating"
    echo "   that students' browsers would ask about. Rebuilding it before it is deployed…"
    # Forward the flag. Without it this rebuild is a SECOND way a scheduled
    # publish can meet a question nobody is there to answer: preview.sh has its
    # own course-code guard, and preview.sh has no `set -e`, so unattended it
    # would take the [Y/n] default and rebuild a DIFFERENT course — which this
    # script would then publish, successfully, against the wrong one.
    _PREVIEW_EXTRA=()
    if [[ "$NON_INTERACTIVE" == "true" ]]; then _PREVIEW_EXTRA+=(--non-interactive); fi
    if [[ -n "$REPORT_PREFLIGHT_CHANGES" ]]; then
      _PREVIEW_EXTRA+=(--report-preflight-changes "$REPORT_PREFLIGHT_CHANGES")
    fi
    # `|| _rc=$?`, and BOTH halves of that are load-bearing under this script's
    # `set -euo pipefail` (line 2). Two wrong shapes were shipped here in turn,
    # so both are written down:
    #
    #   if ! CMD; then _rc=$?          `!` in front of a pipeline makes the
    #                                  status the logical NOT, so `$?` is 0 and
    #                                  the -eq 3 test below could NEVER fire.
    #                                  Measured, bash 5.3.15:
    #                                    if ! f; then echo "$?"; fi   ->  0
    #
    #   CMD                            `set -e` aborts the whole script the
    #   _rc=$?                         instant CMD is non-zero, so `_rc=$?` is
    #                                  never reached and NOTHING is printed.
    #                                  Measured the same day: the guard line
    #                                  never ran and the script exited 3 in
    #                                  silence.
    #
    # An `||` list is exempt from `set -e`, and the right-hand side runs with
    # `$?` still holding the real code. Verified both ways in
    # scripts/test_deploy_non_interactive.py, which RUNS the comparison rather
    # than asserting a shape.
    _rc=0
    "${PREVIEW_CMD}" "$COURSE_CODE" "$SECTION_NUM" --build-only "${_PREVIEW_EXTRA[@]+"${_PREVIEW_EXTRA[@]}"}" || _rc=$?
    if [[ $_rc -ne 0 ]]; then
      if [[ $_rc -eq 3 ]]; then
        echo "❌ Could not rebuild this site before deploying it: it needed an answer."
        exit 3
      fi
      echo "❌ Could not rebuild this site before deploying it."
      exit 1
    fi
    # Without waiting here the publish ran against a directory that did not
    # yet hold the rebuilt site and copied NOTHING, reporting "Published: 0
    # file(s) updated" over an empty folder.
    #
    # That was FIRST blamed on the container's bind mount lagging, and that was
    # wrong: a rebuild takes about 3 seconds and the tree is clean the moment
    # it returns. The real cause was a preview still serving this section and
    # overwriting the rebuild — now stopped by `--build-only` itself. The wait
    # is kept because it is the honest post-condition either way.
    #
    # Waits on the real CONDITION rather than a guessed interval, and the
    # condition is the WHOLE TREE, not the front page.
    #
    # Checking only index.html was the first attempt and it was wrong in a way
    # that looked right: serve mode bakes the live-reload client into EVERY
    # page, the host mirror is replaced file by file, and the front page can be
    # clean while two hundred other pages are still the preview's. That
    # published a MIXTURE — a correct front page and stale pages behind it —
    # which is worse than publishing the preview wholesale, because the front
    # page looks fine. Caught by verify-deploy.sh on 2026-09-05, which fetches
    # what was published and reads it.
    #
    # HTML only. The live-reload client is only ever in a page, and the
    # SUCCESS condition is "no match anywhere" — which means every file is read
    # to the end. Without the filter that is a full pass over `public/`,
    # including every image the course embeds, over a bind mount, twice per
    # publish. Bounded, so a rebuild that produced nothing falls through to the
    # guard below rather than hanging.
    for ((_w=0; _w<150; _w++)); do
      if [[ -f "${PUBLIC_DIR_HOST}/index.html" ]] \
         && ! site_carries_preview_client "${PUBLIC_DIR_HOST}"; then
        break
      fi
      sleep 0.2
    done
    if site_carries_preview_client "${PUBLIC_DIR_HOST}"; then
      echo "❌ The rebuilt site still carries the preview's live updating."
      echo "   Nothing was deployed, rather than deploying pages students'"
      echo "   browsers would ask about."
      exit 1
    fi
    if [[ ! -f "${PUBLIC_DIR_HOST}/index.html" ]]; then
      echo "❌ The rebuilt site has not appeared. Nothing was deployed."
      exit 1
    fi
    # The same event as the rebuild above, in this reason's words (#768).
    note_on_the_trail "${COURSE_CODE}/${SECTION_NUM} · built the website again before deploying it — the last build was made by a preview"
  fi

  # The folder's form is written after public/, its id last of all, so it is
  # waited for in the same way (#849).
  for ((_w=0; _w<150; _w++)); do
    if folder_site_is_this_builds "$SECTION_DIR_HOST"; then break; fi
    sleep 0.2
  done
  if ! folder_site_is_this_builds "$SECTION_DIR_HOST"; then
    echo "❌ The rebuilt site has not appeared. Nothing was deployed."
    exit 1
  fi

  echo "📦 Deploying ${COURSE_CODE} section ${SECTION_NUM} to a folder…"
  # -a preserves what matters, --delete mirrors removals, and the
  # itemized output is counted so the teacher sees how little moved.
  #
  # rsync's OWN exit status decides, not the count. It used to be piped
  # straight into `grep -c … || true`, which threw the status away: a copy
  # that failed outright, or finished only in part (exit 23, 24 — a page
  # that could not be written, or a stale page --delete could not remove),
  # printed "Published" and PUBLISHED_FOLDER= all the same. A partial copy
  # is a FAILURE here on purpose: the page left behind may be one the
  # teacher took down. No PUBLISHED_FOLDER= line follows a failure, so the
  # app offers no folder to open. The sentence below is matched by the
  # app (app-rules.json -> failureExplanations), so keep its first line.
  # Kept before the copy, and only when the app asked (#1071 D1). Keeping
  # that fails leaves the deploy as it was and says kept: null.
  _kept_in=""
  if [[ -n "$KEEP_REPLACED_IN" ]]; then
    case "$KEEP_REPLACED_IN" in
      /*) _kept_in="$KEEP_REPLACED_IN" ;;
      *) _kept_in="$(pwd)/${KEEP_REPLACED_IN}" ;;
    esac
    keep_what_this_deploy_replaces "${_kept_in}" || _kept_in=""
  fi
  _rsync_rc=0
  _rsync_said="$(rsync -a --delete --itemize-changes "${FOLDER_SITE_HOST}/" "${TARGET_DIR}/")" || _rsync_rc=$?
  if [[ $_rsync_rc -ne 0 ]]; then
    echo "❌ Not every page could be copied into the deploy folder, so it is not up to date."
    echo "   Folder: ${TARGET_DIR}"
    echo "   (copy error ${_rsync_rc})"
    exit 1
  fi
  CHANGED_COUNT="$(printf '%s\n' "$_rsync_said" | grep -c '^[<>ch.]f' || true)"
  # After the copy succeeded, never before (#379).
  record_published_pages "$SECTION_DIR_HOST" "$COURSE_CODE" "$SECTION_NUM" "folder"
  print_what_the_folder_deploy_replaced "$_rsync_said" "$_kept_in"
  echo "✅ Deployed: ${CHANGED_COUNT} file(s) updated."
  echo "   Folder: ${TARGET_DIR}"
  echo "   Upload that folder to your web host however you prefer (e.g. SFTP)."
  # The app reads this line to offer the folder in Finder.
  echo "PUBLISHED_FOLDER=${TARGET_DIR}"
  exit 0
fi

# -------------------- macOS Keychain token handling --------------------
if [[ "$_DEPLOY_HOST_OS" != "mac" ]]; then
  echo "❌ This script targets macOS. On Windows, use: .\\deploy.ps1"
  exit 1
fi

# The token store's readers and writers, the checks and token_check_answer
# are defined above, before the course code is read, so the --token mode
# (#696) can use them without a course or a section.

# Best-effort account lookup, so that in the common case a teacher pastes a
# token and nothing else — the account ID is a 32-character hex string buried
# in the dashboard, and asking for it loses people.
#
# This is deliberately NOT treated as proof of validity. Tested against a real
# token: /accounts can answer success with an EMPTY list, because listing
# accounts is its own permission and a token scoped only to Pages need not
# carry it. Prints nothing to mean "ask", never "bad token".
#
# Through http_answer, so the token reaches curl on its standard input and is
# in no process's arguments (the fix review on #696, N2: until then `ps`
# showed this request's header for up to its 20 seconds). Only a 2xx is
# read, as curl -f's was.
discover_cf_account() {
  [[ -n "${1:-}" ]] || return 0
  local answer code
  answer="$(http_answer "https://api.cloudflare.com/client/v4/accounts" "$1")"
  code="${answer##*$'\n'}"
  [[ "$code" =~ ^2[0-9][0-9]$ ]] || return 0
  printf '%s' "${answer%$'\n'*}" \
    | python3 -c '
import json, sys
try:
    data = json.load(sys.stdin)
except Exception:
    sys.exit(0)
if data.get("success"):
    accounts = data.get("result") or []
    if accounts:
        print(accounts[0].get("id", ""), end="")
' || true
}

# Only reached when the token cannot name its own account and nothing was
# remembered. The app collects this in its own window instead, and passes
# it as --account, because a GUI deploy has no console to answer on.
#
# EVERYTHING THIS FUNCTION SAYS TO THE TEACHER GOES TO STDERR, and that is
# not tidiness. It is called as `CF_ACCOUNT="$(prompt_for_cf_account)"`, and
# a command substitution is a subshell that captures stdout — so its stdout
# is its RETURN VALUE and nothing else may go there. Measured 2026-09-09 by
# driving the real script through a pseudo-terminal (issue #129): with these
# on stdout the six-step "where to find your Account ID" block never
# appeared, and a teacher who mistyped the ID saw NOTHING AT ALL before the
# script exited 1 — they were asked to paste a code with no hint where it
# lives, and told nothing when it was wrong. Worse, on the SUCCESS path the
# caller got the instructions AND the id — 519 characters (521 bytes) where
# 32 were meant —
# which was then saved to the Keychain and handed to wrangler. Same trap as
# the refusal that issue #92 moved out to the call site; these two were left
# behind because nobody had run the script this far. `read -rp` already
# writes its prompt to stderr, so this puts the instructions where their own
# question is.
#
# deploy.ps1 never had this, and reaches the same place a different way:
# Read-CloudflareAccountId says both of these INSIDE the function too, but
# pipes them to `Out-Host` / `Write-Host`, which bypass the success stream
# that `$CF_ACCOUNT = Read-CloudflareAccountId` captures. PowerShell's host
# stream is doing exactly the job stderr does here, so after this fix the two
# launchers solve it the same way rather than differently.
prompt_for_cf_account() {
  cat >&2 <<'MSG'

One more thing from Cloudflare.

The token you just made is allowed to deploy, but not to look up which
Cloudflare account it belongs to — so the account's ID is needed as well.
This is the only time you will be asked for it.

  1. Open this page:  https://dash.cloudflare.com
  2. Choose "Workers & Pages" from the list on the left.
  3. Find "Account ID" on the right-hand side, and copy it.
     (It is also the long code in the address bar, just after
     dash.cloudflare.com/.)

MSG
  read -rp "Paste Cloudflare Account ID: " entered
  entered="$(printf '%s' "$entered" | tr -d '[:space:]' | tr '[:upper:]' '[:lower:]')"
  if [[ ! "$entered" =~ ^[0-9a-f]{32}$ ]]; then
    echo "❌ That doesn’t look like an Account ID (it should be 32 letters and digits)." >&2
    return 1
  fi
  printf '%s' "$entered"
}

# ---- Legacy token readers/migration helpers --------------------------

if [[ "${RESET_TOKEN}" == "true" && "$TARGET" == "cloudflare" ]]; then
  echo "🔒 Clearing saved Cloudflare token from Keychain…"
  delete_cf_token_keychain
  delete_cf_account_keychain
  echo "Done. Next deploy will ask for a new token."
  exit 0
fi

if [[ "${RESET_TOKEN}" == "true" && "$TARGET" == "github" ]]; then
  echo "🔒 Clearing saved GitHub token from Keychain…"
  delete_github_token_keychain
  echo "Done. Next deploy will ask for a new token."
  exit 0
fi

if [[ "${RESET_TOKEN}" == "true" ]]; then
  echo "🔒 Clearing saved Netlify token from Keychain…"
  delete_token_keychain
  if [[ -f "$TOKENS_FILE" ]]; then
    echo "🧹 Removing legacy Netlify entry from: $TOKENS_FILE"
    prune_legacy_netlify_entry
  fi
  echo "Done. Next run will prompt to create/paste a new token."
  exit 0
fi

# -------------------- Cloudflare token and account ---------------------
CF_TOKEN=""
CF_ACCOUNT=""
CF_TOKEN_TO_SAVE_AFTER_THE_CHECK="false"
# The token's end date this run read, for say_token_end: "none", a date, or
# empty when it was not read (#696).
CF_TOKEN_ENDS=""
if [[ "$TARGET" == "cloudflare" ]]; then
  CF_TOKEN="$(get_cf_token_keychain)"
  if [[ -n "$CF_TOKEN" ]]; then
    # Cleared only when Cloudflare SAYS no; kept when it could not be asked
    # (GitHub #716, above token_check_answer). The run stops there rather than
    # carrying on, because the upload needs the same connection and would only
    # fail later with a less useful message. The same answer carries the
    # token's end date (TOKEN_CHECK_SAYS_THE_END, #696 review M4), so the
    # deploy asks Cloudflare once.
    _saved_check="$(TOKEN_CHECK_SAYS_THE_END=true token_check_answer "$CLOUDFLARE_TOKEN_CHECK_URL" "$CF_TOKEN" "$CLOUDFLARE_TOKEN_ACCEPTED" "$CLOUDFLARE_TOKEN_REFUSED")"
    case "${_saved_check%% *}" in
      accepted)
        if [[ "$_saved_check" == "accepted "* ]]; then CF_TOKEN_ENDS="${_saved_check#accepted }"; fi
        ;;
      refused)
        echo "⚠️ The saved Cloudflare token no longer works, so it has been cleared."
        delete_cf_token_keychain
        delete_cf_account_keychain
        CF_TOKEN=""
        # The app forgets the end date it kept for that token (#926).
        echo "PLANTOIR_TOKEN_ENDS: cloudflare cleared"
        ;;
      *)
        echo "❌ Plantoir could not reach Cloudflare to check the saved token, so this section was not deployed there."
        echo "   The token is still saved. Check that this computer is online, then try again in a few minutes."
        exit 1
        ;;
    esac
  fi
  if [[ -z "$CF_TOKEN" ]]; then
    assert_not_kept_in_settings "Cloudflare token"
    cat <<'MSG'

Connect to Cloudflare.

Cloudflare hosts this section's website for free, and it needs to know that
the deploys are coming from you. It does that with an API token — a long
code that acts like a password made just for this app. Creating one takes
about two minutes, and you will not be asked again: it is saved securely on
this computer.

  1. Open this page:  https://dash.cloudflare.com/profile/api-tokens
     (Sign in if you are asked to.)
  2. Choose "Create Token", then "Create Custom Token".
  3. Name it something you will recognise later, such as "Class websites".
  4. Give it ONE permission, chosen from the three dropdowns:
     Account  ->  Cloudflare Pages  ->  Edit
  5. Under "Account Resources", choose "Include" and then your own account
     by name. A token that names no account cannot deploy anything, and
     what you get back if you skip this does not mention accounts at all.
  6. Under "TTL", set the end date to after the end of your school year —
     next July is a safe choice — or leave it with no end date. An expired
     token stops your deploys working. The next deploy then says the saved
     token no longer works, and clears it.
  7. Choose "Continue to summary", then "Create Token".
  8. Copy the long code Cloudflare shows you — it is only shown once — and
     paste it below. Nothing appears as you paste; that is normal.

MSG
    assert_can_ask cloudflareToken "Paste Cloudflare token" "Deploy this section once from Plantoir, where you can paste it. It is saved afterwards."
    read -rsp "Paste Cloudflare token: " cf_pasted; echo
    # The paste rule (#696, deployTokens.paste) before anything is sent.
    if ! tidy_pasted_token "$cf_pasted"; then
      cf_pasted=""
      say_token_not_saved "$TOKEN_PASTE_PROBLEM" "Cloudflare"
      exit 1
    fi
    cf_pasted="$TIDIED_TOKEN"
    TIDIED_TOKEN=""
    _paste_answer=0
    validate_cf_token "$cf_pasted" || _paste_answer=$?
    if [[ "$_paste_answer" == "2" ]]; then
      cf_pasted=""
      say_token_not_saved tokenNotChecked "Cloudflare"
      exit 1
    fi
    if [[ "$_paste_answer" != "0" ]]; then
      cf_pasted=""
      echo "❌ Cloudflare did not accept that token."
      echo "   Check that it has the 'Cloudflare Pages - Edit' permission, then try again."
      exit 1
    fi
    CF_TOKEN="$cf_pasted"
    CF_TOKEN_ENDS="$PASTED_TOKEN_ENDS"
    cf_pasted=""
    # A section (or a course's shared unit plans) that has deployed to
    # Cloudflare before is checked against its own project BEFORE the token
    # is saved (#696, second ruling; review I2 for the plans): the project is
    # looked up in the account, which is only known below, so saving waits
    # until then. Nothing deployed yet means nothing to check, and the token
    # is saved at once, as it always was.
    if this_deploy_has_a_marker cloudflare; then
      CF_TOKEN_TO_SAVE_AFTER_THE_CHECK="true"
    else
      set_cf_token_keychain "$CF_TOKEN" || { say_token_not_saved couldNotSave "Cloudflare"; exit 1; }
      echo "✅ Saved token to macOS Keychain (service: ${CF_KEYCHAIN_SERVICE})."
    fi
  fi

  # The app collected it from the teacher, which beats any guess made here;
  # otherwise let the token name its own account, then fall back to what was
  # remembered last time, and only then ask. An empty discovery is never
  # treated as a bad token — it just means the question has to be asked once.
  if [[ -n "$ACCOUNT_ARG" ]]; then
    CF_ACCOUNT="$(printf '%s' "$ACCOUNT_ARG" | tr -d '[:space:]' | tr '[:upper:]' '[:lower:]')"
    set_cf_account_keychain "$CF_ACCOUNT"
  fi
  if [[ -z "$CF_ACCOUNT" ]]; then CF_ACCOUNT="$(discover_cf_account "$CF_TOKEN")"; fi
  # What was remembered is CHECKED before it is trusted, and this is a repair
  # rather than a belt-and-braces. Until 2026-09-09 prompt_for_cf_account
  # printed its instructions to stdout while the call site captured stdout, so
  # a teacher who answered correctly had the whole instruction block AND their
  # id — 519 characters (521 bytes) where 32 were meant — written here by
  # set_cf_account_keychain. Fixing the printing does not help them: this line
  # would hand the same blob back on every later run, the question would never
  # be asked again, and wrangler would keep being given nonsense. Two released
  # versions (v1.0.0, v1.1.0) can have done this, so the entry has to be
  # examined rather than assumed good.
  #
  # Anything that is not 32 hex characters is discarded and the entry removed,
  # which drops through to asking the question again — the state the teacher
  # would have been in had the bug never happened. Deliberately silent about
  # the repair: "your saved Account ID was wrong" invites a support question
  # about something already put right, and the next line asks for it anyway.
  if [[ -z "$CF_ACCOUNT" ]]; then
    _remembered="$(get_cf_account_keychain)"
    if [[ "$_remembered" =~ ^[0-9a-f]{32}$ ]]; then
      CF_ACCOUNT="$_remembered"
    elif [[ -n "$_remembered" ]]; then
      delete_cf_account_keychain
    fi
  fi
  if [[ -z "$CF_ACCOUNT" ]]; then
    # GUARDED HERE, not inside prompt_for_cf_account, and that is the whole
    # point. The function's output is CAPTURED — `$( )` is a subshell — so a
    # refusal printed in there goes into $CF_ACCOUNT instead of onto the
    # screen, and its `exit 3` exits the subshell, leaving `|| exit 1` to
    # report an ordinary failure. Nothing printed, wrong exit code, and the
    # launchd wrapper the mac is being asked to build would read it as an
    # ordinary failure and leave no note. Found by review; the other three
    # guards in this file are at the top level and are unaffected.
    assert_not_kept_in_settings "Cloudflare Account ID"
    assert_can_ask cloudflareAccountID "Paste Cloudflare Account ID" "Add your Cloudflare Account ID in Plantoir ▸ Settings ▸ Deploying, then deploy again."
    CF_ACCOUNT="$(prompt_for_cf_account)" || exit 1
    set_cf_account_keychain "$CF_ACCOUNT"
  fi

  # The token pasted above, checked against this deploy's own project now
  # that the account is known, and saved only if it can reach it.
  if [[ "$CF_TOKEN_TO_SAVE_AFTER_THE_CHECK" == "true" ]]; then
    check_the_pasted_token_for_this_deploy cloudflare "$CF_TOKEN" "$CF_ACCOUNT"
    set_cf_token_keychain "$CF_TOKEN" || { say_token_not_saved couldNotSave "Cloudflare"; exit 1; }
    echo "✅ Saved token to macOS Keychain (service: ${CF_KEYCHAIN_SERVICE})."
  fi
  say_token_end "$CF_TOKEN_ENDS"
fi

# -------------------- GitHub token (#669) -------------------------------
GITHUB_TOKEN_FOR_THIS_DEPLOY=""
if [[ "$TARGET" == "github" ]]; then
  GITHUB_TOKEN_FOR_THIS_DEPLOY="$(get_github_token_keychain)"
  if [[ -n "$GITHUB_TOKEN_FOR_THIS_DEPLOY" ]]; then
    # Cleared only when GitHub SAYS no, as the other two are (GitHub #716).
    _github_check="$(github_token_check "$GITHUB_TOKEN_FOR_THIS_DEPLOY")"
    case "$_github_check" in
      accepted*) say_token_end "${_github_check#accepted }" github ;;
      refused)
        echo "⚠️ The saved GitHub token no longer works, so it has been cleared."
        delete_github_token_keychain
        GITHUB_TOKEN_FOR_THIS_DEPLOY=""
        # The app forgets the end date it kept for that token (#926, #1275).
        say_token_end cleared github
        ;;
      *)
        echo "❌ Plantoir could not reach GitHub to check the saved token, so this section was not deployed there."
        echo "   The token is still saved. Check that this computer is online, then try again in a few minutes."
        exit 1
        ;;
    esac
  fi
  if [[ -z "$GITHUB_TOKEN_FOR_THIS_DEPLOY" ]]; then
    assert_not_kept_in_settings "GitHub token"
    # The sheet's words: shared-rules.json -> githubPages.words.
    cat <<MSG

Add your GitHub token

GitHub keeps each class website in a repository, its word for a folder of
files. This token lets Plantoir make them for you.

The website’s files can be seen by anyone on GitHub. A page you hide later
may still be found there.

This token can also read, change or delete any other repository you own,
private ones too. Keep it private, as you would a password.

  1. Open this page, and sign in if you are asked to:
     $(github_token_link "$(date +%Y-%m-%d)")
     Most of the form is already filled in, with an end date
     $(github_token_ends "$(date +%Y-%m-%d)"). After that date, deploys stop
     until you make a new token.
  2. Under “Repository access”, choose “All repositories”. Plantoir makes a
     new repository for each section, and GitHub lets a token make
     repositories only with this choice.
  3. Choose “Generate token”.
  4. Copy the long code GitHub shows you before you leave that page.
  5. Paste it below. Nothing appears as you paste; that is normal.

MSG
    assert_can_ask githubToken "Paste GitHub token" "Deploy this section once from Plantoir, where you can paste it. It is saved afterwards."
    read -rsp "Paste GitHub token: " github_pasted; echo
    if ! tidy_pasted_token "$github_pasted"; then
      github_pasted=""
      say_token_not_saved "$TOKEN_PASTE_PROBLEM" "GitHub"
      exit 1
    fi
    github_pasted="$TIDIED_TOKEN"
    TIDIED_TOKEN=""
    _github_check="$(github_token_check "$github_pasted")"
    case "$_github_check" in
      accepted*) ;;
      refused)
        github_pasted=""
        echo "❌ GitHub did not accept that token. Nothing was saved."
        exit 1
        ;;
      *)
        github_pasted=""
        say_token_not_saved tokenNotChecked "GitHub"
        exit 1
        ;;
    esac
    check_the_pasted_token_for_this_deploy github "$github_pasted" ""
    set_github_token_keychain "$github_pasted" || { say_token_not_saved couldNotSave "GitHub"; exit 1; }
    GITHUB_TOKEN_FOR_THIS_DEPLOY="$github_pasted"
    github_pasted=""
    echo "✅ Saved token to macOS Keychain (service: ${GITHUB_KEYCHAIN_SERVICE})."
    say_token_end "${_github_check#accepted }" github
  fi
fi

# Where a GitHub deploy keeps the website it replaces, as the website builder
# names it: it sees this folder's courses and nothing beside them.
KEEP_IN_THE_BUILDER=""
if [[ "$TARGET" == "github" && -z "$TO_FOLDER" && -n "$KEEP_REPLACED_IN" ]]; then
  _courses_here="$(cd courses && pwd -P)"
  mkdir -p "$KEEP_REPLACED_IN" 2>/dev/null || true
  _kept_here="$(cd "$KEEP_REPLACED_IN" 2>/dev/null && pwd -P || true)"
  if [[ "$_kept_here" != "$_courses_here"/* ]]; then
    echo "❌ --keep-replaced-in with --target github takes a folder inside courses. Nothing was deployed."
    exit 1
  fi
  KEEP_IN_THE_BUILDER="/teaching/courses/${_kept_here#"$_courses_here"/}"
fi

# -------------------- Netlify token ------------------------------------
# Left unindented, as in deploy.ps1, so this long-standing block stays
# readable beside its Windows twin.
TOKEN=""
if [[ "$TARGET" == "netlify" ]]; then
TOKEN="$(get_token_keychain || true)"
if [[ -n "$TOKEN" ]]; then
  # Cleared only when Netlify SAYS no, as Cloudflare's is (GitHub #716).
  case "$(token_check_answer "$NETLIFY_TOKEN_CHECK_URL" "$TOKEN" "$NETLIFY_TOKEN_ACCEPTED" "$NETLIFY_TOKEN_REFUSED")" in
    accepted)
      ;;
    refused)
      echo "⚠️ The saved Netlify token no longer works, so it has been cleared."
      delete_token_keychain
      TOKEN=""
      ;;
    *)
      say_netlify_was_not_reached
      exit 1
      ;;
  esac
fi

# With no token in the store, the one a folder's old tokens file still holds
# is moved there, whichever of its two forms it is in (#923, #926). Read and
# judged once: a yes moves it, a no says so, and no answer keeps the file and
# stops, because not heard is not refused. The file is emptied only after the
# store has the token, so a store that refuses to keep it loses nothing.
if [[ -z "$TOKEN" && -f "$TOKENS_FILE" ]]; then
  _old_token="$(old_tokens_file_token)"
  if [[ -z "$_old_token" ]]; then
    echo "ℹ️ Legacy tokens file found, but no Netlify token key detected."
  else
    _paste_answer=0
    validate_token "$_old_token" || _paste_answer=$?
    if [[ "$_paste_answer" == "2" ]]; then
      _old_token=""
      say_netlify_was_not_reached
      exit 1
    elif [[ "$_paste_answer" != "0" ]]; then
      echo "⚠️ Legacy token value found, but it is invalid."
    else
      set_token_keychain "$_old_token" || { _old_token=""; say_token_not_saved couldNotSave "Netlify"; exit 1; }
      TOKEN="$_old_token"
      echo "🔐 Migrated Netlify token into macOS Keychain."
      prune_legacy_netlify_entry
    fi
  fi
  _old_token=""
fi

# If still no token, prompt user to create one (quote-safe via here-doc)
if [[ -z "$TOKEN" ]]; then
  assert_not_kept_in_settings "Netlify token"
  cat <<'MSG'

Connect to Netlify.

Netlify hosts this section's website for free, and it needs to know that the
deploys are coming from you. It does that with an access token — a long
code that acts like a password made just for this app. Creating one takes
about a minute, and you will not be asked again: it is saved securely on
this computer.

  1. Open this page:
     https://app.netlify.com/user/applications#personal-access-tokens
     (Sign in if you are asked to.)
  2. Choose "New access token".
  3. Describe it as something you will recognise later, such as
     "Class websites".
  4. Change the expiry — it starts at 7 days. Set a date after the end of
     your school year: next July is a safe choice. Choose "No expiration"
     instead if it is offered. An expired token stops your deploys working.
     The next deploy then says the saved token no longer works, and clears
     it.
  5. Choose "Generate token", then copy the long code Netlify shows you —
     it is only shown once.
  6. Paste it below. Nothing appears as you paste; that is normal.

MSG
  echo ""
  assert_can_ask netlifyToken "Paste Netlify token" "Deploy this section once from Plantoir, where you can paste it. It is saved afterwards."
  read -rsp "Paste Netlify token: " pasted; echo
  # The paste rule (#696, deployTokens.paste) before anything is sent.
  if ! tidy_pasted_token "$pasted"; then
    pasted=""
    say_token_not_saved "$TOKEN_PASTE_PROBLEM" "Netlify"
    exit 1
  fi
  pasted="$TIDIED_TOKEN"
  TIDIED_TOKEN=""
  _paste_answer=0
  validate_token "$pasted" || _paste_answer=$?
  if [[ "$_paste_answer" == "2" ]]; then
    pasted=""
    say_token_not_saved tokenNotChecked "Netlify"
    exit 1
  fi
  if [[ "$_paste_answer" != "0" ]]; then
    pasted=""
    echo "❌ Token invalid (Netlify rejected it). Please try again."
    exit 1
  fi
  # A section that has deployed to Netlify before is checked against its
  # own site BEFORE the token is saved (#696, second ruling): a token from
  # another account cannot see it, and deploy.py would make a new site at
  # a new address and report success. Its marker is the one deploy.py
  # reads, the old place in the built site included (review I2).
  check_the_pasted_token_for_this_deploy netlify "$pasted" ""
  set_token_keychain "$pasted" || { say_token_not_saved couldNotSave "Netlify"; exit 1; }
  TOKEN="$pasted"
  echo "✅ Saved token to macOS Keychain (service: ${KEYCHAIN_SERVICE})."
fi
fi

# -------------------- A unit plan's username and password (#709) --------
# A protected share asks colleagues for a username and password before any
# page opens. They are the teacher's choice, kept in the Keychain as one item
# per course (across school years, so a colleague keeps one password):
# service containerized-quartz-unit-plan, account <folder id>/<COURSE>, secret
# username:password. The rules are contracts/shared-rules.json ->
# unitPlanning.share.credential. They reach the website builder through a
# pipe into a file only the user can read, which share_plan.py deletes as soon
# as it has read it; never in any program's arguments (#922: saved by
# keychain_save_secret, as the tokens are), never an environment variable,
# never printed.
PLAN_KEYCHAIN_SERVICE="containerized-quartz-unit-plan"
PLAN_KEYCHAIN_ACCOUNT="${WORKDIR_ID}/${COURSE_CODE}"
PLAN_CRED=""
PLAN_SHARE_PROTECTED="false"

get_plan_credential_keychain() {
  /usr/bin/security find-generic-password -s "$PLAN_KEYCHAIN_SERVICE" -a "$PLAN_KEYCHAIN_ACCOUNT" -w 2>/dev/null || true
}
set_plan_credential_keychain() {
  keychain_save_secret "$PLAN_KEYCHAIN_SERVICE" "$PLAN_KEYCHAIN_ACCOUNT" "$1"
}
delete_plan_credential_keychain() {
  /usr/bin/security delete-generic-password -s "$PLAN_KEYCHAIN_SERVICE" -a "$PLAN_KEYCHAIN_ACCOUNT" >/dev/null 2>&1 || true
}

# The school year a share is for: the year it began, rolling over on
# 1 August (unitPlanning.share.schoolYear), worked out HERE on the Mac's own
# clock and handed to share_plan.py, so a share late on 31 July is not given
# another year by the website builder's clock, which is UTC.
the_plans_school_year() {
  local year month
  year="$(date +%Y)"
  month="$(date +%m)"
  if (( 10#$month >= 8 )); then echo "$year"; else echo "$((year - 1))"; fi
}

# Whether the year's marker last asked for protection: a share with neither
# --protect nor --remove-password keeps it (modeCases). Plain grep, no JSON
# reader: share_plan.py writes the marker with json.dumps, one key a line.
# BEGIN the_plans_were_protected
the_plans_were_protected() {
  local marker="$1"
  [[ -f "$marker" ]] || return 1
  grep -Eq '"asked"[[:space:]]*:[[:space:]]*"protected"' "$marker" 2>/dev/null && return 0
  grep -Eq '"protected"[[:space:]]*:[[:space:]]*true' "$marker" 2>/dev/null
}
# END the_plans_were_protected

ask_for_the_plan_credential() {
  local username password hushed="false"
  # Run by the app, the password may be typed the moment its question shows:
  # the teacher gave it with the username (#1019). `read -s` hushes the
  # terminal only after it has shown the question, which is too late
  # (measured: most such passwords appeared in the console), so the terminal
  # is hushed here, before either question is named. That terminal is the
  # app's own and goes with this run, however it ends, a Cancel included. One
  # a person types in is left as it always was.
  if [[ "${PLANTOIR_RUN_BY_APP:-}" == "1" ]] && stty -echo 2>/dev/null; then hushed="true"; fi
  assert_can_ask unitPlanUsername "Choose a username for these unit plans" "Share these unit plans once from Plantoir, where you can choose a username and password. They are saved afterwards." course "$COURSE_CODE"
  echo ""
  echo "Colleagues will be asked for this username and password before the plans open."
  echo "Choose ones made for them, not the password to your own accounts."
  # Both without echo, so neither reaches the console the teacher is reading
  # (review LOW), and with IFS= so a password is kept exactly as typed,
  # spaces at either end included.
  IFS= read -rsp "Choose a username for these unit plans: " username; echo
  while [[ ! "$username" =~ ^[A-Za-z0-9._-]{1,32}$ ]]; do
    name_the_question unitPlanUsername course "$COURSE_CODE"
    IFS= read -rsp "Please choose a username of 1 to 32 letters, digits, dots, dashes or underscores: " username; echo
  done
  name_the_question unitPlanPassword course "$COURSE_CODE"
  IFS= read -rsp "Choose a password for these unit plans (8 to 64 characters): " password; echo
  while ! printf '%s' "$password" | LC_ALL=C grep -Eq '^[ -~]{8,64}$'; do
    name_the_question unitPlanPassword course "$COURSE_CODE"
    IFS= read -rsp "Please choose a password of 8 to 64 letters, digits, spaces or symbols: " password; echo
  done
  if [[ "$hushed" == "true" ]]; then stty echo 2>/dev/null || true; fi
  PLAN_CRED="${username}:${password}"
  # Never saved here. A share saves it once the plans' address uses it (#833,
  # review L3), so a first share that fails leaves no Keychain item behind;
  # Change Password's --password-only saves it as the last thing it does, so
  # one that is cancelled changes nothing (#1153).
  PLAN_CRED_TO_SAVE="$PLAN_CRED"
}

save_the_plan_credential() {
  if [[ -z "$PLAN_CRED_TO_SAVE" ]]; then return 0; fi
  set_plan_credential_keychain "$PLAN_CRED_TO_SAVE"
  PLAN_CRED_TO_SAVE=""
  echo "✅ Saved the username and password for these unit plans in the macOS Keychain."
}

if [[ "$PLANS_MODE" == "true" ]]; then
  if [[ -z "$PLAN_YEAR" ]]; then PLAN_YEAR="$(the_plans_school_year)"; fi
  PLAN_MARKER_HOST="courses/${COURSE_CODE}/.cloudflare_sites/plans-${PLAN_YEAR}.json"
  # A putting back (#992) sends no password, so it asks for none.
  if [[ "$PLAN_STOP" != "true" && "$PLAN_PUT_BACK" != "true" ]]; then
    if [[ "$PLAN_PROTECT" == "true" ]]; then
      PLAN_SHARE_PROTECTED="true"
    elif [[ "$PLAN_REMOVE_PASSWORD" != "true" ]] && the_plans_were_protected "$PLAN_MARKER_HOST"; then
      PLAN_SHARE_PROTECTED="true"
    fi
    if [[ "$PLAN_SHARE_PROTECTED" == "true" ]]; then
      if [[ "$PLAN_CHANGE_PASSWORD" != "true" ]]; then
        PLAN_CRED="$(get_plan_credential_keychain)"
      fi
      if [[ -z "$PLAN_CRED" ]]; then
        ask_for_the_plan_credential
        PLAN_CRED_ASKED_NOW="true"
      fi
    elif [[ "$PLAN_CHANGE_PASSWORD" == "true" ]]; then
      echo "❌ --change-password is for unit plans shared with a password: add --protect."
      exit 1
    fi
  fi
fi

# ==================== Container runtime (Colima) ====================
# Docker Desktop is no longer required. This script uses Colima
# (https://github.com/abiosoft/colima), a free, open-source container
# runtime for macOS, and installs/starts it automatically as needed.
# Any already-working Docker engine (including Docker Desktop) is used as-is.

_wait_for_docker() {
  local tries="${1:-30}"
  local i
  for ((i=0; i<tries; i++)); do
    docker info >/dev/null 2>&1 && return 0
    sleep 2
  done
  return 1
}

# ---- Tools install themselves; nothing is asked of the teacher --------
# Everything the toolchain needs on the host — Colima, Lima, the Docker
# CLI, and BuildKit — is installed as static binaries into the app's own
# space under Application Support: copied out of the Mac app when it carries
# them (Apple silicon, since GitHub #312), downloaded and checked otherwise.
# No Homebrew, no administrator rights. Tools already on the machine
# (Homebrew installs included) are used as-is.
TOOLS_DIR="$HOME/Library/Application Support/Plantoir/tools"
export PATH="$TOOLS_DIR/bin:$PATH"

# >>> GETTING-READY TURN BLOCK >>> — identical in setup.sh, preview.sh and
# deploy.sh, extracted between these two markers by
# scripts/test_getting_ready_turn.py, which checks the three copies agree and
# runs the real thing against every case in contracts/app-rules.json →
# builderWarmUp.turnCases. Keep the markers, and keep the three copies the same.
#
# ---- One launcher at a time gets the website builder ready -------------
# Starting the builder's virtual machine and building the website builder are
# the two slow, network-hungry steps, and two launchers doing either at once
# is never useful: two first starts fight over one virtual machine, and two
# builds of one recipe download the same ~340 MB twice. Since Plantoir began
# getting the builder ready in the BACKGROUND at first launch (bundle B), a
# teacher who clicks Create or Preview while that is still going is exactly
# this case, so the rule is structural here rather than something the app has
# to remember: whoever holds the turn goes first, and everyone else waits for
# it, then finds the builder ready and builds nothing.
#
# The turn is a folder, because `mkdir` either makes it or fails, atomically,
# on every Mac. Inside it is the holder's process id. A turn whose holder is
# no longer running — a launcher that was killed, a Mac that went to sleep
# and was restarted — is taken over rather than waited on for ever, and so is
# one whose id now belongs to a process started after the turn was taken, or
# one older than a ceiling; a turn with no id in it yet is given a minute. It is handed back as soon
# as the builder is ready (never held through a build or a publish), and on
# any exit. A waiting launcher says so once, after a couple of seconds, so a
# turn held for a moment says nothing at all.
READY_TURN="${HOME%/}/Library/Application Support/Plantoir/getting-ready.turn"
READY_TURN_IS_OURS=""
READY_TURN_SEEN_HOLDER=""
READY_TURN_PAUSE="${READY_TURN_PAUSE:-2}"

READY_TURN_CEILING="${READY_TURN_CEILING:-7200}"

# How many seconds a process has been running, from `ps -o etime=`
# ([[dd-]hh:]mm:ss), or nothing when there is no such process.
seconds_a_process_has_run() {
  local elapsed days=0 hours=0 minutes=0 seconds=0 rest first second third
  elapsed="$(ps -o etime= -p "$1" 2>/dev/null | tr -d ' ')"
  [[ -n "$elapsed" ]] || return 1
  rest="$elapsed"
  if [[ "$rest" == *-* ]]; then
    days="${rest%%-*}"
    rest="${rest#*-}"
  fi
  IFS=: read -r first second third <<<"$rest"
  if [[ -n "$third" ]]; then
    hours="$first"; minutes="$second"; seconds="$third"
  else
    minutes="$first"; seconds="$second"
  fi
  echo $(( 10#$days * 86400 + 10#$hours * 3600 + 10#$minutes * 60 + 10#$seconds ))
}

# True when the turn's holder has gone: its process is not running; or the
# process with its id STARTED AFTER the turn was taken, so the id has been
# reused by something else; or the turn is older than the ceiling (two hours
# by default — no builder takes that long to get ready); or it never wrote its
# id and the turn is more than a minute old. Without the middle two, a holder
# that died uncleanly and whose id a long-lived process later reused would be
# waited on for as long as that process lives — a scheduled publish included.
the_ready_turn_is_abandoned() {
  local made now age running
  made="$(stat -f %m "$READY_TURN" 2>/dev/null || echo 0)"
  now="$(date +%s)"
  age=$((now - made))
  READY_TURN_SEEN_HOLDER="$(cat "$READY_TURN/pid" 2>/dev/null || true)"
  if [[ -n "$READY_TURN_SEEN_HOLDER" ]]; then
    if ! kill -0 "$READY_TURN_SEEN_HOLDER" 2>/dev/null; then
      return 0
    fi
    if [[ "$age" -gt "$READY_TURN_CEILING" ]]; then
      return 0
    fi
    running="$(seconds_a_process_has_run "$READY_TURN_SEEN_HOLDER" || true)"
    if [[ -n "$running" && $((running + 5)) -lt "$age" ]]; then
      return 0
    fi
    return 1
  fi
  [[ "$age" -gt 60 ]]
}

take_the_ready_turn() {
  if [[ -n "$READY_TURN_IS_OURS" ]]; then
    return 0
  fi
  mkdir -p "$(dirname "$READY_TURN")" 2>/dev/null || true
  local waited=0
  while ! mkdir "$READY_TURN" 2>/dev/null; do
    if the_ready_turn_is_abandoned; then
      # Moved aside before it is removed, and only if it is still the one
      # just judged abandoned, so two launchers taking over at once cannot
      # remove a turn a third has just taken.
      if [[ "$(cat "$READY_TURN/pid" 2>/dev/null || true)" == "$READY_TURN_SEEN_HOLDER" ]]; then
        mv "$READY_TURN" "$READY_TURN.gone.$$" 2>/dev/null && rm -rf "$READY_TURN.gone.$$"
      fi
      continue
    fi
    if [[ "$waited" -eq 1 ]]; then
      # Carries the words the app's progress bar matches (TaskMilestones:
      # "Building your website builder"), so a waiting Create or Preview
      # shows the step it is really waiting on. Plain words only (rule 1).
      echo "⏳ Building your website builder — this Mac is already getting it ready, so this waits for that to finish…"
    fi
    waited=$((waited + 1))
    sleep "$READY_TURN_PAUSE"
  done
  printf '%s\n' "$$" > "$READY_TURN/pid"
  READY_TURN_IS_OURS=1
  # The work leases a deploy.sh took before this (#829) are given back by
  # this one trap too, since a later `trap … EXIT` replaces an earlier one.
  trap 'give_back_the_ready_turn; if declare -F give_back_the_work_leases >/dev/null; then give_back_the_work_leases || true; fi' EXIT
}

give_back_the_ready_turn() {
  if [[ -z "$READY_TURN_IS_OURS" ]]; then
    return 0
  fi
  if [[ "$(cat "$READY_TURN/pid" 2>/dev/null || true)" == "$$" ]]; then
    rm -rf "$READY_TURN"
  fi
  READY_TURN_IS_OURS=""
}
# The website builder named here is on this Mac: write its name down where the
# app reads which builder is ready (contracts/app-rules.json ->
# builderWarmUp.record, #836). Every launcher does it, whoever started it, so
# the app's line about a longer scheduled deploy goes after any preview or
# deploy. Moved into place whole, and only when the name changed, so the app's
# watch on the folder hears of a change once. Never stops the run.
note_the_builder_is_ready() {
  local record="${HOME%/}/Library/Application Support/Plantoir/getting-ready/ready-for.txt"
  [[ "$1" == teaching-quartz:src-* ]] || return 0
  if [[ "$(cat "$record" 2>/dev/null || true)" == "$1" ]]; then
    return 0
  fi
  mkdir -p "$(dirname "$record")" 2>/dev/null || return 0
  if printf '%s\n' "$1" 2>/dev/null > "$record.$$"; then
    mv -f "$record.$$" "$record" 2>/dev/null || rm -f "$record.$$"
  fi
  return 0
}
# <<< GETTING-READY TURN BLOCK <<<
take_the_ready_turn

# >>> FIRST-RUN BLOCK >>> From this line to the bare `ensure_container_runtime`
# below, this text is IDENTICAL in setup.sh, preview.sh and deploy.sh.
# AppRulesContractTests (the three copies agree, and no printed line names the
# machinery) and scripts/test_helper_bootstrap.py (every case in
# contracts/app-rules.json → helperBootstrap, run for real) both read it from
# this line, so keep the line as it is.
#
# Pinned versions, bumped deliberately with toolchain updates. A bump reaches
# a Mac that already has Plantoir's copies too: the install stamp below
# records the versions it installed, and a different set is replaced on the
# next start of the website builder (GitHub #312).
COLIMA_VERSION="v0.10.3"
LIMA_VERSION="2.2.0"
DOCKER_CLI_VERSION="29.7.2"
BUILDX_VERSION="v0.36.1"
# What each download must hash to, for BOTH kinds of Mac (GitHub #312).
# Nothing was checked before #312. A download that does not match is deleted
# and treated as a failed download, so nothing half-verified is installed.
# Taken from the files themselves on 2026-09-26 and cross-checked against
# Lima's SHA256SUMS and Colima's .sha256sum (Docker publishes no checksums for
# these two). Bump each pair with its version; mac-app/Vendor/fetch-helpers.sh
# reads the Apple-silicon ones from here rather than keeping its own.
LIMA_SHA256_ARM64="bbdef91774885a0d05f7b048c4eb89ae2bcf3a0c252ae7ca7934e63df76d93c3"
LIMA_SHA256_X86_64="0d6f99c19f6e4bc3c92730c4c29d929e6927f0cb0a0ba1a84383367135a8ff31"
COLIMA_SHA256_ARM64="980ad8bf61a4ca370243f4cb41401a61276dcd2c2502bee7b9b86f9250169f34"
COLIMA_SHA256_X86_64="3082737fe8a98afda11cba7d9a20b6e56fe80c6153464beda04bec630758770b"
DOCKER_CLI_SHA256_ARM64="b8683ed19d1f06048a496f9b8429e2c71d0b088d475b7487c054ea3666c02a3c"
DOCKER_CLI_SHA256_X86_64="fb1f1aa7ac7af4364165b9eadfda92e96c8ced508fca74f53079719891367438"
BUILDX_SHA256_ARM64="214cdc36788602862dbc82b523d58648b4585c7b0ff95218b0817c44db5573d7"
BUILDX_SHA256_X86_64="52a39ee4012d18f83373656712102ebda55656121dcdabbbb1ccfbd41b7debe8"
# The website builder's starting disk, which the Mac app carries for Apple
# silicon (GitHub #312). It is the file COLIMA_VERSION itself downloads on a
# first start: Colima has its SHA-512 compiled in and refuses any other, so
# bumping Colima usually means bumping these four as well — fetch-helpers.sh
# refuses a pair that does not agree.
VM_IMAGE_RELEASE="v0.10.4"
VM_IMAGE_NAME="ubuntu-24.04-minimal-cloudimg-arm64-docker.raw.gz"
VM_IMAGE_SHA256="1fc0354f4f99734ce3886628cc7af8b0437c1a1d391b126bd09cba0df35ee53f"
VM_IMAGE_SHA512="32242674b046b5057e60c4aba334b51e3665f05412cda89ed081cc2de153ae5c41f6b105b5c442cbe48d78e2cc21e9ba1950e406b6fb4fc2fd1dd2259240abbd"
# Colima's size, computed from this Mac rather than pinned.
#
# The old fixed 2 CPUs / 4 GB was chosen for an 8 GB machine and then applied
# to every machine, so a 48 GB Mac built its site with the same sliver as a
# laptop. These are deliberately NOT the whole machine: the teacher is using
# the Mac while a build runs, so half the cores and a third of the RAM, with
# the old values as the floor — an 8 GB Mac gets exactly what it gets today.
_colima_cpus() {
  local host_cpu cpus
  host_cpu=$(sysctl -n hw.ncpu 2>/dev/null || echo 2)
  cpus=$(( host_cpu / 2 ))
  [ "$cpus" -lt 2 ] && cpus=2
  [ "$cpus" -gt 6 ] && cpus=6
  echo "$cpus"
}

_colima_memory_gb() {
  local host_bytes host_gb mem
  host_bytes=$(sysctl -n hw.memsize 2>/dev/null || echo 8589934592)
  host_gb=$(( host_bytes / 1073741824 ))
  mem=$(( host_gb / 3 ))
  [ "$mem" -lt 4 ] && mem=4
  [ "$mem" -gt 12 ] && mem=12
  echo "$mem"
}
# Colima may already exist, sized by an earlier Plantoir or by another
# toolchain that shares it. Two rules keep that civil:
#
#   1. Only ever ASK FOR MORE. A teacher (or another tool) who gave Colima
#      extra room keeps it; we never shrink somebody else's VM.
#   2. Only while it is STOPPED. Resizing means recreating the VM, which
#      would take down containers that other toolchains are using.
#
# Prints the flags to add to `colima start`, or nothing when it is already
# big enough.
_colima_growth_flags() {
  local current_cpus current_memory_gb wanted_cpus wanted_memory_gb
  read -r current_cpus current_memory_gb <<< "$(
    colima list 2>/dev/null | awk '$1=="default" { gsub(/GiB/, "", $5); print $4, $5 }'
  )"

  # No VM yet: the caller's first-start path handles sizing.
  [ -z "${current_cpus:-}" ] && return 0

  wanted_cpus=$(_colima_cpus)
  wanted_memory_gb=$(_colima_memory_gb)

  # Non-numeric memory (a MiB-sized VM, say) counts as smaller than anything.
  case "$current_memory_gb" in
    ''|*[!0-9]*) current_memory_gb=0 ;;
  esac
  case "$current_cpus" in
    ''|*[!0-9]*) current_cpus=0 ;;
  esac

  [ "$wanted_cpus" -le "$current_cpus" ] && wanted_cpus="$current_cpus"
  [ "$wanted_memory_gb" -le "$current_memory_gb" ] && wanted_memory_gb="$current_memory_gb"

  if [ "$wanted_cpus" -gt "$current_cpus" ] || [ "$wanted_memory_gb" -gt "$current_memory_gb" ]; then
    echo "--cpu $wanted_cpus --memory $wanted_memory_gb"
  fi
}




# ---- Where the helper programs come from (GitHub #312) ------------------
#
# The Mac app carries Apple-silicon copies of all four programs AND the
# website builder's starting disk, in Plantoir.app/Contents/Resources/helpers,
# and says where through PLANTOIR_BUNDLED_HELPERS. Nothing else sets it: a
# launcher typed at the command line, or run on an Intel Mac, downloads as it
# always has. The copies are INSTALLED into TOOLS_DIR and run from there,
# never from inside the app — the app can move, be renamed or be replaced by
# an update while the website builder is running, and anything written inside
# it would make every later update a full download instead of a small one.
# Why each rule is the way it is: documentation/03-launcher-scripts.md →
# "Where the helper programs come from".
#
# `.installed` in TOOLS_DIR is the install stamp: the pins line below, where
# the copies came from, and the SHA-256 of each program as installed. It is
# read as three separate questions, and ONLY for Plantoir's own copies — a
# program found anywhere else (Homebrew, a developer's own) is used as it is:
#   - different: the stamp's pins are not this launcher's, so a version
#     bump reaches a Mac that already has tools;
#   - damaged: a program no longer hashes to what was installed;
#   - unrecorded: no stamp at all (every Mac set up before #312). Replaced
#     from the app's copy when there is one; otherwise left exactly as it is,
#     which is the rule every launcher followed before the stamp existed.

# The line the stamp and the app's MANIFEST are compared on.
_helper_pins() {
  echo "pins ${COLIMA_VERSION} ${LIMA_VERSION} ${DOCKER_CLI_VERSION} ${BUILDX_VERSION} ${VM_IMAGE_SHA512}"
}

# The same versions as one word, for the line the app reads.
_helper_pins_word() {
  printf 'colima=%s,lima=%s,docker=%s,buildx=%s\n' "$COLIMA_VERSION" "$LIMA_VERSION" "$DOCKER_CLI_VERSION" "$BUILDX_VERSION"  # never shown to a teacher: a field of a PLANTOIR_ line the app reads
}

_helper_arch() {
  if [[ "$(uname -m)" == "arm64" ]]; then echo "arm64"; else echo "x86_64"; fi
}

# The pinned SHA-256 of one download for this Mac: `_helper_sha256 LIMA`.
_helper_sha256() {
  local name="${1}_SHA256_ARM64"
  if [[ "$(_helper_arch)" != "arm64" ]]; then name="${1}_SHA256_X86_64"; fi
  echo "${!name}"
}

# What each program brings with it, as paths inside TOOLS_DIR and inside the
# app's copy alike.
_helper_paths() {
  local tool
  for tool in "$@"; do
    case "$tool" in
      colima) echo "bin/colima" ;;  # never shown to a teacher: a path its caller captures with $( )
      limactl) echo "bin/limactl bin/lima share/lima" ;;  # never shown to a teacher: a path its caller captures with $( )
      docker) echo "bin/docker" ;;  # never shown to a teacher: a path its caller captures with $( )
      buildx) echo "cli-plugins/docker-buildx" ;;  # never shown to a teacher: a path its caller captures with $( )
    esac
  done
}

# The files the stamp vouches for: the programs themselves, not Lima's data.
_helper_stamped_paths() {
  local tool
  for tool in "$@"; do
    case "$tool" in
      colima) echo "bin/colima" ;;  # never shown to a teacher: a path its caller captures with $( )
      limactl) echo "bin/limactl bin/lima" ;;  # never shown to a teacher: a path its caller captures with $( )
      docker) echo "bin/docker" ;;  # never shown to a teacher: a path its caller captures with $( )
    esac
  done
}

# The "<sha256>  <path>" lines of a MANIFEST or stamp for the given paths; a
# directory path takes every file under it.
_helper_hash_lines() {
  local list="$1"
  shift
  awk -v wanted="$*" '
    BEGIN { count = split(wanted, prefix, " ") }
    length($1) == 64 && substr($0, 65, 2) == "  " {
      path = substr($0, 67)
      for (i = 1; i <= count; i++) {
        if (path == prefix[i] || index(path, prefix[i] "/") == 1) { print; next }
      }
    }' "$list"
}

# True when every one of the given paths has a line in the list, and the
# files under $1 still hash to what it says.
_helper_hashes_hold() {
  local folder="$1" list="$2" path lines
  shift 2
  for path in "$@"; do
    if ! grep -q "^[0-9a-f]*  ${path}\(/.*\)\{0,1\}$" "$list"; then
      return 1
    fi
  done
  lines="$(_helper_hash_lines "$list" "$@")"
  if [[ -z "$lines" ]]; then
    return 1
  fi
  (cd "$folder" && echo "$lines" | shasum -a 256 -c --status) >/dev/null 2>&1
}

# Why the app's own copy cannot be used for the given programs, as one word,
# or nothing when it can.
_bundle_problem() {
  local bundle="${PLANTOIR_BUNDLED_HELPERS:-}"
  if [[ -z "$bundle" || ! -f "$bundle/MANIFEST" ]]; then
    echo "none-in-app"
    return 0
  fi
  if ! grep -qx "arch $(_helper_arch)" "$bundle/MANIFEST"; then
    echo "other-arch"
    return 0
  fi
  # A copy of other versions is refused, even one that matches its own
  # MANIFEST: an app built before a re-fetch carries the old programs.
  if ! grep -qxF "$(_helper_pins)" "$bundle/MANIFEST"; then
    echo "bundle-check-failed"
    return 0
  fi
  if [[ $# -gt 0 ]]; then
    # shellcheck disable=SC2046  # the paths have no spaces, by construction
    if ! _helper_hashes_hold "$bundle" "$bundle/MANIFEST" $(_helper_paths "$@"); then
      echo "bundle-check-failed"
    fi
  fi
  return 0
}

# Copies the given programs out of the app into a staging folder, strips the
# browser's quarantine mark from the COPIES (never from the app), and checks
# the copies against the app's MANIFEST.
_stage_from_bundle() {
  local staging="$1" bundle="${PLANTOIR_BUNDLED_HELPERS:-}" path
  shift
  for path in $(_helper_paths "$@"); do
    mkdir -p "$staging/$(dirname "$path")"
    if ! cp -Rc "$bundle/$path" "$staging/$path" 2>/dev/null; then
      return 1
    fi
  done
  xattr -dr com.apple.quarantine "$staging" 2>/dev/null || true
  # shellcheck disable=SC2046
  _helper_hashes_hold "$staging" "$bundle/MANIFEST" $(_helper_paths "$@")
}

_download() {
  local url="$1" destination="$2" expected="$3" label="$4" actual=""
  echo "📦 Downloading ${label}…"
  if curl -fsSL --retry 3 -o "$destination" "$url"; then
    actual="$(shasum -a 256 "$destination" 2>/dev/null | awk '{ print $1 }')"
    if [[ -n "$expected" && "$actual" == "$expected" ]]; then
      return 0
    fi
  fi
  rm -f "$destination"
  echo "❌ Could not download ${label}."
  echo "   An internet connection is needed for this one-time setup."
  return 1
}

# Downloads the given programs into a staging folder, each checked against
# its pinned SHA-256 before anything is unpacked.
_stage_downloads() {
  local staging="$1" arch lima_arch docker_arch buildx_arch tool
  shift
  arch="$(_helper_arch)"
  if [[ "$arch" == "arm64" ]]; then
    lima_arch="arm64"; docker_arch="aarch64"; buildx_arch="arm64"
  else
    lima_arch="x86_64"; docker_arch="x86_64"; buildx_arch="amd64"
  fi
  mkdir -p "$staging/bin" || return 1
  # In the order the teacher is told about them: 1 of 4, 2 of 4, and so on.
  for tool in limactl colima docker buildx; do
    case " $* " in
      *" $tool "*) ;;
      *) continue ;;
    esac
    case "$tool" in
      limactl)
        _download "https://github.com/lima-vm/lima/releases/download/v${LIMA_VERSION}/lima-${LIMA_VERSION}-Darwin-${lima_arch}.tar.gz" "$staging/lima.tar.gz" "$(_helper_sha256 LIMA)" "what your website builder needs (1 of 4)" || return 1
        tar xzf "$staging/lima.tar.gz" -C "$staging" || return 1
        # The manuals and notes are not needed, and the notes hold a link
        # that moving file by file would follow.
        rm -rf "$staging/lima.tar.gz" "$staging/share/doc" "$staging/share/man"
        ;;
      colima)
        _download "https://github.com/abiosoft/colima/releases/download/${COLIMA_VERSION}/colima-Darwin-${arch}" "$staging/bin/colima" "$(_helper_sha256 COLIMA)" "what your website builder needs (2 of 4)" || return 1
        chmod +x "$staging/bin/colima" || return 1
        ;;
      docker)
        _download "https://download.docker.com/mac/static/stable/${docker_arch}/docker-${DOCKER_CLI_VERSION}.tgz" "$staging/docker.tar.gz" "$(_helper_sha256 DOCKER_CLI)" "what your website builder needs (3 of 4)" || return 1
        tar xzf "$staging/docker.tar.gz" -C "$staging" || return 1
        mv -f "$staging/docker/docker" "$staging/bin/docker" || return 1
        rm -rf "$staging/docker" "$staging/docker.tar.gz"
        ;;
      buildx)
        mkdir -p "$staging/cli-plugins" || return 1
        _download "https://github.com/docker/buildx/releases/download/${BUILDX_VERSION}/buildx-${BUILDX_VERSION}.darwin-${buildx_arch}" "$staging/cli-plugins/docker-buildx" "$(_helper_sha256 BUILDX)" "what your website builder needs (4 of 4)" || return 1
        chmod +x "$staging/cli-plugins/docker-buildx" || return 1
        ;;
    esac
  done
  # Every file each program brings is there: an archive laid out differently
  # after a version bump must not install half a program (#312 review L3).
  for tool in "$@"; do
    for path in $(_helper_paths "$tool"); do
      if [[ ! -e "$staging/$path" ]]; then
        echo "❌ Could not set up what your website builder needs."
        return 1
      fi
    done
  done
}

# Moves every file of a staging folder into place, one rename each, so a
# program that is running keeps the copy it started with.
_move_into_place() {
  local staging="$1" destination="$2" file
  for file in $(cd "$staging" && find . -type f); do
    file="${file#./}"
    mkdir -p "$destination/$(dirname "$file")"
    mv -f "$staging/$file" "$destination/$file" || return 1
  done
}

# Rewrites the stamp: the pins, where this install came from, and the hash of
# every program of Plantoir's that it can vouch for — the ones just installed,
# and the ones an up-to-date stamp already vouched for.
_write_stamp() {
  local how="$1" stamp="$TOOLS_DIR/.installed" next tool carried="" sources=""
  shift
  next="$TOOLS_DIR/.installed.next.$$"
  for tool in colima limactl docker; do
    case " $* " in
      *" $tool "*)
        sources="${sources}source ${tool} ${how}"$'\n'
        ;;
      *)
        if [[ -f "$stamp" ]] && grep -qxF "$(_helper_pins)" "$stamp"; then
          sources="${sources}$(grep "^source ${tool} " "$stamp" || true)"$'\n'
          # shellcheck disable=SC2046
          carried="${carried}$(_helper_hash_lines "$stamp" $(_helper_stamped_paths "$tool"))"$'\n'
        fi
        ;;
    esac
  done
  {
    _helper_pins
    # Where EACH program came from, so a report never calls a downloaded
    # program one from inside Plantoir because a later install was.
    printf '%s' "$sources" | grep -v '^$' || true
    printf '%s' "$carried" | grep -v '^$' || true
    # shellcheck disable=SC2046
    (cd "$TOOLS_DIR" && shasum -a 256 $(_helper_stamped_paths "$@"))
  } > "$next"
  mv -f "$next" "$stamp"
}

# Installs the given programs into TOOLS_DIR, from the app's copy or by
# downloading, and says so on the line the app reads. $1 is bundled or
# downloaded; $2 is the reason the app's copy was not used, when it was not.
_install_helpers() {
  local how="$1" why_not="$2" staging
  shift 2
  staging="$(mktemp -d "$TOOLS_DIR/.staging.XXXXXX")" || return 1
  if [[ "$how" == "bundled" ]]; then
    if ! _stage_from_bundle "$staging" "$@"; then
      rm -rf "$staging"
      return 1
    fi
  elif ! _stage_downloads "$staging" "$@"; then
    rm -rf "$staging"
    return 1
  fi
  if ! _move_into_place "$staging" "$TOOLS_DIR"; then
    rm -rf "$staging"
    return 1
  fi
  rm -rf "$staging"
  _write_stamp "$how" "$@"
  return 0
}

_note_helpers_installed() {
  local how="$1" why="$2" why_not="$3" which
  shift 3
  which="$(echo "$*" | tr ' ' ',')"
  if [[ "$how" == "bundled" ]]; then
    echo "PLANTOIR_HELPERS_INSTALLED: ${how} ${why} ${which} $(_helper_pins_word)"
  else
    echo "PLANTOIR_HELPERS_INSTALLED: ${how} ${why} ${which} $(_helper_pins_word) ${why_not}"
  fi
}

# Says, on the line the app reads, what one install did for each reason.
_note_helper_groups() {
  local how="$1" why_not="$2" missing="$3" different="$4" damaged="$5" unrecorded="$6"
  # shellcheck disable=SC2086  # word lists, by construction
  if [[ -n "$missing" ]]; then _note_helpers_installed "$how" missing "$why_not" $missing; fi
  # shellcheck disable=SC2086
  if [[ -n "$different" ]]; then _note_helpers_installed "$how" different "$why_not" $different; fi
  # shellcheck disable=SC2086
  if [[ -n "$damaged" ]]; then _note_helpers_installed "$how" damaged "$why_not" $damaged; fi
  # shellcheck disable=SC2086
  if [[ -n "$unrecorded" ]]; then _note_helpers_installed "$how" unrecorded "$why_not" $unrecorded; fi
  return 0
}

# True when the stamp has a line for every file the program brings.
_helper_stamp_lists() {
  local stamp="$1" path
  for path in $(_helper_stamped_paths "$2"); do
    if ! grep -q "^[0-9a-f]\{64\}  ${path}$" "$stamp"; then
      return 1
    fi
  done
  return 0
}

ensure_local_tools() {
  mkdir -p "$TOOLS_DIR/bin"
  local stamp="$TOOLS_DIR/.installed" tool where missing="" ours="" different="" damaged="" unrecorded="" why_not

  # Which programs are Plantoir's to look after: the ones not on this Mac
  # at all, and the ones in its own folder. Anything else is used as found.
  for tool in colima limactl docker; do
    where="$(command -v "$tool" 2>/dev/null || true)"
    if [[ -z "$where" ]]; then
      missing="${missing} ${tool}"
    elif [[ "$where" == "$TOOLS_DIR/bin/$tool" ]]; then
      ours="${ours} ${tool}"
    fi
  done

  # The stamp's three questions, program by program. A program the stamp
  # has no line for is unrecorded, not damaged: nothing says what it was.
  if [[ -n "$ours" ]]; then
    if [[ -f "$stamp" ]] && ! grep -qxF "$(_helper_pins)" "$stamp"; then
      different="$ours"
    else
      for tool in $ours; do
        if [[ ! -f "$stamp" ]] || ! _helper_stamp_lists "$stamp" "$tool"; then
          unrecorded="${unrecorded} ${tool}"
        # shellcheck disable=SC2046
        elif ! _helper_hashes_hold "$TOOLS_DIR" "$stamp" $(_helper_stamped_paths "$tool"); then
          damaged="${damaged} ${tool}"
        fi
      done
    fi
  fi

  # shellcheck disable=SC2086  # word lists, by construction
  why_not="$(_bundle_problem $missing $different $damaged $unrecorded)"
  if [[ -n "$unrecorded" && -n "$why_not" ]]; then
    # No copy of Plantoir's own to replace them with: keep what works.
    unrecorded=""
    # shellcheck disable=SC2086
    why_not="$(_bundle_problem $missing $different $damaged)"
  fi
  if [[ -z "${missing}${different}${damaged}${unrecorded}" ]]; then
    ensure_buildx
    return 0
  fi

  if [[ -z "$why_not" ]]; then
    echo "📦 Getting what your website builder needs ready…"
    # shellcheck disable=SC2086
    if _install_helpers bundled "" $missing $different $damaged $unrecorded; then
      _note_helper_groups bundled "" "$missing" "$different" "$damaged" "$unrecorded"
      ensure_buildx
      return 0
    fi
    why_not="bundle-check-failed"
    unrecorded=""
  fi
  if [[ -z "${missing}${different}${damaged}" ]]; then
    ensure_buildx
    return 0
  fi

  # shellcheck disable=SC2086
  if _install_helpers downloaded "$why_not" $missing $different $damaged; then
    _note_helper_groups downloaded "$why_not" "$missing" "$different" "$damaged" ""
  elif [[ -n "$missing" ]]; then
    exit 1
  else
    # Only a refresh failed: the copies already here still work.
    echo "   Carrying on with what is already on this Mac."
  fi

  ensure_buildx
}

# BuildKit is what builds the image. Without the plugin the build silently
# degrades to the legacy builder, which corrupts the export-scripts layer.
#
# Installed only when `docker buildx version` fails, and outside the stamp:
# it lives in ~/.docker/cli-plugins, which Docker Desktop and Homebrew share.
# A link there is theirs, and is never replaced (GitHub #312).
ensure_buildx() {
  if docker buildx version >/dev/null 2>&1; then
    return 0
  fi
  local plugins="$HOME/.docker/cli-plugins" staging="" why_not
  if [[ -L "$plugins/docker-buildx" ]]; then
    return 0
  fi
  if ! mkdir -p "$plugins" 2>/dev/null || ! staging="$(mktemp -d "$plugins/.staging.XXXXXX" 2>/dev/null)"; then
    echo "❌ Could not set up what your website builder needs."
    exit 1
  fi
  why_not="$(_bundle_problem buildx)"
  if [[ -z "$why_not" ]]; then
    if _stage_from_bundle "$staging" buildx && mv -f "$staging/cli-plugins/docker-buildx" "$plugins/docker-buildx"; then
      rm -rf "$staging"
      _note_helpers_installed bundled missing "" buildx
      return 0
    fi
    why_not="bundle-check-failed"
  fi
  if ! _stage_downloads "$staging" buildx || ! mv -f "$staging/cli-plugins/docker-buildx" "$plugins/docker-buildx"; then
    rm -rf "$staging"
    exit 1
  fi
  rm -rf "$staging"
  _note_helpers_installed downloaded missing "$why_not" buildx
}

# Creates the website builder's virtual machine on a first start. With the
# app's copy of its starting disk it starts from that file (about half a
# minute, nothing downloaded); without one, or when that start fails for ANY
# reason, it starts the way it always has, which downloads the disk. Colima
# checks the file's SHA-512 itself, so a damaged copy is refused in a second
# and the plain start heals it (measured, GitHub #312).
_create_the_builder() {
  local started="$SECONDS" seed="" how="" log status_file
  if [[ -z "$(_bundle_problem)" && -f "${PLANTOIR_BUNDLED_HELPERS:-}/vm/${VM_IMAGE_NAME}" ]]; then
    seed="${PLANTOIR_BUNDLED_HELPERS}/vm/${VM_IMAGE_NAME}"
  fi
  if [[ -n "$seed" ]]; then
    echo "   This takes about a minute."
    log="$(mktemp "${TMPDIR:-/tmp}/plantoir-first-start.XXXXXX")"
    status_file="${log}.status"
    # Shown as it happens, and kept, so a refusal can be told from a failure.
    {
      if colima start --cpu "$(_colima_cpus)" --memory "$(_colima_memory_gb)" --vm-type vz --disk-image "$seed" 2>&1; then
        echo "0" > "$status_file"
      else
        echo "1" > "$status_file"
      fi
    } | tee "$log"
    if [[ "$(cat "$status_file" 2>/dev/null || true)" == "0" ]]; then
      how="seeded"
    elif grep -qi "checksum mismatch" "$log"; then
      how="seed-refused-then-downloaded"
    else
      how="seed-failed-then-downloaded"
    fi
    rm -f "$log" "$status_file"
  fi
  if [[ "$how" != "seeded" ]]; then
    echo "   About 350 MB is downloaded once; this can take several minutes."
    # vz is macOS's own virtualization — no extra software needed, unlike
    # the qemu default.
    if colima start --cpu "$(_colima_cpus)" --memory "$(_colima_memory_gb)" --vm-type vz; then
      how="${how:-downloaded}"
    else
      # The wait and the restart below say what happens next.
      how=""
    fi
  fi
  if [[ -n "$how" ]]; then
    echo "PLANTOIR_BUILDER_CREATED: ${how} $((SECONDS - started))"
  fi
  return 0
}

ensure_container_runtime() {
  # Fast path: any working Docker daemon means there is nothing to do —
  # beyond making sure BuildKit is present to build with.
  if command -v docker >/dev/null 2>&1 && docker info >/dev/null 2>&1; then
    ensure_buildx
    return 0
  fi

  # A Mac that can never run the builder is told at once, before anything is
  # downloaded or waited for (GitHub #969): inside most virtual machines macOS
  # says 0 here. The app reads the first line word for word, and says why
  # (BuilderTrouble.swift). A Mac that gives no answer goes on as before.
  if [[ "$(sysctl -n kern.hv_support 2>/dev/null || true)" == "0" ]]; then
    echo "❌ This Mac can't run the website builder."
    echo "   Open your working folder in Plantoir on another Mac."
    exit 1
  fi

  # Set when this run starts the builder's virtual machine; preview.sh's
  # reach check reads it (GitHub #234). The same line is in all three
  # launchers so that their copies of this function stay identical.
  THIS_RUN_STARTED_THE_BUILDER=1

  # "Setting up this Mac" is a progress marker the app matches word for word
  # (contracts/app-rules.json → milestones); keep those four words. It is not
  # "a one-time step": quitting Plantoir stops this machinery when nothing else
  # is using it, so it happens again after such a quit (GitHub #228).
  echo "🐳 Setting up this Mac…"
  ensure_local_tools

  if [[ ! -d "$HOME/.colima/default" ]]; then
    # What is being set up here is Colima's Linux virtual machine; the
    # teacher is told only what it is FOR (GitHub #263, rule 1).
    echo "🚀 First start: setting up your website builder ($(_colima_cpus) CPUs · $(_colima_memory_gb) GB of memory)."
    _create_the_builder
  else
    # The app's friendlyPhase matches "Starting the website builder" (#228).
    echo "▶️  Starting the website builder…"
    # A refused start must not end the run here (`set -e` in setup.sh and
    # deploy.sh): the wait and the restart below come next, then the words
    # the app reads (GitHub #969).
    # shellcheck disable=SC2046  # deliberate word splitting: these are flags
    colima start $(_colima_growth_flags) || true
  fi

  # The app's friendlyPhase matches "Waiting for the website builder" (#263).
  echo "⏳ Waiting for the website builder to be ready…"
  _wait_for_docker 30 && return 0

  # Colima can report the VM as running while its Docker daemon is dead
  # (common after sleep or an unclean shutdown); a plain start no-ops in
  # that state. Force a clean restart and wait again.
  #
  # For a developer: Colima is shared by any other Colima-based toolchains on
  # this Mac, so this restart takes their containers down too; they come back
  # afterwards only if configured to. This used to be printed; since #263 the
  # console speaks to a teacher, who has nothing else using it
  # (documentation/03-launcher-scripts.md).
  echo "🔁 The website builder isn't answering yet — restarting it…"
  colima stop --force >/dev/null 2>&1 || true
  if [[ -d "$HOME/.colima/default" ]]; then
    colima start >/dev/null 2>&1 || true
  else
    # Nothing survived a failed first start, so this start creates it: at
    # Plantoir's size, never Colima's default (#312 review L2).
    colima start --cpu "$(_colima_cpus)" --memory "$(_colima_memory_gb)" --vm-type vz >/dev/null 2>&1 || true
  fi
  _wait_for_docker 60 && return 0

  # For a developer, the by-hand recovery is
  #   colima stop --force && colima start
  # then re-run this launcher. A teacher is told to restart, which is what
  # cleared the wedged builder in #225.
  # The app reads this line word for word (BuilderTrouble.swift, #969).
  echo "❌ The website builder did not start."
  echo "   Restart this Mac, then try again."
  exit 1
}

# Set by ensure_container_runtime when this run starts the builder (#234).
THIS_RUN_STARTED_THE_BUILDER=""
ensure_container_runtime
# ====================================================================
# A publish builds the website builder only when it has to make a workspace,
# much later (run_container_with_mount), so the turn is handed back here and
# taken again there, rather than held through the publish.
give_back_the_ready_turn

# -------------------- Mount-aware container handling --------------------
HOST_COURSES="$(pwd)/courses"

# ---------------- Remove superseded website-builder images ----------------
# The image tag is a hash of the build recipe, so every recipe change mints a
# new tag and orphans the previous one. Nothing used to remove them, and an
# orphan never comes back on its own: a school year of Plantoir updates would
# leave a teacher a pile of images they have never heard of, and no way to
# connect "my disk is full" to this app.
#
# Deliberately narrow, because Docker here is SHARED with other projects: only
# 'teaching-quartz:src-*' tags are ever considered, never a blanket prune, and
# any tag a container still references is left alone. Removing one of these
# costs a rebuild and not data — the recipe is bundled — so the only real risk
# is touching somebody else's image, which is what the filters are for.
#
# The build cache is deliberately NOT touched: 'docker builder prune' is global
# with no per-project filter, so it would throw away other projects' cache too.
# Clearing that stays a by-hand job.
prune_superseded_images() {
  local keep_tag="$1"
  local tag
  # Refuse to run unless the tag just built is itself one of ours. With
  # --image the caller can point $IMAGE at anything (verify.sh advertises
  # exactly that), and then "keep everything except $keep_tag" would mean
  # "delete every teaching-quartz tag on the machine", including the current
  # one of every other working folder.
  [[ "$keep_tag" == teaching-quartz:src-* ]] || return 0
  local age_text
  while read -r tag age_text; do
    [[ -z "$tag" ]] && continue
    [[ "$tag" == teaching-quartz:src-* ]] || continue
    [[ "$tag" == "$keep_tag" ]] && continue
    if [[ -n "$(docker ps -aq --filter "ancestor=$tag" 2>/dev/null || true)" ]]; then
      continue
    fi
    # Leave anything built in the last day alone. The container check above is
    # a point-in-time read, and a folder that is mid-recreate (container
    # removed, replacement not yet run) references nothing for a second or
    # two — long enough for a build finishing in ANOTHER folder to delete the
    # image it is about to start. It also stops two folders on different
    # recipes from deleting each other's image on every switch, which would
    # cost a multi-minute, network-dependent rebuild each time.
    # Docker's own age column decides this, and deliberately so. The obvious
    # alternative — inspect '{{.Created}}' and compare timestamps — is a trap:
    # that field comes back in LOCAL time WITH an offset ("...T14:17:14-04:00"),
    # not the UTC "...Z" it looks like, so comparing it against a UTC cutoff is
    # silently wrong by the offset, in whichever direction the machine sits
    # from Greenwich. ('docker images --filter since=' is no help either — it
    # takes an image NAME, not a duration; the duration filters belong to
    # 'docker image prune', the blanket command this must never use.)
    #
    # Anything still measured in hours or minutes is left alone. Docker says
    # "N hours ago" up to 48 hours, so the guard is at least one day and in
    # practice up to two — erring long, which is the safe direction.
    case "$age_text" in
      *day*|*week*|*month*|*year*) ;;
      *) continue ;;
    esac
    docker rmi "$tag" >/dev/null 2>&1 || true
  done < <(docker images --filter 'reference=teaching-quartz:src-*' \
             --format '{{.Repository}}:{{.Tag}} {{.CreatedSince}}' 2>/dev/null || true)
}

ensure_image_present() {
  if docker image inspect "$IMAGE" >/dev/null 2>&1; then
    note_the_builder_is_ready "$IMAGE"
    return 0
  fi
  # Building is the one slow step this can take, so it takes the turn for it
  # (GETTING-READY TURN BLOCK) and asks again once it has it: a launcher that
  # held the turn may have just built this very image.
  take_the_ready_turn
  if docker image inspect "$IMAGE" >/dev/null 2>&1; then
    note_the_builder_is_ready "$IMAGE"
    give_back_the_ready_turn
    return 0
  fi
  if [[ -z "$BUILD_CONTEXT" ]]; then
    echo "❌ No local image named '$IMAGE'."  # never shown to a teacher: reached only with --image, which the app never passes
    echo "   Build it first, e.g.: docker buildx build --load -t $IMAGE ."  # never shown to a teacher: reached only with --image, which the app never passes
    exit 1
  fi
  # The size is said only when there is no earlier website builder on this
  # Mac: a rebuild after an update reuses most of what the first one fetched
  # (measured for #1254 on 2027-01-01: 755 MB in all, and about four minutes
  # on a busy M4 Pro; documentation/02).
  if [[ -z "$(docker images -q --filter 'reference=teaching-quartz:*' 2>/dev/null || true)" ]]; then
    echo "🧱 Building your website builder — the first time downloads about 750 MB and takes a few minutes…"
  else
    echo "🧱 Building your website builder — the first time takes a few minutes…"
  fi
  local build_cmd=(docker buildx build --load)
  if ! docker buildx version >/dev/null 2>&1; then
    build_cmd=(env DOCKER_BUILDKIT=1 docker build)
  fi
  local build_started="$SECONDS"
  if "${build_cmd[@]}" --progress=plain -t "$IMAGE" "$BUILD_CONTEXT"; then
    echo "✅ Website builder built."
    # Read by a scheduled run from its own log, never shown to a teacher
    # (contracts/shared-rules.json -> firstScheduledDeployAfterAnUpdate.theTime).
    echo "PLANTOIR_BUILDER_BUILT: $((SECONDS - build_started))"
    note_the_builder_is_ready "$IMAGE"
    give_back_the_ready_turn
    prune_superseded_images "$IMAGE"
  else
    echo "❌ Could not build the website builder."
    echo "   The first build needs an internet connection — try again once online."
    exit 1
  fi
}


# >>> PREVIEW PORT BLOCK >>> — identical in setup.sh, preview.sh and
# deploy.sh, and extracted between these two markers by
# scripts/test_port_blocks.py, which checks that the three copies are the
# same and runs them against a pretend Mac. Keep the markers, and keep the
# three copies the same: the three launchers must create a folder's
# workspace IDENTICALLY — the same two folders, the same eight addresses —
# or two of them would recreate it away from each other on alternate runs.
# The rule is data in contracts/app-rules.json -> previewPorts, which
# preview.ps1 follows too; the reasoning is in
# documentation/03-launcher-scripts.md, "How a folder finds its ports, and
# when it cannot" (GitHub issue #280).
#
# ---- Where this folder's previews are served on this Mac ---------------
# Every working folder's workspace publishes a BLOCK of eight host ports: four
# for previews (base … base+3 -> 8081-8084 inside) and their four live-reload
# websockets (base+1000 … base+1003 -> 9081-9084). A workspace keeps its
# block for as long as it EXISTS — running or stopped, preview or no preview,
# across restarts — and nothing removes another folder's workspace, so the
# number of blocks spoken for is the number of working folders this Mac has
# ever used (moved and deleted ones included), not the number of previews.
#
# The walk starts at 8081 and steps by 10 through FORTY blocks (8081 … 8471).
# Until 2026-09-25 it tried six and stopped, and a Mac with six working
# folders' workspaces alive could make no seventh, preview or publish (#280).
# Forty is a CHOSEN number, not a measured one: any number up to 99 would
# keep the site ports clear of block one's websockets (block 100 starts at
# 9081), forty keeps the walk under 8888, and a ceiling at all keeps the
# refusal below reachable, so it can be tested and its sentence stays true.
#
# A block is taken if ANY of its eight ports is
#   - listening on this Mac, in ANY account — the kernel's own list
#     (`netstat -an -p tcp`, every owner: 0.01 s) joined to this account's
#     (`lsof`, 0.06-0.12 s), each read once for all 320 ports rather than
#     per port (0.123 s PER PORT for the old probe: 9.8 s for forty blocks).
#     Until #310 it was `lsof` alone, which run as the teacher lists only the
#     teacher's own programs: a second account on the same Mac was handed
#     8081 while the first account's preview held it, its forward quietly
#     failed to bind, and its Preview opened the other person's site
#     (measured in the #204 rehearsal). Root's listeners (`kdc` on 88,
#     screen sharing on 5900) are invisible to `lsof` for the same reason.
#     Docker cannot see a program on the Mac holding a port and publishes
#     over it anyway (measured: exit 0, and under Colima `docker port` still
#     claims the port), so this is the only guard against another app. Only
#     LISTEN rows count: a port in TIME_WAIT, a preview closed a minute ago,
#     is free. Each listing fails open on its own, so a `netstat` whose
#     columns change in some future macOS falls back to exactly the old
#     `lsof` answer rather than to "nothing listening".
#   - published by ANOTHER working folder's workspace, stopped ones included
#     — one `docker inspect` over every teaching-quartz-* workspace. A stopped
#     workspace listens on nothing, so without this a new folder would take
#     its block and the stopped one could not start again (quitting Plantoir
#     stops workspaces since #220, so that is an everyday path).
#
# TWO PASSES. The first counts all of that. Only when it finds nothing does a
# second walk count what is actually IN USE — listening on this Mac, or
# published by a RUNNING workspace — and take a block a STOPPED workspace was
# keeping. That workspace is remade on free ports the next time its own
# folder starts it (start_the_existing_workspace), at the cost of one slow
# preview. Without the second pass a block would be kept for ever by a
# folder that was moved, renamed or deleted — its workspace's name is a hash
# of its path, so it can never be started again — and neither remedy the
# refusal names (close the other folders' windows, restart the Mac) would
# free anything, since both only STOP workspaces. With it, both do.
FIRST_HOST_BLOCK=8081
HOST_BLOCK_STEP=10
HOST_BLOCK_COUNT=40

# Every TCP port something in ANY account on this Mac is listening on, one
# line per listening socket, from the kernel's own list. netstat writes the
# local address as `*.8081`, `127.0.0.1.8443`, `::1.8443` (a long IPv6
# address is cut short, but its port is kept: measured), so the port is what
# follows the LAST dot. Only LISTEN rows: TIME_WAIT and ESTABLISHED are not
# a listener. Prints nothing, and still succeeds, when netstat is missing or
# fails.
ports_listening_in_every_account() {
  { netstat -an -p tcp 2>/dev/null || true; } \
    | awk '$NF == "LISTEN" { n = split($4, part, "."); if (part[n] ~ /^[0-9]+$/) print part[n] }'
}

# Every TCP port a program of THIS account is listening on, one line per
# listening socket (per program holding it). lsof writes `n*:8081`,
# `n127.0.0.1:8443` and `n[::1]:8443`; the port is what follows the LAST
# colon, whichever of the three it is. Prints nothing, and still succeeds,
# when lsof is missing or fails.
ports_listening_in_this_account() {
  { lsof -nP -iTCP -sTCP:LISTEN -Fn 2>/dev/null || true; } \
    | sed -n 's/^n.*:\([0-9][0-9]*\)$/\1/p'
}

# Every TCP port something on this Mac is listening on: both lists, so that
# either one failing leaves the other's answer (GitHub #310).
listening_ports_on_this_mac() {
  ports_listening_in_every_account
  ports_listening_in_this_account
}

# ---- Whose address is it? (GitHub #310) ---------------------------------
# Under Colima, a workspace's published port is forwarded by THIS account's
# own `ssh` (measured: `ssh … russellgordon *:<port>`, and limactl's own
# listeners beside it). When another account already holds the port, the
# forward fails to bind and NOTHING a launcher reads says so: `docker run`
# and `docker start` exit 0 and `docker port` names the port anyway
# (measured, with root's screen sharing on 5900 standing in for another
# account: XNU refuses a port shared across uids). So two checks look for
# it themselves — before a stopped workspace is started, and before
# preview.sh announces an address — and both are switched on only for the
# engine whose forwarder was measured. Under Docker Desktop a start onto a
# held port is already REFUSED ("Ports are not available", which
# start_the_existing_workspace handles), and an engine nobody measured
# must not pay a two-minute rebuild on a guess.
#
# DOCKER_HOST switches the checks off unless it points into ~/.colima/ (or
# into $COLIMA_HOME, where a developer keeps Colima somewhere else):
# with it set, `docker context show` says "default" whatever the engine is,
# so the only honest reading of an unfamiliar DOCKER_HOST is "not the engine
# that was measured". The app never sets it; a developer who does gets a
# line saying the check was not made (see preview.sh), rather than a check
# that silently stopped happening.
the_docker_host_is_colimas() {
  case "${DOCKER_HOST:-}" in
    */.colima/*) return 0 ;;
  esac
  # A Colima kept somewhere else (COLIMA_HOME) keeps its sockets there.
  if [ -n "${COLIMA_HOME:-}" ]; then
    case "$DOCKER_HOST" in
      *"${COLIMA_HOME%/}/"*) return 0 ;;
    esac
  fi
  return 1
}

the_engine_forwards_from_this_account() {
  local context
  if [ -n "${DOCKER_HOST:-}" ]; then
    the_docker_host_is_colimas
    return
  fi
  context="$(docker context show 2>/dev/null)" || return 1
  case "$context" in
    colima|colima-*) return 0 ;;
  esac
  return 1
}

# Whether DOCKER_HOST names an engine other than Colima, so the checks
# above are off for that reason and not because the engine is Docker
# Desktop.
a_different_engine_was_named_by_hand() {
  if [ -z "${DOCKER_HOST:-}" ] || the_docker_host_is_colimas; then
    return 1
  fi
  return 0
}

# The line the app reads onto the activity trail: contracts/shared-rules.json
# -> activityTrail.mustRecord."preview address held by another account" ->
# marker. Machinery, so the console a teacher reads leaves it out; the app
# writes the trail line from it, as it does for PLANTOIR_WORKSPACE_IN_USE.
# "<before-start|remade|refused|unchecked> <port> <where this run was for>".
tell_the_app_the_address_was_held() {
  echo "PLANTOIR_PREVIEW_ADDRESS_HELD: $1 $2 ${WORKSPACE_TRAIL_PLACE:-setup}"
}

# What the console says when this folder's workspace is made again on free
# addresses because something else has its own: a Docker refusal at start,
# a listener on a stopped workspace's port, or (preview.sh) a forward that
# did not bind. Pinned in contracts/app-rules.json -> previewPorts
# .hostBlockClash.saysWhenAStoppedWorkspaceIsRemade.
say_this_folder_is_set_up_again_on_free_addresses() {
  echo "♻️  Something else is now using this folder's preview addresses, so Plantoir is setting this folder up again on free ones."
  echo "   The next preview will be slower than usual — about two minutes — while it gets ready."
}

# The first of this folder's own published ports that something on this Mac
# is listening on, printed; fails when there is none. Asked only of a STOPPED
# workspace, which listens on nothing itself: under Colima its forward is
# gone 0.011 s after the stop returns and back 0.011 s after a start (5 of 5
# each way, measured), so a listener on one of its ports is somebody else's.
a_port_of_this_stopped_workspace_that_is_taken() {
  local own busy port
  own="$(docker inspect -f '{{range $p, $b := .HostConfig.PortBindings}}{{range $b}}{{.HostPort}} {{end}}{{end}}' "$CONTAINER_NAME" 2>/dev/null)" || return 1
  busy=" $(listening_ports_on_this_mac | tr '\n' ' ') "
  for port in $own; do
    case "$port" in
      ""|*[!0-9]*) continue ;;
    esac
    case "$busy" in
      *" $port "*)
        echo "$port"
        return 0 ;;
    esac
  done
  return 1
}

# Every host port published by another working folder's workspace, one per
# line: running or stopped, or with "running" as $1 only running ones. This
# folder's own workspace is left out: it is only ever made after the old one
# has been removed.
ports_held_by_other_workspaces() {
  local names which="-a"
  if [ "${1:-}" = "running" ]; then
    which=""
  fi
  # shellcheck disable=SC2086
  names="$(docker ps $which --filter 'name=^teaching-quartz-' --format '{{.Names}}' 2>/dev/null \
    | grep -Fxv -- "$CONTAINER_NAME" || true)"
  if [ -z "$names" ]; then
    return 0
  fi
  # Names are teaching-quartz-<8 hex digits>, so splitting on spaces is safe.
  # shellcheck disable=SC2086
  { docker inspect -f '{{range $p, $b := .HostConfig.PortBindings}}{{range $b}}{{.HostPort}} {{end}}{{end}}' $names 2>/dev/null || true; } \
    | tr ' ' '\n' | grep -E '^[0-9]+$' || true
}

# Prints the first free block's base, walking upward from $1 (default: the
# first block) to the fortieth; fails when none is free. $2 is the pass:
# "kept" (the first — stopped workspaces' blocks count as taken) or "in-use"
# (the second — only what is listening or running counts).
find_free_port_block() {
  local base="${1:-$FIRST_HOST_BLOCK}"
  local pass="${2:-kept}"
  local last=$((FIRST_HOST_BLOCK + (HOST_BLOCK_COUNT - 1) * HOST_BLOCK_STEP))
  local busy offset all_free held
  if [ "$pass" = "in-use" ]; then
    held="$(ports_held_by_other_workspaces running | tr '\n' ' ')"
  else
    held="$(ports_held_by_other_workspaces | tr '\n' ' ')"
  fi
  busy=" $(listening_ports_on_this_mac | tr '\n' ' ') $held "
  while [ "$base" -le "$last" ]; do
    all_free=true
    for offset in 0 1 2 3; do
      case "$busy" in
        *" $((base + offset)) "*|*" $((base + 1000 + offset)) "*) all_free=false; break ;;
      esac
    done
    if [ "$all_free" = true ]; then
      echo "$base"
      return 0
    fi
    base=$((base + HOST_BLOCK_STEP))
  done
  return 1
}

# Whether Docker refused because a port was taken. The probe and the
# creation are two steps, so two launchers starting at the same moment (two
# folders opened together, two gates) can both see a block free. Three
# wordings, all three measured or quoted: Colima's "Bind for 0.0.0.0:N
# failed: port is already allocated" (a workspace already has it), and
# Docker Desktop's "Ports are not available: … bind: address already in use".
it_was_a_port_clash() {
  case "$1" in
    *"port is already allocated"*|*"Ports are not available"*|*"address already in use"*) return 0 ;;
  esac
  return 1
}

# Whether Docker refused because a workspace by this name already exists —
# made a moment ago by another launcher remaking the same folder's
# workspace. Docker's words: 'Conflict. The container name "/…" is already
# in use by container "…"'.
it_was_a_name_conflict() {
  case "$1" in
    *"is already in use by container"*) return 0 ;;
  esac
  return 1
}

# The sentence when all forty blocks are taken. Pinned word for word in
# contracts/app-rules.json -> previewPorts.whenNoBlockIsFree. The old one
# told a teacher to "stop another preview", which frees nothing: a block is
# held by a workspace that EXISTS. Both remedies it names are true because
# of the walk's second pass: closing a folder's last window stops its
# workspace, a restart stops every workspace, and a STOPPED workspace's block
# is taken when nothing else is free.
# The trail line is the existing `preview did not appear` event's second
# launcher line (contracts/shared-rules.json -> activityTrail.mustRecord);
# WORKSPACE_TRAIL_PLACE is "<course>/<section>" where the launcher has one.
say_there_is_no_room_for_previews() {
  echo "❌ Every address Plantoir can use for a preview is taken."
  echo "   Close Plantoir's windows for your other working folders, or restart this Mac, then try again."
  note_on_the_trail "${WORKSPACE_TRAIL_PLACE:-setup} · stopped before starting — every address Plantoir can use for a preview was taken"
}

# Makes this folder's workspace on the first free block, walking on past a
# block that Docker says was taken in the meantime. The half-made workspace
# of a refused attempt is removed with a plain `docker rm` — never -f: it was
# never started, and -f is what would kill a workspace another launcher made
# under this name a moment ago, mid-publish (#94's shape).
#
# Every address is published on 127.0.0.1, this Mac's own, and on nothing
# else (GitHub #684): without the prefix Docker publishes on every
# interface, and under Colima its forward listened on `*:<port>`, so anyone
# on the school's network could open a running preview and its live-reload
# connection. The app opens localhost and Safari 127.0.0.1, so nothing a
# teacher uses changes. contracts/app-rules.json -> previewPorts.bindsTo
# says what was measured and what was rejected (opening it for an iPad
# needs a setting and a trail line, not a default).
#
# The workspace carries the name of the image it was made from, as
# PLANTOIR_TOOLCHAIN_ID (#746): every build in it stamps its site with that
# name, and deploy.sh builds a site again when the stamp is not the image it
# would use now - so a changed recipe reaches a site whose pages have not
# changed. scripts/toolchain_paths.py -> BUILT_WITH_TOOLCHAIN_MARKER.
create_the_workspace_on_free_ports() {
  local base="$FIRST_HOST_BLOCK"
  local next output running named_already=false
  while true; do
    next="$base"
    if ! base="$(find_free_port_block "$base" kept)" \
      && ! base="$(find_free_port_block "$next" in-use)"; then
      say_there_is_no_room_for_previews
      exit 1
    fi
    if output="$(docker run -dit \
        --name "$CONTAINER_NAME" \
        --mount "$(bind_mount_argument "$HOST_COURSES" /teaching/courses)" \
        --mount "$(bind_mount_argument "$BUILD_ROOT" "$BUILD_ROOT")" \
        -p "127.0.0.1:${base}-$((base + 3)):8081-8084" \
        -p "127.0.0.1:$((base + 1000))-$((base + 1003)):9081-9084" \
        -e "PLANTOIR_TOOLCHAIN_ID=$IMAGE" \
        "$IMAGE" \
        tail -f /dev/null 2>&1)"; then
      return 0
    fi
    # Another launcher made this folder's workspace a moment ago, under the
    # same name (two runs remaking it together). Given two seconds, it is
    # used as it is if it is running; otherwise the making is tried once
    # more, and a second refusal stops the run with the sentence.
    if it_was_a_name_conflict "$output"; then
      if [ "$named_already" = true ]; then
        printf '%s\n' "$output"
        echo "❌ Plantoir could not start the website builder for this folder. Try again, or restart this Mac if it happens again."
        exit 1
      fi
      named_already=true
      sleep 2
      running="$(docker ps --format '{{.Names}}' 2>/dev/null)" || running=""
      case $'\n'"$running"$'\n' in
        *$'\n'"$CONTAINER_NAME"$'\n'*) return 0 ;;
      esac
      base="$next"
      continue
    fi
    if ! it_was_a_port_clash "$output"; then
      printf '%s\n' "$output"
      say_this_folder_cannot_be_reached
      exit 1
    fi
    echo "↪️  Those preview addresses were taken a moment ago; trying the next ones…"
    docker rm "$CONTAINER_NAME" >/dev/null 2>&1 || true
    base=$((base + HOST_BLOCK_STEP))
  done
}

# Starts this folder's stopped workspace. When Docker refuses because another
# folder's workspace has taken its block — mainly because the walk's SECOND
# pass took it on purpose when nothing else was free, or for a workspace
# made before #280 — the workspace is made again on free ports. That throws away the warm copy of
# the website builder kept inside it (a first preview again: 109 s measured
# on a teacher's Mac for #225), so it happens ONLY for a port refusal, and
# the console says what it costs. Any other refusal stops here with Docker's
# own words: setup.sh and deploy.sh used to end on the bare `docker start`
# under `set -e` with only those words, and preview.sh carried on past it and
# failed later at a step that could not say why.
#
# Before the start, a run that will SERVE a preview (WORKSPACE_WILL_SERVE,
# set by preview.sh alone) under Colima looks at the workspace's own ports
# first (GitHub #310): Colima does NOT refuse a start onto a port another
# account holds — it exits 0 and the forward silently fails — so a listener
# on one of them means the same remake, done before the start rather than
# after a refusal that never comes. setup.sh and deploy.sh never serve, so
# a squatted forward costs them nothing and they do not pay a two-minute
# remake for it (a publish at six in the morning keeps its warm builder).
# The workspace is asked once more whether it is RUNNING before anything is
# removed: another launcher for this folder may have started it a moment
# ago, and the listener is then its own forward.
start_the_existing_workspace() {
  local output taken
  if [ "${WORKSPACE_WILL_SERVE:-}" = "yes" ] \
    && the_engine_forwards_from_this_account \
    && taken="$(a_port_of_this_stopped_workspace_that_is_taken)"; then
    if docker ps --format '{{.Names}}' 2>/dev/null | grep -Fxq -- "$CONTAINER_NAME"; then
      return 0
    fi
    say_this_folder_is_set_up_again_on_free_addresses
    if docker rm "$CONTAINER_NAME" >/dev/null 2>&1; then
      run_container_with_mount
      # Only now: the trail line says the workspace WAS set up again, so it
      # is never printed for a rebuild that did not happen (a refused
      # remove, or another launcher's workspace used as it is).
      tell_the_app_the_address_was_held before-start "$taken"
      note_that_this_folder_was_set_up_again addressTaken
      return 0
    fi
    # Refused: another launcher got here first and it is running again. Use it.
    if docker ps --format '{{.Names}}' 2>/dev/null | grep -Fxq -- "$CONTAINER_NAME"; then
      return 0
    fi
    # There was no start, so there are no engine's words to show.
    echo "❌ Plantoir could not start the website builder for this folder. Try again, or restart this Mac if it happens again."
    exit 1
  fi
  if output="$(docker start "$CONTAINER_NAME" 2>&1)"; then
    return 0
  fi
  if ! it_was_a_port_clash "$output"; then
    printf '%s\n' "$output"
    echo "❌ Plantoir could not start the website builder for this folder. Try again, or restart this Mac if it happens again."
    exit 1
  fi
  say_this_folder_is_set_up_again_on_free_addresses
  if docker rm "$CONTAINER_NAME" >/dev/null 2>&1; then
    run_container_with_mount
    note_that_this_folder_was_set_up_again addressTaken
    return 0
  fi
  # Refused: another launcher got here first and it is running again. Use it.
  if docker ps --format '{{.Names}}' 2>/dev/null | grep -Fxq -- "$CONTAINER_NAME"; then
    return 0
  fi
  printf '%s\n' "$output"
  echo "❌ Plantoir could not start the website builder for this folder. Try again, or restart this Mac if it happens again."
  exit 1
}

# ---- The second copy another spelling of this folder left (GitHub #189) --
# Until #189 a launcher named this folder by the spelling it was HANDED
# (bash's own `pwd -P`), so a folder reached in the wrong case, by the
# firmlink, or with an accented letter in the other Unicode form had a
# second workspace — teaching-quartz-<FOLDER_ID_AS_HANDED> — and a second
# builds folder, builds/<FOLDER_ID_AS_HANDED>, beside the ones the app used.
# Every launcher now names it by the disk's own spelling, so nothing makes
# that copy any more; this clears away what is left of it, the next time
# the folder is used under the spelling that made it.
#
# Only ever the copy for THIS folder under the spelling this run was handed,
# and only what nothing is using:
#   - a workspace that is RUNNING is left exactly as it is, and named on the
#     console: it may be an older launcher's publish in the middle of its
#     work. It stops when this Mac restarts (or Plantoir stops its
#     workspaces), and is cleared away on a later run. Until then it keeps
#     `docker ps` from being empty, so quitting Plantoir leaves the virtual
#     machine running (documentation/09-mac-app.md).
#   - a STOPPED one is removed with a plain `docker rm` — never -f, which is
#     what would kill one another launcher started a moment ago.
#   - the builds folder is removed only when its note of which folder it
#     serves names THIS folder, and no workspace, running or stopped, still
#     mounts it. A builds folder is derived — every file in it is made again
#     by the next build — and the teacher's courses are never touched.
# When Docker cannot be asked, nothing is removed. The console says what
# was cleared away and the trail gets one line (contracts/shared-rules.json
# -> buildOutputLocation.aSecondSpellingIsClearedAway, and activityTrail).
clear_away_this_folders_other_spelling() {
  local old_id="${FOLDER_ID_AS_HANDED:-}"
  local old_name old_builds everything running names mounted recorded workspace_gone builds_gone what
  case "$old_id" in
    [0-9a-f][0-9a-f][0-9a-f][0-9a-f][0-9a-f][0-9a-f][0-9a-f][0-9a-f]) ;;
    *) return 0 ;;
  esac
  if [ "$old_id" = "$WORKDIR_ID" ]; then
    return 0
  fi
  old_name="teaching-quartz-${old_id}"
  old_builds="${BUILD_ROOT%/*}/${old_id}"
  if ! everything="$(docker ps -a --format '{{.Names}}' 2>/dev/null)" \
    || ! running="$(docker ps --format '{{.Names}}' 2>/dev/null)"; then
    return 0
  fi
  # Matched as whole lines by `case` rather than by `grep -q`, which can end
  # the pipe early and read as "not there" under pipefail.
  workspace_gone=false
  builds_gone=false
  case $'\n'"$everything"$'\n' in
    *$'\n'"$old_name"$'\n'*)
      case $'\n'"$running"$'\n' in
        *$'\n'"$old_name"$'\n'*)
          echo "ℹ️  A second copy of this folder's website builder, made under another spelling of the folder's name, is still running (${old_name})."
          echo "   Plantoir is leaving it as it is, and will clear it away once it has stopped."
          return 0 ;;
      esac
      if ! docker rm "$old_name" >/dev/null 2>&1; then
        return 0
      fi
      workspace_gone=true ;;
  esac
  if [ -f "$old_builds/working-folder.txt" ]; then
    recorded="$(head -n 1 "$old_builds/working-folder.txt" 2>/dev/null || true)"
    # An EMPTY note names no folder: `cd ""` stays where it is, and would
    # read as this one.
    if [ -n "$recorded" ]; then
      recorded="$( (cd "$recorded" 2>/dev/null && /bin/pwd -P) || true)"
    fi
    if [ -n "$recorded" ] && [ "$recorded" = "$(/bin/pwd -P)" ]; then
      # Names are teaching-quartz-<8 hex digits>, so splitting on spaces is
      # safe. A question Docker does not answer counts as "still mounted",
      # so it removes nothing.
      mounted="$old_builds"
      if names="$(docker ps -a --filter 'name=^teaching-quartz-' --format '{{.Names}}' 2>/dev/null)"; then
        names="$(printf '%s' "$names" | tr '\n' ' ')"
        if [ -z "${names// /}" ]; then
          mounted=""
        else
          # shellcheck disable=SC2086
          mounted="$(docker inspect -f '{{range .Mounts}}{{.Source}}{{"\n"}}{{end}}' $names 2>/dev/null)" || mounted="$old_builds"
        fi
      fi
      case $'\n'"$mounted"$'\n' in
        *$'\n'"$old_builds"$'\n'*) ;;
        *)
          rm -rf -- "$old_builds"
          builds_gone=true ;;
      esac
    fi
  fi
  # The sentence names only what was removed.
  if [ "$workspace_gone" = true ] && [ "$builds_gone" = true ]; then
    what="a second copy of this working folder's website builder and built websites"
  elif [ "$workspace_gone" = true ]; then
    what="a second copy of this working folder's website builder"
  elif [ "$builds_gone" = true ]; then
    what="a second copy of this working folder's built websites"
  else
    return 0
  fi
  echo "🧹 Cleared away ${what}, left behind under another spelling of the folder's name. Nothing in your courses was touched."
  note_on_the_trail "${WORKSPACE_TRAIL_PLACE:-setup} · cleared away ${what}, left under another spelling of its name"
}
# ---- Before a workspace is remade: what is running in it (GitHub #94) ---
# A launcher remakes this folder's workspace when it was made for another
# folder, without the builds mount, from an older recipe, without the
# live-reload addresses, or when its courses folder or its connection has
# gone bad. Removing a workspace ends EVERYTHING running inside it — an open
# preview, another section's build, a publish half-way through its upload —
# and until #94 every one of those twenty places (and the three that retired
# the old shared workspace) stopped it without looking. Now each of them
# comes here, and this LOOKS FIRST:
#   - nothing running          -> remade at once, as before;
#   - a build, a publish or a  -> waited for, up to ten minutes (the same
#     course being set up,        horizon a publish set for later waits for a
#     whose OWNER is running      busy course, #156), then refused, naming it;
#   - a preview that is OPEN   -> refused after twenty seconds (a preview
#                                 closed a moment ago may still be ending; one
#                                 that is open does not end on its own), and
#                                 the sentence names which one;
#   - work whose owner has     -> STOPPED with the workspace, at once, and
#     GONE (GitHub #378)          said: on the console, and on the trail
#                                 through PLANTOIR_LEFTOVER_STOPPED.
# The numbers are contracts/app-rules.json -> previewPorts
# .whenTheWorkspaceIsInUse.waiting; the time is COUNTED in looks rather than
# read from a clock, as the app's quit path counts its own.
#
# Why work is stopped when its owner has gone (#378): a program that ran a
# launcher on a terminal — the app, a Terminal window, an assistant session —
# and was closed while something inside the workspace was waiting for an
# answer leaves that something waiting for ever (measured: killing the host
# side of `docker exec -it` leaves an in-container `read` parented to the
# engine's shim, still there minutes later). Waiting for it only ever ended in
# the ten-minute refusal, and every later preview met the same wait, until the
# Mac was restarted. Work that is still DOING something finishes on its own;
# work that waits for an answer never does.
WORKSPACE_LOOK_EVERY_SECONDS=2
WORKSPACE_PREVIEW_SECONDS=20
WORKSPACE_WORK_SECONDS=600

# What the last look found: "nothing", "a preview" or "other work", and for
# a preview which one ("<course> section <n>" and "<course>/<n>").
# WORKSPACE_WAITING_FOR is what a wait is for, as the marker names it —
# "<build|publish|preview|setup|work> <COURSE/S or -> <origin>" — and
# WORKSPACE_LEFTOVERS is every piece of work whose owner has gone, as
# "<kind>:<COURSE>/<S>", "setup" or "other", separated by spaces.
WORKSPACE_IS_RUNNING="nothing"
WORKSPACE_OPEN_PREVIEW=""
WORKSPACE_OPEN_PREVIEW_PLACE=""
WORKSPACE_WAITING_FOR=""
WORKSPACE_LEFTOVERS=""

# Whether each piece of work found inside the workspace has an OWNER still
# running on this Mac, and who that owner was started by.
#
# $1 is the work, one piece per line: "<kind> <course> <section>" (kind
# preview, build, publish, setup or other; "-" where there is no course or
# section). Prints one line per piece: "<owned|gone> <origin> <kind>
# <course> <section>", origin one of claude, codex, assistant, window,
# scheduled, terminal or "-".
#
# The proof is the LIVE process table, read once by the_launchers_running
# (the PROCESS TABLE BLOCK, shared with preview.sh's #381 guard since #388),
# and nothing else: an owner counts only when a running process's OWN
# command line names it. There is no
# remembered process number anywhere in it — no lease file, no pid file, no
# `kill -0` — so a number the system has since handed to another program
# (Mail, or a launcher for another section) can never keep a dead owner
# alive (GitHub #378). The owners:
#   - a preview: preview.sh for that course and section, not --stop and not
#     --build-only (a publish's build never serves). Unchanged from #94.
#   - a build for publishing: preview.sh for that course and section with
#     --build-only, or deploy.sh for it (it runs that build itself).
#   - a publish: deploy.sh for that course and section, whatever its flags.
# A launcher counts here when its line merely NAMES it, not only when it is
# the program (the guard's stricter rule): `bash -x ./deploy.sh C S` is a
# real, running publish whose program word is a flag away, and missing it
# would end that publish. Counting too many costs a wait; counting too few
# ends a publish (#388).
#   - a course being set up: setup.sh.
#   - anything else (a launcher's short check, a stop, something typed by
#     hand): any launcher at all, preview.sh, deploy.sh or setup.sh.
# And two belts behind those, for everything but a preview:
#   - a publish set for later: while launchd runs it, the app's scheduled
#     runner and the script it runs both carry the script's path,
#     ca.russellgordon.Plantoir.deploy.<CODE>.section<N>[.<folder id>].sh,
#     read by the one label rule the_launchers_running holds (the name must
#     end ".sh", so a `tail -f` of its .log owns nothing — #388). That path is on the table from
#     launchd's first instant to its last, including between the build and
#     the upload, so a publish launchd is still running is never ended.
#   - a `docker exec` still aimed at THIS workspace, by its name or its id:
#     whatever started it (an assistant's own command, an older launcher) is
#     still waiting for it. Closing a program ends its `docker exec` too
#     (measured, #378), so this never keeps real leftovers alive.
# Course names match in either case (the launcher upper-cases), sections
# exactly. This run, its ancestors and its descendants never count (a login
# shell wrapping this run carries the same words). A session that is merely
# OPEN — claude, codex, `Plantoir --mcp-stdio` — owns nothing: it owns work
# only through a launcher it is running.
#
# Who started the owner is read from its ancestors in the same table: a
# publish set for later first (the app's scheduled runner has no
# --mcp-stdio, so it must not be read as a window), then an assistant
# serving another app (claude or codex above it, if either is), then the
# Plantoir app itself, then claude or codex running the launcher directly,
# and otherwise "a command in Terminal".
#
# A table that cannot be read counts as every owner RUNNING, with no origin:
# the cost of that is one wait and a refusal, the cost of the other is
# somebody's publish ended. A table that does not list THIS run counts as
# unread too (#378 review N6): `ps` answering 0 with nothing in it would
# otherwise make every piece of work look abandoned. So does ANY other
# failure of the reader — a missing function answers 127, and a caller that
# waited only on 2 would read that as "every owner gone" (#388).
#
# A course code may carry one space ("AP CALC", CourseCodeRule), so the
# course in "$1" is written with "+" for the space (CourseCodeRule refuses
# a "+", and since #402 so does the command-line setup; a course made before
# #402 or by hand can still carry one — knownLimits), and the_launchers_running compares a launcher's arguments as the text
# that follows the launcher's name — "AP CALC 1 …" begins with "AP CALC 1 " — never word by
# word (#378 review S1: word by word, a live preview of AP CALC read as
# course AP, section CALC, and was stopped as left over).
the_owners_of_the_work() {
  local places records status
  # A course holding ";" (the PLACES separator) or "\" (which awk -v reads
  # as the start of an escape, "\073" being ";") would shift every later
  # place's number onto the wrong piece, and a live preview of ANOTHER
  # course would read as gone. No app can make such a code, nor since #402
  # can the command-line setup, but a course made before #402 or given a
  # course_config.json by hand still can (knownLimits), so the answer is
  # the safe one:
  # every piece owned, a wait rather than a guess (#388 impl review S1).
  case "$1" in
    *";"*|*"\\"*)
      printf '%s\n' "$1" | awk 'NF == 3 { print "owned - " $0 }'
      return 0 ;;
  esac
  # One place per piece of work, in the same order as the pieces, so a
  # record's place numbers are the pieces' numbers.
  places="$(printf '%s\n' "$1" | awk 'NF == 3 { printf "%s%s %s", (n++ ? ";" : ""), $2, $3 }')"
  status=0
  records="$(the_launchers_running "$places" "${CONTAINER_NAME:-}" "${2:-}")" || status=$?
  # ANY failure — the table unreadable (2), or the reader itself missing or
  # broken — counts as every owner still running: waiting is the safe way
  # to be wrong here, and the other way ends somebody's publish.
  if [ "$status" -ne 0 ]; then
    printf '%s\n' "$1" | awk 'NF == 3 { print "owned - " $0 }'
    return 0
  fi
  printf '%s\n' "$1" | awk -v records="$(printf '%s' "$records" | tr '\n' ';')" '
    function has(list, item) { return index("," list ",", "," item ",") > 0 }
    BEGIN {
      owners = 0
      lines = split(records, record, ";")
      for (r = 1; r <= lines; r++) {
        if (split(record[r], field, " ") != 7) continue
        owners++
        O_origin[owners] = field[2]
        O_kind[owners] = field[3]
        O_flags[owners] = field[5]
        O_places[owners] = field[7]
      }
    }
    NF == 3 {
      j++
      kind = $1; section = $3
      found = 0
      for (o = 1; o <= owners && !found; o++) {
        k = O_kind[o]
        here = has(O_places[o], j)
        if (kind == "preview") {
          found = (k == "preview.sh" && here && !has(O_flags[o], "stop") && !has(O_flags[o], "build-only"))
          continue
        }
        if (k == "exec") { found = 1; continue }
        if (k == "scheduled") {
          found = (kind == "other" || here)
          continue
        }
        if (kind == "build") {
          found = (here && ((k == "preview.sh" && has(O_flags[o], "build-only")) || k == "deploy.sh"))
        } else if (kind == "publish") {
          found = (k == "deploy.sh" && here)
        } else if (kind == "setup") {
          found = (k == "setup.sh" && !has(O_flags[o], "builder-tag"))
        } else {
          found = (k == "preview.sh" || k == "deploy.sh" || (k == "setup.sh" && !has(O_flags[o], "builder-tag")))
        }
      }
      if (found) {
        print "owned " O_origin[o - 1] " " kind " " $2 " " section
      } else {
        print "gone - " kind " " $2 " " section
      }
    }'
}

# Looks once at what is running in the workspace $1 (an id or a name) and
# sets WORKSPACE_IS_RUNNING, WORKSPACE_WAITING_FOR and WORKSPACE_LEFTOVERS.
# The rule is contracts/app-rules.json ->
# previewPorts.whenTheWorkspaceIsInUse.whatCountsAsRunning:
#   - not running, or gone: "nothing", and the workspace is not asked what
#     runs in it (a stopped one cannot answer: `docker top` exits 1);
#   - only its own first process (`tail -f /dev/null`): "nothing" — the same
#     count the app's quit path uses before it stops a workspace;
#   - a preview — `build_site.py` without `--build-only`, with everything it
#     started — whose launcher is still running on this Mac: "a preview";
#   - any other work whose owner is running (the_owners_of_the_work): "other
#     work", and WORKSPACE_WAITING_FOR names it;
#   - work whose owner has gone: nothing to wait for — listed in
#     WORKSPACE_LEFTOVERS, and ended with the workspace;
#   - running, but `docker top` did not answer: "other work". An idle
#     workspace costs a wait; a busy one stopped costs a publish.
# An open preview wins over other work: waiting cannot end it.
#
# Each process belongs to the OUTERMOST piece of work above it (#378): a
# deploy rebuilds a site by running build_site.py --build-only as its own
# child, and that build is the deploy's, owned by deploy.sh — read the other
# way round it would be a build whose preview.sh is not running, and a live
# upload would be stopped as left over. A deploy shows as two lines, the
# `sh -lc` wrapper deploy.sh runs and the Python under it; `docker top`
# prints the wrapper's many lines as one (measured), with the course and
# section written into it, so both lines name the same publish.
look_inside_the_workspace() {
  local state first inside found kind course section owner origin work owners first_named first_other
  WORKSPACE_IS_RUNNING="nothing"
  WORKSPACE_OPEN_PREVIEW=""
  WORKSPACE_OPEN_PREVIEW_PLACE=""
  WORKSPACE_WAITING_FOR=""
  WORKSPACE_LEFTOVERS=""
  state="$(docker inspect -f '{{.State.Running}} {{.State.Pid}}' "$1" 2>/dev/null)" || return 0
  case "$state" in
    "true "*) first="${state#true }" ;;
    *) return 0 ;;
  esac
  if ! inside="$(docker top "$1" 2>/dev/null)"; then
    WORKSPACE_IS_RUNNING="other work"
    WORKSPACE_WAITING_FOR="work - -"
    return 0
  fi
  # One line per process after the heading: UID PID PPID C STIME TTY TIME
  # CMD, the command whole (measured: arguments are not cut short). Each
  # process prints the piece of work it belongs to: "<kind> <course>
  # <section>", "orphan <course> <section>" for a website builder serving
  # with no build_site.py above it, or "other - -". The workspace's own first
  # process prints nothing.
  found="$(printf '%s\n' "$inside" | awk -v first="$first" '
    function named(cmd, flag,    at) {
      if (match(cmd, flag "[= ][^ \t]+")) {
        at = substr(cmd, RSTART + length(flag) + 1, RLENGTH - length(flag) - 1)
        return at
      }
      return "-"
    }
    # The course runs to the next " --", not to the first blank: a code may
    # carry one space (#378 review S1). Quotes a shell kept are dropped,
    # and the space is written "+" so the pieces below stay one word each.
    function course_of(cmd,    rest, cut) {
      if (!match(cmd, /--course[= ]/)) return "-"
      rest = substr(cmd, RSTART + RLENGTH)
      cut = index(rest, " --")
      if (cut > 0) rest = substr(rest, 1, cut - 1)
      gsub(/["\047]/, "", rest)
      sub(/[ \t]+$/, "", rest)
      if (rest == "") return "-"
      gsub(/ /, "+", rest)
      return toupper(rest)
    }
    NR == 1 { next }
    NF >= 8 {
      pid = $2; parent[pid] = $3
      cmd = $8
      for (f = 9; f <= NF; f++) cmd = cmd " " $f
      command[pid] = cmd
      order[++count] = pid
    }
    END {
      for (i = 1; i <= count; i++) {
        pid = order[i]
        cmd = command[pid]
        if (cmd ~ /\/opt\/scripts\/deploy\.py/) {
          root[pid] = "publish " course_of(cmd) " " named(cmd, "--section")
        } else if (cmd ~ /\/opt\/scripts\/build_site\.py/) {
          root[pid] = (cmd ~ /--build-only/ ? "build " : "preview ") course_of(cmd) " " named(cmd, "--section")
        } else if (cmd ~ /\/opt\/scripts\/setup_course\.py/) {
          root[pid] = "setup - -"
        } else if (cmd ~ /[ \t]--serve([ \t]|$)/) {
          serving[pid] = 1
          if (match(cmd, /quartz-builds\/[^\/]+\/section[0-9]+/)) {
            where = substr(cmd, RSTART + 14, RLENGTH - 14)
            k = index(where, "/section")
            place = toupper(substr(where, 1, k - 1))
            gsub(/ /, "+", place)
            served_as[pid] = place " " substr(where, k + 8)
          }
        }
      }
      for (i = 1; i <= count; i++) {
        pid = order[i]
        if (pid == first) continue
        q = pid; belongs = ""; served = ""; steps = 0
        while ((q in command) && q != first && steps < 64) {
          if (q in root) belongs = root[q]
          if ((q in serving) && served == "") served = (q in served_as) ? served_as[q] : "- -"
          q = parent[q]; steps++
        }
        if (belongs != "") {
          print belongs
        } else if (served != "") {
          print "orphan " served
        } else {
          print "other - -"
        }
      }
    }' | sort -u)"
  # The work that can have an owner goes to the_owners_of_the_work in one
  # question; a website builder serving with nothing above it has lost its
  # launcher's side entirely (build_site.py waits on it for as long as a
  # preview is open), so it is left over whatever is running.
  work=""
  while IFS=' ' read -r kind course section; do
    case "$kind" in
      "") ;;
      orphan)
        if [ "$course" = "-" ]; then
          workspace_left_over "other"
        else
          workspace_left_over "preview:$course/$section"
        fi ;;
      *) work="${work}${kind} ${course} ${section}"$'\n' ;;
    esac
  done <<LOOKED
$found
LOOKED
  if [ -z "$work" ]; then
    return 0
  fi
  owners="$(the_owners_of_the_work "$work" "$1")"
  first_named=""
  first_other=""
  while IFS=' ' read -r owner origin kind course section; do
    case "$owner" in
      owned)
        case "$kind" in
          preview)
            if [ "$WORKSPACE_IS_RUNNING" != "a preview" ]; then
              WORKSPACE_IS_RUNNING="a preview"
              WORKSPACE_OPEN_PREVIEW="${course//+/ } section $section"
              WORKSPACE_OPEN_PREVIEW_PLACE="$course/$section"
            fi ;;
          other)
            [ -n "$first_other" ] || first_other="work - $origin" ;;
          setup)
            [ -n "$first_named" ] || first_named="setup - $origin" ;;
          *)
            [ -n "$first_named" ] || first_named="$kind $course/$section $origin" ;;
        esac ;;
      gone)
        case "$kind" in
          setup|other) workspace_left_over "$kind" ;;
          *) workspace_left_over "$kind:$course/$section" ;;
        esac ;;
    esac
  done <<OWNERS
$owners
OWNERS
  if [ "$WORKSPACE_IS_RUNNING" = "a preview" ]; then
    WORKSPACE_WAITING_FOR="preview $WORKSPACE_OPEN_PREVIEW_PLACE -"
  elif [ -n "$first_named" ]; then
    WORKSPACE_IS_RUNNING="other work"
    WORKSPACE_WAITING_FOR="$first_named"
  elif [ -n "$first_other" ]; then
    WORKSPACE_IS_RUNNING="other work"
    WORKSPACE_WAITING_FOR="$first_other"
  fi
}

# Adds one piece of work to WORKSPACE_LEFTOVERS, once.
workspace_left_over() {
  case " $WORKSPACE_LEFTOVERS " in
    *" $1 "*) ;;
    *) WORKSPACE_LEFTOVERS="${WORKSPACE_LEFTOVERS:+$WORKSPACE_LEFTOVERS }$1" ;;
  esac
}

# Who started a piece of work, in a teacher's words. Pinned in
# contracts/app-rules.json -> previewPorts.whenTheWorkspaceIsInUse.sentences
# .origins; the app's status line uses the same words.
workspace_origin_in_words() {
  case "$1" in
    claude) echo "Revise with Claude" ;;
    codex) echo "Revise with Codex" ;;
    assistant) echo "an assistant" ;;
    window) echo "another Plantoir window" ;;
    scheduled) echo "a scheduled deploy" ;;
    terminal) echo "a command in Terminal" ;;
    *) echo "Plantoir" ;;
  esac
}

# What a piece of work is doing, in a teacher's words: "$1" is the kind
# (build, publish or setup) and "$2" is "<COURSE>/<S>". Pinned in
# contracts/app-rules.json -> ….sentences.doing.
workspace_doing_in_words() {
  local course="${2%/*}" section="${2#*/}"
  course="${course//+/ }"
  case "$1" in
    build) echo "building $course section $section" ;;
    publish) echo "deploying $course section $section" ;;
    *) echo "setting up a course" ;;
  esac
}

# What a stopped piece of work was, in a teacher's words: "$1" is one item
# of WORKSPACE_LEFTOVERS. Pinned in contracts/app-rules.json -> ….sentences
# .leftovers.
workspace_leftover_in_words() {
  local place="${1#*:}"
  local course="${place%/*}" section="${place#*/}"
  course="${course//+/ }"
  case "$1" in
    build:*) echo "a build of $course section $section" ;;
    publish:*) echo "a deploy of $course section $section" ;;
    preview:*) echo "a preview of $course section $section" ;;
    setup) echo "the setting up of a course" ;;
    *) echo "something else" ;;
  esac
}

# The machine lines the app reads. PLANTOIR_WAITING_FOR: turns the status
# line under the progress bar into the sentence naming what is waited for
# (GitHub #378, decision 3), and "over" gives it back; PLANTOIR_LEFTOVER_
# STOPPED: is the trail line for what was ended (contracts/shared-rules.json
# -> activityTrail.mustRecord."left-over work stopped"). Machinery, so the
# console a teacher reads leaves both out.
tell_the_app_what_is_waited_for() {
  echo "PLANTOIR_WAITING_FOR: $1"
}

tell_the_app_what_was_stopped() {
  local place="${WORKSPACE_TRAIL_PLACE:-setup}"
  echo "PLANTOIR_LEFTOVER_STOPPED: ${place// /+} $1"
}

# The console sentence for what is waited for, said once each time it
# changes. "$1" is WORKSPACE_WAITING_FOR. Pinned in contracts/app-rules.json
# -> previewPorts.whenTheWorkspaceIsInUse.sentences.whileWaitingFor….
say_what_is_waited_for() {
  # Split without `read`: every `read` in a launcher is taken for a question
  # (scripts/test_*_questions.py), and this is not one.
  local kind="${1%% *}" rest="${1#* }"
  local place="${rest%% *}" origin="${rest#* }"
  case "$kind" in
    preview)
      course="${place%/*}"
      echo "⏳ Waiting for the preview of ${course//+/ } section ${place#*/} to close before Plantoir sets this folder up again…" ;;
    work)
      echo "⏳ Waiting for something else Plantoir is doing in this folder to finish before it sets the folder up again…" ;;
    *)
      echo "⏳ Waiting for $(workspace_origin_in_words "$origin") to finish $(workspace_doing_in_words "$kind" "$place") before Plantoir sets this folder up again…" ;;
  esac
  tell_the_app_what_is_waited_for "$1"
}

# The refusal after ten minutes, naming what was still going when it can.
say_the_work_did_not_finish() {
  # Split without `read`: every `read` in a launcher is taken for a question
  # (scripts/test_*_questions.py), and this is not one.
  local kind="${1%% *}" rest="${1#* }"
  local place="${rest%% *}" origin="${rest#* }"
  case "$kind" in
    build|publish|setup)
      echo "❌ After ten minutes, $(workspace_origin_in_words "$origin") was still $(workspace_doing_in_words "$kind" "$place"), so Plantoir stopped rather than interrupt it." ;;
    *)
      echo "❌ Something Plantoir was doing in this folder was still going after ten minutes, so it stopped rather than interrupt it." ;;
  esac
  echo "   Try again once it has finished. Nothing was changed."
}

# What the marker's fourth and fifth words say was waited for: the item
# ("<kind>:<COURSE>/<S>", "setup" or "work") and who started it.
workspace_waited_for_words() {
  # Split without `read`: every `read` in a launcher is taken for a question
  # (scripts/test_*_questions.py), and this is not one.
  local kind="${1%% *}" rest="${1#* }"
  local place="${rest%% *}" origin="${rest#* }"
  case "$kind" in
    "") ;;
    setup|work) echo "$kind $origin" ;;
    *) echo "$kind:$place $origin" ;;
  esac
}

# The console sentence and the trail's marker for work ended because its
# owner had gone. "$1" is WORKSPACE_LEFTOVERS.
say_what_was_left_over_and_is_stopped() {
  local item what="" count=0 total=0
  for item in $1; do
    total=$((total + 1))
  done
  for item in $1; do
    count=$((count + 1))
    if [ "$count" -eq 1 ]; then
      what="$(workspace_leftover_in_words "$item")"
    elif [ "$count" -eq "$total" ]; then
      what="$what and $(workspace_leftover_in_words "$item")"
    else
      what="$what, $(workspace_leftover_in_words "$item")"
    fi
  done
  echo "🧹 Stopped ${what}, left running after the program that started it had closed. Your pages were not touched."
  tell_the_app_what_was_stopped "$1"
}

# The line the app reads onto the activity trail: contracts/shared-rules.json
# -> activityTrail.mustRecord."workspace was in use" -> marker. It is
# machinery, so the console a teacher reads leaves it out; the app writes the
# trail line from it (the same way a build's PLANTOIR_DATED line reaches the
# trail), whether the run was the app's own or a publish launchd ran.
# "<outcome> <seconds> <where this run was for> [<what> [<origin>]]": what
# is the open preview ("<course>/<section>") for a preview, and for a wait or
# a refusal on other work the item waited for and who started it.
tell_the_app_the_workspace_was_in_use() {
  local place="${WORKSPACE_TRAIL_PLACE:-setup}"
  echo "PLANTOIR_WORKSPACE_IN_USE: $1 $2 ${place// /+}${3:+ $3}"
}

# The line the app reads onto the activity trail when this folder's workspace
# HAS been made again (GitHub #684, rule 5): contracts/shared-rules.json ->
# activityTrail.mustRecord."folder set up again" -> marker. Printed after the
# new workspace exists, so a remake #94 refused (it exits inside
# remake_the_workspace with its own line) never claims one. A remake costs
# the next preview about two minutes, and "why was the first preview after
# the update so slow?" is asked days later; until #684 only a WAIT before a
# remake reached the trail, and an ordinary one left nothing. The reason is
# one word, a key of the contract's whyWords; the app holds the words, and a
# word it does not know writes the line without a reason rather than a wrong
# one. Machinery, so the console a teacher reads leaves it out; the line the
# caller printed before the remake already said why in words.
# "<reason> <where this run was for>".
note_that_this_folder_was_set_up_again() {
  local place="${WORKSPACE_TRAIL_PLACE:-setup}"
  echo "PLANTOIR_FOLDER_SET_UP_AGAIN: ${1:-unknown} ${place// /+}"
}

# Whether every address this folder's workspace publishes is on 127.0.0.1,
# this Mac's own (GitHub #684). Published addresses cannot be changed after
# a workspace is made, so one made before #684 — every address open to the
# network — is made again, once, through remake_the_workspace. Each binding
# is read in brackets: a workspace made before #684 has an EMPTY host
# address, and a check that every listed word is 127.0.0.1 would pass it by
# finding no words at all. Nothing read (no workspace, no answer) counts as
# not yet, the same way the 9084 check before it reads a missing answer.
every_published_address_is_this_macs_only() {
  local bindings
  bindings="$(docker inspect -f '{{range $p, $b := .HostConfig.PortBindings}}{{range $b}}[{{.HostIp}}]{{end}}{{end}}' "$CONTAINER_NAME" 2>/dev/null)" || return 1
  [ -n "$bindings" ] || return 1
  [ -z "${bindings//\[127.0.0.1\]/}" ]
}

# Removes this folder's workspace and makes it again, once nothing whose
# owner is running is at work in it. Every remake goes through here: the
# launchers' own checks say WHY in one line, then call this with the reason
# as one word (a key of the contract's "folder set up again".whyWords), which
# the app records once the new workspace exists (GitHub #684).
#
# The workspace is stopped and removed by its ID, never by name and never
# with -f. Two launchers started together after an update can both find the
# old workspace idle; by id, the second one's stop and remove land on the old
# workspace (already gone: harmless) rather than on the NEW one the first
# has just made — which is what stopping by name did, and is #94's shape one
# step down. A remove that fails while the old one is still there is tried
# once more, two seconds later, and then the run stops with the sentence.
#
# Work left over by a program that has closed (#378) is ended by this same
# `docker stop "$id"` and nothing else: there is no second way to end work
# in here, so there is nothing that could aim at another folder's workspace.
# The id is read from THIS folder's name, which is a hash of the disk's own
# spelling of the folder (/bin/pwd -P). Only the leftovers counted in the
# look just before the stop are named: anything that started after it — the
# look-then-stop window of tens of milliseconds — is ended unnamed, which is
# #94's own known limit (contracts: whatCountsAsRunning.knownLimits).
remake_the_workspace() {
  local because="${1:-}" id waited=0 said="" waited_for=""
  id="$(docker inspect -f '{{.Id}}' "$CONTAINER_NAME" 2>/dev/null)" || id=""
  if [ -z "$id" ]; then
    run_container_with_mount
    note_that_this_folder_was_set_up_again "$because"
    return 0
  fi
  while true; do
    look_inside_the_workspace "$id"
    case "$WORKSPACE_IS_RUNNING" in
      nothing)
        break ;;
      "a preview")
        if [ "$waited" -ge "$WORKSPACE_PREVIEW_SECONDS" ]; then
          tell_the_app_what_is_waited_for over
          echo "❌ The preview of $WORKSPACE_OPEN_PREVIEW from this folder is still open, and Plantoir needs to set this folder up again before it can go on."
          echo "   Close that preview — in Plantoir, or wherever it was started — then try again. Nothing was changed."
          tell_the_app_the_workspace_was_in_use preview "$waited" "$WORKSPACE_OPEN_PREVIEW_PLACE"
          exit 1
        fi ;;
      *)
        if [ "$waited" -ge "$WORKSPACE_WORK_SECONDS" ]; then
          tell_the_app_what_is_waited_for over
          say_the_work_did_not_finish "$WORKSPACE_WAITING_FOR"
          tell_the_app_the_workspace_was_in_use work "$waited" "$(workspace_waited_for_words "$WORKSPACE_WAITING_FOR")"
          exit 1
        fi ;;
    esac
    if [ "$WORKSPACE_WAITING_FOR" != "$said" ]; then
      say_what_is_waited_for "$WORKSPACE_WAITING_FOR"
      said="$WORKSPACE_WAITING_FOR"
      waited_for="$(workspace_waited_for_words "$WORKSPACE_WAITING_FOR")"
    fi
    sleep "$WORKSPACE_LOOK_EVERY_SECONDS"
    waited=$((waited + WORKSPACE_LOOK_EVERY_SECONDS))
  done
  if [ -n "$said" ]; then
    tell_the_app_what_is_waited_for over
  fi
  if [ "$waited" -gt 0 ]; then
    tell_the_app_the_workspace_was_in_use waited "$waited" "$waited_for"
  fi
  if [ -n "$WORKSPACE_LEFTOVERS" ]; then
    say_what_was_left_over_and_is_stopped "$WORKSPACE_LEFTOVERS"
  fi
  docker stop "$id" >/dev/null 2>&1 || true
  if ! docker rm "$id" >/dev/null 2>&1; then
    if docker inspect -f '{{.Id}}' "$id" >/dev/null 2>&1; then
      sleep 2
      if ! docker rm "$id" >/dev/null 2>&1 \
        && docker inspect -f '{{.Id}}' "$id" >/dev/null 2>&1; then
        echo "❌ Plantoir could not start the website builder for this folder. Try again, or restart this Mac if it happens again."
        exit 1
      fi
    fi
  fi
  run_container_with_mount
  note_that_this_folder_was_set_up_again "$because"
}

# The one shared workspace from before working folders each had their own.
# Superseded: it holds no content (everything lives on the host), and left
# running it would shadow the per-folder workspaces' ports. Retired only when
# nothing at all is running in it — the same look as above, without the wait
# and WITHOUT ending leftovers (#378): it is not this folder's workspace, so
# nothing this folder's launcher proves about an owner entitles it to end
# work in there. Otherwise it is left for another day, silently: it holds
# nothing of the teacher's, and the walk above already steps round its
# addresses.
retire_legacy_container() {
  local id
  id="$(docker inspect -f '{{.Id}}' teaching-quartz 2>/dev/null)" || return 0
  [ -n "$id" ] || return 0
  look_inside_the_workspace "$id"
  if [ "$WORKSPACE_IS_RUNNING" != "nothing" ] || [ -n "$WORKSPACE_LEFTOVERS" ]; then
    return 0
  fi
  echo "♻️  Clearing away the website builder that older versions of Plantoir shared between folders…"
  docker stop "$id" >/dev/null 2>&1 || true
  docker rm "$id" >/dev/null 2>&1 || true
}
# <<< PREVIEW PORT BLOCK <<<
# Where the refusal above is filed on the trail: this run's course and section,
# or the course's unit plans (#709). The first line is kept as it is:
# scripts/test_port_blocks.py and test_folder_spelling.py read it by its text.
WORKSPACE_TRAIL_PLACE="${COURSE_CODE}/${SECTION_NUM}"
[[ "$PLANS_MODE" != "true" ]] || WORKSPACE_TRAIL_PLACE="${COURSE_CODE}/plans"


run_container_with_mount() {
  ensure_image_present
  retire_legacy_container
  echo "🔗 Letting the website builder read and save your courses: $HOST_COURSES"
  # The builds folder is mounted at its OWN absolute path, unconditionally,
  # so that courses/<CODE>/.merged_output — a symlink to a path under
  # $HOME — resolves to the same place inside the container as it does
  # outside. Mounting it anywhere else would leave the link dangling in
  # here, and every build would fail on a path the teacher can plainly see
  # working in Finder. It is created before this runs: a bind mount whose
  # source does not exist is REFUSED ("bind source path does not exist"),
  # and the run stops with say_this_folder_cannot_be_reached rather than
  # building into a folder nobody can find.
  ensure_build_root
  # The source of a bind mount has to EXIST. `-v` quietly CREATED a folder at
  # whatever path it was handed; the form the PREVIEW PORT BLOCK uses refuses,
  # and refusing is the
  # better answer — a working folder renamed or deleted while this was
  # running would otherwise be silently re-made, empty, at a path nobody is
  # looking at any more. Nothing ordinary reaches this with no courses
  # folder: setup.sh makes it itself, and preview.sh and deploy.sh have both
  # already refused, for better reasons, when the course is not there.
  if [ ! -d "$HOST_COURSES" ]; then
    say_this_folder_is_not_there
    exit 1
  fi
  create_the_workspace_on_free_ports
}

# Whether this container was created with the builds mount. Containers made
# before built sites moved out of the working folder do not have it, and a
# mount cannot be added to a container that already exists — recreating is
# the only way. Listed and matched whole rather than asked for by name in a
# Go template, because the path contains a space.
container_has_builds_mount() {
  docker inspect -f '{{range .Mounts}}{{.Destination}}{{"\n"}}{{end}}' "$CONTAINER_NAME" 2>/dev/null \
    | grep -Fxq "$BUILD_ROOT"
}

probe_container_write() {
  docker exec "$CONTAINER_NAME" sh -lc 'mkdir -p /teaching/courses &&
    echo ok >/teaching/courses/.write_probe &&
    rm -f /teaching/courses/.write_probe'
}

# A long-lived container's own network namespace can wedge independently
# of everything else — Colima, the Docker daemon, and every OTHER
# container on the same machine (including a brand-new one built from
# the identical image) can be perfectly healthy while this one specific
# container can no longer resolve DNS at all. Found 2026-08-22: an
# existing working folder's Cloudflare deploy failed with wrangler's own
# "fetch failed" — a genuine connectivity error, not a bug in wrangler or
# in this script — while a brand-new working folder deployed without a
# problem seconds later. A teacher would have seen a bare Python
# traceback and no way to know their internet was never actually the
# problem. Skipped for local_folder, which needs no network at all.
probe_container_network() {
  if [[ "$TARGET" == "local_folder" ]]; then
    return 0
  fi
  local PROBE_HOST="api.cloudflare.com"
  if [[ "$TARGET" == "netlify" ]]; then
    PROBE_HOST="app.netlify.com"
  elif [[ "$TARGET" == "github" ]]; then
    PROBE_HOST="api.github.com"
  fi
  docker exec "$CONTAINER_NAME" sh -lc "getent hosts $PROBE_HOST" >/dev/null 2>&1
}

echo "🚀 Getting this folder's website builder ready…"
clear_away_this_folders_other_spelling
if docker ps -a --format '{{.Names}}' | grep -Eq "^${CONTAINER_NAME}$"; then
  CURRENT_MOUNT_SRC=$(docker inspect -f '{{range .Mounts}}{{if eq .Destination "/teaching/courses"}}{{.Source}}{{end}}{{end}}' "$CONTAINER_NAME" 2>/dev/null || echo "")
  if [[ -z "$CURRENT_MOUNT_SRC" ]]; then
    echo "♻️  Plantoir cannot find your courses from this folder's website builder, so it is setting the folder up again…"
    remake_the_workspace coursesNotFound
  elif [[ "$CURRENT_MOUNT_SRC" != "$HOST_COURSES" ]]; then
    echo "🔀 This folder's website builder was set up for a folder somewhere else:"
    echo "   • Set up for:  $CURRENT_MOUNT_SRC"
    echo "   • This folder: $HOST_COURSES"
    echo "♻️  Setting it up again for this folder…"
    remake_the_workspace otherFolder
  elif ! container_has_builds_mount; then
    # Built websites moved out of the working folder, which needs a second
    # mount this container was made without. A mount cannot be added to a
    # container that already exists.
    echo "♻️  Setting this folder up again so built websites can be kept outside your course folder…"
    remake_the_workspace buildsOutside
  else
    if docker ps --format '{{.Names}}' | grep -Eq "^${CONTAINER_NAME}$"; then
      if ! probe_container_write; then
        echo "🛑 The website builder could not save into 'courses/', so Plantoir is setting this folder up again…"
        remake_the_workspace couldNotSave
      elif ! probe_container_network; then
        echo "🔌 Plantoir lost its connection to the website builder, so it is setting this folder up again…"
        remake_the_workspace lostConnection
      else
        echo "✅ This folder's website builder is already running, and can save into 'courses/'."
      fi
    else
      echo "▶️  Starting this folder's website builder…"
      start_the_existing_workspace
      if ! probe_container_write; then
        echo "🛑 The website builder could not save into 'courses/' after it started, so Plantoir is setting this folder up again…"
        remake_the_workspace couldNotSave
      elif ! probe_container_network; then
        echo "🔌 Plantoir lost its connection to the website builder after starting it, so it is setting this folder up again…"
        remake_the_workspace lostConnection
      fi
    fi
  fi
else
  echo "🆕 Setting up a website builder for this folder…"
  run_container_with_mount
fi
# A workspace that was already here asked nothing about the builder, and may
# have been made from an earlier one, so the builder is asked for by name
# before it is written down as ready (#836).
if docker image inspect "$IMAGE" >/dev/null 2>&1; then
  note_the_builder_is_ready "$IMAGE"
fi

if [[ "$PLANS_MODE" == "true" ]]; then
  if [[ "$PLAN_STOP" == "true" ]]; then
    echo "🚀 Stopping sharing ${COURSE_CODE}'s unit plans"
  elif [[ "$PLAN_PUT_BACK" == "true" ]]; then
    : # share_plan.py says what it does, on its own lines (#992).
  else
    echo "🚀 Sharing ${COURSE_CODE}'s unit plans"
  fi
else
  SECTION_DIR_IN_CONTAINER="/teaching/courses/${COURSE_CODE}/.merged_output/section${SECTION_NUM}"
  echo "🚀 Deploying ${COURSE_CODE} S${SECTION_NUM} from: ${SECTION_DIR_IN_CONTAINER}"
fi

# >>> TOKEN HAND-OFF BLOCK >>> The token reaches the website builder through a
# pipe into a file only this deploy knows the name of (#835 F1). Until #835 it
# was one fixed path, /tmp/deploy_pat, in the ONE builder a working folder
# shares, so two deploys started together (two courses today; two sections
# once #835 narrows the hold) read each other's token or none: 29 and 6 of 60
# in a stand-in of these two steps, run in a real builder (2026-11-13). Now
# each deploy makes a fresh 0700 folder with mktemp and a 0600 file in it, the
# shape the unit-plan credential already has (#709 review M4). Only the file's
# NAME crosses into the reading step; the reading step deletes the folder
# before it does anything else, and an exit before that step is reached
# deletes it from the EXIT trap. The secret is never in an argument list, a
# `docker exec -e`, the console or the trail. scripts/test_deploy_token_handoff.py
# runs this block, two deploys at a time.
DEPLOY_PAT_FILE=""

# The reading half, run inside the builder as the start of each deploy's own
# `sh -lc`. It refuses any name that is not one this block makes, so the
# `rm -rf` can only ever remove a hand-off folder.
TAKE_THE_TOKEN='case "${PAT_FILE:-}" in /tmp/deploy_pat.*/pat) ;; *) echo "❌ Plantoir could not hand the sign-in to the website builder, so nothing was changed." >&2; exit 1 ;; esac
    tok=$(cat "$PAT_FILE"); rm -rf "${PAT_FILE%/pat}";
'

forget_the_token_file() {
  if [[ -n "$DEPLOY_PAT_FILE" ]]; then
    docker exec "$CONTAINER_NAME" sh -c 'case "$1" in /tmp/deploy_pat.*/pat) rm -rf "${1%/pat}" ;; esac' forget "$DEPLOY_PAT_FILE" >/dev/null 2>&1 || true
    DEPLOY_PAT_FILE=""
  fi
}

hand_the_token_to_the_builder() {
  # $1: the token. printf is a builtin, so it is in no process's arguments.
  DEPLOY_PAT_FILE="$(printf %s "$1" | docker exec -i "$CONTAINER_NAME" sh -c 'umask 077; d="$(mktemp -d /tmp/deploy_pat.XXXXXX)" && cat > "$d/pat" && printf %s "$d/pat"')" || DEPLOY_PAT_FILE=""  # never shown to a teacher: piped into the website builder, never printed
  if [[ "$DEPLOY_PAT_FILE" != /tmp/deploy_pat.*/pat ]]; then
    DEPLOY_PAT_FILE=""
    if [[ "$PLANS_MODE" == "true" ]]; then
      echo "❌ Plantoir could not hand the sign-in to the website builder, so nothing was shared."
    else
      echo "❌ Plantoir could not hand the sign-in to the website builder, so nothing was deployed."
    fi
    exit 1
  fi
  # Nothing in the trap may fail: under `set -e` a failing command there
  # becomes the run's exit status.
  # The work leases (#829) are given back here as well: this trap replaces
  # the one that gave them back.
  trap 'forget_the_token_file || true; if declare -F give_back_the_ready_turn >/dev/null; then give_back_the_ready_turn || true; fi; if declare -F give_back_the_work_leases >/dev/null; then give_back_the_work_leases || true; fi' EXIT
  # bash 3.2 (macOS's /bin/bash) does not run the EXIT trap when a
  # FOREGROUND command dies of SIGINT sent to the whole group (^C typed into
  # the terminal): measured, the folder was left (#835 review M1). SIGINT is
  # made an ordinary exit with the status it would have given, so the one
  # EXIT trap removes the folder.
  #
  # SIGTERM and SIGHUP are deliberately NOT trapped. Untrapped, bash ends on
  # either at once and still runs the EXIT trap (measured: nothing left, to
  # the group or to bash alone). Trapped, bash defers the trap until the
  # foreground command finishes, and the app's Stop (ScriptRunner.terminate,
  # SIGTERM to bash alone) then waited for the whole deploy: 0.0 s untrapped,
  # 19.7 s trapped against a 20 s command (#835 fix review N1).
  trap 'exit 130' INT
}
# <<< TOKEN HAND-OFF BLOCK <<<
if [[ "$TARGET" == "cloudflare" ]]; then
  hand_the_token_to_the_builder "$CF_TOKEN"
elif [[ "$TARGET" == "github" ]]; then
  hand_the_token_to_the_builder "$GITHUB_TOKEN_FOR_THIS_DEPLOY"
else
  hand_the_token_to_the_builder "$TOKEN"
fi

# ---- Sharing unit plans (#709): share_plan.py, then the Keychain ----------
# The username and password go the way the token does, through a pipe into a
# file only the user can read; share_plan.py reads it once and deletes it. The
# Keychain item is deleted only after share_plan.py succeeded: by
# --remove-password, and by --stop-sharing when no school year of the course
# is still shared.
if [[ "$PLANS_MODE" == "true" ]]; then
  # A fresh file for each share, 0600 inside its own 0700 folder (review M4):
  # one website builder serves the whole working folder, so two courses
  # shared at once must never read each other's. Its NAME is handed to
  # share_plan.py, never the secret; share_plan.py deletes both on every
  # way out.
  _plan_cred_file=""
  if [[ "$PLAN_SHARE_PROTECTED" == "true" && "$PLAN_PASSWORD_ONLY" != "true" ]]; then
    _plan_cred_file="$(printf %s "$PLAN_CRED" | docker exec -i "$CONTAINER_NAME" sh -lc 'umask 077; d="$(mktemp -d /tmp/plan_cred.XXXXXX)" && cat > "$d/cred" && printf %s "$d/cred"')"  # never shown to a teacher: piped into the website builder, never printed
    if [[ "$_plan_cred_file" != */plan_cred.*/cred ]]; then
      echo "❌ Plantoir could not hand the username and password to the website builder, so nothing was shared."
      exit 1
    fi
  fi
  PLAN_CRED=""
  if [[ -t 0 ]]; then _EXEC_TTY="-it"; else _EXEC_TTY="-i"; fi
  _plan_opts=(--year "$PLAN_YEAR")
  if [[ -n "$_plan_cred_file" ]]; then _plan_opts+=(--credential-file "$_plan_cred_file"); fi
  if [[ "$PLAN_STOP" == "true" ]]; then
    _plan_opts+=(--stop)
  elif [[ "$PLAN_PUT_BACK" == "true" ]]; then
    _plan_opts+=(--put-back)
    if [[ "$PLAN_CANCELLED" == "true" ]]; then _plan_opts+=(--cancelled); fi
    if [[ "$PLAN_DO_NOT_WAIT" == "true" ]]; then _plan_opts+=(--do-not-wait); fi
  elif [[ "$PLAN_PASSWORD_ONLY" == "true" ]]; then
    # share_plan.py only notes in the year's marker that the new password
    # waits for a share (#833); the password itself is saved after that.
    _plan_opts+=(--new-password-waiting)
  elif [[ "$PLAN_SHARE_PROTECTED" == "true" ]]; then
    _plan_opts+=(--protect)
  elif [[ "$PLAN_REMOVE_PASSWORD" == "true" ]]; then
    _plan_opts+=(--remove-password)
  fi
  if [[ "$PLAN_ANSWER_KEYS" == "true" && "$PLAN_STOP" != "true" ]]; then _plan_opts+=(--include-answer-keys); fi
  if [[ "$PLAN_KEYS_OPENLY" == "true" ]]; then _plan_opts+=(--send-answer-keys-openly); fi
  if [[ "$NON_INTERACTIVE" == "true" ]]; then _plan_opts+=(--non-interactive); fi
  _share_rc=0
  _plan_before="${PLAN_MARKER_HOST%.json}.before"
  # From here a Cancel of a Stop Sharing or a Change Password may have
  # something to put back, and before it never has: the app goes by this line
  # (stopPutsBack.steps.handedOver, #1153).
  if [[ "$PLAN_STOP" == "true" || "$PLAN_PASSWORD_ONLY" == "true" ]]; then
    echo "PLANTOIR_PLAN_STEP: ${COURSE_CODE// /+} handedOver"
  fi
  if [[ "$PLAN_PASSWORD_ONLY" == "true" ]]; then
    # The marker first, then the Keychain, then the record that would take the
    # marker back. What share_plan.py says of the saved password is kept until
    # it is true. Neither ^C nor a stop is heard between the last two.
    _noted="$(docker exec -e PLAN_COURSE="${COURSE_CODE}" "$CONTAINER_NAME" \
      sh -lc 'python3 /opt/scripts/share_plan.py --host-os mac --course "$PLAN_COURSE" "$@"' \
      share_plan "${_plan_opts[@]}")" || _share_rc=$?
    if [[ "$_share_rc" -ne 0 ]]; then
      if [[ -n "$_noted" ]]; then printf '%s\n' "$_noted" | grep -v '^PLANTOIR_PLAN_PASSWORD_SAVED:' || true; fi
      exit "$_share_rc"
    fi
    trap '' INT TERM HUP
    if ! set_plan_credential_keychain "$PLAN_CRED_TO_SAVE"; then
      docker exec -e PLAN_COURSE="${COURSE_CODE}" "$CONTAINER_NAME" \
        sh -lc 'python3 /opt/scripts/share_plan.py --host-os mac --course "$PLAN_COURSE" "$@"' \
        share_plan --year "$PLAN_YEAR" --new-password-not-saved || true
      exit 1
    fi
    PLAN_CRED_TO_SAVE=""
    if [[ -f "${_plan_before}-kept" ]]; then
      mv -f "${_plan_before}-kept" "$_plan_before"
    elif grep -q '"phase": "asking"' "$_plan_before" 2>/dev/null; then
      rm -f "$_plan_before"
    fi
    echo "✅ Saved the username and password for these unit plans in the macOS Keychain."
    if [[ -n "$_noted" ]]; then printf '%s\n' "$_noted"; fi
    exit 0
  fi
  # A Stop Sharing the putting back finishes (#1153) leaves the Keychain as
  # any other Stop Sharing does.
  _stop_to_finish="false"
  if [[ "$PLAN_PUT_BACK" == "true" ]] && grep -q '"phase": "stopping"' "$_plan_before" 2>/dev/null; then
    _stop_to_finish="true"
  fi
  # The year's marker as it is before the share, to tell a share that was put
  # back from one that got as far as the address (#992).
  _marker_before="$(cksum < "$PLAN_MARKER_HOST" 2>/dev/null || true)"
  docker exec $_EXEC_TTY \
    -e HOST_TZ_OFFSET="${HOST_TZ_OFFSET}" \
    -e PLANTOIR_RUN_BY_APP="${PLANTOIR_RUN_BY_APP:-}" \
    -e CF_ACCOUNT="${CF_ACCOUNT}" \
    -e PLAN_COURSE="${COURSE_CODE}" \
    -e PAT_FILE="${DEPLOY_PAT_FILE}" \
    "$CONTAINER_NAME" \
    sh -lc "$TAKE_THE_TOKEN"'
      CLOUDFLARE_API_TOKEN="$tok" CLOUDFLARE_ACCOUNT_ID="$CF_ACCOUNT" \
        python3 /opt/scripts/share_plan.py --host-os mac --course "$PLAN_COURSE" "$@"' \
    share_plan "${_plan_opts[@]}" || _share_rc=$?
  if [[ "$_share_rc" -eq 0 ]]; then
    if [[ "$PLAN_REMOVE_PASSWORD" == "true" && "$PLAN_STOP" != "true" ]]; then
      delete_plan_credential_keychain
    fi
    if [[ "$PLAN_STOP" == "true" || "$_stop_to_finish" == "true" ]]; then
      _still_shared="false"
      # Exactly plans-<year>.json: a marker a reference copy moved aside
      # (plans-<year>.previous-<moment>.json) is not a year still shared.
      for _marker in "courses/${COURSE_CODE}/.cloudflare_sites"/plans-[0-9][0-9][0-9][0-9].json; do
        # A marker with an address: one holding only the teacher's choices
        # names no site (#833, review L3).
        [[ -e "$_marker" ]] && grep -q '"address"' "$_marker" 2>/dev/null && _still_shared="true"
      done
      if [[ "$_still_shared" != "true" ]]; then delete_plan_credential_keychain; fi
    fi
  fi
  # A password asked for this share is kept once the plans' address may use
  # it: the share succeeded, or it got as far as giving this year an address
  # (a proof that did not finish). A share that failed before that keeps
  # nothing, so no stray Keychain item outlives it (#833, review L3); nor
  # does one that was put back, or is still to be (#992): the plans' address
  # asks for the password it asked for before.
  if [[ -n "$PLAN_CRED_TO_SAVE" ]]; then
    if [[ "$_share_rc" -eq 0 ]] || { [[ -f "$PLAN_MARKER_HOST" ]] && grep -q '"address"' "$PLAN_MARKER_HOST" 2>/dev/null \
        && [[ "$(cksum < "$PLAN_MARKER_HOST" 2>/dev/null || true)" != "$_marker_before" ]] \
        && ! grep -q '"phase": "sending"' "${PLAN_MARKER_HOST%.json}.before" 2>/dev/null; }; then
      save_the_plan_credential
    fi
    PLAN_CRED_TO_SAVE=""
  fi
  exit "$_share_rc"
fi

# Ask for a terminal only when there is one: `docker exec -t` refuses to start
# without a terminal on stdin, which is how this runs from a script or from
# CI. Everything Plantoir starts — its MCP server included — runs on a
# pseudo-terminal and takes -it, which is why its windowless deploys pass
# --non-interactive (GitHub #378). See the same note in preview.sh.
if [[ -t 0 ]]; then _EXEC_TTY="-it"; else _EXEC_TTY="-i"; fi

# Pass options via env to avoid fragile mixed quoting in sh -lc
docker exec $_EXEC_TTY \
  -e HOST_TZ_OFFSET="${HOST_TZ_OFFSET}" \
  -e DIAGNOSE="${DIAGNOSE}" \
  -e NON_INTERACTIVE="${NON_INTERACTIVE}" \
  -e PLANTOIR_RUN_BY_APP="${PLANTOIR_RUN_BY_APP:-}" \
  -e TEAM_SLUG="${TEAM_SLUG}" \
  -e TARGET="${TARGET}" \
  -e CF_ACCOUNT="${CF_ACCOUNT}" \
  -e ONE_PAGE="${ONE_PAGE}" \
  -e KEEP_IN="${KEEP_IN_THE_BUILDER}" \
  -e PUT_BACK_VERSION="${PUT_BACK_VERSION}" \
  -e REPLACING_VERSION="${REPLACING_VERSION}" \
  -e REPORT_PREFLIGHT_CHANGES="${REPORT_PREFLIGHT_CHANGES}" \
  -e PLANTOIR_PAGES_ALREADY_ASKED=1 \
  -e PAT_FILE="${DEPLOY_PAT_FILE}" \
  "$CONTAINER_NAME" \
  sh -lc "$TAKE_THE_TOKEN"'
    opts="";
    [ -n "$DIAGNOSE" ]  && opts="$opts $DIAGNOSE";
    # PARSING the flag is not enough — it has to reach the Python, which is
    # where the site-name question lives. A launcher that took the flag and
    # never forwarded it would leave a green test suite and an unchanged hang.
    [ "$NON_INTERACTIVE" = "true" ] && opts="$opts --non-interactive";
    [ -n "$TEAM_SLUG" ] && opts="$opts --team $TEAM_SLUG";
    # The one page (#1071 D4c) as one word whatever its folder is called
    # (the builds folder is under "Application Support"), so never in opts.
    if [ -n "$ONE_PAGE" ]; then set -- --one-page "$ONE_PAGE"; else set --; fi;
    # The report file (#1097) the same way: it is in the builds folder too.
    if [ -n "$REPORT_PREFLIGHT_CHANGES" ]; then
      set -- "$@" --report-preflight-changes "$REPORT_PREFLIGHT_CHANGES";
    fi;
    # GitHub Pages (#669): the kept website, and which version to send again.
    if [ -n "$KEEP_IN" ]; then set -- "$@" --keep-replaced-in "$KEEP_IN"; fi;
    if [ -n "$PUT_BACK_VERSION" ]; then
      set -- "$@" --put-back-version "$PUT_BACK_VERSION" --replacing "$REPLACING_VERSION";
    fi;
    # The course in double quotes: a code may carry one space ("AP CALC"),
    # and unquoted it reached deploy.py as two words (#378 review N1).
    # exec: a Cancel reaches this shell as well as the Python, and the shell
    # would end 130 whatever the Python makes of it. deploy.py ends well when
    # the Cancel comes after the website has gone out (#1136).
    if [ "$TARGET" = "cloudflare" ]; then
      export CLOUDFLARE_API_TOKEN="$tok" CLOUDFLARE_ACCOUNT_ID="$CF_ACCOUNT";
      exec python3 /opt/scripts/deploy.py --host-os mac --target cloudflare --course "'"$COURSE_CODE"'" --section '"$SECTION_NUM"' $opts "$@"
    elif [ "$TARGET" = "github" ]; then
      export GITHUB_PAGES_TOKEN="$tok";
      exec python3 /opt/scripts/deploy.py --host-os mac --target github --course "'"$COURSE_CODE"'" --section '"$SECTION_NUM"' $opts "$@"
    else
      export NETLIFY_AUTH_TOKEN="$tok";
      exec python3 /opt/scripts/deploy.py --host-os mac --course "'"$COURSE_CODE"'" --section '"$SECTION_NUM"' $opts "$@"
    fi
  '
# Only a deploy that went out gets here (set -e). A Cancel while the clean-up
# below runs must not turn it into one that was cancelled (#1136).
trap '' INT

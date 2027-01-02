#!/usr/bin/env bash
set -euo pipefail

# ==============================================================================
# verify.sh — end-to-end verification of local toolchain changes (maintainer use)
#
# Builds a fresh local image (quartz-teacher:dev-test) from this repository,
# checks that everything baked into it matches the working tree, then drives
# the real launcher scripts against it so you can confirm that host-side and
# image-side changes work together — the same recipe every working
# folder builds from locally.
#
# What it does, in order:
#   0. Runs the shared scripts' pure-Python unit tests (no Docker needed) so a
#      broken script fails in milliseconds rather than after a full image
#      build. Step 0 also RUNS deploy.sh AND preview.sh — hollowed out with
#      --image and a Keychain user that does not exist, so they need no
#      container, no network and no credentials — because a launcher that is
#      only ever read is a launcher nobody has started (GitHub issues #129 and
#      #124). Most of these tests are run by name below, each with its own
#      pass line; any scripts/test_*.py this file does not name is then found
#      and run by a discovery at the end of step 0.5, as Windows'
#      PythonToolchainTests discovers them, so a new file can never run on
#      Windows and nowhere on the mac (#1052).
#   1. Ensures the container runtime is up (shares an already-running Colima;
#      never stops it — safe to run alongside other Colima-based toolchains).
#   2. docker build -t quartz-teacher:dev-test .
#   3. Verifies 'export-scripts' emits launchers identical to the repo copies
#      (and that Windows launchers were converted to CRLF).
#   4. Verifies the Python scripts and Quartz patches baked into the image
#      match the working tree.
#   5. Removes this folder's existing container, then runs
#      ./preview.sh EXC2O 1 --image quartz-teacher:dev-test --full-rebuild --build-only
#      so the container is recreated FROM THE DEV-TEST IMAGE and a full static
#      build of the Example Course runs through the real launcher.
#   6. Confirms the built site exists, that it carries and links Plantoir's
#      own icon rather than Quartz's, and that the running container uses the
#      dev-test image, then prints a PASS/FAIL summary. Section 6e builds the
#      same fixture again from a folder called ".plantoir-verify-26:27" —
#      the name macOS writes when a teacher types "26/27" in Finder — in a
#      container of its own, removed before AND after, since a container left
#      behind would let the next run pass without creating one.
#      A run ended part way (Ctrl-C, a kill, a hang-up) removes the containers
#      it started and no other (#934); one that reaches its summary leaves
#      this folder's container running.
#
# Usage:
#   ./verify.sh [--no-cache] [--skip-build]
#
#   --no-cache     Build the image without Docker's layer cache.
#   --skip-build   Reuse an existing quartz-teacher:dev-test image (faster when
#                  only host-side scripts changed).
#
# Requires: courses/EXC2O (the Example Course) in this folder as the build
# fixture. courses/ is gitignored, so on a fresh clone install it first via
# ./setup.sh (answer 'y' to the Example Course prompt).
# ==============================================================================

cd "$(dirname "$0")"

DEV_TEST_IMAGE="quartz-teacher:dev-test"
# From step 1 on, every launcher this run starts writes its trail lines here,
# never into the teacher's own trail (contracts/app-rules.json ->
# launcherTrailFolder). Since #768 a deploy that builds first writes a line,
# and this run deploys often; the #768 checks below read the lines back from
# here. Exported only after step 0, whose tests read the trail a scratch
# HOME gives them.
VERIFY_TRAIL_DIR="$(mktemp -d -t plantoir-verify-trail)"
# The launchers name their container after the working folder.
CONTAINER_NAME="teaching-quartz-$(/bin/pwd -P | shasum -a 256 | cut -c1-8)"
# The launchers' own way of naming a folder they hand to a container, loaded
# out of the block the three of them share rather than spelled a second way
# here. `-v src:dst` splits on ':', so a working folder called
# "Comm Tech 26:27" cannot be named with it at all (GitHub issue #221) — and
# a known-bad pattern left in the file that demonstrates the fix is how the
# pattern comes back. Section 6e below drives the real thing from a real
# colon-named folder; this is for the checks that mount a file into a
# throwaway container.
# shellcheck disable=SC1090
source /dev/stdin <<<"$(awk '/^# >>> CONTAINER MOUNT BLOCK >>>/{inside=1} inside{print} /^# <<< CONTAINER MOUNT BLOCK <<</{inside=0}' setup.sh)"
if ! declare -f bind_mount_argument >/dev/null; then
  echo "❌ setup.sh has no CONTAINER MOUNT BLOCK — verify.sh names its mounts with the launchers' own helper."
  exit 1
fi
NO_CACHE=""
SKIP_BUILD="false"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --no-cache)   NO_CACHE="--no-cache"; shift ;;
    --skip-build) SKIP_BUILD="true"; shift ;;
    --help|-h)
      # Print the banner by finding its end rather than by a fixed line
      # number: the range used to be hard-coded, so every line added to the
      # comment above quietly truncated the help text from the bottom — the
      # part that says how to install the fixture this script requires.
      sed -n '4,/^# =\{10,\}$/p' "$0" | sed 's/^# \{0,1\}//' | sed '$d'
      exit 0 ;;
    *) echo "❌ Unknown option: $1 (see --help)"; exit 1 ;;
  esac
done

# -------------------- Result bookkeeping --------------------
RESULTS=()
FAILED="false"
pass() { RESULTS+=("✅ PASS  $1"); echo "✅ PASS  $1"; }
fail() { RESULTS+=("❌ FAIL  $1"); echo "❌ FAIL  $1"; FAILED="true"; }
# A check that could not run here (it needs the network, say) is a SKIP:
# listed and printed like a failure so it is seen, but it does not fail the
# run - and it is never a pass (#594).
skip() { RESULTS+=("⏭️  SKIP  $1"); echo "⏭️  SKIP  $1"; }

# -------------------- 0. A real terminal is required --------------------
# The launchers run the toolchain with `docker exec -it`, which refuses to
# start without a terminal on stdin. Say so now rather than failing several
# minutes in with a Docker error about attaching stdin.
if [[ ! -t 0 ]]; then
  echo "❌ verify.sh must be run from a terminal."
  echo "   The launchers use 'docker exec -it', which needs a TTY on stdin."
  echo "   To run it from a script or CI, give it one:"
  echo "     script -q /dev/null ./verify.sh"
  exit 1
fi

# -------------------- 0.1. The Mac's own python3 is 3.10 or later --------------------
# >>> HOST PYTHON >>> — extracted between these markers and run by
# scripts/test_verify_host_python.py. Keep the markers.
#
# The shared scripts use Python 3.10's syntax (`str | None`), and step 0 runs
# their tests on this Mac's own python3. The one macOS ships with the
# command-line tools is 3.9, which fails a dozen of those tests for that
# reason alone (#935), so an older one is refused here, before any of them.
require_host_python() {
  local found version
  found="$(command -v python3 || true)"
  if [[ -z "$found" ]]; then
    echo "❌ verify.sh needs Python 3.10 or later, and there is no python3 on this Mac's PATH."
    echo "   Install one (brew install python), then run this again."
    exit 1
  fi
  version="$(python3 -c 'import sys; print("%d.%d.%d" % sys.version_info[:3])' 2>/dev/null || true)"
  if ! python3 -c 'import sys; sys.exit(0 if sys.version_info >= (3, 10) else 1)' 2>/dev/null; then
    echo "❌ verify.sh needs Python 3.10 or later; the python3 it found is ${version:-one that does not run}: $found"
    echo "   The shared scripts' tests run on this Mac's own python3, and an older one fails them for that reason alone."
    echo "   Install a newer one (brew install python) or put it first on PATH, then run this again."
    exit 1
  fi
  echo "🐍 Python $version: $found"
}
# <<< HOST PYTHON <<<
require_host_python

# -------------------- 0.2. One verify.sh at a time on this Mac --------------------
# >>> VERIFY LOCK >>> — extracted between these markers and run by
# scripts/test_verify_lock.py. Keep the markers.
#
# Two runs at once corrupt each other, and not only through the image tag:
# at least six things here are shared by every run on a Mac — the
# quartz-teacher:dev-test image, 78 fixed /tmp/verify_*.log paths (some are
# grepped for PASS/FAIL), $HOME/.plantoir-verify-26:27 and its workspace,
# $HOME/.plantoir-verify-locked, and the prune fixtures. Two agents' gates
# running together on 2026-09-24 was how GitHub #280 was found. A per-run
# image tag was REJECTED: it fixes one of the six, breaks --skip-build (the
# tag it would reuse is deleted at the end), and makes every document that
# names quartz-teacher:dev-test wrong.
#
# A second run does not wait: it says who holds the lock and exits 1. A gate
# that silently queues hides the contention it is waiting on; one that fails
# at once says so. /tmp rather than $TMPDIR because sessions carry different
# TMPDIRs, and per user because /tmp is shared.
#
# The lock is a directory (mkdir is the atomic test) holding one file, the
# holder's pid, folder and start time. A lock with NO such file yet is HELD —
# its maker may be between mkdir and the write — and never taken over; a lock
# whose pid is gone is stale and is taken over, saying so. It is released on
# every exit, Ctrl-C, a kill and a hang-up included (`script` and pty.spawn
# send HUP when their parent goes), and only by the run whose pid is in it. A
# SIGKILL cannot be caught and leaves it behind: the refusal names the path.
# (Measured under /bin/bash 3.2: the EXIT trap alone already runs on INT,
# TERM and HUP — scripts/test_verify_lock.py passes with the three signal
# traps removed and fails with the EXIT trap removed. The three are kept so
# the exit status says which signal ended the run, and since #906 so the
# check running at that moment is ended too: stop_for_signal, below.)
VERIFY_LOCK="${PLANTOIR_VERIFY_LOCK:-/tmp/plantoir-verify-$(id -u).lock}"

release_verify_lock() {
  local holder=""
  if [[ -f "$VERIFY_LOCK/holder" ]]; then
    holder="$(cut -d' ' -f1 "$VERIFY_LOCK/holder" 2>/dev/null || true)"
  fi
  if [[ "$holder" == "$$" ]]; then
    rm -f "$VERIFY_LOCK/holder"
    rmdir "$VERIFY_LOCK" 2>/dev/null || true
  fi
}

# The containers this run started (#934), by name, so that a run ended part way
# removes exactly those. Most are made by a launcher, which prints no id and
# may remake its container under the same name, so the NAME is what is kept,
# and it is kept before anything is started under it: claim_container first
# removes what an earlier run left there, so from that line on whatever holds
# the name was made by this run, even if the signal comes while it is being
# made. A container no claim names is never touched.
#   claim_container   before the first container of that name is started
#   drop_container    the step is done with it: removed now
#   keep_container    left behind on purpose (a run that reached its summary)
#   remove_own_containers   every EXIT trap in this file calls it
# `command docker`, because the prune checks replace `docker` with a function.
OWN_CONTAINERS=""

claim_container() {
  command docker rm -f "$1" >/dev/null 2>&1 || true
  keep_container "$1"
  OWN_CONTAINERS="$OWN_CONTAINERS $1"
}

keep_container() {
  local name others=""
  for name in $OWN_CONTAINERS; do
    if [[ "$name" != "$1" ]]; then others="$others $name"; fi
  done
  OWN_CONTAINERS="$others"
}

drop_container() {
  command docker rm -f "$1" >/dev/null 2>&1 || true
  keep_container "$1"
}

remove_own_containers() {
  local own
  # A signal must not end the run between two containers, and stop_for_signal
  # has not run when the run is ending by itself. Ignored here, it is ignored
  # by docker too.
  trap '' HUP INT TERM
  for own in $OWN_CONTAINERS; do
    command docker rm -f "$own" >/dev/null 2>&1 || true
  done
  OWN_CONTAINERS=""
}

# The check running now (#906), started by run_check, so a signal to this
# run reaches it. Without this a signal waited: bash runs a trap only after
# its foreground child ends, so a TERM to verify.sh alone left the check
# running to its own end (measured: a 6 s child, the trap 6 s later). Now the
# check runs in the background and the run waits on it, which a signal
# interrupts at once; the trap passes the signal on to that one pid and to
# nothing else, waits for it to end (each browser check then ends its own
# Chrome, browser-checks/lib/own_processes.mjs), and exits. An INT is passed
# on as TERM, because a command bash starts in the background with no job
# control ignores INT. The pid is cleared when the check ends, so the trap
# never signals a number another process may have taken.
RUNNING_CHECK_PID=""

# One instant is not covered (#933): a signal that lands after the check has
# started and before its pid is recorded on the next line finds no pid, so it
# is not passed on and the check runs on with no parent.
run_check() {
  "$@" &
  RUNNING_CHECK_PID=$!
  local status=0
  wait "$RUNNING_CHECK_PID" || status=$?
  RUNNING_CHECK_PID=""
  return "$status"
}

stop_for_signal() {
  local passed_on="$1" status="$2"
  if [[ -n "$RUNNING_CHECK_PID" ]]; then
    kill -s "$passed_on" "$RUNNING_CHECK_PID" 2>/dev/null || true
    wait "$RUNNING_CHECK_PID" 2>/dev/null || true
    RUNNING_CHECK_PID=""
  fi
  # Bash runs an EXIT trap once, so a second signal answered after this exit
  # would end the run with the trap's work not done (#934).
  trap '' HUP INT TERM   # from here on, nothing may cut the EXIT trap short
  exit "$status"
}

take_verify_lock() {
  local holder_line holder_pid
  if ! mkdir "$VERIFY_LOCK" 2>/dev/null; then
    holder_line=""
    if [[ -f "$VERIFY_LOCK/holder" ]]; then
      holder_line="$(cat "$VERIFY_LOCK/holder" 2>/dev/null || true)"
    fi
    holder_pid="${holder_line%% *}"
    # A pause between reading the holder and acting on it, for
    # scripts/test_verify_lock.py only: it is how the takeover race is made
    # to happen every time rather than once in a thousand. Unset, nothing.
    if [[ -n "${PLANTOIR_VERIFY_LOCK_TEST_PAUSE:-}" ]]; then
      sleep "$PLANTOIR_VERIFY_LOCK_TEST_PAUSE"
    fi
    if [[ -n "$holder_pid" ]] && ! kill -0 "$holder_pid" 2>/dev/null; then
      # Taken over under a second lock, so that two runs finding the same
      # dead holder cannot both win: without it, B's rmdir removed the new,
      # still-empty lock A had just made, and both held it. Inside, the
      # holder is read AGAIN and the lock is removed only if it still names
      # the dead run.
      local took_over="false"
      if mkdir "$VERIFY_LOCK.takeover" 2>/dev/null; then
        if [[ "$(cat "$VERIFY_LOCK/holder" 2>/dev/null || true)" == "$holder_line" ]]; then
          echo "🧹 A verify.sh that is no longer running (pid $holder_pid) left its lock behind; taking it over."
          rm -f "$VERIFY_LOCK/holder"
          rmdir "$VERIFY_LOCK" 2>/dev/null || true
          if mkdir "$VERIFY_LOCK" 2>/dev/null; then
            took_over="true"
          fi
        fi
        rmdir "$VERIFY_LOCK.takeover" 2>/dev/null || true
      fi
      if [[ "$took_over" != "true" ]]; then
        echo "❌ Another verify.sh took the lock at the same moment; run this one again when it has finished."
        echo "   If nothing is running, remove $VERIFY_LOCK (and $VERIFY_LOCK.takeover if it is there)."
        exit 1
      fi
    else
      echo "❌ Another verify.sh is already running on this Mac, and two at once corrupt each other."
      if [[ -n "$holder_pid" ]]; then
        echo "   Held by pid $holder_pid: ${holder_line#* }"
      else
        echo "   Its holder has not written its name yet."
      fi
      echo "   Run this one again when it has finished. If nothing is running, remove $VERIFY_LOCK"
      exit 1
    fi
  fi
  trap 'remove_own_containers; release_verify_lock' EXIT
  trap 'stop_for_signal HUP 129' HUP
  trap 'stop_for_signal TERM 130' INT
  trap 'stop_for_signal TERM 143' TERM
  printf '%s %s (started %s)\n' "$$" "$(pwd -P)" "$(date '+%Y-%m-%d %H:%M:%S')" > "$VERIFY_LOCK/holder"
}
# <<< VERIFY LOCK <<<
take_verify_lock

# -------------------- 0.5. Pure-Python unit tests (no Docker needed) --------------------
# Every scripts/test_*.py this script hands to python3 by name is named through
# ran_by_name, which adds the name to ONE list as the run starts and prints it
# for python3 (#1052). The discovery at the end of this step runs every other
# file, deciding from that list alone and never from this script's text, so a
# name in a message or a comment can neither hide a file nor run it twice, and
# a file named through a loop variable counts like any other. The runs in
# step 2 onward come after the discovery, so their files are written in
# tests_run_by_name_later, and the end of the run checks that list against
# what those steps actually named, both ways.
_ran_by_name_list="/tmp/verify_ran_by_name.list"
: >"$_ran_by_name_list"
ran_by_name() { printf '%s\n' "$1" >>"$_ran_by_name_list"; printf '%s' "$1"; }
tests_run_by_name_later="test_build_site_domain_resolution.py test_build_site_page_changes_report.py test_class_folder.py test_coverage_tab.py test_dates_follow_the_class.py test_folder_site.py test_folder_titles.py test_front_page_lines_resolve.py test_front_page_title_repair.py test_graded_folders.py test_grove_colours.py test_links_checklist.py test_links_into_hidden_pages.py test_netlify_paths.py test_page_sources.py test_plot_drawing.py test_plots_on_the_site.py test_published_pages_record.py test_quiz_diagrams_on_the_site.py test_raw_html_pages.py test_social_card_fonts.py test_steady_dates.py test_unreadable_page_settings.py"
# A run line that hands python3 a scripts/test_*.py without ran_by_name would
# be missing from the list, so the discovery would run that file a second
# time (#1052). Comment, echo, printf, pass and fail lines are left out. The
# script reads itself by its own name: it has moved into its folder already.
_this_script="$(basename "${BASH_SOURCE[0]}")"
if [ ! -r "$_this_script" ]; then
  fail "verify.sh could not read itself ($_this_script) to check its run lines (#1052)"
fi
_bare_run_lines="$(grep -nE 'python3' "$_this_script" \
  | grep -E '(scripts/|python3( -[A-Za-z]+)* +"?)test_[A-Za-z0-9_]+\.py' \
  | grep -v 'ran_by_name' \
  | grep -vE '^[0-9]+:[[:space:]]*(#|echo|printf|pass|fail)' || true)"
if [ -z "$_bare_run_lines" ]; then
  pass "every scripts/test_*.py run line in verify.sh goes through ran_by_name (#1052)"
else
  fail "these verify.sh lines run a scripts/test_*.py without ran_by_name, so the discovery would run it again (#1052):"
  printf '%s\n' "$_bare_run_lines"
fi

# Fast, dependency-free checks that don't need the image — run first so a
# broken script.py change fails in milliseconds instead of after a full
# Docker build.
# No .pyc files. `scripts/` is a folder reference in the app's project, so
# anything left in it is copied into the bundle, mirrored into every working
# folder's `.toolchain/`, and hashed into the image tag — which means a test run
# here would hand teachers a rebuild for bytecode. Windows' PythonToolchainTests
# sets the same variable.
export PYTHONDONTWRITEBYTECODE=1

# -------------------- 0.6. Some checks run four at a time (#1095) --------------------
# The scripts/test_*.py files named in pooled_tests_named below are run
# VERIFY_JOBS at a time (4 unless set) before anything else in this step, and
# each one's output and exit status are kept in a folder of their own. Each
# check's own line further down then replays its kept output into its log and
# returns its kept status, so every PASS, FAIL and SKIP line is printed in the
# same place, in the same order, with the same words as when they ran one
# after another. VERIFY_JOBS=1 runs nothing early and every check in its own
# place, as before.
#
# Only files that need nothing shared are listed: a file that binds a port,
# reads or fakes the process table, runs or talks to a container, runs a
# launcher (deploy.sh, preview.sh, setup.sh), uses a fixed /tmp path, writes
# into a course folder, sends signals or waits on a clock stays out of the
# list and runs on its own in its place. A file not listed, a new one
# included, runs one at a time. Nothing else runs while the pool does, so
# the checks that stay in sequence never share the machine with it. The
# reasons are in mac-app/notes/1095-verify-in-parallel.md.
#
# The pool is started through run_check, so a signal to this run ends it and
# every check it has started (run_test_pool passes the signal on).
VERIFY_JOBS="${VERIFY_JOBS:-4}"
case "$VERIFY_JOBS" in
  '' | *[!0-9]* | 0)
    echo "❌ VERIFY_JOBS is how many checks run at a time: a whole number, 1 or more (it is \"$VERIFY_JOBS\")."
    exit 1
    ;;
esac
pooled_tests_named="test_helper_bootstrap.py test_starting_content_prompts.py test_graded_folders_new_course.py test_phet.py test_fetch_obsidian_addons.py test_assessment_kit.py test_install_link_readers.py test_quartz_analytics_off.py test_quartz_additions_wiring.py test_preflight_exclusions.py test_overall_backlinks.py test_course_names.py test_club_start.py test_build_reads_settings_once.py test_unit_plan_template.py test_tool_surface_digest.py test_task_box_contrast.py test_social_card_fonts.py test_sidebar_page_marker.py test_setup_curriculum_folders.py test_section_fingerprint.py test_publishable_site.py test_print_settings.py test_netlify_paths.py test_netlify_badge.py test_markdown_code.py test_machine_line_length.py test_how_i_teach.py test_graded_folders_rerun.py test_folder_titles.py test_folder_page_toc.py test_explorer_scroll.py test_deploy_netlify_headers.py test_custom_domains.py test_coverage_maps.py test_contracts.py test_config_write_race.py test_code_lines_style.py test_class_pages.py test_backup_leaves_plantoir_addons.py"
# The same for files the discovery at the end of this step finds.
pooled_tests_discovered="test_handout_starters.py test_setup_school_terms.py test_build_keeps_a_readonly_hidden_page_hidden.py test_netlify_record_a_deploy_reads.py"
_pool_dir=""

# One pooled check: run from scripts/ as the others are, its output and
# status kept under the name of its file, then its slot given back.
run_one_pooled_test() {
  local results="$1" name="$2" status=0 child=""
  trap 'kill -TERM "$child" 2>/dev/null || true; wait "$child" 2>/dev/null || true; exit 143' TERM HUP
  (cd scripts && exec python3 "$name" 3>&-) >"$results/$name.out" 2>&1 &
  child=$!
  wait "$child" || status=$?
  printf '%s\n' "$status" >"$results/$name.status"
  printf '.' >&3
}

# Runs the files named after the folder, VERIFY_JOBS at a time, and returns
# when all have ended. The slots are VERIFY_JOBS characters in a pipe: a
# check takes one before it starts and gives it back when it ends, so the
# next one starts as soon as any one ends (bash 3.2 has no `wait -n`).
run_test_pool() {
  local results="$1"
  shift
  mkfifo "$results/.slots"
  exec 3<>"$results/.slots"
  rm -f "$results/.slots"
  local slot=0
  while [ "$slot" -lt "$VERIFY_JOBS" ]; do
    printf '.' >&3
    slot=$((slot + 1))
  done
  local workers="" name slot_taken
  trap 'for worker in $workers; do kill -TERM "$worker" 2>/dev/null || true; done; wait; exit 143' TERM HUP
  for name in "$@"; do
    read -r -n 1 -u 3 slot_taken
    run_one_pooled_test "$results" "$name" &
    workers="$workers $!"
  done
  wait
  exec 3>&-
}

# `replay_or_run python3 <file>`: a pooled file's kept output and status, or,
# for any other file, the command itself, run now.
replay_or_run() {
  local name="${2:-}"
  if [ -n "$_pool_dir" ] && [ -f "$_pool_dir/$name.status" ]; then
    cat "$_pool_dir/$name.out"
    return "$(cat "$_pool_dir/$name.status")"
  fi
  "$@"
}

if [ "$VERIFY_JOBS" -gt 1 ]; then
  _pool_dir="$(mktemp -d -t plantoir-verify-pool)"
  # shellcheck disable=SC2086
  set -- $pooled_tests_named
  echo "   scripts/test_*.py: $# checks run $VERIFY_JOBS at a time first; each one's line is in its place below (#1095)"
  run_check run_test_pool "$_pool_dir" "$@" || true
  set --
fi

if (cd scripts && python3 "$(ran_by_name test_site_health.py)") >/tmp/verify_site_health_test.log 2>&1; then
  pass "site_health.py: the checks, and the words they say (scripts/test_site_health.py)"
else
  fail "site_health.py: the checks, and the words they say (scripts/test_site_health.py)"
  cat /tmp/verify_site_health_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_machine_line_length.py)") >/tmp/verify_machine_line_length_test.log 2>&1; then
  pass "every machine line the shared Python prints is at most maxCharacters long, and a shortened one says its true count (scripts/test_machine_line_length.py, #666)"
else
  fail "every machine line the shared Python prints is at most maxCharacters long (scripts/test_machine_line_length.py, #666)"
  cat /tmp/verify_machine_line_length_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_site_disagreements.py)") >/tmp/verify_site_disagreements_test.log 2>&1; then
  pass "a runnable block the site shows as plain code: one folder problem, worded as the contract's cases say, its line in the teacher's file, and the command line the site's build runs printing exactly one marker (scripts/test_site_disagreements.py, #567)"
else
  fail "a runnable block the site shows as plain code: one folder problem (scripts/test_site_disagreements.py, #567)"
  cat /tmp/verify_site_disagreements_test.log
fi

# Not toolchain tests, and deliberately not in scripts/: they live beside the
# screenshot scripts so plantoir.app's marketing data never enters the recipe
# or the image hash. They are here because nothing else runs them on the mac
# (#445). Neither reads the kept folders: HOME is an empty temporary folder
# for both, so test_marketing_folder.py's College Board extraction (which
# looks in ~/Plantoir Marketing/.sources) skips rather than reading Russell's.
# The default run of test_demo_folders.py checks the courses, colours, markers
# and every scene's files at two clock years, and the REQUESTS that would set
# each front page; the front pages themselves are set and checked only by the
# opt-in run with PLANTOIR_DEMO_FOLDERS_APP (website/README.md).
DEMO_HOME=$(mktemp -d)
if env -u PLANTOIR_CED_PDF -u PLANTOIR_DEMO_FOLDERS_APP -u PLANTOIR_DEMO_FOLDERS_COMPARE HOME="$DEMO_HOME" \
     python3 website/shots/test_demo_folders.py >/tmp/verify_demo_folders_test.log 2>&1; then
  pass "plantoir.app's demo folders: every course, colour, site marker and scene's files can be made from the repository alone in 2026 and 2027, and each front page is asked of the app correctly (website/shots/test_demo_folders.py, #445; the front pages themselves only with PLANTOIR_DEMO_FOLDERS_APP)"
else
  fail "plantoir.app's demo folders: every course, colour, site marker and scene's files can be made from the repository alone in 2026 and 2027, and each front page is asked of the app correctly (website/shots/test_demo_folders.py, #445; the front pages themselves only with PLANTOIR_DEMO_FOLDERS_APP)"
  cat /tmp/verify_demo_folders_test.log
fi
if env -u PLANTOIR_CED_PDF HOME="$DEMO_HOME" \
     python3 website/shots/test_marketing_folder.py >/tmp/verify_marketing_folder_test.log 2>&1; then
  pass "the marketing folder's file steps: idempotent, never over a changed file, the second semester in the week of 1 February (website/shots/test_marketing_folder.py)"
else
  fail "the marketing folder's file steps: idempotent, never over a changed file, the second semester in the week of 1 February (website/shots/test_marketing_folder.py)"
  cat /tmp/verify_marketing_folder_test.log
fi
rm -rf "$DEMO_HOME"

# Plantoir Help (#839): help/build_help.py and its checks, on fixtures and on
# the real help/. Stdlib only; hiutil and node are used when present.
if ! command -v node >/dev/null 2>&1; then
  echo "note: node is not on PATH, so help/tests/test_web_search.py skips its search test (the pass line below does not cover search)"
fi
if PYTHONDONTWRITEBYTECODE=1 python3 help/tests/test_build_help.py >/tmp/verify_help_test_build_help.log 2>&1; then
  pass "Help: the real help/ builds green with its 102 stubs, the Mac book has every outline id as an anchor, the web copy leaves out the assistant section, and the script keeps to Python 3.9 and the standard library (help/tests/test_build_help.py, #839)"
else
  fail "Help: the real help/ builds green with its 102 stubs, the Mac book has every outline id as an anchor, the web copy leaves out the assistant section, and the script keeps to Python 3.9 and the standard library (help/tests/test_build_help.py, #839)"
  cat /tmp/verify_help_test_build_help.log
fi
if PYTHONDONTWRITEBYTECODE=1 python3 help/tests/test_markdown.py >/tmp/verify_help_test_markdown.log 2>&1; then
  pass "Help: the page format's Markdown subset, and every refusal named with its file and line (help/tests/test_markdown.py, #839)"
else
  fail "Help: the page format's Markdown subset, and every refusal named with its file and line (help/tests/test_markdown.py, #839)"
  cat /tmp/verify_help_test_markdown.log
fi
if PYTHONDONTWRITEBYTECODE=1 python3 help/tests/test_tokens.py >/tmp/verify_help_test_tokens.log 2>&1; then
  pass "Help: menu, control, say, fact, key and count tokens resolve against the menu golden, the Swift source and the contract (help/tests/test_tokens.py, #839)"
else
  fail "Help: menu, control, say, fact, key and count tokens resolve against the menu golden, the Swift source and the contract (help/tests/test_tokens.py, #839)"
  cat /tmp/verify_help_test_tokens.log
fi
if PYTHONDONTWRITEBYTECODE=1 python3 help/tests/test_checks.py >/tmp/verify_help_test_checks.log 2>&1; then
  pass "Help: the outline owns each page's identity, and pages, scenes, links and head fields agree with it (help/tests/test_checks.py, #839)"
else
  fail "Help: the outline owns each page's identity, and pages, scenes, links and head fields agree with it (help/tests/test_checks.py, #839)"
  cat /tmp/verify_help_test_checks.log
fi
if PYTHONDONTWRITEBYTECODE=1 python3 help/tests/test_words.py >/tmp/verify_help_test_words.log 2>&1; then
  pass "Help: no machinery, no selling, no typed counts, quoted runs or whole contract sentences typed by hand, and doubtful uses of publish and deploy listed for the page's reviewer (help/tests/test_words.py, #839)"
else
  fail "Help: no machinery, no selling, no typed counts, quoted runs or whole contract sentences typed by hand, and doubtful uses of publish and deploy listed for the page's reviewer (help/tests/test_words.py, #839)"
  cat /tmp/verify_help_test_words.log
fi
if PYTHONDONTWRITEBYTECODE=1 python3 help/tests/test_macbook.py >/tmp/verify_help_test_macbook.log 2>&1; then
  pass "Help: the Mac Help book's Info.plist, pages and both indexes, read back with hiutil, rebuilt atomically and quietly (help/tests/test_macbook.py, #839)"
else
  fail "Help: the Mac Help book's Info.plist, pages and both indexes, read back with hiutil, rebuilt atomically and quietly (help/tests/test_macbook.py, #839)"
  cat /tmp/verify_help_test_macbook.log
fi
if PYTHONDONTWRITEBYTECODE=1 python3 help/tests/test_web_search.py >/tmp/verify_help_test_web_search.log 2>&1; then
  pass "Help: the web copy, its assistant switch, platform runs, search (run with node), --release-web and --serve (help/tests/test_web_search.py, #839)"
else
  fail "Help: the web copy, its assistant switch, platform runs, search (run with node), --release-web and --serve (help/tests/test_web_search.py, #839)"
  cat /tmp/verify_help_test_web_search.log
fi
if PYTHONDONTWRITEBYTECODE=1 python3 help/tests/test_windows_form.py >/tmp/verify_help_test_windows_form.log 2>&1; then
  pass "Help: the Windows app's Help folder: every page in Windows' words, PC for the computer, Windows' own pictures or none, and a release refused while a name has no Windows words (help/tests/test_windows_form.py, #886)"
else
  fail "Help: the Windows app's Help folder: every page in Windows' words, PC for the computer, Windows' own pictures or none, and a release refused while a name has no Windows words (help/tests/test_windows_form.py, #886)"
  cat /tmp/verify_help_test_windows_form.log
fi
if PYTHONDONTWRITEBYTECODE=1 python3 help/tests/test_web_switch.py >/tmp/verify_help_test_web_switch.log 2>&1; then
  pass "Help: the website's Mac and Windows switch: the web copy holds the PC pages in windows/, in Windows' words, each page links to the same page of the other set without a script, and what Windows' form owes stops the web copy going live (help/tests/test_web_switch.py, #840)"
else
  fail "Help: the website's Mac and Windows switch: the web copy holds the PC pages in windows/, in Windows' words, each page links to the same page of the other set without a script, and what Windows' form owes stops the web copy going live (help/tests/test_web_switch.py, #840)"
  cat /tmp/verify_help_test_web_switch.log
fi

if (cd scripts && python3 "$(ran_by_name test_getting_ready_turn.py)") >/tmp/verify_getting_ready_turn_test.log 2>&1; then
  pass "Launchers: one at a time gets the website builder ready, and setup.sh --prepare-builder does only that (scripts/test_getting_ready_turn.py, bundle B)"
else
  fail "Launchers: one at a time gets the website builder ready, and setup.sh --prepare-builder does only that (scripts/test_getting_ready_turn.py, bundle B)"
  cat /tmp/verify_getting_ready_turn_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_section_fingerprint.py)") >/tmp/verify_section_fingerprint_test.log 2>&1; then
  pass "section_fingerprint.py: the \"— Edited\" fingerprint's rule 2 leaves How I Teach out, and the default stays rule 1 until Windows moves (scripts/test_section_fingerprint.py, #330)"
else
  fail "section_fingerprint.py: the \"— Edited\" fingerprint's rule 2 leaves How I Teach out, and the default stays rule 1 until Windows moves (scripts/test_section_fingerprint.py, #330)"
  cat /tmp/verify_section_fingerprint_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_recipe_folders.py)") >/tmp/verify_recipe_folders_test.log 2>&1; then
  pass "the toolchain recipe's folder list agrees everywhere it is copied (scripts/test_recipe_folders.py)"
else
  fail "the toolchain recipe's folder list agrees everywhere it is copied (scripts/test_recipe_folders.py)"
  cat /tmp/verify_recipe_folders_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_toolchain_bytecode.py)") >/tmp/verify_toolchain_bytecode_test.log 2>&1; then
  pass "compiled Python never reaches the bundle or renames the image (scripts/test_toolchain_bytecode.py, #747)"
else
  fail "compiled Python never reaches the bundle or renames the image (scripts/test_toolchain_bytecode.py, #747)"
  cat /tmp/verify_toolchain_bytecode_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_starting_content_prompts.py)") >/tmp/verify_starting_content_test.log 2>&1; then
  pass "setup_course.py: what a teacher who declined the ready-made pages is told, and what lands in the course (scripts/test_starting_content_prompts.py)"
else
  fail "setup_course.py: what a teacher who declined the ready-made pages is told, and what lands in the course (scripts/test_starting_content_prompts.py)"
  cat /tmp/verify_starting_content_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_install_link_readers.py)") >/tmp/verify_install_link_readers_test.log 2>&1; then
  pass "setup_course.py and the coverage map: every link shape the contract names is read by the installer's and the map's link readers (scripts/test_install_link_readers.py)"
else
  fail "setup_course.py and the coverage map: every link shape the contract names is read by the installer's and the map's link readers (scripts/test_install_link_readers.py)"
  cat /tmp/verify_install_link_readers_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_markdown_code.py)") >/tmp/verify_markdown_code_test.log 2>&1; then
  pass "markdown_code.py: a link written inside code is not a link, for the build's and the installer's readers and the coverage map (scripts/test_markdown_code.py, #313)"
else
  fail "markdown_code.py: a link written inside code is not a link, for the build's and the installer's readers and the coverage map (scripts/test_markdown_code.py, #313)"
  cat /tmp/verify_markdown_code_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_graded_folders_rerun.py)") >/tmp/verify_graded_rerun_test.log 2>&1; then
  pass "setup_course.py: a re-run writes a saved marks pool back as it was (scripts/test_graded_folders_rerun.py)"
else
  fail "setup_course.py: a re-run writes a saved marks pool back as it was (scripts/test_graded_folders_rerun.py)"
  cat /tmp/verify_graded_rerun_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_deploy_sh_destination.py)") >/tmp/verify_deploy_sh_destination_test.log 2>&1; then
  pass "deploy.sh with no destination typed deploys where the course's settings say, each saved destination a leg of its own, and a typed --target still wins (scripts/test_deploy_sh_destination.py, #668)"
else
  fail "deploy.sh with no destination typed deploys where the course's settings say, each saved destination a leg of its own, and a typed --target still wins (scripts/test_deploy_sh_destination.py, #668)"
  cat /tmp/verify_deploy_sh_destination_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_fetch_obsidian_addons.py)") >/tmp/verify_fetch_obsidian_addons_test.log 2>&1; then
  pass "mac-app/Vendor/fetch-obsidian-addons.sh reads every pin out of the real contract, the escaped NULs #780 keeps in it included (scripts/test_fetch_obsidian_addons.py, #864)"
else
  fail "mac-app/Vendor/fetch-obsidian-addons.sh reads every pin out of the real contract (scripts/test_fetch_obsidian_addons.py, #864)"
  cat /tmp/verify_fetch_obsidian_addons_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_setup_course_deploy_target.py)") >/tmp/verify_setup_deploy_target_test.log 2>&1; then
  pass "setup_course.py: a re-run keeps the destination the new-course window wrote, and a command-line course is given none (scripts/test_setup_course_deploy_target.py, #668)"
else
  fail "setup_course.py: a re-run keeps the destination the new-course window wrote, and a command-line course is given none (scripts/test_setup_course_deploy_target.py, #668)"
  cat /tmp/verify_setup_deploy_target_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_graded_folders_new_course.py)") >/tmp/verify_graded_new_course_test.log 2>&1; then
  pass "setup_course.py: a new course is written its marks pool, as both apps write it (scripts/test_graded_folders_new_course.py)"
else
  fail "setup_course.py: a new course is written its marks pool, as both apps write it (scripts/test_graded_folders_new_course.py)"
  cat /tmp/verify_graded_new_course_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_folder_titles.py)") >/tmp/verify_folder_titles_test.log 2>&1; then
  pass "setup_course.py: a folder's index page names it in a title YAML reads back, by the titleQuoting rule (scripts/test_folder_titles.py, #506)"
else
  fail "setup_course.py: a folder's index page names it in a title YAML reads back, by the titleQuoting rule (scripts/test_folder_titles.py, #506)"
  cat /tmp/verify_folder_titles_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_course_code_rule.py)") >/tmp/verify_course_code_rule_test.log 2>&1; then
  pass "setup_course.py: a typed course code is asked the apps' rule, every courseCode case (scripts/test_course_code_rule.py, #402)"
else
  fail "setup_course.py: a typed course code is asked the apps' rule, every courseCode case (scripts/test_course_code_rule.py, #402)"
  cat /tmp/verify_course_code_rule_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_contracts.py)") >/tmp/verify_contracts_test.log 2>&1; then
  pass "contracts.py: the scripts can read the Plantoir contract (scripts/test_contracts.py)"
else
  fail "contracts.py: the scripts can read the Plantoir contract (scripts/test_contracts.py)"
  cat /tmp/verify_contracts_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_deploy_netlify_headers.py)") >/tmp/verify_deploy_headers_test.log 2>&1; then
  pass "deploy.py: Netlify ad-badge suppression (scripts/test_deploy_netlify_headers.py)"
else
  fail "deploy.py: Netlify ad-badge suppression (scripts/test_deploy_netlify_headers.py)"
  cat /tmp/verify_deploy_headers_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_quartz_analytics_off.py)") >/tmp/verify_analytics_off_test.log 2>&1; then
  pass "build_site.py: Quartz's own page-view counter, which nobody set up, is switched off in every build (#594, scripts/test_quartz_analytics_off.py)"
else
  fail "build_site.py: Quartz's own page-view counter is not switched off (scripts/test_quartz_analytics_off.py, #594)"
  cat /tmp/verify_analytics_off_test.log
fi
if (cd scripts && replay_or_run python3 "$(ran_by_name test_netlify_badge.py)") >/tmp/verify_netlify_badge_test.log 2>&1; then
  pass "netlify_badge.py: shared ad-badge suppression module, and the hosts a page's scripts import code from allowed - never a fetch target (#594, scripts/test_netlify_badge.py)"
else
  fail "netlify_badge.py: shared ad-badge suppression module (scripts/test_netlify_badge.py)"
  cat /tmp/verify_netlify_badge_test.log
fi

if bash scripts/test_build_output_link.sh >/tmp/verify_build_output_link_test.log 2>&1; then
  pass "the launchers keep built websites outside the working folder, for every state an existing folder can be in (scripts/test_build_output_link.sh)"
else
  fail "the launchers keep built websites outside the working folder, for every state an existing folder can be in (scripts/test_build_output_link.sh)"
  cat /tmp/verify_build_output_link_test.log
fi

if bash scripts/test_container_mount.sh >/tmp/verify_container_mount_test.log 2>&1; then
  pass "the launchers name a teacher's folder in a form that survives a colon in it, and all three use it (scripts/test_container_mount.sh)"
else
  fail "the launchers name a teacher's folder in a form that survives a colon in it, and all three use it (scripts/test_container_mount.sh)"
  cat /tmp/verify_container_mount_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_deploy_course_dir_resolution.py)") >/tmp/verify_deploy_course_dir_test.log 2>&1; then
  pass "deploy.py: course directory resolution under a native build root (scripts/test_deploy_course_dir_resolution.py)"
else
  fail "deploy.py: course directory resolution under a native build root (scripts/test_deploy_course_dir_resolution.py)"
  cat /tmp/verify_deploy_course_dir_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_deploy_non_interactive.py)") >/tmp/verify_deploy_non_interactive_test.log 2>&1; then
  pass "deploy: a publish nobody is there to answer questions for refuses rather than waiting or guessing (scripts/test_deploy_non_interactive.py)"
else
  fail "deploy: a publish nobody is there to answer questions for refuses rather than waiting or guessing (scripts/test_deploy_non_interactive.py)"
  cat /tmp/verify_deploy_non_interactive_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_deploy_cloudflare_project.py)") >/tmp/verify_deploy_cloudflare_project_test.log 2>&1; then
  pass "deploy: Cloudflare's own deploy tool is never left a question to ask, and a deleted project is made again (scripts/test_deploy_cloudflare_project.py)"
else
  fail "deploy: Cloudflare's own deploy tool is never left a question to ask, and a deleted project is made again (scripts/test_deploy_cloudflare_project.py)"
  cat /tmp/verify_deploy_cloudflare_project_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_backup_leaves_plantoir_addons.py)") >/tmp/verify_backup_addons_test.log 2>&1; then
  pass "the setup wizard's backup leaves Plantoir's Obsidian add-ons out and keeps the teacher's own (scripts/test_backup_leaves_plantoir_addons.py, #495)"
else
  fail "the setup wizard's backup leaves Plantoir's Obsidian add-ons out and keeps the teacher's own (scripts/test_backup_leaves_plantoir_addons.py, #495)"
  cat /tmp/verify_backup_addons_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_reference_course.py)") >/tmp/verify_reference_course_test.log 2>&1; then
  pass "a course kept for reference is never deployed, at every door the shared toolchain owns (scripts/test_reference_course.py)"
else
  fail "a course kept for reference is never deployed, at every door the shared toolchain owns (scripts/test_reference_course.py)"
  cat /tmp/verify_reference_course_test.log
fi

# The teacher's How I Teach page is never on the website (#209): the name
# rule against the contract's nameCases, discovery, preflight, the lists the
# copy loops read and the final sweep. The real build is checked further down.
if (cd scripts && replay_or_run python3 "$(ran_by_name test_how_i_teach.py)") >/tmp/verify_how_i_teach_test.log 2>&1; then
  pass "the How I Teach page is never listed, copied or left in a site's pages (scripts/test_how_i_teach.py)"
else
  fail "the How I Teach page is never listed, copied or left in a site's pages (scripts/test_how_i_teach.py)"
  cat /tmp/verify_how_i_teach_test.log
fi

# What the LOCAL model is shown has not moved a byte (#209's plan review):
# the full digest of toolSchemas.local, made by research/ai-assist/toolhash.py.
if (cd scripts && replay_or_run python3 "$(ran_by_name test_tool_surface_digest.py)") >/tmp/verify_tool_digest_test.log 2>&1; then
  pass "the local assistant's thirteen tools are the ones routing was measured against (scripts/test_tool_surface_digest.py)"
else
  fail "the local assistant's thirteen tools are the ones routing was measured against (scripts/test_tool_surface_digest.py)"
  cat /tmp/verify_tool_digest_test.log
fi

# DEPLOY puts a site online; PUBLISH only marks a page (#443, v1.4.4). The
# sentences that said publish for a deploy were moved; this keeps them moved,
# in the mac app's Swift, the launchers and the shared Python. Reads files only.
if (cd scripts && python3 "$(ran_by_name test_deploy_words.py)") >/tmp/verify_deploy_words_test.log 2>&1; then
  pass "no sentence a teacher reads says publish for a deploy (scripts/test_deploy_words.py, #443)"
else
  fail "no sentence a teacher reads says publish for a deploy (scripts/test_deploy_words.py, #443)"
  cat /tmp/verify_deploy_words_test.log
fi

# Every question a script asks is named for the app, and one the app has no
# answer for stops the run (#1019, app-rules.json -> scriptQuestions).
if (cd scripts && python3 "$(ran_by_name test_script_questions.py)") >/tmp/verify_script_questions_test.log 2>&1; then
  pass "every question a script can ask carries its name (scripts/test_script_questions.py)"
else
  fail "every question a script can ask carries its name (scripts/test_script_questions.py)"
  cat /tmp/verify_script_questions_test.log
fi

# RUNS deploy.sh, where the test above only reads it. That distinction is the
# reason this exists: the flag was written on a machine with no bash, and
# starting the script found two things in prompt_for_cf_account that reading it
# had not (GitHub issue #129). No Docker, no network, no credentials.
if (cd scripts && python3 "$(ran_by_name test_deploy_sh_questions.py)") >/tmp/verify_deploy_sh_questions_test.log 2>&1; then
  pass "deploy.sh: every question it can ask refuses under the flag, and is still asked without it (scripts/test_deploy_sh_questions.py)"
else
  fail "deploy.sh: every question it can ask refuses under the flag, and is still asked without it (scripts/test_deploy_sh_questions.py)"
  cat /tmp/verify_deploy_sh_questions_test.log
fi

# The same for preview.sh, which took --non-interactive on 2026-09-09 (GitHub
# issue #124) because a scheduled publish BUILDS before it publishes. Its own
# file rather than a class in the one above: this drives a different launcher,
# and the twin's completeness test only ever asks about deploy.sh's questions.
if (cd scripts && python3 "$(ran_by_name test_preview_sh_questions.py)") >/tmp/verify_preview_sh_questions_test.log 2>&1; then
  pass "preview.sh: the one question it can ask refuses under the flag, and is still asked without it (scripts/test_preview_sh_questions.py)"
else
  fail "preview.sh: the one question it can ask refuses under the flag, and is still asked without it (scripts/test_preview_sh_questions.py)"
  cat /tmp/verify_preview_sh_questions_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_preview_while_deploying.py)") >/tmp/verify_preview_while_deploying_test.log 2>&1; then
  pass "preview.sh: a section being deployed cannot be previewed, whoever deploys it, and a build or an unreadable process table does not refuse (scripts/test_preview_while_deploying.py, #381)"
else
  fail "preview.sh: a section being deployed cannot be previewed, whoever deploys it, and a build or an unreadable process table does not refuse (scripts/test_preview_while_deploying.py, #381)"
  cat /tmp/verify_preview_while_deploying_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_deploy_while_its_section_deploys.py)") >/tmp/verify_deploy_while_its_section_deploys_test.log 2>&1; then
  pass "deploy.sh and preview.sh --build-only: a section still being deployed (a deploy set for later, even one whose run was ended, or deploy.sh) is not deployed again (scripts/test_deploy_while_its_section_deploys.py, #439)"
else
  fail "deploy.sh and preview.sh --build-only: a section still being deployed (a deploy set for later, even one whose run was ended, or deploy.sh) is not deployed again (scripts/test_deploy_while_its_section_deploys.py, #439)"
  cat /tmp/verify_deploy_while_its_section_deploys_test.log
fi

# deploy.sh holds a build and a publish lease while it works, whoever started
# it (#962), so the app's Deploy greys for one it did not start (GitHub #829): the real deploy.sh to a
# folder, every case of workLeases.launcherLeases, its two trail lines, the
# six lines, the start read in UTC across the hour the clocks go back, no
# lease when the start cannot be read, the ways out a trap sees, and kill -9
# leaving leases whose owner is gone.
if (cd scripts && python3 "$(ran_by_name test_deploy_sh_work_leases.py)") >/tmp/verify_deploy_sh_work_leases_test.log 2>&1; then
  pass "deploy.sh holds a build and a publish lease for its section while it works and gives them back, whoever started it (scripts/test_deploy_sh_work_leases.py, #829)"
else
  fail "deploy.sh holds a build and a publish lease for its section while it works and gives them back, whoever started it (scripts/test_deploy_sh_work_leases.py, #829)"
  cat /tmp/verify_deploy_sh_work_leases_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_colour_scheme_names.py)") >/tmp/verify_colour_scheme_names_test.log 2>&1; then
  pass "a colour scheme's name never names the machinery (scripts/test_colour_scheme_names.py, #383)"
else
  fail "a colour scheme's name never names the machinery (scripts/test_colour_scheme_names.py, #383)"
  cat /tmp/verify_colour_scheme_names_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_scheme_colours.py)") >/tmp/verify_scheme_colours_test.log 2>&1; then
  pass "links, folder names, buttons and plots, the current page on its band and a link pointed at, and the small grey words: at least 4.5:1 in every colour scheme, light and dark, and a look that already was is unchanged (scripts/test_scheme_colours.py, #1195)"
else
  fail "links, folder names, buttons, plots, the current page, a link pointed at or the small grey words: a colour too faint in a colour scheme, or a look changed that did not need it (scripts/test_scheme_colours.py, #1195)"
  cat /tmp/verify_scheme_colours_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_sidebar_page_marker.py)") >/tmp/verify_sidebar_page_marker_test.log 2>&1; then
  pass "the sidebar's page dot: at least 3:1 on the sidebar in every colour scheme, light and dark, and no rule on a link, its hover or the current page (scripts/test_sidebar_page_marker.py, #515)"
else
  fail "the sidebar's page dot: too faint in a colour scheme, a rule on the sidebar's links, or not carried to the site (scripts/test_sidebar_page_marker.py, #515)"
  cat /tmp/verify_sidebar_page_marker_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_explorer_scroll.py)") >/tmp/verify_explorer_scroll_test.log 2>&1; then
  pass "the sidebar scrolls only itself when a page opens: Quartz's scrollIntoView replaced on every build, once, skipping an entry in a closed folder (scripts/test_explorer_scroll.py, #611)"
else
  fail "the sidebar may still move the page as it opens: the build patch did not apply, applied twice, or explorer.inline.ts changed shape (scripts/test_explorer_scroll.py, #611)"
  cat /tmp/verify_explorer_scroll_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_overflow_list_ids.py)") >/tmp/verify_overflow_list_ids_test.log 2>&1; then
  pass "the side lists' labels come from a counter, one per list, on every build and in the image and the Windows runtime, the old fixed label brought up to date (scripts/test_overflow_list_ids.py, #1085)"
else
  fail "the side lists' labels may be random or shared: every page would change on every build (scripts/test_overflow_list_ids.py, #1085)"
  cat /tmp/verify_overflow_list_ids_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_page_list_order.py)") >/tmp/verify_page_list_order_test.log 2>&1; then
  pass "a curriculum folder's list goes by name with numbers as numbers, every other list newest first, two pages with the same date by name, in every build, the image and the Windows runtime (scripts/test_page_list_order.py, #1085, #1086)"
else
  fail "a list's order may depend on the build, or the Curriculum list is out of order (scripts/test_page_list_order.py, #1085, #1086)"
  cat /tmp/verify_page_list_order_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_code_lines_style.py)") >/tmp/verify_code_lines_style_test.log 2>&1; then
  pass "every code block's line numbers: one gutter style with its hairline for static and runnable blocks, no ligatures in code, the editor's colour categories the contract's, and a handout's wrapped line hung under its code (scripts/test_code_lines_style.py, #585)"
else
  fail "every code block's line numbers or the editor's colours are not as the contract and each other say (scripts/test_code_lines_style.py, #585)"
  cat /tmp/verify_code_lines_style_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_folder_spelling.py)") >/tmp/verify_folder_spelling_test.log 2>&1; then
  pass "one working folder, one spelling: every spelling of a folder names one website builder and one builds folder (scripts/test_folder_spelling.py, #189)"
else
  fail "one working folder, one spelling: every spelling of a folder names one website builder and one builds folder (scripts/test_folder_spelling.py, #189)"
  cat /tmp/verify_folder_spelling_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_launcher_words.py)") >/tmp/verify_launcher_words_test.log 2>&1; then
  pass "Launchers: no line a teacher reads says container, Docker or image, and every bar can reach the step it watches a launcher for (scripts/test_launcher_words.py, #382)"
else
  fail "Launchers: no line a teacher reads says container, Docker or image, and every bar can reach the step it watches a launcher for (scripts/test_launcher_words.py, #382)"
  cat /tmp/verify_launcher_words_test.log
fi

# Printable pages (#454): which pages opt in and which make a site carry the
# print engine, a teacher's own PDF resolved against Media, the gate, and the
# printPdfNotFound finding; then the corners, page labels and words a printed
# page carries. Both read the contract; stdlib only. Since #455 the same file
# runs runnable code's cases too: the language table, which fences run and
# where they can sit, ids, what a site carries, the engine's overlay, and the
# words file.
if (cd scripts && python3 "$(ran_by_name test_page_features.py)") >/tmp/verify_page_features_test.log 2>&1; then
  pass "pages that ask for more: printing, a page's own PDF, runnable code, and the engines a site carries (scripts/test_page_features.py, #454, #455)"
else
  fail "pages that ask for more: printing, a page's own PDF, runnable code, and the engines a site carries (scripts/test_page_features.py, #454, #455)"
  cat /tmp/verify_page_features_test.log
fi

# Live input (#583): which built pages a publish isolates (a block that can
# ask, and nothing from another website the headers would break), each
# host's MEASURED spelling of a page's path, the marked _headers block -
# replaced, never appended, beside the badge rule - Cloudflare's 100 rules,
# and the note lines. Reads the contract; stdlib only.
if (cd scripts && python3 "$(ran_by_name test_isolation_headers.py)") >/tmp/verify_isolation_headers_test.log 2>&1; then
  pass "live input: which pages a publish lets ask for input as the program runs, each host's spelling of their paths, the _headers block replaced beside the badge rule, Cloudflare's 100 rules and the note lines (scripts/test_isolation_headers.py, #583)"
else
  fail "live input: which pages a publish lets ask for input as the program runs, each host's spelling of their paths, the _headers block replaced beside the badge rule, Cloudflare's 100 rules and the note lines (scripts/test_isolation_headers.py, #583)"
  cat /tmp/verify_isolation_headers_test.log
fi

# A folder deploy's links name real files (#849): each page is its folder's
# index page, every address in a page and every address the site's scripts make
# is written from there, and public/ is never touched. Stdlib only.
if (cd scripts && replay_or_run python3 "$(ran_by_name test_folder_site.py)") >/tmp/verify_folder_site_test.log 2>&1; then
  pass "a folder deploy's links: every folderPageAddresses case, each link names a file, the built site is untouched, and a script that finds the site's root another way stops the build (#849)"
else
  fail "a folder deploy's links: the folderPageAddresses rule does not hold (scripts/test_folder_site.py, #849)"
  cat /tmp/verify_folder_site_test.log
fi

# Page addresses on Netlify (#628): a Netlify publish lower-cases the path of
# each same-site link in memory (never public/), leaving references, %-escapes,
# the query, the fragment, data-slug, <guid> and every script alone; the bytes
# uploaded are the bytes the manifest names; the router and link previews
# follow only on a marked page. Reads the contract; stdlib only.
if (cd scripts && replay_or_run python3 "$(ran_by_name test_netlify_paths.py)") >/tmp/verify_netlify_paths_test.log 2>&1; then
  pass "page addresses on Netlify: every netlifyPageAddresses case, page links lower-cased in memory and nothing else moved (data-slug, the feed's guid, scripts and the CSP's hashes kept, alias pages still found by fetchCanonical), the bytes uploaded are the bytes the manifest names, public/ never written, and the router's edit made once (scripts/test_netlify_paths.py, #628)"
else
  fail "page addresses on Netlify: the netlifyPageAddresses rule does not hold (scripts/test_netlify_paths.py, #628)"
  cat /tmp/verify_netlify_paths_test.log
fi

# Runnable Swift (#493): the key a block is cached by, the toolchain id, what
# the launcher's plan writes and what the build's prepare gives the site and
# says, and that the Swift image's recipe holds every pin and flag the
# contract names. Stdlib only; the compiler itself is the Swift gate below.
if (cd scripts && python3 "$(ran_by_name test_swift_blocks.py)") >/tmp/verify_swift_blocks_test.log 2>&1; then
  pass "runnable Swift: the cache key, the toolchain id, the launcher's plan, the build's prepare and its words, the Swift image's pins and flags, the trail's PLANTOIR_SWIFT: line from a real build log, and what a failed build tells the teacher and leaves in state.json (scripts/test_swift_blocks.py, #493, #635, #642)"
else
  fail "runnable Swift: the cache key, the toolchain id, the launcher's plan, the build's prepare and its words, the Swift image's pins and flags, the trail's PLANTOIR_SWIFT: line from a real build log, and what a failed build tells the teacher and leaves in state.json (scripts/test_swift_blocks.py, #493, #635, #642)"
  cat /tmp/verify_swift_blocks_test.log
fi

# preview.sh's Swift step prints the PLANTOIR_SWIFT: line on every ending but
# "already there" (#635): its block cut out and run with bash 3.2 against a
# stand-in docker that runs the real swift_blocks.py got-ready.
if (cd scripts && python3 "$(ran_by_name test_swift_launcher_marker.py)") >/tmp/verify_swift_launcher_marker_test.log 2>&1; then
  pass "preview.sh says how getting Swift ready ended - built, from cached layers, no room, waited, or failed and why - in one PLANTOIR_SWIFT: line after the teacher's sentence, which for a failure is the one its reason calls for, and the state.json that reason writes (scripts/test_swift_launcher_marker.py, #635, #642)"
else
  fail "preview.sh says how getting Swift ready ended - built, from cached layers, no room, waited, or failed and why - in one PLANTOIR_SWIFT: line after the teacher's sentence, which for a failure is the one its reason calls for, and the state.json that reason writes (scripts/test_swift_launcher_marker.py, #635, #642)"
  cat /tmp/verify_swift_launcher_marker_test.log
fi

# Runnable Swift on Windows (#570), run here as well as in Windows'
# PythonToolchainTests (#802): the fetch, the compile wrapper's Windows
# environment and its tidy, against fake installs that run nothing. The parts
# that need Windows' own expand.exe or msvcrt are skipped here and say so.
if (cd scripts && python3 "$(ran_by_name test_swift_windows.py)") >/tmp/verify_swift_windows_test.log 2>&1; then
  pass "runnable Swift on Windows: the fetch's pins and trim, the compile wrapper's environment (the toolchain's bin and System32 and nothing else), its tidy and what it caches, read on this Mac against fake installs (scripts/test_swift_windows.py, #570, #802)"
else
  fail "runnable Swift on Windows: the fetch, the compile wrapper's environment, its tidy or what it caches does not hold (scripts/test_swift_windows.py, #570, #802)"
  cat /tmp/verify_swift_windows_test.log
fi

# The shared tests this run takes into the image because they need
# python-frontmatter (seven) or Pillow (test_grove_colours.py, #1052) say so
# when run directly on a Mac without it (#907): one
# line and exit 77, while in the image and on Windows a missing module stays a
# failure. Read here, on the host, with the modules kept from the child.
if (cd scripts && python3 "$(ran_by_name test_image_only_tests_say_so.py)") >/tmp/verify_image_only_tests_say_so.log 2>&1; then
  pass "the shared tests that need python-frontmatter or Pillow open with one block per module: on a Mac without it, one line naming the module and verify.sh, exit 77; anywhere else a missing module stays a failure (scripts/test_image_only_tests_say_so.py, #907)"
else
  fail "a shared test that needs python-frontmatter or Pillow does not say so on a Mac, or turns a missing module into something other than a failure elsewhere (scripts/test_image_only_tests_say_so.py, #907)"
  cat /tmp/verify_image_only_tests_say_so.log
fi

# No launcher a test runs writes the teacher's real trail (#738): every test
# file that runs one imports launcher_test_trail, and deploy.sh's own
# note_on_the_trail, run under a scratch HOME, writes into the helper's folder.
if (cd scripts && python3 "$(ran_by_name test_launcher_tests_keep_their_trail.py)") >/tmp/verify_launcher_tests_trail.log 2>&1; then
  pass "every test that runs a launcher keeps its trail in a temporary folder: each imports launcher_test_trail, and deploy.sh's own note_on_the_trail writes there and not into HOME, which it does with the redirect taken away (scripts/test_launcher_tests_keep_their_trail.py, #738)"
else
  fail "a test that runs a launcher could write the teacher's real trail (scripts/test_launcher_tests_keep_their_trail.py, #738)"
  cat /tmp/verify_launcher_tests_trail.log
fi

# A Curriculum connection folded into a box (#1070): the map, the pages taught
# and the installer read it as they read the section under a heading. Stdlib and
# python-frontmatter only.
if (cd scripts && python3 "$(ran_by_name test_folded_curriculum_connection.py)") >/tmp/verify_folded_connection_test.log 2>&1; then
  pass "curriculum connections: folded into a box they give the same coverage map and the same installed pages as listed in full, over whole example courses (scripts/test_folded_curriculum_connection.py, #1070)"
else
  fail "curriculum connections: folded into a box they give the same coverage map and the same installed pages as listed in full, over whole example courses (scripts/test_folded_curriculum_connection.py, #1070)"
  cat /tmp/verify_folded_connection_test.log
fi

# A new course's connections start folded into a box, an existing course's stay
# as they are (#1070, ruling 138): the real wizard, in-process.
if (cd scripts && python3 "$(ran_by_name test_new_course_connections_folded.py)") >/tmp/verify_new_course_folded_test.log 2>&1; then
  pass "setup_course.py: a new course's Curriculum connections start folded into a box, one already there stays as it is, and every shipped connection can be turned (scripts/test_new_course_connections_folded.py, #1070)"
else
  fail "setup_course.py: a new course's Curriculum connections start folded into a box, one already there stays as it is, and every shipped connection can be turned (scripts/test_new_course_connections_folded.py, #1070)"
  cat /tmp/verify_new_course_folded_test.log
fi

# Mermaid served by the site itself (#566): which sites carry the engine, and
# the mermaid.inline.ts patch that loads it from there. Stdlib only.
if (cd scripts && python3 "$(ran_by_name test_mermaid_assets.py)") >/tmp/verify_mermaid_assets_test.log 2>&1; then
  pass "diagrams: Mermaid carried by a site only while a page students can see has a diagram, and loaded from the site instead of cdnjs (scripts/test_mermaid_assets.py, #566)"
else
  fail "diagrams: Mermaid carried by a site only while a page students can see has a diagram, and loaded from the site instead of cdnjs (scripts/test_mermaid_assets.py, #566)"
  cat /tmp/verify_mermaid_assets_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_typesetting_files.py)" && python3 "$(ran_by_name test_typeset.py)") >/tmp/verify_typeset_test.log 2>&1; then
  pass "a .tex file into a PDF: what the builder carries is pinned and its licences recorded, the PDF lands beside the file, a failure is said (scripts/test_typesetting_files.py, scripts/test_typeset.py, #1254)"
else
  fail "a .tex file into a PDF: what the builder carries, or where the PDF lands and what is said (scripts/test_typesetting_files.py, scripts/test_typeset.py, #1254)"
  cat /tmp/verify_typeset_test.log
fi

# The engine that draws statistical plots (#1093): Vega and Vega-Lite pinned the
# same in both recipes, a changed byte refused, nothing outside read. The real
# two files run inside the image, in section 4. Stdlib only.
if (cd scripts && python3 "$(ran_by_name test_plot_engine.py)") >/tmp/verify_plot_engine_test.log 2>&1; then
  pass "statistical plots: Vega and Vega-Lite pinned the same for both platforms, a file that is not the pinned one refused, nothing outside the plot read (scripts/test_plot_engine.py, #1093)"
else
  fail "statistical plots: Vega and Vega-Lite pinned the same for both platforms, a file that is not the pinned one refused, nothing outside the plot read (scripts/test_plot_engine.py, #1093)"
  cat /tmp/verify_plot_engine_test.log
fi

# KaTeX served by the site itself (#494): the copy from Quartz's own package
# and the latex.ts patch that links it; and (#455) the edits that wire
# Plantoir's additions into a section's Quartz copy. Stdlib only.
if (cd scripts && python3 "$(ran_by_name test_katex_assets.py)") >/tmp/verify_katex_assets_test.log 2>&1; then
  pass "maths: KaTeX's stylesheet, copy-tex and faces copied into every site, and latex.ts linking them instead of a CDN (scripts/test_katex_assets.py, #494)"
else
  fail "maths: KaTeX's stylesheet, copy-tex and faces copied into every site, and latex.ts linking them instead of a CDN (scripts/test_katex_assets.py, #494)"
  cat /tmp/verify_katex_assets_test.log
fi
# The site's own fonts (#566): the carried faces against their hashes, the
# stylesheet every page links, and a typed font downloaded once. No network.
if (cd scripts && python3 "$(ran_by_name test_site_fonts.py)") >/tmp/verify_site_fonts_test.log 2>&1; then
  pass "fonts: every website carries its own, each file as pinned, and none names Google; a typed font downloaded once and kept (scripts/test_site_fonts.py, #566)"
else
  fail "fonts: every website carries its own, each file as pinned, and none names Google; a typed font downloaded once and kept (scripts/test_site_fonts.py, #566)"
  cat /tmp/verify_site_fonts_test.log
fi
# Font variables quote one family at a time, and the "System fonts" choice
# gets the system stack first (#629). The generated-CSS cases need a node of
# 22.6 or later and skip without one; 6h's index.css check below reads the
# real built stylesheet either way. Stdlib only.
if (cd scripts && python3 "$(ran_by_name test_font_variables.py)") >/tmp/verify_font_variables_test.log 2>&1; then
  pass "font variables: each family in a stack quoted on its own, the system-font choice on the system stack, a single family byte for byte as before (scripts/test_font_variables.py, #629)"
else
  fail "font variables: each family in a stack quoted on its own, the system-font choice on the system stack, a single family byte for byte as before (scripts/test_font_variables.py, #629)"
  cat /tmp/verify_font_variables_test.log
fi
# Nothing the build starts in Node prints a deprecation into the teacher's
# console (#640): NODE_OPTIONS carries --disable-warning=DEP0040 for Quartz
# and the figure helper alike. Section 5 reads the real build log for it.
# Stdlib only.
if (cd scripts && python3 "$(ran_by_name test_node_warnings.py)") >/tmp/verify_node_warnings_test.log 2>&1; then
  pass "Node's punycode deprecation silenced for Quartz and the figure helper, that one warning only, an existing NODE_OPTIONS kept (scripts/test_node_warnings.py, #640)"
else
  fail "Node's punycode deprecation is not silenced for every node the build starts, or more than it is silenced (scripts/test_node_warnings.py, #640)"
  cat /tmp/verify_node_warnings_test.log
fi
if (cd scripts && replay_or_run python3 "$(ran_by_name test_quartz_additions_wiring.py)") >/tmp/verify_quartz_wiring_test.log 2>&1; then
  pass "Plantoir's additions are wired into a section's Quartz copy once, in the right places, and a second build changes nothing (scripts/test_quartz_additions_wiring.py, #455)"
else
  fail "Plantoir's additions are wired into a section's Quartz copy once, in the right places, and a second build changes nothing (scripts/test_quartz_additions_wiring.py, #455)"
  cat /tmp/verify_quartz_wiring_test.log
fi

# Task boxes students tick (#519): the box's edge, its tick and a ticked
# item's words stand out in every colour scheme, light and dark, and the dark
# theme's paper ink on white. Stdlib only.
if (cd scripts && replay_or_run python3 "$(ran_by_name test_task_box_contrast.py)") >/tmp/verify_task_box_contrast_test.log 2>&1; then
  pass "task boxes: the edge and the tick at least 3:1, a ticked item's words at least 4.5:1, in every colour scheme, light and dark, with no fill, and the dark theme's paper ink (scripts/test_task_box_contrast.py, #519)"
else
  fail "task boxes: a colour too faint in a colour scheme, a fill on a ticked box, or no paper ink for the dark theme (scripts/test_task_box_contrast.py, #519)"
  cat /tmp/verify_task_box_contrast_test.log
fi

# Self-check quizzes (#563): every recognise and answers.parse case through
# the folder check's mirror, the line in the teacher's file, the
# quizzesNotReady finding, the words and pages files the site reads, and the
# pages the check reads. Stdlib only.
if (cd scripts && python3 "$(ran_by_name test_quizzes.py)") >/tmp/verify_quizzes_test.log 2>&1; then
  pass "self-check quizzes: every quiz shape the contract names read by the folder check, its lines in the teacher's file, the quizzesNotReady finding, and the files the site reads (scripts/test_quizzes.py, #563)"
else
  fail "self-check quizzes: every quiz shape the contract names read by the folder check, its lines in the teacher's file, the quizzesNotReady finding, and the files the site reads (scripts/test_quizzes.py, #563)"
  cat /tmp/verify_quizzes_test.log
fi

# My Progress (#545): the two settings (read as include_curriculum_coverage
# is), the headings, the build's gate over every sections and gate case, the
# tables' labels, Key Links first, the words, the marker lines, and the
# build's own steps - the page, the plan, the sidebar pin and the emitter's
# wiring - over temporary folders. Stdlib only.
if (cd scripts && python3 "$(ran_by_name test_my_progress.py)") >/tmp/verify_my_progress_test.log 2>&1; then
  pass "My Progress: the settings, the headings, the build's gate over every contract case, the labels, Key Links first, the words, the marker, the page, the plan, the sidebar pin and the emitter's wiring (scripts/test_my_progress.py, #545)"
else
  fail "My Progress: the settings, the headings, the build's gate over every contract case, the labels, Key Links first, the words, the marker, the page, the plan, the sidebar pin and the emitter's wiring (scripts/test_my_progress.py, #545)"
  cat /tmp/verify_my_progress_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_unit_plan_template.py)") >/tmp/verify_unit_plan_template_test.log 2>&1; then
  pass "unit plans: the template's two stylesheets are the example's blocks plus the one --ok edit, every shipped class keeps its rule, the fonts are the pinned bytes, and every page is noindex with every link resolving (scripts/test_unit_plan_template.py, #707)"
else
  fail "unit plans: the template's stylesheets, fonts and pages (scripts/test_unit_plan_template.py, #707)"
  cat /tmp/verify_unit_plan_template_test.log
fi

# Test authoring (#751): every assessment.kitFormat case through the skill's
# own check_kit.py, the worked example and its marks template, the example
# checks (OK, and a changed answer named), the Marking Guide's points and its
# teacher-decides sentence, and no firearms context in any example. Stdlib only.
if (cd scripts && replay_or_run python3 "$(ran_by_name test_assessment_kit.py)") >/tmp/verify_assessment_kit_test.log 2>&1; then
  pass "test authoring: every kit-format contract case through check_kit.py, the worked example, its marks template, its checks and its Marking Guide (scripts/test_assessment_kit.py, #751)"
else
  fail "test authoring: the kit format and the skill's templates (scripts/test_assessment_kit.py, #751)"
  cat /tmp/verify_assessment_kit_test.log
fi

# Marking tests from scanned papers (#750, 750a). Each runs the skill's own
# scripts as subprocesses with invented names only, and skips a case, saying
# so, where Poppler or tectonic is missing. Redaction: the nine kinds of scan
# the plan review measured and three everyday ones, each stopped with CHECK
# or blanked with no name ink left, against the committed blank tests.
# Report comments (#752): every commentNames case, directly and through the
# runner, and the plantoir-report-comments skill's files. Class results
# (#750, 750c): every results case through class_results.py, and the named
# grade tables and documents (gradeCases, documentCases). Stdlib only.
# Both skills are HELD from v2.0.0 (#750, shared-rules.json ->
# printablePages.agentGuidance.held): their folders are in
# held/agent_guidance/skills, which neither app copies into a working folder,
# and these tests find them there through the contract's held.place.
# The file names are written out whole so that the discovery at the end of
# step 0.5 sees them as run here (#1052).
for marking_test in test_marking_redact.py test_marking_names.py test_marking_guard.py test_marking_sheets.py test_marking_comments.py test_marking_results.py; do
  if (cd scripts && python3 -B "$(ran_by_name "$marking_test")") >"/tmp/verify_${marking_test%.py}.log" 2>&1; then
    pass "marking: scripts/$marking_test (#750, 750a and 750c; comments #752)"
  else
    fail "marking: scripts/$marking_test (#750, 750a and 750c; comments #752)"
    cat "/tmp/verify_${marking_test%.py}.log"
  fi
done

# Held skills (#750, 2026-11-13): marking and report comments are deferred from
# v2.0.0. A held skill is not where both apps copy skills from, and nothing a
# working folder receives, no greeting or sentence, neither app, not Help and
# not the website names or offers it (shared-rules.json -> printablePages.agentGuidance.held).
if (cd scripts && python3 -B "$(ran_by_name test_held_skills.py)") >/tmp/verify_held_skills_test.log 2>&1; then
  pass "held skills: marking and report comments are installed nowhere and offered by nothing (scripts/test_held_skills.py, #750)"
else
  fail "held skills: marking and report comments are installed nowhere and offered by nothing (scripts/test_held_skills.py, #750)"
  cat /tmp/verify_held_skills_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_print_settings.py)") >/tmp/verify_print_settings_test.log 2>&1; then
  pass "printable pages: the corners, page labels and words a printed page carries (scripts/test_print_settings.py, #454)"
else
  fail "printable pages: the corners, page labels and words a printed page carries (scripts/test_print_settings.py, #454)"
  cat /tmp/verify_print_settings_test.log
fi

# Diagrams and graphs (#485 E1): the fences, the tidying and key every engine
# shares, the cache, the clock, the restart after a diagram that never
# finishes, the gate and the words - against a stand-in engine, stdlib only.
# The real engines are checked in the image below.
if (cd scripts && python3 "$(ran_by_name test_geogebra_engine.py)") >/tmp/verify_geogebra_engine_test.log 2>&1; then
  pass "GeoGebra's engine: the pinned zip, the web3d codebase kept, the language files left out, six replacements each made exactly once or nothing written, and the Dockerfile's three addresses, tried in order against one hash (scripts/test_geogebra_engine.py, #578, #1231)"
else
  fail "GeoGebra's engine: the pinned zip, the six replacements and the Dockerfile layer (scripts/test_geogebra_engine.py, #578)"
fi
# Circuits (#487): the recipe that builds the simulator, and the pass over
# the pages. Stdlib only; the real simulator is checked in the image below.
if (cd scripts && python3 "$(ran_by_name test_circuit_engine.py)") >/tmp/verify_circuit_engine_test.log 2>&1; then
  pass "The circuit simulator's recipe: the pinned source, each change made exactly once or nothing written, the licence, what was changed and the source beside it, and the Dockerfile's three addresses, tried in order against one hash (scripts/test_circuit_engine.py, #487)"
else
  fail "The circuit simulator's recipe or its Dockerfile layer (scripts/test_circuit_engine.py, #487)"
  cat /tmp/verify_circuit_engine_test.log
fi
if (cd scripts && python3 "$(ran_by_name test_circuits.py)") >/tmp/verify_circuits_test.log 2>&1; then
  pass "Circuits: the blocks, settings, files, addresses, keys, what a site carries, the manifest, the folder problem and its parts, and the page a teacher draws on, answered by the preview and never written to the site - $(grep '^Ran ' /tmp/verify_circuits_test.log) (scripts/test_circuits.py, #487)"
else
  fail "Circuits (scripts/test_circuits.py, #487)"
  cat /tmp/verify_circuits_test.log
fi
if (cd scripts && python3 "$(ran_by_name test_figures.py)") >/tmp/verify_figures_test.log 2>&1; then
  pass "diagrams and graphs: fences, tidying, the cache and its clock, what a site carries, and the words (scripts/test_figures.py, #485)"
else
  fail "diagrams and graphs: fences, tidying, the cache and its clock, what a site carries, and the words (scripts/test_figures.py, #485)"
  cat /tmp/verify_figures_test.log
fi
# GeoGebra sketches (#578): every geogebraFences case - the fences, the
# settings and commands, geogebra.org addresses, the file lookup, the keys,
# the gate - the pass that writes the manifest and the thumbnails, the folder
# problem, and where the transformer stands. Stdlib only.
if (cd scripts && python3 "$(ran_by_name test_geogebra.py)") >/tmp/verify_geogebra_test.log 2>&1; then
  pass "GeoGebra sketches: the fences, settings, commands, files (published once), keys, the gate, the manifest, the folder problem, the transformer's place, and a text pin that the site's loader closes GeoGebra's dialogs rather than removing them (scripts/test_geogebra.py, #578, #755)"
else
  fail "GeoGebra sketches: the fences, settings, commands, files, keys, gate or folder problem (scripts/test_geogebra.py, #578)"
  cat /tmp/verify_geogebra_test.log
fi
# Every https address a script opens is opened through https_trust.py, which on
# Windows has Windows check the certificate and here is urllib unchanged, and
# nothing turns the check off (#1228). Stdlib only; no network.
if (cd scripts && python3 "$(ran_by_name test_https_trust.py)") >/tmp/verify_https_trust_test.log 2>&1; then
  pass "web addresses: every script opens one through the one shared place, where Windows checks the certificate on Windows and nothing changes elsewhere, and nothing turns the check off (scripts/test_https_trust.py, #1228)"
else
  fail "web addresses: a script opens one of its own, or the certificate check is not what it must be (scripts/test_https_trust.py, #1228)"
  cat /tmp/verify_https_trust_test.log
fi
# GeoGebra's and PhET's own frames, pasted (#1207): every pastedFrames case,
# and that the sketch and simulation passes take the blocks from there.
if (cd scripts && python3 "$(ran_by_name test_pasted_frames.py)") >/tmp/verify_pasted_frames_test.log 2>&1; then
  pass "Pasted GeoGebra and PhET frames: each becomes the block that shows the site's own copy, the teacher's file untouched, any other website's frame left as pasted (scripts/test_pasted_frames.py, #1207)"
else
  fail "Pasted GeoGebra and PhET frames (scripts/test_pasted_frames.py, #1207)"
  cat /tmp/verify_pasted_frames_test.log
fi
# PhET simulations (#674), and the folder every file a page downloads is kept
# in (keptDownloads): every phetFences and keptDownloads case, against a PhET
# of the test's own (never phet.colorado.edu), the stop and where it stands
# in the build, and the folder problem. Stdlib only.
if (cd scripts && replay_or_run python3 "$(ran_by_name test_phet.py)") >/tmp/verify_phet_test.log 2>&1; then
  pass "PhET simulations and kept downloads: the fences, settings, names, languages, the address that always starts yotta=false&allowLinks=false, the kept folder and its checks, prune, marker and stop lines, the build stopping before Quartz when a simulation cannot be downloaded, the site's files and the folder problem - $(grep '^Ran ' /tmp/verify_phet_test.log) (scripts/test_phet.py, #674)"
else
  fail "PhET simulations or kept downloads (scripts/test_phet.py, #674)"
  cat /tmp/verify_phet_test.log
fi
# Tunes (#679): every musicFences case (fences, settings, sounds and the
# directives the build writes, %% lines, descriptions, lines), the sounds
# kept beside the simulations (keptDownloads, kind sounds) against a sound
# server of the test's own, the stop and where it stands in the build, and
# the folder problem. Stdlib only; its RealEngineTests SKIP here (no engine
# on the host) and run in the image through check_music_rules_against_the_site.py.
if (cd scripts && python3 "$(ran_by_name test_music.py)") >/tmp/verify_music_test.log 2>&1; then
  pass "Tunes: the fences, settings, sounds and the directives the build writes, %% lines, descriptions, line numbers, the kept sounds and their pins, the build stopping before Quartz when a sound cannot be downloaded, the site's files and the folder problem - $(grep '^Ran ' /tmp/verify_music_test.log) (scripts/test_music.py, #679)"
else
  fail "Tunes (scripts/test_music.py, #679)"
  cat /tmp/verify_music_test.log
fi
# 3D models (#691): every modelFences case (embeds, fences, settings, files,
# the bytes the STL reader is given, the views, what a site carries, the
# parts of each problem), over cubes made in code; the recipe that adapts
# three.js; and the page's own arithmetic in this Mac's Node, which it names
# and SKIPS without one. Stdlib only, no network.
if (cd scripts && python3 "$(ran_by_name test_models.py)" && python3 "$(ran_by_name test_models_engine.py)") >/tmp/verify_models_test.log 2>&1; then
  pass "3D models: embeds, blocks, settings, files looked into, the views and buttons, the site's files, the folder problem in its parts, and the recipe that adapts three.js - $(grep '^Ran ' /tmp/verify_models_test.log | tr '\n' ' ')(scripts/test_models.py, test_models_engine.py, #691)"
else
  fail "3D models (scripts/test_models.py or test_models_engine.py, #691)"
  cat /tmp/verify_models_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_port_blocks.py)") >/tmp/verify_port_blocks_test.log 2>&1; then
  pass "the launchers walk forty blocks for a folder's preview addresses, skip any another folder holds, and say so truthfully when none is free (scripts/test_port_blocks.py)"
else
  fail "the launchers walk forty blocks for a folder's preview addresses, skip any another folder holds, and say so truthfully when none is free (scripts/test_port_blocks.py)"
  cat /tmp/verify_port_blocks_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_trail_lock.py)") >/tmp/verify_trail_lock_test.log 2>&1; then
  pass "every launcher adds its line to the activity trail holding the app's lock, so a trim never loses it (scripts/test_trail_lock.py)"
else
  fail "every launcher adds its line to the activity trail holding the app's lock, so a trim never loses it (scripts/test_trail_lock.py)"
  cat /tmp/verify_trail_lock_test.log
fi

# RUNS deploy.sh's folder publish from a working folder whose own name has a
# colon, to relative folders with colons in them (GitHub issue #227): where
# each one lands, and that a copy that did not finish is never "Published".
if (cd scripts && python3 "$(ran_by_name test_deploy_folder_target.py)") >/tmp/verify_deploy_folder_target_test.log 2>&1; then
  pass "deploy.sh: a publish to a folder lands in the folder it names, and a copy that did not finish says so (scripts/test_deploy_folder_target.py)"
else
  fail "deploy.sh: a publish to a folder lands in the folder it names, and a copy that did not finish says so (scripts/test_deploy_folder_target.py)"
  cat /tmp/verify_deploy_folder_target_test.log
fi

# A site an earlier version of Plantoir built is built again before it is
# deployed (GitHub #746): deploy.sh's stamp comparison, the real launcher
# publishing to a folder, build_site.py's stamp and deploy.py's one rebuild.
if (cd scripts && python3 "$(ran_by_name test_deploy_toolchain_stamp.py)") >/tmp/verify_deploy_toolchain_stamp_test.log 2>&1; then
  pass "a site an earlier version of Plantoir built is built again before it is deployed, once (scripts/test_deploy_toolchain_stamp.py, #746)"
else
  fail "a site an earlier version of Plantoir built is built again before it is deployed, once (scripts/test_deploy_toolchain_stamp.py, #746)"
  cat /tmp/verify_deploy_toolchain_stamp_test.log
fi

# The social sharing card opens only the fonts Plantoir offers (GitHub #766):
# every socialCardFonts case through social_card.py's own functions, a real
# file at an absolute path or beyond ../ never opened, and the apps' font
# catalogs pinned to the list. Skips where the host Python has no Pillow
# (Windows' PythonToolchainTests runs it on the runtime's). The card's half
# runs again inside the image, against the baked script and contract, after
# the image is built.
if (cd scripts && replay_or_run python3 "$(ran_by_name test_social_card_fonts.py)") >/tmp/verify_social_card_fonts_test.log 2>&1; then
  pass "the social sharing card opens only the fonts Plantoir offers (scripts/test_social_card_fonts.py, #766)"
else
  fail "the social sharing card opens only the fonts Plantoir offers (scripts/test_social_card_fonts.py, #766)"
  cat /tmp/verify_social_card_fonts_test.log
fi

# No tracked file stores a credential-shaped literal (GitHub #844): an address
# with a username and password in it whose host is not a reserved example
# name, a Basic header whose base64 decodes to a pair, or a prefixed token
# (Netlify, GitHub, AWS, Slack, a private key) not named by its SHA-256 in the
# test's allow-list. A secret scanner flagged two invented #709 fixtures on
# 2026-11-13; this fails first. Pure stdlib.
if (cd scripts && python3 "$(ran_by_name test_no_stored_credentials.py)") >/tmp/verify_no_stored_credentials_test.log 2>&1; then
  pass "no tracked file stores a credential-shaped literal (scripts/test_no_stored_credentials.py, #844)"
else
  fail "no tracked file stores a credential-shaped literal (scripts/test_no_stored_credentials.py, #844)"
  cat /tmp/verify_no_stored_credentials_test.log
fi

# A course's name is cleaned of control characters where it is read (GitHub
# #780): every contract case, and the three readers (the landing title, the
# sharing card, setup_course's saved name). Pure stdlib apart from the card,
# which skips without Pillow.
if (cd scripts && replay_or_run python3 "$(ran_by_name test_course_names.py)") >/tmp/verify_course_names_test.log 2>&1; then
  pass "a course's name is cleaned of control characters where it is read (scripts/test_course_names.py, #780)"
else
  fail "a course's name is cleaned of control characters where it is read (scripts/test_course_names.py, #780)"
  cat /tmp/verify_course_names_test.log
fi

# A section's custom domain is read one way (GitHub #904): every case of
# contracts/file-formats.json -> customDomainReading against
# custom_domains.for_destination. Pure stdlib; build_site's use of it runs
# against the real image further down (test_build_site_domain_resolution.py).
if (cd scripts && replay_or_run python3 "$(ran_by_name test_custom_domains.py)") >/tmp/verify_custom_domains_test.log 2>&1; then
  pass "a section's custom domain is read as the contract says, a folder never has one and a wrong type is none (scripts/test_custom_domains.py, #904)"
else
  fail "a section's custom domain is read as the contract says, a folder never has one and a wrong type is none (scripts/test_custom_domains.py, #904)"
  cat /tmp/verify_custom_domains_test.log
fi

# A value from a course's settings is written into the site's TypeScript as an
# escaped string (GitHub #871): every typescriptStrings case, and every writer
# (title, locale, baseUrl, fonts, colours, footer) read back from its file and
# run again over its own output. Pure stdlib; Node reads the literals back
# when it is on PATH.
if (cd scripts && python3 "$(ran_by_name test_typescript_strings.py)") >/tmp/verify_typescript_strings_test.log 2>&1; then
  pass "a quote or a backslash in a short label, a footer, a domain or a font reads back as typed (scripts/test_typescript_strings.py, #871)"
else
  fail "a quote or a backslash in a short label, a footer, a domain or a font reads back as typed (scripts/test_typescript_strings.py, #871)"
  cat /tmp/verify_typescript_strings_test.log
fi

# A deploy reuses the last build only when nothing has changed (GitHub #768,
# #741): every buildFreshness.reuseTheLastBuild case through toolchain_paths
# and deploy.sh's own question, and the real deploy.sh and deploy.py.
if (cd scripts && python3 "$(ran_by_name test_build_freshness_reuse.py)") >/tmp/verify_build_freshness_reuse_test.log 2>&1; then
  pass "a deploy reuses the last build only when nothing in the course changed, a deletion included (scripts/test_build_freshness_reuse.py, #768)"
else
  fail "a deploy reuses the last build only when nothing in the course changed, a deletion included (scripts/test_build_freshness_reuse.py, #768)"
  cat /tmp/verify_build_freshness_reuse_test.log
fi

# A refused publishing token is explained in the launchers' own words, and a
# SAVED token is cleared only when the service says no (GitHub #695, #716):
# pins both launchers' lines to app-rules.json -> failureExplanations, and
# RUNS deploy.sh's saved-token checks with curl answering 000/4xx/5xx.
if (cd scripts && python3 "$(ran_by_name test_deploy_token_refusal.py)") >/tmp/verify_deploy_token_refusal_test.log 2>&1; then
  pass "deploy.sh: a refused token is explained in the launchers' words, and a saved one is cleared only when the service says no (scripts/test_deploy_token_refusal.py)"
else
  fail "deploy.sh: a refused token is explained in the launchers' words, and a saved one is cleared only when the service says no (scripts/test_deploy_token_refusal.py)"
  cat /tmp/verify_deploy_token_refusal_test.log
fi

# The teacher's deploy tokens from Settings (GitHub #696): deploy.sh's --token
# mode, the paste rule, the end date, and the check against the folder's class
# websites before a token is saved, at Settings and at a deploy's own paste,
# all run from contracts/shared-rules.json -> deployTokens with the Keychain
# and curl stubbed.
if (cd scripts && python3 "$(ran_by_name test_deploy_tokens.py)") >/tmp/verify_deploy_tokens_test.log 2>&1; then
  pass "deploy.sh: a deploy token is checked before it is saved, from Settings and at a deploy's paste (scripts/test_deploy_tokens.py, #696)"
else
  fail "deploy.sh: a deploy token is checked before it is saved, from Settings and at a deploy's paste (scripts/test_deploy_tokens.py, #696)"
  cat /tmp/verify_deploy_tokens_test.log
fi

# Two deploys, two writers, two previews at once (GitHub #835): each deploy's
# token reaches the website builder through a file of its own; the course's
# config and its shared pages survive two builds writing them together; and a
# serving preview never stops another one handed the same address.
for _two_at_once in test_deploy_token_handoff test_shared_writes_two_at_once test_two_previews_one_address; do
  if (cd scripts && python3 "$(ran_by_name "${_two_at_once}.py")") >"/tmp/verify_${_two_at_once}.log" 2>&1; then
    pass "two at once: scripts/${_two_at_once}.py (#835)"
  else
    fail "two at once: scripts/${_two_at_once}.py (#835)"
    cat "/tmp/verify_${_two_at_once}.log"
  fi
done

if (cd scripts && python3 "$(ran_by_name test_verify_host_python.py)") >/tmp/verify_host_python_test.log 2>&1; then
  pass "verify.sh says which python3 it found and refuses one older than 3.10 before any test (scripts/test_verify_host_python.py, #935)"
else
  fail "verify.sh says which python3 it found and refuses one older than 3.10 before any test (scripts/test_verify_host_python.py, #935)"
  cat /tmp/verify_host_python_test.log
fi
if (cd scripts && python3 "$(ran_by_name test_verify_lock.py)") >/tmp/verify_lock_test.log 2>&1; then
  pass "verify.sh lets one run at a time hold this Mac, names the holder to a second, and lets go on every exit (scripts/test_verify_lock.py)"
else
  fail "verify.sh lets one run at a time hold this Mac, names the holder to a second, and lets go on every exit (scripts/test_verify_lock.py)"
  cat /tmp/verify_lock_test.log
fi

# An empty answer (lsof, grep, find or docker port finding nothing) is not
# the end of a run under pipefail, and the #684 port check's retry loop
# really looks again (GitHub #972).
if (cd scripts && python3 "$(ran_by_name test_verify_empty_looks.py)") >/tmp/verify_empty_looks_test.log 2>&1; then
  pass "an empty answer does not end verify.sh, and the port check's retry loop looks again (scripts/test_verify_empty_looks.py, #972)"
else
  fail "an empty answer does not end verify.sh, and the port check's retry loop looks again (scripts/test_verify_empty_looks.py, #972)"
  cat /tmp/verify_empty_looks_test.log
fi

# preview.sh announces the address the app opens, or says it cannot and stops;
# it never announces a port it guessed (GitHub #235). Runs the launcher's own
# functions with docker answering as told, so it needs no Docker at all.
if (cd scripts && python3 "$(ran_by_name test_preview_address.py)") >/tmp/verify_preview_address_test.log 2>&1; then
  pass "preview.sh announces the preview's real address or stops, never a guessed one (scripts/test_preview_address.py)"
else
  fail "preview.sh announces the preview's real address or stops, never a guessed one (scripts/test_preview_address.py)"
  cat /tmp/verify_preview_address_test.log
fi

# preview.sh makes sure this Mac can reach the builder before it builds, and
# stops in seconds when every try is refused (GitHub #234). Runs the launcher's
# own functions with docker, curl and sleep answering as told — no Docker, no
# network, no waiting. The previews verify.sh runs are --build-only, which
# asks nothing, so none of them exercises the probe against a real forward;
# a serving preview checked by hand is that proof (documentation/03).
if (cd scripts && python3 "$(ran_by_name test_preview_reach.py)") >/tmp/verify_preview_reach_test.log 2>&1; then
  pass "preview.sh checks this Mac can reach the builder before building, and stops only on a refusal (scripts/test_preview_reach.py)"
else
  fail "preview.sh checks this Mac can reach the builder before building, and stops only on a refusal (scripts/test_preview_reach.py)"
  cat /tmp/verify_preview_reach_test.log
fi

# The first-run block every launcher shares, RUN against every case in
# contracts/app-rules.json → helperBootstrap (GitHub #312): the helper programs
# copied out of the Mac app or downloaded and checked, the install stamp, and
# the website builder created from the app's starting disk. Stand-ins for the
# network and the programs; real shasum, cp -c, xattr and bash 3.2.
if (cd scripts && replay_or_run python3 "$(ran_by_name test_helper_bootstrap.py)") >/tmp/verify_helper_bootstrap_test.log 2>&1; then
  pass "the launchers install the helper programs from inside the app, or download and check them, and create the website builder from the app's starting disk (scripts/test_helper_bootstrap.py)"
else
  fail "the launchers install the helper programs from inside the app, or download and check them, and create the website builder from the app's starting disk (scripts/test_helper_bootstrap.py)"
  cat /tmp/verify_helper_bootstrap_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_preflight_exclusions.py)") >/tmp/verify_preflight_exclusions_test.log 2>&1; then
  pass "build_site.py: preflight excluded_items discovery skipping & index.md notes (scripts/test_preflight_exclusions.py)"
else
  fail "build_site.py: preflight excluded_items discovery skipping & index.md notes (scripts/test_preflight_exclusions.py)"
  cat /tmp/verify_preflight_exclusions_test.log
fi

# Issue #128: one coverage map per curriculum folder, and what setup records.
if (cd scripts && replay_or_run python3 "$(ran_by_name test_coverage_maps.py)") >/tmp/verify_coverage_maps_test.log 2>&1; then
  pass "build_site.py: one curriculum coverage map per curriculum folder, the code rule, and single-map output unchanged (scripts/test_coverage_maps.py)"
else
  fail "build_site.py: one curriculum coverage map per curriculum folder, the code rule, and single-map output unchanged (scripts/test_coverage_maps.py)"
  sed 's/^/     /' /tmp/verify_coverage_maps_test.log | tail -40
fi

# Issue #505: an overall expectation's backlinks gather its specific expectations'.
if (cd scripts && replay_or_run python3 "$(ran_by_name test_overall_backlinks.py)") >/tmp/verify_overall_backlinks_test.log 2>&1; then
  pass "build_site.py: an overall expectation's page lists the pages of its specific expectations, once each (scripts/test_overall_backlinks.py)"
else
  fail "build_site.py: an overall expectation's page lists the pages of its specific expectations, once each (scripts/test_overall_backlinks.py)"
  sed 's/^/     /' /tmp/verify_overall_backlinks_test.log | tail -40
fi

# Issue #520: folder pages (a curriculum folder's index among them) get the
# table of contents, wired through wire_quartz_additions.
if (cd scripts && replay_or_run python3 "$(ran_by_name test_folder_page_toc.py)") >/tmp/verify_folder_page_toc_test.log 2>&1; then
  pass "build_site.py: folder pages get the table of contents, once, and the page layout keeps its own (scripts/test_folder_page_toc.py)"
else
  fail "build_site.py: folder pages get the table of contents, once, and the page layout keeps its own (scripts/test_folder_page_toc.py)"
  sed 's/^/     /' /tmp/verify_folder_page_toc_test.log | tail -40
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_setup_curriculum_folders.py)") >/tmp/verify_setup_curriculum_folders_test.log 2>&1; then
  pass "setup_course.py: curriculum_folders written for a new course, and a re-run keeps a recorded folder (scripts/test_setup_curriculum_folders.py)"
else
  fail "setup_course.py: curriculum_folders written for a new course, and a re-run keeps a recorded folder (scripts/test_setup_curriculum_folders.py)"
  sed 's/^/     /' /tmp/verify_setup_curriculum_folders_test.log | tail -40
fi

# Issue #265: the build never changes `hidden`, the sidebar filter keeps the
# stored names, and an older section's filter is repaired.
if (cd scripts && python3 "$(ran_by_name test_sidebar_hiding.py)") >/tmp/verify_sidebar_hiding_test.log 2>&1; then
  pass "build_site.py: the build keeps hidden as saved, and the sidebar filter and its repair (scripts/test_sidebar_hiding.py)"
else
  fail "build_site.py: the build keeps hidden as saved, and the sidebar filter and its repair (scripts/test_sidebar_hiding.py)"
  cat /tmp/verify_sidebar_hiding_test.log
fi

# Issue #265: the build notes when it STARTED, so a Save made during a
# publish's build makes the next Publish build again.
if (cd scripts && python3 "$(ran_by_name test_build_started_marker.py)") >/tmp/verify_build_started_marker_test.log 2>&1; then
  pass "build_site.py: the build notes when it started, for the freshness check (scripts/test_build_started_marker.py)"
else
  fail "build_site.py: the build notes when it started, for the freshness check (scripts/test_build_started_marker.py)"
  cat /tmp/verify_build_started_marker_test.log
fi

# Issue #136: one rule for "this built site is a preview's" — deploy.sh's
# check and deploy.py's, run against contracts/app-rules.json ->
# buildFreshness.previewBuild, the cases the apps read too.
if (cd scripts && python3 "$(ran_by_name test_preview_build_detection.py)") >/tmp/verify_preview_build_detection_test.log 2>&1; then
  pass "deploy.sh and deploy.py call a site a preview's by every page, as the apps do (scripts/test_preview_build_detection.py)"
else
  fail "deploy.sh and deploy.py call a site a preview's by every page, as the apps do (scripts/test_preview_build_detection.py)"
  cat /tmp/verify_preview_build_detection_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_publishable_site.py)") >/tmp/verify_publishable_site_test.log 2>&1; then
  pass "build_site.py: a build with no front page produces no site, and clears the last one (scripts/test_publishable_site.py)"
else
  fail "build_site.py: a build with no front page produces no site, and clears the last one (scripts/test_publishable_site.py)"
  cat /tmp/verify_publishable_site_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_class_pages.py)") >/tmp/verify_class_pages_test.log 2>&1; then
  pass "class_pages.py: what a course calls a unit, and what the build counts as a class page (scripts/test_class_pages.py)"
else
  fail "class_pages.py: what a course calls a unit, and what the build counts as a class page (scripts/test_class_pages.py)"
  cat /tmp/verify_class_pages_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_club_start.py)") >/tmp/verify_club_start_test.log 2>&1; then
  pass "setup_course.py: a club starts with its front page heading and a published first page, and keeps its recorded class folder (scripts/test_club_start.py)"
else
  fail "setup_course.py: a club starts with its front page heading and a published first page, and keeps its recorded class folder (scripts/test_club_start.py)"
  cat /tmp/verify_club_start_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_page_visibility.py)") >/tmp/verify_page_visibility_test.log 2>&1; then
  pass "page_visibility.py: whether the built site shows a page, against contracts/file-formats.json (scripts/test_page_visibility.py)"
else
  fail "page_visibility.py: whether the built site shows a page, against contracts/file-formats.json (scripts/test_page_visibility.py)"
  cat /tmp/verify_page_visibility_test.log
fi

# Runs BEFORE the image build below, on purpose: it answers in a tenth of a
# second the question the image build answers in three minutes.
if (cd scripts && python3 "$(ran_by_name test_baked_modules.py)") >/tmp/verify_baked_modules_test.log 2>&1; then
  pass "every module a baked script imports is baked into the image too (scripts/test_baked_modules.py)"
else
  fail "every module a baked script imports is baked into the image too (scripts/test_baked_modules.py)"
  cat /tmp/verify_baked_modules_test.log
fi

# The same question of the scripts this file RUNS in the image, test modules
# included: each finds what it imports among the baked scripts and its own
# run's mounts (#883). Also before the image build, and on Windows too.
if (cd scripts && python3 "$(ran_by_name test_image_runs_find_their_modules.py)") >/tmp/verify_image_runs_modules_test.log 2>&1; then
  pass "every script this run starts in the image finds the modules it imports there, baked or mounted (scripts/test_image_runs_find_their_modules.py, #883)"
else
  fail "a script this run starts in the image imports a module that is neither baked nor mounted (scripts/test_image_runs_find_their_modules.py, #883)"
  cat /tmp/verify_image_runs_modules_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_stop_preview.py)") >/tmp/verify_stop_preview_test.log 2>&1; then
  pass "a build for publishing stops only THIS section's preview (scripts/test_stop_preview.py)"
else
  fail "a build for publishing stops only THIS section's preview (scripts/test_stop_preview.py)"
  cat /tmp/verify_stop_preview_test.log
fi

if (cd scripts && python3 "$(ran_by_name test_stop_quietly.py)") >/tmp/verify_stop_quietly_test.log 2>&1; then
  pass "pressing Cancel ends a build or a publish quietly, exit 130 and no traceback (scripts/test_stop_quietly.py)"
else
  fail "pressing Cancel ends a build or a publish quietly, exit 130 and no traceback (scripts/test_stop_quietly.py)"
  cat /tmp/verify_stop_quietly_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_config_write_race.py)") >/tmp/verify_config_race_test.log 2>&1; then
  pass "a build and a rename writing course_config.json cannot erase each other (scripts/test_config_write_race.py)"
else
  fail "a build and a rename writing course_config.json cannot erase each other (scripts/test_config_write_race.py)"
  cat /tmp/verify_config_race_test.log
fi

if (cd scripts && replay_or_run python3 "$(ran_by_name test_build_reads_settings_once.py)") >/tmp/verify_settings_once_test.log 2>&1; then
  pass "one build reads course_config.json once, so a Save mid-build cannot mix settings (scripts/test_build_reads_settings_once.py)"
else
  fail "one build reads course_config.json once, so a Save mid-build cannot mix settings (scripts/test_build_reads_settings_once.py)"
  cat /tmp/verify_settings_once_test.log
fi

# A preview build must never reach a published site, and the FOLDER
# destination is the one that can: it publishes host-side and never enters the
# container, so deploy.py's own refusal never runs. Structural rather than
# behavioural — a real preview-then-publish cycle would add minutes to every
# run of this script — but it catches the guard being deleted, which is how it
# came to be missing in the first place.
#
# deploy.sh is asked for its ONE reader of the rule (#291), which
# scripts/test_preview_build_detection.py then runs against every case in
# contracts/app-rules.json; deploy.ps1 still carries the bare address until
# Windows adopts the same rule (GitHub #272).
_folder_guard_ok=true
if ! grep -q 'site_carries_preview_client "${PUBLIC_DIR_HOST}"' deploy.sh; then
  _folder_guard_ok=false
  echo "   deploy.sh does not check for a preview build before publishing to a folder"
fi
if ! grep -q "ws://localhost:" deploy.ps1; then
  _folder_guard_ok=false
  echo "   deploy.ps1 does not check for a preview build before publishing to a folder"
fi
if [ "$_folder_guard_ok" = true ]; then
  pass "publishing to a folder refuses a preview build (deploy.sh and deploy.ps1)"
else
  fail "publishing to a folder refuses a preview build (deploy.sh and deploy.ps1)"
fi

# A course kept for reference is never deployed, and the FOLDER destination is
# the door that needs the launcher's own refusal: it publishes host-side and
# exits 0 before the container is started, so deploy.py's check never runs on
# that path. Exactly the shape of the guard above, and the same reason for
# checking it structurally — a missing guard here is a deploy that REPORTS
# SUCCESS on a frozen course, which is the worst direction this can fail in.
_reference_guard_ok=true
for _launcher in deploy.sh deploy.ps1; do
  # `ept_for_reference`, not the whole key: both launchers match the key
  # WIDENED — `"[^"]*ept_for_reference"` — so that a key written with
  # backslash-u escapes cannot slip past a text reader. Grepping for the
  # narrow spelling started failing the moment that landed, which is the
  # structural check doing its job on itself.
  if ! grep -q "ept_for_reference" "$_launcher"; then
    _reference_guard_ok=false
    echo "   $_launcher does not refuse a course that is kept for reference"
  fi
  if ! grep -q "REFERENCE_COURSE_REFUSAL" "$_launcher"; then
    _reference_guard_ok=false
    echo "   $_launcher carries no refusal sentence to say when it does"
  fi
done
if [ "$_reference_guard_ok" = true ]; then
  pass "a course kept for reference is refused before anything is published (deploy.sh and deploy.ps1)"
else
  fail "a course kept for reference is refused before anything is published (deploy.sh and deploy.ps1)"
fi

# And a course code that begins with a DOT is refused outright, in all four
# launchers. Plantoir builds a reference course under a hidden folder inside
# `courses/` and renames it into place as the last act; handed that hidden
# name, a launcher treated it as an ordinary course — the uppercased name
# still resolves on a case-insensitive volume — and during the copy there is
# no marker yet for the guard above to find. Structural for the same reason as
# the guard above: this is a door, and the app cannot reach it to test it.
_dot_guard_ok=true
for _launcher in deploy.sh preview.sh deploy.ps1 preview.ps1; do
  if ! grep -q "cannot begin with a dot" "$_launcher"; then
    _dot_guard_ok=false
    echo "   $_launcher does not refuse a course code beginning with a dot"
  fi
done
if [ "$_dot_guard_ok" = true ]; then
  pass "a course code beginning with a dot is refused (all four launchers)"
else
  fail "a course code beginning with a dot is refused (all four launchers)"
fi

# No launcher may hand a program to `docker exec` on stdin without -i. Without
# it, docker discards stdin: the program never arrives, the command exits 0
# with no output, and whatever it was meant to check silently never runs.
# preview.sh's timetable-section check had exactly that shape from 2025-08-11
# until 2026-09-23, and every preview printed "Could not read allowed
# sections" because of it (GitHub #224). A second hit here is another dead
# check, not a reason to narrow this.
_dead_heredocs="$(grep -nE 'docker exec [^|]*python3 - <<' setup.sh preview.sh deploy.sh | grep -v 'exec -i' || true)"
if [ -z "$_dead_heredocs" ]; then
  pass "no launcher feeds a program to docker exec without -i (it would never run)"
else
  fail "a launcher feeds a program to docker exec without -i, so it never runs"
  echo "$_dead_heredocs"
fi

# No temporary-file template may carry anything after its X's. macOS mktemp
# fills in only TRAILING X's: with a suffix the name is used exactly as
# written, so the first run succeeds, and the second — or any run after one
# that was stopped before tidying up, or a second worktree running at the same
# time — dies with "File exists". verify.sh's prune check had exactly that
# shape until 2026-09-25 (GitHub #273). The list is every TRACKED shell file,
# not a hand list, because the next copy will be somewhere nobody thought to
# look; an empty list fails rather than passing having read nothing.
_tracked_shell_files="$(git ls-files -- '*.sh' .githooks 2>/dev/null || true)"
if [ -z "$_tracked_shell_files" ]; then
  fail "could not list the tracked shell files to check their temporary-file names"
else
  _literal_temp_names="$(git ls-files -z -- '*.sh' .githooks \
    | xargs -0 grep -nE 'mktemp[^|;]*X{3,}[^X"[:space:])]' || true)"
  if [ -z "$_literal_temp_names" ]; then
    pass "every temporary-file template ends in its X's (none is used literally)"
  else
    fail "a temporary-file template has text after its X's, so its name is fixed"
    echo "$_literal_temp_names"
  fi
fi

# Every scripts/test_*.py, discovered rather than listed (#1052). The tests
# above are run by name, each with a pass line that says what it checks, and
# some run in the image later on; a hand-kept list of them fell behind, so on
# 2026-11-27 the gate was green on a tree where 14 of the 133 files ran only on
# Windows, scripts/test_make_undo_traces.py failing among them. A file counts
# as run by name when ran_by_name has listed it by now, or it is in
# tests_run_by_name_later; every other one is run here, from scripts/ as the
# others are, and must pass. A file needing a module only the image has
# (python-frontmatter, Pillow) exits 77 on a Mac without it, which fails here
# on purpose: it belongs in the image's runs with the others that do (#907;
# test_grove_colours.py moved there for Pillow, 2026-11-27). A unittest case a file skips (skipUnless, skipIf)
# leaves the file's exit at 0, so the number skipped is printed on a line of
# its own; it does not fail the gate. Files deliberately not run here go in
# not_run_on_this_mac with the reason beside each, as Windows' NotRunHere does;
# it is empty because every file passed on this Mac on 2026-11-27.
not_run_on_this_mac=""
_named_so_far="$(sort -u "$_ran_by_name_list")"
_found_by_discovery=0
_run_by_name_count=0
# The listed files this discovery will run go through the pool first, as in
# step 0.6 (#1095), with the same rules for what may be listed.
if [ "$VERIFY_JOBS" -gt 1 ]; then
  _pool_these=""
  for _pooled_name in $pooled_tests_discovered; do
    [ -f "scripts/$_pooled_name" ] || continue
    case " $not_run_on_this_mac $tests_run_by_name_later " in
      *" $_pooled_name "*) continue ;;
    esac
    if grep -qxF "$_pooled_name" <<<"$_named_so_far"; then
      continue
    fi
    _pool_these="$_pool_these $_pooled_name"
  done
  if [ -n "$_pool_these" ]; then
    # shellcheck disable=SC2086
    run_check run_test_pool "$_pool_dir" $_pool_these || true
  fi
fi
for _discovered_test in scripts/test_*.py; do
  _discovered_name="$(basename "$_discovered_test")"
  case " $not_run_on_this_mac " in
    *" $_discovered_name "*) continue ;;
  esac
  if grep -qxF "$_discovered_name" <<<"$_named_so_far"; then
    _run_by_name_count=$((_run_by_name_count + 1))
    continue
  fi
  case " $tests_run_by_name_later " in
    *" $_discovered_name "*)
      _run_by_name_count=$((_run_by_name_count + 1))
      continue
      ;;
  esac
  _found_by_discovery=$((_found_by_discovery + 1))
  _discovered_log="/tmp/verify_discovered_${_discovered_name%.py}.log"
  if (cd scripts && replay_or_run python3 "$_discovered_name") >"$_discovered_log" 2>&1; then
    pass "scripts/$_discovered_name, found by the discovery of every scripts/test_*.py (#1052)"
  else
    fail "scripts/$_discovered_name, found by the discovery of every scripts/test_*.py (#1052)"
    cat "$_discovered_log"
  fi
  _skipped_cases="$(grep -oE 'skipped=[0-9]+' "$_discovered_log" | tail -1 | cut -d= -f2 || true)"
  if [ -n "$_skipped_cases" ] && [ "$_skipped_cases" -gt 0 ]; then
    echo "   scripts/$_discovered_name skipped $_skipped_cases of its own test case(s) (unittest skipUnless or skipIf); not a failure (#1052)"
  fi
done
echo "   scripts/test_*.py: $_run_by_name_count run by name in this script, $_found_by_discovery found and run by the discovery (#1052)"
printf '%s\n' "--discovery--" >>"$_ran_by_name_list"
if [ -n "$_pool_dir" ]; then
  rm -rf "$_pool_dir"
  _pool_dir=""
fi

# Nothing may have left bytecode behind. PYTHONDONTWRITEBYTECODE above stops
# the runs in THIS script, but `patches/`, `scripts/`, `support/` and
# `contracts/` are folder references in the app's project: whatever sits in them
# is copied into the bundle, mirrored into every working folder's
# `.toolchain/`, and (before #747) hashed into the image tag. A `.pyc` there
# handed teachers a rebuild for nothing, and `.gitignore` hides it from `git
# status`, so a hand-run test that littered would never be noticed. Ten of them
# were found in a working folder's `.toolchain/` on 2026-09-09, mirrored from a
# bundle that had been carrying them for some time. The app's own
# `copyToolchainFiles` removes extraneous files, so a clean bundle heals a
# folder on the next touch. Since #747 the build phase removes bytecode from
# the bundle (mac-app/BuildScripts/write_toolchain_hashes.py), the launchers'
# toolchain_hash skips it, and publish.sh refuses a bundle that still has it.
# This check stays for the checkout: this script's own image is built from the
# working tree, whose `COPY support/` and `COPY contracts/` would bake a stray
# cache in, and the line below names the hand run that wrote it.
_bytecode_found="$(find patches scripts support contracts \( -name '__pycache__' -o -name '*.pyc' -o -name '*.pyo' \) -print 2>/dev/null)"
if [ -z "$_bytecode_found" ]; then
  pass "no bytecode left in patches/, scripts/, support/ or contracts/, which ship inside the app"
else
  fail "compiled Python is in the folders the app carries (patches/, scripts/, support/, contracts/)"
  echo "$_bytecode_found"
  echo "   Remove it and run again:"
  echo "     find patches scripts support contracts -name __pycache__ -prune -exec rm -rf {} +"
  echo "   It gets there from running a test file BY HAND. This script exports"
  echo "   PYTHONDONTWRITEBYTECODE, a bare 'python3 scripts/test_x.py' does not,"
  echo "   and importing the module under test is what writes the .pyc."
fi

export PLANTOIR_TRAIL_DIR="$VERIFY_TRAIL_DIR"

# -------------------- 1. Container runtime (shared Colima) --------------------
# Maintainer variant: assumes Colima and the Docker CLI are installed (the
# teacher-facing launchers handle installation). Never stops a running VM.
if ! docker info >/dev/null 2>&1; then
  if ! command -v colima >/dev/null 2>&1; then
    echo "❌ No running Docker engine and Colima is not installed."
    echo "   Install with: brew install colima docker"
    exit 1
  fi
  echo "▶️  Starting Colima…"
  colima start
  for _ in $(seq 1 30); do
    docker info >/dev/null 2>&1 && break
    sleep 2
  done
fi
if docker info >/dev/null 2>&1; then
  pass "Container runtime is up (context: $(docker context show 2>/dev/null || echo '?'))"
else
  fail "Container runtime did not become ready"
  echo "   Try: colima status && colima stop --force && colima start"
  exit 1
fi

# -------------------- Preconditions --------------------
if [[ ! -d "courses/EXC2O" || ! -f "courses/EXC2O/course_config.json" ]]; then
  fail "Test fixture courses/EXC2O is missing"
  echo "   The Example Course is required. Install it via ./setup.sh (answer 'y'"
  echo "   to the Example Course prompt) or copy support/example_course/EXC2O to courses/."
  exit 1
fi

# -------------------- 2. Build the dev-test image --------------------
if [[ "$SKIP_BUILD" == "true" ]] && docker image inspect "$DEV_TEST_IMAGE" >/dev/null 2>&1; then
  pass "Reusing existing image $DEV_TEST_IMAGE (--skip-build)"
else
  echo ""
  echo "🧱 Building $DEV_TEST_IMAGE from ./Dockerfile ${NO_CACHE:+(no cache)}…"
  # The Dockerfile uses a BuildKit heredoc (RUN cat <<'EOF'), which the legacy
  # builder silently mishandles (it produced an EMPTY export-scripts file).
  # The launchers build with buildx, so verify must too, to stay representative.
  if docker buildx version >/dev/null 2>&1; then
    BUILD_CMD=(docker buildx build --load)
  else
    BUILD_CMD=(env DOCKER_BUILDKIT=1 docker build)
  fi
  if "${BUILD_CMD[@]}" $NO_CACHE -t "$DEV_TEST_IMAGE" .; then
    pass "Image built: $DEV_TEST_IMAGE (BuildKit)"
  else
    fail "docker build failed"
    exit 1
  fi
fi

# ---- The image's own scaffold carries the side lists' steady labels ----
# #1085 F1: baked by the Dockerfile, as the hide filter is, so a fresh or
# recreated container never draws random labels. Asked of the image, not
# the source: a bake that silently did nothing would pass every host test.
echo ""
echo "🔎 Checking the image's side lists take their labels from a counter…"
if docker run --rm "$DEV_TEST_IMAGE" sh -c "grep -q 'CQ4T-OVERFLOW-IDS: v1' /opt/quartz/quartz/components/OverflowList.tsx && ! grep -q 'randomIdNonSecure()' /opt/quartz/quartz/components/OverflowList.tsx && ! grep -q 'j8p48f' /opt/quartz/quartz/components/OverflowList.tsx" >/tmp/verify_overflow_ids_image.log 2>&1; then
  pass "the image's OverflowList.tsx gives each side list its own label from a counter, never a random or a shared one (Dockerfile, #1085)"
else
  fail "the image's OverflowList.tsx still draws random or shared labels: every page would change on every build (Dockerfile, #1085)"
  cat /tmp/verify_overflow_ids_image.log
fi

# ---- The image's own scaffold carries the lists of pages' order ----
# #1085 F2, #1086: baked by the Dockerfile, as the side lists' labels are.
echo ""
echo "🔎 Checking the image's lists of pages go by name in a curriculum folder and by date then name elsewhere…"
if docker run --rm "$DEV_TEST_IMAGE" sh -c "grep -q 'CQ4T-PAGE-LIST-ORDER: v1' /opt/quartz/quartz/components/PageList.tsx && grep -q 'byNameNumbersAsNumbers' /opt/quartz/quartz/components/PageList.tsx && grep -q 'export const curriculumListFolders' /opt/quartz/quartz/components/curriculumListFolders.ts" >/tmp/verify_page_list_order_image.log 2>&1; then
  pass "the image's PageList.tsx orders a curriculum folder's list by name and breaks a same-date tie by name (Dockerfile, #1085, #1086)"
else
  fail "the image's PageList.tsx keeps Quartz's order: the Curriculum list goes by date and same-date pages shuffle (Dockerfile, #1085, #1086)"
  cat /tmp/verify_page_list_order_image.log
fi

# ---- build_site.py: which folders count for marks ----
echo ""
echo "🔎 Checking build_site.py's graded-folder rule against the shared contract…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_graded_folders.py" /opt/scripts/test_graded_folders.py),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_graded_folders.py)" >/tmp/verify_graded_test.log 2>&1; then
  pass "build_site.py: graded-folder rule matches contracts/shared-rules.json (scripts/test_graded_folders.py)"
else
  fail "build_site.py: graded-folder rule matches contracts/shared-rules.json (scripts/test_graded_folders.py)"
  cat /tmp/verify_graded_test.log
fi

# ---- build_site.py: the class-folder rule, against the SHARED contract ----
# Same reason as the domain test below: build_site.py imports `frontmatter`,
# which lives only inside the container. This one ALSO needs the contract, and
# reads it from the image's own /opt/contracts — which is the end-to-end check
# that the contract really travels with the toolchain, not just that the rule
# is right.
echo ""
echo "🔎 Checking build_site.py's class-folder rule against the shared contract…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_class_folder.py" /opt/scripts/test_class_folder.py),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_class_folder.py)" >/tmp/verify_class_folder_test.log 2>&1; then
  pass "build_site.py: class-folder rule matches contracts/class-planning.json (scripts/test_class_folder.py)"
else
  fail "build_site.py: class-folder rule matches contracts/class-planning.json (scripts/test_class_folder.py)"
  cat /tmp/verify_class_folder_test.log
fi

# ---- folder titles read back through the build's own reader (#506) ----
# The host run in step 0 has no frontmatter reader, so it checks the rule and
# the wizard's pages only; here every titleQuoting case and a sweep of awkward
# names are read back by the reader the build uses, and a missing reader fails.
echo ""
echo "🔎 Checking that every folder title reads back through the build's reader…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_folder_titles.py" /opt/scripts/test_folder_titles.py),readonly" \
  -e PLANTOIR_REQUIRE_FRONTMATTER=1 \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_folder_titles.py)" >/tmp/verify_folder_titles_image_test.log 2>&1; then
  pass "folder titles: every titleQuoting case and the sweep read back as their names in the build's reader (scripts/test_folder_titles.py in the image, #506)"
else
  fail "folder titles: every titleQuoting case and the sweep read back as their names in the build's reader (scripts/test_folder_titles.py in the image, #506)"
  cat /tmp/verify_folder_titles_image_test.log
fi

# ---- pages with ordinary HTML in them, built by the image's Quartz (#1119) ----
# hast-util-raw drives parse5 from the inside, so a version of either that the
# other does not know stops the whole build on such a page, or drops words from
# it, with every version check green. This builds the pages and reads them.
echo ""
echo "🔎 Checking that pages with ordinary HTML in them build and keep every word…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_raw_html_pages.py" /opt/scripts/test_raw_html_pages.py),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_raw_html_pages.py)" >/tmp/verify_raw_html_pages_test.log 2>&1; then
  pass "a page with ordinary HTML in it (a div and a list, a comment, a details block, HTML in a table) builds and keeps every word (scripts/test_raw_html_pages.py in the image, #1119)"
else
  fail "a page with ordinary HTML in it stops the build or loses words (scripts/test_raw_html_pages.py in the image, #1119)"
  cat /tmp/verify_raw_html_pages_test.log
fi

# ---- Grove Colours' two ids, with the image's Pillow (#891, #1052) ----
# scripts/test_grove_colours.py imports social_card.py, which needs Pillow; a
# Mac's own Python may not have it (the second Mac's did not, 2026-11-27), so
# it runs here against the baked scripts, support/ and contracts/, and on a
# Mac without Pillow a direct run prints one line and exits 77 (#907).
echo ""
echo "🔎 Checking Grove Colours' two ids in the image…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_grove_colours.py" /opt/scripts/test_grove_colours.py),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_grove_colours.py)" >/tmp/verify_grove_colours_image_test.log 2>&1; then
  pass "Grove Colours: one scheme under two ids, listed once, its colours unchanged (scripts/test_grove_colours.py in the image, #891)"
else
  fail "Grove Colours: one scheme under two ids, listed once, its colours unchanged (scripts/test_grove_colours.py in the image, #891)"
  cat /tmp/verify_grove_colours_image_test.log
fi

# ---- build_site.py: no teacher's page is dated by when the site was built ----
# #1085 F2: in the image, where python-frontmatter is.
echo ""
echo "🔎 Checking that a page with no date of its own never takes the day of the build…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_steady_dates.py" /opt/scripts/test_steady_dates.py),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_steady_dates.py)" >/tmp/verify_steady_dates_test.log 2>&1; then
  pass "build_site.py: a page reached through another takes the first day of class, a page still undated the day it was last changed, never the day of the build (scripts/test_steady_dates.py, #1085)"
else
  fail "build_site.py: a page with no date of its own may take the day of the build, so it changes on every publish (scripts/test_steady_dates.py, #1085)"
  cat /tmp/verify_steady_dates_test.log
fi

# ---- build_site.py: pages take their class's date, in the teacher's files ----
# The front page and every page a visible class brings (#275, #276), run
# against the shared contract in the image for the same reason as above — and
# every case built TWICE, because a second build that rewrote anything would
# make every publish build once more (#265).
echo ""
echo "🔎 Checking that pages take their class's date, against the shared contract…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_dates_follow_the_class.py" /opt/scripts/test_dates_follow_the_class.py),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_dates_follow_the_class.py)" >/tmp/verify_dates_follow_the_class_test.log 2>&1; then
  pass "build_site.py: the front page and linked pages take their class's date, per section (scripts/test_dates_follow_the_class.py)"
else
  fail "build_site.py: the front page and linked pages take their class's date, per section (scripts/test_dates_follow_the_class.py)"
  cat /tmp/verify_dates_follow_the_class_test.log
fi

# ---- the line the app writes on a front page still names the class (#397) ----
# The app's pointer keeps the form the teacher wrote; the build turns a
# section path into its display name. Every expected line in the contract is
# run through the build's own rewrite, in the image, because build_site needs
# python-frontmatter.
echo ""
echo "🔎 Checking that every front-page line the app writes still names its class on the site…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_front_page_lines_resolve.py" /opt/scripts/test_front_page_lines_resolve.py),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_front_page_lines_resolve.py)" >/tmp/verify_front_page_lines_test.log 2>&1; then
  pass "the app's front-page line names its class once the build has read it (scripts/test_front_page_lines_resolve.py)"
else
  fail "the app's front-page line names its class once the build has read it (scripts/test_front_page_lines_resolve.py)"
  cat /tmp/verify_front_page_lines_test.log
fi

# ---- build_site.py: a page whose settings cannot be read is hidden ----
# GitHub #246. Every case in contracts/shared-rules.json ->
# unreadablePageSettings through the real process_frontmatter, in the image
# because it needs python-frontmatter: hidden, named with its line, its body
# kept, the teacher's file untouched, and an unreadable front page clearing
# the last site and saying so in its own words.
echo ""
echo "🔎 Checking that a page whose settings cannot be read is hidden and named…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_unreadable_page_settings.py" /opt/scripts/test_unreadable_page_settings.py),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_unreadable_page_settings.py)" >/tmp/verify_unreadable_page_settings_test.log 2>&1; then
  pass "build_site.py: a page whose settings cannot be read is hidden and named (scripts/test_unreadable_page_settings.py)"
else
  fail "build_site.py: a page whose settings cannot be read is hidden and named (scripts/test_unreadable_page_settings.py)"
  cat /tmp/verify_unreadable_page_settings_test.log
fi

# ---- build_site.py: a front page whose title Plantoir wrote unquoted (#584) ----
# Every case in contracts/shared-rules.json -> buildRepairs.frontPageTitleQuoted
# through the build's own rule, and the front page copied the way the build
# copies it: the teacher's page quoted, or only the build's copy for a course
# kept for reference, a linked page and a read-only one, and a second build
# that changes nothing. The two other test files are mounted for the helpers
# it shares with them.
echo ""
echo "🔎 Checking that a front page whose title Plantoir wrote unquoted is put right by the build…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_front_page_title_repair.py" /opt/scripts/test_front_page_title_repair.py),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_dates_follow_the_class.py" /opt/scripts/test_dates_follow_the_class.py),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_unreadable_page_settings.py" /opt/scripts/test_unreadable_page_settings.py),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_front_page_title_repair.py)" >/tmp/verify_front_page_title_repair_test.log 2>&1; then
  pass "build_site.py: a front page whose title holds an unquoted colon is quoted by the build (scripts/test_front_page_title_repair.py, #584)"
else
  fail "build_site.py: a front page whose title holds an unquoted colon is quoted by the build (scripts/test_front_page_title_repair.py, #584)"
  cat /tmp/verify_front_page_title_repair_test.log
fi

# ---- build_site.py: a preview's whole report of the pages it would change (#899) ----
# The flagged build writes nothing into a teacher's page for the date pass,
# the front page's title repair or a folder note, and its report file carries
# each page as a splice that gives exactly the bytes the unflagged build
# writes. Needs python-frontmatter, which the image has.
echo ""
echo "🔎 Checking that a preview reports every page it would change and writes none of them…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_build_site_page_changes_report.py" /opt/scripts/test_build_site_page_changes_report.py),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_build_site_page_changes_report.py)" >/tmp/verify_build_site_page_changes_report_test.log 2>&1; then
  pass "build_site.py: a preview reports every page it would change, whole, and writes none (scripts/test_build_site_page_changes_report.py, #899)"
else
  fail "build_site.py: a preview reports every page it would change, whole, and writes none (scripts/test_build_site_page_changes_report.py, #899)"
  cat /tmp/verify_build_site_page_changes_report_test.log
fi

# ---- build_site.py: links students would find dead (#333) ----
# Every case in contracts/shared-rules.json -> siteHealth.linksIntoHiddenPages
# through the build's own reader, in the image because it imports build_site
# (python-frontmatter): a link on a page students can see into one they
# cannot, named by its place in the course folder, once, and ONE finding. And a
# course on disk built as far as its checks, its page hidden by its own
# publishForSection1 (#1222); it borrows test_embeds_and_watcher's Quartz file.
echo ""
echo "🔎 Checking that links into hidden pages are named…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_links_into_hidden_pages.py" /opt/scripts/test_links_into_hidden_pages.py),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_embeds_and_watcher.py" /opt/scripts/test_embeds_and_watcher.py),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_links_into_hidden_pages.py)" >/tmp/verify_links_into_hidden_pages_test.log 2>&1; then
  pass "build_site.py: a link on a page students can see into a hidden page is named (scripts/test_links_into_hidden_pages.py, #333)"
else
  fail "build_site.py: a link on a page students can see into a hidden page is named (scripts/test_links_into_hidden_pages.py, #333)"
  cat /tmp/verify_links_into_hidden_pages_test.log
fi

# ---- build_site.py: the links checklist's offer (#379) ----
# Every case in contracts/class-planning.json -> datingPagesAClassBrings.
# fromTheLinksChecklist and shared-rules.json -> linksChecklist.buildCases
# through the build's own offer: which hidden pages are offered, in which
# group, ticked or not, with which date; the file removed when empty and
# never written for a reference course; and no page's visibility touched.
echo ""
echo "🔎 Checking the links checklist the build offers…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_links_checklist.py" /opt/scripts/test_links_checklist.py),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_links_checklist.py)" >/tmp/verify_links_checklist_test.log 2>&1; then
  pass "build_site.py: the links checklist offers what the contract says (scripts/test_links_checklist.py, #379)"
else
  fail "build_site.py: the links checklist offers what the contract says (scripts/test_links_checklist.py, #379)"
  cat /tmp/verify_links_checklist_test.log
fi

# ---- build_site.py: which file each page came from (#518) ----
# Every obsidianOpensThePreviewedPage.slugCases case through the build's slug
# rule, and the list a section's copy makes: a section's page over a shared
# one, a folder's _index, a decomposed name spelled as it is on disk, two
# files making one address, a hidden page, the front page's single embed,
# and the list beside public/, never inside it.
echo ""
echo "🔎 Checking the list of which file each page came from…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_page_sources.py" /opt/scripts/test_page_sources.py),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_page_sources.py)" >/tmp/verify_page_sources_test.log 2>&1; then
  pass "build_site.py: the list of which file each page came from says what the contract says (scripts/test_page_sources.py, #518)"
else
  fail "build_site.py: the list of which file each page came from does not say what the contract says (scripts/test_page_sources.py, #518)"
  cat /tmp/verify_page_sources_test.log
fi

# ---- build_site.py: the map Plantoir shows on a section's Coverage tab (#793) ----
# Every coverageTab counting case both ways (the site's count, and the count
# if every page were published) through the build's own process_frontmatter,
# which is why it runs in the image; the count lines, the links, the
# escaping, the colours, the record and where it is written; and that no
# deploy and no page of the site carries it. The three launchers are
# mounted because the test reads deploy.sh's folder publish and runs each
# one's clear of a course's built sites (#789), and the image carries no
# launcher at /opt. test_deploy_non_interactive.py is mounted beside it
# because that clear test borrows its way of finding a bash that can run the
# launchers (Git Bash on Windows, where plain bash is the WSL launcher), and
# the image bakes no test file (#883; test_image_runs_find_their_modules.py
# fails when a run here imports something it is not given). The site's own
# map is test_coverage_maps.py, in step 0.
echo ""
echo "🔎 Checking the coverage map Plantoir shows for a section…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_coverage_tab.py" /opt/scripts/test_coverage_tab.py),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/scripts/launcher_test_trail.py" /opt/scripts/launcher_test_trail.py),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_deploy_non_interactive.py" /opt/scripts/test_deploy_non_interactive.py),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/deploy.sh" /opt/deploy.sh),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/preview.sh" /opt/preview.sh),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/setup.sh" /opt/setup.sh),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_coverage_tab.py)" >/tmp/verify_coverage_tab_test.log 2>&1; then
  pass "build_site.py: the coverage map for a section's Coverage tab counts, says and sits where the contract says (scripts/test_coverage_tab.py, #793)"
else
  fail "build_site.py: the coverage map for a section's Coverage tab does not count, say or sit where the contract says (scripts/test_coverage_tab.py, #793)"
  cat /tmp/verify_coverage_tab_test.log
fi

# ---- the published-pages record (#379) ----
# The build's list of the pages it shows (beside public/, never inside it,
# written only after the site was built), deploy.py's fragment after each
# upload, deploy.sh's folder branch recording for itself, and the union read.
echo ""
echo "🔎 Checking the record of pages that have been published…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_published_pages_record.py" /opt/scripts/test_published_pages_record.py),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/scripts/launcher_test_trail.py" /opt/scripts/launcher_test_trail.py),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/deploy.sh" /opt/deploy.sh),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_published_pages_record.py)" >/tmp/verify_published_pages_record_test.log 2>&1; then
  pass "build_site.py, deploy.py, deploy.sh: the pages a publish put on a site are recorded, and only then (scripts/test_published_pages_record.py, #379)"
else
  fail "build_site.py, deploy.py, deploy.sh: the pages a publish put on a site are recorded, and only then (scripts/test_published_pages_record.py, #379)"
  cat /tmp/verify_published_pages_record_test.log
fi

# ---- Whether the site shows a page: the contract, run down the REAL chain ----
# The one check here that is not about a rule being implemented right — it is
# about the rule being TRUE. Both apps are tested against
# contracts/file-formats.json -> pageVisibility.readingCases, so if that list
# is wrong they are confidently wrong together and every suite stays green.
# This runs each case through process_frontmatter (python-frontmatter, PyYAML)
# and then through the image's OWN gray-matter/js-yaml on JSON_SCHEMA plus
# patches/publish.ts's expression — which is exactly what Quartz v4.5.0 does.
# So a PyYAML bump, a Quartz bump or a rewritten patch cannot move the table
# without this failing.
echo ""
echo "🔎 Checking the visibility contract against what the real build does…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_visibility_against_the_site.py" /opt/scripts/check_visibility_against_the_site.py),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_visibility_against_the_site.py \
  >/tmp/verify_visibility_site.log 2>&1; then
  pass "every pageVisibility reading case agrees with the built site (scripts/check_visibility_against_the_site.py)"
else
  fail "every pageVisibility reading case agrees with the built site (scripts/check_visibility_against_the_site.py)"
  cat /tmp/verify_visibility_site.log
fi

# ---- Printable pages (#454): the rules, run where they really run ----
# printRules.ts is the file the page's own print code imports; it is bundled
# with the image's esbuild and every printablePages case is run through it in
# Node. And every typed pageOptIns line goes through the build's own reader.
echo ""
echo "🔎 Checking the printing rules against what the site and the build run…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_print_rules_against_the_site.py" /opt/scripts/check_print_rules_against_the_site.py),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_print_rules_against_the_site.py \
  >/tmp/verify_print_rules_site.log 2>&1; then
  pass "every printablePages rule case holds in the site's own code, and every pageOptIns line reads as the contract says (scripts/check_print_rules_against_the_site.py, #454)"
else
  fail "every printablePages rule case holds in the site's own code, and every pageOptIns line reads as the contract says (scripts/check_print_rules_against_the_site.py, #454)"
  cat /tmp/verify_print_rules_site.log
fi

# ---- Runnable code (#455): the rules, run where they really run ----
# codeRunnerRule.ts (the file the site's transformer and the page's script
# both import) is bundled with Quartz's own parser, and every fences,
# pageShapes and ids case is run through it in Node; the transformer is run
# over a page whose engine the site does and does not carry (siteDisagrees);
# the build's fence reader reads every pageShapes case too; and every typed
# codeRunner: line goes through the build's own reader. Since #653 the same
# run puts every textFenceWrapping case through textWrapRule.ts and, as a
# page, through Quartz's own parser and the transformer's second plugin.
echo ""
echo "🔎 Checking the runnable-code rules against what the site and the build run…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_runner_rules_against_the_site.py" /opt/scripts/check_runner_rules_against_the_site.py),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/scripts/fixtures/runner-colour" /opt/scripts/fixtures/runner-colour),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/swift-gate" /opt/swift-gate),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_runner_rules_against_the_site.py \
  >/tmp/verify_runner_rules_site.log 2>&1; then
  pass "every codeRunnerBlocks case holds in the site's own code and Quartz's own parser, the build reads every fence shape alike, every codeRunner: line reads as the contract says, and the editor's colours agree with the image's own Shiki case for case, colour for colour and over the example content - $(grep '^codeRunnerColour.ts' /tmp/verify_runner_rules_site.log | sed 's/^codeRunnerColour.ts: //'); and every textFenceWrapping case through the site's own textWrapRule.ts and, as a page, Quartz's own parser and the transformer - $(grep '^textWrapRule.ts' /tmp/verify_runner_rules_site.log | sed 's/^textWrapRule.ts: //') (scripts/check_runner_rules_against_the_site.py, #455, #585, #653)"
else
  fail "every codeRunnerBlocks case holds in the site's own code and Quartz's own parser, the build reads every fence shape alike, every codeRunner: line reads as the contract says, and every textFenceWrapping case holds (scripts/check_runner_rules_against_the_site.py, #455, #653)"
  cat /tmp/verify_runner_rules_site.log
fi

# ---- Self-check quizzes (#563): the rules, run where they really run ----
# quizRules.ts (the file the site's transformer and the page's script both
# check answers with) is bundled and every answers.parse, answers.check and
# shuffle case is run through it in Node, with 1,000 shuffles each a
# permutation; the transformer's text hook leaves every untouched page byte
# for byte and makes a CR LF page LF; and every word the site asks for is in
# the contract.
echo ""
echo "🔎 Checking the self-check quiz rules against what the site runs…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_quiz_rules_against_the_site.py" /opt/scripts/check_quiz_rules_against_the_site.py),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_quiz_rules_against_the_site.py \
  >/tmp/verify_quiz_rules_site.log 2>&1; then
  pass "every quizCallouts answer, check and shuffle case holds in the site's own code, the text hook leaves pages without a quiz untouched, and every word the site shows is the contract's (scripts/check_quiz_rules_against_the_site.py, #563)"
else
  fail "every quizCallouts answer, check and shuffle case holds in the site's own code, the text hook leaves pages without a quiz untouched, and every word the site shows is the contract's (scripts/check_quiz_rules_against_the_site.py, #563)"
  cat /tmp/verify_quiz_rules_site.log
fi

# ---- Task boxes students tick (#519): the rules, run where they really run ----
# taskRules.ts and the transformer (plantoirTasks.ts - the only producer of an
# item's id) are bundled with Quartz's own text transform and parser, and every
# taskBoxes case is run through them in Node: each case's Markdown reads as
# Quartz rewrites it, the transformer stamps the case's ids in order, and the
# key, the id and the read API are the contract's.
echo ""
echo "🔎 Checking the task-box rules against what the site runs…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_task_rules_against_the_site.py" /opt/scripts/check_task_rules_against_the_site.py),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_task_rules_against_the_site.py \
  >/tmp/verify_task_rules_site.log 2>&1; then
  pass "every taskBoxes case holds in the site's own code over Quartz's own text transform and parser: the item's text, its id, the key and the read API (scripts/check_task_rules_against_the_site.py, #519)"
else
  fail "every taskBoxes case holds in the site's own code over Quartz's own text transform and parser: the item's text, its id, the key and the read API (scripts/check_task_rules_against_the_site.py, #519)"
  cat /tmp/verify_task_rules_site.log
fi

# ---- My Progress (#545): the rules, run where they really run ----
# progressRules.ts and the emitter are bundled with Quartz's own FrontMatter,
# ObsidianFlavoredMarkdown and GitHubFlavoredMarkdown, PlantoirQuizzes and
# PlantoirTasks, and every site-side myProgress case is run through them in
# Node - the same sections and gate cases the build's gate reads in
# test_my_progress.py (#545 plan review F3) - with the grouping cases through
# the build's own date pass and plan, and the emitter over a plan on disk.
echo ""
echo "🔎 Checking the My Progress rules against what the site runs…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_progress_rules_against_the_site.py" /opt/scripts/check_progress_rules_against_the_site.py),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_progress_rules_against_the_site.py \
  >/tmp/verify_progress_rules_site.log 2>&1; then
  pass "every myProgress case holds in the site's own code over Quartz's own transformers: the headings, the sections, the gate, the roll-up, the sidebar, the grouping through the build's date pass, and the emitter's notes (scripts/check_progress_rules_against_the_site.py, #545)"
else
  fail "every myProgress case holds in the site's own code over Quartz's own transformers: the headings, the sections, the gate, the roll-up, the sidebar, the grouping through the build's date pass, and the emitter's notes (scripts/check_progress_rules_against_the_site.py, #545)"
  cat /tmp/verify_progress_rules_site.log
fi

# ---- Diagrams and graphs (#485 E1): the rules, run against the real engines ----
# figureRules.js (the file the site's transformer and the build's helper both
# import) runs every tidy and cacheKey case in Node; the helper, driven as a
# build drives it, answers every texErrors case with real TeX and every
# functionplot case with the real evaluator.
echo ""
echo "🔎 Checking the figure rules against the real engines…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_figure_rules_against_the_site.py" /opt/scripts/check_figure_rules_against_the_site.py),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_figure_rules_against_the_site.py \
  >/tmp/verify_figure_rules_site.log 2>&1; then
  pass "every figureFences case holds in the real engines: the shared rules in Node, TeX's own errors, the graph evaluator (scripts/check_figure_rules_against_the_site.py, #485)"
else
  fail "every figureFences case holds in the real engines (scripts/check_figure_rules_against_the_site.py, #485)"
  cat /tmp/verify_figure_rules_site.log
fi
# #578: the key every GeoGebra sketch is found by, through the SITE's own
# Markdown reader in Node (a callout, a list item, tildes, Windows line
# endings), hashed by the site's figureRules.js.
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_geogebra_rules_against_the_site.py" /opt/scripts/check_geogebra_rules_against_the_site.py),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_geogebra_rules_against_the_site.py \
  >/tmp/verify_geogebra_rules_site.log 2>&1; then
  pass "every geogebraFences key and fence case holds through the site's own Markdown reader: the site and the build find each sketch by the same key (scripts/check_geogebra_rules_against_the_site.py, #578)"
else
  fail "a geogebraFences key or fence case reads differently through the site's own Markdown reader (scripts/check_geogebra_rules_against_the_site.py, #578)"
  cat /tmp/verify_geogebra_rules_site.log
fi
# #674: the key every PhET simulation's card is found by, through the SITE's
# own Markdown reader in Node, as GeoGebra's above.
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_phet_rules_against_the_site.py" /opt/scripts/check_phet_rules_against_the_site.py),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_phet_rules_against_the_site.py \
  >/tmp/verify_phet_rules_site.log 2>&1; then
  pass "every phetFences key and fence case holds through the site's own Markdown reader: the site and the build find each simulation by the same key (scripts/check_phet_rules_against_the_site.py, #674)"
else
  fail "a phetFences key or fence case reads differently through the site's own Markdown reader (scripts/check_phet_rules_against_the_site.py, #674)"
  cat /tmp/verify_phet_rules_site.log
fi
# #691: the key every 3D model is found by, the same way, through the same check.
if docker run --rm --network none \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_geogebra_rules_against_the_site.py" /opt/scripts/check_geogebra_rules_against_the_site.py),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_geogebra_rules_against_the_site.py modelFences 3d \
  >/tmp/verify_model_rules_site.log 2>&1; then
  pass "every modelFences key and fence case holds through the site's own Markdown reader: the site and the build find each 3D model by the same key (scripts/check_geogebra_rules_against_the_site.py modelFences 3d, #691)"
else
  fail "a modelFences key or fence case reads differently through the site's own Markdown reader (scripts/check_geogebra_rules_against_the_site.py modelFences 3d, #691)"
  cat /tmp/verify_model_rules_site.log
fi
# #487: the key every circuit's card is found by, through the SITE's own
# Markdown reader in Node, as GeoGebra's above.
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_circuit_rules_against_the_site.py" /opt/scripts/check_circuit_rules_against_the_site.py),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_circuit_rules_against_the_site.py \
  >/tmp/verify_circuit_rules_site.log 2>&1; then
  pass "every circuitFences key and fence case holds through the site's own Markdown reader: the site and the build find each circuit by the same key (scripts/check_circuit_rules_against_the_site.py, #487)"
else
  fail "a circuitFences key or fence case reads differently through the site's own Markdown reader (scripts/check_circuit_rules_against_the_site.py, #487)"
  cat /tmp/verify_circuit_rules_site.log
fi
# #679: every musicFences fence case through the SITE's own Markdown reader
# (count, line and key, as the build reads them), the sounds the image's own
# abcjs says each musicFences.sounds.needed tune uses, and the engine file a
# site carries against its pin.
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_music_rules_against_the_site.py" /opt/scripts/check_music_rules_against_the_site.py),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_music_rules_against_the_site.py \
  >/tmp/verify_music_rules_site.log 2>&1; then
  pass "every musicFences fence case holds through the site's own Markdown reader, and abcjs in the image names the sounds each needed case says (scripts/check_music_rules_against_the_site.py, #679)"
else
  fail "a musicFences case reads differently through the site's own reader, or abcjs in the image names other sounds (scripts/check_music_rules_against_the_site.py, #679)"
  cat /tmp/verify_music_rules_site.log
fi

# #692: every videoEmbeds case through the SITE's own pipeline in Node: the
# Markdown reader, PlantoirVideo, then Quartz's own OFM html plugins (its
# YouTube step included), bundled from their sources with the image's
# esbuild; and the titles, attributes and note as videoRules.js has them.
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_video_rules_against_the_site.py" /opt/scripts/check_video_rules_against_the_site.py),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_video_rules_against_the_site.py \
  >/tmp/verify_video_rules_site.log 2>&1; then
  pass "every videoEmbeds case holds through the site's own Markdown reader, the videos' transformer and Quartz's own YouTube step - $(tail -1 /tmp/verify_video_rules_site.log | sed 's/^PASS: //') (scripts/check_video_rules_against_the_site.py, #692)"
else
  fail "a videoEmbeds case reads differently through the site's own pipeline (scripts/check_video_rules_against_the_site.py, #692)"
  cat /tmp/verify_video_rules_site.log
fi

# ---- The course's files a site carries (#901): the rules, where they run ----
# siteFilesRules.ts and plantoirAssets.ts bundled with Quartz's own
# FrontMatter, ObsidianFlavoredMarkdown, GitHubFlavoredMarkdown and
# CrawlLinks: every slug, address and course case in siteFiles, each course
# through the emitter at its first emit and at a rebuild, each that leaves a
# file off proved to FAIL through Quartz's own Assets, and then
# scripts/site_files.py's check over each built course, which must find no
# hole and nothing unreferenced.
echo ""
echo "🔎 Checking which course files a site carries against what the site runs…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_site_files_rules_against_the_site.py" /opt/scripts/check_site_files_rules_against_the_site.py),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_site_files_rules_against_the_site.py \
  >/tmp/verify_site_files_rules_site.log 2>&1; then
  pass "every siteFiles case holds in the site's own emitter over Quartz's own transformers, fails through Quartz's own Assets where it leaves a file off, and the check after the build agrees on every course (scripts/check_site_files_rules_against_the_site.py, #901)"
  # The count, so a run shows what it held, not only that it passed (901a's
  # Fable sweep).
  grep -m1 "contract cases" /tmp/verify_site_files_rules_site.log | sed 's/^/   /'
else
  fail "a siteFiles case does not hold in the site's own code (scripts/check_site_files_rules_against_the_site.py, #901)"
  cat /tmp/verify_site_files_rules_site.log
fi

# ---- Pictures sized in the HTML (#612): the reader, against Pillow ----
# pictureSizes.js (the file the site's transformer imports) reads every
# picture in scripts/fixtures/picture-sizes/ in Node; each answer must be
# Pillow's exif_transpose size, or the named answer for the SVGs and for the
# pictures the engines disagree about, and the same from a 16-byte first
# read; and every case of the attribute rule holds.
echo ""
echo "🔎 Checking the picture-size reader against Pillow…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_picture_sizes_against_the_site.py" /opt/scripts/check_picture_sizes_against_the_site.py),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/scripts/fixtures/picture-sizes" /opt/scripts/fixtures/picture-sizes),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_picture_sizes_against_the_site.py \
  >/tmp/verify_picture_sizes.log 2>&1; then
  pass "every picture's own size is read as Pillow reads it, EXIF orientation in either byte order included, the SVG and disputed cases as named, and every attribute case holds - $(tail -1 /tmp/verify_picture_sizes.log | sed 's/^OK: //') (scripts/check_picture_sizes_against_the_site.py, #612)"
else
  fail "the picture-size reader disagrees with Pillow or with a named case (scripts/check_picture_sizes_against_the_site.py, #612)"
  cat /tmp/verify_picture_sizes.log
fi

# Every figure in the example courses draws, with its description, in the
# real engines (#485 E1): a payload's figure that could not be drawn would
# put "This diagram couldn't be drawn." on a page a teacher just installed.
if docker run --rm "$DEV_TEST_IMAGE" python3 -c '
import sys, tempfile, shutil
from pathlib import Path
sys.path.insert(0, "/opt/scripts")
import figures, toolchain_paths
root = toolchain_paths.SUPPORT_DIR / "example_content"
pages = []
for page in sorted(root.rglob("*.md")):
    text = page.read_text(encoding="utf-8")
    if "```tikz" in text or "```functionplot" in text:
        pages.append({"place": str(page.relative_to(root))[:-3], "text": text, "source": text})
work = Path(tempfile.mkdtemp())
rules = work / "quartz" / "plugins" / "transformers"
rules.mkdir(parents=True)
shutil.copyfile(toolchain_paths.SUPPORT_DIR / "quartz" / "plugins" / "transformers" / "figureRules.js", rules / "figureRules.js")
(work / "package.json").write_text("{\"type\": \"module\"}")
outcome = figures.prepare(pages, work, work / "cache")
count = outcome["figures"]
print(str(count) + " figure(s) on " + str(len(pages)) + " page(s)")
sys.exit(1 if outcome["problems"] or outcome["notes"] or outcome["figures"] == 0 else 0)
' >/tmp/verify_payload_figures.log 2>&1; then
  pass "every diagram and graph in the example courses draws, each with its description ($(tail -1 /tmp/verify_payload_figures.log), #485)"
else
  fail "a diagram or graph in the example courses cannot be drawn, or has no description (#485)"
  cat /tmp/verify_payload_figures.log
fi

# Every GeoGebra sketch in the example courses is ready to open (#578): its
# file found beside its page as a teacher's first preview finds it, read as a
# sketch, with its description - and the payload's tree standing for the
# course folder. Nothing is fetched: a payload names no geogebra.org sketch
# (the linter refuses one), so a fetch here is a failure.
if docker run --rm "$DEV_TEST_IMAGE" python3 -c '
import sys, tempfile
from pathlib import Path
sys.path.insert(0, "/opt/scripts")
import geogebra, toolchain_paths
class NoFetching:
    def __getattr__(self, name):
        raise RuntimeError("a payload sketch asked geogebra.org for something")
root = toolchain_paths.SUPPORT_DIR / "example_content"
counted = {"sketches": 0, "shown": 0, "pages": 0, "problems": 0, "notes": 0}
for tree in sorted(list(root.glob("*/shared")) + list(root.glob("*/per_section"))):
    pages = []
    for page in sorted(tree.rglob("*.md")):
        text = page.read_text(encoding="utf-8")
        if "```geogebra" in text or "~~~geogebra" in text:
            path = page.relative_to(tree).as_posix()
            pages.append({"place": path[:-3], "path": path, "text": text, "source": text})
    if not pages:
        continue
    work = Path(tempfile.mkdtemp())
    outcome = geogebra.prepare(pages, work, tree, cache_root=work / "cache", fetcher=NoFetching())
    counted["pages"] += len(pages)
    for name in ("sketches", "shown"):
        counted[name] += outcome[name]
    counted["problems"] += len(outcome["problems"])
    counted["notes"] += len(outcome["notes"])
print(str(counted["shown"]) + " of " + str(counted["sketches"]) + " sketch(es) on " + str(counted["pages"]) + " page(s)")
sys.exit(1 if counted["problems"] or counted["notes"] or counted["shown"] == 0 or counted["shown"] != counted["sketches"] else 0)
' >/tmp/verify_payload_geogebra.log 2>&1; then
  pass "every GeoGebra sketch in the example courses is ready to open, its file found beside its page and with its description ($(tail -1 /tmp/verify_payload_geogebra.log), #578)"
else
  fail "a GeoGebra sketch in the example courses cannot be shown - a file not found or not a sketch, or no description (#578)"
  cat /tmp/verify_payload_geogebra.log
fi

# ---- The date and title writers, against what the site reads ----
# GitHub #199. `contracts/file-formats.json` -> `datesAndTitles.writingCases`
# says what the built site reads from each page a writer produces; this runs
# every `after` through the real process_frontmatter so that stays true.
echo ""
echo "🔎 Checking the date and title writing cases against what the real build reads…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_dates_and_titles_against_the_site.py" /opt/scripts/check_dates_and_titles_against_the_site.py),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_dates_and_titles_against_the_site.py \
  >/tmp/verify_dates_titles_site.log 2>&1; then
  pass "every datesAndTitles writing case reads on the site as the contract says (scripts/check_dates_and_titles_against_the_site.py)"
else
  fail "every datesAndTitles writing case reads on the site as the contract says (scripts/check_dates_and_titles_against_the_site.py)"
  cat /tmp/verify_dates_titles_site.log
fi

# ---- The sidebar's hide rule, against the REAL Quartz file tree ----
# Issue #265. Every `file-formats.json` -> `sidebarHiding.matchRule` case is
# run through Quartz 4.5's own FileTrieNode with the filter text the build
# writes, rebuilt from that text the way the page does in the browser. Needs
# Node and Quartz's sources, which only the image has — so it is here and
# not a `test_` file (Windows' Python suite has neither).
echo ""
echo "🔎 Checking the sidebar's hide rule against the real Quartz file tree…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/check_sidebar_hiding_against_the_site.py" /opt/scripts/check_sidebar_hiding_against_the_site.py),readonly" \
  "$DEV_TEST_IMAGE" python3 /opt/scripts/check_sidebar_hiding_against_the_site.py \
  >/tmp/verify_sidebar_hiding.log 2>&1; then
  pass "every sidebarHiding.matchRule case agrees with the real Quartz file tree (scripts/check_sidebar_hiding_against_the_site.py)"
else
  fail "every sidebarHiding.matchRule case agrees with the real Quartz file tree (scripts/check_sidebar_hiding_against_the_site.py)"
  cat /tmp/verify_sidebar_hiding.log
fi

# ---- build_site.py: custom-domain resolution follows the primary destination ----
# Needs the real image, not a host run — build_site.py imports `frontmatter`,
# which lives only inside the container (see Dockerfile's `pip install`), so
# this cannot join the fast host-side pre-checks above. The test file itself
# is mounted in rather than baked into the image — it is dev-only, and the
# image should not carry test fixtures a teacher's build never needs.
echo ""
echo "🔎 Checking build_site.py's custom-domain resolution against the real image…"
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_build_site_domain_resolution.py" /opt/scripts/test_build_site_domain_resolution.py),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_build_site_domain_resolution.py)" >/dev/null 2>&1; then
  pass "build_site.py: custom-domain resolution follows the primary destination (scripts/test_build_site_domain_resolution.py)"
else
  fail "build_site.py: custom-domain resolution follows the primary destination (scripts/test_build_site_domain_resolution.py)"
fi

# -------------------- 3. export-scripts fidelity --------------------
# NOTE: must live under $HOME — Colima's VM only shares the home directory,
# so a /var/folders/... temp dir would silently arrive empty in the container.

# ---- Every helper a launcher calls must be defined in that same file ----
# The launchers are three standalone scripts sharing copied helper blocks,
# so a helper added to two of them but not the third fails only at runtime
# — and only on the code path that calls it. (setup.sh once called
# run_container_with_mount while only preview.sh and deploy.sh defined it:
# exit 127 at the first fresh course creation, missed by every other check.)
echo ""
echo "🔎 Cross-checking helper functions in the launchers…"
ALL_HELPERS="$(grep -hoE '^[a-z_][a-z0-9_]*\(\)' setup.sh preview.sh deploy.sh | tr -d '()' | sort -u)"
HELPERS_OK="true"
for f in setup.sh preview.sh deploy.sh; do
  # Comments stripped, and only command-position uses count — a helper's
  # name inside an echoed sentence is prose, not a call.
  UNCOMMENTED="$(sed -e 's/^[[:space:]]*#.*$//' "$f")"
  for fn in $ALL_HELPERS; do
    if echo "$UNCOMMENTED" | grep -qE "(^[[:space:]]*(if |elif |while |until )?!?[[:space:]]*|\\$\(|&&[[:space:]]*|\|\|[[:space:]]*)${fn}([[:space:]]|;|\)|$)"; then
      if ! grep -qE "^[[:space:]]*${fn}\(\)" "$f"; then
        HELPERS_OK="false"
        fail "$f calls ${fn} but never defines it (would exit 127 at runtime)"
      fi
    fi
  done
done
if [[ "$HELPERS_OK" == "true" ]]; then
  pass "Every helper called in a launcher is defined in that launcher"
fi

EXPORT_TMP="$(mktemp -d "$(pwd)/.verify-export.XXXXXX")"
echo ""
echo "📤 Testing 'export-scripts' → $EXPORT_TMP"
if docker run --rm --mount "$(bind_mount_argument "$EXPORT_TMP" /out)" "$DEV_TEST_IMAGE" export-scripts >/dev/null; then
  EXPORT_OK="true"
  for f in setup.sh preview.sh deploy.sh; do
    if ! cmp -s "$f" "$EXPORT_TMP/$f"; then
      EXPORT_OK="false"
      fail "Exported $f differs from repo copy (stale image?)"
    fi
  done
  for f in setup.bat preview.bat deploy.bat setup.ps1 preview.ps1 deploy.ps1; do
    if [[ ! -f "$EXPORT_TMP/$f" ]]; then
      EXPORT_OK="false"
      fail "Exported $f is missing"
    elif ! grep -q $'\r' "$EXPORT_TMP/$f"; then
      EXPORT_OK="false"
      fail "Exported $f lacks CRLF line endings (unix2dos step broken?)"
    fi
  done
  [[ "$EXPORT_OK" == "true" ]] && pass "export-scripts emits current launchers (CRLF intact on Windows files)"
else
  fail "export-scripts did not run"
fi
rm -rf "$EXPORT_TMP"

# ---------- 3c. Superseded builder images are removed, and ONLY those ----------
# The launchers mint a new 'teaching-quartz:src-<hash>' tag on every recipe
# change, so without this the orphans accumulate forever. The danger is the
# opposite one: Docker here is SHARED with other projects, so a cleanup that
# reached past its own tags would delete somebody else's images. This drives
# the launcher's REAL function (extracted from preview.sh, not retyped) against
# throwaway fixtures standing in for each case.
echo ""
echo "🔎 Checking that a new build removes superseded builder images…"
# The X's must END the template: macOS mktemp fills in only trailing X's, and
# with anything after them the name is used as written — so a second run, or
# any run after a stopped one, died here on "File exists" (GitHub #273).
# `source` below needs no extension.
PRUNE_SRC="$(mktemp "${TMPDIR:-/tmp}/verify_prune.XXXXXX")"
awk '/^prune_superseded_images\(\) \{/,/^\}/' preview.sh > "$PRUNE_SRC"
# The three launchers are standalone scripts sharing hand-copied helper blocks,
# and the cross-check above only proves each NAME is defined — not that the
# three bodies still say the same thing. Testing preview.sh's copy while
# setup.sh's has drifted would be a green suite over a real difference.
PRUNE_COPIES_MATCH="true"
for f in setup.sh deploy.sh; do
  if ! awk '/^prune_superseded_images\(\) \{/,/^\}/' "$f" | cmp -s - "$PRUNE_SRC"; then
    fail "prune_superseded_images() in $f differs from the copy in preview.sh"
    PRUNE_COPIES_MATCH="false"
  fi
done
[[ "$PRUNE_COPIES_MATCH" == "true" ]] && pass "prune_superseded_images() is identical in all three launchers"

if [[ ! -s "$PRUNE_SRC" ]]; then
  fail "Could not extract prune_superseded_images() from preview.sh"
else
  # shellcheck source=/dev/null
  source "$PRUNE_SRC"

  PRUNE_KEEP="teaching-quartz:src-verifykeep"
  PRUNE_OLD="teaching-quartz:src-verifyold"
  PRUNE_INUSE="teaching-quartz:src-verifyinuse"
  PRUNE_OTHER="verify-other-project:latest"
  PRUNE_CONTAINER="verify-prune-inuse"

  # Distinct image IDs matter: tags sharing one ID cannot tell these cases
  # apart, because 'docker rmi <tag>' on a shared ID only untags.
  prune_fixture_image() {
    printf 'FROM scratch\nLABEL ca.russellgordon.verify=%s\n' "$2" \
      | command docker buildx build --load -q -t "$1" - >/dev/null 2>&1
  }
  prune_image_exists() { command docker image inspect "$1" >/dev/null 2>&1; }

  claim_container "$PRUNE_CONTAINER"
  prune_fixture_image "$PRUNE_KEEP"  keep
  prune_fixture_image "$PRUNE_OLD"   old
  prune_fixture_image "$PRUNE_INUSE" inuse
  prune_fixture_image "$PRUNE_OTHER" other
  # An explicit command is required even though this container never runs:
  # 'docker create' refuses an image with no entrypoint, and a container that
  # was never created would make the in-use case pass vacuously.
  if ! command docker create --name "$PRUNE_CONTAINER" "$PRUNE_INUSE" /noop >/dev/null 2>&1; then
    fail "prune: could not create the fixture container — the in-use case was not exercised"
  fi
  # The cases below that assert an image SURVIVED cannot pass vacuously — a
  # fixture that failed to build fails them. The case that proves pruning
  # HAPPENS is an absence, so it can; prove the fixture exists first.
  if ! prune_image_exists "$PRUNE_OLD"; then
    fail "prune: fixture $PRUNE_OLD was never built — the removal case proves nothing"
  fi

  # Two stubs, in place only while the real function runs.
  #
  # 'docker' scopes the IMAGE LISTING to this test's own fixtures. Without it,
  # sourcing the real function and calling it for effect would delete the
  # maintainer's genuine 'teaching-quartz:src-*' images as a side effect of
  # running verify.sh — a multi-minute, network-dependent rebuild in every
  # working folder, from a command whose banner promises only to check things.
  # The trade-off, stated plainly: '--filter reference=' is stubbed out and so
  # is not itself covered. 'verify-other-project:latest' sits in the listing
  # precisely so the second filter — the in-function prefix test, which runs on
  # this machine's own data — still has to do its job. The ancestor check, the
  # age check and the rmi all run unmodified against the real daemon.
  #
  # It also rewrites the AGE column, which is otherwise untestable: every
  # fixture is seconds old, so the real guard would spare all of them and the
  # removal case could never fire. Setting the age at either extreme tests the
  # rule in both directions instead of neutralising it.
  prune_stub_docker() {
    docker() {
      if [[ "${1:-}" == "images" ]]; then
        command docker "$@" \
          | grep -E "^(teaching-quartz:src-verify|verify-other-project:)" \
          | sed -E "s/^([^ ]+) .*/\\1 $PRUNE_STUB_AGE/" || true
      else
        command docker "$@"
      fi
    }
  }
  prune_unstub() { unset -f docker; }

  PRUNE_OK="true"

  # (a) Everything is too NEW — the age guard must spare it all.
  PRUNE_STUB_AGE="2 hours ago"
  prune_stub_docker; prune_superseded_images "$PRUNE_KEEP"; prune_unstub
  if ! prune_image_exists "$PRUNE_OLD"; then
    fail "prune: $PRUNE_OLD was removed despite being only hours old — the age guard is not working, and it is what protects a folder that is mid-recreate"
    PRUNE_OK="false"
  fi

  # (b) The tag just built is not one of ours (--image override) — refuse
  #     to touch anything, rather than treating every real tag as superseded.
  PRUNE_STUB_AGE="3 weeks ago"
  prune_stub_docker; prune_superseded_images "quartz-teacher:dev-test"; prune_unstub
  if ! prune_image_exists "$PRUNE_OLD"; then
    fail "prune: an --image override deleted $PRUNE_OLD — with a foreign keep-tag the function must do nothing at all"
    PRUNE_OK="false"
  fi

  # (c) The real case: superseded, old enough, unreferenced.
  PRUNE_STUB_AGE="3 weeks ago"
  prune_stub_docker; prune_superseded_images "$PRUNE_KEEP"; prune_unstub
  if prune_image_exists "$PRUNE_OLD"; then
    fail "prune: superseded tag $PRUNE_OLD was NOT removed"
    PRUNE_OK="false"
  fi
  if ! prune_image_exists "$PRUNE_KEEP"; then
    fail "prune: the tag just built ($PRUNE_KEEP) was removed"
    PRUNE_OK="false"
  fi
  if ! prune_image_exists "$PRUNE_INUSE"; then
    fail "prune: $PRUNE_INUSE was removed while a container still referenced it"
    PRUNE_OK="false"
  fi
  if ! prune_image_exists "$PRUNE_OTHER"; then
    fail "prune: removed $PRUNE_OTHER — another project's image is not ours to delete"
    PRUNE_OK="false"
  fi
  [[ "$PRUNE_OK" == "true" ]] && pass "Superseded builder images are removed; the current tag, an in-use tag, a recently-built tag, another project's image, and everything under an --image override are left alone"

  drop_container "$PRUNE_CONTAINER"
  for t in "$PRUNE_KEEP" "$PRUNE_OLD" "$PRUNE_INUSE" "$PRUNE_OTHER"; do
    command docker rmi -f "$t" >/dev/null 2>&1 || true
  done
  unset -f prune_superseded_images prune_fixture_image prune_image_exists \
           prune_stub_docker prune_unstub
fi
rm -f "$PRUNE_SRC"

# -------------------- 4. Baked files match the working tree --------------------
echo ""
echo "🔬 Comparing files baked into the image against the working tree…"
BAKED_OK="true"
check_baked() {
  local repo_path="$1" image_path="$2"
  if ! docker run --rm --mount "$(bind_mount_argument "$(pwd)" /repo),readonly" "$DEV_TEST_IMAGE" cmp -s "/repo/$repo_path" "$image_path"; then
    BAKED_OK="false"
    fail "Image file $image_path differs from repo $repo_path"
  fi
}
check_baked scripts/contracts.py          /opt/scripts/contracts.py
check_baked scripts/machine_line.py       /opt/scripts/machine_line.py
check_baked scripts/site_health.py        /opt/scripts/site_health.py
check_baked scripts/site_said.py          /opt/scripts/site_said.py
check_baked scripts/section_problems.py   /opt/scripts/section_problems.py
check_baked scripts/course_names.py       /opt/scripts/course_names.py
check_baked scripts/custom_domains.py     /opt/scripts/custom_domains.py
# The contract itself must be IN the image: the container's only bind mount is
# `courses`, so a rule the scripts read has nowhere else to come from. One file
# stands for the directory — the Dockerfile copies it wholesale.
check_baked contracts/class-planning.json /opt/contracts/class-planning.json
check_baked scripts/page_visibility.py    /opt/scripts/page_visibility.py
check_baked scripts/pages_as_they_came.py /opt/scripts/pages_as_they_came.py
check_baked scripts/markdown_code.py      /opt/scripts/markdown_code.py
check_baked scripts/how_i_teach.py        /opt/scripts/how_i_teach.py
check_baked scripts/setup_course.py       /opt/scripts/setup_course.py
check_baked scripts/build_site.py         /opt/scripts/build_site.py
check_baked scripts/deploy.py             /opt/scripts/deploy.py
check_baked scripts/netlify_badge.py      /opt/scripts/netlify_badge.py
check_baked scripts/netlify_paths.py      /opt/scripts/netlify_paths.py
check_baked scripts/folder_site.py        /opt/scripts/folder_site.py
check_baked scripts/github_pages.py       /opt/scripts/github_pages.py
check_baked patches/Explorer.tsx          /opt/quartz/quartz/components/Explorer.tsx
check_baked patches/FolderContent.tsx     /opt/quartz/quartz/components/pages/FolderContent.tsx
check_baked patches/explorer.inline.ts    /opt/quartz/quartz/components/scripts/explorer.inline.ts
# Head.tsx carries the <link rel="icon"> tags, so a stale copy in the image is
# how a site would quietly go back to wearing the Quartz logo.
check_baked patches/Head.tsx              /opt/quartz/quartz/components/Head.tsx
check_baked support/Backlinks.tsx         /opt/support/Backlinks.tsx
check_baked support/colour_schemes.json   /opt/support/colour_schemes.json
check_baked support/favicon/favicon.ico   /opt/support/favicon/favicon.ico
check_baked support/favicon/icon.svg      /opt/support/favicon/icon.svg
check_baked support/favicon/apple-touch-icon.png /opt/support/favicon/apple-touch-icon.png
check_baked support/favicon/icon.png      /opt/support/favicon/icon.png
# Printable pages (#454): the two modules, Plantoir's additions to Quartz, and
# the guidance the app writes into each working folder.
check_baked scripts/page_features.py      /opt/scripts/page_features.py
check_baked scripts/print_settings.py     /opt/scripts/print_settings.py
check_baked scripts/scheme_colours.py     /opt/scripts/scheme_colours.py
# Diagrams and graphs (#485 E1): the build's pass, and (in the loop) the
# helper, its lockfile and the site's transformer, script and styles.
check_baked scripts/figures.py            /opt/scripts/figures.py
check_baked scripts/geogebra.py           /opt/scripts/geogebra.py
# Statistical plots (#1093): the reader of a block, and the arithmetic.
check_baked scripts/plots.py              /opt/scripts/plots.py
# And what describes each picture to the engine.
check_baked scripts/plot_drawing.py       /opt/scripts/plot_drawing.py
# And the pass over the pages.
check_baked scripts/plot_pages.py         /opt/scripts/plot_pages.py
# And what is said of a plot.
check_baked scripts/plot_words.py         /opt/scripts/plot_words.py
# PhET simulations (#674): the pass, and the folder every download is kept in.
check_baked scripts/phet.py               /opt/scripts/phet.py
check_baked scripts/kept_downloads.py     /opt/scripts/kept_downloads.py
# The one place a script opens a web address (#1228).
check_baked scripts/https_trust.py        /opt/scripts/https_trust.py
# Pasted GeoGebra and PhET frames (#1207).
check_baked scripts/pasted_frames.py      /opt/scripts/pasted_frames.py
# Tunes (#679): the pass; its helper and the site's transformer, script and
# styles are in the loop below (support/music, support/quartz).
check_baked scripts/music.py              /opt/scripts/music.py
# 3D models (#691): the pass; the viewer and the site's transformer, script and
# styles are in the loop below (support/gated/three, support/quartz).
check_baked scripts/models.py             /opt/scripts/models.py
# Circuits (#487): the pass; the simulator itself is checked by its pin below.
check_baked scripts/circuits.py           /opt/scripts/circuits.py
# Runnable Swift (#493): plan and prepare; and (in the loop) the Swift image's
# recipe, which the build hashes for its toolchain id, and the page's thread.
check_baked scripts/swift_blocks.py       /opt/scripts/swift_blocks.py
# Self-check quizzes (#563): the folder check. The site's transformer, script
# and styles are in support/quartz (the loop below).
check_baked scripts/quizzes.py            /opt/scripts/quizzes.py
# My Progress (#545): the gate, the page and its Key Links entry. The site's
# emitter, rules, script and styles are in support/quartz (the loop below).
check_baked scripts/my_progress.py        /opt/scripts/my_progress.py
# Live input (#583): which pages a publish isolates. The preview's half is in
# support/quartz (the loop below).
check_baked scripts/isolation_headers.py  /opt/scripts/isolation_headers.py
while IFS= read -r addition; do
  check_baked "$addition" "/opt/$addition"
done < <(find support/quartz support/agent_guidance support/figures support/music support/circuits support/gated support/swift -type f ! -name '.*' | sort)
# The print engine itself, by the hash the pin carries (contracts/toolchain.json).
PAGEDJS_PIN="$(python3 -c 'import json; print([p["fileSha256"] for p in json.load(open("contracts/toolchain.json"))["pins"] if p["pin"] == "pagedjs"][0])')"
PAGEDJS_BAKED="$(docker run --rm "$DEV_TEST_IMAGE" sha256sum /opt/vendor/pagedjs/paged.min.js 2>/dev/null | cut -d' ' -f1)"
if [[ "$PAGEDJS_BAKED" == "$PAGEDJS_PIN" ]]; then
  pass "The image carries Paged.js at /opt/vendor/pagedjs, matching the pin (#454)"
else
  fail "The image's /opt/vendor/pagedjs/paged.min.js is '${PAGEDJS_BAKED:-missing}', not the pinned $PAGEDJS_PIN"
fi
# The faces a handout is set in (#499), by the hashes the pin carries: the
# Dockerfile takes them from Debian without a hash, so this is where a
# changed file is noticed.
LM_PROBLEMS="$(python3 - "$DEV_TEST_IMAGE" <<'LMPY'
import json, subprocess, sys
pin = [p for p in json.load(open("contracts/toolchain.json"))["pins"] if p["pin"] == "latinModern"][0]
names = sorted(pin["files"])
out = subprocess.run(["docker", "run", "--rm", sys.argv[1], "sh", "-c",
                      "cd /opt/vendor/pagedjs/fonts && sha256sum " + " ".join(names) + " && ls LICENSE-Latin-Modern.txt"],
                     capture_output=True, text=True).stdout
baked = {}
for line in out.splitlines():
    parts = line.split()
    if len(parts) == 2:
        baked[parts[1]] = parts[0]
problems = [f"{name} is {baked.get(name, 'missing')}" for name in names if baked.get(name) != pin["files"][name]]
if "LICENSE-Latin-Modern.txt" not in out:
    problems.append("the licence is missing")
print("; ".join(problems))
LMPY
)"
if [[ -z "$LM_PROBLEMS" ]]; then
  pass "The image carries the six Latin Modern faces at /opt/vendor/pagedjs/fonts, matching the pin, with their licence (#499)"
else
  fail "The image's Latin Modern faces do not match contracts/toolchain.json: $LM_PROBLEMS"
fi
# The figure engines (#485 E1) and Mermaid (#566), by the hashes their pins
# carry: function-plot's and Mermaid's files, node-tikzjax's version, and its TeX engine's three
# files - the ones that are byte-identical to the Obsidian plugin's.
FIGURE_ENGINE_PROBLEMS="$(python3 - "$DEV_TEST_IMAGE" <<'FEPY'
import json, subprocess, sys
pins = {p["pin"]: p for p in json.load(open("contracts/toolchain.json"))["pins"]}
plot, tikz, mermaid = pins["functionPlot"], pins["nodeTikzjax"], pins["mermaid"]
files = sorted(tikz["files"])
script = ("sha256sum /opt/vendor/function-plot/function-plot.js && ls /opt/vendor/function-plot/LICENSE"
          " && sha256sum /opt/vendor/mermaid/mermaid.min.js && ls /opt/vendor/mermaid/LICENSE"
          " && cd /opt/vendor/tikz-engine/node_modules/node-tikzjax && sha256sum " + " ".join(files)
          + " && node -p 'require(\"./package.json\").version' && ls css/bakoma/LICENCE")
out = subprocess.run(["docker", "run", "--rm", sys.argv[1], "sh", "-c", script], capture_output=True, text=True).stdout
problems = []
if plot["fileSha256"] + "  /opt/vendor/function-plot/function-plot.js" not in out:
    problems.append("function-plot.js does not match its pin")
if mermaid["fileSha256"] + "  /opt/vendor/mermaid/mermaid.min.js" not in out:
    problems.append("mermaid.min.js does not match its pin")
for name in files:
    if tikz["files"][name] + "  " + name not in out:
        problems.append(f"node-tikzjax's {name} does not match its pin")
if "\n" + tikz["value"] + "\n" not in "\n" + out:
    problems.append(f"node-tikzjax is not {tikz['value']}")
for licence in ("/opt/vendor/function-plot/LICENSE", "/opt/vendor/mermaid/LICENSE", "css/bakoma/LICENCE"):
    if licence not in out:
        problems.append(f"{licence} is missing")
print("; ".join(problems))
FEPY
)"
if [[ -z "$FIGURE_ENGINE_PROBLEMS" ]]; then
  pass "The image carries function-plot, node-tikzjax and Mermaid at /opt/vendor, matching their pins, with their licences (#485, #566)"
else
  fail "The image's figure engines do not match contracts/toolchain.json: $FIGURE_ENGINE_PROBLEMS"
fi
# The engine that draws statistical plots (#1093), run as a build runs it: the
# image's own Node, no network at all, the two files checked against their pins
# as they load, one small fixed plot turned into SVG. And both licences, with the notices
# of the code inside the two files.
PLOT_ENGINE_SAID="$(docker run --rm --network none "$DEV_TEST_IMAGE" \
  node /opt/support/figures/plot-engine-smoke.mjs --engine /opt/vendor/vega --toolchain /opt/contracts/toolchain.json 2>&1)" || true
PLOT_ENGINE_LICENCES="$(docker run --rm "$DEV_TEST_IMAGE" sh -c 'grep -l "Interactive Data Lab" /opt/vendor/vega/LICENSE-vega /opt/vendor/vega/LICENSE-vega-lite; cmp -s /opt/vendor/vega/NOTICES-vega.txt /opt/support/figures/NOTICES-vega.txt && echo notices' 2>/dev/null | wc -l | tr -d ' ')"
if [[ "$PLOT_ENGINE_SAID" == "OK: "* && "$PLOT_ENGINE_LICENCES" == "3" ]]; then
  pass "The image carries Vega and Vega-Lite at /opt/vendor/vega, the pinned bytes, with their licences, and draws a plot with no network (#1093)"
else
  fail "The image's plot engine did not draw, or a licence or the notices are missing ($PLOT_ENGINE_LICENCES of 3) (#1093): $PLOT_ENGINE_SAID"
fi
# A .tex file made into a PDF, and its page into a picture, as an outside
# assistant asks for it (#1254): in the image, with no network and the folder
# read-only, exactly as setup.sh's MATERIALS BLOCK runs it. The sample has every
# carried font, a line broken as Chinese is, and code coloured by Pygments; then
# every starter and pattern of the plantoir-handouts and test-authoring guides.
TYPESET_TROUBLE=""
TYPESET_PLACE="$(mktemp -d)"
docker run --rm --network none \
  --mount "$(bind_mount_argument "$(pwd)/scripts/testdata/typesetting" /materials),readonly" \
  "$DEV_TEST_IMAGE" sh -c 'python3 -B /opt/scripts/typeset.py pdf /materials "Vocabulary Set.tex" > /tmp/set.pdf && pdffonts /tmp/set.pdf && pdftotext /tmp/set.pdf - && cd /tmp && python3 -B /opt/scripts/typeset.py picture /tmp set.pdf 1 > /tmp/set.png && head -c 4 /tmp/set.png | tail -c 3' >"$TYPESET_PLACE/sample.log" 2>&1 || TYPESET_TROUBLE="the sample did not typeset"
for wanted in NotoSansSC NotoSansTC NotoSansJP NotoSansKR NotoSans-Regular 'let name: String' 'It has 1 page' 'This is page 1 of 1' 'PNG'; do
  grep -qa "$wanted" "$TYPESET_PLACE/sample.log" || TYPESET_TROUBLE="$TYPESET_TROUBLE; no $wanted"
done
while IFS= read -r guide_page; do
  docker run --rm --network none \
    --mount "$(bind_mount_argument "$(pwd)" /materials),readonly" \
    "$DEV_TEST_IMAGE" python3 -B /opt/scripts/typeset.py pdf /materials "$guide_page" >/dev/null 2>"$TYPESET_PLACE/guide.log" \
    || TYPESET_TROUBLE="$TYPESET_TROUBLE; $guide_page: $(cat "$TYPESET_PLACE/guide.log")"
done < <(find support/agent_guidance/skills scripts/testdata/typesetting -name '*.tex')
if [[ -z "$TYPESET_TROUBLE" ]]; then
  pass "a .tex file becomes a PDF in the image with no network: every carried font, coloured code, what a test uses, and every starter the guides carry (#1254)"
else
  fail "typesetting in the image (#1254): $TYPESET_TROUBLE"
  cat "$TYPESET_PLACE/sample.log"
fi
rm -rf "$TYPESET_PLACE"
# Every kind of plot, drawn as a build draws it, in the image's own Node with no
# network, and its numbers read back out of the SVG. A skip here is a failure.
if docker run --rm --network none -e PLANTOIR_PLOT_ENGINE_REQUIRED=1 \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_plot_drawing.py" /opt/scripts/test_plot_drawing.py),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/scripts/testdata/plot-drawing" /opt/scripts/testdata/plot-drawing),readonly" \
  "$DEV_TEST_IMAGE" python3 -B "/opt/scripts/$(ran_by_name test_plot_drawing.py)" >/tmp/verify_plot_drawing_image.log 2>&1; then
  pass "statistical plots drawn in the image with no network: every bar, box, point and leaf is the number worked out, the same bytes each time, hostile words drawn as words (scripts/test_plot_drawing.py, #1093)"
else
  fail "statistical plots drawn in the image with no network (scripts/test_plot_drawing.py, #1093)"
  cat /tmp/verify_plot_drawing_image.log
fi
# And in a course page: a course built with no network, its pages read back. This
# is where the test truly runs: on a Mac with no Quartz of its own it is skipped,
# and in the image, which has one, a missing Quartz is a failure.
# test_raw_html_pages.py is there for what it knows of the toolchain.
if docker run --rm --network none \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_plots_on_the_site.py" /opt/scripts/test_plots_on_the_site.py),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_raw_html_pages.py" /opt/scripts/test_raw_html_pages.py),readonly" \
  "$DEV_TEST_IMAGE" python3 -B "/opt/scripts/$(ran_by_name test_plots_on_the_site.py)" >/tmp/verify_plots_on_the_site.log 2>&1; then
  pass "statistical plots in a built page: the drawing and what a screen reader is told of it, the closed Data line and its table, one sentence alone in place of a block that cannot be drawn with nothing typed in it anywhere on the site and the build finished, no script and no outside address, dark and paper (scripts/test_plots_on_the_site.py in the image, #1093)"
else
  fail "statistical plots in a built page (scripts/test_plots_on_the_site.py in the image, #1093)"
  cat /tmp/verify_plots_on_the_site.log
fi
# The same drawings inside a self-check quiz (#511), on pages the check above's
# own builder makes, in the image for the same reason.
if docker run --rm --network none \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_quiz_diagrams_on_the_site.py" /opt/scripts/test_quiz_diagrams_on_the_site.py),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_plots_on_the_site.py" /opt/scripts/test_plots_on_the_site.py),readonly" \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_raw_html_pages.py" /opt/scripts/test_raw_html_pages.py),readonly" \
  "$DEV_TEST_IMAGE" python3 -B "/opt/scripts/$(ran_by_name test_quiz_diagrams_on_the_site.py)" >/tmp/verify_quiz_diagrams_on_the_site.log 2>&1; then
  pass "diagrams, circuits, graphs, statistical plots and Mermaid in a quiz's question, choice and explanation are the very drawings a page without a quiz has, and search and the page's summary read their descriptions, never their lettering or typed lines (scripts/test_quiz_diagrams_on_the_site.py in the image, #511)"
else
  fail "diagrams and plots in a self-check quiz (scripts/test_quiz_diagrams_on_the_site.py in the image, #511)"
  cat /tmp/verify_quiz_diagrams_on_the_site.log
fi
# Runnable code's engine (#455) and the site's own KaTeX (#494), by their
# pins: exactly the five Pyodide files, each matching, with the README that
# names the licence; and Quartz's katex at the pinned version, with the three
# files a site carries hashed.
RUNNER_ENGINE_PROBLEMS="$(python3 - "$DEV_TEST_IMAGE" <<'REPY'
import json, subprocess, sys
pins = {p["pin"]: p for p in json.load(open("contracts/toolchain.json"))["pins"]}
pyodide, katex = pins["pyodide"], pins["katex"]
names = sorted(pyodide["files"])
kfiles = sorted(katex["files"])
script = ("cd /opt/vendor/pyodide && ls -1 && echo LISTED && sha256sum " + " ".join(names)
          + " && cat README.txt && cd /opt/quartz/node_modules/katex && node -p 'require(\"./package.json\").version' && sha256sum " + " ".join(kfiles))
out = subprocess.run(["docker", "run", "--rm", sys.argv[1], "sh", "-c", script], capture_output=True, text=True).stdout
problems = []
listed = out.split("LISTED\n", 1)[0].split()
if sorted(listed) != sorted(names + ["README.txt"]):
    problems.append(f"/opt/vendor/pyodide holds {sorted(listed)}, not the five pinned files and the README")
for name in names:
    if pyodide["files"][name] + "  " + name not in out:
        problems.append(f"Pyodide's {name} does not match its pin")
if "MPL-2.0" not in out:
    problems.append("Pyodide's README does not name its licence")
if "\n" + katex["value"] + "\n" not in "\n" + out:
    problems.append(f"Quartz's katex is not {katex['value']}")
for name in kfiles:
    if katex["files"][name] + "  " + name not in out:
        problems.append(f"katex's {name} does not match its pin")
print("; ".join(problems))
REPY
)"
if [[ -z "$RUNNER_ENGINE_PROBLEMS" ]]; then
  pass "The image carries Pyodide at /opt/vendor/pyodide (the five pinned files and its README) and Quartz's katex at the pinned version, matching their pins (#455, #494)"
else
  fail "The image's Pyodide or katex does not match contracts/toolchain.json: $RUNNER_ENGINE_PROBLEMS"
fi
# GeoGebra's engine (#578), by its pin: exactly `fileCount` files and `bytes`
# bytes at /opt/vendor/geogebra, the three pinned files matching (hashed AFTER
# the six replacements), each replacement's text present once and GeoGebra's
# own text gone, none of the 83 language files, no web/ or webSimple/, and the
# README naming the licence's attribution. The replacements are read from
# scripts/geogebra_engine.py itself, so this cannot check a different six from
# the ones the image made. The Dockerfile half - the three addresses, one
# SHA-256 - is test_geogebra_engine.py's, run in the unit loop.
GEOGEBRA_PROBLEMS="$(python3 - "$DEV_TEST_IMAGE" <<'GGPY'
import json, subprocess, sys
sys.path.insert(0, "scripts")
import geogebra_engine
pin = [p for p in json.load(open("contracts/toolchain.json"))["pins"] if p["pin"] == "geogebra"][0]
inside = r"""
import hashlib, json, os, sys
root = "/opt/vendor/geogebra"
pinned, replacements = json.loads(sys.argv[1]), json.loads(sys.argv[2])
files, total, languages, others = [], 0, 0, []
for folder, _dirs, names in os.walk(root):
    for name in names:
        path = os.path.join(folder, name)
        relative = os.path.relpath(path, root).replace(os.sep, "/")
        files.append(relative)
        total += os.path.getsize(path)
        if "properties_keys_" in name:
            languages += 1
        if relative.startswith(("HTML5/5.0/web/", "HTML5/5.0/webSimple/")) or relative.endswith("GeoGebra.html"):
            others.append(relative)
hashes = {}
for relative in pinned:
    path = os.path.join(root, relative)
    hashes[relative] = hashlib.sha256(open(path, "rb").read()).hexdigest() if os.path.isfile(path) else "missing"
counts = []
for file, old, new in replacements:
    path = os.path.join(root, file)
    text = open(path, encoding="utf-8").read() if os.path.isfile(path) else ""
    counts.append([text.count(old), text.count(new)])
readme = open(os.path.join(root, "README.txt"), encoding="utf-8").read() if os.path.isfile(os.path.join(root, "README.txt")) else ""
print(json.dumps({"files": len(files), "bytes": total, "languages": languages, "others": others,
                  "hashes": hashes, "counts": counts, "readme": readme}))
"""
replacements = [[file, old, new] for file, _purpose, old, new in geogebra_engine.REPLACEMENTS]
run = subprocess.run(["docker", "run", "--rm", sys.argv[1], "python3", "-c", inside,
                      json.dumps(sorted(pin["files"])), json.dumps(replacements)],
                     capture_output=True, text=True)
problems = []
try:
    seen = json.loads(run.stdout)
except ValueError:
    print(f"/opt/vendor/geogebra could not be read: {run.stderr.strip()[-300:]}")
    sys.exit(0)
if seen["files"] != pin["fileCount"]:
    problems.append(f"it holds {seen['files']} files, not the pinned {pin['fileCount']}")
if seen["bytes"] != pin["bytes"]:
    problems.append(f"it holds {seen['bytes']} bytes, not the pinned {pin['bytes']}")
for relative, digest in sorted(pin["files"].items()):
    if seen["hashes"].get(relative) != digest:
        problems.append(f"{relative} is {seen['hashes'].get(relative)}, not the pinned {digest}")
if seen["languages"]:
    problems.append(f"{seen['languages']} language file(s) were not left out")
if seen["others"]:
    problems.append(f"it carries codebases a site does not use: {seen['others'][:3]}")
if len(geogebra_engine.REPLACEMENTS) != 6:
    problems.append(f"geogebra_engine.py names {len(geogebra_engine.REPLACEMENTS)} replacements, not six")
for number, (old_count, new_count) in enumerate(seen["counts"], start=1):
    if old_count != 0 or new_count != 1:
        problems.append(f"replacement {number}: GeoGebra's text appears {old_count} time(s) and ours {new_count}")
for needed in ("Made with GeoGebra", pin["value"], "https://www.geogebra.org", "NON-COMMERCIAL"):
    if needed not in seen["readme"]:
        problems.append(f"README.txt does not say {needed!r}")
print("; ".join(problems))
GGPY
)"
if [[ -z "$GEOGEBRA_PROBLEMS" ]]; then
  pass "The image carries GeoGebra at /opt/vendor/geogebra, matching its pin: the pinned file count, bytes and hashes, the six replacements each made once, the 83 language files left out, and its README (#578)"
else
  fail "The image's GeoGebra does not match contracts/toolchain.json -> geogebra: $GEOGEBRA_PROBLEMS"
fi
# three.js (#691), by its pin: exactly `fileCount` files and `bytes` bytes at
# /opt/vendor/three, each module matching the pin (hashed AFTER the recipe's
# replacements).
THREE_PROBLEMS="$(python3 - "$DEV_TEST_IMAGE" <<'THREEPY'
import json, subprocess, sys
pin = [p for p in json.load(open("contracts/toolchain.json"))["pins"] if p["pin"] == "three"][0]
script = "cd /opt/vendor/three && sha256sum * && echo TOTAL $(cat * | wc -c) $(find . -type f | wc -l) && test -r LICENSE"
run = subprocess.run(["docker", "run", "--rm", "--network", "none", sys.argv[1], "sh", "-c", script],
                     capture_output=True, text=True)
problems = []
if run.returncode != 0:
    problems.append(f"/opt/vendor/three could not be read: {run.stderr.strip()[-300:]}")
found = {}
total = None
for line in run.stdout.splitlines():
    words = line.split()
    if words and words[0] == "TOTAL":
        total = (int(words[1]), int(words[2]))
    elif len(words) == 2:
        found[words[1]] = words[0]
for name, digest in pin["files"].items():
    if found.get(name) != digest:
        problems.append(f"{name} does not match its pin")
if total != (pin["bytes"], pin["fileCount"]):
    problems.append(f"{total} bytes and files, the pin says {(pin['bytes'], pin['fileCount'])}")
print("; ".join(problems))
THREEPY
)"
if [[ -z "$THREE_PROBLEMS" ]]; then
  pass "The image carries three.js at /opt/vendor/three, matching its pin: the file count, the bytes and every module's hash (#691)"
else
  fail "The image's three.js does not match contracts/toolchain.json -> three: $THREE_PROBLEMS"
fi
# The circuit simulator (#487), by its pin: the file count and the hashes of
# the built program and its styles, the four files its licence asks for with
# the source among them, parts.json for the check of each circuit, and nothing
# the recipe took out in any file a browser runs.
CIRCUITJS_PROBLEMS="$(python3 - "$DEV_TEST_IMAGE" <<'CJPY'
import json, subprocess, sys
sys.path.insert(0, "scripts")
import circuit_engine
pin = [p for p in json.load(open("contracts/toolchain.json"))["pins"] if p["pin"] == "circuitjs"][0]
carried = json.load(open("contracts/shared-rules.json"))["circuitFences"]["licence"]["carried"]
inside = r"""
import hashlib, json, os, sys, zipfile
root = "/opt/vendor/circuitjs"
wanted, never = json.loads(sys.argv[1]), json.loads(sys.argv[2])
files, says = [], []
for folder, _dirs, names in os.walk(root):
    for name in names:
        path = os.path.join(folder, name)
        files.append(os.path.relpath(path, root).replace(os.sep, "/"))
        if name.endswith((".js", ".html", ".css")):
            text = open(path, encoding="utf-8").read()
            says += [f"{files[-1]} names {word}" for word in never if word in text]
hashes = {}
for relative in wanted:
    path = os.path.join(root, relative)
    hashes[relative] = hashlib.sha256(open(path, "rb").read()).hexdigest() if os.path.isfile(path) else "missing"
source = zipfile.ZipFile(os.path.join(root, "source.zip")).namelist() if "source.zip" in files else []
parts = json.load(open(os.path.join(root, "parts.json"))) if "parts.json" in files else {}
print(json.dumps({"files": files, "hashes": hashes, "says": says, "source": len(source),
                  "builds": "circuitjs1/plantoir/build-engine.mjs" in source, "parts": len(parts.get("tags", []))}))
"""
run = subprocess.run(["docker", "run", "--rm", sys.argv[1], "python3", "-c", inside,
                      json.dumps(sorted(pin["files"])), json.dumps(list(circuit_engine.NEVER_SERVED))],
                     capture_output=True, text=True)
try:
    seen = json.loads(run.stdout)
except ValueError:
    print(f"/opt/vendor/circuitjs could not be read: {run.stderr.strip()[-300:]}")
    sys.exit(0)
problems = list(seen["says"])
if len(seen["files"]) != pin["fileCount"]:
    problems.append(f"it holds {len(seen['files'])} files, not the pinned {pin['fileCount']}")
for relative, digest in sorted(pin["files"].items()):
    if seen["hashes"].get(relative) != digest:
        problems.append(f"{relative} is {seen['hashes'].get(relative)}, not the pinned {digest}")
for needed in list(carried) + ["licence.html"]:
    if needed not in seen["files"]:
        problems.append(f"it carries no {needed}")
if seen["source"] < 100 or not seen["builds"]:
    problems.append("source.zip does not hold the source and what builds it")
if seen["parts"] < 100:
    problems.append(f"parts.json names {seen['parts']} parts")
print("; ".join(problems))
CJPY
)"
if [[ -z "$CIRCUITJS_PROBLEMS" ]]; then
  pass "The image carries the circuit simulator at /opt/vendor/circuitjs, matching its pin, with its licence, what was changed and its whole source (#487)"
else
  fail "The image's circuit simulator does not match contracts/toolchain.json -> circuitjs: $CIRCUITJS_PROBLEMS"
fi
# The certificate store (#639), by its pin: Debian's ca-certificates at
# least the floor, neither root it distrusts left anywhere a TLS client here
# looks - the bundle (curl, and Node with --use-openssl-ca), Python's default
# context (urllib: every Netlify publish) and the hashed folder OpenSSL also
# searches - and still more than 100 certificates, so an empty store, which
# trusts nothing, cannot pass for one that distrusts the right two.
CA_STORE_REPORT="$(python3 - "$DEV_TEST_IMAGE" <<'CAPY'
import json, subprocess, sys
pin = [p for p in json.load(open("contracts/toolchain.json"))["pins"] if p["pin"] == "caCertificates"][0]
inside = r"""
import glob, json, re, ssl, subprocess, sys
floor, names = sys.argv[1], sys.argv[2:]
version = subprocess.run(["dpkg-query", "-W", "-f=${Version}", "ca-certificates"],
                         capture_output=True, text=True).stdout.strip()
at_least = subprocess.run(["dpkg", "--compare-versions", version, "ge", floor]).returncode == 0
def common_names(context):
    found = []
    for cert in context.get_ca_certs():
        for part in cert.get("subject", ()):
            for key, value in part:
                if key == "commonName":
                    found.append(value)
    return found
default_context = ssl.create_default_context()
default_names = common_names(default_context)
bundle = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
bundle.load_verify_locations(cafile="/etc/ssl/certs/ca-certificates.crt")
bundle_names = common_names(bundle)
folder_subjects = []
for path in sorted(glob.glob("/etc/ssl/certs/*.0")):
    folder_subjects.append(subprocess.run(["openssl", "x509", "-noout", "-subject", "-in", path],
                                          capture_output=True, text=True).stdout)
print(json.dumps({"version": version, "atLeast": at_least, "count": len(default_context.get_ca_certs()),
                  "default": [n for n in names if n in default_names],
                  "bundle": [n for n in names if n in bundle_names],
                  "folder": [n for n in names
                             if any(re.search("CN ?= ?" + re.escape(n) + "(,|$)", s, re.M) for s in folder_subjects)]}))
"""
run = subprocess.run(["docker", "run", "--rm", sys.argv[1], "python3", "-c", inside, pin["value"]] + pin["mustNotTrust"],
                     capture_output=True, text=True)
problems = []
try:
    found = json.loads(run.stdout)
except ValueError:
    print("PROBLEMS the store could not be read: " + (run.stderr.strip()[-300:] or "no output"))
    sys.exit(0)
if not found["atLeast"]:
    problems.append(f"ca-certificates is {found['version'] or 'missing'}, older than {pin['value']}")
for place, label in (("bundle", "the bundle"), ("default", "Python's default context"), ("folder", "/etc/ssl/certs")):
    if found[place]:
        problems.append(f"{label} still trusts " + " and ".join(found[place]))
if found["count"] <= 100:
    problems.append(f"Python's default context holds {found['count']} certificates, not more than 100")
if problems:
    print("PROBLEMS " + "; ".join(problems))
else:
    print(f"OK ca-certificates {found['version']} (at least {pin['value']}), holds {found['count']} certificates, "
          f"and trusts neither " + " nor ".join(pin["mustNotTrust"]))
CAPY
)"
if [[ "$CA_STORE_REPORT" == OK* ]]; then
  pass "The image's certificate store is ${CA_STORE_REPORT#OK } (#639)"
else
  fail "The image's certificate store does not match contracts/toolchain.json -> caCertificates: ${CA_STORE_REPORT#PROBLEMS }"
fi

# Debian's security floors (#714): every pin that names a `debianPackage` is
# a FLOOR, and the package the image actually carries must be at least it,
# compared by dpkg itself (Debian's version order, not a string's). The
# Dockerfile's own `dpkg --compare-versions` line fails the build first; this
# is the same question asked of the image that was built, so a floor raised
# in the contract and not in the recipe, or a layer that stopped running,
# fails here by package, version found and floor.
DEBIAN_FLOOR_REPORT="$(python3 - "$DEV_TEST_IMAGE" <<'FLOORPY'
import json, subprocess, sys
floors = [p for p in json.load(open("contracts/toolchain.json"))["pins"] if p.get("debianPackage")]
if not floors:
    print("PROBLEMS the contract names no pin with a debianPackage")
    sys.exit(0)
inside = r"""
for pair in "$@"; do
  package=${pair%%=*}; floor=${pair#*=}
  version=$(dpkg-query -W -f='${Version}' "$package" 2>/dev/null)
  if [ -n "$version" ] && dpkg --compare-versions "$version" ge "$floor"; then
    echo "OK $package $version $floor"
  else
    echo "LOW $package ${version:-missing} $floor"
  fi
done
"""
pairs = [p["debianPackage"] + "=" + p["value"] for p in floors]
run = subprocess.run(["docker", "run", "--rm", sys.argv[1], "sh", "-c", inside, "sh"] + pairs,
                     capture_output=True, text=True)
seen, problems = [], []
for line in run.stdout.splitlines():
    word, package, version, floor = line.split(" ", 3)
    if word == "OK":
        seen.append(f"{package} {version} (at least {floor})")
    else:
        problems.append(f"{package} is {version}, older than its floor {floor}")
if len(seen) + len(problems) != len(floors):
    problems.append("the image answered for " + str(len(seen) + len(problems)) + " of " + str(len(floors))
                    + " floors: " + (run.stderr.strip()[-200:] or "no output"))
print(("PROBLEMS " + "; ".join(problems)) if problems else ("OK " + ", ".join(seen)))
FLOORPY
)"
if [[ "$DEBIAN_FLOOR_REPORT" == OK* ]]; then
  pass "The image's Debian packages are at least their security floors (#714): ${DEBIAN_FLOOR_REPORT#OK }"
else
  fail "The image's Debian packages do not meet contracts/toolchain.json's floors (#714): ${DEBIAN_FLOOR_REPORT#PROBLEMS }"
fi

# The card's font rule, inside the image (#766): the baked social_card.py, the
# baked contract and the image's own Pillow, which is the one that decodes.
if docker run --rm \
  --mount "$(bind_mount_argument "$(pwd)/scripts/test_social_card_fonts.py" /opt/scripts/test_social_card_fonts.py),readonly" \
  "$DEV_TEST_IMAGE" python3 "/opt/scripts/$(ran_by_name test_social_card_fonts.py)" TheCardsFontRule >/tmp/verify_social_card_fonts_image_test.log 2>&1; then
  pass "the image's social sharing card opens only the fonts Plantoir offers (scripts/test_social_card_fonts.py TheCardsFontRule, #766)"
else
  fail "the image's social sharing card opens only the fonts Plantoir offers (scripts/test_social_card_fonts.py TheCardsFontRule, #766)"
  cat /tmp/verify_social_card_fonts_image_test.log
fi

# Pillow's Brotli (#766). Pillow's FreeType decodes WOFF2 fonts with the
# Brotli its wheel carries, here a shared library in pillow.libs whose file
# name ends in its version. contracts/toolchain.json -> pins -> pillow ->
# carriesBrotli records which, because 1.2.0 is affected by CVE-2026-111497
# and no Pillow release carries a fixed one yet. The day Pillow is moved this
# goes red, so the field (and doc 02's record) is updated on purpose.
PILLOW_BROTLI_REPORT="$(python3 - "$DEV_TEST_IMAGE" <<'BROTLIPY'
import json, subprocess, sys
pin = None
for entry in json.load(open("contracts/toolchain.json"))["pins"]:
    if entry.get("pin") == "pillow":
        pin = entry
if pin is None or not pin.get("carriesBrotli"):
    print("PROBLEMS the pillow pin names no carriesBrotli")
    sys.exit(0)
# What to do, said with every failure: the check exists so that a Pillow
# move is noticed, and the person who meets it needs the next step.
next_step = (". Pillow's Brotli has changed, so measure it again and set pins -> pillow -> carriesBrotli "
             "to the version found, and update documentation/02-docker-image.md -> \"Pillow's Brotli (#766)\". "
             "Once it is " + pin.get("brotliFixedFrom", "the fixed version") + " or later, close the follow-up "
             "\"Move Pillow to the first release whose Brotli is 1.2.1 or later\", which says what can then change.")
inside = (
    "import glob, os, PIL\n"
    "site = os.path.dirname(os.path.dirname(PIL.__file__))\n"
    "for path in sorted(glob.glob(os.path.join(site, 'pillow.libs', 'libbrotlidec-*'))):\n"
    "    print(PIL.__version__, os.path.basename(path))\n"
)
run = subprocess.run(["docker", "run", "--rm", sys.argv[1], "python3", "-c", inside],
                     capture_output=True, text=True)
found = run.stdout.split()
names = found[1::2]
if not names:
    print("PROBLEMS the image carries no pillow.libs/libbrotlidec-*: " + (run.stderr.strip()[-200:] or "no output")
          + ". If Pillow now links Brotli in statically, read the version from the wheel's "
          ".github/dependencies.json at its release tag, and change this check to match" + next_step)
elif len(names) == 1 and names[0].endswith(".so." + pin["carriesBrotli"]):
    print(f"OK Pillow {found[0]} carries {names[0]}, Brotli {pin['carriesBrotli']} as the pin says")
else:
    print(f"PROBLEMS Pillow {found[0]} carries {', '.join(names)}, and the pin says Brotli {pin['carriesBrotli']}" + next_step)
BROTLIPY
)"
if [[ "$PILLOW_BROTLI_REPORT" == OK* ]]; then
  pass "${PILLOW_BROTLI_REPORT#OK } (#766)"
else
  fail "Pillow's Brotli is not what contracts/toolchain.json -> pins -> pillow -> carriesBrotli says (#766): ${PILLOW_BROTLI_REPORT#PROBLEMS }"
fi

# Node, and the wrangler that runs on it (#640). The image's `node --version`
# is exactly the contract's pin; wrangler is the pinned version and RUNS on it
# (`--version` exits 0); its own package.json's engines.node is what the
# contract records as wrangler -> nodeEngine, which the mac suite checks the
# node pin satisfies; and Node's OWN built-in store (tls.rootCertificates,
# which wrangler uses - not Debian's file above) trusts neither of
# caCertificates' mustNotTrust subjects and still holds more than 100 roots,
# so an empty store cannot pass.
NODE_REPORT="$(python3 - "$DEV_TEST_IMAGE" <<'NODEPY'
import json, subprocess, sys
pins = {p["pin"]: p for p in json.load(open("contracts/toolchain.json"))["pins"]}
node, wrangler, store = pins["node"], pins["wrangler"], pins["caCertificates"]
inside = r"""
const { execFileSync } = require("child_process");
const { X509Certificate } = require("crypto");
const names = JSON.parse(process.argv[1]);
const subjects = [];
for (const pem of require("tls").rootCertificates) {
  subjects.push(new X509Certificate(pem).subject);
}
let wranglerSays = "";
try {
  wranglerSays = execFileSync("wrangler", ["--version"], { encoding: "utf8", stdio: ["ignore", "pipe", "pipe"] });
} catch (error) {
  wranglerSays = "FAILED " + String(error.message).slice(0, 200);
}
const trusted = [];
for (const name of names) {
  for (const subject of subjects) {
    if (subject.split("\n").includes("CN=" + name)) { trusted.push(name); break; }
  }
}
console.log(JSON.stringify({
  node: process.version,
  npm: execFileSync("npm", ["--version"], { encoding: "utf8" }).trim(),
  wrangler: wranglerSays.trim(),
  engines: require("/opt/wrangler/node_modules/wrangler/package.json").engines.node,
  count: subjects.length,
  trusted: trusted,
}));
"""
run = subprocess.run(["docker", "run", "--rm", sys.argv[1], "node", "-e", inside, json.dumps(store["mustNotTrust"])],
                     capture_output=True, text=True)
try:
    found = json.loads(run.stdout.strip().splitlines()[-1])
except (ValueError, IndexError):
    print("PROBLEMS Node could not be asked: " + (run.stderr.strip()[-300:] or "no output"))
    sys.exit(0)
problems = []
if found["node"] != "v" + node["value"]:
    problems.append(f"node is {found['node']}, not v{node['value']}")
if found["wrangler"].startswith("FAILED") or wrangler["value"] not in found["wrangler"]:
    problems.append(f"wrangler {wrangler['value']} does not run on it: {found['wrangler'][:200]}")
if found["engines"] != wrangler["nodeEngine"]:
    problems.append(f"wrangler's engines say {found['engines']}, the contract's nodeEngine {wrangler['nodeEngine']}")
if found["trusted"]:
    problems.append("Node's own store trusts " + " and ".join(found["trusted"]))
if found["count"] <= 100:
    problems.append(f"Node's own store holds {found['count']} roots, not more than 100")
if problems:
    print("PROBLEMS " + "; ".join(problems))
else:
    print(f"OK Node {found['node']} (npm {found['npm']}), wrangler {wrangler['value']} runs on it with engines "
          f"{found['engines']}, and Node's own store holds {found['count']} roots and trusts neither "
          + " nor ".join(store["mustNotTrust"]))
NODEPY
)"
if [[ "$NODE_REPORT" == OK* ]]; then
  pass "The image runs ${NODE_REPORT#OK } (#640)"
else
  fail "The image's Node does not match contracts/toolchain.json -> node and wrangler: ${NODE_REPORT#PROBLEMS }"
fi

# Known vulnerabilities in the image's npm packages (#667). Every JavaScript
# tree the image carries is audited INSIDE the image, with the image's own npm,
# and compared by scripts/npm_audit.py against contracts/toolchain.json ->
# npmAudit: a high or critical advisory that is not accepted for its tree, or
# that is accepted at a lower severity than it has now, FAILS. quartz and
# tikz-engine, music-engine (#679) and wrangler (a project of its own, /opt/wrangler) have lockfiles; pagedjs,
# function-plot, mermaid, vega, vega-lite and three are prebuilt files, so a lockfile is
# built from their pins.
# Only npm's STDOUT is read - offline npm prints its JSON there, an `npm error`
# line on stderr, and exits 1 either way. The registry not answering is a SKIP
# that says no tree counts as audited until every tree can be, never a pass; output that is not JSON, or a
# tree whose lockfile is gone, is a FAIL. The record of each run is
# research/npm-audit/<date>.md; RELEASING.md step 2 revisits it at every cut.
NPM_AUDIT_REPORT="$(python3 - "$DEV_TEST_IMAGE" <<'NPMAUDITPY'
import json, re, shutil, subprocess, sys
from pathlib import Path
sys.dont_write_bytecode = True
sys.path.insert(0, "scripts")
import npm_audit
toolchain = json.load(open("contracts/toolchain.json"))
pins = {p["pin"]: p for p in toolchain["pins"]}
contract = toolchain["npmAudit"]
inside = r"""
audit_here() { npm audit --package-lock-only --json 2>/dev/null; echo; }
synthesise() {
  printf '{"name":"plantoir-audit","private":true,"dependencies":{"%s":"%s"}}' "$2" "$3" > "$1/package.json"
  (cd "$1" && npm install --package-lock-only --ignore-scripts --no-audit --no-fund >/dev/null 2>"$1/lock.err")
}
step_failed() {
  printf '{"plantoir":"lockfile-step-failed","message":"%s"}\n' "$(grep -m1 -i 'error' "$1/lock.err" | tr -d '"\\' | cut -c1-200)"
}
for tree in quartz:/opt/quartz tikz-engine:/opt/vendor/tikz-engine music-engine:/opt/vendor/music-engine wrangler:/opt/wrangler; do
  echo "=====TREE ${tree%%:*}"
  if [ -f "${tree#*:}/package-lock.json" ]; then (cd "${tree#*:}" && audit_here); else echo '{"plantoir":"no-lockfile"}'; fi
done
echo "=====TREE pagedjs"
mkdir -p /tmp/a/p
if synthesise /tmp/a/p pagedjs "$1"; then (cd /tmp/a/p && audit_here); else step_failed /tmp/a/p; fi
echo "=====TREE function-plot"
mkdir -p /tmp/a/f
if synthesise /tmp/a/f function-plot "$2"; then (cd /tmp/a/f && audit_here); else step_failed /tmp/a/f; fi
echo "=====TREE mermaid"
mkdir -p /tmp/a/m
if synthesise /tmp/a/m mermaid "$3"; then (cd /tmp/a/m && audit_here); else step_failed /tmp/a/m; fi
echo "=====TREE vega"
mkdir -p /tmp/a/v
if synthesise /tmp/a/v vega "$4"; then (cd /tmp/a/v && audit_here); else step_failed /tmp/a/v; fi
echo "=====TREE vega-lite"
mkdir -p /tmp/a/vl
if synthesise /tmp/a/vl vega-lite "$5"; then (cd /tmp/a/vl && audit_here); else step_failed /tmp/a/vl; fi
echo "=====TREE three"
mkdir -p /tmp/a/t
if synthesise /tmp/a/t three "$6"; then (cd /tmp/a/t && audit_here); else step_failed /tmp/a/t; fi
"""
run = subprocess.run(["docker", "run", "--rm", sys.argv[1], "sh", "-c", inside, "sh",
                      pins["pagedjs"]["value"], pins["functionPlot"]["value"],
                      pins["mermaid"]["value"], pins["vega"]["value"], pins["vegaLite"]["value"], pins["three"]["value"]],
                     capture_output=True, text=True)
out = Path("/tmp/verify_npm_audit")
shutil.rmtree(out, ignore_errors=True)
out.mkdir(parents=True)
audits = {}
sections = re.split(r"^=====TREE (\S+)\n", run.stdout, flags=re.M)
for index in range(1, len(sections), 2):
    (out / (sections[index] + ".json")).write_text(sections[index + 1])
    audits[sections[index]] = npm_audit.read_audit(out / (sections[index] + ".json"))
report = npm_audit.compare(audits, contract)
code = npm_audit.exit_code(report)
problems = []
for line in npm_audit.describe(report):
    if line.startswith(("BLOCKING", "FAILED")):
        problems.append(line)
if code == 1:
    print("PROBLEMS " + "; ".join(problems or ["no tree was audited (docker exited " + str(run.returncode) + ")"]))
elif code == 2:
    print("SKIPPED " + report["unreachable_trees"][0][1][:200])
else:
    print(f"OK {report['advisories_seen']} advisories across {len(report['audited_trees'])} trees, "
          f"{len(report['accepted_seen'])} accepted, {len(report['reported'])} low or moderate reported, "
          f"{len(report['stale'])} stale")
NPMAUDITPY
)"
if [[ "$NPM_AUDIT_REPORT" == OK* ]]; then
  pass "The image's npm packages have no high or critical advisory that contracts/toolchain.json does not accept (#667): ${NPM_AUDIT_REPORT#OK }"
elif [[ "$NPM_AUDIT_REPORT" == SKIPPED* ]]; then
  skip "The image's npm packages were not checked for known vulnerabilities (#667): the advisory database could not be reached (${NPM_AUDIT_REPORT#SKIPPED }) - no tree counts as audited until every tree can be"
else
  fail "The image's npm packages have a new or raised high or critical advisory (#667): ${NPM_AUDIT_REPORT#PROBLEMS }. Decide it in contracts/toolchain.json -> npmAudit and research/npm-audit/"
fi
[[ "$BAKED_OK" == "true" ]] && pass "Baked scripts, patches, and support files match the working tree"

# -------------------- 4a. The live-reload client is still the one the rule names --------------------
# Every check for "this site is a preview's" looks for the client's script tag
# followed by its first statement (contracts/app-rules.json ->
# buildFreshness.previewBuild.signature, #291). Those bytes are Quartz's, not
# ours: if a Quartz raise or a patch changes them, the rule matches NOTHING,
# every preview reads as a production build, and a preview is published — the
# one catastrophic direction. So the source that produces them is asked for
# here, in the image, which takes seconds rather than a serve cycle and fails
# the day Quartz is raised. verify-deploy.sh checks a real serve-mode page
# against the rule as well.
#
# The client's template is checked for ADJACENCY, not for its words: the
# inline script's template literal must open with nothing but whitespace
# before `const socket = new WebSocket(`, read as one record in the C locale
# as deploy.sh reads a page. Three separate `grep -F`s (the first version)
# would all still pass if a Quartz raise put a comment or "use strict" first,
# and the rule would then match nothing (found by review, #291). The other two
# lines — the address and the tag's type — are words, so a fixed string does.
echo ""
echo "🔎 Checking the image's Quartz still writes the live-reload client the preview rule looks for…"
CLIENT_OK="true"
check_client_source() {
  local image_path="$1" expected="$2"
  if ! docker run --rm "$DEV_TEST_IMAGE" grep -Fq -- "$expected" "$image_path" 2>/dev/null; then
    CLIENT_OK="false"
    fail "$image_path no longer holds: $expected — re-measure the preview rule in contracts/app-rules.json (#291)"
  fi
}
QUARTZ_CLIENT_TEMPLATE='script: `[[:space:]]*const socket = new WebSocket('"'"'${wsUrl}'"'"')'
if ! docker run --rm -e LC_ALL=C "$DEV_TEST_IMAGE" grep -zq -- "$QUARTZ_CLIENT_TEMPLATE" /opt/quartz/quartz/plugins/index.ts 2>/dev/null; then
  CLIENT_OK="false"
  fail "/opt/quartz/quartz/plugins/index.ts no longer opens the live-reload script with const socket = new WebSocket(…) — re-measure the preview rule in contracts/app-rules.json (#291)"
fi
check_client_source /opt/quartz/quartz/plugins/index.ts 'ws://localhost:${ctx.argv.wsPort}'
check_client_source /opt/quartz/quartz/util/resources.tsx 'moduleType ?? "application/javascript"'
[[ "$CLIENT_OK" == "true" ]] && pass "The image's Quartz writes the live-reload client the preview rule looks for (#291)"

# -------------------- 4b. The hide filter must be IN THE IMAGE --------------------
# The Explorer's filterFn is what makes a teacher's hidden pages hidden, and
# build_site.py can only rewrite the omit Set inside it — never create it. It
# used to be patched into a RUNNING container by setup_course.py, which meant
# any container recreation silently published Private Notes, Curriculum and
# Learning Goals. Asserted against the IMAGE on purpose: a check that ran in a
# long-lived container would have passed throughout the whole time this was
# broken.
#
# Structural, not a bare substring grep (tightened 2026-08-23 after an
# adversarial review of this fix): the marker comment proves nothing on its
# own if it has drifted away from the `omit` Set it documents — a file can
# contain the literal string CQ4T-OMIT-ANCHOR while nothing wires the hidden
# list into `filterFn`. `-Pzo` treats the whole file as one NUL-terminated
# record so the match can span the single newline between the marker's own
# line and the `const omit =` line it must sit directly above — deliberately
# NOT `.` matching across arbitrary further lines, which would let an anchor
# "match" a Set pages of unrelated code away and defeat the point of asking.
# The same adjacency `build_site.py`'s `_anchor_is_structurally_wired` now
# requires — read that function's comment before touching either.
echo ""
echo "🔎 Checking the Explorer's hide filter is baked into the image, and wired to a live omit Set…"
ANCHOR_OK="true"
for layout in /opt/quartz/quartz.layout.ts; do
  if ! docker run --rm "$DEV_TEST_IMAGE" grep -Pzoq '//[ \t]*CQ4T-OMIT-ANCHOR:[^\n]*\n[ \t]*const[ \t]+omit[ \t]*=[ \t]*new[ \t]+Set' "$layout" 2>/dev/null; then
    fail "The Explorer's hide filter is missing or structurally detached from $layout in the image — hidden pages would be published"
    ANCHOR_OK="false"
  fi
done
[[ "$ANCHOR_OK" == "true" ]] && pass "The Explorer's hide filter is baked into the image and wired to a live omit Set"

# #334: the unused second copy of the scaffold is gone (it was 468 MB of
# image disk that nothing read), and Quartz is a one-commit clone.
if docker run --rm "$DEV_TEST_IMAGE" test -e /opt/quartz-site; then
  fail "The image still carries /opt/quartz-site, which nothing reads (#334)"
else
  pass "The image carries one copy of the website builder's scaffold (#334)"
fi
QUARTZ_COMMITS="$(docker run --rm "$DEV_TEST_IMAGE" git -C /opt/quartz rev-list --count HEAD 2>/dev/null || echo "?")"
if [[ "$QUARTZ_COMMITS" == "1" ]]; then
  pass "Quartz is cloned at depth 1: the tag's one commit (#334)"
else
  fail "Quartz carries ${QUARTZ_COMMITS} commits of history; the clone should be depth 1 (#334)"
fi

# -------------------- 4c. The Swift gate (#493) --------------------
# The Swift image is built from support/swift under the tag the launcher
# itself computes (preview.sh's toolchain_hash over that folder ONLY), so the
# build in section 5 finds it and compiles its planted blocks without
# building it again. Reused when it is already on this Mac, as the launcher
# would; --no-cache rebuilds it. Then every swift-gate/ fragment is compiled
# in it and run through the site's own WASI shim in Node
# (browser-checks/wasi_run.mjs): the library each compiled with, its output,
# its trap and Fatal-error line, the stdin echo, and the must-fail that the
# Fatal-error line is LOST without the shim's rights (spike G5, review S10).
# Skipped, saying why, when the image cannot be built (offline the first time).
eval "$(sed -n '/^toolchain_hash() {/,/^}/p' preview.sh)"
SWIFT_GATE_TAG="teaching-quartz-swift:src-$(toolchain_hash support/swift)"
SWIFT_GATE_DIR="$HOME/.plantoir-verify-swift-gate"
SWIFT_GATE_READY="false"
echo ""
echo "🦅 The Swift gate: ${SWIFT_GATE_TAG}…"
SWIFT_BUILD_STARTED=$(date +%s)
if [[ -z "$NO_CACHE" ]] && docker image inspect "$SWIFT_GATE_TAG" >/dev/null 2>&1; then
  SWIFT_GATE_READY="true"
  SWIFT_BUILT_HOW="already on this Mac"
elif docker buildx build --load $NO_CACHE --progress=plain -t "$SWIFT_GATE_TAG" support/swift >/tmp/verify_swift_image.log 2>&1; then
  SWIFT_GATE_READY="true"
  SWIFT_BUILT_HOW="built in $(( $(date +%s) - SWIFT_BUILD_STARTED )) s"
fi
if [[ "$SWIFT_GATE_READY" == "true" ]]; then
  SWIFT_IMAGE_SIZE="$(docker images --format '{{.Size}}' "$SWIFT_GATE_TAG" 2>/dev/null | head -1)"
  pass "the Swift image exists from support/swift ($SWIFT_BUILT_HOW, ${SWIFT_IMAGE_SIZE:-size unknown}) (#493)"
  # The one check of the trail's byte count against the build log BuildKit
  # really printed for this recipe (#635): only when it was built here. With
  # --no-cache both download steps ran, so it must be the pins' whole sum for
  # this Mac's architecture; otherwise it must be a sum the pins can make -
  # and either way both download steps' headers must have been found, so a
  # parser that finds none cannot pass by saying 0.
  if [[ "$SWIFT_BUILT_HOW" == built* ]]; then
    SWIFT_MARKER_LINE="$(cd scripts && PLANTOIR_CONTRACTS_DIR=../contracts python3 swift_blocks.py got-ready --outcome=built --course=VERIFY --section=1 --log=/tmp/verify_swift_image.log)"
    SWIFT_MARKER_CHECK="$(cd scripts && PLANTOIR_CONTRACTS_DIR=../contracts NO_CACHE="$NO_CACHE" python3 -c '
import json, os, sys, contracts, swift_blocks
line = sys.argv[1]
got = json.loads(line.split("PLANTOIR_SWIFT:", 1)[1])["downloadedBytes"]
with open("/tmp/verify_swift_image.log", encoding="utf-8", errors="replace") as log:
    found = swift_blocks.download_steps_in_log(log.read())
pins = {pin["pin"]: pin.get("bytes") or 0 for pin in contracts.section("toolchain", "swiftImage", "pins")}
arch = "arm64" if os.uname().machine in ("arm64", "aarch64") else "amd64"
steps = contracts.section("shared-rules", "codeRunnerBlocks", "swift", "mac", "downloadSteps")
sums = [0]
for step in steps:
    sums = sums + [already + sum(pins[name] for name in step["counts"][arch]) for already in sums]
whole = sums[-1]
if len(found) != len(steps):
    print("only %d of the %d download steps were found in the log, so 0 bytes would prove nothing" % (len(found), len(steps)))
elif os.environ.get("NO_CACHE"):
    print("ok" if got == whole else "%d, not the whole %d" % (got, whole))
else:
    print("ok" if got in sums else "%d, which no set of steps makes" % got)
' "$SWIFT_MARKER_LINE" 2>&1)"
    if [[ "$SWIFT_MARKER_CHECK" == "ok" ]]; then
      pass "the Swift image's real build log gives the trail its download size ($SWIFT_MARKER_LINE) (#635)"
    else
      fail "the Swift image's real build log does not give the trail a download size the pins make: $SWIFT_MARKER_CHECK (#635)"
    fi
  fi
  # The trim (ruling Q2) and the off-PATH wasm-opt (Phase 0 trap 1), as built.
  if docker run --rm "$SWIFT_GATE_TAG" sh -c 'test ! -e /opt/swift/usr/bin/lldb && test ! -e /opt/swift/usr/bin/sourcekit-lsp && test ! -e /opt/swift/usr/lib/swift_static && ! command -v wasm-opt >/dev/null && test -x /opt/binaryen/bin/wasm-opt && test -d /opt/swift-sdks/swift-6.4.0-RELEASE_wasm.artifactbundle' >/dev/null 2>&1; then
    pass "the Swift image is trimmed (no lldb, sourcekit or host libraries), its SDK is installed, and wasm-opt is off PATH (#493)"
  else
    fail "the Swift image is not trimmed as its recipe says, lacks its SDK, or has wasm-opt on PATH (#493)"
  fi
  rm -rf "$SWIFT_GATE_DIR"
  mkdir -p "$SWIFT_GATE_DIR/jobs" "$SWIFT_GATE_DIR/out" "$SWIFT_GATE_DIR/again/jobs" "$SWIFT_GATE_DIR/again/out"
  cp swift-gate/*.swift "$SWIFT_GATE_DIR/jobs/"
  cp swift-gate/01-greeting.swift swift-gate/05-arrays.swift "$SWIFT_GATE_DIR/again/jobs/"
  SWIFT_COMPILE_STARTED=$(date +%s)
  docker run --rm --network none --mount "$(bind_mount_argument "$SWIFT_GATE_DIR" "$SWIFT_GATE_DIR")" \
    "$SWIFT_GATE_TAG" python3 /opt/plantoir-swift/compile.py "$SWIFT_GATE_DIR/jobs" "$SWIFT_GATE_DIR/out" \
    >/tmp/verify_swift_compile.log 2>&1
  SWIFT_COMPILE_SECONDS=$(( $(date +%s) - SWIFT_COMPILE_STARTED ))
  # At most 5 minutes (#1095): a gate step that stalled once for 40 minutes,
  # with no processor time, now ends as a failure that says so. perl's alarm
  # ends node with SIGALRM, exit 142.
  swift_gate_status=0
  run_check perl -e 'alarm shift; exec @ARGV or exit 127' 300 node browser-checks/wasi_run.mjs swift-gate "$SWIFT_GATE_DIR/out" </dev/null >/tmp/verify_swift_gate.log 2>&1 || swift_gate_status=$?
  if [ "$swift_gate_status" -eq 142 ]; then
    fail "the Swift gate stopped answering for 5 minutes (#1095)"
    cat /tmp/verify_swift_compile.log /tmp/verify_swift_gate.log
  elif [ "$swift_gate_status" -eq 0 ]; then
    pass "the Swift gate: all $(ls swift-gate/*.swift | wc -l | tr -d ' ') fragments compiled in ${SWIFT_COMPILE_SECONDS} s with the library swift-gate/expected.json names, ran through the site's WASI shim as expected, traps kept their Fatal error line, input echoed after its prompt, and the G5 must-fail failed (browser-checks/wasi_run.mjs, #493)"
  else
    fail "the Swift gate: a fragment did not compile, chose the wrong library, printed the wrong thing or lost its Fatal error line (browser-checks/wasi_run.mjs, #493)"
    cat /tmp/verify_swift_compile.log /tmp/verify_swift_gate.log
  fi
  sed -n '/^| fragment/,/^| G5/p' /tmp/verify_swift_gate.log
  # The same code compiles to the same bytes in a second container (spike G4:
  # the object file's path is fixed per key).
  docker run --rm --network none --mount "$(bind_mount_argument "$SWIFT_GATE_DIR" "$SWIFT_GATE_DIR")" \
    "$SWIFT_GATE_TAG" python3 /opt/plantoir-swift/compile.py "$SWIFT_GATE_DIR/again/jobs" "$SWIFT_GATE_DIR/again/out" \
    >/tmp/verify_swift_again.log 2>&1
  if cmp -s "$SWIFT_GATE_DIR/out/01-greeting.wasm" "$SWIFT_GATE_DIR/again/out/01-greeting.wasm" \
     && cmp -s "$SWIFT_GATE_DIR/out/05-arrays.wasm" "$SWIFT_GATE_DIR/again/out/05-arrays.wasm"; then
    pass "the Swift image compiles the same code to the same bytes in a second run (spike G4, #493)"
  else
    fail "the Swift image compiled the same code to different bytes in a second run (spike G4, #493)"
  fi
  rm -rf "$SWIFT_GATE_DIR"
else
  RESULTS+=("⏭️  SKIPPED  the Swift gate (#493): the Swift image could not be built - the first build needs the internet (/tmp/verify_swift_image.log)")
  echo "⏭️  SKIPPED  the Swift gate: the Swift image could not be built (see /tmp/verify_swift_image.log)"
fi

# -------------------- 5. Drive the real launcher against the image --------------------
echo ""
echo "🧹 Removing existing '$CONTAINER_NAME' container so the launcher recreates it"
echo "   from ${DEV_TEST_IMAGE}…"
claim_container "$CONTAINER_NAME"

# ---- #209: How I Teach pages, planted for the build below ----
# Three pages, each carrying its own sentinel phrase so the check after the
# build can look for the WORDS anywhere in the site (pages, contentIndex.json,
# the sitemap, the RSS feed) rather than for a file name — the section's page
# is spelled in capitals, whose web address a case-sensitive name check would
# miss (#209 plan review, item 9). The course's settings are made to LIST the
# two reserved pages, the way a course whose page predates the rule does, so
# the preflight drop runs for real.
#
# They are put back by an EXIT trap, not only at the end of 6h: the fixture is
# the developer's own git-ignored course, and a run stopped between here and
# the check (^C, HUP, a hard exit) must not leave three pages and an edited
# configuration for the next run to start from (#209 implementation review,
# item 4). The build's preflight also rewrites course_config.backup.json, so
# that is kept and put back too — or removed if there was none.
HIT_COURSE="courses/EXC2O"
HIT_CONFIG_BACKUP="$(mktemp -t cq4t-hit-config)"
HIT_CONFIG_BACKUP_BACKUP="$(mktemp -t cq4t-hit-config-backup)"
cp "$HIT_COURSE/course_config.json" "$HIT_CONFIG_BACKUP"
HIT_HAD_CONFIG_BACKUP="no"
if [[ -f "$HIT_COURSE/course_config.backup.json" ]]; then
  cp "$HIT_COURSE/course_config.backup.json" "$HIT_CONFIG_BACKUP_BACKUP"
  HIT_HAD_CONFIG_BACKUP="yes"
fi
restore_hit_fixture() {
  [[ -n "${HIT_CONFIG_BACKUP:-}" && -f "$HIT_CONFIG_BACKUP" ]] || return 0
  rm -f "$HIT_COURSE/How I Teach.md" "$HIT_COURSE/section1/HOW I TEACH.md" "$HIT_COURSE/How I Teach 1.md"
  rm -f "$HIT_COURSE/section1/index (kept by Undo).md" "$HIT_COURSE/Discussions/Plantoir Verify (kept by Undo) 2.md"
  rm -rf "$HIT_COURSE/Plantoir Verify (kept by Undo)" "$HIT_COURSE/section1/Plantoir Verify (kept by Undo) 2" \
         "$HIT_COURSE/Discussions/Plantoir Verify (kept by Undo)"
  rm -f "$HIT_COURSE/Plain Long Page.md"
  rm -f "$HIT_COURSE/Discussions/Marker Fixture Long.md" "$HIT_COURSE/Discussions/Marker Fixture Word.md"
  # Only a Discussions/Tasks this run made: it carries the marker file.
  # The marker proves this run made the folder, so the whole folder goes,
  # a stray .DS_Store included (the #515 fix review): removing the files one
  # by one and then rmdir left it behind, unmarked, when anything else was in it.
  if [[ -f "$HIT_COURSE/Discussions/Tasks/.plantoir-verify-fixture" ]]; then
    rm -rf "$HIT_COURSE/Discussions/Tasks"
  fi
  rm -f "$HIT_COURSE/Printable Fixture.md" "$HIT_COURSE/Printable Not Opted.md" \
        "$HIT_COURSE/Printable PDF Fixture.md" "$HIT_COURSE/Printable Bad PDF.md" \
        "$HIT_COURSE/Printable Too Tall.md" "$HIT_COURSE/Printable Folded.md" \
        "$HIT_COURSE/Printable Listed.md" \
        "$HIT_COURSE/Figures Fixture.md" "$HIT_COURSE/Figures Hidden.md" \
        "$HIT_COURSE/Figures Math Heading.md" "$HIT_COURSE/Figures Exports Heading.md" \
        "$HIT_COURSE/Plots Fixture.md" "$HIT_COURSE/Plots Hidden.md" "$HIT_COURSE/Printable Plot.md" \
        "$HIT_COURSE/Printable Open Plot.md" "$HIT_COURSE/Plain Open Plot.md" \
        "$HIT_COURSE/Printable Diagram.md" "$HIT_COURSE/Printable Graph.md" \
        "$HIT_COURSE/Printable Sketch.md" "$HIT_COURSE/Printable Sketch No Picture.md" \
        "$HIT_COURSE/Investigations/GeoGebra Fixture.md" "$HIT_COURSE/Investigations/GeoGebra Fixture Lines.ggb" \
        "$HIT_COURSE/Investigations/GeoGebra Missing.md" "$HIT_COURSE/Investigations/GeoGebra Hidden.md" \
        "$HIT_COURSE/Discussions/GeoGebra Second.md" "$HIT_COURSE/Discussions/GeoGebra Same Fence.md" \
        "$HIT_COURSE/Discussions/GeoGebra Pasted.md" \
        "$HIT_COURSE/Discussions/GeoGebra Fixture Lines.ggb" "$HIT_COURSE/Investigations/Quiz GeoGebra.md" \
        ${GEOGEBRA_SEED_KEY:+"$GEOGEBRA_CACHE_DIR/$GEOGEBRA_SEED_KEY.ggb" "$GEOGEBRA_CACHE_DIR/$GEOGEBRA_SEED_KEY.json"} \
        "$HIT_COURSE/Runner Fixture.md" "$HIT_COURSE/Runner Not Opted.md" "$HIT_COURSE/Runner Plain Twin.md" \
        "$HIT_COURSE/Runner Playground.md" "$HIT_COURSE/Runner Hidden.md" "$HIT_COURSE/Runner Autorun.md" \
        "$HIT_COURSE/Anchor Fixture.md" "$HIT_COURSE/Picture Fixture.md" \
        "$HIT_COURSE/Media Widths Fixture.md" "$HIT_COURSE/Media/plantoir-widths-clip.mp4" \
        "$HIT_COURSE/Discussions/Runner Printable.md" "$HIT_COURSE/Discussions/Print Fallback Fixture.md" \
        "$HIT_COURSE/Swift Playground.md" "$HIT_COURSE/Swift Hidden.md" "$HIT_COURSE/Plain Code Fixture.md" \
        "$HIT_COURSE/Live Plain Link.md" "$HIT_COURSE/Live Framed.md" "$HIT_COURSE/Live Autorun.md" "$HIT_COURSE/Live Box.md" \
        "$HIT_COURSE/Discussions/Overall Backlinks Fixture.md" "$HIT_COURSE/Discussions/Overall Backlinks Specific.md" \
        "$HIT_COURSE/Curriculum/Z1. Planted 100% Overall.md" "$HIT_COURSE/Curriculum/Z1.1.md" \
        "$HIT_COURSE/Quiz Fixture.md" "$HIT_COURSE/Quiz CRLF.md" "$HIT_COURSE/Quiz Lookalikes.md" \
        "$HIT_COURSE/Quiz Printable.md" "$HIT_COURSE/Quiz Key.md" "$HIT_COURSE/Quiz Solutions.md" "$HIT_COURSE/Quiz Hidden.md" "$HIT_COURSE/Quiz Source.md" \
        "$HIT_COURSE/Quiz Host.md" "$HIT_COURSE/Quiz Playground.md" "$HIT_COURSE/Media/plantoir-quiz-choice.png" \
        "$HIT_COURSE/Quiz Code Shown.md" "$HIT_COURSE/Quiz Summary.md" "$HIT_COURSE/Quiz Twice.md" \
        "$HIT_COURSE/Quiz One Blank.md" "$HIT_COURSE/Quiz Read Differently.md" "$HIT_COURSE/Quiz Wrapped Blank.md" \
        "$HIT_COURSE/Task Fixture.md" "$HIT_COURSE/Task CRLF.md" "$HIT_COURSE/Task Host.md" \
        "$HIT_COURSE/Task Twin A.md" "$HIT_COURSE/Task Twin B.md" "$HIT_COURSE/Task Printable.md" \
        "$HIT_COURSE/Task Raw Box.md" "$HIT_COURSE/Task Loose.md" "$HIT_COURSE/Progress Fixture.md" \
        "$HIT_COURSE/Discussions/Coverage Tab Hidden.md" \
        "$HIT_COURSE/Wrap Fixture.md" "$HIT_COURSE/Wrap Plain Twin.md" \
        "$HIT_COURSE/Media/plantoir-print-fixture & key.pdf" \
        "$HIT_COURSE/Media/plantoir-hazard-tall.png" "$HIT_COURSE/Media/plantoir-hazard-wide.png" \
        "$HIT_COURSE/Media/plantoir-hazard-viewbox.svg"
  python3 browser-checks/lib/plant_enlarger.py remove "$HIT_COURSE" || true
  if [[ -n "${PROGRESS_CLASS_BACKUP:-}" && -f "$PROGRESS_CLASS_BACKUP" ]]; then
    cp "$PROGRESS_CLASS_BACKUP" "$HIT_COURSE/section1/All Classes/Unit 1, Day 2.md"
    rm -f "$PROGRESS_CLASS_BACKUP"
  fi
  # #596: what the page-authoring skill's examples planted, by the list they left.
  if [[ -f /tmp/verify_authoring_planted.txt ]]; then
    while IFS= read -r planted; do
      [[ -n "$planted" ]] && rm -f "$HIT_COURSE/$planted"
    done < /tmp/verify_authoring_planted.txt
    rm -f /tmp/verify_authoring_planted.txt
  fi
  cp "$HIT_CONFIG_BACKUP" "$HIT_COURSE/course_config.json"
  if [[ "$HIT_HAD_CONFIG_BACKUP" == "yes" ]]; then
    cp "$HIT_CONFIG_BACKUP_BACKUP" "$HIT_COURSE/course_config.backup.json"
  else
    rm -f "$HIT_COURSE/course_config.backup.json"
  fi
  rm -f "$HIT_CONFIG_BACKUP" "$HIT_CONFIG_BACKUP_BACKUP"
}
# The page server the browser checks below share (#906): ended by the EXIT
# trap as well as after the last check that uses it, so a run stopped part way
# leaves no python3 -m http.server behind. The pid is cleared once it has been
# ended, so the trap never signals a number another process may have taken.
PRINT_SERVER_PID=""
# The same, for the copy of the site with a broken Printable Listed (#1070).
LISTED_SERVER_PID=""
end_print_server() {
  if [[ -n "$LISTED_SERVER_PID" ]]; then
    kill "$LISTED_SERVER_PID" 2>/dev/null || true
    LISTED_SERVER_PID=""
  fi
  if [[ -n "$PRINT_SERVER_PID" ]]; then
    kill "$PRINT_SERVER_PID" 2>/dev/null || true
    PRINT_SERVER_PID=""
  fi
}
trap 'end_print_server; remove_own_containers; restore_hit_fixture; release_verify_lock' EXIT
printf 'I teach by plantoir-hit-sentinel-course-7f3a.\n' > "$HIT_COURSE/How I Teach.md"
printf 'I teach by plantoir-hit-sentinel-section-7f3a.\n' > "$HIT_COURSE/section1/HOW I TEACH.md"
printf 'A look-alike page: plantoir-hit-sentinel-lookalike-7f3a.\n' > "$HIT_COURSE/How I Teach 1.md"
# #1068, ruling 211.11: two copies kept by Undo, one at the top of the section
# and one inside a shared folder, looked for by their words with the same check.
printf 'Half-typed: plantoir-kept-sentinel-section-7f3a.\n' > "$HIT_COURSE/section1/index (kept by Undo).md"
printf 'Half-typed: plantoir-kept-sentinel-folder-7f3a.\n' > "$HIT_COURSE/Discussions/Plantoir Verify (kept by Undo) 2.md"
# Ruling 218.1: three FOLDERS kept by Undo, at the top of the course (listed in
# its settings), at the top of the section and inside a shared folder, each with
# an ordinary page in it.
for kept_folder in "Plantoir Verify (kept by Undo)" "section1/Plantoir Verify (kept by Undo) 2" \
                   "Discussions/Plantoir Verify (kept by Undo)"; do
  mkdir -p "$HIT_COURSE/$kept_folder"
  printf 'An old page: plantoir-kept-sentinel-inside-7f3a.\n' > "$HIT_COURSE/$kept_folder/Plantoir Verify Old Page.md"
done
python3 - "$HIT_COURSE/course_config.json" <<'PY'
import json, sys
path = sys.argv[1]
config = json.load(open(path, encoding="utf-8"))
config.setdefault("shared_files", []).append("How I Teach.md")
config.setdefault("per_section_files", []).append("HOW I TEACH.md")
config.setdefault("shared_folders", []).append("Plantoir Verify (kept by Undo)")
json.dump(config, open(path, "w", encoding="utf-8"), indent=2, ensure_ascii=False)
PY

# ---- #454: printable pages, planted for the same build ----
# A worksheet with one callout per answerCallouts shape, a numbered list, a
# hint, a self-check, an answer left open, maths, a diagram, code, a figure
# and a Curriculum connection between two questions, as the skeleton templates
# write one (#498: never printed); the SAME page without `printable:` (it must come out with no print
# markup at all); a page with its own PDF (a name with `&` and a space, so the
# web address is Quartz's slug and not a guess); and a page whose PDF is not
# there. Removed by restore_hit_fixture with the pages above.
cat > "$HIT_COURSE/Printable Fixture.md" <<'PRINTFIXTURE'
---
title: Printable Fixture
printable: true
tags:
  - reference
---
A worksheet planted by verify.sh (plantoir-print-sentinel-7f3a). Try each question before you open its answer.

## Question 1

Simplify $(x + 3)(x - 2)$.[^1]

> [!success]- Answer 1
> $x^2 + x - 6$

## Question 2

Factor $x^2 - 9$ completely.

> [!SOLUTION]-
> $(x - 3)(x + 3)$, a difference of squares.

%%curriculum-start%%
## Curriculum connection

%%
The skeleton templates' note to the teacher.
%%

![[B1.1]]

### Where it leads

Linked on purpose (plantoir-curriculum-sentinel-7f3a).
%%curriculum-end%%

## Practice

1. Expand $(2x + 1)^2$.
   > [!check]-
   >
   > $4x^2 + 4x + 1$
2. Expand $(x - 5)^2$.
3. Expand $(x + 4)(x - 4)$.
   > [!success]-
   >
   > $x^2 - 16$

> [!tip]- Need a hint? (click to expand)
> A difference of squares $a^2 - b^2$ factors as $(a - b)(a + b)$.

> [!question]- Self-check: which expansions gave a perfect square?
> Questions 1 and 2 of the practice list.

> [!success] Worked example (left open on purpose)
> $(x + 1)^2 = x^2 + 2x + 1$

> [!note]- Solution & Visual Check (click to expand)
> The parabola $y = x^2 - 9$ crosses the axis at $x = \pm 3$.

$$
x = \frac{-b \pm \sqrt{b^2 - 4ac}}{2a}
$$

```mermaid
flowchart LR
  A[Expand] --> B[Collect like terms] --> C[Factor]
```

```python
def area(width, height):
    return width * height
```

<figure class="pl-figure pl-test"><svg viewBox="0 0 200 100" width="400" height="200" xmlns="http://www.w3.org/2000/svg"><rect x="10" y="10" width="180" height="80" fill="none" stroke="black"/><text x="100" y="55" text-anchor="middle">plantoir figure</text></svg><figcaption>A figure an engine would draw.</figcaption></figure>

Before the drawn figures (plantoir-before-figures).

```tikz
% alt: A right triangle with legs 3 and 4
\begin{document}
\begin{tikzpicture}
\draw[thick] (0,0) -- (4,0) node[midway, below]{$4$} -- (4,3) node[midway, right]{$3$} -- cycle;
\end{tikzpicture}
\end{document}
```

```functionplot
---
bounds: [-4, 4, -2, 8]
alt: The parabola y = x^2
---
y = x^2
```

```tikz
% alt: A ladder 24 cm tall, taller than either paper (E1 review B1)
\begin{document}
\begin{tikzpicture}
\draw[thick] (0,0) -- (0,24) (1,0) -- (1,24);
\foreach \y in {1,...,23} \draw (0,\y) -- (1,\y) node[right]{\y};
\end{tikzpicture}
\end{document}
```

```plot
type: histogram
title: plantoir-plot-title
xLabel: plantoir-plot-foot
yLabel: Students
interval: 10
---
12, 15, 15, 17, 18, 20, 22, 25, 28, 31, 52
```

After the drawn figures (plantoir-after-figures).

## Question 3

Name each part of the expansion of $(x + 3)^2$ (plantoir-qstem-3).

1. The first term.
   > [!answer]-
   >
   > $x^2$ (plantoir-ans-3a)
2. The last term.
   > [!answer]-
   >
   > $9$ (plantoir-ans-3b)
3. The middle term.

> [!question] Question 4
> Explain why a difference of squares has no middle term (plantoir-qstem-4).

> [!example] A perfect square
> $(x + 3)^2 = x^2 + 6x + 9$ (plantoir-example-sentinel-7f3a).

## Question 5

Read the program below and say what it counts to (plantoir-qstem-5).

```python
n = 1  # CODE-001
n = 2  # CODE-002
n = 3  # CODE-003
n = 4  # CODE-004
n = 5  # CODE-005
n = 6  # CODE-006
n = 7  # CODE-007
n = 8  # CODE-008
n = 9  # CODE-009
n = 10  # CODE-010
n = 11  # CODE-011
n = 12  # CODE-012
n = 13  # CODE-013
n = 14  # CODE-014
n = 15  # CODE-015
n = 16  # CODE-016
n = 17  # CODE-017
n = 18  # CODE-018
n = 19  # CODE-019
n = 20  # CODE-020
n = 21  # CODE-021
n = 22  # CODE-022
n = 23  # CODE-023
n = 24  # CODE-024
n = 25  # CODE-025
n = 26  # CODE-026
n = 27  # CODE-027
n = 28  # CODE-028
n = 29  # CODE-029
n = 30  # CODE-030
n = 31  # CODE-031
n = 32  # CODE-032
n = 33  # CODE-033
n = 34  # CODE-034
n = 35  # CODE-035
n = 36  # CODE-036
n = 37  # CODE-037
n = 38  # CODE-038
n = 39  # CODE-039
n = 40  # CODE-040
n = 41  # CODE-041
n = 42  # CODE-042
n = 43  # CODE-043
n = 44  # CODE-044
n = 45  # CODE-045
n = 46  # CODE-046
n = 47  # CODE-047
n = 48  # CODE-048
n = 49  # CODE-049
n = 50  # CODE-050
n = 51  # CODE-051
n = 52  # CODE-052
n = 53  # CODE-053
n = 54  # CODE-054
n = 55  # CODE-055
n = 56  # CODE-056
n = 57  # CODE-057 and a comment long enough to wrap onto a second line on letter paper in portrait (plantoir-wrap-sentinel)
n = 58  # CODE-058
n = 59  # CODE-059
n = 60  # CODE-060
n = 61  # CODE-061
n = 62  # CODE-062
n = 63  # CODE-063
n = 64  # CODE-064
n = 65  # CODE-065
n = 66  # CODE-066
n = 67  # CODE-067
n = 68  # CODE-068
n = 69  # CODE-069
n = 70  # CODE-070
n = 71  # CODE-071
n = 72  # CODE-072
n = 73  # CODE-073
n = 74  # CODE-074
n = 75  # CODE-075
n = 76  # CODE-076
n = 77  # CODE-077
n = 78  # CODE-078
n = 79  # CODE-079
n = 80  # CODE-080
n = 81  # CODE-081
n = 82  # CODE-082
n = 83  # CODE-083
n = 84  # CODE-084
n = 85  # CODE-085
n = 86  # CODE-086
n = 87  # CODE-087
n = 88  # CODE-088
n = 89  # CODE-089
n = 90  # CODE-090
n = 91  # CODE-091
n = 92  # CODE-092
n = 93  # CODE-093
n = 94  # CODE-094
n = 95  # CODE-095
n = 96  # CODE-096
n = 97  # CODE-097
n = 98  # CODE-098
n = 99  # CODE-099
n = 100  # CODE-100
n = 101  # CODE-101
n = 102  # CODE-102
n = 103  # CODE-103
n = 104  # CODE-104
n = 105  # CODE-105
n = 106  # CODE-106
n = 107  # CODE-107
n = 108  # CODE-108
n = 109  # CODE-109
n = 110  # CODE-110
```

And a line too long for the paper, which wraps (plantoir-wrap-7f3a):

```python
print("WRAP-7f3a: a line of code much longer than a printed page is wide, in portrait or in landscape, so that it wraps onto a second row and then onto a third, whichever way the paper is turned")
```

> [!SOLUTION]-
>
> It counts to 110 (plantoir-ans-5), and its output looks like this (plantoir-before-answer-picture):
>
> ![[plantoir-hazard-wide.png]]
>
> The picture is above (plantoir-after-answer-picture).

Before the picture (plantoir-before-tall).

![[plantoir-hazard-tall.png]]

After the picture (plantoir-after-tall). Before the drawing (plantoir-before-viewbox).

![[plantoir-hazard-viewbox.svg]]

After the drawing (plantoir-after-viewbox). Before the diagram (plantoir-before-mermaid).

```mermaid
flowchart TD
  N1[MM-01] --> N2[MM-02]
  N2[MM-02] --> N3[MM-03]
  N3[MM-03] --> N4[MM-04]
  N4[MM-04] --> N5[MM-05]
  N5[MM-05] --> N6[MM-06]
  N6[MM-06] --> N7[MM-07]
  N7[MM-07] --> N8[MM-08]
  N8[MM-08] --> N9[MM-09]
  N9[MM-09] --> N10[MM-10]
  N10[MM-10] --> N11[MM-11]
  N11[MM-11] --> N12[MM-12]
  N12[MM-12] --> N13[MM-13]
  N13[MM-13] --> N14[MM-14]
  N14[MM-14] --> N15[MM-15]
  N15[MM-15] --> N16[MM-16]
  N16[MM-16] --> N17[MM-17]
  N17[MM-17] --> N18[MM-18]
  N18[MM-18] --> N19[MM-19]
  N19[MM-19] --> N20[MM-20]
  N20[MM-20] --> N21[MM-21]
  N21[MM-21] --> N22[MM-22]
  N22[MM-22] --> N23[MM-23]
  N23[MM-23] --> N24[MM-24]
  N24[MM-24] --> N25[MM-25]
  N25[MM-25] --> N26[MM-26]
  N26[MM-26] --> N27[MM-27]
  N27[MM-27] --> N28[MM-28]
  N28[MM-28] --> N29[MM-29]
  N29[MM-29] --> N30[MM-30]
```

After the diagram (plantoir-after-mermaid). Before the formulas (plantoir-before-katex).

$$
\begin{aligned}
y_{1} &= 1x + 1 \\
y_{2} &= 2x + 2 \\
y_{3} &= 3x + 3 \\
y_{4} &= 4x + 4 \\
y_{5} &= 5x + 5 \\
y_{6} &= 6x + 6 \\
y_{7} &= 7x + 7 \\
y_{8} &= 8x + 8 \\
y_{9} &= 9x + 9 \\
y_{10} &= 10x + 10 \\
y_{11} &= 11x + 11 \\
y_{12} &= 12x + 12 \\
y_{13} &= 13x + 13 \\
y_{14} &= 14x + 14 \\
y_{15} &= 15x + 15 \\
y_{16} &= 16x + 16 \\
y_{17} &= 17x + 17 \\
y_{18} &= 18x + 18 \\
y_{19} &= 19x + 19 \\
y_{20} &= 20x + 20
\end{aligned}
$$

After the formulas (plantoir-after-katex). Before the table (plantoir-before-table).

| Row | Square |
|---|---|
| TROW-01 | 1 |
| TROW-02 | 4 |
| TROW-03 | 9 |
| TROW-04 | 16 |
| TROW-05 | 25 |
| TROW-06 | 36 |
| TROW-07 | 49 |
| TROW-08 | 64 |
| TROW-09 | 81 |
| TROW-10 | 100 |
| TROW-11 | 121 |
| TROW-12 | 144 |
| TROW-13 | 169 |
| TROW-14 | 196 |
| TROW-15 | 225 |
| TROW-16 | 256 |
| TROW-17 | 289 |
| TROW-18 | 324 |
| TROW-19 | 361 |
| TROW-20 | 400 |
| TROW-21 | 441 |
| TROW-22 | 484 |
| TROW-23 | 529 |
| TROW-24 | 576 |
| TROW-25 | 625 |
| TROW-26 | 676 |
| TROW-27 | 729 |
| TROW-28 | 784 |
| TROW-29 | 841 |
| TROW-30 | 900 |
| TROW-31 | 961 |
| TROW-32 | 1024 |
| TROW-33 | 1089 |
| TROW-34 | 1156 |
| TROW-35 | 1225 |
| TROW-36 | 1296 |
| TROW-37 | 1369 |
| TROW-38 | 1444 |
| TROW-39 | 1521 |
| TROW-40 | 1600 |

After the table (plantoir-after-table). Before the wide formula (plantoir-before-wide).

$$
y = a_{1} + a_{2} + a_{3} + a_{4} + a_{5} + a_{6} + a_{7} + a_{8} + a_{9} + a_{10} + a_{11} + a_{12} + a_{13} + a_{14} + a_{15} + a_{16} + a_{17} + a_{18} + a_{19} + a_{20} + a_{21} + a_{22} + a_{23} + a_{24} + a_{25} + a_{26} + a_{27} + a_{28} + a_{29} + a_{30} + a_{31} + a_{32} + a_{33} + a_{34} + a_{35} + a_{36} + a_{37} + a_{38} + a_{39} + a_{40} + a_{41} + a_{42} + a_{43} + a_{44} + a_{45} + a_{46} + a_{47} + a_{48} + a_{49} + a_{50} + a_{51} + a_{52} + a_{53} + a_{54} + a_{55} + a_{56} + a_{57} + a_{58} + a_{59} + \text{plantoirwideend}
$$

After the wide formula (plantoir-after-wide). Before the scaled formula (plantoir-before-scaled).

$$
y = a_{1}x^{1} + a_{2}x^{2} + a_{3}x^{3} + a_{4}x^{4} + a_{5}x^{5} + a_{6}x^{6} + a_{7}x^{7} + a_{8}x^{8} + a_{9}x^{9} + a_{10}x^{10} + a_{11}x^{11} + a_{12}x^{12} + a_{13}x^{13} + \text{plantoirscaledend}
$$

After the scaled formula (plantoir-after-scaled). Before the timetable (plantoir-before-timetable).

| Period | Day 1 | Day 2 | Day 3 | Day 4 | Day 5 | Day 6 | Day 7 | Day 8 | Day 9 | Day 10 | Day 11 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Math | Math | Math | Math | Math | Math | Math | Math | Math | Math | CELLEND1 |
| 2 | Science | Science | Science | Science | Science | Science | Science | Science | Science | Science | CELLEND2 |

After the timetable (plantoir-after-timetable).

## Curriculum connections

![[B1.2]]

Last on the page, as the templates put it (plantoir-curriculum-sentinel-7f3a).

[^1]: Multiply each term (plantoir-footnote-sentinel-7f3a).
PRINTFIXTURE
# #1070: a worksheet whose ONLY Curriculum connection is folded into a box, so
# nothing but the box itself can take it off paper.
cat > "$HIT_COURSE/Printable Folded.md" <<'FOLDEDFIXTURE'
---
title: Printable Folded
printable: true
---
## Question 1

Before the box (plantoir-before-box).

%%curriculum-start%%
> [!INFO]- Curriculum connection
>
> ![[B1.3]]
>
> Folded into a box (plantoir-curriculum-sentinel-7f3a).
%%curriculum-end%%

After the box, with no heading between (plantoir-after-box).
FOLDEDFIXTURE
# #1070, ruling 234.3: connections listed in full, each ended by the mark
# Plantoir writes, with the teacher's own words after it: a sentence and a
# smaller heading after the first, a list straight under the second. The
# expectation stands straight above the mark, as listing in full writes it.
cat > "$HIT_COURSE/Printable Listed.md" <<'LISTEDFIXTURE'
---
title: Printable Listed
printable: true
---
## Question 1

Before the connections (plantoir-listed-before).

## Curriculum connection

![[B1.3]]
%%curriculum-end%%

Bring a sample of tap water from home on Friday (plantoir-listed-sentence).

### Where this leads

We come back to this on the trip to the creek in May (plantoir-listed-smaller-heading).

## Curriculum connections

![[B1.2]]
%%curriculum-end%%
- Goggles (plantoir-listed-goggles)
- A sample of tap water (plantoir-listed-tap-water)
LISTEDFIXTURE
sed -e '/^printable: true$/d' -e 's/^title: Printable Fixture$/title: Printable Not Opted/' \
    -e 's/plantoir-print-sentinel-7f3a/plantoir-notopted-sentinel-7f3a/' \
    "$HIT_COURSE/Printable Fixture.md" > "$HIT_COURSE/Printable Not Opted.md"
# #501: a long page that is NOT printable, for ⌘P (browser-checks/
# print_plain_page.mjs): 40 paragraphs, each starting with its own sentinel,
# under headings and with lists, long enough to run under the folder list
# that used to be drawn over the article on paper.
{
  printf -- '---\ntitle: Plain Long Page\n---\n'
  for number in $(seq 0 39); do
    para="$(printf 'plantoir-plain-para-%02d' "$number")"
    # One plot, for the paper check (#1093): its title and the label at its foot
    # are the two words print_plain_page.mjs looks for.
    (( number == 5 )) && printf '\n```plot\ntype: histogram\ntitle: plantoir-plot-title\nxLabel: plantoir-plot-foot\nyLabel: Students\ninterval: 10\n---\n12, 15, 15, 17, 18, 20, 22, 25, 28, 31, 52\n```\n'
    (( number % 10 == 0 )) && printf '\n## Part %d\n' $(( number / 10 + 1 ))
    if (( number % 10 == 8 )); then
      printf '\n- %s a list item about the slope of a line\n' "$para"
    else
      printf '\n%s The class works out the slope of a line through two given points, then checks it against a graph drawn on the board and writes down what the number means.\n' "$para"
    fi
  done
} > "$HIT_COURSE/Plain Long Page.md"
# #515: the sidebar's page dot (browser-checks/sidebar_page_marker.mjs). A
# page inside Discussions whose title wraps in the sidebar at a laptop's width,
# and a folder inside Discussions with a page of its own, so a folder row sits
# among page rows. The folder is called Tasks because the sidebar gives a
# chevron to a folder whose NAME is in `expandable`, at any depth, and Tasks
# already is: adding a new name to `expandable` instead would change every
# page's HTML (Explorer.tsx writes the list into data-expandable), and the
# #485 check in 6c compares a page from this build with one built after the
# plants are gone. It has its own index.md so its sidebar name is its title
# whichever way Quartz reads a folder's name, and a marker file, so
# restore_hit_fixture removes only a folder this run made: a Discussions/Tasks
# that is already there is the developer's, and is neither written into nor
# deleted (the check then fails, saying the folder is not its fixture). A third
# page's title starts with a word too wide for the sidebar, so the dot is
# checked level with a first line that is not the title's first word's alone.
# Removed by restore_hit_fixture.
printf -- '---\ntitle: Marker Fixture Page With A Title Long Enough To Wrap Onto A Second Line\n---\nA page planted by verify.sh for the sidebar check (plantoir-marker-sentinel-7f3a).\n' \
  > "$HIT_COURSE/Discussions/Marker Fixture Long.md"
printf -- '---\ntitle: Electroencephalographicallycounterrevolutionarily debate\n---\nA page planted by verify.sh for the sidebar check.\n' \
  > "$HIT_COURSE/Discussions/Marker Fixture Word.md"
if [[ -e "$HIT_COURSE/Discussions/Tasks" ]]; then
  fail "the course already has a Discussions/Tasks folder, so the sidebar check's fixture was not planted there (#515): move it aside and run again"
else
  mkdir "$HIT_COURSE/Discussions/Tasks"
  printf 'Planted by verify.sh (#515); restore_hit_fixture removes this folder only while this file is in it.\n' \
    > "$HIT_COURSE/Discussions/Tasks/.plantoir-verify-fixture"
  printf -- '---\ntitle: Tasks\n---\nA folder planted by verify.sh for the sidebar check.\n' \
    > "$HIT_COURSE/Discussions/Tasks/index.md"
  printf -- '---\ntitle: Marker Fixture Inner Page\n---\nA page inside the planted folder.\n' \
    > "$HIT_COURSE/Discussions/Tasks/Marker Fixture Inner Page.md"
fi
mkdir -p "$HIT_COURSE/Media"
# Pictures for the worksheet's hazards (#499): a tall portrait one that must be
# scaled onto a page, a wide one inside a folded answer, and an SVG with only a
# viewBox. Drawn with the standard library alone (no Pillow on the Mac).
python3 - "$HIT_COURSE/Media" <<'PY'
import struct, sys, zlib
def png(path, width, height):
    rows = b"".join(b"\x00" + bytes((40 + (y * 7) % 180, 90, 160)) * width for y in range(height))
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xffffffff)
    with open(path, "wb") as out:
        out.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
                  + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))
png(sys.argv[1] + "/plantoir-hazard-tall.png", 400, 1800)
png(sys.argv[1] + "/plantoir-hazard-wide.png", 900, 300)
open(sys.argv[1] + "/plantoir-hazard-viewbox.svg", "w").write(
    '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 400"><rect x="5" y="5" width="90" height="390" fill="none" stroke="black"/></svg>\n')
PY
python3 - "$HIT_COURSE/Media/plantoir-print-fixture & key.pdf" <<'PY'
import sys
pdf = (b"%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n"
       b"2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n"
       b"3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 612 792]>>endobj\n"
       b"trailer<</Root 1 0 R>>\n%EOF\n")
open(sys.argv[1], "wb").write(pdf)
PY
printf -- '---\nprintable: true\nprintPdf: "[[plantoir-print-fixture & key.pdf]]"\n---\nA page that hands out its own PDF (plantoir-printpdf-sentinel-7f3a).\n\n> [!success]- Answer 1\n>\n> Off the worksheet.\n' \
  > "$HIT_COURSE/Printable PDF Fixture.md"
printf -- '---\nprintable: true\nprintPdf: missing-7f3a.pdf\n---\nA page whose PDF is not there (plantoir-badpdf-sentinel-7f3a).\n' \
  > "$HIT_COURSE/Printable Bad PDF.md"
# A page that cannot print whole (#499 fix review B1): a displayed formula of
# 60 lines and a table row of 90, each taller than a page and unsplittable
# without losing lines. The handout must REFUSE it, in every paper - a guard
# that skips split pieces printed both half-missing and called them complete.
python3 - "$HIT_COURSE/Printable Too Tall.md" <<'PY'
import sys
formula = " \\\\\n".join(f"y_{{{i}}} &= {i}x + {i}" for i in range(1, 61))
cell = "<br>".join(f"TALLROW-{i:02d}" for i in range(1, 91))
open(sys.argv[1], "w").write("---\nprintable: true\n---\nBefore the tall formula (plantoir-toolong-sentinel-7f3a).\n\n$$\n\\begin{aligned}\n"
    + formula + "\n\\end{aligned}\n$$\n\n| Row | Lines |\n|---|---|\n| 1 | " + cell + " |\n\n> [!answer]-\n>\n> Never printed.\n")
PY

# #609: Picture Fixture - three of the pictures above, each well below the
# window when the page opens, the first out of view again by the time the
# next is reached (browser-checks/picture_heights.mjs). One is sized the way
# a teacher's `![[x.png|600]]` writes it, one bare. Since #612 the build
# writes both PNGs' real width and height (600 x 200 and 400 x 1800), which
# gives them a size even off screen - so the third, the viewBox-only SVG, is
# one the build deliberately CANNOT size (sizing a bare viewBox-only SVG
# would shrink it), and it alone keeps #609's rule provable. No fixture had
# a picture far below the fold, and Plain Long Page is #501's, so it is left
# alone. Removed by restore_hit_fixture.
python3 - "$HIT_COURSE/Picture Fixture.md" <<'PY'
import sys
def paragraphs(first, count):
    return "".join(f"Paragraph {n}: the class works out the slope of a line through two given points, "
                   "then checks it against a graph drawn on the board and writes down what the number means.\n\n"
                   for n in range(first, first + count))
open(sys.argv[1], "w", encoding="utf-8").write(
    "---\ntitle: Picture Fixture\n---\nThree pictures far below the window (plantoir-picture-fixture-609).\n\n"
    + paragraphs(1, 30) + "![[plantoir-hazard-wide.png|600]]\n\n"
    + paragraphs(31, 15) + "![[plantoir-hazard-viewbox.svg]]\n\n"
    + paragraphs(46, 15) + "![[plantoir-hazard-tall.png]]\n\n"
    + paragraphs(61, 10))
PY

# #1140 and #1128: Media Widths Fixture - one picture and one video of the
# teacher's own, each at 400 in both forms, for picture_heights.mjs phase D.
# The clip holds no video: the width is the page's, whatever the file is.
# Removed by restore_hit_fixture.
python3 - "$HIT_COURSE" <<'PY'
import sys
open(sys.argv[1] + "/Media/plantoir-widths-clip.mp4", "wb").write(b"not a video\n")
open(sys.argv[1] + "/Media Widths Fixture.md", "w", encoding="utf-8").write(
    "---\ntitle: Media Widths Fixture\n---\nTwo pictures and two videos, each 400 points wide.\n\n"
    "![[plantoir-hazard-wide.png|400]]\n\n"
    "![a wide picture|400](Media/plantoir-hazard-wide.png)\n\n"
    "![[plantoir-widths-clip.mp4|400]]\n\n"
    "![a clip|400](Media/plantoir-widths-clip.mp4)\n")
PY

# #1060: Picture Enlarger Fixture - pictures shown smaller than they are, one
# shown whole, one that is a link and one in a folded box, for
# picture_enlarger.mjs. Removed by restore_hit_fixture.
python3 browser-checks/lib/plant_enlarger.py plant "$HIT_COURSE"

# #576: Print Fallback Fixture - a printable page one folder down, with
# headings for a table of contents, 16 code blocks and two of the pictures
# above, for browser-checks/print_fallback.mjs (which refuses the print
# layout's script, so the browser lays the handout out itself). Removed by
# restore_hit_fixture.
python3 - "$HIT_COURSE/Discussions/Print Fallback Fixture.md" <<'PY'
import sys
lines = ["---", "title: Print Fallback Fixture", "printable: true", "---",
         "A printable page for the print fallback check (plantoir-print-fallback-576).", ""]
block = 0
for part in range(1, 5):
    lines += [f"## Part {part}", "", f"Question {part}: read each program and say what it prints.", ""]
    for _ in range(4):
        block += 1
        lines += ["```python", f"total = {block}", f'print("block {block}:", total * 2)', "```", ""]
    if part == 2:
        lines += ["![[plantoir-hazard-wide.png|600]]", ""]
    if part == 3:
        lines += ["![[plantoir-hazard-tall.png]]", ""]
lines += ["> [!answer]- Answer 1", ">", "> Each block prints twice its number (plantoir-print-fallback-answer-576).", ""]
open(sys.argv[1], "w", encoding="utf-8").write("\n".join(lines))
PY

# ---- #485 E1: diagrams and graphs, planted for the same build ----
# Every place a fence can sit (top level, a folded callout, a list item), the
# packages that matter (pgfplots, circuitikz), a drawing with no description,
# one TeX cannot draw (\foo), one taller than a page, the same drawing twice
# (its ids must not clash), three graphs (one with zoom off, one that cannot be
# drawn), and a graph on a page students cannot see, which must not make the
# site carry the graph engine. Removed by restore_hit_fixture.
cat > "$HIT_COURSE/Figures Fixture.md" <<'FIGURESFIXTURE'
---
title: Figures Fixture
---
Diagrams and graphs planted by verify.sh (plantoir-figures-sentinel-7f3a).

```tikz
% alt: Two similar triangles, ABC and a 1.5 times enlargement DEF (plantoir-alt-triangles)
\begin{document}
\begin{tikzpicture}
  \draw[thick] (0,0) node[below left]{$A$} -- (3,0) node[below right]{$B$} -- (1,2) node[above]{$C$} -- cycle;
  \draw[thick] (5,0) node[below left]{$D$} -- (9.5,0) node[below right]{$E$} -- (6.5,3) node[above]{$F$} -- cycle;
  \node at (1.5,-0.5) {$3$};
  \node at (7.25,-0.5) {$4.5$};
\end{tikzpicture}
\end{document}
```

> [!example]- A tree diagram
> ```tikz
> % alt: A tree of two coin tosses (plantoir-alt-tree)
> \begin{document}
> \begin{tikzpicture}[level distance=1.5cm, sibling distance=2cm]
>   \node {Start}
>     child { node {H} child { node {HH} } child { node {HT} } }
>     child { node {T} child { node {TH} } child { node {TT} } };
> \end{tikzpicture}
> \end{document}
> ```

1. Read the graph of a cubic.

   ```tikz
   % alt: A cubic drawn with pgfplots (plantoir-alt-pgfplots)
   \usepackage{pgfplots}
   \pgfplotsset{compat=1.16}
   \begin{document}
   \begin{tikzpicture}
   \begin{axis}[axis lines=middle, xlabel=$x$, ylabel=$y$]
   \addplot[domain=-2:2, samples=40, red] {x^3 - x};
   \end{axis}
   \end{tikzpicture}
   \end{document}
   ```

```tikz
% alt: A circuit with a battery and a resistor (plantoir-alt-circuit)
\usepackage{circuitikz}
\begin{document}
\begin{circuitikz}
\draw (0,0) to[battery1, l=$V$] (0,2) to[R, l=$R$] (3,2) -- (3,0) -- (0,0);
\end{circuitikz}
\end{document}
```

```tikz
\begin{document}
\begin{tikzpicture}
\draw (0,0) circle (1);
\node[text=red] at (0,0) {$O$};
\end{tikzpicture}
\end{document}
```

Before the broken diagram (plantoir-before-broken).

```tikz
% alt: A diagram that cannot be drawn
\begin{document}
\begin{tikzpicture}
\foo
\end{tikzpicture}
\end{document}
```

After the broken diagram (plantoir-after-broken). Before the tall diagram (plantoir-before-tall-figure).

```tikz
% alt: A tall tree, three levels down (plantoir-alt-tall)
\begin{document}
\begin{tikzpicture}[grow=down, level distance=4.5cm, sibling distance=1.2cm]
  \node {Root}
    child { node {A} child { node {A1} child { node {A1a} } } }
    child { node {B} child { node {B1} child { node {B1a} } } };
\end{tikzpicture}
\end{document}
```

After the tall diagram (plantoir-after-tall-figure).

```tikz
% alt: A cubic drawn with pgfplots (plantoir-alt-pgfplots)
\usepackage{pgfplots}
\pgfplotsset{compat=1.16}
\begin{document}
\begin{tikzpicture}
\begin{axis}[axis lines=middle, xlabel=$x$, ylabel=$y$]
\addplot[domain=-2:2, samples=40, red] {x^3 - x};
\end{axis}
\end{tikzpicture}
\end{document}
```

```functionplot
---
title: Two lines
xLabel: x
yLabel: y
bounds: [-5, 5, -5, 5]
alt: Two lines crossing at (1, 3) (plantoir-alt-lines)
---
y = 2x + 1
y = -x + 4
```

```functionplot
---
bounds: [-6, 6, -6, 6]
disableZoom: true
---
y = 1/(x - 2) + 1
```

```functionplot
y = ln(x)
```

- ```functionplot
  ---
  alt: A line opened on a bullet's own line (E1 review S1)
  ---
  y = x/2
  ```
FIGURESFIXTURE
printf -- '---\ntitle: Figures Hidden\npublish: false\n---\nA hidden graph (plantoir-figures-hidden-7f3a).\n\n```functionplot\ny = x^2\n```\n' \
  > "$HIT_COURSE/Figures Hidden.md"
# #578: GeoGebra sketches. The planted sketch is made here, not committed (the
# repository ships recipes, not binaries): a small construction GeoGebra
# opens - two points, the segment between them and its slope - with a
# thumbnail. In shared folders, because a file beside a page reaches the site
# only from a folder the course shares (a page listed by name brings no file
# with it). Removed by restore_hit_fixture.
python3 - "$HIT_COURSE/Investigations/GeoGebra Fixture Lines.ggb" "$HIT_COURSE/Discussions/GeoGebra Fixture Lines.ggb" <<'GGBPY'
import struct, sys, zipfile, zlib
def png(width, height):
    rows = b"".join(b"\x00" + b"\xff\xff\xff" * width for _ in range(height))
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xffffffff)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(rows)) + chunk(b"IEND", b""))
xml = """<?xml version="1.0" encoding="utf-8"?>
<geogebra format="5.0" version="5.4.933.1" app="classic" platform="w" id="plantoir-verify-578">
<gui><font size="16"/></gui>
<euclidianView>
	<size  width="640" height="360"/>
	<coordSystem xZero="320" yZero="180" scale="40" yscale="40"/>
	<evSettings axes="true" grid="true" gridIsBold="false" pointCapturing="3" rightAngleStyle="1" checkboxSize="26" gridType="3"/>
</euclidianView>
<kernel><continuous val="false"/><decimals val="2"/><angleUnit val="degree"/><coordStyle val="0"/></kernel>
<construction title="plantoir-verify-geogebra-sketch" author="" date="">
<element type="point" label="A"><show object="true" label="true"/><coords x="-3" y="-1" z="1"/></element>
<element type="point" label="B"><show object="true" label="true"/><coords x="3" y="2" z="1"/></element>
<command name="Segment"><input a0="A" a1="B"/><output a0="f"/></command>
<element type="segment" label="f"><show object="true" label="false"/></element>
<expression label="m" exp="(y(B) - y(A)) / (x(B) - x(A))"/>
<element type="numeric" label="m"><show object="true" label="true"/></element>
</construction>
</geogebra>
"""
with zipfile.ZipFile(sys.argv[1], "w", zipfile.ZIP_DEFLATED) as sketch:
    sketch.writestr("geogebra.xml", xml)
    sketch.writestr("geogebra_thumbnail.png", png(64, 36))
# A DIFFERENT sketch with the same name in another folder, for the page whose
# fence is word for word the first fixture's (stage 2 review item 1): each
# page must show the file beside it. The same thumbnail, so the site still
# carries one picture.
with zipfile.ZipFile(sys.argv[2], "w", zipfile.ZIP_DEFLATED) as sketch:
    sketch.writestr("geogebra.xml", xml.replace("plantoir-verify-578", "plantoir-verify-578-discussions"))
    sketch.writestr("geogebra_thumbnail.png", png(64, 36))
GGBPY
cat > "$HIT_COURSE/Investigations/GeoGebra Fixture.md" <<'GEOGEBRAFIXTURE'
---
title: GeoGebra Fixture
---
GeoGebra sketches planted by verify.sh (plantoir-geogebra-sentinel-5e1c).

```geogebra
file: GeoGebra Fixture Lines.ggb
alt: Two points and the segment between them, with its slope (plantoir-alt-lines).
caption: Drag A or B.
```

A sketch from commands:

```geogebra
alt: A parabola and a line (plantoir-alt-commands).
f(x) = x^2
g(x) = 2x + 1
a = Slider(-5, 5, 1)
PLANTOIR-COMMANDS-FROM-THE-CONTRACT
```

> [!example]- In tildes, in a folded callout
> ~~~geogebra
> alt: A line in a callout (plantoir-alt-tilde).
> h(x) = -x + 3
> ~~~

> [!note] A callout
> > [!example] In a callout in a callout
> > ```geogebra
> > file: GeoGebra Fixture Lines.ggb
> > alt: The same file again, in a callout in a callout (plantoir-alt-nested).
> > ```
GEOGEBRAFIXTURE
# Stage 3: every geogebraFences.commands case, in order, after the lines
# they need (f, a; A comes from a case) - the browser check opens this
# sketch and reads which lines GeoGebra refused, in its own words.
python3 - "$HIT_COURSE/Investigations/GeoGebra Fixture.md" <<'GGBCOMMANDS'
import json, sys
cases = json.load(open("contracts/shared-rules.json", encoding="utf-8"))["geogebraFences"]["commands"]["cases"]
path = sys.argv[1]
text = open(path, encoding="utf-8").read()
text = text.replace("PLANTOIR-COMMANDS-FROM-THE-CONTRACT\n", "".join(case["text"] + "\n" for case in cases))
open(path, "w", encoding="utf-8").write(text)
GGBCOMMANDS
printf -- '---\ntitle: GeoGebra Second\n---\nThe same sketch, from another folder (plantoir-geogebra-second).\n\n```geogebra\nfile: Investigations/GeoGebra Fixture Lines.ggb\nalt: The planted sketch again (plantoir-alt-second).\n```\n\nA sketch from geogebra.org, kept from before:\n\n```geogebra\nmaterial_id: plantoirvrfy578\nalt: A sketch from geogebra.org (plantoir-alt-material).\n```\n' \
  > "$HIT_COURSE/Discussions/GeoGebra Second.md"
# #1207: geogebra.org's own frame for the same sketch, pasted. The block that
# takes its place is word for word the fence above, so the saved copy planted
# below answers for both and geogebra.org is asked nothing.
printf -- '---\ntitle: GeoGebra Pasted\n---\nA frame pasted from geogebra.org (plantoir-geogebra-pasted-1207).\n\n<iframe src="https://www.geogebra.org/m/plantoirvrfy578?embed" width="640" height="360" title="A sketch from geogebra.org (plantoir-alt-material)."></iframe>\n' \
  > "$HIT_COURSE/Discussions/GeoGebra Pasted.md"
# #792 review M1: a long sketch written as lines, 150 points, so that its
# lines run long enough for the browser check (item 12) to press keys while
# they do. Every line makes one point: the check counts them.
python3 - "$HIT_COURSE/Discussions/GeoGebra Second.md" <<'GGBLONG'
import sys
lines = "".join(f"P_{{{n}}} = ({n % 9 - 4}, {n % 7 - 3})\n" for n in range(150))
with open(sys.argv[1], "a", encoding="utf-8") as page:
    page.write("\nA long sketch written as lines:\n\n```geogebra\nalt: One hundred and fifty points (plantoir-alt-long).\n" + lines + "```\n")
GGBLONG
# Stage 4: that geogebra.org sketch's SAVED COPY, beside the course's built
# sites under the fence's key, as an earlier build would have left it - so
# this build must ask geogebra.org nothing (geogebraFences.cache). The id is
# one geogebra.org does not have: a build that asked anyway would be told
# materialNotFound, and the checks below would fail rather than pass on a
# real download. A different construction from the planted file, so the
# site's copy is told apart from it by its SHA-256.
# Written to the builds root by its own name (6a's rule), not through the
# .merged_output link, which a fresh clone does not have yet.
GEOGEBRA_CACHE_DIR="${HOME%/}/Library/Application Support/Plantoir/builds/$(/bin/pwd -P | shasum -a 256 | cut -c1-8)/EXC2O/.geogebra-cache"
GEOGEBRA_SEED_KEY="$(python3 - "$HIT_COURSE/Discussions/GeoGebra Second.md" "$HIT_COURSE/Investigations/GeoGebra Fixture Lines.ggb" \
  "$GEOGEBRA_CACHE_DIR" <<'GGBSEED'
import io, json, sys, zipfile
from pathlib import Path
sys.path.insert(0, "scripts")
import geogebra
page, planted, cache = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3])
sketches = geogebra.sketches_on_page(page.read_text(encoding="utf-8"))
key = [sketch["key"] for sketch in sketches if "material_id:" in sketch["body"]][0]
buffer = io.BytesIO()
with zipfile.ZipFile(planted) as source, zipfile.ZipFile(buffer, "w", zipfile.ZIP_DEFLATED) as copy:
    copy.writestr("geogebra.xml", source.read("geogebra.xml").decode("utf-8").replace("plantoir-verify-578", "plantoir-verify-578-material"))
    copy.writestr("geogebra_thumbnail.png", source.read("geogebra_thumbnail.png"))
geogebra.SavedCopies(cache).put(key, {"id": "plantoirvrfy578", "title": "Verify Sketch", "author": "Verify Author (plantoir-author-578)", "ggb": buffer.getvalue()})
print(key)
GGBSEED
)"

printf -- '---\ntitle: GeoGebra Same Fence\n---\nThe first fixture fence word for word, with a different file of the same name beside it (plantoir-geogebra-same-fence).\n\n```geogebra\nfile: GeoGebra Fixture Lines.ggb\nalt: Two points and the segment between them, with its slope (plantoir-alt-lines).\ncaption: Drag A or B.\n```\n' \
  > "$HIT_COURSE/Discussions/GeoGebra Same Fence.md"
printf -- '---\ntitle: GeoGebra Missing\n---\nA sketch whose file is not there.\n\n```geogebra\nalt: Misspelled.\nfile: GeoGebra Fixture Lnies.ggb\n```\n' \
  > "$HIT_COURSE/Investigations/GeoGebra Missing.md"
printf -- '---\ntitle: GeoGebra Hidden\npublish: false\n---\nA hidden sketch (plantoir-geogebra-hidden-5e1c).\n\n```geogebra\nf(x) = x^3\n```\n' \
  > "$HIT_COURSE/Investigations/GeoGebra Hidden.md"
# Stage 5 (geogebraFences.quizzes): a sketch in the QUESTION of a shuffled
# self-check question and one in another's EXPLANATION, for the browser
# check (nothing fetched until the explanation is shown and tapped; the
# question's sketch the same working applet after a print) and for 6i-g
# (the page's search text reads each sketch as its description alone).
# Both questions work, so 6k's count of the folder's quiz problems is
# unchanged; a sketch in a CHOICE is a recognise case on Quiz Fixture.
cat > "$HIT_COURSE/Investigations/Quiz GeoGebra.md" <<'GEOGEBRAQUIZ'
---
title: Quiz GeoGebra
---
Questions with sketches (plantoir-quiz-geogebra-578).

> [!quiz|shuffle] Drag A. Which is the slope of the segment?
> ```geogebra
> file: GeoGebra Fixture Lines.ggb
> alt: Two points and a segment, in a question (plantoir-alt-quiz-stem).
> ```
> - [x] one half
> - [ ] two
> - [ ] minus one

> [!quiz] Which line has a negative slope?
> - [ ] y = 2x
> - [x] y = -x + 3
>
> > [!explain]- Why
> > Its slope is -1 (plantoir-quiz-explain-578).
> > ```geogebra
> > alt: The line y = -x + 3, in an explanation (plantoir-alt-quiz-explain).
> > -x + y = 3
> > L = {1, 2}
> > zz = 5
> > ```
GEOGEBRAQUIZ
# #502: a heading "Math" is id="math", which answered window.math, and a
# heading "Exports" is id="exports", which answered window.exports - the two
# names function-plot reads as its file runs (figureFences.pageIds). Drawn in
# the browser by browser-checks/graphs_draw.mjs, below. Removed by
# restore_hit_fixture.
printf -- '---\ntitle: Figures Math Heading\n---\nA graph under a heading named Math (plantoir-figures-math-7f3a).\n\n# Math\n\n```functionplot\n---\nalt: A parabola under a Math heading\n---\ny = x^2 - 3\n```\n' \
  > "$HIT_COURSE/Figures Math Heading.md"
printf -- '---\ntitle: Figures Exports Heading\n---\nA graph under a heading named Exports (plantoir-figures-exports-7f3a).\n\n# Exports\n\n```functionplot\ny = x^3 - 2x\n```\n' \
  > "$HIT_COURSE/Figures Exports Heading.md"

# ---- #1093: statistical plots, planted for the same build ----
# The rendered check's own page of plots: every kind, with the six looks a
# group's bars have and names too long to stand level, in the order browser-checks/lib/plots_on_the_page.mjs expects
# them, then a block with a mistake in it, in whose place students see one
# sentence. And a plot on a page students cannot see. The plots that are to be
# printed stand in the Printable Fixture and in the Plain Long Page above, and
# below. Removed by restore_hit_fixture.
sed 's/^title: Plots$/title: Plots Fixture/' "browser-checks/fixtures/rendered/Plots.md" > "$HIT_COURSE/Plots Fixture.md"
# The handout's own: a printable page that opens with a plot, which print_handout.mjs
# moves down to the end of a sheet.
{
  printf -- '---\ntitle: Printable Plot\nprintable: true\n---\n```plot\ntype: histogram\ntitle: plantoir-plot-title\nxLabel: plantoir-plot-foot\nyLabel: Students\ninterval: 10\n---\n12, 15, 15, 17, 18, 20, 22, 25, 28, 31, 52\n```\n'
  for number in $(seq 1 60); do
    printf '\nLine %s after the plot.\n' "$number"
  done
} > "$HIT_COURSE/Printable Plot.md"
# And a plot of 60 points, printed with its Data line OPEN, 61 rows and longer
# than a sheet: in a handout, and by ⌘P on a page that is not printable. Its
# numbers end as no number on an axis does. The answer is there so that the page
# can be printed with its answers too.
{
  printf -- '---\ntitle: Printable Open Plot\nprintable: true\n---\n```plot\ntype: scatter\ntitle: plantoir-plot-title\nxLabel: plantoir-plot-foot\nyLabel: Mark\n---\n'
  for number in $(seq 1 60); do
    printf '%s.37, %s.53\n' "$number" $(( 40 + (number * 7) % 50 ))
  done
  printf '```\n\nAfter the plot of 60 points (plantoir-after-open-plot).\n\n> [!answer]-\n> No pattern.\n'
} > "$HIT_COURSE/Printable Open Plot.md"
sed -e '/^printable: true$/d' -e 's/^title: Printable Open Plot$/title: Plain Open Plot/' \
    "$HIT_COURSE/Printable Open Plot.md" > "$HIT_COURSE/Plain Open Plot.md"
# A page for each other figure, which opens with it, for the same check (#1196).
# The sketch made of commands has no picture, so on paper its description prints.
printable_figure_page() {
  printf -- '---\ntitle: %s\nprintable: true\n---\n%s\n' "$1" "$2"
  for number in $(seq 1 60); do
    printf '\nLine %s after the figure.\n' "$number"
  done
}
printable_figure_page "Printable Diagram" '```tikz
% alt: A right triangle with legs 3 and 4
\begin{document}
\begin{tikzpicture}
\draw[thick] (0,0) -- (4,0) node[midway, below]{$4$} -- (4,3) node[midway, right]{$3$} -- cycle;
\end{tikzpicture}
\end{document}
```' > "$HIT_COURSE/Printable Diagram.md"
printable_figure_page "Printable Graph" '```functionplot
---
bounds: [-4, 4, -2, 8]
alt: The parabola y = x^2
---
y = x^2
```' > "$HIT_COURSE/Printable Graph.md"
printable_figure_page "Printable Sketch" '```geogebra
file: Investigations/GeoGebra Fixture Lines.ggb
alt: Two points and the segment between them.
```' > "$HIT_COURSE/Printable Sketch.md"
printable_figure_page "Printable Sketch No Picture" '```geogebra
alt: A parabola that opens upward.
f(x) = x^2
```' > "$HIT_COURSE/Printable Sketch No Picture.md"
printf -- '---\ntitle: Plots Hidden\npublish: false\n---\nA hidden plot (plantoir-plots-hidden-7f3a).\n\n```plot\ntype: dotplot\ntitle: plantoir-plots-hidden-7f3a\n---\n1, 2, 2, 3\n```\n' \
  > "$HIT_COURSE/Plots Hidden.md"

# ---- #455: runnable code, planted for the same build ----
# Runner Fixture: one fence per contracts/shared-rules.json ->
# codeRunnerBlocks.fences case that opts in (each prints its own case number),
# then a fence on two list markers' line (never runnable: pageShapes) and a
# runner after it (counted). Runner Not Opted: the same fences on a page that
# does not opt in; Runner Plain Twin: the same code in plain ```python
# fences - the two must come out alike. Runner Playground: three blocks for
# the browser check; Discussions/Runner Printable: a printable page one
# folder down with a runner and a formula (the print-after-a-page-change
# check, #455 review S1); Runner Hidden: a page students cannot see, which
# must not make the site carry the engine or earn a plantoir: error: line.
# Removed by restore_hit_fixture.
python3 - "$HIT_COURSE" <<'RUNNERPLANTS'
import json, sys
from pathlib import Path
course = Path(sys.argv[1])
rules = json.load(open("contracts/shared-rules.json", encoding="utf-8"))["codeRunnerBlocks"]
fences = []
for number, case in enumerate(rules["fences"]["cases"], start=1):
    if not case["optedIn"]:
        continue
    fences.append((f"{case['lang']} {case['meta']}".rstrip(), f'print("case {number}")'))
body = "Runnable code planted by verify.sh (plantoir-runner-sentinel-7f3a).\n\n"
for info, code in fences:
    body += f"```{info}\n{code}\n```\n\n"
nested = '- - ```python run\n    print("nested shape")\n    ```\n\n```python run\nprint("after the nested shape")\n```\n'
(course / "Runner Fixture.md").write_text("---\ntitle: Runner Fixture\ncodeRunner: yes\n---\n" + body + nested, encoding="utf-8")
(course / "Runner Not Opted.md").write_text("---\ntitle: Runner Not Opted\n---\n" + body, encoding="utf-8")
# The twin keeps every other word of the info string (a title, line
# highlighting), so the only difference is the runner's own tokens.
import re
twin = "Runnable code planted by verify.sh (plantoir-runner-sentinel-7f3a).\n\n"
for info, code in fences:
    # Words as the site's parser splits them: on space and tab only, so a
    # no-break space stays inside its word (codeRunnerBlocks.fences, N2).
    words = [w for w in re.findall(r'[^ \t"]*"[^"]*"[^ \t]*|[^ \t]+', info) if w not in ("run", "readonly", "stdin", "autorun")]
    twin += f"```{' '.join(words)}\n{code}\n```\n\n"
(course / "Runner Plain Twin.md").write_text("---\ntitle: Runner Plain Twin\n---\n" + twin, encoding="utf-8")
(course / "Runner Playground.md").write_text(
    "---\ntitle: Runner Playground\ncodeRunner: true\n---\nThree blocks to run (plantoir-runner-playground-7f3a).\n\n"
    "```python run\nprint(\"one\")\n```\n\n```python run\nprint(\"two\")\n```\n\n"
    "> [!example]- In a folded callout\n> ```python run\n> print(\"three\")\n> ```\n\n"
    # #585: a plain block, whose numbers the editor's gutter must match.
    "A plain block (plantoir-runner-static-7f3a), and `a != b` written inline:\n\n```python\nprint(\"static\")\n```\n", encoding="utf-8")
(course / "Discussions" / "Runner Printable.md").write_text(
    "---\ntitle: Runner Printable\nprintable: true\ncodeRunner: true\n---\n"
    "A printable page with code (plantoir-runner-printable-7f3a), and a formula $\\frac{a}{b} = c^2$.\n\n"
    "1. What does this print?\n\n```python run\nprint(\"printed\")\n```\n", encoding="utf-8")
(course / "Runner Autorun.md").write_text(
    "---\ntitle: Runner Autorun\ncodeRunner: true\n---\nTwo blocks that run by themselves (plantoir-runner-autorun-7f3a).\n\n"
    "```python run autorun\nimport time\ntime.sleep(4)\nprint(\"first\")\n```\n\n"
    "```python run autorun\nimport time\ntime.sleep(3)\nprint(\"second\")\n```\n", encoding="utf-8")
# #604: Anchor Fixture - eight runnable blocks ABOVE a heading, then enough
# text below it for the heading to reach the top of the window; the
# heading-anchor browser check loads it with the heading's hash.
anchor_blocks = ""
for block in range(1, 9):
    anchor_blocks += "```python run\n" + "".join(f"print({block}, {line})\n" for line in range(1, 21)) + "```\n\n"
(course / "Anchor Fixture.md").write_text(
    "---\ntitle: Anchor Fixture\ncodeRunner: true\n---\nEight blocks above the heading (plantoir-anchor-fixture-604).\n\n"
    + anchor_blocks + "## Test of success\n\nThe heading a link lands on.\n\n"
    + "".join(f"Line {n} below the heading.\n\n" for n in range(1, 61)), encoding="utf-8")
(course / "Runner Hidden.md").write_text(
    "---\ntitle: Runner Hidden\npublish: false\ncodeRunner: true\n---\nHidden (plantoir-runner-hidden-7f3a).\n\n"
    "```python run\nprint(\"hidden\")\n```\n", encoding="utf-8")
# #493: Swift Playground - the blocks the Swift browser check runs (a
# greeting that reads input, a loop that never ends, an index out of range,
# exit(3), a block that does not compile, and one that needs the full
# library), and Swift Hidden, a page students cannot see, whose block is
# compiled (the plan is generous) but never reaches the site.
gate = Path("swift-gate")
playground = "---\ntitle: Swift Playground\ncodeRunner: yes\n---\nSwift to run (plantoir-swift-playground-7f3a).\n\n"
playground += "```swift run\n" + (gate / "01-greeting.swift").read_text(encoding="utf-8") + "```\n\n"
playground += "```swift run\nprint(\"spinning\")\nvar n = 0\nwhile true { n &+= 1 }\n```\n\n"
playground += "```swift run\n" + (gate / "10-out-of-range.swift").read_text(encoding="utf-8") + "```\n\n"
playground += "```swift run\n#if canImport(WASILibc)\nimport WASILibc\n#endif\nprint(\"leaving with 3\")\nexit(3)\n```\n\n"
playground += "Some words before the block that does not compile.\n\n"
playground += "```swift run\nlet name = readLine() ?? \"\"\nprint(nmae)\n```\n\n"
playground += "```swift run stdin\n" + (gate / "05-arrays.swift").read_text(encoding="utf-8") + "```\n"
# #583: a prompt on the answer's line (terminator: ""), for live input.
playground += "\n```swift run\n" + (gate / "13-prompt.swift").read_text(encoding="utf-8") + "```\n"
(course / "Swift Playground.md").write_text(playground, encoding="utf-8")
(course / "Swift Hidden.md").write_text(
    "---\ntitle: Swift Hidden\npublish: false\ncodeRunner: true\n---\nHidden (plantoir-swift-hidden-7f3a).\n\n"
    "```swift run\nprint(\"hidden swift\")\n```\n", encoding="utf-8")
# #567: Plain Code Fixture - named without "Runner", which the runner check
# below refuses on any plantoir: error: line - holds a fence left open in a
# list item and then a runnable Swift block. The </kbd> alone on its line, with
# no empty line before the list, is what makes the build and the site differ:
# the site's parser is irregular after such a tag, so the build reads the page
# with its plain walk (markdown_code.fenced_blocks_the_site_shows, #937), which
# takes the Swift block as part of the open fence, and it is never compiled.
# Without the tag the build ends that fence with its list item, as the site
# does, and the block simply runs. The site finds the block, whose key is not
# in the build's list: plain code, a plantoir: error: line, and ONE
# runnableCodeShownAsPlainCode folder problem from the site's build
# (siteHealth.checks). Swift because this site carries Python's engine, which
# would run a Python block there anyway.
(course / "Plain Code Fixture.md").write_text(
    "---\ntitle: Plain Code Fixture\ncodeRunner: true\n---\nA fence left open (plantoir-plain-code-567).\n\n"
    "Press <kbd>Tab\n</kbd>\n- step one\n  ```python\n  print(1)\n- step two\n\n"
    "```swift run\nprint(\"plain code 567\")\n```\n", encoding="utf-8")
# #583: live input. Live Plain Link: a plain page linking to the Runner
# Playground (the site's own link across the isolation line, one way); Live
# Autorun: two autoruns, the first asks, then a link to Live Framed (across
# the line the other way), a plain page with a frame from this site, which
# must load; Live Box: code that reads input beside a frame - never isolated,
# so the box and the build's note line.
(course / "Live Plain Link.md").write_text(
    "---\ntitle: Live Plain Link\n---\nA plain page (plantoir-live-plain-7f3a) that links to [[Runner Playground]].\n", encoding="utf-8")
(course / "Live Framed.md").write_text(
    "---\ntitle: Live Framed\n---\nA plain page with a frame from this site (plantoir-live-framed-7f3a).\n\n"
    "<iframe class=\"plantoir-live-frame\" src=\"Help-Sessions\" title=\"Help Sessions\"></iframe>\n", encoding="utf-8")
(course / "Live Autorun.md").write_text(
    "---\ntitle: Live Autorun\ncodeRunner: true\n---\nTwo blocks that run by themselves, and the first asks (plantoir-live-autorun-7f3a). Then [[Live Framed]].\n\n"
    "```python run autorun\nname = input(\"Name? \")\nprint(\"Hi\", name)\n```\n\n"
    # Far enough down that the second autorun comes into view only when the
    # check scrolls to it - after the first is already waiting.
    + "".join(f"Filler paragraph {n} keeps the second block out of view.\n\n" for n in range(1, 61))
    + "```python run autorun\nprint(\"second\")\n```\n", encoding="utf-8")
(course / "Live Box.md").write_text(
    "---\ntitle: Live Box\ncodeRunner: true\n---\nCode that reads input beside a frame (plantoir-live-box-7f3a).\n\n"
    "<iframe src=\"Help-Sessions\" title=\"Help Sessions\"></iframe>\n\n```python run\nprint(input(\"Name? \"))\n```\n", encoding="utf-8")
RUNNERPLANTS

# ---- #505: an overall expectation's backlinks, planted for the same build ----
# Two pages in a shared folder (so the course's settings are not touched),
# connected the way a class page embeds expectations, each with a sentinel in
# its title. "Overall Backlinks Specific" embeds ONLY the specific expectation
# A2.1: the overall page A2 must list it, which is the aggregation itself (a
# direct-links-only panel lists it on A2.1 alone - measured: this check passed
# against the old component until this page was added). "Overall Backlinks
# Fixture" embeds BOTH A2.1 and A2: A2 must list it ONCE (one filter over A2
# and its specific expectations, not two lists). Removed by restore_hit_fixture.
printf -- '---\ntitle: Overall Fixture plantoir-overall-both-7f3a\n---\nA page planted by verify.sh that connects to an overall expectation and one of its specific expectations.\n\n![[A2.1]]\n\n![[A2. Applications, Careers, and Connections]]\n' \
  > "$HIT_COURSE/Discussions/Overall Backlinks Fixture.md"
printf -- '---\ntitle: Overall Specific plantoir-overall-specific-7f3a\n---\nA page planted by verify.sh that connects to one specific expectation only.\n\n![[A2.1]]\n' \
  > "$HIT_COURSE/Discussions/Overall Backlinks Specific.md"
# ---- #569: a % in an expectation's name, planted for the same build ----
# An overall expectation whose file name holds "%", and one specific
# expectation under it so the coverage map draws its chip. Before #569 the
# chip's href kept the raw "%" and Quartz stopped the whole build with "URI
# malformed" on the coverage map (measured on the #569 plan). Strand Z, so no
# real expectation's cell or chip moves. Removed by restore_hit_fixture.
printf -- '---\ntitle: Z1. Planted 100%% Overall\n---\nAn overall expectation planted by verify.sh (#569).\n' \
  > "$HIT_COURSE/Curriculum/Z1. Planted 100% Overall.md"
printf -- '---\ntitle: Z1.1\n---\nA specific expectation planted by verify.sh under Z1 (#569).\n' \
  > "$HIT_COURSE/Curriculum/Z1.1.md"
# ---- #563: self-check quizzes, planted for the same build ----
# Quiz Fixture: every contracts/shared-rules.json -> quizCallouts.recognise
# case in order, each after a "Case n" line (6k reads each quiz's kind or
# problem back, and the build's plantoir: error: lines); Quiz CRLF: the CR LF
# case on a page saved with CR LF (review S1); Quiz Lookalikes: [!question],
# a top-level [!answer] and [!explain], and quiz syntax shown in a fence -
# none of them a quiz; Quiz Printable: a printable page with a folded answer
# of its own, two quizzes between its typed Question 1 and Question 2, which
# prints as 2 (ruling 342), two open question boxes, one with its answer after
# it and one with it inside, two headings typed Question 7 with a question box
# straight under each, and a heading that says only Question; Quiz Solutions: a
# printable page whose answers are all in one folded Solutions box, which was
# refused as cut off, worked steps 1., 2. for a question with no parts and a
# list for one with parts; Quiz Key (#511): a printable page whose only
# answers are its quizzes, one of each kind, for what the handout numbers,
# letters and puts in its key (browser-checks/lib/quiz_on_paper.mjs); Quiz Hidden: a broken quiz students cannot
# see (reported nowhere); Quiz Source and Quiz Host: a quiz transcluded onto
# a page with its own (review S5); Quiz Playground: every kind for the
# browser check, with graphs, code to run and an image in choices and
# explanations; Quiz Read Differently (#644): a quiz the folder check reads
# as fine and the site as not ready - a quoted `>` in an <img> straight
# after the title, quizCallouts.knownLimits - which the site's safety net
# says on its plantoir: error: line and as a quizzesReadDifferently folder
# problem (named without "Quiz Fixture", which 6k counts lines for).
# Removed by restore_hit_fixture.
python3 - "$HIT_COURSE" <<'QUIZPLANTS'
import json, struct, sys, zlib
from pathlib import Path
course = Path(sys.argv[1])
rules = json.load(open("contracts/shared-rules.json", encoding="utf-8"))["quizCallouts"]
F = "```"
body = "Self-check quizzes planted by verify.sh (plantoir-quiz-sentinel-7f3a).\n\n"
for number, case in enumerate(rules["recognise"]["cases"], start=1):
    if "\r" in case["markdown"]:
        continue
    body += f"Case {number}: {case['name']}.\n\n{case['markdown']}\n"
(course / "Quiz Fixture.md").write_text("---\ntitle: Quiz Fixture\n---\n" + body, encoding="utf-8")
crlf = [case for case in rules["recognise"]["cases"] if "\r" in case["markdown"]][0]
(course / "Quiz CRLF.md").write_bytes(("---\r\ntitle: Quiz CRLF\r\n---\r\nSaved with CR LF (plantoir-quiz-crlf-7f3a).\r\n\r\n"
                                       + crlf["markdown"]).encode("utf-8"))
(course / "Quiz Lookalikes.md").write_text(
    "---\ntitle: Quiz Lookalikes\n---\nCallouts that are not quizzes (quiz-lookalike-sentinel-7f3a).\n\n"
    "> [!question] Which is prime?\n> - [x] 5\n> - [ ] 6\n\n"
    "> [!answer]- Answer\n> lookalike-answer-7f3a\n\n"
    "> [!explain]- Why\n> lookalike-explain-7f3a\n\n"
    + F + "markdown\n> [!quiz] Shown, never run.\n> - [x] a\n> > [!answer]- Answer\n> > a\n" + F + "\n", encoding="utf-8")
(course / "Quiz Printable.md").write_text(
    "---\ntitle: Quiz Printable\nprintable: true\n---\nA printable page with quizzes (plantoir-quiz-printable-7f3a).\n\n"
    "## Question 1\n\nSimplify $(x + 3)(x - 2)$.\n\n> [!success]- Answer 1\n> $x^2 + x - 6$\n\n"
    "> [!quiz] Which is a factor of $x^2 - 9$?\n> - [x] $x - 3$\n> - [ ] $x + 9$\n>\n"
    "> > [!explain]- Why\n> > printable-explain-7f3a: a difference of squares.\n\n"
    "> [!quiz] Name the capital of Canada.\n> > [!answer]-\n> > printable-answer-7f3a | Ottawa\n\n"
    "## Question 2\n\nFind the $y$-intercept.\n\n> [!answer]-\n> ### Method\n> It is 1.\n\n"
    "## Question 3\n\nExpand each.\n\n1. $2(x + 1)$\n   > [!answer]-\n   >\n   > $2x + 2$\n"
    "2. $3(x + 1)$\n   > [!answer]-\n   >\n   > $3x + 3$\n\n"
    "> [!question] Is zero even?\n\n> [!answer]-\n> Zero is even.\n\n"
    "> [!question] Is one prime?\n> Say why.\n>\n> > [!answer]-\n> >\n> > One is not prime.\n\n"
    "## Question 7\n\n> [!question] Is four square?\n\n> [!answer]-\n> Four is square.\n\n"
    "## Question 7\n\n> [!question] Double each.\n>\n> 1. 5\n>    > [!answer]-\n>    >\n>    > Ten.\n"
    "> 2. 6\n>    > [!answer]-\n>    >\n>    > Twelve.\n\n"
    "## Question\n\nIs nine odd, and how do you know?\nOne sentence will do.\n\n> [!answer]-\n> Nine is odd.\n", encoding="utf-8")
(course / "Quiz Solutions.md").write_text(
    "---\ntitle: Quiz Solutions\nprintable: true\n---\nA printable page with one box of answers (plantoir-quiz-solutions-342).\n\n"
    "## Question 1\n\nFind the slope of $y = 2x$.\n\n## Question 2\n\nFind the $y$-intercept.\n\n"
    "## Question 3\n\nExpand each.\n\n1. $2(x + 1)$\n2. $3(x + 1)$\n\n"
    "> [!solution]- Solutions\n> ## Question 1\n>\n> 1. Read the number in front of $x$.\n> 2. The slope is 2.\n>\n> ## Question 2\n> It is 1.\n>\n"
    "> ## Question 3\n>\n> 1. $2x + 2$\n> 2. $3x + 3$\n", encoding="utf-8")
(course / "Quiz Key.md").write_text(
    "---\ntitle: Quiz Key\nprintable: true\n---\nA printable page whose only answers are its quizzes (plantoir-quiz-key-511).\n\n"
    "## Question 1\n\nSketch the line $y = 2x$.\n\n"
    "> [!quiz|shuffle] Which line is steepest?\n> - [ ] $y = 2x$\n> - [x] $y = 5x$\n> - [ ] $y = x$\n>\n"
    "> > [!explain]\n> > The number in front of $x$ is the slope, and 5 is the largest (key-explain-511).\n\n"
    "> [!quiz] Which of these are prime?\n> - [x] 2\n> - [ ] 9\n> - [x] 5\n\n"
    "## Question 2\n\n> [!quiz] Name the capital of Canada.\n> > [!answer]-\n> > key-answer-511 | Ottawa\n>\n"
    "> > [!explain]- Why\n> > Chosen in 1857.\n> >\n> > " + F + "mermaid\n> > graph TD\n> >   A[A town] --> B[The capital]\n> > " + F + "\n\n"
    "> [!quiz]- Air is mostly `____`, about `____` percent of it.\n> 1. Think of the gas.\n> 2. Then of its share.\n>\n"
    "> > [!answer]-\n> > nitrogen\n> > 78 ± 1\n\n"
    "> [!quiz] The capital of France is `____`.\n> > [!answer]-\n> > Paris\n\n"
    "## Question 3\n\nWhat did you find hardest?\n", encoding="utf-8")
(course / "Quiz Twice.md").write_text(
    "---\ntitle: Quiz Twice\n---\nOne quiz shown twice (plantoir-quiz-twice-7f3a).\n\n![[Quiz Source]]\n\n![[Quiz Source]]\n",
    encoding="utf-8")
(course / "Quiz Code Shown.md").write_text(
    "---\ntitle: Quiz Code Shown\n---\nQuiz syntax shown as indented code, never a quiz (quiz-code-sentinel-7f3a).\n\n"
    "    > [!quiz] Shown as code.\n    > > [!answer]- Answer\n    > > a\n\n"
    "> [!note] How to write one\n>\n>     > [!quiz] Shown as code in a callout.\n>     > > [!answer]- Answer\n>     > > a\n\n"
    "- Step one: type this\n\n      > [!quiz] Shown as code under a list item.\n      > > [!answer]- Answer\n      > > a\n",
    encoding="utf-8")
(course / "Quiz Summary.md").write_text(
    "---\ntitle: Quiz Summary\n---\n> [!quiz] Fill `____` and `____`.\n> > [!answer]-\n> > summary-answer-7f3a\n> > b\n",
    encoding="utf-8")
# #588: a fill-in-the-blank question with ONE blank, on a page of its own so
# Quiz Playground's quizzes and score are not moved.
(course / "Quiz One Blank.md").write_text(
    "---\ntitle: Quiz One Blank\n---\nOne blank (plantoir-quiz-one-blank-7f3a).\n\n"
    "> [!quiz] The capital of France is `____`.\n> > [!answer]-\n> > Paris\n", encoding="utf-8")
# #733: a question long enough to wrap, with a blank on a line after its
# first, and a short-answer question, for what paper gives a blank: about two
# lines, the room above it (browser-checks/quiz_check.mjs).
(course / "Quiz Wrapped Blank.md").write_text(
    "---\ntitle: Quiz Wrapped Blank\n---\nA blank on paper (plantoir-quiz-wrapped-blank-733).\n\n"
    "> [!quiz] In a closed system the total mass of the reactants always equals the total mass of the products, "
    "and chemists call this idea the law of conservation of `____`, which every balanced equation keeps true "
    "from one side to the other.\n> > [!answer]-\n> > mass\n\n"
    "> [!quiz] Name the gas that relights a glowing splint.\n> > [!answer]-\n> > oxygen\n", encoding="utf-8")
(course / "Quiz Read Differently.md").write_text(
    "---\ntitle: Quiz Read Differently\n---\nRead differently by the site (plantoir-quiz-read-differently-644).\n\n"
    "> [!quiz] Which is the right choice?\n> <img alt=\"x>y\" src=\"Media/plantoir-quiz-choice.png\">\n"
    "> - [ ] wrong\n> - [x] right\n", encoding="utf-8")
(course / "Quiz Hidden.md").write_text(
    "---\ntitle: Quiz Hidden\npublish: false\n---\nHidden (plantoir-quiz-hidden-7f3a).\n\n> [!quiz] Broken.\n> - [ ] a\n> - [ ] b\n",
    encoding="utf-8")
(course / "Quiz Source.md").write_text(
    "---\ntitle: Quiz Source\n---\nA quiz to transclude (plantoir-quiz-source-7f3a).\n\n"
    "> [!quiz] Source question: pick the odd number.\n> - [x] 7\n> - [ ] 8\n", encoding="utf-8")
(course / "Quiz Host.md").write_text(
    "---\ntitle: Quiz Host\n---\nA page with its own quiz and another page's (plantoir-quiz-host-7f3a).\n\n"
    "> [!quiz] Host question: pick the even number.\n> - [ ] 7\n> - [x] 8\n\n![[Quiz Source]]\n", encoding="utf-8")
# A tiny image for a choice.
def png(width, height):
    raw = b"".join(b"\x00" + b"\x30\x80\xc0" * width for _ in range(height))
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xffffffff)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)) + \
        chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b"")
(course / "Media").mkdir(exist_ok=True)
(course / "Media" / "plantoir-quiz-choice.png").write_bytes(png(40, 20))
(course / "Quiz Playground.md").write_text(
    "---\ntitle: Quiz Playground\ncodeRunner: true\n---\n"
    "> [!quiz] Simplify $2^3 \\cdot 2^4$.\n> > [!answer]- Answer\n> > $2^7$ | 2^7\n>\n> > [!explain]- Why\n> > playground-explain-7f3a: same base, add the exponents.\n\n"
    "Every kind of self-check question (plantoir-quiz-playground-7f3a).\n\n"
    "> [!quiz] Which graph shows $y = (x-3)^2 + 2$?\n> - [ ] Vertex at $(-3, 2)$\n> - [x] Vertex at $(3, 2)$\n> - [ ] Vertex at $(3, -2)$\n>\n"
    "> > [!explain]- Why\n> > $y = x^2$ shifts right 3 and up 2:\n> > " + F + "functionplot\n> > y = (x-3)^2 + 2\n> > y = x^2\n> > " + F + "\n\n"
    "> [!quiz] Which are prime?\n> - [x] 2\n> - [ ] 4\n> - [x] 5\n> - [ ] 9\n\n"
    "> [!quiz] Water boils at `____` °C at `____` pressure.\n> > [!answer]-\n> > 100 ± 1 | one hundred\n> > sea level | standard | atmospheric\n\n"
    "> [!quiz|shuffle] Which is a factor of $x^2 - 5x + 6$?\n> - [x] $x - 2$\n> - [ ] $x + 2$\n> - [ ] $x + 3$\n> - [ ] $x + 6$\n> - [ ] $x - 6$\n\n"
    "> [!quiz]- Which is the graph of $y = -x^2$?\n> - [ ] Graph A\n>   " + F + "functionplot\n>   ---\n>   alt: an upward parabola\n>   ---\n>   y = x^2\n>   " + F + "\n"
    "> - [x] Graph B\n>   " + F + "functionplot\n>   y = -x^2\n>   " + F + "\n\n"
    "> [!quiz] What does this print?\n> - [x] 5\n>   " + F + "python run\n>   print(2 + 3)\n>   " + F + "\n> - [ ] 6\n> - [ ] A picture\n>   ![a blue box](Media/plantoir-quiz-choice.png)\n>\n"
    "> > [!explain]- Why\n> > Run it yourself:\n> > " + F + "python run\n> > print(2 + 3)\n> > " + F + "\n\n"
    "> [!quiz] Solve $x^2 = 9$.\n> > [!answer]-\n> > ±3 | x = ±3\n\n"
    # Swift to run (#493) in a choice and in an explanation (#563 review S2).
    "> [!quiz] What does this Swift program print?\n> - [x] 6\n>   " + F + "swift run\n>   print(2 * 3)\n>   " + F + "\n"
    "> - [ ] 23\n>\n> > [!explain]- Why\n> > `*` multiplies. Run it:\n> > " + F + "swift run\n> > let n = 2\n> > print(n * 3)\n> > " + F + "\n",
    encoding="utf-8")
QUIZPLANTS
# ---- #519: task boxes students tick, planted for the same build ----
# Task Fixture: every contracts/shared-rules.json -> taskBoxes.itemText case
# in order, each after a "Case n" line (6l reads each box's id back), then a
# Checklist section of its own; Task CRLF: the CR LF case on a page saved with
# CR LF; Task Host: the Checklist transcluded twice, and an item of its own
# (a transcluded box keeps its source page's name, and two copies stay in
# step); Task Twin A and B: two pages alike in every element but their items'
# words, so Quartz's router reuses one's boxes for the other (review F3 - the
# browser check proves the reuse happened before it trusts what it reads);
# Task Printable: a printable page with a task list (what paper shows); Task
# Raw Box: a checkbox the page writes in HTML, which is no task item and is
# left alone (6l must not count it - review F5); Task Loose: a LOOSE list
# (li > p > label > input), where the browser check measures where the box
# sits as it does on the tight ones (#693).
# Removed by restore_hit_fixture.
python3 - "$HIT_COURSE" <<'TASKPLANTS'
import json, sys
from pathlib import Path
course = Path(sys.argv[1])
rules = json.load(open("contracts/shared-rules.json", encoding="utf-8"))["taskBoxes"]
body = "Task boxes planted by verify.sh (plantoir-task-sentinel-7f3a).\n\n## Cases\n\n"
for number, case in enumerate(rules["itemText"]["cases"], start=1):
    if case.get("crlf"):
        continue
    body += f"Case {number}: {case['name']}.\n\n{case['markdown']}\n\n"
body += ("## Checklist\n\n- [ ] Sharpen your pencil\n- [x] Find your notebook\n"
         "- [ ] Read [[Task Host]] before class\n")
(course / "Task Fixture.md").write_text("---\ntitle: Task Fixture\n---\n" + body, encoding="utf-8")
crlf = [case for case in rules["itemText"]["cases"] if case.get("crlf")][0]
(course / "Task CRLF.md").write_bytes(("---\r\ntitle: Task CRLF\r\n---\r\nSaved with CR LF (plantoir-task-crlf-7f3a).\r\n\r\n"
                                       + crlf["markdown"]).encode("utf-8"))
(course / "Task Host.md").write_text(
    "---\ntitle: Task Host\n---\nAnother page's checklist, twice (plantoir-task-host-7f3a).\n\n"
    "- [ ] An item of the host's own\n\n![[Task Fixture#Checklist]]\n\n![[Task Fixture#Checklist]]\n", encoding="utf-8")
for twin in ("A", "B"):
    (course / f"Task Twin {twin}.md").write_text(
        f"---\ntitle: Task Twin {twin}\n---\nA twin page planted by verify.sh.\n\n"
        f"- [ ] Twin {twin} first item\n- [ ] Twin {twin} second item\n", encoding="utf-8")
(course / "Task Raw Box.md").write_text(
    "---\ntitle: Task Raw Box\n---\nA checkbox the page writes itself, not a task item (plantoir-task-raw-7f3a):\n\n"
    "<label><input type=\"checkbox\"> a box of the page's own</label>\n", encoding="utf-8")
(course / "Task Printable.md").write_text(
    "---\ntitle: Task Printable\nprintable: true\n---\nA printable checklist (plantoir-task-printable-7f3a).\n\n"
    "## Before the lab\n\n- [ ] Printable first item\n- [x] Printable second item\n- [ ] Printable third item\n",
    encoding="utf-8")
(course / "Task Loose.md").write_text(
    "---\ntitle: Task Loose\n---\nA loose task list (plantoir-task-loose-7f3a).\n\n"
    "- [ ] Loose first item\n\n- [ ] Loose second item\n", encoding="utf-8")
TASKPLANTS
# ---- #653: text blocks that wrap, planted for the same build ----
# Wrap Fixture: a ```text wrap {2,101} block of 120 lines (a three-digit
# gutter; long lines 2 and 100; line 101 one unbreakable run, a URL; line 102
# led by four spaces and 103 by a tab; 2 and 101 highlighted), a ```text and a
# ```python wrap block that must still scroll, and a flagged block in a folded
# callout, in a list item and in a self-check quiz's explanation (plan review
# finding 6). No codeRunner: a page with one would move 6j's count of pages
# carrying Python. Wrap Plain Twin: the first three blocks with `wrap` taken
# out of each info string, so 6o can compare them byte for byte.
# Removed by restore_hit_fixture.
python3 - "$HIT_COURSE" <<'WRAPPLANTS'
import sys
from pathlib import Path
course = Path(sys.argv[1])
F = "```"
sentence = ("This long line of plain text is the kind a teacher pastes, an error message or a paragraph of sample "
            "output, and it keeps going well past the width of any window so that it has to wrap several times over.")
assert len(sentence) > 200
lines = []
for number in range(1, 121):
    text = f"line {number}"
    if number in (2, 100):
        text = sentence
    if number == 101:
        text = "https://example.com/" + "a" * 400
    if number == 102:
        text = "    " + sentence
    if number == 103:
        text = "\t" + sentence
    lines.append(text)
long_block = "\n".join(lines)
def blocks(flag):
    return (F + "text" + flag + " {2,101}\n" + long_block + "\n" + F + "\n\n"
            + "Plain text that scrolls:\n\n" + F + "text\n" + sentence + "\nshort\n" + F + "\n\n"
            + "Code that scrolls:\n\n" + F + "python" + flag + "\nprint(\"" + sentence + "\")\n" + F + "\n")
(course / "Wrap Fixture.md").write_text(
    "---\ntitle: Wrap Fixture\n---\nText blocks that wrap (plantoir-text-wrap-653).\n\n" + blocks(" wrap") + "\n"
    "> [!note]- Folded\n> " + F + "text wrap\n> " + sentence + "\n> " + F + "\n\n"
    "- A step in a list:\n\n  " + F + "text wrap\n  " + sentence + "\n  " + F + "\n\n"
    "> [!quiz] Which line wraps?\n> - [x] The long one\n> - [ ] The short one\n>\n"
    "> > [!explain]- Why\n> > " + F + "text wrap\n> > " + sentence + "\n> > " + F + "\n",
    encoding="utf-8")
(course / "Wrap Plain Twin.md").write_text(
    "---\ntitle: Wrap Plain Twin\n---\nThe same blocks without the word (plantoir-text-wrap-twin-653).\n\n" + blocks(""),
    encoding="utf-8")
WRAPPLANTS
# ---- #674: the PhET simulation the skill's example and the rendered check name ----
# The repository carries no PhET file (PhET's licence; Russell's ruling of
# 2026-11-13), so the copy comes from the dev cache (fetched once, pinned by
# SHA-256: browser-checks/lib/plant_phet.py) and is planted where the build
# keeps what its pages download (keptDownloads.where): the builds below ask
# PhET nothing. No copy and no network to fetch one: the skill's PhET example
# is left out and 6n's claim for it, and the rendered check's phet row, are
# SKIPS by name; PLANTOIR_REQUIRE_ENGINES makes it a failure.
PHET_COPY_MISSING=""
if ! python3 browser-checks/lib/plant_phet.py check >/dev/null 2>&1; then
  python3 browser-checks/lib/plant_phet.py fetch >/tmp/verify_phet_fetch.log 2>&1 || true
fi
if ! python3 browser-checks/lib/plant_phet.py check >/dev/null 2>&1; then
  PHET_COPY_MISSING="$(tail -1 /tmp/verify_phet_fetch.log 2>/dev/null || echo 'no copy in the dev cache')"
  if [[ -n "${PLANTOIR_REQUIRE_ENGINES:-}" ]]; then
    fail "PhET's simulation for the skill's example and the rendered check (#674): no copy on this Mac and none could be fetched ($PHET_COPY_MISSING), and PLANTOIR_REQUIRE_ENGINES asks for every row"
  else
    skip "PhET's simulation for the skill's example and the rendered check (#674): no copy on this Mac and none could be fetched ($PHET_COPY_MISSING); run python3 browser-checks/lib/plant_phet.py fetch"
  fi
elif python3 browser-checks/lib/plant_phet.py plant "${HOME%/}/Library/Application Support/Plantoir/builds/$(/bin/pwd -P | shasum -a 256 | cut -c1-8)" >/tmp/verify_phet_plant.log 2>&1; then
  pass "PhET's simulation planted where the build keeps its downloads, from the dev cache, its SHA-256 the pinned one: the builds below ask PhET nothing (browser-checks/lib/plant_phet.py, #674)"
else
  PHET_COPY_MISSING="it could not be planted"
  fail "PhET's simulation could not be planted where the build keeps its downloads (#674)"
  cat /tmp/verify_phet_plant.log
fi
export PHET_COPY_MISSING
# ---- #679: the sounds the skill's music example and the rendered check play ----
# The repository carries no sound file, so the copies come from the dev cache
# (fetched once, pinned by SHA-256 in contracts/toolchain.json:
# browser-checks/lib/plant_sounds.py) and are planted where the build keeps
# what its pages download: the builds below ask GitHub nothing. No copy and
# no network: the skill's music example is left out and 6n's claim for it,
# and the rendered check's music rows, are SKIPS by name;
# PLANTOIR_REQUIRE_ENGINES makes it a failure.
SOUNDS_COPY_MISSING=""
if ! python3 browser-checks/lib/plant_sounds.py check >/dev/null 2>&1; then
  python3 browser-checks/lib/plant_sounds.py fetch >/tmp/verify_sounds_fetch.log 2>&1 || true
fi
if ! python3 browser-checks/lib/plant_sounds.py check >/dev/null 2>&1; then
  SOUNDS_COPY_MISSING="$(tail -1 /tmp/verify_sounds_fetch.log 2>/dev/null || echo 'no copy in the dev cache')"
  if [[ -n "${PLANTOIR_REQUIRE_ENGINES:-}" ]]; then
    fail "the sounds for the skill's music example and the rendered check (#679): no copy on this Mac and none could be fetched ($SOUNDS_COPY_MISSING), and PLANTOIR_REQUIRE_ENGINES asks for every row"
  else
    skip "the sounds for the skill's music example and the rendered check (#679): no copy on this Mac and none could be fetched ($SOUNDS_COPY_MISSING); run python3 browser-checks/lib/plant_sounds.py fetch"
  fi
elif python3 browser-checks/lib/plant_sounds.py plant "${HOME%/}/Library/Application Support/Plantoir/builds/$(/bin/pwd -P | shasum -a 256 | cut -c1-8)" >/tmp/verify_sounds_plant.log 2>&1; then
  pass "the sounds planted where the build keeps its downloads, from the dev cache, each SHA-256 the pinned one: the builds below ask GitHub nothing (browser-checks/lib/plant_sounds.py, #679)"
else
  SOUNDS_COPY_MISSING="they could not be planted"
  fail "the sounds could not be planted where the build keeps its downloads (#679)"
  cat /tmp/verify_sounds_plant.log
fi
export SOUNDS_COPY_MISSING
# ---- #596: every example in the page-authoring skill, planted for the same build ----
# The skill's examples are read from the skill ITSELF, so an example edited
# there is the example built here: every ```markdown / ````markdown fence and
# every top-level ```mermaid one becomes a page, "Authoring Example NN" (an
# example that starts with its own settings block keeps it, its title prefixed
# so a class page's or Key Links' title cannot pass for the real thing), plus
# "Authoring Claims" for what the skill's prose claims about maths, money,
# links and callout kinds. Pages the examples link to and the Media files they
# show are planted only when the course has none of that name. Every path is
# listed in /tmp/verify_authoring_planted.txt, which restore_hit_fixture reads.
# 6n reads each back.
python3 - "$HIT_COURSE" support/agent_guidance/skills/plantoir-page-authoring/SKILL.md /tmp/verify_authoring_planted.txt <<'AUTHORPLANTS'
import os, re, struct, sys, zlib
from pathlib import Path
course, skill_path, record = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3])
lines = skill_path.read_text(encoding="utf-8").split("\n")
examples, index = [], 0
while index < len(lines):
    opening = re.match(r"^(`{3,})(markdown|mermaid)\s*$", lines[index])
    if not opening:
        index += 1
        continue
    fence, kind, body = opening.group(1), opening.group(2), []
    index += 1
    while index < len(lines) and lines[index] != fence:
        body.append(lines[index])
        index += 1
    index += 1
    text = "\n".join(body)
    examples.append("```mermaid\n" + text + "\n```" if kind == "mermaid" else text)
planted = []
def plant(relative, data):
    path = course / relative
    path.parent.mkdir(parents=True, exist_ok=True)
    if isinstance(data, bytes):
        path.write_bytes(data)
    else:
        path.write_text(data, encoding="utf-8")
    planted.append(relative)
for number, text in enumerate(examples, start=1):
    name = f"Authoring Example {number:02d}"
    if os.environ.get("PHET_COPY_MISSING") and "```phet" in text:
        # No copy of the simulation on this Mac (#674): a build of this
        # example would have to download it, and stops without the internet.
        continue
    if os.environ.get("SOUNDS_COPY_MISSING") and "```abc" in text:
        # No copy of the sounds on this Mac (#679): the same.
        continue
    if text.startswith("---\n"):
        page = re.sub(r"^title: (.*)$", lambda m: f"title: {name} - {m.group(1)}", text, count=1, flags=re.M)
        if page == text:
            page = text.replace("---\n", f"---\ntitle: {name}\n", 1)
    else:
        page = f"---\ntitle: {name}\n---\n{text}"
    plant(f"{name}.md", page + "\n")
plant("Authoring Claims.md",
      "---\ntitle: Authoring Claims\n---\n"
      "> [!definition] Slope\n> plantoir-authoring-unknown-kind-7f3a\n\n"
      "Money: it costs $5 and $10 today (plantoir-authoring-money-7f3a).\n\n"
      "Escaped: it costs \\$5 and \\$10 today (plantoir-authoring-escaped-7f3a).\n\n"
      "Spaced: $ x + 1 $ (plantoir-authoring-spaced-7f3a).\n\n"
      "Markdown link: [practice](Slope Practice.md) (plantoir-authoring-mdlink-7f3a).\n")
existing = {path.stem.lower() for path in course.rglob("*.md")}
stubs = {"Slope": "The slope stub (plantoir-authoring-slope-7f3a).\n\n## Finding the slope from two points\n\nRise over run.\n"}
for name in ("Rate of Change", "Slope Warm-Up", "Slope Practice", "How This Class Works", "How Marks Work", "Getting Help"):
    stubs[name] = "A page the page-authoring skill's examples link to.\n"
for name, body in stubs.items():
    if name.lower() not in existing:
        plant(f"{name}.md", f"---\ntitle: {name}\n---\n{body}")
def png(width, height):
    raw = b"".join(b"\x00" + b"\x20\x60\xc0" * width for _ in range(height))
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xffffffff)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)) + \
        chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b"")
if not (course / "Media" / "cell-diagram.png").exists():
    plant("Media/cell-diagram.png", png(40, 20))
if not (course / "Media" / "Unit 2 Review.pdf").exists():
    plant("Media/Unit 2 Review.pdf",
          b"%PDF-1.1\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj 2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj "
          b"3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n")
# #487: the skill's circuit example names "RC charging.txt".
if not (course / "Media" / "RC charging.txt").exists():
    sys.path.insert(0, "browser-checks/lib")
    import plant_rendered
    plant("Media/RC charging.txt", plant_rendered.CIRCUIT_TEXT)
# #578: the skill's GeoGebra example names "Slope Angle Conjecture.ggb",
# found in Media by its name. A copy of the planted fixture sketch with its
# own id, so the fixture's file is still in the site once (6i-g).
if not (course / "Media" / "Slope Angle Conjecture.ggb").exists():
    import io, zipfile
    fixture = course / "Investigations" / "GeoGebra Fixture Lines.ggb"
    made = io.BytesIO()
    with zipfile.ZipFile(fixture) as source, zipfile.ZipFile(made, "w", zipfile.ZIP_DEFLATED) as sketch:
        for name in source.namelist():
            data = source.read(name)
            if name == "geogebra.xml":
                data = data.replace(b"plantoir-verify-578", b"plantoir-verify-578-authoring")
            sketch.writestr(name, data)
    plant("Media/Slope Angle Conjecture.ggb", made.getvalue())
# #691: the skill's 3D model example names two files in Media: cubes, made by
# the code the build's own tests use.
sys.path.insert(0, "scripts")
import model_samples
for name, data in (("phone-stand.stl", model_samples.binary_stl()), ("robot.glb", model_samples.glb())):
    if not (course / "Media" / name).exists():
        plant(f"Media/{name}", data)
record.write_text("\n".join(planted) + "\n", encoding="utf-8")
print(f"   planted {len(examples)} examples from the page-authoring skill")
AUTHORPLANTS

# ---- #545: My Progress, planted for the same build ----
# Progress Fixture: four items under its success criteria (one the teacher
# wrote ticked, `[x]`, which counts as done until a student unticks it - Q5;
# one under a deeper `### Tests of success:`, and - #603 - the teacher's `[x]`
# under `### Knowledge and Understanding`), one before any heading and one after the
# section - which do not count - linked from Unit 1, Day 2, whose file is
# put back by restore_hit_fixture. Other pages of the section may have
# success criteria too (a real course does), so 6m and the browser check
# assert on this page's own row and work every total out from the manifest.
PROGRESS_CLASS_BACKUP="$(mktemp -t plantoir-progress-class)"
cp "$HIT_COURSE/section1/All Classes/Unit 1, Day 2.md" "$PROGRESS_CLASS_BACKUP"
cat > "$HIT_COURSE/Progress Fixture.md" <<'PROGRESSFIXTURE'
---
title: Progress Fixture
---
A page planted for the My Progress check (plantoir-progress-sentinel-545).

- [ ] Not counted: before any heading

## Success criteria

- [ ] I can name a variable
- [ ] I can print a value

### Knowledge and Understanding

- [x] I can comment my code

### Tests of success:

- [ ] I can read an error message

## Practice

- [ ] Not counted: after the section
PROGRESSFIXTURE
printf '\n- [[Progress Fixture]]\n' >> "$HIT_COURSE/section1/All Classes/Unit 1, Day 2.md"

# ---- #793: a hidden lesson for the map Plantoir shows on the Coverage tab ----
# Not yet published, linked from the same class page (put back by
# restore_hit_fixture with it), and transcluding Z1.1, #569's planted
# expectation, which nothing else addresses: so the site's map shows Z1.1 as
# not yet addressed while the map as if every page were published shows it
# addressed once. The #333 finding names this link too, which is true.
printf -- '---\ntitle: Coverage Tab Hidden\npublish: false\n---\nA lesson planted by verify.sh for #793, not yet published.\n\n![[Z1.1]]\n' \
  > "$HIT_COURSE/Discussions/Coverage Tab Hidden.md"
printf '\n- [[Coverage Tab Hidden]]\n' >> "$HIT_COURSE/section1/All Classes/Unit 1, Day 2.md"

STAMP_FILE="$(mktemp -t cq4t-stamp)"
# Whether the course had its link before this run: a brand-new working copy
# has none, and that is the run where the launcher's clear used to take the
# saved copy planted above (#789). Said in the check after the build.
if [[ -L "courses/EXC2O/.merged_output" ]]; then
  GEOGEBRA_LINK_BEFORE="a course already linked"
else
  GEOGEBRA_LINK_BEFORE="a course with no link yet"
fi
echo ""
echo "🚦 Running: ./preview.sh EXC2O 1 --image $DEV_TEST_IMAGE --full-rebuild --build-only"
echo "   (full rebuild ensures the Quartz scaffold comes from the dev-test image)"
echo ""
# Kept as a transcript too (`script` keeps the terminal the launcher needs and
# passes its exit status through), so 6h can read what the build SAID - the
# printPdfNotFound finding for the planted page whose PDF is missing (#454).
if script -q /tmp/verify_main_build.log ./preview.sh EXC2O 1 --image "$DEV_TEST_IMAGE" --full-rebuild --build-only; then
  pass "preview.sh completed against $DEV_TEST_IMAGE"
else
  fail "preview.sh exited non-zero"
fi
# The geogebra.org sketch's saved copy planted in stage 4 is still where the
# build keeps it. The launcher links the course before it builds, and that
# link used to clear the copy with the built sites whenever the course had
# no link yet, which is every first run in a new working copy; the build then
# asked geogebra.org for a sketch it does not have, and 6i-g failed for a
# reason it could not name (#789, buildOutputLocation.keptCopiesSurviveTheClear).
if [[ -n "$GEOGEBRA_SEED_KEY" && -f "$GEOGEBRA_CACHE_DIR/$GEOGEBRA_SEED_KEY.ggb" && -f "$GEOGEBRA_CACHE_DIR/$GEOGEBRA_SEED_KEY.json" ]]; then
  pass "the saved copy of a geogebra.org sketch survived the launcher linking $GEOGEBRA_LINK_BEFORE (#789)"
else
  fail "the saved copy of a geogebra.org sketch planted before the build is gone after the launcher linked $GEOGEBRA_LINK_BEFORE (#789)"
fi
# The workspace that run made publishes every address on this Mac only
# (#684): eight bindings, each [127.0.0.1]. A workspace made before #684
# reads [] for each - an EMPTY host address, which is every interface.
_bindings="$(docker inspect -f '{{range $p, $b := .HostConfig.PortBindings}}{{range $b}}[{{.HostIp}}]{{end}}{{end}}' "$CONTAINER_NAME" 2>/dev/null)"
if [[ "$_bindings" == "$(printf '[127.0.0.1]%.0s' 1 2 3 4 5 6 7 8)" ]]; then
  pass "the folder's website builder publishes all eight preview addresses on this Mac only (#684)"
else
  fail "the folder's website builder publishes its preview addresses as '$_bindings', not on 127.0.0.1 alone (#684)"
fi
# Nothing Node printed reached the console (#640). On Node 22 every Quartz
# build printed "(node:N) [DEP0040] DeprecationWarning: The `punycode` module
# is deprecated" until build_site.py's node_environment silenced it -
# machinery in the teacher's console (CLAUDE.md rule 1). The match is Node's
# own "[DEP" code prefix rather than the word "DeprecationWarning", which the
# course's own pages or a future message could legitimately carry, and which
# says nothing about which deprecation it was.
if grep -q '\[DEP[0-9]' /tmp/verify_main_build.log; then
  fail "The build printed a Node deprecation into the console: $(grep -o '\[DEP[0-9]*\][^(]*' /tmp/verify_main_build.log | sort -u | head -3 | tr '\n' ' ')(#640)"
else
  pass "The build printed no Node deprecation into the console (#640)"
fi

# The course's files the main build carried (#901): one PLANTOIR_SITE_FILES:
# line, Plantoir's emitter, and neither safety count above zero - a file a
# page needed that the emitter left out, or one it carried that no page
# names, is the emitter's fault, which the safety net must not hide. A build
# that could not write the emitter's side file fails too
# (siteFiles.sideFile.whenMissing), as every put-back does.
if python3 - /tmp/verify_main_build.log contracts/shared-rules.json <<'SITEFILESPY'
import json, re, sys
said = open(sys.argv[1], encoding="utf-8", errors="ignore").read()
words = json.load(open(sys.argv[2], encoding="utf-8"))["siteFiles"]["words"]
if words["sideFileNotWritten"] in said:
    print("   the build could not write the site's side file (siteFiles.words.sideFileNotWritten)")
    sys.exit(1)
lines = re.findall(r"PLANTOIR_SITE_FILES: (\{[^\r\n]*\})", said)
if len(lines) != 1:
    print(f"   the main build printed {len(lines)} PLANTOIR_SITE_FILES: lines, not one")
    sys.exit(1)
marker = json.loads(lines[0])
wrong = []
if marker.get("assetsEmitter") != "plantoir":
    wrong.append(f"assetsEmitter {marker.get('assetsEmitter')}")
for key in ("putBack", "putBackFailed", "unreferenced", "takenOut"):
    if marker.get(key):
        wrong.append(f"{key} {marker[key]}")
if wrong:
    print("   " + ", ".join(wrong))
    sys.exit(1)
print(f"   carried {marker['carried']}, left off {marker['leftOff']}")
SITEFILESPY
then
  pass "the main build's site carries only the files its published pages use: Plantoir's emitter, nothing put back, nothing unreferenced, nothing taken out (#901)"
else
  fail "the main build's site files: see the line above (#901)"
fi

# -------------------- 6. Post-flight checks --------------------
SITE_PUBLIC="courses/EXC2O/.merged_output/section1/public"
SITE_INDEX="$SITE_PUBLIC/index.html"
if [[ -f "$SITE_INDEX" && "$SITE_INDEX" -nt "$STAMP_FILE" ]]; then
  pass "Built site is present and freshly generated ($SITE_INDEX)"
else
  fail "Built site missing or stale at $SITE_INDEX"
fi
rm -f "$STAMP_FILE"

# -------------------- 6a. The built site is OUTSIDE the working folder ------
# The site above was read through `courses/EXC2O/.merged_output`, which is a
# LINK. Checked here because every other check in this file would pass just as
# happily with a real folder in the old place — and the whole point of the
# change is that the bytes are not in the working folder any more.
EXPECTED_BUILD_ROOT="${HOME%/}/Library/Application Support/Plantoir/builds/$(/bin/pwd -P | shasum -a 256 | cut -c1-8)"
LINK_TARGET="$(readlink courses/EXC2O/.merged_output 2>/dev/null || true)"
if [[ -L "courses/EXC2O/.merged_output" && "$LINK_TARGET" == "$EXPECTED_BUILD_ROOT/EXC2O" ]]; then
  pass "The built site is kept outside the working folder ($LINK_TARGET)"
else
  fail "courses/EXC2O/.merged_output is not a link to $EXPECTED_BUILD_ROOT/EXC2O (it is: ${LINK_TARGET:-a real folder})"
fi

# -------------------- 6a2. Which file each page came from (#518) ------
# The build's .page-sources.json, beside public/, read against what Quartz
# actually wrote: every address a page students see is listed under must be a
# page of this site, and every file named must be in the course folder. This
# measures the build's slug rule against Quartz itself.
if python3 "scripts/$(ran_by_name test_page_sources.py)" --site "courses/EXC2O/.merged_output/section1" "courses/EXC2O" >/tmp/verify_page_sources_site.log 2>&1; then
  pass "The build's list of which file each page came from matches the pages Quartz wrote ($(tail -1 /tmp/verify_page_sources_site.log), #518)"
else
  fail "The build's list of which file each page came from does not match the site (#518)"
  cat /tmp/verify_page_sources_site.log
fi

# -------------------- 6b. The site wears Plantoir's icon, not Quartz's --------------------
# Two halves that fail independently: the FILES have to be emitted (static/ by
# the Static emitter, the root copy by the Assets emitter out of content/), and
# the PAGE has to link them. A site can have all four files and still show the
# Quartz logo if Head.tsx did not make it into the image.
if [[ -f "$SITE_INDEX" ]]; then
  ICON_OK="true"
  for asset in static/icon.svg static/favicon.ico static/apple-touch-icon.png static/icon.png favicon.ico; do
    if [[ ! -f "$SITE_PUBLIC/$asset" ]]; then
      fail "Built site is missing $asset"
      ICON_OK="false"
    fi
  done
  # The root favicon.ico and quartz/static/icon.png must be OURS, byte for byte.
  # Note what this does NOT prove: build_site.py looks for support/favicon
  # relative to the container's WORKDIR before /opt/support/favicon, and when
  # verify.sh runs, that WORKDIR *is* this repo — so these two lines compare
  # the working tree with itself. What proves the IMAGE carries the right
  # bytes is the four check_baked lines above; a teacher's working folder has
  # .toolchain/support rather than support/, so it correctly falls through to
  # the baked copy.
  for pair in "favicon.ico:favicon.ico" "static/icon.png:icon.png"; do
    built="$SITE_PUBLIC/${pair%%:*}"
    source_file="support/favicon/${pair##*:}"
    if [[ -f "$built" ]] && ! cmp -s "$built" "$source_file"; then
      fail "$built is not $source_file — the site is carrying a different icon"
      ICON_OK="false"
    fi
  done
  for needle in 'static/icon.svg' 'static/favicon.ico' 'apple-touch-icon'; do
    if ! grep -q "$needle" "$SITE_INDEX"; then
      fail "index.html does not link $needle"
      ICON_OK="false"
    fi
  done
  [[ "$ICON_OK" == "true" ]] && pass "Built site carries and links the Plantoir icon (tab, root, Apple touch)"
fi

# -------------------- 6h. The How I Teach page never reaches the site (#209) ----
# The pages planted before the build above, looked for by their WORDS across
# everything the site serves. Two halves that fail independently: the two
# reserved pages must be nowhere, and the look-alike MUST be there — a site
# that built nothing would pass the first half alone.
HIT_OK="true"
if [[ -d "$SITE_PUBLIC" ]]; then
  for sentinel in plantoir-hit-sentinel-course-7f3a plantoir-hit-sentinel-section-7f3a \
                  plantoir-kept-sentinel-section-7f3a plantoir-kept-sentinel-folder-7f3a \
                  plantoir-kept-sentinel-inside-7f3a; do
    if grep -rIliq -- "$sentinel" "$SITE_PUBLIC"; then
      fail "A How I Teach page or a copy kept by Undo reached the built site: '$sentinel' is in $(grep -rIli -- "$sentinel" "$SITE_PUBLIC" | head -3 | tr '\n' ' ')"
      HIT_OK="false"
    fi
  done
  if ! grep -rIliq -- plantoir-hit-sentinel-lookalike-7f3a "$SITE_PUBLIC"; then
    fail "The look-alike page 'How I Teach 1' is missing from the built site — it is an ordinary page and must be published (without it the check above proves nothing)"
    HIT_OK="false"
  fi
else
  fail "No built site at $SITE_PUBLIC to check for How I Teach pages"
  HIT_OK="false"
fi
if python3 - "$HIT_COURSE/course_config.json" <<'PY'
import json, sys
config = json.load(open(sys.argv[1], encoding="utf-8"))
listed = [n for n in config.get("shared_files", []) + config.get("per_section_files", [])
          if n.lower() in ("how i teach.md",)]
listed += [n for n in config.get("shared_folders", []) + config.get("per_section_folders", [])
           + config.get("expandable", []) if n.startswith("Plantoir Verify (kept by Undo)")]
sys.exit(1 if listed else 0)
PY
then :; else
  fail "The course's settings still list a How I Teach page, or a folder kept by Undo, after a build — preflight did not drop it"
  HIT_OK="false"
fi
for planted in "$HIT_COURSE/How I Teach.md" "$HIT_COURSE/section1/HOW I TEACH.md" \
               "$HIT_COURSE/section1/index (kept by Undo).md" "$HIT_COURSE/Discussions/Plantoir Verify (kept by Undo) 2.md" \
               "$HIT_COURSE/Plantoir Verify (kept by Undo)/Plantoir Verify Old Page.md" \
               "$HIT_COURSE/section1/Plantoir Verify (kept by Undo) 2/Plantoir Verify Old Page.md" \
               "$HIT_COURSE/Discussions/Plantoir Verify (kept by Undo)/Plantoir Verify Old Page.md"; do
  if [[ ! -f "$planted" ]]; then
    fail "The build removed the teacher's own $planted — only the site's copy may ever be removed"
    HIT_OK="false"
  fi
done
[[ "$HIT_OK" == "true" ]] && pass "No How I Teach page and no page or folder kept by Undo reaches the built site, the look-alike does, and the teacher's own pages are untouched (#209, #1068)"

# ---- 6h, continued: an overall expectation's backlinks (#505) ----
# The two pages planted above, read from the built pages. The "When did we do
# this?" panel on the overall page A2 must name each exactly once - the page
# that links only A2.1 (aggregated) and the page that links A2 and A2.1
# (de-duplicated) - and the panel on A2.1 must name each once (unchanged).
# Counted inside the panel only, so a title shown anywhere else on the page
# cannot make it pass. Before #505 the A2 page had no panel at all.
if python3 - "$SITE_PUBLIC" <<'OVERALLCHECK'
import glob, sys
public = sys.argv[1]
sentinels = {"plantoir-overall-both-7f3a": "the page linking A2 and A2.1",
             "plantoir-overall-specific-7f3a": "the page linking only A2.1"}
heading = "When did we do this?"
problems = []
overall = glob.glob(public + "/Curriculum/A2.-*.html")
pages = {"the overall expectation A2": overall[0] if len(overall) == 1 else None,
         "the specific expectation A2.1": public + "/Curriculum/A2.1.html"}
for what, path in pages.items():
    if path is None:
        problems.append(f"{what}: expected one built page Curriculum/A2.-*.html, found {len(overall)}")
        continue
    try:
        html = open(path, encoding="utf-8").read()
    except OSError:
        problems.append(f"{what}: no built page at {path}")
        continue
    start = html.find('class="backlinks')
    if start < 0:
        problems.append(f'{what}: no "{heading}" panel on {path}')
        continue
    end = html.find("</ul>", start)
    panel = html[start:end if end > start else len(html)]
    if heading not in panel:
        problems.append(f'{what}: the panel on {path} has no "{heading}" heading')
    for sentinel, planted in sentinels.items():
        count = panel.count(sentinel)
        if count != 1:
            problems.append(f"{what}: {planted} is listed {count} time(s) in the panel on {path}, not once")
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
OVERALLCHECK
then
  pass "An overall expectation's page lists the pages of its specific expectations, a page linking both is listed once, and the specific expectation's page is unchanged (#505)"
else
  fail "An overall expectation's \"When did we do this?\" panel is wrong (#505) - see the lines above"
fi

# ---- 6h, continued: a % in an expectation's name (#569) ----
# The build above passed with the planted "Z1. Planted 100% Overall" page in
# the curriculum folder; before #569 it stopped there. The coverage map's chip
# must link Quartz's own slug, and that page must be in the site.
if [[ -f "$SITE_PUBLIC/Curriculum-Coverage.html" ]] \
   && grep -Fq 'Curriculum/Z1.-Planted-100-percent-Overall"' "$SITE_PUBLIC/Curriculum-Coverage.html" \
   && [[ -f "$SITE_PUBLIC/Curriculum/Z1.-Planted-100-percent-Overall.html" ]]; then
  pass "A % in an expectation's file name builds, and the coverage map links the page Quartz serves (#569)"
else
  fail "The coverage map's link to a page named with % is wrong, or the page is missing (#569): $SITE_PUBLIC/Curriculum-Coverage.html, $SITE_PUBLIC/Curriculum/Z1.-Planted-100-percent-Overall.html"
fi

# ---- 6h, continued: the map for the Coverage tab, beside the site (#793) ----
# Read straight after the main build, before any later build replaces it.
# The planted hidden lesson addresses Z1.1: the site's own map, unchanged,
# shows it not yet addressed, and the map as if every page were published,
# beside public/, shows it addressed once, links it, and is this build's.
if python3 - "courses/EXC2O/.merged_output/section1" "$SITE_PUBLIC/Curriculum-Coverage.html" <<'COVERAGETABPY'
import json, sys
from pathlib import Path
section, site_map = Path(sys.argv[1]), Path(sys.argv[2])
problems = []
folder = section / ".coverage-tab"
try:
    record = json.loads((folder / "about.json").read_text(encoding="utf-8"))
except (OSError, ValueError) as error:
    print(f"   no readable about.json beside the site: {type(error).__name__}")
    sys.exit(1)
owner = (section / ".build-id").read_text(encoding="utf-8").strip()
if record.get("version") != 1 or record.get("buildId") != owner:
    problems.append(f"the record is not this build's (buildId {record.get('buildId')!r}, .build-id {owner!r})")
page = folder / str(record.get("page"))
text = page.read_text(encoding="utf-8") if page.is_file() else ""
if not text:
    problems.append(f"the page about.json names is not there: {record.get('page')!r}")
if 'aria-label="Z1.1, addressed once"' not in text:
    problems.append("the tab's map does not show Z1.1 addressed once")
if f'href="plantoir-coverage:open/{owner}/0/Z1.1"' not in text:
    problems.append("the tab's map does not link Z1.1 as plantoir-coverage:open/<buildId>/0/Z1.1")
if record.get("hiddenPagesCounted", 0) < 1:
    problems.append("the record counts no page students cannot see yet")
if "<script" in text.lower() or "https:" in text.lower():
    problems.append("the tab's map carries a script or an outside reference")
site = site_map.read_text(encoding="utf-8") if site_map.is_file() else ""
if 'aria-label="Z1.1, not yet addressed"' not in site:
    problems.append("the site's own map does not show Z1.1 not yet addressed: it counted a hidden page")
public = section / "public"
if list(public.rglob(".coverage-tab")):
    problems.append("the site holds a .coverage-tab folder")
for built in public.rglob("*.html"):
    if "plantoir-coverage" in built.read_text(encoding="utf-8", errors="replace"):
        problems.append(f"a page of the site names plantoir-coverage: {built.relative_to(public)}")
        break
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
COVERAGETABPY
then
  pass "The map for the Coverage tab is beside the site, this build's, counts the hidden lesson the site's map does not, and is nowhere in the site (#793)"
else
  fail "The map for the Coverage tab is missing, wrong or inside the site (#793) - see the lines above"
fi

# ---- 6h, continued: a folder page's table of contents (#520) ----
# EXC2O's own Curriculum/index.md says enableToc: true and has headings of its
# own; Quartz renders a folder's index with the folder-page layout, whose
# right column was empty, so it showed no table of contents. Counted inside
# the table of contents only: two entries or more.
if python3 - "$SITE_PUBLIC/Curriculum/index.html" <<'TOCCHECK'
import re, sys
try:
    html = open(sys.argv[1], encoding="utf-8").read()
except OSError as error:
    print(f"   no built page: {error}")
    sys.exit(1)
start = html.find('class="toc')
if start < 0:
    print(f"   no table of contents on {sys.argv[1]}")
    sys.exit(1)
end = html.find("</ul>", start)
# One <li class="depth-N"> per heading; Quartz adds an empty "overflow-end" item.
entries = len(re.findall(r'<li class="depth-', html[start:end if end > start else len(html)]))
print(f"   table of contents entries: {entries}")
sys.exit(0 if entries >= 2 else 1)
TOCCHECK
then
  pass "A curriculum folder's index page shows its table of contents (#520)"
else
  fail "A curriculum folder's index page shows no table of contents, or one with fewer than two entries (#520) - see the line above"
fi

# ---- 6h, continued: printable pages (#454) ----
# The pages planted with the How I Teach ones, read from the site the launcher
# just built. Checked here, before the plants are taken away below.
#
# THE COMPATIBILITY CHECK is the second one: the planted "Printable Not
# Opted" page is the worksheet with only `printable: true` taken out, and it
# must carry none of the print markup - its date line exactly the plain one
# every page had before #454, no meta-line wrapper, no print style, no button.
# Its PRINT is not unchanged since #501: the shared index.css carries one
# print block for every page that is not printable, checked here by its text
# and on paper by browser-checks/print_plain_page.mjs below.
if python3 - "$SITE_PUBLIC" "$HIT_COURSE" /tmp/verify_main_build.log <<'PY'
import hashlib, html, json, re, sys
from pathlib import Path
public, course, log = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3])
sys.path.insert(0, "scripts")
import contracts, print_settings, toolchain_paths
toolchain_paths.CONTRACTS_DIR = Path("contracts")
contracts.reset_cache()
problems = []
def page(name):
    path = public / name
    if not path.is_file():
        problems.append(f"{name} was not built")
        return ""
    return path.read_text(encoding="utf-8")

worksheet = page("Printable-Fixture.html")
match = re.search(r'<div class="plantoir-meta-line" data-plantoir-printable="true" data-settings="([^"]*)"', worksheet)
if not match:
    problems.append("the printable page has no Print button line")
else:
    settings = json.loads(html.unescape(match.group(1)))
    config = json.load(open(course / "course_config.json", encoding="utf-8"))
    expected = print_settings.compose(config, "EXC2O")
    if settings["corners"] != expected:
        problems.append(f"the printable page's corners {settings['corners']} are not {expected}")
for needle in ('class="plantoir-print-button"', 'data-mode="questionsOnly"', 'data-mode="answersOnly"',
               'data-mode="withAnswersAtTheEnd"', 'value="landscape"', 'Plantoir LM Roman',
               'id="plantoir-print-page"', "@top-left"):
    if needle not in worksheet:
        problems.append(f"the printable page lacks {needle}")

# #498: the Curriculum connection stays on the page on SCREEN - it is left off
# paper by the page's print code when the page loads, and the build adds no
# mark of its own (print_handout.mjs below checks the printing itself).
if worksheet and ('id="curriculum-connection"' not in worksheet or "plantoir-curriculum-sentinel-7f3a" not in worksheet):
    problems.append("the worksheet's Curriculum connection is not on the page on screen (#498)")
in_a_box = page("Printable-Folded.html")
if not re.search(r'class="callout info is-collapsible is-collapsed".*?<p>Curriculum connection ?</p>.*?data-url="B1.3".*?plantoir-curriculum-sentinel-7f3a.*?</blockquote>.*?plantoir-after-box',
                 in_a_box, re.S):
    problems.append("a Curriculum connection folded into a box is not on the page as a folded box holding its expectation (#1070)")
# Ruling 234.3: the end of each connection reaches the page, straight after the
# expectation above it and before the teacher's own words.
listed = page("Printable-Listed.html")
end_of_one = r'data-url="{}"(?:(?!data-plantoir-curriculum-end|{}).)*<div data-plantoir-curriculum-end[^>]*></div>(?:(?!data-plantoir-curriculum-end).)*?{}'
for expectation, words in (("B1.3", "plantoir-listed-sentence"), ("B1.2", "plantoir-listed-goggles")):
    if not re.search(end_of_one.format(re.escape(expectation), words, words), listed, re.S):
        problems.append(f"the end of the Curriculum connection showing {expectation} is not on the printable page between it and the teacher's words (#1070)")
# The end mark (data-plantoir-curriculum-end, #1070) is the build's own; the
# mark on the connection itself is the print code's.
if re.search(r"data-plantoir-curriculum(?!-end\b)", worksheet):
    problems.append("the build marked the Curriculum connection itself; the page's print code does that, on printable pages only (#498)")

plain = page("Printable-Not-Opted.html")
for needle in ("plantoir-meta-line", "plantoir-print", "data-plantoir", "@page"):
    if needle in plain:
        problems.append(f"the page that did not opt in carries {needle!r}: pages that do not ask to print must be unchanged")
if plain and not re.search(r'</h1><p show-comma="[a-z]+" class="content-meta">', plain):
    problems.append("the page that did not opt in does not have the plain date line straight after its title")

# #501: its print changes only through the shared stylesheet - the one block
# (printablePages.everyOtherPage) that takes the sidebars away under ⌘P on
# every page that is not printable, as the site's minifier writes it.
every_other = contracts.section("shared-rules", "printablePages", "everyOtherPage")
minified = every_other["scope"] + " " + every_other["hidden"][0].replace(" > ", ">") + "{display:none!important"
stylesheet = public / "index.css"
if not stylesheet.is_file() or minified not in stylesheet.read_text(encoding="utf-8"):
    problems.append(f"index.css lacks the print block for pages that are not printable ({minified}, #501)")

pin = [p for p in json.load(open("contracts/toolchain.json"))["pins"] if p["pin"] == "pagedjs"][0]
engine = public / "static" / "pagedjs" / "paged.min.js"
if not engine.is_file() or hashlib.sha256(engine.read_bytes()).hexdigest() != pin["fileSha256"]:
    problems.append("the site does not carry the pinned print engine at static/pagedjs/paged.min.js")
for path in public.rglob("*"):
    if "pagedjs" in path.parts:
        continue  # the engine's own text names its home page; it is never fetched from there
    if path.suffix in (".html", ".js", ".css") and re.search(r"https?://[^\"' ]*pagedjs", path.read_text(encoding="utf-8", errors="ignore")):
        problems.append(f"{path.name} loads the print engine from the network")

handout = page("Printable-PDF-Fixture.html")
link = re.search(r'<a class="plantoir-print plantoir-print-pdf" href="([^"]+)" target="_blank"', handout)
if not link:
    problems.append("the page with its own PDF has no link to it")
else:
    served = (public / link.group(1)).resolve()
    source = course / "Media" / "plantoir-print-fixture & key.pdf"
    if not served.is_file() or served.read_bytes() != source.read_bytes():
        problems.append(f"the PDF link {link.group(1)} does not lead to the teacher's PDF")
if "plantoir-print-menu" in handout:
    problems.append("the page with its own PDF still offers the generated handout's menu")

missing = page("Printable-Bad-PDF.html")
if 'class="plantoir-print-button"' not in missing:
    problems.append("the page whose PDF is missing did not fall back to the generated handout")
said = log.read_text(encoding="utf-8", errors="ignore") if log.is_file() else ""
if not re.search(r'PLANTOIR_HEALTH: \{"name": "printPdfNotFound"[^\n]*Printable Bad PDF', said):
    problems.append("the build did not report the missing PDF as a folder problem naming the page")

for planted in (course / ".claude", course / ".agents"):
    if planted.exists():
        problems.append(f"the build wrote {planted} into the course; guidance belongs at the working folder's root")

for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
PY
then
  pass "printable pages: the worksheet carries its corners and menu, a page that did not opt in carries no print markup at all (its print changes only through the shared stylesheet, #501), the engine is the pinned one served locally, a page's own PDF is linked byte for byte, and a missing PDF falls back and is reported (#454)"
else
  fail "printable pages: one of the checks above failed (#454)"
fi


# ---- 6i. Diagrams and graphs (#485 E1), as the build left them ----
# The planted Figures Fixture: every drawing is an SVG with a viewBox in the
# page; the one TeX cannot draw is the sentence a student reads, and a folder
# problem naming the page and the line of the teacher's file; the site
# carries exactly the faces its drawings name and the pinned function-plot,
# served by itself; the page's description is the words, not the lettering of
# its drawings; a hidden page's graph is nowhere.
cp "$SITE_PUBLIC/Help-Sessions.html" /tmp/verify_untouched_page.html 2>/dev/null || true
if python3 - "$SITE_PUBLIC" /tmp/verify_main_build.log "$HIT_COURSE/Figures Fixture.md" <<'FIGPY'
import hashlib, html, json, re, sys
from pathlib import Path
public, log, planted = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3])
problems = []
page_path = public / "Figures-Fixture.html"
page = page_path.read_text(encoding="utf-8") if page_path.is_file() else ""
if not page:
    problems.append("Figures-Fixture.html was not built")
figures = re.findall(r'<figure class="pl-figure pl-(tikz|functionplot)( pl-figure-failed)?"[^>]*>(.*?)</figure>', page, re.S)
fences = sum(1 for line in planted.read_text(encoding="utf-8").splitlines() if re.match(r"^[ >]*(?:(?:[-*+]|[0-9]+[.)])[ \t]+)?```(tikz|functionplot)\s*$", line))
if len(figures) != fences:
    problems.append(f"{len(figures)} figures on the page for {fences} fences")
drawn = [body for engine, failed, body in figures if engine == "tikz" and not failed]
if len(drawn) != 7 or any(not re.search(r'<svg[^>]*viewBox="', body) for body in drawn):
    problems.append(f"{len(drawn)} TikZ drawings on the page, not 7 each with a viewBox")
failed = [body for engine, failed, body in figures if failed]
if len(failed) != 2 or "This diagram couldn" not in failed[0] or "This graph couldn" not in failed[1]:
    problems.append("the two figures that cannot be drawn do not say so in the contract's words")
if not re.search(r'style="fill:\s*red;?"', page):
    problems.append("the red label kept no colour of its own (Quartz greys every svg text)")
if not any(engine == "functionplot" and not failed and "a bullet" in body and "pl-plot" in body for engine, failed, body in figures):
    problems.append("the graph opened on a bullet's own line was not placed to be drawn (E1 review S1)")
if page.count("static/tikz/fonts.css") != 1:
    problems.append(f"the faces are linked {page.count('static/tikz/fonts.css')} times, not once")
ids = re.findall(r'\bid="(pgf[^"]+)"', page)
if len(ids) != len(set(ids)):
    problems.append("two drawings on the page share an element id (review N5)")
description = re.search(r'<meta name="description" content="([^"]*)"', page)
if not description or html.unescape(description.group(1)) != "Diagrams and graphs planted by verify.sh (plantoir-figures-sentinel-7f3a).":
    problems.append(f"the page's description is not its words: {description and description.group(1)!r}")
said = log.read_text(encoding="utf-8", errors="ignore") if log.is_file() else ""
foo_line = 1 + [index for index, line in enumerate(planted.read_text(encoding="utf-8").splitlines()) if line.strip() == "\\foo"][0]
if f"plantoir: error: Figures Fixture.md: tikz block 6, line {foo_line}:" not in said:
    problems.append(f"no plantoir: error line names Figures Fixture.md, tikz block 6, line {foo_line}")
if not re.search(r'PLANTOIR_HEALTH: \{"name": "figuresCouldNotBeDrawn"[^\n]*Figures Fixture[^\n]*diagram 6, line ' + str(foo_line), said):
    problems.append("the build did not report the diagram it could not draw as a folder problem naming page and line")
if "plantoir: note: Figures Fixture.md: tikz block 5" not in said:
    problems.append("the drawing with no description was not noted")
if not re.search(r"Drew ([7-9]|[1-9][0-9]+) diagrams \(0 from before\)", said):
    problems.append("the first build (a full rebuild, which empties the cache) did not draw every diagram afresh")
named = set(re.findall(r'font-family="([a-z0-9]+)"', page))
tikz = public / "static" / "tikz"
carried = sorted(path.name for path in tikz.iterdir()) if tikz.is_dir() else []
if carried != sorted([f"{face}.ttf" for face in named] + ["LICENCE", "fonts.css"]):
    problems.append(f"static/tikz holds {carried}, not the faces the drawings name ({sorted(named)})")
pins = {pin["pin"]: pin for pin in json.load(open("contracts/toolchain.json"))["pins"]}
engine = public / "static" / "function-plot" / "function-plot.js"
if not engine.is_file() or hashlib.sha256(engine.read_bytes()).hexdigest() != pins["functionPlot"]["fileSha256"]:
    problems.append("the site does not carry the pinned function-plot at static/function-plot/")
for path in [page_path, engine] + [path for path in tikz.glob("*.css")]:
    text = path.read_text(encoding="utf-8", errors="ignore") if path.is_file() else ""
    for found in re.findall(r"https?://[^\s\"')]+", text):
        if "w3.org" in found or "plausible.io" in found:
            continue
        if path == page_path and not any(found in body for _, _, body in figures):
            continue
        problems.append(f"{path.name} names {found}: figures are served by the site itself")
if (public / "Figures-Hidden.html").exists() or any("plantoir-figures-hidden-7f3a" in p.read_text(encoding="utf-8", errors="ignore") for p in public.glob("*.html")):
    problems.append("the hidden page with a graph reached the site")
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
FIGPY
then
  pass "diagrams and graphs: every fence drawn as an SVG in the page or reported by page and line, the faces and function-plot carried by the site itself, descriptions free of lettering, a hidden graph nowhere (#485)"
else
  fail "diagrams and graphs: one of the checks above failed (#485)"
fi

# ---- 6i-p. Statistical plots (#1093), as the build left them ----
# The planted Plots Fixture: a drawing for every plot block but the one with a
# mistake; a closed Data line for each that has data; in place of the mistake the
# contract's sentence alone, nothing typed in it in any file of the site, and the
# build naming it with its line; the hidden page's plot nowhere; and the engine
# that drew them, 786,203 bytes that no student needs, in no file of the site.
if python3 - "$SITE_PUBLIC" /tmp/verify_main_build.log "$HIT_COURSE/Plots Fixture.md" contracts/toolchain.json contracts/shared-rules.json <<'PLOTPY'
import hashlib, html, json, re, sys
from pathlib import Path
public, log, planted = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3])
pins = {pin["pin"]: pin for pin in json.load(open(sys.argv[4], encoding="utf-8"))["pins"]}
problems = []
page_path = public / "Plots-Fixture.html"
page = page_path.read_text(encoding="utf-8") if page_path.is_file() else ""
if not page:
    problems.append("Plots-Fixture.html was not built")
typed = planted.read_text(encoding="utf-8").split("\n")
blocks = typed.count("```plot")
kinds = {line.split(": ")[1] for line in typed if line.startswith("type: ")}
rules = json.load(open(sys.argv[5], encoding="utf-8"))["plotFences"]
missing = {kind["type"] for kind in rules["kinds"]} - kinds
if missing:
    problems.append(f"the fixture has no plot of these kinds: {sorted(missing)}")
drawn = re.findall(r'<figure class="pl-figure pl-statplot"[^>]*>\s*<svg[^>]*viewBox="', page)
if len(drawn) != blocks - 1:
    problems.append(f"{len(drawn)} plots drawn on the page, not {blocks - 1}")
# A normal curve is the one kind with no data.
with_data = blocks - 1 - typed.count("type: normal")
closed = page.count('<details class="pl-statplot-data">')
if closed != with_data:
    problems.append(f"{closed} closed Data lines on the page, not {with_data}")
instead = [html.unescape(inside) for inside in re.findall(r'<figure class="pl-figure pl-statplot pl-figure-failed"[^>]*>(.*?)</figure>', page, re.S)]
if instead != [f'<p class="pl-figure-message">{rules["errors"]["whatStudentsSee"]["words"]}</p>']:
    problems.append(f"in place of the block with a mistake stands {instead}, not the contract's sentence alone")
wrong = "12, plantoirfifteen, 17"
never = ["plantoirfifteen", "plantoir-mistake-title", "plantoir-plots-hidden-7f3a"]
line = typed.index(wrong) + 1
said = log.read_text(encoding="utf-8", errors="ignore") if log.is_file() else ""
if f"plantoir: error: Plots Fixture.md: plot block {blocks}, line {line}:" not in said:
    problems.append(f"no plantoir: error line names Plots Fixture.md, plot block {blocks}, line {line}")
engines = {pins["vega"]["fileSha256"], pins["vegaLite"]["fileSha256"]}
for path in public.rglob("*"):
    if not path.is_file():
        continue
    if path.name.lower().startswith("vega") or hashlib.sha256(path.read_bytes()).hexdigest() in engines:
        problems.append(f"the site carries the plot engine: {path.relative_to(public)}")
    if path.suffix in (".html", ".json", ".xml", ".js"):
        text = path.read_text(encoding="utf-8", errors="ignore")
        for word in never:
            if word in text:
                problems.append(f"{word}, which is in the block with a mistake or on the hidden page, reached the site: {path.relative_to(public)}")
if (public / "Plots-Hidden.html").exists():
    problems.append("the hidden page with a plot reached the site")
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
PLOTPY
then
  pass "statistical plots: every kind drawn in the page, with a closed Data line under each that has data, a block with a mistake replaced by one sentence, nothing typed in it on the site, and named with its line, a hidden page's plot nowhere, and no file of the plot engine on the site (#1093)"
else
  fail "statistical plots: one of the checks above failed (#1093)"
fi

# ---- 6i-g. GeoGebra sketches (#578), as the build left them ----
# The planted GeoGebra Fixture: every geogebra fence (the file beside the
# page, commands alone, tildes in a folded callout, a callout in a callout) is
# a card with its button, its size, its attribution and its description; the
# sketch's file is in the site exactly ONCE (Quartz publishes it; nothing
# copies it - geogebraFences.files), at the address the card names; the
# site carries the pinned, adapted engine and the thumbnail; the page's
# description is its words, not the commands; the misspelled file stays a
# code block and is reported by page and line; a hidden page's sketch is
# nowhere.
if python3 - "$SITE_PUBLIC" /tmp/verify_main_build.log "$HIT_COURSE/Investigations/GeoGebra Fixture Lines.ggb" \
     "$GEOGEBRA_CACHE_DIR" "$GEOGEBRA_SEED_KEY" <<'GGBCHECK'
import hashlib, html, json, re, sys
from pathlib import Path
public, log, sketch = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3])
cache, seed_key = Path(sys.argv[4]), sys.argv[5]
problems = []
page_path = public / "Investigations" / "GeoGebra-Fixture.html"
page = page_path.read_text(encoding="utf-8") if page_path.is_file() else ""
if not page:
    problems.append("Investigations/GeoGebra-Fixture.html was not built")
figures = re.findall(r'<figure class="pl-figure pl-geogebra"[^>]*data-geogebra="([^"]*)"[^>]*>(.*?)</figure>', page, re.S)
if len(figures) != 4:
    problems.append(f"{len(figures)} sketches on the page, not the 4 fences planted")
specs = [json.loads(html.unescape(spec)) for spec, _ in figures]
for alt in ("plantoir-alt-lines", "plantoir-alt-commands", "plantoir-alt-tilde", "plantoir-alt-nested"):
    if not any(alt in body and 'class="pl-sr-only"' in body for _, body in figures):
        problems.append(f"no sketch carries its description {alt} for a screen reader")
for _, body in figures:
    if "Open the sketch (about " not in body or '<a href="https://www.geogebra.org">Made with GeoGebra®</a>' not in body \
            or "Made with GeoGebra · geogebra.org" not in body:
        problems.append("a sketch lacks its button with its size, or its attribution on screen and in print form")
        break
digest = hashlib.sha256(sketch.read_bytes()).hexdigest() if sketch.is_file() else None
copies = [path.relative_to(public).as_posix() for path in public.rglob("*") if path.is_file() and hashlib.sha256(path.read_bytes()).hexdigest() == digest]
if copies != ["Investigations/GeoGebra-Fixture-Lines.ggb"]:
    problems.append(f"the sketch's file is in the site as {copies}, not once at Investigations/GeoGebra-Fixture-Lines.ggb")
same_path = public / "Discussions" / "GeoGebra-Same-Fence.html"
same = same_path.read_text(encoding="utf-8") if same_path.is_file() else ""
same_specs = [json.loads(html.unescape(spec)) for spec in re.findall(r'<figure class="pl-figure pl-geogebra"[^>]*data-geogebra="([^"]*)"', same)]
if [spec.get("sketch") for spec in same_specs] != ["Discussions/GeoGebra-Fixture-Lines.ggb"]:
    problems.append(f"the page whose fence is the first fixture's word for word names {[spec.get('sketch') for spec in same_specs]}, not the file beside it (stage 2 review item 1)")
named = sorted({spec["sketch"] for spec in specs if spec.get("sketch")})
if named != ["Investigations/GeoGebra-Fixture-Lines.ggb"]:
    problems.append(f"the cards name {named}, not the one published file")
command_cases = json.load(open("contracts/shared-rules.json", encoding="utf-8"))["geogebraFences"]["commands"]["cases"]
wanted_commands = [{"line": 2, "text": "f(x) = x^2"}, {"line": 3, "text": "g(x) = 2x + 1"}, {"line": 4, "text": "a = Slider(-5, 5, 1)"}]
for number, case in enumerate(command_cases, start=5):
    wanted_commands.append({"line": number, "text": case["text"]})
if [spec["commands"] for spec in specs][1:3] != [wanted_commands, [{"line": 2, "text": "h(x) = -x + 3"}]]:
    problems.append("the commands did not reach the cards as written, with their lines")
pins = {pin["pin"]: pin for pin in json.load(open("contracts/toolchain.json"))["pins"]}
engine = public / "static" / "geogebra"
carried = [path for path in engine.rglob("*") if path.is_file()] if engine.is_dir() else []
if len(carried) != pins["geogebra"]["fileCount"]:
    problems.append(f"static/geogebra holds {len(carried)} files, not the pin's {pins['geogebra']['fileCount']}")
for relative, wanted in pins["geogebra"]["files"].items():
    path = engine / relative
    if not path.is_file() or hashlib.sha256(path.read_bytes()).hexdigest() != wanted:
        problems.append(f"static/geogebra/{relative} is not the pinned, adapted file")
thumbnails = list((public / "static" / "geogebra-sketches").glob("*.png"))
if len(thumbnails) != 1:
    problems.append(f"{len(thumbnails)} thumbnails in static/geogebra-sketches, not 1 (every planted sketch file carries the same picture)")
description = re.search(r'<meta name="description" content="([^"]*)"', page)
if not description or "f(x)" in description.group(1) or "plantoir-geogebra-sentinel-5e1c" not in description.group(1):
    problems.append(f"the page's description is not its words: {description and description.group(1)!r}")
missing = (public / "Investigations" / "GeoGebra-Missing.html").read_text(encoding="utf-8") if (public / "Investigations" / "GeoGebra-Missing.html").is_file() else ""
if "pl-geogebra" in missing or "GeoGebra Fixture Lnies.ggb" not in missing:
    problems.append("the sketch whose file is missing is not left as the code block it was")
said = log.read_text(encoding="utf-8", errors="ignore") if log.is_file() else ""
if "plantoir: error: Investigations/GeoGebra Missing.md: geogebra block 1, line 8: GeoGebra Fixture Lnies.ggb isn't beside the page" not in said:
    problems.append("no plantoir: error line names Investigations/GeoGebra Missing.md, block 1, line 8")
if not re.search(r'PLANTOIR_HEALTH: \{"name": "geogebraSketchesNotReady"[^\n]*GeoGebra Missing[^\n]*sketch 1, line 8', said):
    problems.append("the build did not report the missing sketch as a folder problem naming page and line")
# Stage 4: the geogebra.org sketch came from its saved copy - nothing asked
# of geogebra.org - and its card names its author and its licence, linked on
# screen and as text for paper, from the site's own copy in static/.
second_path = public / "Discussions" / "GeoGebra-Second.html"
second = second_path.read_text(encoding="utf-8") if second_path.is_file() else ""
second_figures = re.findall(r'<figure class="pl-figure pl-geogebra"[^>]*data-geogebra="([^"]*)"[^>]*>(.*?)</figure>', second, re.S)
material = [(json.loads(html.unescape(spec)), body) for spec, body in second_figures if "plantoir-alt-material" in body]
store = f"static/geogebra-sketches/{seed_key[:16]}.ggb"
if not seed_key or len(material) != 1:
    problems.append(f"the geogebra.org sketch is not a card on Discussions/GeoGebra-Second.html ({len(material)} found)")
else:
    spec, body = material[0]
    if spec.get("sketch") != store:
        problems.append(f"the geogebra.org sketch's card names {spec.get('sketch')}, not {store}")
    for needed in ('<a href="https://www.geogebra.org/m/plantoirvrfy578">by Verify Author (plantoir-author-578)</a>',
                   'href="https://creativecommons.org/licenses/by-nc-sa/4.0/"', ">CC BY-NC-SA 4.0</a>",
                   "Made with GeoGebra · by Verify Author (plantoir-author-578) · CC BY-NC-SA 4.0",
                   "https://www.geogebra.org/m/plantoirvrfy578  https://creativecommons.org/licenses/by-nc-sa/4.0/"):
        if needed not in body:
            problems.append(f"the geogebra.org sketch's attribution lacks {needed!r}")
    saved = cache / f"{seed_key}.ggb"
    copy = public / store
    if not copy.is_file() or not saved.is_file() or copy.read_bytes() != saved.read_bytes():
        problems.append(f"the site's {store} is not the saved copy")
# #1207: the pasted frame is that same sketch's card, from the same copy, and
# no page of the whole site holds a frame from GeoGebra or PhET.
pasted_path = public / "Discussions" / "GeoGebra-Pasted.html"
pasted = pasted_path.read_text(encoding="utf-8") if pasted_path.is_file() else ""
pasted_specs = [json.loads(html.unescape(spec)) for spec in re.findall(r'<figure class="pl-figure pl-geogebra"[^>]*data-geogebra="([^"]*)"', pasted)]
if [spec.get("sketch") for spec in pasted_specs] != [store]:
    problems.append(f"the page with geogebra.org's pasted frame names {[spec.get('sketch') for spec in pasted_specs]}, not {store} (#1207)")
framed = [path.relative_to(public).as_posix() for path in public.rglob("*.html")
          if re.search(r"<iframe[^>]*(?:geogebra\.org|phet\.colorado\.edu)", path.read_text(encoding="utf-8", errors="ignore"), re.I)]
if framed:
    problems.append(f"a built page holds a frame from geogebra.org or phet.colorado.edu: {framed[:3]} (#1207)")
if "📐 Sketches from geogebra.org: 0 copied now, 1 kept from before." not in said:
    problems.append("the build did not say the geogebra.org sketch was kept from before, with nothing copied now")
if re.search(r"Sketches from geogebra.org: [1-9][0-9]* copied now", said) or "plantoirvrfy578 that anyone can open" in said:
    problems.append("the build asked geogebra.org for a sketch it had a saved copy of")
if (public / "Investigations" / "GeoGebra-Hidden.html").exists() or any("plantoir-geogebra-hidden-5e1c" in p.read_text(encoding="utf-8", errors="ignore") for p in public.rglob("*.html")):
    problems.append("the hidden page with a sketch reached the site")
# Stage 5: the sketches in a question and in an explanation are cards inside
# their quizzes, and the quiz page's search text reads each as its
# description alone - never the button, the commands or the attribution,
# which the quizzes' html stage would otherwise read after the card is in.
quiz_page_path = public / "Investigations" / "Quiz-GeoGebra.html"
quiz_page = quiz_page_path.read_text(encoding="utf-8") if quiz_page_path.is_file() else ""
quiz_kinds = re.findall(r'<blockquote class="[^"]*\bplantoir-quiz\b[^"]*"[^>]*data-quiz-kind="([^"]*)"', quiz_page)
if quiz_kinds != ["single", "single"] or quiz_page.count('<figure class="pl-figure pl-geogebra"') != 2 or "pl-geogebra-card" not in quiz_page:
    problems.append(f"Investigations/Quiz-GeoGebra.html is not two working questions with a sketch each ({quiz_kinds})")
index_path = public / "static" / "contentIndex.json"
searched = json.loads(index_path.read_text(encoding="utf-8")).get("Investigations/Quiz-GeoGebra", {}).get("content", "") if index_path.is_file() else ""
if "plantoir-alt-quiz-stem" not in searched or "Open the sketch" in searched or "Made with GeoGebra" in searched \
        or "geogebra.org" in searched or "zz = 5" in searched or "plantoir-quiz-explain-578" in searched:
    problems.append(f"the quiz page's search text does not read its sketches as their descriptions alone: {searched[:300]!r}")
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
GGBCHECK
then
  pass "GeoGebra sketches: every fence a card with its button, size, description and attribution (on screen and for paper), the sketch's file published once at the address the cards name, the pinned adapted engine and the thumbnails carried, the description free of commands, a missing file left as code and reported by page and line, a hidden sketch nowhere, the same fence on another page showing the file beside it, the commands as written, and the geogebra.org sketch from its saved copy with nothing asked of geogebra.org, its author and licence on screen and for paper, and the sketches in a quiz's question and explanation cards inside their working questions, read by the page's search as their descriptions alone (#578)"
else
  fail "GeoGebra sketches: one of the checks above failed (#578)"
fi

# ---- 6j. Runnable code (#455) and the site's own KaTeX (#494), as the build left them ----
# The planted Runner Fixture's runnable blocks are exactly the contract's (in
# order, with their ids, flags, language and the teacher's code); the nested
# shape stays plain code; the page that does not opt in is untouched and
# comes out like its twin in plain fences; the site carries the pinned
# engine with the worker and nothing a CDN would have served, every word
# the page's code says is in the site's script, and every page links the
# site's own KaTeX.
if python3 - "$SITE_PUBLIC" /tmp/verify_main_build.log <<'RUNNERPY'
import hashlib, html, json, re, sys
from pathlib import Path
public, log = Path(sys.argv[1]), Path(sys.argv[2])
problems = []
rules = json.load(open("contracts/shared-rules.json", encoding="utf-8"))["codeRunnerBlocks"]
pins = {pin["pin"]: pin for pin in json.load(open("contracts/toolchain.json"))["pins"]}
def page(name):
    path = public / name
    return path.read_text(encoding="utf-8") if path.is_file() else ""
fixture = page("Runner-Fixture.html")
if not fixture:
    problems.append("Runner-Fixture.html was not built")
found = re.findall(r'<div class="plantoir-runner" data-runner-id="([^"]*)" data-runner-flags(?:="([^"]*)")? data-runner-language="([^"]*)" data-runner-runtime="([^"]*)" data-runner-engine="([^"]*)" data-original="([^"]*)"', fixture)
expected = []
rows = {row["fence"]: row for row in rules["languages"]}
counters = {}
for number, case in enumerate(rules["fences"]["cases"], start=1):
    if case["optedIn"] and case["runner"]:
        fence = case.get("fence", case["lang"])
        row = rows[fence]
        counters[fence] = counters.get(fence, 0) + 1
        expected.append((f"Runner-Fixture-{row['idPrefix']}-{counters[fence]}", " ".join(case["flags"]), fence, row["runtime"], row["engine"], f'print("case {number}")'))
expected.append((f"Runner-Fixture-py-{counters['python'] + 1}", "", "python", "pyodide", "pyodide", 'print("after the nested shape")'))
got = [(rid, flags or "", language, runtime, engine, html.unescape(original)) for rid, flags, language, runtime, engine, original in found]
if got != expected:
    problems.append(f"the fixture's runnable blocks are {got}, not the contract's {expected}")
if "nested shape" not in fixture or re.search(r'data-original="print\(&quot;nested shape', fixture):
    problems.append("the fence on two list markers' line was made runnable, or is missing")
not_opted, twin = page("Runner-Not-Opted.html"), page("Runner-Plain-Twin.html")
if 'class="plantoir-runner"' in not_opted or "data-runner-id" in not_opted:
    problems.append("the page that does not opt in has a runnable block")
figures = lambda text: re.findall(r"<figure data-rehype-pretty-code-figure.*?</figure>", text, re.S)
if not figures(not_opted) or figures(not_opted) != figures(twin):
    problems.append(f"the page that does not opt in does not come out like its twin in plain fences ({len(figures(not_opted))} and {len(figures(twin))} blocks)")
if (public / "Runner-Hidden.html").exists():
    problems.append("the hidden page with code reached the site")
said = log.read_text(encoding="utf-8", errors="ignore") if log.is_file() else ""
if re.search(r"plantoir: error: [^\n]*Runner", said):
    problems.append("the build named a runner page on a plantoir: error: line: " + re.search(r"plantoir: error: [^\n]*Runner[^\n]*", said).group(0))
# Quiz Playground (#563) runs Python and Swift inside its quizzes, so it is
# one more page for each engine.
if not re.search(r"This site carries what runs Swift for 3 pages\.", said):
    problems.append("the build did not say the site carries Swift for the three pages students can see with Swift (Runner Fixture, Swift Playground, Quiz Playground)")
if not re.search(r"This site carries what runs Python for 8 pages\.", said):
    problems.append("the build did not say the site carries Python for the eight pages students can see (not the hidden one; Quiz Playground is the fifth, #583's Live Autorun and Live Box the sixth and seventh, #604's Anchor Fixture the eighth)")
engine = public / "static" / "pyodide"
carried = sorted(path.name for path in engine.iterdir()) if engine.is_dir() else []
if carried != sorted(list(pins["pyodide"]["files"]) + ["README.txt", "plantoir-worker.js"]):
    problems.append(f"static/pyodide holds {carried}")
for name, digest in pins["pyodide"]["files"].items():
    if (engine / name).is_file() and hashlib.sha256((engine / name).read_bytes()).hexdigest() != digest:
        problems.append(f"static/pyodide/{name} does not match its pin")
if (engine / "plantoir-worker.js").read_bytes() != Path("support/gated/pyodide/plantoir-worker.js").read_bytes():
    problems.append("the site's worker is not support/gated/pyodide/plantoir-worker.js")
script = page("postscript.js")
for key, text in rules["words"].items():
    if key in ("note", "blockNotPrepared"):
        continue
    if text not in script and json.dumps(text)[1:-1] not in script:
        problems.append(f"the site's script does not carry words.{key}")
# Nothing from the CDN, anywhere: one string inside pyodide.mjs is allowed
# (a fallback the worker pins out), and nothing else.
for path in sorted(public.rglob("*")):
    if path.suffix not in (".html", ".js", ".mjs", ".css") or not path.is_file():
        continue
    text = path.read_text(encoding="utf-8", errors="ignore")
    hits = text.count("cdn.jsdelivr.net")
    allowed = 1 if path == engine / "pyodide.mjs" else 0
    if hits != allowed:
        problems.append(f"{path.relative_to(public)} names cdn.jsdelivr.net {hits} time(s)")
katex = public / "static" / "katex"
kfiles = sorted(str(path.relative_to(katex)) for path in katex.rglob("*") if path.is_file()) if katex.is_dir() else []
faces = [name for name in kfiles if name.startswith("fonts/")]
if len(faces) != 20 or any(not name.endswith(".woff2") for name in faces) or sorted(set(kfiles) - set(faces)) != ["LICENSE", "contrib/copy-tex.min.js", "katex.min.css"]:
    problems.append(f"static/katex holds {kfiles}")
for name, digest in pins["katex"]["files"].items():
    local = katex / name.replace("dist/", "", 1)
    if not local.is_file() or hashlib.sha256(local.read_bytes()).hexdigest() != digest:
        problems.append(f"static/katex/{name.replace('dist/', '', 1)} does not match the pin's {name}")
# Mermaid (#566): the pinned file and its licence, because the site has pages
# with a diagram, and nothing on any page names cdnjs, its preconnect included.
# One text is passed over, in GeoGebra's own engine only: the script line of the
# page it writes when a 3D view is exported, which is no address of the site's.
geogebra_export = "a.g+=\"<script src='https://cdnjs.cloudflare.com/ajax/libs/three.js/92/three.min.js'><\\/script>\\n\""
drawn = [path for path in public.rglob("*.html") if re.search(r'<code class="mermaid"', path.read_text(encoding="utf-8", errors="ignore"))]
mermaid = public / "static" / "mermaid"
mfiles = sorted(path.name for path in mermaid.iterdir()) if mermaid.is_dir() else []
if not drawn:
    problems.append("no page of the site has a Mermaid diagram, so its engine was not checked")
if mfiles != ["LICENSE", "mermaid.min.js"]:
    problems.append(f"static/mermaid holds {mfiles}, with {len(drawn)} page(s) holding a diagram")
elif hashlib.sha256((mermaid / "mermaid.min.js").read_bytes()).hexdigest() != pins["mermaid"]["fileSha256"]:
    problems.append("static/mermaid/mermaid.min.js does not match its pin")
for path in sorted(public.rglob("*")):
    if path.suffix not in (".html", ".js", ".mjs", ".css") or not path.is_file():
        continue
    text = path.read_text(encoding="utf-8", errors="ignore")
    if public / "static" / "geogebra" in path.parents:
        text = text.replace(geogebra_export, "", 1)
    if "cdnjs.cloudflare.com" in text:
        problems.append(f"{path.relative_to(public)} names cdnjs.cloudflare.com")
for name, depth in (("Help-Sessions.html", 0), ("Discussions/Runner-Printable.html", 1)):
    head = page(name)
    links = re.findall(r'<link rel="stylesheet" href="([^"]*katex\.min\.css)"', head)
    want = ("./" if depth == 0 else "../") + "static/katex/katex.min.css"
    if links != [want]:
        problems.append(f"{name} links KaTeX's stylesheet as {links}, not {want}")
if any("katex-error" in path.read_text(encoding="utf-8", errors="ignore") for path in public.rglob("*.html")):
    problems.append("a formula on the site failed to render (katex-error)")
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
RUNNERPY
then
  pass "runnable code: every block the contract says runs (Python and Swift) is wrapped with its id, flags and the teacher's code, the nested shape stays plain, a page that does not opt in is untouched, the hidden page counts for nothing, the site carries the pinned Python with its worker and its script carries every word; maths styled from the site's own KaTeX, diagrams drawn by the site's own Mermaid, and nothing on the site names a CDN but the one string the worker pins out and the page GeoGebra's engine writes for a 3D export (#455, #494, #566)"
else
  fail "runnable code, the site's own KaTeX or its own Mermaid: one of the checks above failed (#455, #494, #566)"
fi

# ---- 6j, continued: runnable Swift (#493), as the build left it ----
# The planted Swift Playground's blocks each carry their program's address
# (the key of the code the site read) or, for the one that does not compile,
# data-runner-unready; static/swift-wasm holds exactly the programs pages
# students can see use (not Swift Hidden's, though the plan compiled it);
# static/swift is the overlay alone; the build named the broken block at its
# line in the teacher's file with the compiler's first error, and said it as
# the swiftCouldNotBePrepared folder problem.
if python3 - "$SITE_PUBLIC" /tmp/verify_main_build.log "$HIT_COURSE" <<'SWIFTPY'
import html, json, re, sys
from pathlib import Path
sys.dont_write_bytecode = True
sys.path.insert(0, "scripts")
import swift_blocks
public, log, course = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3])
problems = []
rules = json.load(open("contracts/shared-rules.json", encoding="utf-8"))["codeRunnerBlocks"]
page = (public / "Swift-Playground.html").read_text(encoding="utf-8") if (public / "Swift-Playground.html").is_file() else ""
if not page:
    problems.append("Swift-Playground.html was not built")
# Attribute by attribute: a value may hold ">" (data-original is the code).
wrappers = re.findall(r'<div class="plantoir-runner"((?:\s+[\w-]+(?:="[^"]*")?)*)\s*>', page)
def attribute(text, name):
    found = re.search(name + r'="([^"]*)"', text)
    return html.unescape(found.group(1)) if found else None
source = (course / "Swift Playground.md").read_text(encoding="utf-8")
bodies = [block["body"] for block in swift_blocks.swift_fences(source, True)]
if len(wrappers) != 7 or len(bodies) != 7:
    problems.append(f"Swift Playground has {len(wrappers)} runnable blocks on the site and {len(bodies)} in the page, not 7 (#583 added a prompt on the answer's line)")
for index, (attributes, body) in enumerate(zip(wrappers, bodies), start=1):
    key = swift_blocks.key_of(body)
    if attribute(attributes, "data-runner-language") != "swift" or attribute(attributes, "data-runner-id") != f"Swift-Playground-swift-{index}":
        problems.append(f"Swift block {index} is not wrapped as Swift with its id: {attributes[:160]}")
    if index == 5:
        if attribute(attributes, "data-runner-unready") != "compileError" or attribute(attributes, "data-runner-wasm") is not None:
            problems.append(f"the block that does not compile is not marked compileError: {attributes[:200]}")
    elif attribute(attributes, "data-runner-wasm") != f"static/swift-wasm/{key}.wasm":
        problems.append(f"Swift block {index} does not name its program static/swift-wasm/{key}.wasm: {attribute(attributes, 'data-runner-wasm')}")
wanted = set()
for body in bodies[:4] + bodies[5:]:
    wanted.add(swift_blocks.key_of(body) + ".wasm")
# The self-check quizzes' playground runs Swift in a choice and in an
# explanation (#563), so its programs are on the site too.
quiz_playground = course / "Quiz Playground.md"
if quiz_playground.is_file():
    for block in swift_blocks.swift_fences(quiz_playground.read_text(encoding="utf-8"), True):
        wanted.add(swift_blocks.key_of(block["body"]) + ".wasm")
for number, case in enumerate(rules["fences"]["cases"], start=1):
    if case["optedIn"] and case["runner"] and case.get("fence", case["lang"]) == "swift":
        wanted.add(swift_blocks.key_of(f'print("case {number}")') + ".wasm")
carried = public / "static" / "swift-wasm"
got = set(path.name for path in carried.iterdir()) if carried.is_dir() else set()
if got != wanted:
    problems.append(f"static/swift-wasm holds {sorted(got)}, not exactly {sorted(wanted)}")
if (carried / (swift_blocks.key_of('print("hidden swift")') + ".wasm")).exists():
    problems.append("the hidden page's Swift program reached the site")
for path in sorted(carried.glob("*.wasm")) if carried.is_dir() else []:
    if path.read_bytes()[:4] != b"\0asm":
        problems.append(f"{path.name} is not a WebAssembly program")
engine = public / "static" / "swift"
overlay = Path("support/gated/swift")
if not engine.is_dir() or sorted(p.name for p in engine.iterdir()) != sorted(p.name for p in overlay.iterdir()):
    problems.append(f"static/swift holds {sorted(p.name for p in engine.iterdir()) if engine.is_dir() else 'nothing'}")
else:
    for item in overlay.iterdir():
        if (engine / item.name).read_bytes() != item.read_bytes():
            problems.append(f"static/swift/{item.name} is not support/gated/swift/{item.name}")
said = log.read_text(encoding="utf-8", errors="ignore") if log.is_file() else ""
broken_line = source.splitlines().index("print(nmae)") + 1
reason = rules["swift"]["reasons"]["compileError"].replace("{said}", "cannot find 'nmae' in scope")
line = f"plantoir: error: Swift Playground.md: swift block 5, line {broken_line}: {reason}"
if line not in said:
    problems.append(f"the build did not say: {line}")
if not re.search(r'"name": "swiftCouldNotBePrepared"[^\n]*Swift Playground', said):
    problems.append("the build did not report the broken Swift block as the swiftCouldNotBePrepared folder problem")
# Plain Code Fixture's block is the one the site names on purpose (#567,
# checked in 6j's next part).
plain_code = "plantoir: error: Plain Code Fixture.md: swift block 1: "
others = "\n".join(text for text in said.replace(line, "").splitlines() if plain_code not in text)
if re.search(r"plantoir: error: [^\n]*swift block", others):
    problems.append("the build named another Swift block on a plantoir: error: line: " + re.search(r"plantoir: error: [^\n]*swift block[^\n]*", others).group(0))
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
SWIFTPY
then
  pass "runnable Swift: each block names its program (or compileError), static/swift-wasm holds exactly the programs visible pages use, static/swift is the overlay, and the block that does not compile is named at its line in the teacher's file with the compiler's first error, as a folder problem too (#493)"
else
  fail "runnable Swift: one of the checks above failed (#493)"
fi

# ---- 6j, continued: a block the site shows as plain code is a folder problem (#567) ----
# Plain Code Fixture's Swift block, after a fence left open in a list item:
# the site shows it as plain code with no Run button, prints its
# plantoir: error: line while it parses the page, and then - from the site's
# own build, through scripts/site_said.py - ONE PLANTOIR_HEALTH: line naming
# it (siteHealth.checks -> runnableCodeShownAsPlainCode), with the sentence
# the app's dialog shows on the console too, after the error line.
if python3 - "$SITE_PUBLIC" /tmp/verify_main_build.log "$HIT_COURSE" <<'PLAINPY'
import json, re, sys
from pathlib import Path
sys.dont_write_bytecode = True
public, log, course = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3])
problems = []
rules = json.load(open("contracts/shared-rules.json", encoding="utf-8"))
runner = rules["codeRunnerBlocks"]
check = next(entry for entry in rules["siteHealth"]["checks"] if entry["name"] == "runnableCodeShownAsPlainCode")
prefix = rules["siteHealth"]["marker"]["prefix"]
swift = next(row for row in runner["languages"] if row["fence"] == "swift")
said = log.read_text(encoding="utf-8", errors="ignore") if log.is_file() else ""
page = (public / "Plain-Code-Fixture.html").read_text(encoding="utf-8") if (public / "Plain-Code-Fixture.html").is_file() else ""
if not page:
    problems.append("Plain-Code-Fixture.html was not built")
elif 'class="plantoir-runner"' in page or "plain code 567" not in page:
    problems.append("Plain Code Fixture's Swift block is not plain code on the site")
error = ("plantoir: error: Plain Code Fixture.md: swift block 1: "
         + runner["words"]["blockAfterUnclosedFence"].replace("{language}", swift["displayName"]))
if said.count(error) != 1:
    problems.append(f"the site said {said.count(error)} times, not once: {error}")
markers = [text[text.index(prefix):].strip() for text in said.splitlines()
           if prefix in text and '"runnableCodeShownAsPlainCode"' in text]
source = (course / "Plain Code Fixture.md").read_text(encoding="utf-8")
opening = source.splitlines().index("```swift run") + 1
sentence = (check["sentence"].replace("{page}", "Plain Code Fixture").replace("{course}", "EXC2O")
            .replace("{section}", "1"))
piece = (check["blockLine"].replace("{page}", "Plain Code Fixture").replace("{language}", swift["displayName"])
         .replace("{block}", "1").replace("{line}", str(opening))
         .replace("{reason}", check["reasons"]["blockAfterUnclosedFence"].replace("{language}", swift["displayName"])))
detail = check["detail"].replace("{blocks}", piece)
if len(markers) != 1:
    problems.append(f"{len(markers)} runnableCodeShownAsPlainCode markers, not one")
else:
    finding = json.loads(markers[0][len(prefix):])
    want = {"name": "runnableCodeShownAsPlainCode", "sentence": sentence, "detail": detail,
            "fixable": False, "course": "EXC2O", "section": 1}
    if finding != want:
        problems.append(f"the finding is {finding}, not {want}")
    if said.find(error) > said.find(markers[0]):
        problems.append("the folder problem came before the site's own plantoir: error: line")
if ("⚠️  " + sentence) not in said:
    problems.append("the console does not show the dialog's sentence: " + sentence)
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
PLAINPY
then
  pass "runnable code shown as plain code: Plain Code Fixture's Swift block after a fence left open is plain code on the site, named once on the site's plantoir: error: line and then as ONE runnableCodeShownAsPlainCode folder problem from the site's own build, with the dialog's sentence and its line in the teacher's file (#567)"
else
  fail "runnable code shown as plain code: the site's block is not said as a folder problem (#567)"
fi

# ---- 6j, continued: live input (#583), as the build left it ----
# Which built pages a host would isolate, read from the REAL built HTML (with
# Quartz's own head) by both halves of the rule: the publish's
# (isolation_headers.py) and the preview's (support/quartz/cli/
# plantoirIsolation.mjs, the headers the preview's server would send). The
# Live Box page (code that reads input beside a frame) keeps the box and is
# named on a note line; the router's patch reached the site's script.
if python3 - "$SITE_PUBLIC" <<'LIVEPY'
import json, subprocess, sys
from pathlib import Path
sys.dont_write_bytecode = True
sys.path.insert(0, "scripts")
import contracts, toolchain_paths
toolchain_paths.CONTRACTS_DIR = Path("contracts")
contracts.reset_cache()
import isolation_headers
public = Path(sys.argv[1])
problems = []
verdicts = {item["file"]: item for item in isolation_headers.scan_site(public)}
want = {"Runner-Playground.html": ("live", False), "Live-Autorun.html": ("live", True), "Swift-Playground.html": ("live", True),
        "Discussions/Runner-Printable.html": ("live", False), "Live-Box.html": ("frame", True)}
for name, (verdict, reads) in want.items():
    got = verdicts.get(name)
    if got is None or got["verdict"] != verdict or got["readsInput"] != reads:
        problems.append(f"{name}: the publish's rule says {got}, not {verdict} (reads input: {reads})")
for name in ("Help-Sessions.html", "Live-Framed.html", "Live-Plain-Link.html", "Runner-Not-Opted.html"):
    if name in verdicts:
        problems.append(f"{name} has no code that can ask, yet the publish's rule says {verdicts[name]}")
outcome = {"live": [], "notLive": [verdicts["Live-Box.html"]] if "Live-Box.html" in verdicts else [], "capped": []}
notes = isolation_headers.note_lines(public, outcome)
if notes != [f"plantoir: note: Live Box.md: " + contracts.section("shared-rules", "codeRunnerBlocks", "words")["notLiveBecause"].replace("{what}", contracts.section("shared-rules", "codeRunnerBlocks", "words")["notLiveFrame"])]:
    problems.append(f"the note line for Live Box is {notes}")
script = """
import { headersFor, PAGE_HEADERS, ENGINE_HEADERS } from "./support/quartz/cli/plantoirIsolation.mjs"
const pub = process.argv[1]
const cases = [["/Runner-Playground", PAGE_HEADERS], ["/Live-Autorun", PAGE_HEADERS], ["/Swift-Playground", PAGE_HEADERS],
  ["/Live-Box", {}], ["/Live-Framed", {}], ["/Help-Sessions", {}], ["/", {}],
  ["/static/pyodide/pyodide.mjs", ENGINE_HEADERS], ["/static/swift/plantoir-swift-worker.js", ENGINE_HEADERS], ["/index.css", {}]]
const wrong = []
for (const [address, want] of cases) {
  const got = headersFor(pub, address)
  if (JSON.stringify(got) !== JSON.stringify(want)) wrong.push(address + " " + JSON.stringify(got))
}
console.log(JSON.stringify(wrong))
"""
said = subprocess.run(["node", "--input-type=module", "-e", script, str(public)], capture_output=True, text=True)
try:
    wrong = json.loads(said.stdout.strip().splitlines()[-1])
except Exception:
    wrong = [f"the preview's rule did not run: {said.stderr.strip()[:300]}"]
for item in wrong:
    problems.append(f"the preview's headers: {item}")
postscript = (public / "postscript.js").read_text(encoding="utf-8", errors="ignore") if (public / "postscript.js").is_file() else ""
if "cross-origin-embedder-policy" not in postscript:
    problems.append("the site's script does not carry the router's isolation check (PLANTOIR-ISOLATION-NAV)")
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
LIVEPY
then
  pass "live input: the publish's rule and the preview's agree on the built pages - code that can ask is isolated (Python, Swift, a printable page), a page with a frame keeps the box and is named on a note line, plain pages get nothing, the engine folders get their own header - and the site's router carries the isolation check (#583)"
else
  fail "live input: the built pages are not isolated as codeRunnerBlocks.isolation says (#583)"
fi

# ---- 6j, continued: a folder deploy's links (#849), over the built site ----
# The folder form of the REAL built site, made again in a temporary folder:
# every link, and every address the scripts make (run by node), is looked up on
# the disk as a host with no settings looks. The built site must fail it.
if (cd scripts && python3 "$(ran_by_name test_folder_site.py)" --site "../$SITE_PUBLIC") >/tmp/verify_folder_site_site.log 2>&1; then
  pass "a folder deploy's links name real files on any web host: $(tail -1 /tmp/verify_folder_site_site.log) (#849)"
else
  fail "a folder deploy of the built site has a link that names no file, or an address that shows .html (#849)"
  cat /tmp/verify_folder_site_site.log
fi

# The folder form that build left beside public/, through the container's
# shared folder: a file that does not change is one file with two names, or a
# course with large media would take twice the room. A link the shared folder
# refused would have become a copy without a word, so it is asked here.
if FOLDER_FORM_LINKS="$(python3 - "$SITE_PUBLIC" <<'FOLDERLINKSPY'
import os
import sys
public = sys.argv[1]
form = os.path.join(os.path.dirname(public), "folder-site")
shared = apart = extra = 0
for folder, _, names in os.walk(form):
    for name in names:
        made = os.path.join(folder, name)
        twin = os.path.join(public, os.path.relpath(made, form))
        if os.path.exists(twin) and os.path.samefile(made, twin):
            shared += 1
            continue
        extra += os.path.getsize(made)
        if not name.endswith(".html") and name not in ("prescript.js", "postscript.js", "sitemap.xml", "index.xml"):
            apart += 1
print(f"{shared} files shared, {apart} copied, {extra / 1e6:.1f} MB of its own")
sys.exit(0 if shared > 0 and apart == 0 else 1)
FOLDERLINKSPY
)"; then
  pass "the folder form the build left shares every file that does not change with public/: $FOLDER_FORM_LINKS (#849)"
else
  fail "the folder form the build left is missing, or holds copies of files public/ has: ${FOLDER_FORM_LINKS:-nothing read} (#849)"
fi

# ---- 6j, continued: page addresses on Netlify (#628), as the build left them ----
# The REAL built site, transformed as a Netlify publish would send it: every
# page keeps its inline scripts' hashes, changes nothing on a second pass,
# keeps every data-slug and wears the marker once, no same-site page link
# keeps a capital in its path, and no page the BUILD wrote carries the marker.
# The site's script carries the router's, the link previews' and search's
# edit once each (the function reads dataset.plantoirPaths once per file; a
# doubled edit would read it six times). The build keeps no scaffold beside public/, so the
# script is where the edit is seen; test_netlify_paths.py pins the marker.
if (cd scripts && python3 "$(ran_by_name test_netlify_paths.py)" --site "../$SITE_PUBLIC") >/tmp/verify_netlify_paths_site.log 2>&1 \
   && [ "$(grep -o 'plantoirPaths' "$SITE_PUBLIC/postscript.js" 2>/dev/null | wc -l | tr -d ' ')" = "3" ]; then
  pass "page addresses on Netlify: the built site's links lower-case as a Netlify publish sends them with nothing else moved - $(tail -1 /tmp/verify_netlify_paths_site.log) - and the router and link previews carry the edit once (#628)"
else
  fail "page addresses on Netlify: the built site does not take the netlifyPageAddresses rule, or the router's edit is missing or doubled (#628)"
  cat /tmp/verify_netlify_paths_site.log
fi

# ---- 6k. Self-check quizzes (#563), as the build left them ----
# The site's side: every quiz on the planted Quiz Fixture is the kind - or
# the problem - contracts/shared-rules.json -> quizCallouts.recognise says,
# in order, with its correct choices or answer lines, and the CR LF page too
# (S1). The folder check's side: one plantoir: error: line per problem, with
# the quiz's place and its line in the teacher's file, one quizzesNotReady
# finding, and no line saying the two read a quiz differently. The
# look-alikes are no quiz; no tick reaches a quiz page; no planted answer or
# explanation is in the search index, the feed, the sitemap or a summary
# (Q5, S3); every word the site shows is in its script; the hidden page is
# named nowhere; a transcluded quiz keeps its own page's name (S5).
if python3 - "$SITE_PUBLIC" /tmp/verify_main_build.log <<'QUIZPY'
import html, json, re, sys
from pathlib import Path
public, log = Path(sys.argv[1]), Path(sys.argv[2])
rules = json.load(open("contracts/shared-rules.json", encoding="utf-8"))["quizCallouts"]
problems = []
said = log.read_text(encoding="utf-8", errors="replace") if log.is_file() else ""
def page(name):
    path = public / name
    return path.read_text(encoding="utf-8") if path.is_file() else ""
def quizzes_in(text):
    found = []
    for attributes in re.findall(r'<blockquote class="[^"]*\bplantoir-quiz\b[^"]*"([^>]*)>', text):
        get = lambda name: (re.search(name + r'="([^"]*)"', attributes) or [None, None])[1]
        found.append({"n": get("data-quiz-n"), "kind": get("data-quiz-kind"), "problem": get("data-quiz-problem"),
                      "data": json.loads(html.unescape(get("data-quiz") or "{}")), "source": get("data-quiz-source")})
    return found
# The fixture, case by case, as the plant laid it out.
fixture_lines = Path("courses/EXC2O/Quiz Fixture.md").read_text(encoding="utf-8").split("\n")
expected, lines_said = [], []
top = 0
for number, case in enumerate(rules["recognise"]["cases"], start=1):
    if "\r" in case["markdown"]:
        continue
    start = fixture_lines.index(f"Case {number}: {case['name']}.") + 3  # its markdown's first line, 1-based
    for quiz in case["quizzes"]:
        n = None
        if quiz.get("problem") != "notAtTopLevel":
            top += 1
            n = top
        if "problem" in quiz:
            expected.append(("notReady", quiz["problem"], {}))
            reason = rules["words"]["problems"][quiz["problem"]]
            for key, value in quiz.get("fill", {}).items():
                reason = reason.replace("{" + key + "}", str(value))
            where = f"quiz {n}, line {start + quiz['line'] - 1}" if n is not None else f"line {start + quiz['line'] - 1}"
            lines_said.append(f"plantoir: error: Quiz Fixture.md: {where}: {reason}")
        else:
            data = {"correct": quiz["correct"]} if quiz["kind"] in ("single", "multiple") else {"answers": quiz["answers"]}
            expected.append((quiz["kind"], None, data))
got = [(quiz["kind"], quiz["problem"], quiz["data"] if quiz["kind"] != "notReady" else {}) for quiz in quizzes_in(page("Quiz-Fixture.html"))]
if got != expected:
    problems.append(f"Quiz Fixture's quizzes are not the contract's: got {got}, expected {expected}")
for line in lines_said:
    if line not in said:
        problems.append("the build did not say: " + line)
# Only the quiz lines are counted: a line another kind of block leaves on this
# page (a 3D model whose file the fixture does not plant, #691) starts with
# that block's own name and is judged by its own check.
counted = len(re.findall(r"plantoir: error: Quiz Fixture\.md: (?:quiz \d+, )?line ", said))
if counted != len(lines_said):
    problems.append(f"the build said {counted} plantoir: error: lines for Quiz Fixture, expected {len(lines_said)}")
# Quiz Read Differently is read differently on purpose (#644, checked in
# 6k's next part); no other page may be.
elsewhere = "\n".join(line for line in said.splitlines() if "Quiz Read Differently.md" not in line)
if rules["words"]["problems"]["readDifferently"] in elsewhere:
    problems.append("the site and the folder check read a quiz differently: " + re.search(r"plantoir: error: [^\n]*" + re.escape(rules["words"]["problems"]["readDifferently"][:30]), elsewhere).group(0))
markers = [line for line in said.splitlines() if "PLANTOIR_HEALTH:" in line and '"quizzesNotReady"' in line]
if len(markers) != 1 or f'"sentence": "{len(lines_said)} self-check questions' not in markers[0]:
    problems.append(f"expected one quizzesNotReady finding for {len(lines_said)} questions, got {markers}")
crlf = quizzes_in(page("Quiz-CRLF.html"))
if [(quiz["kind"], quiz["data"]) for quiz in crlf] != [("short", {"answers": ["$2^7$"]})]:
    problems.append(f"the page saved with CR LF read as {crlf}")
shown = page("Quiz-Code-Shown.html")
if not shown or "plantoir-quiz\"" in shown or "data-quiz" in shown:
    problems.append("Quiz Code Shown is missing or was made a quiz")
code = re.sub(r"<span[^>]*>|</span>", "", shown).replace("&gt;", ">")
if len(re.findall(r"<code>> \[!quiz\] Shown as code[^\n]*\n> > \[!answer\]- Answer\n> > a\n</code>", code)) != 3:
    problems.append("quiz syntax shown as indented code was changed (a line added to the code)")
if "Quiz Code Shown" in "\n".join(line for line in said.splitlines() if "plantoir: error:" in line):
    problems.append("quiz syntax shown as indented code was named as a folder problem")
summary = re.findall(r'<meta name="description" content="([^"]*)"', page("Quiz-Summary.html"))
if summary != ["Fill … and …."]:
    problems.append(f"a summary that opens with blanks reads {summary}, expected 'Fill … and ….'")
lookalikes = page("Quiz-Lookalikes.html")
if not lookalikes or "plantoir-quiz" in lookalikes or "data-quiz" in lookalikes:
    problems.append("Quiz Lookalikes is missing or was made a quiz")
from html.parser import HTMLParser
class TickInsideAQuiz(HTMLParser):
    """A ticked box anywhere inside a quiz's blockquote (the answer key)."""
    def __init__(self):
        super().__init__()
        self.stack, self.ticked = [], 0
    def handle_starttag(self, tag, attrs):
        attributes = dict(attrs)
        if tag == "blockquote":
            inside = bool(self.stack and self.stack[-1]) or "plantoir-quiz" in (attributes.get("class") or "").split()
            self.stack.append(inside)
        elif tag == "input" and "checked" in attributes and self.stack and self.stack[-1]:
            self.ticked += 1
    def handle_endtag(self, tag):
        if tag == "blockquote" and self.stack:
            self.stack.pop()
for name in ("Quiz-Fixture.html", "Quiz-Playground.html", "Quiz-Printable.html", "Quiz-Key.html", "Quiz-CRLF.html", "Quiz-Host.html"):
    reader = TickInsideAQuiz()
    reader.feed(page(name))
    if reader.ticked:
        problems.append(f"{name} carries {reader.ticked} ticked box(es) inside a quiz (the answer key)")
host = quizzes_in(page("Quiz-Host.html"))
if [(quiz["n"], quiz["source"]) for quiz in host] != [("1", "Quiz-Host"), ("1", "Quiz-Source")]:
    problems.append(f"the transcluded quiz did not keep its own page's name: {host}")
# Answers and explanations: only on their own pages, never in a summary.
for path in public.rglob("*"):
    if not path.is_file() or path.suffix not in (".html", ".json", ".xml", ".txt"):
        continue
    text = path.read_text(encoding="utf-8", errors="replace")
    for secret in ("playground-explain-7f3a", "printable-answer-7f3a", "printable-explain-7f3a", "summary-answer-7f3a", "key-answer-511", "key-explain-511"):
        if secret in text and path.name not in ("Quiz-Playground.html", "Quiz-Printable.html", "Quiz-Key.html", "Quiz-Summary.html"):
            problems.append(f"{secret} is in {path.relative_to(public)}")
playground = page("Quiz-Playground.html")
for summary in re.findall(r'<meta (?:name="description"|property="og:description") content="([^"]*)"', playground):
    if "2^7" in summary or "playground-explain" in summary:
        problems.append("Quiz Playground's summary gives its answer away: " + summary)
index = json.loads(page("static/contentIndex.json") or "{}")
if "2^7" in index.get("Quiz-Playground", {}).get("content", "x2^7"):
    problems.append("the search index holds Quiz Playground's answer")
if "lookalike-answer-7f3a" not in index.get("Quiz-Lookalikes", {}).get("content", ""):
    problems.append("a top-level [!answer] outside a quiz was taken out of the search index")
script = page("postscript.js")
client = Path("support/quartz/components/scripts/quiz.inline.ts").read_text(encoding="utf-8")
for key in sorted(set(re.findall(r'\bword\("([A-Za-z]+)"', client))):
    value = rules["words"]["site"][key]
    if value not in script and json.dumps(value)[1:-1] not in script:
        problems.append(f"the site's script does not carry words.site.{key}")
if (public / "Quiz-Hidden.html").exists() or "Quiz Hidden" in "\n".join(line for line in said.splitlines() if "plantoir: error:" in line):
    problems.append("the hidden quiz page was built or named")
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
QUIZPY
then
  pass "self-check quizzes: every quiz the contract names is read alike by the site and the folder check, each problem said with its line, the look-alikes and the hidden page left alone, no tick and no answer on the site but where a student asks for it (#563)"
else
  fail "self-check quizzes: one of the checks above failed (#563)"
fi

# ---- 6k, continued: a quiz the site reads differently is a folder problem (#644) ----
# Quiz Read Differently: the folder check reads its quiz as fine, the site as
# not ready (the problem the site found, never assumed). The site prints its
# safety net's plantoir: error: line while it parses the page, and then -
# from the site's own build, in the SAME call to scripts/site_said.py as
# Plain Code Fixture's block - ONE PLANTOIR_HEALTH: line naming it
# (siteHealth.checks -> quizzesReadDifferently), right after the code's,
# with the dialog's sentence on the console too; quizzesNotReady is not
# moved by it.
if python3 - "$SITE_PUBLIC" /tmp/verify_main_build.log "$HIT_COURSE" <<'QUIZSAIDPY'
import html, json, re, sys
from pathlib import Path
sys.dont_write_bytecode = True
public, log, course = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3])
problems = []
rules = json.load(open("contracts/shared-rules.json", encoding="utf-8"))
quiz_rules = rules["quizCallouts"]
check = next(entry for entry in rules["siteHealth"]["checks"] if entry["name"] == "quizzesReadDifferently")
prefix = rules["siteHealth"]["marker"]["prefix"]
said = log.read_text(encoding="utf-8", errors="replace") if log.is_file() else ""
built = public / "Quiz-Read-Differently.html"
page = built.read_text(encoding="utf-8") if built.is_file() else ""
kinds = []
for attributes in re.findall(r'<blockquote class="[^"]*\bplantoir-quiz\b[^"]*"([^>]*)>', page):
    get = lambda name: (re.search(name + r'="([^"]*)"', attributes) or [None, None])[1]
    kinds.append((get("data-quiz-kind"), get("data-quiz-problem")))
if not page:
    problems.append("Quiz-Read-Differently.html was not built")
elif kinds != [("notReady", "choicesInHtml")]:
    problems.append(f"the site did not read Quiz Read Differently's quiz as not ready: {kinds}")
source = (course / "Quiz Read Differently.md").read_text(encoding="utf-8")
line = source.splitlines().index("> [!quiz] Which is the right choice?") + 1
error = f"plantoir: error: Quiz Read Differently.md: quiz 1, line {line}: {quiz_rules['words']['problems']['readDifferently']}"
if said.count(error) != 1:
    problems.append(f"the site said {said.count(error)} times, not once: {error}")
if len(re.findall(r"plantoir: error: Quiz Read Differently\.md: ", said)) != 1:
    problems.append("the build said another plantoir: error: line for Quiz Read Differently (the folder check must find nothing)")
markers = [text[text.index(prefix):].strip() for text in said.splitlines()
           if prefix in text and '"quizzesReadDifferently"' in text]
sentence = (check["sentence"].replace("{page}", "Quiz Read Differently").replace("{course}", "EXC2O")
            .replace("{section}", "1"))
reason = check["reasons"]["shownWithNote"].replace("{problem}", quiz_rules["words"]["problems"]["choicesInHtml"])
piece = (check["quizLine"].replace("{page}", "Quiz Read Differently").replace("{n}", "1")
         .replace("{line}", str(line)).replace("{reason}", reason))
detail = check["detail"].replace("{quizzes}", piece)
if len(markers) != 1:
    problems.append(f"{len(markers)} quizzesReadDifferently markers, not one")
else:
    finding = json.loads(markers[0][len(prefix):])
    want = {"name": "quizzesReadDifferently", "sentence": sentence, "detail": detail,
            "fixable": False, "course": "EXC2O", "section": 1}
    if finding != want:
        problems.append(f"the finding is {finding}, not {want}")
    if said.find(error) > said.find(markers[0]):
        problems.append("the folder problem came before the site's own plantoir: error: line")
    # One call: the code's marker and the quizzes' are adjacent, the code's first.
    health = [text for text in said.splitlines() if prefix in text]
    names = [json.loads(text[text.index(prefix) + len(prefix):]).get("name") for text in health]
    at = names.index("quizzesReadDifferently")
    if at == 0 or names[at - 1] != "runnableCodeShownAsPlainCode":
        problems.append(f"the two site findings are not one call's, the code's first: {names}")
if ("⚠️  " + sentence) not in said:
    problems.append("the console does not show the dialog's sentence: " + sentence)
not_ready = [text for text in said.splitlines() if prefix in text and '"quizzesNotReady"' in text]
if len(not_ready) != 1 or "Quiz Read Differently" in not_ready[0]:
    problems.append(f"the quizzesNotReady finding changed: {not_ready}")
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
QUIZSAIDPY
then
  pass "a quiz the site reads differently: Quiz Read Differently's quiz is fine to the folder check and not ready on the site, named once on the safety net's plantoir: error: line and then as ONE quizzesReadDifferently folder problem from the site's own build, in the same call as the code's, with the site's own problem, the dialog's sentence and its line in the teacher's file (#644)"
else
  fail "a quiz the site reads differently: it is not said as a folder problem (#644)"
fi

# ---- 6l. Task boxes students tick (#519), as the build left them ----
# Every task box outside a quiz, on every page of the site, lost `disabled`,
# carries plantoir-task, the page it was written on and an id, and sits first
# in a plantoir-task-label; Task Fixture's and Task CRLF's ids are the
# contract's itemText ids in order (so the real build - Quartz's text
# transform, a callout's inserted line, a page saved with CR LF - stamps what
# the contract says); Task Host's transcluded copies carry Task-Fixture; every
# box inside a quiz (a not-ready quiz's choices) is still disabled and
# unstamped; the script and the styles are in every page's postscript.js and
# index.css.
if python3 - "$SITE_PUBLIC" <<'TASKPY'
import json, sys
from html.parser import HTMLParser
from pathlib import Path
public = Path(sys.argv[1])
rules = json.load(open("contracts/shared-rules.json", encoding="utf-8"))["taskBoxes"]
problems = []
class Boxes(HTMLParser):
    """Each checkbox in a task item: its attributes, whether a quiz holds it,
    and whether it opens a plantoir-task-label."""
    def __init__(self):
        super().__init__()
        self.quiz_depth, self.stack, self.boxes, self.last_start = 0, [], [], None
    def handle_starttag(self, tag, attrs):
        attributes = dict(attrs)
        classes = (attributes.get("class") or "").split()
        if tag == "input" and attributes.get("type") == "checkbox":
            in_task_item = any(item == "li-task" for item in self.stack[-2:])
            first_in_label = self.last_start is not None and self.last_start[0] == "label" \
                and "plantoir-task-label" in self.last_start[1]
            self.boxes.append({"attributes": attributes, "in_quiz": self.quiz_depth > 0,
                               "first_in_label": first_in_label, "task_item": in_task_item or first_in_label})
        if tag not in ("input", "img", "br", "hr", "meta", "link", "wbr", "source"):
            marker = "li-task" if tag == "li" and "task-list-item" in classes else tag
            quiz = tag == "blockquote" and "plantoir-quiz" in classes
            self.stack.append(marker)
            if quiz or (self.quiz_depth > 0):
                self.quiz_depth += 1
        self.last_start = (tag, classes)
    def handle_endtag(self, tag):
        if tag in ("input", "img", "br", "hr", "meta", "link", "wbr", "source"):
            return
        if self.stack:
            self.stack.pop()
            if self.quiz_depth > 0:
                self.quiz_depth -= 1
        self.last_start = None
def boxes_in(path):
    reader = Boxes()
    reader.feed(path.read_text(encoding="utf-8", errors="replace"))
    return reader.boxes
tickable, kept, pages = 0, 0, 0  # boxes outside quizzes, inside them, pages holding either
for path in sorted(public.rglob("*.html")):
    found = boxes_in(path)
    if found:
        pages += 1
    for box in found:
        attributes = box["attributes"]
        if not box["task_item"]:
            continue  # a checkbox a page wrote itself is not a task item (review F5)
        stamped = "plantoir-task" in (attributes.get("class") or "").split()
        if box["in_quiz"]:
            if attributes.get("class") and "plantoir-quiz-input" in attributes["class"]:
                continue
            kept += 1
            if stamped or "data-task-item" in attributes or "disabled" not in attributes:
                problems.append(f"{path.relative_to(public)}: a box inside a quiz was changed: {attributes}")
            continue
        tickable += 1
        if not stamped or "disabled" in attributes or not attributes.get("data-task-page") \
                or len(attributes.get("data-task-item") or "") != 8 or not box["first_in_label"]:
            problems.append(f"{path.relative_to(public)}: a task box outside a quiz was not made tickable: {attributes}")
def ids_on(name):
    path = public / name
    return [box["attributes"].get("data-task-item") for box in boxes_in(path)] if path.is_file() else None
def pages_on(name):
    path = public / name
    return [box["attributes"].get("data-task-page") for box in boxes_in(path)] if path.is_file() else None
expected = []
for case in rules["itemText"]["cases"]:
    if not case.get("crlf"):
        expected += [item["id"] for item in case["items"]]
fixture = ids_on("Task-Fixture.html")
if fixture is None or fixture[:len(expected)] != expected or len(fixture) != len(expected) + 3:
    problems.append(f"Task Fixture's ids are not the contract's: got {fixture}, expected {expected} and the Checklist's three")
crlf = [case for case in rules["itemText"]["cases"] if case.get("crlf")][0]
if ids_on("Task-CRLF.html") != [item["id"] for item in crlf["items"]]:
    problems.append(f"the page saved with CR LF reads {ids_on('Task-CRLF.html')}")
if set(pages_on("Task-Fixture.html") or ["none"]) != {"Task-Fixture"}:
    problems.append(f"Task Fixture's boxes name {set(pages_on('Task-Fixture.html') or [])}")
host = pages_on("Task-Host.html")
if host != ["Task-Host"] + ["Task-Fixture"] * 6:
    problems.append(f"the transcluded boxes did not keep their source page's name: {host}")
if (ids_on("Task-Host.html") or [None])[1:4] != (fixture or [None, None, None])[-3:]:
    problems.append("a transcluded box's id is not its source's")
raw = boxes_in(public / "Task-Raw-Box.html") if (public / "Task-Raw-Box.html").is_file() else []
if len(raw) != 1 or raw[0]["task_item"] or "plantoir-task" in (raw[0]["attributes"].get("class") or ""):
    problems.append(f"Task Raw Box's own checkbox was read as a task item or changed: {raw}")
if kept == 0:
    problems.append("no box inside a quiz was found to check (the not-ready quizzes on Quiz Fixture have some)")
script = (public / "postscript.js").read_text(encoding="utf-8") if (public / "postscript.js").is_file() else ""
style = (public / "index.css").read_text(encoding="utf-8") if (public / "index.css").is_file() else ""
if "plantoir:task:" not in script:
    problems.append("the site's script does not carry the task boxes'")
if "plantoir-task-label" not in style:
    problems.append("the site's styles do not carry the task boxes'")
for problem in problems[:20]:
    print("   " + problem)
print(f"   {tickable} task boxes outside quizzes on {pages} pages; {kept} inside quizzes")
sys.exit(1 if problems else 0)
TASKPY
then
  pass "task boxes: every box outside a quiz on every page is tickable, labelled and stamped with its page and the contract's id (a callout, a rewritten link and CR LF included), a transcluded box keeps its source page, and a quiz's boxes are left as they were (#519)"
else
  fail "task boxes: one of the checks above failed (#519)"
fi

# ---- 6m. My Progress (#545), as the build left it ----
# The page and the manifest are there; Progress Fixture's row is in the
# manifest under Unit 1, Day 2 in the Unit 1 table with exactly its four
# counted items, the contract's ids of their words, the teacher's [x] ticked;
# the page draws no date line (no content-meta: Q6); the two items
# outside the section are not; Key Links' first bullet links the page, once;
# the page has no Backlinks list; the sidebar's pin carries the page's slug
# and All Classes; and the build said so on its PLANTOIR_MY_PROGRESS: line.
if python3 - "$SITE_PUBLIC" <<'PROGRESSPY'
import json, re, sys
from pathlib import Path
sys.path.insert(0, "scripts")
site = Path(sys.argv[1])
problems = []
def fnv1a(text):
    value = 0x811c9dc5
    data = text.encode("utf-16-le")
    for index in range(0, len(data), 2):
        value ^= data[index] | (data[index + 1] << 8)
        value = (value * 0x01000193) & 0xffffffff
    return format(value, "08x")
rules_words = json.load(open("contracts/shared-rules.json", encoding="utf-8"))["myProgress"]["words"]
manifest_path = site / "progress-manifest.json"
page_path = site / "My-Progress.html"
if not manifest_path.is_file() or not page_path.is_file():
    problems.append("My-Progress.html or progress-manifest.json is missing")
else:
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    rows = []
    for unit in manifest["units"]:
        for known in unit["classes"]:
            for page in known["pages"]:
                rows.append((unit["label"], known["label"], page))
    for page in manifest["other"]["pages"]:
        rows.append((manifest["other"]["label"], None, page))
    mine = [row for row in rows if row[2]["title"] == "Progress Fixture"]
    # #603: each item also carries its words, read off the built page's
    # label, and its success-criteria heading's anchor.
    want = [{"id": fnv1a(text), "checked": False, "text": text, "anchor": "success-criteria"} for text in
            ("I can name a variable", "I can print a value", "I can comment my code", "I can read an error message")]
    want[2]["checked"] = True
    # #603: the third and fourth items sit under the section's two sub-headings.
    want[2]["group"] = "Knowledge and Understanding"
    want[3]["group"] = "Tests of success:"
    if len(mine) != 1:
        problems.append(f"Progress Fixture is in the manifest {len(mine)} times")
    else:
        unit, label, page = mine[0]
        if (unit, label, page["slug"]) != ("Unit 1", "Unit 1, Day 2", "Progress-Fixture"):
            problems.append(f"Progress Fixture is under {unit} / {label} at {page['slug']}")
        if page["items"] != want:
            problems.append(f"Progress Fixture counts {page['items']}, expected {want}")
    html = page_path.read_text(encoding="utf-8")
    if "data-plantoir-progress" not in html:
        problems.append("My-Progress.html has no placeholder for the page's script")
    if 'class="backlinks"' in html:
        problems.append("My-Progress.html carries a Backlinks list")
    if "content-meta" in html:
        problems.append("My-Progress.html shows a date line")
    if 'name="description" content="' + rules_words["description"] + '"' not in html:
        problems.append("My-Progress.html's meta description is not words.description")
key_links = (site / "Key-Links.html").read_text(encoding="utf-8")
article = key_links.split("<article", 1)[-1].split("</article>", 1)[0]
links = re.findall(r'<li><a href="([^"]*)"', article)
if not links or not links[0].endswith("My-Progress"):
    problems.append(f"Key Links' first bullet is {links[:1]}, not My Progress")
if sum(1 for link in re.findall(r'href="([^"]*)"', article) if link.endswith("My-Progress")) != 1:
    problems.append("Key Links does not link My Progress exactly once")
script = (site / "postscript.js").read_text(encoding="utf-8")
if '{slug:"My-Progress",after:["All-Classes"]}' not in script:
    problems.append("the sidebar's pin does not carry the page's slug and All Classes")
if "progress-manifest.json" not in script:
    problems.append("the page's script is not in postscript.js")
log = Path("/tmp/verify_main_build.log").read_text(encoding="utf-8", errors="replace")
if 'PLANTOIR_MY_PROGRESS: {"course": "EXC2O", "section": 1, "built": true' not in log:
    problems.append("the build printed no PLANTOIR_MY_PROGRESS: line saying it made the page")
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
PROGRESSPY
then
  pass "My Progress: the page and the manifest built, Progress Fixture's four counted items under Unit 1, Day 2 with the contract's ids and the teacher's [x], Key Links' first bullet, no date line and no Backlinks list, the sidebar's pin, and the build's marker line (#545)"
else
  fail "My Progress: one of the checks above failed (#545)"
fi

# ---- 6n. Every example in the page-authoring skill, as the build left it (#596) ----
# Each example the skill gives (planted above as "Authoring Example NN") is
# read back from the built site as the feature the skill says it is: every
# example must match exactly ONE claim below and every claim exactly one
# example, so an example added to the skill without a claim here fails, as
# does a claim whose example was edited away. "Authoring Claims" carries what
# the prose says: two prices in a paragraph are read as maths and `\$` is
# not, a spaced `$ x $` is typeset, a [words](Page Name.md) link is not a
# link, and an unknown callout kind is still a callout with its own title.
if python3 - "$SITE_PUBLIC" support/agent_guidance/skills/plantoir-page-authoring/SKILL.md <<'AUTHORPY'
import os, re, sys
from pathlib import Path
public, skill_path = Path(sys.argv[1]), Path(sys.argv[2])
lines = skill_path.read_text(encoding="utf-8").split("\n")
examples, index = [], 0
while index < len(lines):
    opening = re.match(r"^(`{3,})(markdown|mermaid)\s*$", lines[index])
    if not opening:
        index += 1
        continue
    fence, kind, body = opening.group(1), opening.group(2), []
    index += 1
    while index < len(lines) and lines[index] != fence:
        body.append(lines[index])
        index += 1
    index += 1
    text = "\n".join(body)
    examples.append("```mermaid\n" + text + "\n```" if kind == "mermaid" else text)
def article(page):
    path = public / f"{page}.html"
    if not path.is_file():
        return None
    html = path.read_text(encoding="utf-8", errors="replace")
    found = re.search(r"<article[^>]*>(.*?)</article>", html, re.S)
    return found.group(1) if found else ""
def tasks(html):
    return len(re.findall(r'<input type="checkbox"[^>]*class="plantoir-task"', html))
def has_file(href):
    return (public / href.lstrip("./")).is_file()
def phet_credit_reads(html_text):
    """Every PhET credit line on the page reads PhET's sentence, as the
    contract has it (phetFences.attribution.sentence), its links' words
    included; at least one is there (#674)."""
    import html as html_module, json
    sentence = json.loads(Path("contracts/shared-rules.json").read_text(encoding="utf-8"))["phetFences"]["attribution"]["sentence"]
    lines = re.findall(r'<p class="pl-phet-attribution">(.*?)</p>', html_text or "", re.S)
    read = [" ".join(html_module.unescape(re.sub(r"<[^>]+>", "", line)).split()) for line in lines]
    return len(read) > 0 and all(one == sentence for one in read)
def geogebra_specs(html_text):
    import html as html_module, json
    return [json.loads(html_module.unescape(spec)) for spec in
            re.findall(r'<figure class="pl-figure pl-geogebra"[^>]*data-geogebra="([^"]*)"', html_text or "")]
def right_cells_holding(html, number):
    """How many right-aligned table cells are the one KaTeX number `number` -
    the cell itself, so a "0.0" elsewhere on the page does not count (#715
    L5). Right-aligned since #715's refinement of 2026-11-01: a column that
    mixes whole numbers and decimals is right-aligned, so its points line up."""
    cell = r'<td style="text-align:right;"><span class="katex">(?:(?!</td>).)*?<span class="mord">' + re.escape(number) + r'</span>(?:(?!</td>).)*?</td>'
    return len(re.findall(cell, html, re.S))


# (a text only that example holds, what it must build as, the check)
claims = [
    ("title: Slope as a Rate of Change", "settings: the title, tags and maths",
     lambda a, p: "Slope as a Rate of Change" in p["full"] and 'class="katex"' in a and "tags/unit-2" in p["full"]),
    ("==highlighted==", "text: bold, italic, struck, highlighted, arrows, keys",
     lambda a, p: all(s in a for s in ("<strong>bold</strong>", "<em>italic</em>", "<del>", 'class="text-highlight"', "→", "⇒", "<kbd>Ctrl</kbd>"))),
    ("> [!warning] Where people usually go wrong", "callouts: a titled warning and an untitled tip",
     lambda a, p: 'data-callout="warning"' in a and "Where people usually go wrong" in a and re.search(r'data-callout="tip".*?<p>Tip</p>', a, re.S)),
    ("> [!success]- Worked answer", "foldable callouts: one folded shut, one open",
     lambda a, p: re.search(r'class="callout success is-collapsible is-collapsed"', a) and re.search(r'class="callout example is-collapsible"(?! is-collapsed)', a)),
    ("> [!answer]- Answers", "an exercise page's answers: one box folded shut, titled Answers, each answer numbered in bold (#1057)",
     lambda a, p: len(re.findall(r'class="callout answer is-collapsible is-collapsed"', a)) == 1
     and re.search(r"<p>Answers\s*</p>", a) and "<strong>5.</strong>" in a and "<strong>6.</strong>" in a),
    ("graph LR", "a Mermaid flowchart",
     lambda a, p: '<code class="mermaid"' in a and "Read the problem" in a),
    ("pie title How a class period is spent", "a Mermaid pie chart",
     lambda a, p: '<code class="mermaid"' in a and "pie title" in a),
    ("| Representation | Shows best | Hides |", "a table with maths in a cell",
     lambda a, p: "<table>" in a and re.search(r"<td>Equation <span class=\"katex\"", a)),
    ("| $x$ | $y = 0.5x^2$ |", "a table of values: the column with negatives and the one mixing whole numbers and decimals both right-aligned under their headings, 2.0 beside 0.5 (#715)",
     lambda a, p: len(re.findall(r'<td style="text-align:right;"><span class="katex"', a)) == 10
     and len(re.findall(r'<td style="text-align:center;"><span class="katex"', a)) == 0
     and len(re.findall(r'<th style="text-align:right;"><span class="katex"', a)) == 2
     and right_cells_holding(a, "2.0") == 2 and right_cells_holding(a, "0.0") == 1),
    ("Chemistry works too", "inline, display and chemistry maths",
     lambda a, p: 'class="katex-display"' in a and "\\ce" not in re.sub(r"<annotation.*?</annotation>", "", a, flags=re.S) and "katex-error" not in a),
    ("def slope(x1, y1, x2, y2):", "a coloured code block with line numbers, and code in a sentence",
     lambda a, p: 'data-language="python"' in a and a.count("data-line") >= 4 and "<code>print()</code>" in a
     and "font-variant-ligatures" in (public / "index.css").read_text(encoding="utf-8")),
    ("text wrap", "two text blocks that wrap, an error message and a commit message to copy, and a drawing marked nowrap that does not (#653, #758)",
     lambda a, p: a.count('class="plantoir-text-wrap"') == 2 and len(re.findall(r'<pre[^>]*data-language="text"', a)) == 3
     and "FileNotFoundError" in a and "Stop the score going below zero" in a and "+-------+-------+-------+" in a),
    ("- [ ] Estimate before calculating", "a checklist students tick, one box ticked to start",
     lambda a, p: tasks(a) == 3 and len(re.findall(r'<input type="checkbox" checked class="plantoir-task"', a)) == 1),
    ("## Success criteria", "a page with three success criteria (one ticked) and a checklist under another heading",
     lambda a, p: 'id="success-criteria"' in a and 'id="practice"' in a and tasks(a) == 4
     and len(re.findall(r'<input type="checkbox" checked class="plantoir-task"', a)) == 1 and 'class="katex"' in a),
    ("See [[Slope]] before class.", "links: a page, other words, a heading, a website",
     lambda a, p: 'href="./Slope"' in a and ">what slope means<" in a and 'href="./Slope#finding-the-slope-from-two-points"' in a and 'class="external"' in a),
    ("![[Slope]]", "one page shown inside another, whole and by a heading",
     lambda a, p: a.count('class="transclude"') == 2 and "plantoir-authoring-slope-7f3a" in a and "Rise over run" in a),
    ("[^1]: From *al-jabr*", "a footnote listed at the bottom",
     lambda a, p: "data-footnote-ref" in a and 'class="footnotes"' in a and "al-jabr" in a),
    ("title: Practice - Two-Step Equations", "tags: shown on the page and listed on each tag's page",
     lambda a, p: 'class="internal tag-link"' in p["full"] and (public / "tags" / "unit-2.html").is_file()
     and p["slug"] in (public / "tags" / "unit-2.html").read_text(encoding="utf-8")),
    ("![[cell-diagram.png]]", "pictures and PDFs from Media",
     lambda a, p: len(re.findall(r'<img src="\./Media/cell-diagram\.png"', a)) == 3 and 'width="300"' in a
     and 'alt="A plant cell with the nucleus labelled"' in a and '<iframe src="./Media/Unit-2-Review.pdf" class="pdf" title="Unit 2 Review.pdf">' in a
     and 'href="./Media/Unit-2-Review.pdf"' in a and has_file("Media/cell-diagram.png") and has_file("Media/Unit-2-Review.pdf")),
    ("https://www.youtube.com/watch?v=WUvTyaaNkzM&t=30", "YouTube and Vimeo players from the picture form, privately addressed and titled, a pasted Vimeo player left as written, and no GeoGebra or PhET iframe (#578, #674, #692)",
     lambda a, p: 'src="https://www.youtube-nocookie.com/embed/WUvTyaaNkzM?start=30" title="Slope in two minutes" loading="lazy"' in a
     and 'src="https://player.vimeo.com/video/76979871?dnt=1" title="Mitosis in three minutes" loading="lazy"' in a
     and 'src="https://player.vimeo.com/video/123456789?h=abcdef1234&amp;dnt=1" title="Vimeo video"' in a
     and a.count('class="external-embed plantoir-video ') == 3 and 'www.youtube.com/embed/' not in a
     and '<iframe src="https://player.vimeo.com/video/22439234" width="640" height="360"' in a
     and 'geogebra.org' not in a and 'phet.colorado.edu/sims' not in a),
    ("sim: gas-properties", "a PhET simulation from the site's own copy, with PhET's credit line (#674)",
     lambda a, p: 'class="pl-figure pl-phet"' in a and "static/phet/gas-properties/" in a
     and phet_credit_reads(a)
     and has_file("static/phet/gas-properties/index.html") and has_file("static/phet/gas-properties/ABOUT.txt")),
    ("T:A scale to sing", "a tune drawn by the build, its Play button and the sounds' credit, the player and the flute sound in the site's own copy (#679)",
     lambda a, p: a.count('class="pl-figure pl-music"') == 1 and 'class="abcjs-note ' in a and 'class="pl-music-play"' in a
     and 'class="pl-music-credit"' in a and has_file("static/abcjs/abcjs-basic-min.js")
     and has_file("static/abcjs/LICENSE.md") and has_file("static/abcjs/sounds/flute-mp3/G4.mp3")),
    ("file: RC charging.txt", "a circuit from the site's own simulator, its button, its licence link, and the licence and source beside the simulator (#487)",
     lambda a, p: a.count('class="pl-figure pl-circuit"') == 1 and 'class="pl-circuit-open"' in a
     and "static/circuitjs/licence.html" in a and has_file("static/circuitjs/circuitjs.js")
     and has_file("static/circuitjs/COPYING.txt") and has_file("static/circuitjs/source.zip")
     and not (public / "plantoir").exists()),
    ("file: Slope Angle Conjecture.ggb", "two GeoGebra sketches: a file found in Media and one from commands (#578)",
     lambda a, p: [spec.get("sketch") for spec in geogebra_specs(a)] == ["Media/Slope-Angle-Conjecture.ggb", None]
     and [line["text"] for line in geogebra_specs(a)[1].get("commands", [])] == ["f(x) = 2x + 1", "A = Point(f)"]
     and has_file("Media/Slope-Angle-Conjecture.ggb")),
    ("file: phone-stand.stl", "two 3D models, one from a block and one named as a picture is, and what opens them, in the site's own copy (#691)",
     lambda a, p: a.count('class="pl-figure pl-model"') == 2 and 'data-model-file="Media/phone-stand.stl"' in a
     and 'data-model-file="Media/robot.glb"' in a and a.count('class="pl-model-open"') == 2
     and has_file("Media/phone-stand.stl") and has_file("Media/robot.glb")
     and has_file("static/three/plantoir-viewer.js") and has_file("static/three/LICENSE")),
    ("%% Tomorrow:", "a note only the teacher sees",
     lambda a, p: "Students see only this sentence." in a and "Tomorrow" not in p["full"]),
    ("title: Unit 3 Test Review", "publish: false keeps the page off the site",
     lambda a, p: a is None),
    ("title: Concepts", "a folder's front page with its list",
     lambda a, p: "The clean statement of each idea" in a and 'href="./Rate-of-Change"' in a),
    ("title: Unit 2, Day 3", "a class page: an agenda and a checklist",
     lambda a, p: 'id="agenda"' in a and "Slope-Practice" in a and tasks(a) == 1),
    ("title: Key Links", "Key Links: a list of links",
     lambda a, p: a.count('class="internal') >= 3 and "How Marks Work" in a),
]
problems, used = [], set()
for number, text in enumerate(examples, start=1):
    slug = f"Authoring-Example-{number:02d}"
    matching = [claim for claim in claims if claim[0] in text]
    if len(matching) != 1:
        problems.append(f"example {number} matches {len(matching)} claims here (it must match one): {text[:60]!r}")
        continue
    marker, what, check = matching[0]
    if marker in used:
        problems.append(f"two examples match the claim {marker!r}")
    used.add(marker)
    if os.environ.get("PHET_COPY_MISSING") and "```phet" in text:
        # Left out of the build: no copy of the simulation on this Mac (#674).
        print(f"   example {number} ({what}) not built: no copy of PhET's simulation on this Mac")
        continue
    if os.environ.get("SOUNDS_COPY_MISSING") and "```abc" in text:
        # Left out of the build: no copy of the sounds on this Mac (#679).
        print(f"   example {number} ({what}) not built: no copy of the sounds on this Mac")
        continue
    body = article(slug)
    full = (public / f"{slug}.html").read_text(encoding="utf-8", errors="replace") if body is not None else ""
    if body is None and marker != "title: Unit 3 Test Review":
        problems.append(f"example {number} ({what}): {slug}.html was not built")
        continue
    try:
        ok = check(body, {"full": full, "slug": slug})
    except Exception as error:  # a check that cannot read the page is a failure, said
        ok, what = False, f"{what} ({error})"
    if not ok:
        problems.append(f"example {number} did not build as {what}")
for marker, what, _ in claims:
    if marker not in used:
        problems.append(f"no example in the skill holds {marker!r} ({what})")
claims_page = article("Authoring-Claims") or ""
prose = {
    "two prices in a paragraph are typeset as maths": re.search(r"Money: it costs <span class=\"katex\"", claims_page),
    "\\$ keeps a price a price": "Escaped: it costs $5 and $10 today" in claims_page,
    "a spaced $ x + 1 $ is typeset on the site": re.search(r"Spaced: <span class=\"katex\"", claims_page),
    "[words](Page Name.md) is not a link": "[practice](Slope Practice.md)" in claims_page,
    "an unknown kind is a callout titled as written": re.search(r'data-callout="definition".*?<p>Slope', claims_page, re.S),
}
for said, held in prose.items():
    if not held:
        problems.append(f"the skill says {said}, and the built Authoring Claims page does not show it")
for problem in problems[:30]:
    print("   " + problem)
print(f"   {len(examples)} examples, {len(claims)} claims")
sys.exit(1 if problems else 0)
AUTHORPY
then
  pass "page-authoring skill: every example builds as the feature it claims - settings, text, callouts and folding, Mermaid, tables, a table of values aligned by column (#715), maths, code, a text block that wraps (#653), checklists, success criteria, links, embedded pages, footnotes, tags, Media pictures and PDFs, YouTube/Vimeo/PhET, GeoGebra sketches from a file and from commands (#578), comments, publish: false, a folder's front page, a class page, Key Links - and what its prose says about prices, spaced maths, Markdown links and callout kinds holds (#596)"
else
  fail "page-authoring skill: an example did not build as the feature it claims, or an example has no claim (#596)"
fi

# ---- 6o. Text that wraps (#653), as the build left it ----
# Wrap Fixture's flagged blocks - the top-level one, the folded callout's, the
# list item's and the quiz explanation's - are each the ONLY content of a
# div.plantoir-text-wrap, and its ```text and ```python wrap blocks are in
# none; its first three figures are byte for byte Wrap Plain Twin's (the
# word changes nothing but the wrapper); the class is on no other page but
# the page-authoring skill's example; and index.css carries the rule with
# both of its content declarations (the plain one, then the one with alt
# text). How the blocks LOOK is browser-checks/text_wrap.mjs, below.
if python3 - "$SITE_PUBLIC" <<'WRAPPY'
import re, sys
from pathlib import Path
public = Path(sys.argv[1])
problems = []
def article(name):
    path = public / name
    if not path.is_file():
        problems.append(f"{name} was not built")
        return ""
    found = re.search(r"<article[^>]*>(.*?)</article>", path.read_text(encoding="utf-8"), re.S)
    return found.group(1) if found else ""
FIGURE = re.compile(r'(<div class="plantoir-text-wrap">)?(<figure data-rehype-pretty-code-figure[^>]*>.*?</figure>)(</div>)?', re.S)
fixture, twin = article("Wrap-Fixture.html"), article("Wrap-Plain-Twin.html")
figures = [(bool(m.group(1)) and bool(m.group(3)), m.group(2)) for m in FIGURE.finditer(fixture)]
twins = [m.group(2) for m in FIGURE.finditer(twin)]
wrapped = [inside for inside, _ in figures]
if wrapped != [True, False, False, True, True, True]:
    problems.append(f"Wrap Fixture's figures wrapped {wrapped}, expected [True, False, False, True, True, True] "
                    "(the long block, then text and python wrap unwrapped, then the callout's, the list item's and the quiz's)")
wrappers = fixture.count('class="plantoir-text-wrap"')
if wrappers != 4:
    problems.append(f"Wrap Fixture holds {wrappers} wrappers, expected 4")
for index, (inside, figure) in enumerate(figures):
    if inside and 'data-language="text"' not in figure:
        problems.append(f"Wrap Fixture's figure {index + 1} is wrapped and is not a text block")
if len(figures) >= 3 and len(twins) == 3:
    for index in range(3):
        if figures[index][1] != twins[index]:
            problems.append(f"Wrap Fixture's figure {index + 1} is not byte for byte Wrap Plain Twin's")
else:
    problems.append(f"found {len(figures)} figures on Wrap Fixture and {len(twins)} on Wrap Plain Twin")
if len(figures) >= 3 and 'data-language="python"' not in figures[2][1]:
    problems.append("Wrap Fixture's python wrap block is not a python block")
lines = re.findall(r"<span data-line[ >]", figures[0][1]) if figures else []
if len(lines) != 120 or figures[0][1].count("data-highlighted-line") != 2:
    problems.append(f"the long block has {len(lines)} lines and {figures[0][1].count('data-highlighted-line') if figures else 0} highlighted, expected 120 and 2")
elsewhere = []
for page in public.rglob("*.html"):
    name = str(page.relative_to(public))
    if 'class="plantoir-text-wrap"' in page.read_text(encoding="utf-8", errors="replace"):
        elsewhere.append(name)
examples = [name for name in elsewhere if re.fullmatch(r"Authoring-Example-\d\d\.html", name)]
others = sorted(set(elsewhere) - {"Wrap-Fixture.html"} - set(examples))
if others or len(examples) != 1:
    problems.append(f"the wrapper is on {others or 'no other page'} and on {len(examples)} skill examples (expected none, and one)")
css = (public / "index.css").read_text(encoding="utf-8") if (public / "index.css").is_file() else ""
# The :after rule of its own (the rule before it names :before and :after together).
rule = re.search(r'\.plantoir-text-wrap pre:not\(\.plantoir-flowing\)>code>\[data-line\]:after\{[^}]*content:[^}]*\}', css)
if rule is None:
    problems.append("index.css lacks the wrapped line's :after rule")
else:
    body = rule.group(0)
    plain = re.search(r'content:"((?:\\a …)+)";', body)
    alt = re.search(r'content:"((?:\\a …)+)"/"";', body + ";")
    if plain is None or alt is None or plain.group(1) != alt.group(1) or body.index(plain.group(0)) > body.index('/""'):
        problems.append("index.css's :after rule lacks the plain content then the one with alt text, alike")
    elif plain.group(1).count("…") != 80:
        problems.append(f"index.css's ellipsis string has {plain.group(1).count('…')} rows, expected 80")
if "@media screen{:root .plantoir-text-wrap pre:not(.plantoir-flowing)>code{white-space:pre-wrap;overflow-wrap:anywhere}" not in css:
    problems.append("index.css lacks the screen-only pre-wrap rule")
# #759: the copy button raised over the lines, inside an isolated block. How
# a pointer reaches it is browser-checks/text_wrap.mjs step 8; this is the rule.
if not re.search(r"@media screen\{[^@]*:root \.plantoir-text-wrap pre:not\(\.plantoir-flowing\)\{isolation:isolate\}:root \.plantoir-text-wrap pre:not\(\.plantoir-flowing\)>\.clipboard-button\{z-index:1\}\}", css):
    problems.append("index.css lacks the screen-only rule that raises the copy button over a wrapped block's lines (#759)")
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
WRAPPY
then
  pass "text that wraps, as built: Wrap Fixture's four flagged text blocks (the page's own, a folded callout's, a list item's, a quiz explanation's) each in div.plantoir-text-wrap and its text and python wrap blocks in none, its first three blocks byte for byte the unflagged twin's, the class on no other page but the skill's example, and index.css's screen-only rule with 80 rows of ellipses and alt text, and the one that raises the copy button over the lines inside an isolated block (#653, #759)"
else
  fail "text that wraps: a flagged text block was not wrapped, an unflagged block was, the word changed the block itself, or index.css lacks the rule (#653)"
fi

# ---- 6h, continued: the sidebar's page dot, by its text (#515) ----
# The rule is in the one index.css every page links, as the site's minifier
# writes it, and the page rows it relies on are still Quartz's: a page row's
# template is <li><a>, a folder row's is not. The rows themselves are drawn in
# the browser, so whether each one has its dot is checked there, below
# (browser-checks/sidebar_page_marker.mjs).
if python3 - "$SITE_PUBLIC" <<'MARKERPY'
import sys
from pathlib import Path
public = Path(sys.argv[1])
problems = []
stylesheet = public / "index.css"
css = stylesheet.read_text(encoding="utf-8") if stylesheet.is_file() else ""
for needle in (".explorer .explorer-content .folder-outer>ul>li:has(>a){",
               ".explorer .explorer-content .folder-outer>ul>li:has(>a):before{"):
    if needle not in css:
        problems.append(f"index.css lacks {needle}")
page = public / "Discussions" / "Marker-Fixture-Long.html"
text = page.read_text(encoding="utf-8") if page.is_file() else ""
if not text:
    problems.append("Discussions/Marker-Fixture-Long.html was not built")
if text and '<template id="template-file"><li><a href="#"></a></li></template>' not in text:
    problems.append("the sidebar's page-row template is no longer <li><a>: the dot's selector no longer means a page row")
if text and '<template id="template-folder"><li><div class="folder-container">' not in text:
    problems.append("the sidebar's folder-row template no longer starts <li><div class=\"folder-container\">: a folder row might take the dot")
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
MARKERPY
then
  pass "the sidebar's page dot is in the site's one stylesheet, and the sidebar's row templates are still the ones it tells apart (#515)"
else
  fail "the sidebar's page dot is missing from index.css, or the sidebar's row templates changed under it (#515)"
fi

# ---- 6h, continued: the font variables, by the built text (#629) ----
# The Example Course uses the "System fonts" choice, stored as
# "Helvetica, Arial". Quartz quoted that as ONE family, which no machine has;
# the build now gives it the system stack itself, system-ui first, so the
# site keeps the face it always showed (San Francisco on a Mac, Segoe UI on
# Windows). The code font is a single family and must be as Quartz wrote it.
if python3 - "$SITE_PUBLIC" <<'FONTVARPY'
import re
import sys
from pathlib import Path
public = Path(sys.argv[1])
problems = []
stylesheet = public / "index.css"
css = stylesheet.read_text(encoding="utf-8") if stylesheet.is_file() else ""
if not css:
    problems.append("index.css was not built")
if '"Helvetica, Arial"' in css:
    problems.append('index.css still quotes "Helvetica, Arial" as one family')
for variable in ("--headerFont", "--bodyFont"):
    if not re.search(variable + r':\s*system-ui,\s*"Segoe UI",\s*Roboto,\s*Helvetica,\s*Arial,\s*sans-serif', css):
        problems.append(f"index.css lacks {variable}: system-ui, \"Segoe UI\", Roboto, Helvetica, Arial, sans-serif")
if not re.search(r'--codeFont:\s*"IBM Plex Mono",\s*ui-monospace', css):
    problems.append('index.css lacks --codeFont: "IBM Plex Mono", ui-monospace')
# #566: the site's own fonts, whole.
fonts_folder = public / "static" / "fonts"
sheet = (fonts_folder / "fonts.css").read_text(encoding="utf-8") if (fonts_folder / "fonts.css").is_file() else ""
if "font-family: 'IBM Plex Mono'" not in sheet:
    problems.append("static/fonts/fonts.css does not hold the code font, IBM Plex Mono")
for address in re.findall(r"url\(([^)]+)\)", sheet):
    if not (fonts_folder / address).is_file():
        problems.append(f"static/fonts/fonts.css names {address}, which the site does not carry")
# Every page, by which of the two kinds it is: one the site's builder wrote links
# these fonts; one carried whole with somebody else's program (a simulation, the
# circuit simulator) brings its own look. Neither asks another website for a font.
sys.dont_write_bytecode = True
sys.path.insert(0, "scripts")
import check_fonts_on_the_site
page_problems, written, carried = check_fonts_on_the_site.problems_with(public)
problems.extend(page_problems)
print(f"   {written} pages of the course; {len(carried)} carried whole: {', '.join(carried) or 'none'}")
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
FONTVARPY
then
  pass "the system-font choice is written as the system stack, system-ui first, and the code font as Quartz wrote it, in the built index.css (#629); every page of the course links the site's own fonts, and no page, a simulation's or the circuit simulator's included, asks another website for one (#566)"
else
  fail "the built index.css quotes a font stack as one family, or the system-font choice is not on the system stack (#629), or a page does not link the site's own fonts or asks another website for one (#566): see the lines above"
fi

# ---- #612: pictures carry their real width and height, by the built text ----
# Picture Fixture's two PNGs must carry the size the build read from them
# and the marker that gives them pictures.scss's `height: auto`, and the
# viewBox-only SVG must be left exactly as Quartz writes it - which is what
# keeps browser-checks/picture_heights.mjs able to prove #609's rule. Read
# with a parser, so the order Quartz writes the attributes in does not
# matter (it differs between an embed and a Markdown or raw picture), and
# the rule itself must be in the one index.css every page links.
if python3 - "$SITE_PUBLIC" <<'SIZESPY'
import sys
from html.parser import HTMLParser
from pathlib import Path
public = Path(sys.argv[1])
problems = []
class Pictures(HTMLParser):
    def __init__(self):
        super().__init__()
        self.found = {}
    def handle_starttag(self, tag, attrs):
        if tag != "img":
            return
        attributes = dict(attrs)
        name = (attributes.get("src") or "").split("/")[-1]
        if name.startswith("plantoir-hazard-"):
            self.found.setdefault(name, []).append(attributes)
page = public / "Picture-Fixture.html"
pictures = Pictures()
pictures.feed(page.read_text(encoding="utf-8") if page.is_file() else "")
expected = {
    "plantoir-hazard-wide.png": {"width": "600", "height": "200", "data-pl-sized": ""},
    "plantoir-hazard-tall.png": {"width": "400", "height": "1800", "data-pl-sized": ""},
    "plantoir-hazard-viewbox.svg": {"width": "auto", "height": "auto", "data-pl-sized": None},
}
for name, want in expected.items():
    seen = pictures.found.get(name, [])
    if len(seen) != 1:
        problems.append(f"Picture-Fixture.html has {len(seen)} <img> for {name}, not 1")
        continue
    for attribute, value in want.items():
        if attribute == "data-pl-sized":
            got = "" if attribute in seen[0] else None
        else:
            got = seen[0].get(attribute)
        if got != value:
            problems.append(f"{name}: {attribute} is {got!r}, expected {value!r}")
css = (public / "index.css").read_text(encoding="utf-8") if (public / "index.css").is_file() else ""
if "html body img[data-pl-sized]{height:auto}" not in css:
    problems.append("index.css lacks html body img[data-pl-sized]{height:auto}")
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
SIZESPY
then
  pass "pictures carry their real width and height in the built page: Picture Fixture's two PNGs 600 x 200 and 400 x 1800 with the marker, the viewBox-only SVG left as Quartz writes it, and the marked pictures' height: auto in index.css (#612)"
else
  fail "a picture in the built Picture Fixture does not carry the width and height the build should write, or index.css lacks the rule for them (#612)"
fi

# ---- #594: no page-view counter in the built site ----
# Quartz's default config loaded plausible.io's script on every page and
# sent each student's page view there; nobody set it up. The real build of
# the fixture site must carry it nowhere: no page and no script names it.
PLAUSIBLE_HITS="$(grep -rl --include='*.html' --include='*.js' --include='*.mjs' 'plausible\.io' "$SITE_PUBLIC" 2>/dev/null | head -5 || true)"
if [[ -n "$(find "$SITE_PUBLIC" -name 'postscript.js' -print -quit 2>/dev/null)" && -z "$PLAUSIBLE_HITS" ]]; then
  pass "the built site sends no page views anywhere: no page and no script in it names plausible.io, Quartz's default counter (#594)"
else
  fail "the built site still loads Quartz's page-view counter, or has no postscript.js to read (#594): ${PLAUSIBLE_HITS:-no postscript.js}"
fi

# ---- 6h, continued: the handout as a browser prints it (#454 review B1) ----
# Opened from Plantoir's preview, Print starts at the first page load. In a
# LIGHT page nothing used to wait for Quartz to draw the diagrams, so the
# planted worksheet printed its Mermaid diagram as source text. This prints it
# that way in headless Chrome for Testing and checks the diagram was drawn -
# in each of the three modes - and that the worksheet's Curriculum connection
# is printed in none of them nor under ⌘P (print media), while the page that
# did not opt in still prints its own under ⌘P (#498).
# It needs a browser on this Mac, so it runs when one is found (PLANTOIR_CHROME,
# or the copy documentation/06 F7 installs) and says SKIPPED otherwise.
PRINT_CHROME="${PLANTOIR_CHROME:-}"
# #906: every browser check below starts its Chrome through
# browser-checks/lib/own_processes.mjs, which ends it on any exit a check can
# answer (SIGINT, SIGTERM and SIGHUP included). SIGKILL cannot be answered, so
# a browser left by an earlier check of this checkout killed that way is NAMED
# here, with the command that ends it; this run did not start it, so it is
# ended only when PLANTOIR_END_LEFTOVER_BROWSERS=1 asks for that.
if command -v node >/dev/null 2>&1; then
  if [[ "${PLANTOIR_END_LEFTOVER_BROWSERS:-0}" == "1" ]]; then
    LEFTOVER_BROWSERS="$(node browser-checks/lib/own_processes.mjs leftovers --end 2>&1 || true)"
  else
    LEFTOVER_BROWSERS="$(node browser-checks/lib/own_processes.mjs leftovers 2>&1 || true)"
  fi
  case "$LEFTOVER_BROWSERS" in
    NONE:*) ;;
    *) echo "⚠️  $LEFTOVER_BROWSERS" ;;
  esac
  if run_check node browser-checks/lib/test_own_processes.mjs >/tmp/verify_own_processes.log 2>&1; then
    pass "a browser check ended from outside ends what it started and nothing else: its child gone after SIGTERM, SIGINT, SIGHUP, process.exit and an uncaught error, a bystander left running, a plain spawn's child outliving it (the must-fail), a SIGKILLed check's child named as this checkout's leftover - $(grep -c '^ok' /tmp/verify_own_processes.log) cases (browser-checks/lib/test_own_processes.mjs, #906)"
    # The self-test's real-Chrome case is a SKIP of its own, so the last
    # lines count it with every other SKIP rather than inside a PASS.
    if grep -q '^SKIP' /tmp/verify_own_processes.log; then
      skip "a check's real Chrome is ended with it: no Chrome for Testing on this Mac (browser-checks/lib/test_own_processes.mjs, #906)"
    fi
  else
    fail "a browser check ended from outside leaves what it started running, or ends what it did not start (browser-checks/lib/test_own_processes.mjs, #906)"
    cat /tmp/verify_own_processes.log
  fi
else
  skip "a browser check ended from outside ends what it started and nothing else: no node on this Mac (browser-checks/lib/test_own_processes.mjs, #906)"
fi
# And a check whose browser dies, or never starts, must FAIL by its exit code,
# which is all this run reads (#1093).
if node -e 'process.exit(typeof WebSocket === "function" ? 0 : 1)' >/dev/null 2>&1; then
  if run_check node browser-checks/lib/test_verdict.mjs >/tmp/verify_verdict.log 2>&1; then
    pass "a browser check whose browser is missing, dies, answers nobody or hangs says FAIL and exits 1 (#1093, browser-checks/lib/test_verdict.mjs)"
  else
    fail "a browser check can exit as if it had passed when its browser is no use to it (#1093, browser-checks/lib/test_verdict.mjs)"
    cat /tmp/verify_verdict.log
  fi
else
  skip "a browser check whose browser dies exits 1: no Node 22 on this Mac (browser-checks/lib/test_verdict.mjs, #1093)"
fi
if [[ -z "$PRINT_CHROME" ]]; then
  for candidate in "$HOME"/Library/Caches/Plantoir-dev/browsers/chrome/*/chrome-mac-*/"Google Chrome for Testing.app"/Contents/MacOS/"Google Chrome for Testing"; do
    [[ -x "$candidate" ]] && PRINT_CHROME="$candidate"
  done
fi
# Node 22's own WebSocket is what the check speaks to Chrome with; an older
# Node has none, so it is a SKIP there, not a failure.
if [[ -n "$PRINT_CHROME" && -x "$PRINT_CHROME" ]] \
   && node -e 'process.exit(typeof WebSocket === "function" ? 0 : 1)' >/dev/null 2>&1; then
  PRINT_PORT="$(python3 -c 'import socket; s=socket.socket(); s.bind(("127.0.0.1", 0)); print(s.getsockname()[1]); s.close()')"
  ( cd "$SITE_PUBLIC" && exec python3 -m http.server "$PRINT_PORT" --bind 127.0.0.1 ) >/dev/null 2>&1 &
  PRINT_SERVER_PID=$!
  if run_check node browser-checks/print_handout.mjs "$PRINT_CHROME" "http://127.0.0.1:$PRINT_PORT/Printable-Fixture.html" \
       "http://127.0.0.1:$PRINT_PORT/Printable-Not-Opted.html" \
       "http://127.0.0.1:$PRINT_PORT/Printable-Too-Tall.html" \
       "http://127.0.0.1:$PRINT_PORT/Printable-Folded.html" \
       "http://127.0.0.1:$PRINT_PORT/Printable-Plot.html" \
       "http://127.0.0.1:$PRINT_PORT/Printable-Open-Plot.html" \
       "http://127.0.0.1:$PRINT_PORT/Printable-Listed.html" \
       "http://127.0.0.1:$PRINT_PORT/Printable-Diagram.html" \
       "http://127.0.0.1:$PRINT_PORT/Printable-Graph.html" \
       "http://127.0.0.1:$PRINT_PORT/Printable-Sketch.html" \
       "http://127.0.0.1:$PRINT_PORT/Printable-Sketch-No-Picture.html" >/tmp/verify_print_handout.log 2>&1; then
    pass "printable pages: each way of printing on portrait and landscape paper, printed to PDF and read back - the print layout ran and laid out every piece, nothing cut off; every question, answer, table row and the words around every picture, drawing, diagram and formula on paper; 110 lines of code each with its own number in a hairline box; page labels on every page where a printer reaches; Latin Modern; no boxes but the worked example's (#499); the diagram DRAWN (#454); no Curriculum connection in any handout or under ⌘P (#498), nor one folded into a box, while the words after the box print, nor one listed in full, while the words, the smaller heading and the list after its end mark print (#1070); a statistical plot its picture alone, whole on one sheet, its Data line of 60 points open or closed (#1093); a diagram, a graph and a sketch printed whole wherever the end of a sheet falls, and a caption that prints still measured (#1196); the menu prints nothing until a choice and remembers the paper; ⌘P leaves orientation to the browser's dialog (browser-checks/print_handout.mjs)"
  else
    fail "printable pages: a handout or ⌘P lost something, printed something it should not, or did not look as it should on paper (browser-checks/print_handout.mjs, #454, #498, #499, #1196)"
    cat /tmp/verify_print_handout.log
  fi
  # #1070, ruling 234.3: that check proven to SEE. A copy of the site whose
  # Printable Listed is broken one way at a time must fail for its own reason.
  LISTED_SITE="$(mktemp -d /tmp/plantoir-verify-listed.XXXXXX)"
  cp -Rc "$SITE_PUBLIC/." "$LISTED_SITE/" 2>/dev/null || cp -R "$SITE_PUBLIC/." "$LISTED_SITE/"
  LISTED_PORT="$(python3 -c 'import socket; s=socket.socket(); s.bind(("127.0.0.1", 0)); print(s.getsockname()[1]); s.close()')"
  ( cd "$LISTED_SITE" && exec python3 -m http.server "$LISTED_PORT" --bind 127.0.0.1 ) >/dev/null 2>&1 &
  LISTED_SERVER_PID=$!
  LISTED_SEEN=0
  LISTED_READ=0
  while IFS=$'\t' read -r LISTED_FAULT LISTED_REASON; do
    LISTED_READ=$((LISTED_READ + 1))
    if ! python3 browser-checks/lib/spoil_listed_connection.py apply "$SITE_PUBLIC/Printable-Listed.html" "$LISTED_SITE" "$LISTED_FAULT"; then
      fail "the listed Curriculum connection's fault '$LISTED_FAULT' found nothing to break (browser-checks/lib/spoil_listed_connection.py, #1070)"
    elif run_check node browser-checks/print_handout.mjs --only-listed "$PRINT_CHROME" "http://127.0.0.1:$LISTED_PORT/Printable-Listed.html" </dev/null >/tmp/verify_listed_fault.log 2>&1; then
      fail "the print check passed a listed Curriculum connection broken by '$LISTED_FAULT', so it cannot see that fault (browser-checks/print_handout.mjs, #1070)"
    elif grep -q "$LISTED_REASON" /tmp/verify_listed_fault.log; then
      LISTED_SEEN=$((LISTED_SEEN + 1))
    else
      fail "the print check failed the listed Curriculum connection's fault '$LISTED_FAULT' for another reason (browser-checks/print_handout.mjs, #1070): $(head -c 300 /tmp/verify_listed_fault.log)"
    fi
  done < <(python3 browser-checks/lib/spoil_listed_connection.py list)
  kill "$LISTED_SERVER_PID" 2>/dev/null || true
  wait "$LISTED_SERVER_PID" 2>/dev/null || true
  LISTED_SERVER_PID=""
  rm -rf "$LISTED_SITE"
  if [[ "$LISTED_SEEN" -eq 4 ]]; then
    pass "the print check sees each of 4 faults of a listed Curriculum connection for its own reason: either end mark gone, the connection printed, the handout refused (browser-checks/print_handout.mjs --only-listed, #1070)"
  elif [[ "$LISTED_READ" -ne 4 ]]; then
    fail "the listed Curriculum connection's faults were not all tried: $LISTED_READ of 4 were listed (browser-checks/lib/spoil_listed_connection.py, #1070)"
  fi
  # #501: ⌘P on a long page that is NOT printable, read back by its ink.
  if run_check node browser-checks/print_plain_page.mjs "$PRINT_CHROME" "http://127.0.0.1:$PRINT_PORT/Plain-Long-Page.html" \
       "http://127.0.0.1:$PRINT_PORT/Plain-Open-Plot.html" >/tmp/verify_print_plain_page.log 2>&1; then
    pass "⌘P on a page that is not printable: a 40-paragraph page loaded in a laptop-sized window, printed on portrait and landscape letter paper - no sidebar's words on paper, every paragraph whole in the text, ink under every paragraph's first word, nothing past the paper's edge, a statistical plot its picture alone, whole and black on white, its Data line of 60 points open or closed (#501, #1093, browser-checks/print_plain_page.mjs)"
  else
    fail "⌘P on a page that is not printable lost words under the sidebars or ran off the paper (browser-checks/print_plain_page.mjs, #501)"
    cat /tmp/verify_print_plain_page.log
  fi
  # #502: graphs drawn on a page whose own ids answered the names
  # function-plot reads, and on the next page the site's own page change
  # reaches from it.
  if run_check node browser-checks/graphs_draw.mjs "$PRINT_CHROME" "http://127.0.0.1:$PRINT_PORT/Figures-Math-Heading.html" \
       "http://127.0.0.1:$PRINT_PORT/Figures-Fixture.html" \
       "http://127.0.0.1:$PRINT_PORT/Figures-Exports-Heading.html" >/tmp/verify_graphs_draw.log 2>&1; then
    pass "graphs on a page with a heading named Math, then on the Figures Fixture reached by the site's own page change from it, then on a page with a heading named Exports: every curve drawn, and the page's ids given back (#502, figureFences.pageIds, browser-checks/graphs_draw.mjs)"
  else
    fail "graphs were not drawn on a page whose own ids answer the names the graph engine reads, or on a page visited after it (browser-checks/graphs_draw.mjs, #502)"
    cat /tmp/verify_graphs_draw.log
  fi
  # #1093: the statistical plots as a student meets them. On paper they are in
  # the two print checks above.
  if run_check node browser-checks/plots_draw.mjs "$PRINT_CHROME" "$SITE_PUBLIC" >/tmp/verify_plots_draw.log 2>&1; then
    pass "statistical plots in a browser: every kind on a light page, a dark page and a phone - every bar, box, point, dot, curve and line there and seen, the bars of a group told apart with the colours taken away, lettering clear of the page, of its edge and of itself - the Data line closed, opened by a press and by Tab, Enter and Space, one sentence alone in place of a block with a mistake, and nothing asked of another site for them (#1093, browser-checks/plots_draw.mjs)"
  else
    fail "statistical plots cannot be read in a browser, or their Data line does not open (browser-checks/plots_draw.mjs, #1093)"
    cat /tmp/verify_plots_draw.log
  fi
  # #594: the Mermaid diagram on the Printable Fixture drawn under the very
  # policy a Netlify publish would send. The site is cloned, the publish's
  # own two _headers writers run on the clone in deploy.py's order, and the
  # check serves the clone with the policy line it reads from that file. The
  # engine is the site's own file (#566), so no network is needed.
  MERMAID_SITE="$(mktemp -d /tmp/plantoir-verify-mermaid.XXXXXX)"
  cp -Rc "$SITE_PUBLIC/." "$MERMAID_SITE/" 2>/dev/null || cp -R "$SITE_PUBLIC/." "$MERMAID_SITE/"
  rm -f "$MERMAID_SITE/_headers"
  (cd scripts && python3 -c 'import sys; from pathlib import Path; import isolation_headers, netlify_badge; site = Path(sys.argv[1]); isolation_headers.publish_headers(site, "netlify", printer=lambda line: None); netlify_badge.write_netlify_headers_file(site)' "$MERMAID_SITE") >/tmp/verify_mermaid_draws.log 2>&1 || true
  MERMAID_STATUS=0
  run_check node browser-checks/mermaid_draws.mjs "$PRINT_CHROME" "$MERMAID_SITE" /Printable-Fixture.html >>/tmp/verify_mermaid_draws.log 2>&1 || MERMAID_STATUS=$?
  if [[ "$MERMAID_STATUS" == "0" ]]; then
    pass "Mermaid diagrams drawn under the policy a Netlify publish sends to keep its ad badge off, read from the _headers the publish writes: the engine from the site itself, nothing asked of any other website, no request refused by the policy - $(grep '^OK: ' /tmp/verify_mermaid_draws.log | head -1 | sed 's/^OK: //') (#594, #566, browser-checks/mermaid_draws.mjs)"
  else
    fail "Mermaid diagrams were not drawn under the policy a Netlify publish sends, or the policy refused a request (browser-checks/mermaid_draws.mjs, #594)"
    cat /tmp/verify_mermaid_draws.log
  fi
  rm -rf "$MERMAID_SITE"
  # #578: GeoGebra sketches opened under the very policy a Netlify publish
  # sends, on a clone with the publish's own _headers, served on [::1]
  # (geogebraFences.policy) - and again cross-origin isolated.
  GEOGEBRA_SITE="$(mktemp -d /tmp/plantoir-verify-geogebra.XXXXXX)"
  cp -Rc "$SITE_PUBLIC/." "$GEOGEBRA_SITE/" 2>/dev/null || cp -R "$SITE_PUBLIC/." "$GEOGEBRA_SITE/"
  rm -f "$GEOGEBRA_SITE/_headers"
  (cd scripts && python3 -c 'import sys; from pathlib import Path; import isolation_headers, netlify_badge; site = Path(sys.argv[1]); isolation_headers.publish_headers(site, "netlify", printer=lambda line: None); netlify_badge.write_netlify_headers_file(site)' "$GEOGEBRA_SITE") >/tmp/verify_geogebra_applet.log 2>&1 || true
  if run_check node browser-checks/lib/test_real_press.mjs "$PRINT_CHROME" >/tmp/verify_real_press.log 2>&1; then
    pass "the browser checks' press: a real pointer presses a control it can reach, and refuses one covered, greyed out, not drawn, off the window or missing, each of which a scripted click hides (browser-checks/lib/test_real_press.mjs, #761)"
  else
    fail "the browser checks' press reaches a control no pointer could, or misses one it can (browser-checks/lib/test_real_press.mjs, #761)"
    cat /tmp/verify_real_press.log
  fi
  if run_check node browser-checks/lib/test_refused_sketch.mjs >/tmp/verify_refused_sketch.log 2>&1; then
    pass "the GeoGebra check's refused-file wait: words said 25 s and 60 s after the press heard, a sketch 45 s in opening and a drag shown 4 s late waited for, a press that missed made once more and said, a page silent past its own limit told from a press that never landed (browser-checks/lib/test_refused_sketch.mjs, #819)"
  else
    fail "the GeoGebra check's refused-file wait gives up too early, or cannot tell a press that missed from a silent page (browser-checks/lib/test_refused_sketch.mjs, #819)"
    cat /tmp/verify_refused_sketch.log
  fi
  if run_check node browser-checks/geogebra_applet.mjs "$PRINT_CHROME" "$GEOGEBRA_SITE" /Investigations/GeoGebra-Fixture.html \
       /Discussions/GeoGebra-Second.html "$HIT_COURSE/Investigations/GeoGebra Fixture Lines.ggb" \
       /Investigations/Quiz-GeoGebra.html >>/tmp/verify_geogebra_applet.log 2>&1; then
    pass "GeoGebra sketches in a browser, under the policy a Netlify publish sends and again cross-origin isolated, served on [::1]: nothing fetched before a tap, the first sketch pressed for real and, while its engine was held, the contract's two lines inside its card in a polite live region, readable in light and dark, the page not moved by 1 px until it drew, and a sketch whose file was refused back to its button with couldNotLoad below (#756), a file sketch and one from commands opened, opened again after the site's own page change and back, a picture of each for paper with the printed attribution, the commands sketch's refused lines exactly the contract's in GeoGebra's own words and none of the working ones, then no shade of GeoGebra's left on the page, the sketch's own canvas at its centre and its slider moved by a real drag - and the must-fail, a dialog removed the way the loader did before #755, leaving the same drag unmoved (#755), GeoGebra's reset icon pressed for real on the commands sketch and the file sketch, each back as it opened and taking a drag again, and real Shift+Tab and Space while a 150-line sketch's lines ran leaving every point (#792), the geogebra.org sketch opened from the site's copy with its author and licence linked, on a quiz page nothing fetched until the explanation's sketch was shown and tapped and the shuffled question's sketch the same working applet after a print, no refusal by the policy, no request off the site, the sketch on the site once - $(grep '^OK: ' /tmp/verify_geogebra_applet.log | head -1 | sed 's/^OK: //') (#578, #755, #792, #756, browser-checks/geogebra_applet.mjs); $(grep -c '^NOTE: ' /tmp/verify_geogebra_applet.log || true) press(es) missed and made again (#819)"
  else
    fail "GeoGebra sketches did not open under the Netlify policy, after a page change or cross-origin isolated, or were refused, left the site, were published twice, or once their lines had run were shaded over or would not take a drag, or did not come back as they opened after a press on the reset icon, or were left half built by keys pressed while their lines ran (browser-checks/geogebra_applet.mjs, #578, #755, #792), or did not say inside the box that they were opening, or moved the page while they opened (#756)"
    cat /tmp/verify_geogebra_applet.log
  fi
  # #818: a sketch whose first tap failed or ran out of time, tapped again.
  if run_check node browser-checks/geogebra_second_tap.mjs "$PRINT_CHROME" "$GEOGEBRA_SITE" /Investigations/GeoGebra-Fixture.html /Discussions/GeoGebra-Second.html >/tmp/verify_geogebra_second_tap.log 2>&1; then
    pass "a GeoGebra sketch that failed or ran out of time opens on the next tap, whichever of the files it needs was refused, never answered, late or slow, and one already open goes on working - $(grep '^OK: ' /tmp/verify_geogebra_second_tap.log | head -1 | sed 's/^OK: //') (#818, browser-checks/geogebra_second_tap.mjs)"
  else
    fail "a GeoGebra sketch that did not open does not open on the next tap, though the page says to try again (browser-checks/geogebra_second_tap.mjs, #818)"
    cat /tmp/verify_geogebra_second_tap.log
  fi
  rm -rf "$GEOGEBRA_SITE"
  # #515: the sidebar's page dot, on the rows the browser draws.
  if run_check node browser-checks/sidebar_page_marker.mjs "$PRINT_CHROME" "http://127.0.0.1:$PRINT_PORT/Discussions/Marker-Fixture-Long.html" \
       "http://127.0.0.1:$PRINT_PORT/Discussions/index.html" "Discussions" "Tasks" \
       "Marker Fixture Page With A Title Long Enough To Wrap Onto A Second Line" >/tmp/verify_sidebar_page_marker.log 2>&1; then
    pass "the sidebar's page dot: every page row in an open folder and a folder inside it has its dot, no folder row and no page at the top level does, a wrapped title's second line starts under its first letter, every dot is level with its title's first line (a too-wide first word included), the current page's name reads on its band and a hovered link on the page, each at least 4.5:1 (#1195), on a dark page the footer's words and the dates in a list of pages are as strong as Quartz draws them (#1195), in light and dark, on a folder page, and every dot at least 3:1 under forced colours - $(head -1 /tmp/verify_sidebar_page_marker.log | sed 's/^OK: //') against the sidebar; and as the sidebar drew, neither the page nor a closed folder's list scrolled by itself (#515, #611, browser-checks/sidebar_page_marker.mjs)"
  else
    fail "the sidebar's page dot is missing from a page row, on a folder row, too faint, or the wrapped title does not hang, or the page or a closed folder's list scrolled by itself as the sidebar drew, or the footer's words or the dates in a list of pages are too faint on a dark page (browser-checks/sidebar_page_marker.mjs, #515, #611, #1195)"
    cat /tmp/verify_sidebar_page_marker.log
  fi
  # #653: a ```text wrap block as a reader sees it.
  if run_check node browser-checks/text_wrap.mjs "$PRINT_CHROME" "http://127.0.0.1:$PRINT_PORT/Wrap-Fixture.html" \
       >/tmp/verify_text_wrap.log 2>&1; then
    pass "text that wraps, in a browser: Wrap Fixture's text wrap block does not scroll while its text and python wrap blocks do, every line's rows hold its text, every row starts at one x, the URL line's first row is full, each line's number sits on its first row and its ellipses run its full height on one hairline, highlighted lines keep their tint, the folded callout's, the list item's and the quiz explanation's blocks wrap too, in light, dark and at 390 px; on paper and in the handout it is laid out as a plain block; its copy button, pressed by a real pointer at 1512 and 390 px, is what the pointer hits, its write succeeds and the headless browser's own clipboard reads back the block as written, the plain block's button the same, and the must-fail, the button stacked as before #759, is missed - $(head -1 /tmp/verify_text_wrap.log | sed 's/^OK: //') (#653, #759, browser-checks/text_wrap.mjs)"
  else
    fail "a text wrap block did not wrap as the contract says, or an unflagged block did, or print or the handout changed, or a real pointer could not press a block's copy button or it did not copy the block as written, or the must-fail was not missed (browser-checks/text_wrap.mjs, #653, #759)"
    cat /tmp/verify_text_wrap.log
  fi
  # #494: maths offline from the site's own KaTeX, and (#455 review S1)
  # print after a change of page keeps the stylesheets.
  if run_check node browser-checks/maths_offline.mjs "$PRINT_CHROME" "http://127.0.0.1:$PRINT_PORT/Printable-Fixture.html" \
       "http://127.0.0.1:$PRINT_PORT/Runner-Playground.html" \
       "http://127.0.0.1:$PRINT_PORT/Discussions/Runner-Printable.html" >/tmp/verify_maths_offline.log 2>&1; then
    pass "maths with every other website refused: set in KaTeX's own faces from the site, nothing asked of a CDN; and a page printed after the site's own page change from a page one folder up keeps KaTeX's and the site's stylesheets (#494, #455 review S1, browser-checks/maths_offline.mjs)"
  else
    fail "maths did not render from the site's own KaTeX offline, or print after a page change lost its stylesheets (browser-checks/maths_offline.mjs, #494)"
    cat /tmp/verify_maths_offline.log
  fi
  end_print_server
  # #455: runnable code as a student runs it, against a server the check
  # starts itself so it can also play the hosts that break it.
  if run_check node browser-checks/code_runner.mjs "$PRINT_CHROME" "$SITE_PUBLIC" /Runner-Playground.html /Discussions/Runner-Printable.html /Runner-Autorun.html \
       >/tmp/verify_code_runner.log 2>&1; then
    pass "runnable code in a browser: nothing of the engine fetched on load; Run prints, a traceback names the editor's line, input() echoes and ends in EOFError, Stop ends a loop and Run works again, one program at a time, each Run from a reset interpreter, too much output stopped and one huge print cut at the cap; a queued autorun started by hand runs once; edits kept, printed and Reset, a teacher's change sets them aside once; five page changes leave one thread; live input on an isolated page (#583: the field focused at Run, the prompt before it, the transcript byte for byte the box's, Ctrl-D and the end button, a two-line paste, IME and Escape, Stop and another block while it waits, echoes counted, an autorun that asks takes no focus and holds the queue, whole loads across the isolation line both ways, the handout's KaTeX), and the box's line where the page is not isolated; the editor's colours and line numbers (#585: Shiki's own lines untouched, the tokenizer's typed, the copy in step through undo, an input method, a saved edit, Reset and scrolling, 0 pixels off the typed letters, the frame's focus ring, one gutter style, no ligatures, an edited block printed coloured and numbered); a missing worker, a wrong .wasm type and a CSP without wasm each end in the contract's words - $(head -1 /tmp/verify_code_runner.log | sed 's/^OK: //') (#455, browser-checks/code_runner.mjs)"
  else
    fail "runnable code did not run in a browser as the contract says (browser-checks/code_runner.mjs, #455)"
    cat /tmp/verify_code_runner.log
  fi
  if run_check node browser-checks/swift_runner.mjs "$PRINT_CHROME" "$SITE_PUBLIC" /Swift-Playground.html \
       >/tmp/verify_swift_runner.log 2>&1; then
    pass "runnable Swift in a browser: nothing fetched on load; read-only with its note; Run with input echoes it after each prompt, changed input changes the output, Stop ends a loop and Run works again, an index out of range shows its Fatal error line and the crash words, exit(3) its exit code, a block that did not compile says it is not ready; live input on an isolated page with the box's transcript, Embedded, full library and a prompt on the answer's line, Ctrl-D as nil, Stop while it waits (#583) - $(head -1 /tmp/verify_swift_runner.log | sed 's/^OK: //') (#493, browser-checks/swift_runner.mjs)"
  else
    fail "runnable Swift did not run in a browser as the contract says (browser-checks/swift_runner.mjs, #493)"
    cat /tmp/verify_swift_runner.log
  fi
  # #511: the reading of a handout's quizzes is itself shown to fail.
  if run_check node browser-checks/lib/test_quiz_on_paper.mjs >/tmp/verify_quiz_on_paper.log 2>&1; then
    pass "a handout whose quizzes are not numbered, lettered or answered in the key as the contract says is refused by the check that reads it - $(head -1 /tmp/verify_quiz_on_paper.log | sed 's/^OK: //') (#511, browser-checks/lib/test_quiz_on_paper.mjs)"
  else
    fail "the check that reads a handout's quizzes misses a wrong one (#511, browser-checks/lib/test_quiz_on_paper.mjs)"
    cat /tmp/verify_quiz_on_paper.log
  fi
  # #563: the self-check quizzes as a student answers them, against a server
  # the check starts itself.
  if run_check node browser-checks/quiz_check.mjs "$PRINT_CHROME" "$SITE_PUBLIC" >/tmp/verify_quiz_check.log 2>&1; then
    pass "self-check quizzes in a browser: every kind wrong then right in the contract's words, the explanation's text shown and its graph drawn, Show answer with KaTeX, nothing asked of any website while answering, the shuffle and its print order, keyboard folds and inert folded content, the score kept, cleared and storage refused, five page changes clean, a transcluded quiz on its own, code in a choice and an explanation asking live with Return ticking, checking and folding nothing (#583), paper questions only, only the numbers the teacher typed in a printable page's handout, every quiz's choices lettered and its answer and explanation in the key alone (#511), every blank on paper drawn and about two lines tall with the room above it (#733) - $(head -1 /tmp/verify_quiz_check.log | sed 's/^OK: //') (#563, browser-checks/quiz_check.mjs)"
  else
    fail "self-check quizzes did not answer in a browser as the contract says (browser-checks/quiz_check.mjs, #563)"
    cat /tmp/verify_quiz_check.log
  fi
  # #519: task boxes ticked in a browser, by mouse and keyboard, and on paper.
  if run_check node browser-checks/task_boxes.mjs "$PRINT_CHROME" "$SITE_PUBLIC" >/tmp/verify_task_boxes.log 2>&1; then
    pass "task boxes in a browser: the Markdown's state until a box is changed and nothing written on load, the contract's key written and kept across a reload, the words, a link inside them, Tab and Space, a transcluded copy setting its source's tick in step, five page changes and one listener, a page the router built from the last one's elements showing its own ticks, a tick under old words ignored, a not-ready quiz left alone, storage refused, and ink for a tick on paper in both themes - $(head -1 /tmp/verify_task_boxes.log | sed 's/^OK: //') (#519, browser-checks/task_boxes.mjs)"
  else
    fail "task boxes did not tick in a browser as the contract says (browser-checks/task_boxes.mjs, #519)"
    cat /tmp/verify_task_boxes.log
  fi
  # #604: a link to a heading lands on it once the late content has its size.
  if run_check node browser-checks/heading_anchor.mjs "$PRINT_CHROME" "$SITE_PUBLIC" >/tmp/verify_heading_anchor.log 2>&1; then
    pass "a link to a heading lands on it: Anchor Fixture loaded with its heading's hash, eight runnable blocks above it, with Chrome's own re-anchoring off as Safari and Arc have none - $(head -1 /tmp/verify_heading_anchor.log | sed 's/^OK: //') (#604, browser-checks/heading_anchor.mjs)"
  else
    fail "a link to a heading did not land on it once the page settled (browser-checks/heading_anchor.mjs, #604)"
    cat /tmp/verify_heading_anchor.log
  fi
  # #612 and #609: every picture laid out at its real height before its
  # bytes arrive and before it is scrolled to, so nothing below it moves
  # when it does (Safari has no scroll anchoring to hide the shift; the
  # layout is the same in Chrome, which is asked here), and a sized picture
  # keeps its own shape in a phone's width.
  if run_check node browser-checks/picture_heights.mjs "$PRINT_CHROME" "$SITE_PUBLIC" >/tmp/verify_picture_heights.log 2>&1; then
    pass "pictures keep their place before their bytes arrive and before they are scrolled to, so the text below them does not jump: Picture Fixture with its two PNGs' downloads held, then every picture arrived and nothing scrolled, the page not even by itself as it opened, then a 390 px window; and a picture and a video at the width typed in both forms - $(head -1 /tmp/verify_picture_heights.log | sed 's/^OK: //') (#612, #609, #611, #1140, #1128, browser-checks/picture_heights.mjs)"
  else
    fail "a picture had no height until its bytes arrived or until it was scrolled to, the page grew when it did, a sized picture lost its shape in a narrow window, the page moved by itself as it opened, or a picture or video was not the width typed (browser-checks/picture_heights.mjs, #612, #609, #611, #1140, #1128)"
    cat /tmp/verify_picture_heights.log
  fi
  # #576: the Print button's fallback (the print layout's script refused),
  # asked to print the way each browser answers print(): faces and pictures
  # loaded before print(), the frame kept for a print put off, the page put
  # back by the 30 s budget, and words.couldNotPrepare only when no print began.
  if run_check node browser-checks/print_fallback.mjs "$PRINT_CHROME" "$SITE_PUBLIC" >/tmp/verify_print_fallback.log 2>&1; then
    pass "Print's fallback, the browser laying the handout out itself: every picture and face loaded before print(), a print put off kept until afterprint, one that never comes, pictures that never arrive and a print layout that never finishes put back saying couldNotPrepare by the budget, a print with no afterprint put back quietly with the button free, headless Chrome's own print() put back at once - $(head -1 /tmp/verify_print_fallback.log | sed 's/^OK: //') (#576, browser-checks/print_fallback.mjs)"
  else
    fail "Print's fallback printed with the frame still loading, took the frame away before a print put off, or left Preparing to print… up (on either path) or said nothing when no print came (browser-checks/print_fallback.mjs, #576)"
    cat /tmp/verify_print_fallback.log
  fi
  # #545: My Progress in a browser - Progress Fixture's own row, by name.
  if run_check node browser-checks/my_progress.mjs "$PRINT_CHROME" "$SITE_PUBLIC" >/tmp/verify_my_progress.log 2>&1; then
    pass "My Progress in a browser: second in the sidebar, first in Key Links, two ticks counted under the right class, kept across a reload, an untick seen after Back, the fixture's row at 1 / 4 on a fresh profile (the teacher's [x]), every total the manifest's, read-only, printed as it shows in the light and dark themes with its marks in ink, and the two menus leaving exactly the pages and counts they should - $(head -1 /tmp/verify_my_progress.log | sed 's/^OK: //') (#545, #595, browser-checks/my_progress.mjs)"
  else
    fail "My Progress did not count, print or filter a student's ticks in a browser as the contract says (browser-checks/my_progress.mjs, #545, #595)"
    cat /tmp/verify_my_progress.log
  fi
else
  RESULTS+=("⏭️  SKIPPED  the handout, and ⌘P on a page that is not printable, as a browser prints them, graphs drawn under a heading named Math (#502), Mermaid diagrams under the Netlify ad-badge policy (#594), the sidebar's page dot (#515), maths offline and print after a page change (#494), runnable code in a browser (#455), self-check quizzes in a browser (#563), task boxes in a browser (#519), My Progress in a browser (#545), a link to a heading landing on it (#604), pictures laid out before their bytes arrive and before they are scrolled to (#612, #609), and Print's fallback put back only once the print has happened (#576): no Chrome for Testing, or no Node 22 or later, on this Mac (set PLANTOIR_CHROME; documentation/06-quartz-customizations.md F7)")
  echo "⏭️  SKIPPED  the handout, and ⌘P on a page that is not printable, as a browser prints them, graphs drawn under a heading named Math (#502), Mermaid diagrams under the Netlify ad-badge policy (#594), the sidebar's page dot (#515), maths offline and print after a page change (#494), runnable code in a browser (#455), self-check quizzes in a browser (#563), task boxes in a browser (#519), My Progress in a browser (#545), a link to a heading landing on it (#604), pictures laid out before their bytes arrive and before they are scrolled to (#612, #609), and Print's fallback put back only once the print has happened (#576): no Chrome for Testing, or no Node 22 or later, on this Mac"
fi

# ---- 6h-v. YouTube and Vimeo players, in Chrome and in Safari's engine (#692) ----
# Players made from the picture form, at the size Russell set (600 px wide
# at most, 16:9), titled, lazy and privately addressed, on the skill's video
# example as 6n built it, in Chrome for Testing and Playwright's WebKit
# (browser-checks/video_players.mjs). Every request to another host is
# refused, so no player loads and nothing plays. Then the check proven to
# SEE, on copies of the site broken one way each: the size rule taken out of
# index.css (the old 650 px player), the title and loading taken off (the
# shape of Quartz's own player), and the old youtube.com address put back.
# An engine that is not on this Mac is a SKIP by name, never a pass.
echo ""
echo "🎬 YouTube and Vimeo players, in Chrome and in Safari's engine (#692)…"
# The engines a log says ran, in the words 6h-r uses (rendered_engines,
# defined with 6h-r below and so not yet here).
video_engine_words() {
  case "$1" in
    chromium,webkit|webkit,chromium) echo "in Chrome for Testing and WebKit" ;;
    chromium) echo "in Chrome for Testing ONLY (WebKit did not run)" ;;
    webkit) echo "in WebKit ONLY (Chrome for Testing did not run)" ;;
    *) echo "in no engine" ;;
  esac
}
if ! node -e 'process.exit(Number(process.versions.node.split(".")[0]) >= 22 ? 0 : 1)' >/dev/null 2>&1; then
  if [[ -n "${PLANTOIR_REQUIRE_ENGINES:-}" ]]; then
    fail "YouTube and Vimeo players from the picture form (#692, browser-checks/video_players.mjs): no Node 22 or later on this Mac, and PLANTOIR_REQUIRE_ENGINES asks for ${PLANTOIR_REQUIRE_ENGINES}"
  else
    skip "YouTube and Vimeo players from the picture form in Chrome and Safari's engine (#692, browser-checks/video_players.mjs): no Node 22 or later on this Mac"
  fi
else
  # verify.sh runs under set -euo pipefail: every exit is caught here, so a
  # missing engine is a SKIP and a fault a FAIL, never the end of the run.
  VIDEO_PLAYERS_EXIT=0
  run_check node browser-checks/video_players.mjs "$PRINT_CHROME" "$SITE_PUBLIC" >/tmp/verify_video_players.log 2>&1 || VIDEO_PLAYERS_EXIT=$?
  VIDEO_ENGINES="$(grep '^ENGINES: ' /tmp/verify_video_players.log | tail -1 | sed 's/^ENGINES: //' || true)"
  while IFS= read -r VIDEO_SKIPPED_LINE; do
    VIDEO_SKIPPED_ENGINE="${VIDEO_SKIPPED_LINE#SKIPPED: }"
    VIDEO_SKIPPED_ENGINE="${VIDEO_SKIPPED_ENGINE%%:*}"
    if [[ ",${PLANTOIR_REQUIRE_ENGINES:-}," == *",${VIDEO_SKIPPED_ENGINE},"* ]]; then
      fail "YouTube and Vimeo players from the picture form (#692, browser-checks/video_players.mjs) did not run in ${VIDEO_SKIPPED_LINE#SKIPPED: }, and PLANTOIR_REQUIRE_ENGINES asks for ${PLANTOIR_REQUIRE_ENGINES}"
    else
      skip "YouTube and Vimeo players from the picture form (#692, browser-checks/video_players.mjs) in ${VIDEO_SKIPPED_LINE#SKIPPED: }"
    fi
  done < <(grep '^SKIPPED: ' /tmp/verify_video_players.log || true)
  if [[ $VIDEO_PLAYERS_EXIT -eq 3 ]]; then
    :
  elif [[ $VIDEO_PLAYERS_EXIT -eq 0 && -n "$VIDEO_ENGINES" && "$VIDEO_ENGINES" != "none" ]]; then
    pass "YouTube and Vimeo players from the picture form, $(video_engine_words "$VIDEO_ENGINES"): $(head -1 /tmp/verify_video_players.log | sed 's/^OK: //') (#692, browser-checks/video_players.mjs)"
  else
    fail "a YouTube or Vimeo player was the wrong size, untitled, not lazy or not privately addressed, or the check did not finish (browser-checks/video_players.mjs, #692)"
    cat /tmp/verify_video_players.log
  fi
  # The sabotages run only when the clean check passed, as 6h-r's do: a
  # check already red proves nothing by failing again.
  if [[ $VIDEO_PLAYERS_EXIT -eq 0 && -n "$VIDEO_ENGINES" && "$VIDEO_ENGINES" != "none" ]]; then
    VIDEO_SABOTAGE_SITE="/tmp/plantoir-verify-video-sabotage"
    for VIDEO_SABOTAGE in size player address; do
      rm -rf "$VIDEO_SABOTAGE_SITE"
      cp -R "$SITE_PUBLIC" "$VIDEO_SABOTAGE_SITE"
      case "$VIDEO_SABOTAGE" in
        size) VIDEO_SABOTAGE_REASON="px wide, not 600" ;;
        player) VIDEO_SABOTAGE_REASON="a player has no title" ;;
        address) VIDEO_SABOTAGE_REASON="neither privacy-enhanced YouTube nor do-not-track Vimeo" ;;
      esac
      if ! python3 - "$VIDEO_SABOTAGE_SITE" "$VIDEO_SABOTAGE" <<'VIDEOPY'
import re, sys
from pathlib import Path
site, kind = Path(sys.argv[1]), sys.argv[2]
if kind == "size":
    css = site / "index.css"
    text = css.read_text(encoding="utf-8")
    changed = re.sub(r"html body iframe\.external-embed\.plantoir-video\{[^}]*\}", "", text)
    css.write_text(changed, encoding="utf-8")
    sys.exit(0 if changed != text else 1)
for page in sorted(site.glob("Authoring-Example-*.html")):
    text = page.read_text(encoding="utf-8")
    if "plantoir-video" not in text:
        continue
    if kind == "player":
        changed = re.sub(r' title="[^"]*" loading="lazy"', "", text)
    else:
        changed = text.replace("https://www.youtube-nocookie.com/embed/", "https://www.youtube.com/embed/")
    page.write_text(changed, encoding="utf-8")
    sys.exit(0 if changed != text else 1)
sys.exit(1)
VIDEOPY
      then
        fail "the video players' sabotage '$VIDEO_SABOTAGE' found nothing to break (browser-checks/video_players.mjs, #692)"
        continue
      fi
      if run_check node browser-checks/video_players.mjs "$PRINT_CHROME" "$VIDEO_SABOTAGE_SITE" >/tmp/verify_video_sabotage.log 2>&1; then
        fail "the video players' check passed on a site broken by '$VIDEO_SABOTAGE', so it cannot see that fault (browser-checks/video_players.mjs, #692)"
        continue
      fi
      # Red for its own reason in EVERY engine the clean check ran in, and
      # the sabotage's own run must say it ran in those same engines: a log
      # with no ENGINES line is a failure, never a pass.
      VIDEO_SABOTAGE_SEEN=yes
      VIDEO_SABOTAGE_ENGINES="$(grep '^ENGINES: ' /tmp/verify_video_sabotage.log | tail -1 | sed 's/^ENGINES: //' || true)"
      if [[ "$VIDEO_SABOTAGE_ENGINES" != "$VIDEO_ENGINES" ]]; then
        VIDEO_SABOTAGE_SEEN=no
      fi
      for VIDEO_ENGINE in ${VIDEO_ENGINES//,/ }; do
        if ! tr '|' '\n' </tmp/verify_video_sabotage.log | grep "\[${VIDEO_ENGINE}\]" | grep -q "$VIDEO_SABOTAGE_REASON"; then
          VIDEO_SABOTAGE_SEEN=no
        fi
      done
      if [[ "$VIDEO_SABOTAGE_SEEN" == "yes" ]]; then
        pass "the video players' check sees the '$VIDEO_SABOTAGE' sabotage for its own reason, $(video_engine_words "$VIDEO_ENGINES") (#692)"
      else
        fail "the video players' check failed the '$VIDEO_SABOTAGE' sabotage for another reason, or not in every engine (#692): $(head -c 300 /tmp/verify_video_sabotage.log)"
      fi
    done
    rm -rf "$VIDEO_SABOTAGE_SITE"
  fi
fi

# ---- 6h-e. A picture opened larger over the page, in both engines (#1060) ----
# Pressed for real, with a pointer and with the keyboard, on Picture Enlarger
# Fixture (browser-checks/picture_enlarger.mjs). Then the check proven to SEE,
# on a copy of the site whose view is no longer modal. An engine that is not
# on this Mac is a SKIP by name, never a pass.
echo ""
echo "🖼️  A picture opened larger over the page, in Chrome and in Safari's engine (#1060)…"
if ! node -e 'process.exit(Number(process.versions.node.split(".")[0]) >= 22 ? 0 : 1)' >/dev/null 2>&1; then
  if [[ -n "${PLANTOIR_REQUIRE_ENGINES:-}" ]]; then
    fail "a picture opened larger over the page (#1060, browser-checks/picture_enlarger.mjs): no Node 22 or later on this Mac, and PLANTOIR_REQUIRE_ENGINES asks for ${PLANTOIR_REQUIRE_ENGINES}"
  else
    skip "a picture opened larger over the page (#1060, browser-checks/picture_enlarger.mjs): no Node 22 or later on this Mac"
  fi
else
  ENLARGER_EXIT=0
  run_check node browser-checks/picture_enlarger.mjs "$PRINT_CHROME" "$SITE_PUBLIC" >/tmp/verify_picture_enlarger.log 2>&1 || ENLARGER_EXIT=$?
  ENLARGER_ENGINES="$(grep '^ENGINES: ' /tmp/verify_picture_enlarger.log | tail -1 | sed 's/^ENGINES: //' || true)"
  while IFS= read -r ENLARGER_SKIPPED; do
    ENLARGER_SKIPPED="${ENLARGER_SKIPPED#SKIPPED: }"
    if [[ ",${PLANTOIR_REQUIRE_ENGINES:-}," == *",${ENLARGER_SKIPPED%%:*},"* ]]; then
      fail "a picture opened larger over the page (#1060, browser-checks/picture_enlarger.mjs) did not run in ${ENLARGER_SKIPPED}, and PLANTOIR_REQUIRE_ENGINES asks for ${PLANTOIR_REQUIRE_ENGINES}"
    else
      skip "a picture opened larger over the page (#1060, browser-checks/picture_enlarger.mjs) in ${ENLARGER_SKIPPED}"
    fi
  done < <(grep '^SKIPPED: ' /tmp/verify_picture_enlarger.log || true)
  if [[ $ENLARGER_EXIT -eq 3 ]]; then
    :
  elif [[ $ENLARGER_EXIT -eq 0 && -n "$ENLARGER_ENGINES" && "$ENLARGER_ENGINES" != "none" ]]; then
    pass "a picture opened larger over the page, $(video_engine_words "$ENLARGER_ENGINES"): $(head -1 /tmp/verify_picture_enlarger.log | sed 's/^OK: //') (#1060, browser-checks/picture_enlarger.mjs)"
    ENLARGER_SABOTAGE_SITE="/tmp/plantoir-verify-enlarger-sabotage"
    rm -rf "$ENLARGER_SABOTAGE_SITE"
    cp -R "$SITE_PUBLIC" "$ENLARGER_SABOTAGE_SITE"
    if ! python3 - "$ENLARGER_SABOTAGE_SITE/postscript.js" <<'ENLARGERPY'
import sys
from pathlib import Path
script = Path(sys.argv[1])
text = script.read_text(encoding="utf-8")
changed = text.replace(".showModal()", ".show()")
script.write_text(changed, encoding="utf-8")
sys.exit(0 if changed != text else 1)
ENLARGERPY
    then
      fail "the enlarged picture's sabotage found nothing to break (browser-checks/picture_enlarger.mjs, #1060)"
    elif run_check node browser-checks/picture_enlarger.mjs "$PRINT_CHROME" "$ENLARGER_SABOTAGE_SITE" >/tmp/verify_enlarger_sabotage.log 2>&1; then
      fail "the enlarged picture's check passed on a site whose view is not modal, so it cannot see that fault (browser-checks/picture_enlarger.mjs, #1060)"
    else
      ENLARGER_SEEN=yes
      for ENLARGER_ENGINE in ${ENLARGER_ENGINES//,/ }; do
        if ! tr '|' '\n' </tmp/verify_enlarger_sabotage.log | grep "\[${ENLARGER_ENGINE}\]" | grep -q "the view is not modal"; then
          ENLARGER_SEEN=no
        fi
      done
      if [[ "$ENLARGER_SEEN" == "yes" ]]; then
        pass "the enlarged picture's check sees a view that is not modal, $(video_engine_words "$ENLARGER_ENGINES") (#1060)"
      else
        fail "the enlarged picture's check failed its sabotage for another reason, or not in every engine (#1060): $(head -c 300 /tmp/verify_enlarger_sabotage.log)"
      fi
    fi
    rm -rf "$ENLARGER_SABOTAGE_SITE"
  else
    fail "a picture did not open larger over the page, did not close, or moved the page behind it, or the check did not finish (browser-checks/picture_enlarger.mjs, #1060)"
    cat /tmp/verify_picture_enlarger.log
  fi
fi

# ---- 6h-r. The rendered check, in Chrome and in Safari's engine (#597, #807) ----
# Every kind of diagram, sketch, graph, formula, quiz, task box and runnable
# program on browser-checks/fixtures/rendered/, pressed for real in Chrome
# for Testing AND in Playwright's WebKit (browser-checks/rendered_features.mjs,
# rows in browser-checks/rendered_rows.json), with every request any frame
# or worker made judged against the site's own host. Then every row proven
# to SEE: a copy of the site broken one way at a time (lib/sabotage.py), and
# each time the row aimed at must fail for its own reason while the page's
# other rows still pass.
#
# Built in a working folder of its own, from the pristine Example Course
# with only the rendered pages planted: the fixtures above change what this
# site carries (its Python pages, its quizzes, its sketches), and a dozen
# checks below count those. Its own container and builds folder too,
# removed before and after (6e's pattern). The site is served by
# browser-checks/lib/site_server.mjs with the _headers a Netlify publish
# writes, so the policy and live input's isolation are both in force.
#
# An engine that is not on this Mac is a SKIP by name (fetch it with
# ./browser-checks/fetch-browsers.sh), never a pass; with
# PLANTOIR_REQUIRE_ENGINES=chromium,webkit it is a FAILURE.
RENDERED_DIR="$HOME/.plantoir-verify-rendered"
RENDERED_ID="$(mkdir -p "$RENDERED_DIR" && cd "$RENDERED_DIR" && /bin/pwd -P | shasum -a 256 | cut -c1-8)"
RENDERED_CONTAINER="teaching-quartz-${RENDERED_ID}"
RENDERED_BUILDS="${HOME%/}/Library/Application Support/Plantoir/builds/${RENDERED_ID}"
RENDERED_SITE="/tmp/plantoir-verify-rendered-site"
rendered_cleanup() {
  drop_container "$RENDERED_CONTAINER"
  rm -rf "$RENDERED_DIR" "$RENDERED_BUILDS" "$RENDERED_SITE"
}
RENDERED_NOT_RUN=""
# The engines a log says ran, in words: "Chrome for Testing and WebKit", or
# one of them with ONLY, so a pass line can never hide an engine that was not there.
rendered_engines() {
  local ran
  ran="$(grep '^ENGINES: ' "$1" | tail -1 | sed 's/^ENGINES: //')"
  case "$ran" in
    chromium,webkit|webkit,chromium) echo "in Chrome for Testing and WebKit" ;;
    chromium) echo "in Chrome for Testing ONLY (WebKit did not run)" ;;
    webkit) echo "in WebKit ONLY (Chrome for Testing did not run)" ;;
    *) echo "in no engine" ;;
  esac
}
rendered_lines() {
  # The checker's own lines of one kind, each as a verify.sh result.
  # Read through a redirect, not a pipe, so fail() sets FAILED in THIS shell.
  local kind="$1" log="$2" verb="$3" line
  while IFS= read -r line; do
    "$verb" "rendered check: ${line#"${kind}: "}"
  done < <(grep "^${kind}: " "$log")
}
# What the owner let the check leave out (rendered_rows.json ->
# allowedByRuling, ruling 288): said by name, and on a Mac never a skip.
rendered_allowed() {
  local line
  while IFS= read -r line; do
    case "$line" in
      *": skipped, allowed by ruling "*) fail "rendered check: ${line#ALLOWED: } - a ruling for a PC only, and this is a Mac" ;;
      *) echo "   allowed: ${line#ALLOWED: }" ;;
    esac
  done < <(grep '^ALLOWED: ' "$1")
}
# The Simulation page's PhET simulation (#674), planted where the fixture
# build keeps its downloads, so the build asks PhET nothing; with no copy
# on this Mac (PHET_COPY_MISSING, set before 6n) the page is taken out, and
# the phet row, its sabotages and the every-page rows for that page are
# SKIPS by name (rendered_features.mjs runPage does not open it).
# The Music page's sounds (#679), the same way: planted from the dev cache,
# or with no copy (SOUNDS_COPY_MISSING) the page taken out and its rows
# SKIPS by name (PLANTOIR_RENDERED_NO_SOUNDS).
rendered_sounds_copy() {
  if [[ -n "${SOUNDS_COPY_MISSING:-}" ]]; then
    rm -f "$RENDERED_DIR/courses/EXC2O/Rendered Check/Music.md"
    export PLANTOIR_RENDERED_NO_SOUNDS="$SOUNDS_COPY_MISSING"
    return 0
  fi
  unset PLANTOIR_RENDERED_NO_SOUNDS
  mkdir -p "$RENDERED_BUILDS"
  python3 browser-checks/lib/plant_sounds.py plant "$RENDERED_BUILDS"
}
rendered_phet_copy() {
  if [[ -n "${PHET_COPY_MISSING:-}" ]]; then
    rm -f "$RENDERED_DIR/courses/EXC2O/Rendered Check/Simulation.md"
    export PLANTOIR_RENDERED_NO_PHET="$PHET_COPY_MISSING"
    return 0
  fi
  unset PLANTOIR_RENDERED_NO_PHET
  mkdir -p "$RENDERED_BUILDS"
  python3 browser-checks/lib/plant_phet.py plant "$RENDERED_BUILDS"
}
echo ""
echo "🚦 The rendered check, in Chrome and in Safari's engine (#597)…"
rendered_cleanup
claim_container "$RENDERED_CONTAINER"
RENDERED_STARTED=$SECONDS
if python3 browser-checks/lib/test_rendered_lib.py >/tmp/verify_rendered_lib.log 2>&1; then
  pass "the rendered check's planting and sabotages: the pages planted and taken out leave a course's settings byte for byte, a teacher's own folder is never replaced, every sabotage aims at a real row and every row has one (the deployed-only embeds row's on its hosts only, #692), a real site is refused - $(grep '^Ran ' /tmp/verify_rendered_lib.log) (browser-checks/lib/test_rendered_lib.py, #597)"
else
  fail "the rendered check's planting or sabotages (browser-checks/lib/test_rendered_lib.py, #597)"
  tail -20 /tmp/verify_rendered_lib.log
fi
mkdir -p "$RENDERED_DIR/courses"
cp setup.sh preview.sh deploy.sh "$RENDERED_DIR/"
cp -R support/example_course/EXC2O "$RENDERED_DIR/courses/EXC2O"
# What the launcher needs to get the Swift blocks ready (resolve_build_context
# finds a recipe beside it; the Swift image is named by support/swift alone,
# so it is the image this run already has). The site's own image is --image.
mkdir -p "$RENDERED_DIR/.toolchain/support"
cp Dockerfile "$RENDERED_DIR/.toolchain/"
cp -R support/swift "$RENDERED_DIR/.toolchain/support/swift"
if ! node -e 'process.exit(Number(process.versions.node.split(".")[0]) >= 22 ? 0 : 1)' >/dev/null 2>&1; then
  if [[ -n "${PLANTOIR_REQUIRE_ENGINES:-}" ]]; then
    fail "the rendered check (#597): no Node 22 or later on this Mac, and PLANTOIR_REQUIRE_ENGINES asks for ${PLANTOIR_REQUIRE_ENGINES}"
  else
    skip "the rendered check in Chrome and Safari's engine (#597): no Node 22 or later on this Mac"
  fi
  RENDERED_NOT_RUN="chromium and webkit (no Node 22)"
elif ! run_check node browser-checks/lib/test_site_server.mjs >/tmp/verify_rendered_server.log 2>&1; then
  fail "the rendered check's server does not serve a site as the hosts do (browser-checks/lib/test_site_server.mjs, #597)"
  grep '^FAIL' /tmp/verify_rendered_server.log
elif ! run_check node browser-checks/lib/test_allowed_by_ruling.mjs >/tmp/verify_rendered_allowed.log 2>&1; then
  fail "the rendered check leaves out something the owner did not allow, or misses what he did (browser-checks/lib/test_allowed_by_ruling.mjs, #893)"
  grep '^FAIL' /tmp/verify_rendered_allowed.log
elif ! python3 browser-checks/lib/plant_rendered.py plant "$RENDERED_DIR/courses/EXC2O" >/tmp/verify_rendered_build.log 2>&1 \
     || ! rendered_phet_copy >>/tmp/verify_rendered_build.log 2>&1 \
     || ! rendered_sounds_copy >>/tmp/verify_rendered_build.log 2>&1 \
     || ! (cd "$RENDERED_DIR" && ./preview.sh EXC2O 1 --image "$DEV_TEST_IMAGE" --build-only) >>/tmp/verify_rendered_build.log 2>&1 \
     || [[ ! -f "$RENDERED_BUILDS/EXC2O/section1/public/Rendered-Check/Diagrams.html" ]]; then
  # A build that failed is a failure, never a skip: the rows never ran.
  fail "the rendered check (#597): its fixture site did not build"
  tail -20 /tmp/verify_rendered_build.log
else
  mkdir -p "$RENDERED_SITE"
  cp -Rc "$RENDERED_BUILDS/EXC2O/section1/public/." "$RENDERED_SITE/" 2>/dev/null || cp -R "$RENDERED_BUILDS/EXC2O/section1/public/." "$RENDERED_SITE/"
  rm -f "$RENDERED_SITE/_headers"
  # The publish's own two writers, in deploy.py's order (isolation, then the
  # badge policy), with the contract they read.
  if ! (cd scripts && PLANTOIR_CONTRACTS_DIR=../contracts python3 -c 'import sys; from pathlib import Path; import isolation_headers, netlify_badge; site = Path(sys.argv[1]); isolation_headers.publish_headers(site, "netlify", printer=lambda line: None); netlify_badge.write_netlify_headers_file(site)' "$RENDERED_SITE") >>/tmp/verify_rendered_build.log 2>&1; then
    fail "the rendered check (#597): the Netlify _headers could not be written for its site"
    tail -5 /tmp/verify_rendered_build.log
  else
    RENDERED_STATUS=0
    run_check node browser-checks/rendered_features.mjs --site "$RENDERED_SITE" ${PRINT_CHROME:+--chrome "$PRINT_CHROME"} \
      >/tmp/verify_rendered_features.log 2>&1 || RENDERED_STATUS=$?
    rendered_allowed /tmp/verify_rendered_features.log
    # A checker that died before its DONE line leaves grep nothing to find,
    # which is grep's exit 1; `|| true` keeps that from ending the run under
    # pipefail before the fail line below can say so (#972).
    RENDERED_DONE="$(grep '^DONE: ' /tmp/verify_rendered_features.log | tail -1 | sed 's/^DONE: //' || true)"
    RENDERED_NOT_RUN="$(grep '^DONE: ' /tmp/verify_rendered_features.log | tail -1 | sed -n 's/.*NOT run in \([^)]*\)).*/\1/p' || true)"
    if [[ "$RENDERED_STATUS" == "3" ]] && ! grep -q '^OK: ' /tmp/verify_rendered_features.log; then
      # No engine at all: skips only, and no pass line (a SKIP is never a pass).
      rendered_lines SKIPPED /tmp/verify_rendered_features.log skip
    elif [[ "$RENDERED_STATUS" == "0" || "$RENDERED_STATUS" == "3" ]]; then
      pass "the rendered check $(rendered_engines /tmp/verify_rendered_features.log): $(grep -c '^OK: ' /tmp/verify_rendered_features.log) row results passed - $RENDERED_DONE (browser-checks/rendered_features.mjs, #597, #807)"
      rendered_lines SKIPPED /tmp/verify_rendered_features.log skip
    else
      fail "the rendered check: a row failed in a browser ($RENDERED_DONE; browser-checks/rendered_features.mjs, #597)"
      rendered_lines FAIL /tmp/verify_rendered_features.log fail
      rendered_lines SKIPPED /tmp/verify_rendered_features.log skip
    fi
    # Proven red: only when the rows ran green, since a row already red
    # proves nothing by failing again.
    if [[ "$RENDERED_STATUS" == "0" || "$RENDERED_STATUS" == "3" ]] && grep -q '^OK: ' /tmp/verify_rendered_features.log; then
      RED_STATUS=0
      run_check node browser-checks/rendered_features.mjs --site "$RENDERED_SITE" ${PRINT_CHROME:+--chrome "$PRINT_CHROME"} --expect-red all \
        >/tmp/verify_rendered_red.log 2>&1 || RED_STATUS=$?
      rendered_allowed /tmp/verify_rendered_red.log
      RED_DONE="$(grep '^DONE: ' /tmp/verify_rendered_red.log | tail -1 | sed 's/^DONE: //' || true)"
      if [[ "$RED_STATUS" == "0" || "$RED_STATUS" == "3" ]]; then
        pass "the rendered check sees, $(rendered_engines /tmp/verify_rendered_red.log): in each of $(grep -c '^OK: sabotage ' /tmp/verify_rendered_red.log) runs, $(grep '^OK: sabotage ' /tmp/verify_rendered_red.log | sed 's/ \[.*//' | sort -u | wc -l | tr -d ' ') sabotages over the engines each applies to, the row aimed at failed for its own reason and the page's other rows stayed green - $RED_DONE (browser-checks/lib/sabotage.py, #597 review H4)"
        rendered_lines SKIPPED /tmp/verify_rendered_red.log skip
      else
        fail "the rendered check did not see a sabotage, or saw it for the wrong reason ($RED_DONE; browser-checks/lib/sabotage.py, #597)"
        rendered_lines FAIL /tmp/verify_rendered_red.log fail
      fi
    fi
  fi
fi
echo "   (the rendered check took $((SECONDS - RENDERED_STARTED)) s, its build included)"
rendered_cleanup
# Two builds of one page are not byte-identical even in Quartz alone: the
# sidebar's list gets a random id every build (`id="ubcjug"` in `<ul
# class="explorer-ul overflow">`), so does a table of contents (`<ul id="…"
# class="overflow">`), and generated Curriculum and tag pages carry the build
# time (E1 review N3). This sets the sidebar's id aside and compares pages
# that have NEITHER of the other two - Figures Fixture and Help Sessions.
same_page_but_for_quartz_ids() {
  python3 - "$1" "$2" <<'SAMEPY'
import re, sys
def read(path):
    try:
        return re.sub(r'(class="explorer-ul overflow" id=")[^"]*"', r'\1"', open(path, encoding="utf-8").read())
    except OSError:
        return None
one, other = read(sys.argv[1]), read(sys.argv[2])
sys.exit(0 if one is not None and one == other else 1)
SAMEPY
}

# ---- 6i, continued: a second build draws nothing (#485 E1) ----
# The cache: the same figures, built again without --full-rebuild, are all
# found from before, the drawing engine is never started, and the page comes
# out byte for byte the same.
cp "$SITE_PUBLIC/Figures-Fixture.html" /tmp/verify_figures_first.html 2>/dev/null || true
cp "$SITE_PUBLIC/Swift-Playground.html" /tmp/verify_swift_first.html 2>/dev/null || true
if ./preview.sh EXC2O 1 --image "$DEV_TEST_IMAGE" --build-only >/tmp/verify_figures_second.log 2>&1 \
   && grep -Eq "Drew 0 diagrams \([1-9][0-9]* from before\)" /tmp/verify_figures_second.log \
   && same_page_but_for_quartz_ids "$SITE_PUBLIC/Figures-Fixture.html" /tmp/verify_figures_first.html; then
  pass "diagrams and graphs: a second build finds every figure from before, draws none, and the page is byte-identical (#485)"
else
  fail "diagrams and graphs: a second build drew again or changed the page (#485)"
  grep -n "Drew\|plantoir:" /tmp/verify_figures_second.log | head -5
fi
# Runnable Swift (#493 acceptance 10): the same build compiled nothing - the
# launcher found every block in the cache - the site has the same programs as
# the first build said (read from it, not a number written here: the quiz
# playground's two programs, #563, made a written "8 of 9" wrong), and the
# Swift page came out the same.
# A first build that never said it is grep's exit 1, which `|| true` turns
# into the empty answer the check below fails on, rather than a silent end
# of the run under pipefail (#972).
SWIFT_READY_FIRST="$(grep -Eo "[0-9]+ of [0-9]+ Swift programs on this site ready to run" /tmp/verify_main_build.log | tail -1 || true)"
if ! grep -q "Swift program.* ready to run…" /tmp/verify_figures_second.log \
   && [[ -n "$SWIFT_READY_FIRST" ]] && grep -q "$SWIFT_READY_FIRST" /tmp/verify_figures_second.log \
   && same_page_but_for_quartz_ids "$SITE_PUBLIC/Swift-Playground.html" /tmp/verify_swift_first.html; then
  pass "runnable Swift: a second build compiles nothing and the Swift page is byte-identical (#493)"
else
  fail "runnable Swift: a second build compiled again or changed the Swift page (#493)"
  grep -n "Swift" /tmp/verify_figures_second.log | head -5
fi

# ---- 6i-p. A section's record of its problems (#717) ----
# The main build's record names the planted diagram TeX cannot draw (\foo, a
# real TeX error) as one row on its page, with the site's own say included
# (siteSaidComplete: the site's emitter called Python on a real build); the
# second build found the same rows, nothing new, and kept when each was first
# found. Then the shared page is built for Section 2 too, the fence is put
# right, and Section 1 is built again: its row goes, and Section 2's record -
# whose site still carries the broken page - is left exactly as it was.
PROBLEMS_ONE="$HIT_COURSE/.merged_output/section1/.problems.json"
PROBLEMS_TWO="$HIT_COURSE/.merged_output/section2/.problems.json"
rm -f /tmp/verify_problems_*.log /tmp/verify_problems_*.json
cp "$PROBLEMS_ONE" /tmp/verify_problems_after_second.json 2>/dev/null || true
PROBLEMS_OK=true
if ! ./preview.sh EXC2O 2 --image "$DEV_TEST_IMAGE" --build-only >/tmp/verify_problems_section2.log 2>&1; then
  PROBLEMS_OK=false
  echo "   Section 2 did not build"
fi
cp "$PROBLEMS_TWO" /tmp/verify_problems_section2_before.json 2>/dev/null || true
python3 - "$HIT_COURSE/Figures Fixture.md" <<'UNFOO'
import sys
from pathlib import Path
path = Path(sys.argv[1])
lines = path.read_text(encoding="utf-8").splitlines(keepends=True)
path.write_text("".join(line for line in lines if line.strip() != "\\foo"), encoding="utf-8")
UNFOO
if ! ./preview.sh EXC2O 1 --image "$DEV_TEST_IMAGE" --build-only >/tmp/verify_problems_fixed.log 2>&1; then
  PROBLEMS_OK=false
  echo "   Section 1 did not build after the fence was put right"
fi
# Read now: the stages after this one build the section again.
cp "$PROBLEMS_ONE" /tmp/verify_problems_section1_fixed.json 2>/dev/null || true
cp "$PROBLEMS_TWO" /tmp/verify_problems_section2_after.json 2>/dev/null || true
if $PROBLEMS_OK && python3 - /tmp/verify_main_build.log /tmp/verify_problems_after_second.json \
     /tmp/verify_problems_section2_before.json /tmp/verify_problems_section1_fixed.json \
     /tmp/verify_problems_section2_after.json /tmp/verify_problems_fixed.log <<'PROBLEMSPY'
import json, re, sys
from pathlib import Path
main_log, second, two_before, one_now, two_now, fixed_log = [Path(arg) for arg in sys.argv[1:7]]
problems = []
def read(path):
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None
said = main_log.read_text(encoding="utf-8", errors="ignore")
markers = re.findall(r"PLANTOIR_PROBLEMS: (\{[^\n]*\})", said)
if len(markers) != 2:
    problems.append(f"the main build printed {len(markers)} PLANTOIR_PROBLEMS: lines, not two (the build's, then the site's)")
health_at = said.find("PLANTOIR_HEALTH:")
problems_at = said.find("PLANTOIR_PROBLEMS:")
links_at = said.find("PLANTOIR_LINKS_CHECKLIST:")
if problems_at < 0 or health_at > problems_at or (links_at >= 0 and links_at < problems_at):
    problems.append("the record's marker is not after the folder problems and before the links checklist's")
after_second = read(second)
if after_second is None:
    problems.append("no record after the second build of Section 1")
else:
    # The page holds two figures that cannot be drawn (\\foo and a graph's
    # "ln"): each is its own row, and the \\foo diagram is exactly one.
    figures_here = [row for row in after_second["rows"] if row["kind"] == "figuresCouldNotBeDrawn" and row["page"] == "Figures Fixture"]
    figure = [row for row in figures_here if "\\foo" in row["item"]]
    if len(figures_here) < 2 or len(figure) != 1 or "|tikz|" not in figure[0]["id"]:
        problems.append(f"the record does not name the diagram TeX cannot draw as one row: {figure}")
    if not after_second.get("siteSaidComplete"):
        problems.append("the site did not say into the record (siteSaidComplete)")
    if after_second["changed"] != {"new": [], "gone": []}:
        problems.append(f"the second build changed the set: {after_second['changed']}")
    if figure and figure[0]["firstSeen"] == figure[0]["lastSeen"]:
        problems.append("the second build did not keep when the diagram's problem was first found")
two = read(two_before)
if two is None or not any(row["kind"] == "figuresCouldNotBeDrawn" and row["page"] == "Figures Fixture" for row in two["rows"]):
    problems.append("Section 2's record does not name the shared page's diagram")
one = read(one_now)
if one is None:
    problems.append("no record after Section 1 was built with the fence put right")
else:
    if any(row["kind"] == "figuresCouldNotBeDrawn" and row["page"] == "Figures Fixture" and "\\foo" in row["item"] for row in one["rows"]):
        problems.append("the diagram put right is still a row of Section 1's record")
    if after_second is not None and figure and figure[0]["id"] not in one["changed"]["gone"]:
        problems.append(f"the diagram put right is not among the gone: {one['changed']}")
    if "Figures Fixture" not in one.get("pagesShown", []):
        problems.append("Section 1's record does not list the shared page among the pages it shows")
if two_now.read_bytes() != two_before.read_bytes() if two_now.is_file() and two_before.is_file() else True:
    problems.append("Section 1's build changed Section 2's record")
for problem in problems:
    print("   " + problem)
sys.exit(1 if problems else 0)
PROBLEMSPY
then
  pass "a section's record of its problems: the diagram TeX cannot draw is one row on its page, the site says into it, a second build finds nothing new and keeps when it was first found, and putting it right takes it out of Section 1's record while Section 2's is left as it was (#717)"
else
  fail "a section's record of its problems: one of the checks above failed (#717)"
fi
restore_hit_fixture
trap 'remove_own_containers; release_verify_lock' EXIT

# -------------------- 6c. An existing teacher's container is recreated ------
# Every container that exists today was made WITHOUT the builds mount, and a
# mount cannot be added to a container that already exists — so the launcher
# has to notice and recreate it. Nothing else here exercises that branch: the
# run above starts by REMOVING the container, so the launcher always takes the
# create-from-new path. This puts a teacher's container back, deliberately
# without the mount, and asks the launcher to cope.
echo ""
echo "🚦 Putting back a container made WITHOUT the builds mount, the way every"
echo "   existing teacher's is, and building again…"
# Cleared first, so the check after this section can never read a log left by
# an earlier run.
rm -f /tmp/verify_old_container.log
claim_container "$CONTAINER_NAME"
# No published ports: this stand-in only has to EXIST without the builds
# mount, and the launcher replaces it before anything serves. Publishing
# 8081-8084 here would fail whenever a real preview is running on this Mac —
# which is the very situation the launcher's own free-port search exists to
# cope with — and would have read as a fault in the code under test.
#
# The `-v` below is DELIBERATE and must stay — it is the only one left in this
# file. This stand-in exists to be an EXISTING teacher's container, and every
# one of those was made with `-v`; writing it the new way would quietly stop
# testing that an updated launcher accepts an old container (measured: it
# does, both directions, because the two forms produce identical `.Mounts`).
if docker run -dit --name "$CONTAINER_NAME" \
     -v "$(pwd)/courses":/teaching/courses \
     "$DEV_TEST_IMAGE" tail -f /dev/null >/dev/null 2>&1; then
  # ---- First: an OPEN preview is not killed to remake it (GitHub #94) ----
  # The launcher is about to remake this workspace (no builds mount). Before
  # #94 it stopped it without looking, ending whatever ran inside. Here a
  # pretend preview of section 2 runs inside it, and a pretend preview.sh for
  # section 2 runs on this Mac — the launcher that keeps a preview OPEN; a
  # preview without one is an orphan and is (correctly) remade over. `exec -a`
  # renames `sleep` so the process tables read exactly what a real preview
  # puts there (measured in this image: `docker top` shows
  # "python3 /opt/scripts/build_site.py … --section=2 --port 8082 300").
  # The run must refuse after the preview wait, say which preview, and leave
  # the workspace and the pretend preview exactly as they were.
  _old_id="$(docker inspect -f '{{.Id}}' "$CONTAINER_NAME" 2>/dev/null)"
  docker exec -d "$CONTAINER_NAME" bash -c \
    'exec -a "python3 /opt/scripts/build_site.py --host-os mac --course=EXC2O --section=2 --port 8082" sleep 300' \
    >/dev/null 2>&1
  bash -c 'exec -a "/bin/bash ./preview.sh EXC2O 2" sleep 300' &
  _pretend_launcher=$!
  sleep 1
  _refusal_started=$(date +%s)
  if ./preview.sh EXC2O 1 --image "$DEV_TEST_IMAGE" --build-only >/tmp/verify_in_use.log 2>&1; then
    fail "a remake went ahead while a preview from the folder was open (#94)"
  else
    pass "a remake refuses while a preview from the folder is open (#94)"
  fi
  _refusal_took=$(( $(date +%s) - _refusal_started ))
  _open_line="$(python3 -c 'import json,sys; s=json.load(open("contracts/app-rules.json"))["previewPorts"]["whenTheWorkspaceIsInUse"]["sentences"]["whenAPreviewIsOpen"][0]; print(s.replace("{course}","EXC2O").replace("{section}","2"))')"
  if grep -Fq -- "$_open_line" /tmp/verify_in_use.log; then
    pass "and says which preview is open, in the contract's words"
  else
    fail "the refusal did not say which preview was open"
    tail -15 /tmp/verify_in_use.log
  fi
  if [[ "$(docker inspect -f '{{.Id}}' "$CONTAINER_NAME" 2>/dev/null)" == "$_old_id" ]] \
     && docker top "$CONTAINER_NAME" 2>/dev/null | grep -Fq -- "--course=EXC2O --section=2"; then
    pass "and the workspace, and the preview in it, were left exactly as they were"
  else
    fail "the workspace was stopped or remade while a preview was open in it"
  fi
  if [[ "$_refusal_took" -ge 20 ]]; then
    pass "and it gave the preview ${_refusal_took} s to close before refusing"
  else
    fail "it refused after ${_refusal_took} s, before the preview wait was up"
  fi
  # End both pretend processes, and make sure they HAVE ended: the run below
  # is the remake this section exists to check, and it would otherwise meet
  # the same open preview and refuse.
  kill "$_pretend_launcher" >/dev/null 2>&1 || true
  wait "$_pretend_launcher" 2>/dev/null || true
  docker exec "$CONTAINER_NAME" python3 -c '
import os, signal
for entry in os.listdir("/proc"):
    if not entry.isdigit() or entry == str(os.getpid()):
        continue
    try:
        line = open("/proc/%s/cmdline" % entry, "rb").read().replace(b"\x00", b" ").decode("utf-8", "replace")
    except OSError:
        continue
    if "--course=EXC2O --section=2" in line:
        os.kill(int(entry), signal.SIGKILL)
' >/dev/null 2>&1 || true
  sleep 1
  if docker top "$CONTAINER_NAME" 2>/dev/null | grep -Fq -- "--course=EXC2O --section=2"; then
    fail "the pretend preview could not be ended, so the remake below is not a fair test"
  else
    pass "the pretend preview has ended, so the remake below has nothing in its way"
  fi
  if ./preview.sh EXC2O 1 --image "$DEV_TEST_IMAGE" --build-only >/tmp/verify_old_container.log 2>&1; then
    pass "a build in a container made before the builds mount existed still works"
  else
    fail "a build in a container made before the builds mount existed FAILED"
    tail -30 /tmp/verify_old_container.log
  fi
  if docker inspect -f '{{range .Mounts}}{{.Destination}}{{"\n"}}{{end}}' "$CONTAINER_NAME" 2>/dev/null \
       | grep -Fxq "$EXPECTED_BUILD_ROOT"; then
    pass "and the container was recreated WITH the builds mount"
  else
    fail "the container still has no builds mount, so the link dangles inside it"
  fi
  # WHICH branch did it. The mount check above also passes if the launcher
  # recreated for some OTHER reason — a courses mount that did not match, say —
  # in which case this section would be reporting a pass for the wrong work and
  # the branch it exists to exercise would still be untested.
  if grep -q "so built websites can be kept outside" /tmp/verify_old_container.log; then
    pass "and it recreated it because the builds mount was missing, not for some other reason"
  else
    fail "the container was recreated, but not by the missing-builds-mount branch this checks"
  fi
  if [[ -f "$SITE_INDEX" ]]; then
    pass "and the site is still readable at the path every reader names"
  else
    fail "the site is gone from $SITE_INDEX after the recreate"
  fi
  # The printable pages planted for 6h are gone, so this build has none: the
  # print engine must have been taken out of the site again (#454 - a course
  # that does not print carries none of it).
  if [[ -f "$SITE_INDEX" && ! -e "$SITE_PUBLIC/static/pagedjs" ]]; then
    pass "and with no printable page left, the site no longer carries the print engine (#454)"
  else
    fail "the site still carries static/pagedjs with no printable page in it (#454)"
  fi
  # And no figures either (#485 E1): neither engine's folder, nothing drawn,
  # and a page that never had a figure byte for byte what the first build
  # made - the guarantee for every site without figures.
  if [[ -f "$SITE_INDEX" && ! -e "$SITE_PUBLIC/static/function-plot" && ! -e "$SITE_PUBLIC/static/tikz" ]] \
     && ! grep -q "Drew [0-9]* diagram" /tmp/verify_old_container.log \
     && ! grep -q "pl-figure" "$SITE_PUBLIC/Help-Sessions.html" \
     && same_page_but_for_quartz_ids "$SITE_PUBLIC/Help-Sessions.html" /tmp/verify_untouched_page.html; then
    pass "and with no figure left, the site carries neither figure engine, nothing is drawn, and a page without figures is byte-identical (#485)"
  else
    fail "a site with no figures still carries static/function-plot or static/tikz, drew something, or changed a page without figures (#485)"
  fi
  # And no statistical plot (#1093): nothing drawn or said, no file of the
  # engine, and the page that never had one byte for byte what it was.
  if [[ -f "$SITE_INDEX" ]] \
     && ! grep -q "plot block" /tmp/verify_old_container.log \
     && ! grep -rlq "pl-statplot" "$SITE_PUBLIC" --include="*.html" \
     && [[ -z "$(find "$SITE_PUBLIC" -iname 'vega*')" ]] \
     && same_page_but_for_quartz_ids "$SITE_PUBLIC/Help-Sessions.html" /tmp/verify_untouched_page.html; then
    pass "and with no plot left, no page holds one, nothing is said of plots, and a page without plots is byte-identical (#1093)"
  else
    fail "a site with no statistical plots still holds one, spoke of plots, carries their engine, or changed a page without plots (#1093)"
  fi
  # And no GeoGebra sketch (#578): no engine, no thumbnails, no sketch said.
  if [[ -f "$SITE_INDEX" && ! -e "$SITE_PUBLIC/static/geogebra" && ! -e "$SITE_PUBLIC/static/geogebra-sketches" ]] \
     && ! grep -q "GeoGebra sketch" /tmp/verify_old_container.log \
     && ! grep -q "pl-geogebra" "$SITE_PUBLIC/Help-Sessions.html"; then
    pass "and with no sketch left, the site carries no GeoGebra and no thumbnails, and says nothing of sketches (#578)"
  else
    fail "a site with no GeoGebra sketch still carries static/geogebra or static/geogebra-sketches, or spoke of sketches (#578)"
  fi
  # And no runnable code (#455): the engine is taken out again, while the
  # site's own KaTeX stays - every site carries it (#494).
  if [[ -f "$SITE_INDEX" && ! -e "$SITE_PUBLIC/static/pyodide" && -f "$SITE_PUBLIC/static/katex/katex.min.css" ]]; then
    pass "and with no runnable code left, the site no longer carries Python, and still carries its own KaTeX (#455, #494)"
  else
    fail "a site with no runnable code still carries static/pyodide, or lost static/katex (#455, #494)"
  fi
  # And no quiz left (#563): the folder check says nothing, and no page is a
  # quiz.
  if [[ -f "$SITE_INDEX" ]] && ! grep -q "quizzesNotReady\|plantoir: error: Quiz" /tmp/verify_old_container.log \
     && ! grep -rlq "plantoir-quiz\"" "$SITE_PUBLIC" --include="*.html"; then
    pass "and with no quiz left, the folder check finds nothing and no page holds a quiz (#563)"
  else
    fail "a site with no quiz still reports a quiz problem or holds a quiz (#563)"
  fi
else
  fail "could not put back a container without the builds mount"
fi

# A real preview through the launcher must not print the line that went with
# the removed timetable-section check (GitHub #224). It was printed on every
# preview for over a year and was never true. Outside the block above so it
# cannot be skipped: no log is a failure, not a pass.
if [[ ! -f /tmp/verify_old_container.log ]]; then
  fail "no preview output to read for the removed 'allowed sections' line"
elif grep -q "Could not read allowed sections" /tmp/verify_old_container.log; then
  fail "a preview still prints 'Could not read allowed sections', which was never true"
else
  pass "a preview no longer prints 'Could not read allowed sections'"
fi

# -------------------- 6c2. A workspace open to the network is made again ---
# GitHub #684. Every workspace made before it publishes its eight addresses
# on every interface, and a published address cannot be changed afterwards.
# This puts one back - with the builds mount, this run's image and all eight
# addresses, so that NOTHING but the open addresses is wrong with it and no
# earlier remake reason can be what fires - on a block the launchers' own walk
# says is free, and asks preview.sh to cope. It must say the contract's
# sentence, make the workspace again on 127.0.0.1, print the marker the app
# writes the trail line from, with its reason, and the Mac must then listen
# on 127.0.0.1 only.
echo ""
echo "🚦 Putting back a website builder whose preview addresses are open to the network (#684)…"
rm -f /tmp/verify_open_addresses.log
claim_container "$CONTAINER_NAME"
_open_base="$(CONTAINER_NAME="$CONTAINER_NAME" bash -c 'eval "$(sed -n "/^# >>> PREVIEW PORT BLOCK >>>/,/^# <<< PREVIEW PORT BLOCK <<</p" preview.sh)"; find_free_port_block 8081 kept' 2>/dev/null)" || _open_base=""
if [[ -n "$_open_base" ]] && docker run -dit --name "$CONTAINER_NAME" \
     --mount "$(bind_mount_argument "$(pwd)/courses" /teaching/courses)" \
     --mount "$(bind_mount_argument "$EXPECTED_BUILD_ROOT" "$EXPECTED_BUILD_ROOT")" \
     -p "${_open_base}-$((_open_base + 3)):8081-8084" \
     -p "$((_open_base + 1000))-$((_open_base + 1003)):9081-9084" \
     "$DEV_TEST_IMAGE" tail -f /dev/null >/dev/null 2>&1; then
  _bindings="$(docker inspect -f '{{range $p, $b := .HostConfig.PortBindings}}{{range $b}}[{{.HostIp}}]{{end}}{{end}}' "$CONTAINER_NAME" 2>/dev/null)"
  if [[ "$_bindings" == "[][][][][][][][]" ]]; then
    pass "the stand-in publishes its eight addresses the old way, on every interface ($_open_base)"
  else
    fail "the stand-in does not read as a workspace made before #684: '$_bindings'"
  fi
  if ./preview.sh EXC2O 1 --image "$DEV_TEST_IMAGE" --build-only >/tmp/verify_open_addresses.log 2>&1; then
    pass "a build in a workspace whose addresses were open to the network still works (#684)"
  else
    fail "a build in a workspace whose addresses were open to the network FAILED (#684)"
    tail -30 /tmp/verify_open_addresses.log
  fi
  _this_mac_only="$(python3 -c 'import json; print(json.load(open("contracts/app-rules.json"))["previewPorts"]["whenTheWorkspaceIsInUse"]["sentences"]["whenItNeedsSettingUpAgain"]["forThisMacOnly"])')"
  if grep -Fq -- "$_this_mac_only" /tmp/verify_open_addresses.log; then
    pass "and it said it was setting the folder up again so its previews open on this Mac only, in the contract's words"
  else
    fail "it did not say the contract's forThisMacOnly sentence, so some other branch remade it, or none did"
  fi
  _bindings="$(docker inspect -f '{{range $p, $b := .HostConfig.PortBindings}}{{range $b}}[{{.HostIp}}]{{end}}{{end}}' "$CONTAINER_NAME" 2>/dev/null)"
  if [[ "$_bindings" == "$(printf '[127.0.0.1]%.0s' 1 2 3 4 5 6 7 8)" ]]; then
    pass "and the workspace it made publishes all eight addresses on 127.0.0.1"
  else
    fail "the workspace it made publishes '$_bindings', not 127.0.0.1 alone"
  fi
  _remade_marker="$(python3 -c '
import json
entry = [e for e in json.load(open("contracts/shared-rules.json"))["activityTrail"]["mustRecord"] if e["event"] == "folder set up again"][0]
print(entry["marker"]["prefix"] + " thisMacOnly EXC2O/1")')"
  if grep -Fxq -- "$_remade_marker" /tmp/verify_open_addresses.log; then
    pass "and it told the app the folder was set up again, and why, for the trail (#684)"
  else
    fail "it printed no '$_remade_marker' line, so the trail would not say why the next preview was slow"
  fi
  # What this Mac actually listens on for the new site address: 127.0.0.1,
  # and never *: the forward appears a moment after the start, so ask for up
  # to ten seconds.
  # Each look ends in `|| true` because an empty answer is an answer here:
  # `docker port` exits 1 for a port with no forward and `lsof` exits 1 when
  # nothing listens, and under pipefail and set -e either one ended the
  # whole run on the spot, with no FAIL line, before the loop could look a
  # second time (#972). The check below says what an empty answer means.
  _site_port="$(docker port "$CONTAINER_NAME" 8081/tcp 2>/dev/null | head -1 | sed 's/.*://' || true)"
  _ws_port="$(docker port "$CONTAINER_NAME" 9081/tcp 2>/dev/null | head -1 | sed 's/.*://' || true)"
  _listening=""
  for _try in 1 2 3 4 5 6 7 8 9 10; do
    _listening="$(lsof -nP -iTCP:"${_site_port:-0}" -iTCP:"${_ws_port:-0}" -sTCP:LISTEN 2>/dev/null | awk 'NR > 1 { print $9 }' | sort -u | tr '\n' ' ' || true)"
    [[ -n "$_listening" ]] && break
    sleep 1
  done
  if [[ -n "$_site_port" && "$_listening" == *"127.0.0.1:$_site_port"* && "$_listening" == *"127.0.0.1:$_ws_port"* && "$_listening" != *"*:"* ]]; then
    pass "and this Mac listens for its preview and live-reload addresses on 127.0.0.1 only ($_listening)"
  else
    fail "this Mac listens for the preview at '$_listening' (site $_site_port, live reload $_ws_port), not on 127.0.0.1 alone"
  fi
else
  fail "could not put back a website builder whose addresses are open to the network (#684)"
fi

# -------------------- 6d. --stop stops this section, and only this one ------
# Nothing here drove `--stop` before, so the mac's stop path had no automated
# gate at all: the rule was unit-tested against a snapshot and the LAUNCHER
# that carries it into the container was never run. Both halves of that are
# checked here against real processes in the real container.
#
# The stand-ins are shells, not node: what the rule reads is the command line
# and the working directory, and `sh -c "sleep 600" <args>` puts whatever is
# wanted on the command line while genuinely sleeping. Using the real Quartz
# CLI would test node's ability to start, which is not what is in question.
echo ""
echo "🚦 Driving ./preview.sh EXC2O 1 --stop against real processes…"

_count_matching() {
  # Skips its OWN process, which is not a nicety: the needle is on this
  # counter's command line too, so without it every count reads one too high
  # and every check in this section fails while the code under test is right.
  docker exec "$CONTAINER_NAME" python3 -c '
import os, sys
needle = sys.argv[1]
mine = str(os.getpid())
found = 0
for entry in os.listdir("/proc"):
    if not entry.isdigit() or entry == mine:
        continue
    try:
        line = open("/proc/%s/cmdline" % entry, "rb").read().replace(b"\x00", b" ").decode("utf-8", "replace")
    except OSError:
        continue
    if needle in line:
        found += 1
print(found)
' "$1" 2>/dev/null || echo 0
}

_start_stand_ins() {
  # Serving this section: caught by the directory on its command line.
  docker exec -d "$CONTAINER_NAME" sh -c \
    'exec sh -c "sleep 600" /tmp/quartz-builds/EXC2O/section1/quartz/bootstrap-cli.mjs --serve cq4t-probe-serve-1' \
    >/dev/null 2>&1
  # Serving ANOTHER section. Must survive: this is the regression that started
  # the whole rule — publishing section 2 taking section 1's preview down.
  docker exec -d "$CONTAINER_NAME" sh -c \
    'exec sh -c "sleep 600" /tmp/quartz-builds/EXC2O/section2/quartz/bootstrap-cli.mjs --serve cq4t-probe-serve-2' \
    >/dev/null 2>&1
  # In this section's folder with NOTHING on its command line to say so —
  # the `npm install` shape, which only a working-directory sweep can see.
  docker exec -d -w /tmp/quartz-builds/EXC2O/section1 "$CONTAINER_NAME" sh -c \
    'exec sh -c "sleep 600" cq4t-probe-cwd' >/dev/null 2>&1
  sleep 1
}

# Only section 1, which the cwd stand-in needs for `docker exec -w`. NOT
# section 2: `build_site.py` skips the scaffold copy whenever the output
# directory already exists, so an empty one left behind here makes a later
# `./preview.sh EXC2O 2` fail on a missing bootstrap-cli.mjs — in the very
# container this script leaves running and invites you to poke at. That is
# the "litter that reads as a broken toolchain" this section warns about,
# committed by the section itself.
docker exec "$CONTAINER_NAME" mkdir -p /tmp/quartz-builds/EXC2O/section1 >/dev/null 2>&1 || true
_start_stand_ins
if [[ "$(_count_matching cq4t-probe-serve-1)" == "1" && "$(_count_matching cq4t-probe-cwd)" == "1" \
      && "$(_count_matching cq4t-probe-serve-2)" == "1" ]]; then
  pass "three stand-in processes are running in the container"
else
  fail "could not start the stand-in processes, so --stop was not exercised"
fi

./preview.sh EXC2O 1 --stop >/tmp/verify_stop.log 2>&1 || true
sleep 1
if [[ "$(_count_matching cq4t-probe-serve-1)" == "0" ]]; then
  pass "--stop ended this section's preview server"
else
  fail "--stop left this section's preview server running"
  tail -10 /tmp/verify_stop.log
fi
if [[ "$(_count_matching cq4t-probe-cwd)" == "0" ]]; then
  pass "--stop ended a process known only by its working directory"
else
  fail "--stop missed a process sitting in the section's folder with nothing on its command line"
fi
if [[ "$(_count_matching cq4t-probe-serve-2)" == "1" ]]; then
  pass "--stop left ANOTHER section's preview alone"
else
  fail "--stop took down another section's preview — the regression this rule exists to prevent"
fi

# ---- The same, against a container that predates the shared rule ----------
# Stop mode must never build anything, so it runs against whatever container
# is already there — and right after an upgrade that is one built from the
# PREVIOUS image, with no stop_preview.py baked in. The launcher therefore
# pipes the recipe's own copy in over stdin. Naming the baked path instead
# would fail with a message nobody sees: both callers send this launcher's
# output to the null device and neither checks its exit code, so the teacher
# would be told nothing while the build carried on running.
docker exec "$CONTAINER_NAME" rm -f /opt/scripts/stop_preview.py >/dev/null 2>&1 || true
_start_stand_ins
if [[ "$(_count_matching cq4t-probe-serve-1)" == "1" ]]; then
  ./preview.sh EXC2O 1 --stop >/tmp/verify_stop_old.log 2>&1 || true
  sleep 1
  if [[ "$(_count_matching cq4t-probe-serve-1)" == "0" ]]; then
    pass "--stop still works against a container built before the shared rule existed"
  else
    fail "--stop cannot stop anything in a container that predates stop_preview.py"
    tail -10 /tmp/verify_stop_old.log
  fi
else
  fail "could not restart the stand-in process for the older-container check"
fi

# Leave the container as it was found: the stand-ins ended, and the file this
# section deleted from it put back. The container is left running on purpose
# (the summary tells you so), and handing it on with a hole in /opt/scripts
# would make the NEXT run's older-container check pass for the wrong reason —
# and, sooner than that, make an ordinary build fail on `import stop_preview`
# with an error that reads like a broken toolchain rather than like litter.
#
# Children too, not only the marked shells: this image's /bin/sh FORKS
# `sleep 600` rather than exec'ing it, so each stand-in leaves a child whose
# own command line carries no marker. Matching on the parent as well is what
# makes "leaves the container as it found it" true rather than nearly true.
docker exec "$CONTAINER_NAME" python3 -c '
import os, signal
# Skip THIS process. Its own command line carries the marker — the script
# text is the argument — so without this it marks itself, SIGKILLs itself
# part-way through, prints nothing and leaves the children it was written to
# collect. That is exactly what happened, and it is the second time
# self-matching has bitten in this one section: `_count_matching` above needs
# the same guard for the same reason. A process scanning for a string it is
# itself carrying is the shape to watch for here.
mine = os.getpid()
marked = set()
for entry in os.listdir("/proc"):
    if not entry.isdigit() or int(entry) == mine:
        continue
    try:
        line = open("/proc/%s/cmdline" % entry, "rb").read()
    except OSError:
        continue
    if b"cq4t-probe" in line:
        marked.add(int(entry))
doomed = set(marked)
for entry in os.listdir("/proc"):
    if not entry.isdigit() or int(entry) == mine:
        continue
    try:
        for row in open("/proc/%s/status" % entry, encoding="utf-8", errors="replace"):
            if row.startswith("PPid:") and int(row.split()[1]) in marked:
                doomed.add(int(entry))
                break
    except (OSError, ValueError, IndexError):
        continue
for pid in doomed:
    try:
        os.kill(pid, signal.SIGKILL)
    except OSError:
        pass
' >/dev/null 2>&1 || true

docker cp scripts/stop_preview.py "$CONTAINER_NAME:/opt/scripts/stop_preview.py" >/dev/null 2>&1 || true
if docker exec "$CONTAINER_NAME" test -f /opt/scripts/stop_preview.py 2>/dev/null; then
  pass "and the container was left as it was found (the rule put back in /opt/scripts)"
else
  fail "the container is still missing /opt/scripts/stop_preview.py — the next build in it will fail on an import, which reads as a broken toolchain rather than as this section's litter"
fi

# -------------------- 6e. A working folder whose name has a colon ----------
# A teacher typed "Comm Tech 26/27" into Finder; macOS stored it as
# "Comm Tech 26:27"; `docker run -v "$path":/teaching/courses` read
# "/teaching/courses" as the MODE and refused — after 147 seconds of
# first-run setup (GitHub issue #221). Everything else in this file runs from
# THIS repository, whose path has no colon in it, so nothing here would ever
# have noticed.
#
# Its own folder, its own container, its own builds folder, all removed
# afterwards. And removed BEFORE as well, which is the part that matters: the
# launcher keeps a container it is happy with, so a second run would print
# that its website builder "is already running" (worded "already running with
# correct mount" until #382), never call `docker run`, and pass
# having tested nothing — including when the fix has been taken back out.
VERIFY_COLON_DIR="$HOME/.plantoir-verify-26:27"
echo ""
echo "🚦 Building from a working folder called '$(basename "$VERIFY_COLON_DIR")'…"
rm -rf "$VERIFY_COLON_DIR"
mkdir -p "$VERIFY_COLON_DIR/courses"
cp setup.sh preview.sh deploy.sh "$VERIFY_COLON_DIR/"
cp -R courses/EXC2O "$VERIFY_COLON_DIR/courses/EXC2O"
# The fixture's .merged_output is a LINK to THIS folder's builds root. Copied
# as a link, it would aim the colon folder's build at this one's built site.
rm -rf "$VERIFY_COLON_DIR/courses/EXC2O/.merged_output"
VERIFY_COLON_ID="$(cd "$VERIFY_COLON_DIR" && /bin/pwd -P | shasum -a 256 | cut -c1-8)"
VERIFY_COLON_CONTAINER="teaching-quartz-${VERIFY_COLON_ID}"
VERIFY_COLON_BUILDS="${HOME%/}/Library/Application Support/Plantoir/builds/${VERIFY_COLON_ID}"
claim_container "$VERIFY_COLON_CONTAINER"
rm -rf "$VERIFY_COLON_BUILDS"
if (cd "$VERIFY_COLON_DIR" && ./preview.sh EXC2O 1 --image "$DEV_TEST_IMAGE" --build-only) \
     >/tmp/verify_colon_folder.log 2>&1; then
  pass "a working folder whose name contains a colon builds a website"
else
  fail "a working folder whose name contains a colon could not build"
  tail -20 /tmp/verify_colon_folder.log
fi
if [[ -f "$VERIFY_COLON_BUILDS/EXC2O/section1/public/index.html" ]]; then
  pass "and the site is where every reader of it looks"
else
  fail "no site at $VERIFY_COLON_BUILDS/EXC2O/section1/public/index.html"
fi
# WHICH folder the container was actually given. A container that mounted
# something else would still build something, and the something would be
# wrong.
COLON_MOUNT_SRC="$(docker inspect -f '{{range .Mounts}}{{if eq .Destination "/teaching/courses"}}{{.Source}}{{end}}{{end}}' \
  "$VERIFY_COLON_CONTAINER" 2>/dev/null || echo "")"
if [[ "$COLON_MOUNT_SRC" == "$VERIFY_COLON_DIR/courses" ]]; then
  pass "and the workspace was given the colon-named folder itself, byte for byte"
else
  fail "the workspace was given [${COLON_MOUNT_SRC:-nothing}], not $VERIFY_COLON_DIR/courses"
fi
# And PUBLISH it, from inside the colon folder, to a folder whose name has a
# colon too, given the way a teacher might type it: relative (GitHub issue
# #227). rsync reads a colon before the first slash as another COMPUTER; the
# launcher used to say "Published" over an empty folder here. The folder
# publish needs no container, so this runs before the one above is removed
# only because that is the tidier order. PUBLISHED_FOLDER= is compared with
# the working folder as `/bin/pwd -P` spells it, which is how the launcher
# spells it.
VERIFY_COLON_PUBLISHED="$(cd "$VERIFY_COLON_DIR" && /bin/pwd -P)/out 26:27/section1"
if (cd "$VERIFY_COLON_DIR" && ./deploy.sh EXC2O 1 --to-folder "out 26:27" --non-interactive --image "$DEV_TEST_IMAGE") \
     >/tmp/verify_colon_folder_publish.log 2>&1; then
  pass "a folder publish from it, to a relative folder with a colon, finished"
else
  fail "a folder publish from it, to a relative folder with a colon, did not finish"
  tail -20 /tmp/verify_colon_folder_publish.log
fi
# A folder the publish never made is find's exit 1; `|| true` lets the count
# read 0 and the check below fail, rather than pipefail ending the run (#972).
COLON_BUILT_PAGES="$(find "$VERIFY_COLON_BUILDS/EXC2O/section1/public" -name '*.html' 2>/dev/null | wc -l | tr -d ' ' || true)"
COLON_PUBLISHED_PAGES="$(find "$VERIFY_COLON_DIR/out 26:27/section1" -name '*.html' 2>/dev/null | wc -l | tr -d ' ' || true)"
if [[ -f "$VERIFY_COLON_DIR/out 26:27/section1/index.html" && "$COLON_PUBLISHED_PAGES" == "$COLON_BUILT_PAGES" ]]; then
  pass "and every page (${COLON_PUBLISHED_PAGES} of ${COLON_BUILT_PAGES}) is in that folder, inside the working folder"
else
  fail "the published folder holds ${COLON_PUBLISHED_PAGES:-0} of ${COLON_BUILT_PAGES:-0} pages"
fi
if grep -Fxq "PUBLISHED_FOLDER=${VERIFY_COLON_PUBLISHED}" /tmp/verify_colon_folder_publish.log; then
  pass "and the launcher named that folder by its full path"
else
  fail "the launcher did not name ${VERIFY_COLON_PUBLISHED} as the published folder"
  grep '^PUBLISHED_FOLDER=' /tmp/verify_colon_folder_publish.log || true
fi
drop_container "$VERIFY_COLON_CONTAINER"
rm -rf "$VERIFY_COLON_DIR" "$VERIFY_COLON_BUILDS"

# -------------------- 6f. A LOCKED reference course builds ----------------
# The case the plan's own ruling owed and did not get: the mechanism decision
# — `chflags uchg` alone, never mode 444 — was made from a measurement, and a
# measurement made once is not a standing gate.
#
# What it pins, in the REAL image, over a real bind mount:
#   * a course whose every content file carries `uchg` builds at all;
#   * a page hidden in the SOURCE is hidden in the built site;
#   * building again over the existing build works;
#   * the source is untouched, and still locked, afterwards.
# The must-fail the plan ruling asked for — the same case with mode 444 — was
# tried here and does NOT reproduce through the real launcher. Written down
# rather than quietly dropped: the 444 fault needs the build tree to be the
# HOST BIND MOUNT, where container root does not get its usual permission
# override. `preview.sh --build-only` builds in the container's own
# /tmp/quartz-builds and syncs public/ out afterwards, so the frontmatter
# rewrite happens on container-local storage — where root CAN write a 444
# file. Run with `chmod 444` as well as the flag, this case still passed.
# The original measurement stands; it was taken against a bind mount on
# purpose. What this case cannot be is the standing gate on THAT, so it is
# the standing gate on everything else instead.
#
# Its own folder under $HOME (the VM mounts nothing else), its own container
# and its own builds folder, every flag cleared and all three removed
# afterwards — a locked tree that escaped would be undeletable litter.
VERIFY_LOCK_DIR="$HOME/.plantoir-verify-locked"
echo ""
echo "🚦 Building a LOCKED reference course in ${DEV_TEST_IMAGE}…"
chflags -R nouchg "$VERIFY_LOCK_DIR" 2>/dev/null || true
rm -rf "$VERIFY_LOCK_DIR"
mkdir -p "$VERIFY_LOCK_DIR/courses"
cp setup.sh preview.sh deploy.sh "$VERIFY_LOCK_DIR/"
cp -R courses/EXC2O "$VERIFY_LOCK_DIR/courses/EXC2O"
rm -rf "$VERIFY_LOCK_DIR/courses/EXC2O/.merged_output"
VERIFY_LOCK_COURSE="$VERIFY_LOCK_DIR/courses/EXC2O"
# One page the teacher has held back, and one they have not.
VERIFY_LOCK_SECTION="$VERIFY_LOCK_COURSE/section1"
# The LEGACY spelling, deliberately: `publish: false` needs no rewrite, so it
# would stay hidden even when the rewrite FAILS - and the rewrite failing is
# exactly what mode 444 introduces. A real reference course is this shape:
# measured on a previous-generation folder, 220 of its 320 pages carry `draft:`
# and none carries the modern key.
printf -- '---\ntitle: Held Back\ndraft: true\n---\n\nNot for students.\n' \
  > "$VERIFY_LOCK_SECTION/Held Back.md"
printf -- '---\ntitle: Out In The Open\npublish: true\n---\n\nFor students.\n' \
  > "$VERIFY_LOCK_SECTION/Out In The Open.md"
VERIFY_LOCK_ID="$(cd "$VERIFY_LOCK_DIR" && /bin/pwd -P | shasum -a 256 | cut -c1-8)"
VERIFY_LOCK_CONTAINER="teaching-quartz-${VERIFY_LOCK_ID}"
VERIFY_LOCK_BUILDS="${HOME%/}/Library/Application Support/Plantoir/builds/${VERIFY_LOCK_ID}"
claim_container "$VERIFY_LOCK_CONTAINER"
rm -rf "$VERIFY_LOCK_BUILDS"
# Exactly what `ReferenceLock` does: every FILE, no directory, and never
# course_config.json — the build's own preflight rewrites that one.
find "$VERIFY_LOCK_COURSE" -type f ! -name 'course_config.json' \
  ! -name 'course_config.backup.json' ! -name '.DS_Store' \
  ! -path '*/.obsidian/*' -exec chflags uchg {} + 2>/dev/null || true
VERIFY_LOCK_BEFORE="$(shasum -a 256 "$VERIFY_LOCK_SECTION/Held Back.md" | cut -d' ' -f1)"

if (cd "$VERIFY_LOCK_DIR" && ./preview.sh EXC2O 1 --image "$DEV_TEST_IMAGE" --build-only) \
     >/tmp/verify_locked_course.log 2>&1; then
  pass "a course whose pages are locked builds a website"
else
  fail "a locked course could not be built"
  tail -25 /tmp/verify_locked_course.log
fi
VERIFY_LOCK_PUBLIC="$VERIFY_LOCK_BUILDS/EXC2O/section1/public"
if [[ -f "$VERIFY_LOCK_PUBLIC/index.html" ]]; then
  pass "and the built site is where every reader of it looks"
else
  fail "no site at $VERIFY_LOCK_PUBLIC/index.html"
fi
# THE ONE THAT DECIDED THE MECHANISM: a page hidden in the source stays
# hidden. With mode 444 as well as the flag, the copy's frontmatter rewrite
# fails on the bind mount and this page is PUBLISHED.
if [[ -e "$VERIFY_LOCK_PUBLIC/Held-Back.html" || -e "$VERIFY_LOCK_PUBLIC/Held Back.html" ]]; then
  fail "A PAGE THE TEACHER HELD BACK WAS PUBLISHED from a locked course"
else
  pass "and a page hidden in the source is hidden in the built site"
fi
if [[ -e "$VERIFY_LOCK_PUBLIC/Out-In-The-Open.html" || -e "$VERIFY_LOCK_PUBLIC/Out In The Open.html" ]]; then
  pass "and a page the teacher published IS in it (so the check above means something)"
else
  fail "the published page is missing too — this build produced nothing to judge"
fi
# Again, over the existing build.
if (cd "$VERIFY_LOCK_DIR" && ./preview.sh EXC2O 1 --image "$DEV_TEST_IMAGE" --build-only) \
     >>/tmp/verify_locked_course.log 2>&1; then
  pass "and building again over the existing build works"
else
  fail "a second build over the existing one failed"
  tail -25 /tmp/verify_locked_course.log
fi
VERIFY_LOCK_AFTER="$(shasum -a 256 "$VERIFY_LOCK_SECTION/Held Back.md" | cut -d' ' -f1)"
if [[ "$VERIFY_LOCK_BEFORE" == "$VERIFY_LOCK_AFTER" ]]; then
  pass "and the source page is byte-for-byte what it was"
else
  fail "the build CHANGED a locked source page"
fi
if ls -lO "$VERIFY_LOCK_SECTION/Held Back.md" | grep -q uchg; then
  pass "and it is still locked"
else
  fail "the source page came back unlocked"
fi
drop_container "$VERIFY_LOCK_CONTAINER"
chflags -R nouchg "$VERIFY_LOCK_DIR" 2>/dev/null || true
rm -rf "$VERIFY_LOCK_DIR" "$VERIFY_LOCK_BUILDS"

# -------------------- A changed recipe reaches a site whose pages did not change (#746)
# 1.9.1's tick-box rule (#693) was in the app, in .toolchain and in a freshly
# tagged image, and a section redeployed under 1.9.1 still served 1.9.0's
# stylesheet: nothing a teacher wrote had changed, so the deploy found the
# site up to date, and the one rebuild it made ran in the folder's OLD
# workspace. Since #748 part 1 this is proved against a real earlier
# WORKSPACE, not a planted copy: an image is made from this run's with the
# rule taken out of the recipe's tasks.scss (docker commit, seconds rather
# than a second build), the folder's workspace is made from it by preview.sh
# itself and builds the site in it, and a plain folder deploy, with no
# --full-rebuild anywhere, must remake the workspace from this run's image
# and publish the rule. A planted copy could not tell a rebuild inside the
# old workspace (#746's own bug) from a right one, because build_site.py
# re-copies tasks.scss from the image on every build. Measured failing with
# deploy.sh's rebuild doctored to run build_site.py in the existing
# workspace (documentation/05-build-pipeline.md -> "Which toolchain built a
# site (#746)").
# BEGIN the old-workspace and reuse checks (#746, #748, #768)
echo ""
echo "🔁 A site an earlier version built is built again before it is deployed (#746, #748)…"
TC_SECTION="courses/EXC2O/.merged_output/section1"
TC_IMAGE_STYLE="/opt/support/quartz/components/styles/tasks.scss"
TC_RECIPE_RULE='vertical-align: calc(0.5cap - 8px)'
TC_BUILT_RULE='vertical-align:calc(.5cap - 8px)'
TC_OLD_IMAGE="teaching-quartz:verify-746-old"
TC_MAKER="plantoir-verify-746-old-maker"
TC_OUT="$(mktemp -d -t plantoir-verify-746)"
TC_TRAIL="$VERIFY_TRAIL_DIR/activity.txt"
tc_trail_count() { grep -cF "$1" "$TC_TRAIL" 2>/dev/null || true; }
tc_started_ns() { python3 -c 'import os,sys; print(os.stat(sys.argv[1]).st_mtime_ns)' "$TC_SECTION/.build-started" 2>/dev/null || echo none; }
tc_deployed() { (cd "$TC_OUT" && find . -type f -print0 | sort -z | xargs -0 shasum) 2>/dev/null; }
if grep -Fq "$TC_RECIPE_RULE" support/quartz/components/styles/tasks.scss; then
  pass "the recipe's tasks.scss carries the rule this check looks for (#746)"
else
  fail "support/quartz/components/styles/tasks.scss no longer carries '$TC_RECIPE_RULE' - point this check at a rule it does carry (#746)"
fi
TC_STAMP="$(tr -d '[:space:]' < "$TC_SECTION/.built-with-toolchain" 2>/dev/null || true)"
if [[ "$TC_STAMP" == "$DEV_TEST_IMAGE" ]]; then
  pass "the last build stamped its site with the image its workspace was made from (#746)"
else
  fail "the built site is stamped '${TC_STAMP:-nothing}', not $DEV_TEST_IMAGE (#746)"
fi
# An earlier version's image: this run's, with the rule taken out of the recipe.
claim_container "$TC_MAKER"
TC_MADE="no"
if docker run -d --name "$TC_MAKER" "$DEV_TEST_IMAGE" tail -f /dev/null >/dev/null 2>&1 \
   && docker exec "$TC_MAKER" sh -c "sed -i 's/vertical-align: calc(0.5cap - 8px);//' '$TC_IMAGE_STYLE'" \
   && ! docker exec "$TC_MAKER" grep -Fq "$TC_RECIPE_RULE" "$TC_IMAGE_STYLE" \
   && docker commit "$TC_MAKER" "$TC_OLD_IMAGE" >/dev/null 2>&1; then
  TC_MADE="yes"
fi
drop_container "$TC_MAKER"
if [[ "$TC_MADE" == "yes" ]]; then
  pass "an earlier version's image was made from this run's, without the rule (#748)"
else
  fail "could not make an earlier version's image (#748)"
fi
# The folder's workspace made from it, by the launcher, and the site built in it.
if ./preview.sh EXC2O 1 --build-only --non-interactive --image "$TC_OLD_IMAGE" \
     >/tmp/verify_old_workspace_build.log 2>&1; then
  pass "preview.sh built the site in a workspace made from the earlier image (#748)"
else
  fail "preview.sh could not build the site in a workspace made from the earlier image (#748)"
  tail -20 /tmp/verify_old_workspace_build.log
fi
TC_STAMP="$(tr -d '[:space:]' < "$TC_SECTION/.built-with-toolchain" 2>/dev/null || true)"
TC_RUNNING="$(docker inspect -f '{{.Config.Image}}' "$CONTAINER_NAME" 2>/dev/null || echo '(none)')"
if [[ "$TC_STAMP" == "$TC_OLD_IMAGE" && "$TC_RUNNING" == "$TC_OLD_IMAGE" ]] \
   && ! grep -Fq "$TC_BUILT_RULE" "$TC_SECTION/public/index.css" 2>/dev/null; then
  pass "so the site is an earlier version's: its stamp, its workspace, and a stylesheet without the rule (#748)"
else
  fail "the planted site is not an earlier version's (stamp '${TC_STAMP:-nothing}', workspace '$TC_RUNNING') (#748)"
fi
TC_UPDATED_BEFORE="$(tc_trail_count "built the website again before deploying it — Plantoir had been updated since it was last built")"
if ./deploy.sh EXC2O 1 --to-folder "$TC_OUT" --non-interactive --image "$DEV_TEST_IMAGE" \
     >/tmp/verify_toolchain_stamp_deploy.log 2>&1; then
  pass "a folder deploy of a site an earlier version built finished (#746)"
else
  fail "a folder deploy of a site an earlier version built did not finish (#746)"
  tail -20 /tmp/verify_toolchain_stamp_deploy.log
fi
if grep -q "Plantoir has been updated since this site was built" /tmp/verify_toolchain_stamp_deploy.log; then
  pass "and it said it was building the site again first (#746)"
else
  fail "the deploy did not build the site again first (#746)"
fi
if grep -q "PLANTOIR_FOLDER_SET_UP_AGAIN: update EXC2O/1" /tmp/verify_toolchain_stamp_deploy.log; then
  pass "and it made the folder's workspace again from this run's image before building (#748)"
else
  fail "the deploy did not remake the earlier version's workspace before building, so it built in the old one (#748)"
fi
if grep -Fq "$TC_BUILT_RULE" "$TC_OUT/section1/index.css" 2>/dev/null; then
  pass "and the deployed stylesheet carries the recipe's rule ($TC_BUILT_RULE), without --full-rebuild (#746)"
else
  fail "the deployed stylesheet does not carry '$TC_BUILT_RULE' (#746)"
fi
# #850: the same deployed folder, served by the app's own Open in Browser,
# answers every link every page writes. The app is named, never found: a
# DerivedData bundle may be another checkout's (rule 10), so the gate passes
# PLANTOIR_APP=<Plantoir.app>, and a named bundle that cannot serve FAILS.
# Unnamed, it is skipped and says plainly that nothing ran. The crawl starts
# the bundle with --serve-deployed-folder, which is decided before any
# application exists (PlantoirMain). Measured 2026-11-13: it does not become
# an application or take the front (3 of 3, check_headless_modes.py). What
# took the teacher's key window that day is unknown, so still never set
# PLANTOIR_APP while the teacher is at the keyboard.
#
# #849: first, from a server that adds no .html, as a plain web host is: the
# deployed folder must answer every link there too. The site as built, from the
# same server, must not: that is the proof the crawl can fail.
if python3 -I browser-checks/crawl_deployed_folder.py --plain-server "$TC_OUT/section1" \
     >/tmp/verify_deployed_folder_plain.log 2>&1; then
  pass "the deployed folder, on a web server with no settings, answers every link it writes: $(head -1 /tmp/verify_deployed_folder_plain.log) (#849)"
else
  fail "the deployed folder, on a web server with no settings, did not answer every link (#849)"
  head -12 /tmp/verify_deployed_folder_plain.log
fi
if python3 -I browser-checks/crawl_deployed_folder.py --plain-server "$TC_SECTION/public" \
     >/tmp/verify_deployed_folder_mustfail.log 2>&1; then
  fail "the crawl's must-fail passed: the site as built answered every link from a server that adds no .html, so the crawl proves nothing (#850)"
else
  pass "and the crawl's must-fail failed as it should: $(head -1 /tmp/verify_deployed_folder_mustfail.log) for the site as built (#850)"
fi
if [[ -n "${PLANTOIR_APP:-}" ]]; then
  if python3 -I browser-checks/crawl_deployed_folder.py --app "$PLANTOIR_APP" "$TC_OUT/section1" \
       >/tmp/verify_deployed_folder_crawl.log 2>&1; then
    pass "the deployed folder, opened in the browser through the app, answers every link it writes: $(head -1 /tmp/verify_deployed_folder_crawl.log) (#850)"
  else
    fail "the deployed folder, served by the app, did not answer every link (#850)"
    head -12 /tmp/verify_deployed_folder_crawl.log
  fi
else
  skip "SKIPPED, NOT A PASS: the deployed folder crawl through the app did not run, because PLANTOIR_APP is not set. Run again with PLANTOIR_APP=<the Plantoir.app built from this tree> (#850)"
fi
TC_STAMP="$(tr -d '[:space:]' < "$TC_SECTION/.built-with-toolchain" 2>/dev/null || true)"
if [[ "$TC_STAMP" == "$DEV_TEST_IMAGE" ]]; then
  pass "and the rebuilt site is stamped with this image again, so the next deploy does not build (#746)"
else
  fail "the rebuilt site is stamped '${TC_STAMP:-nothing}', not $DEV_TEST_IMAGE (#746)"
fi
TC_UPDATED_AFTER="$(tc_trail_count "built the website again before deploying it — Plantoir had been updated since it was last built")"
if [[ "$((TC_UPDATED_AFTER - TC_UPDATED_BEFORE))" == "1" ]]; then
  pass "and the trail says, once, that the site was built again because Plantoir had been updated (#748 part 2)"
else
  fail "the trail has $((TC_UPDATED_AFTER - TC_UPDATED_BEFORE)) 'Plantoir had been updated' lines for that deploy, not 1 (#748 part 2)"
fi
docker rmi "$TC_OLD_IMAGE" >/dev/null 2>&1 || true

# A workspace that does not name its toolchain (#748 part 3): made here by a
# copy of preview.sh with the PLANTOIR_TOOLCHAIN_ID line taken out, as a
# hand-made workspace or an older verify.sh made one. Every site it builds is
# stamped with something else, so before part 3 every deploy built again.
# The copy sits beside preview.sh because a launcher works in its own folder.
echo "🔁 A workspace that does not name its toolchain is made again once (#748 part 3)…"
TC_NAMELESS="./.verify-preview-without-the-toolchain-name.sh"
grep -vF -- '-e "PLANTOIR_TOOLCHAIN_ID=$IMAGE" \' preview.sh > "$TC_NAMELESS"
claim_container "$CONTAINER_NAME"
if bash "$TC_NAMELESS" EXC2O 1 --build-only --non-interactive --image "$DEV_TEST_IMAGE" \
     >/tmp/verify_nameless_workspace_build.log 2>&1 \
   && ! docker inspect -f '{{range .Config.Env}}{{println .}}{{end}}' "$CONTAINER_NAME" | grep -q '^PLANTOIR_TOOLCHAIN_ID='; then
  pass "a workspace made without the toolchain's name built the site (#748 part 3)"
else
  fail "could not make a workspace without the toolchain's name (#748 part 3)"
  tail -20 /tmp/verify_nameless_workspace_build.log
fi
rm -f "$TC_NAMELESS"
./deploy.sh EXC2O 1 --to-folder "$TC_OUT" --non-interactive --image "$DEV_TEST_IMAGE" \
  >/tmp/verify_nameless_deploy.log 2>&1 || true
if grep -q "PLANTOIR_FOLDER_SET_UP_AGAIN: toolchainId EXC2O/1" /tmp/verify_nameless_deploy.log \
   && docker inspect -f '{{range .Config.Env}}{{println .}}{{end}}' "$CONTAINER_NAME" | grep -Fxq "PLANTOIR_TOOLCHAIN_ID=$DEV_TEST_IMAGE"; then
  pass "the next deploy made that workspace again, naming the toolchain (#748 part 3)"
else
  fail "the next deploy did not make the nameless workspace again (#748 part 3)"
  tail -20 /tmp/verify_nameless_deploy.log
fi

# A deploy reuses the last build only when nothing has changed (#768, #741).
# Deployed twice with nothing changed, the second must not build: this is the
# end-to-end proof that counting the course folder and its folders (the plan
# review's H1) does not make every deploy build, which it would if a build or
# a deploy wrote anything that is not hidden into the course. Then a page is
# added, and then deleted (#741): each deploy builds once and says why.
echo "🔁 A deploy reuses the last build only when nothing has changed (#768)…"
TC_BEFORE_NS="$(tc_started_ns)"
TC_BEFORE_FILES="$(tc_deployed)"
./deploy.sh EXC2O 1 --to-folder "$TC_OUT" --non-interactive --image "$DEV_TEST_IMAGE" \
  >/tmp/verify_reuse_deploy.log 2>&1 || true
if ! grep -q "🔁" /tmp/verify_reuse_deploy.log && [[ "$(tc_started_ns)" == "$TC_BEFORE_NS" ]] \
   && [[ "$(tc_deployed)" == "$TC_BEFORE_FILES" ]] && [[ "$TC_BEFORE_NS" != "none" ]]; then
  pass "a deploy with nothing changed since the last build reused it: no build, the same files (#768)"
else
  fail "a deploy with nothing changed built again or changed what was deployed (#768)"
  tail -20 /tmp/verify_reuse_deploy.log
fi
TC_PAGE="courses/EXC2O/Concepts/Verify Reuse 768.md"
TC_WORDS="verify-768-a-page-that-comes-and-goes"
TC_PAGES_LINE="EXC2O/1 · built the website again before deploying it — something in the course had changed since it was last built"
TC_PAGES_BEFORE="$(tc_trail_count "$TC_PAGES_LINE")"
printf -- '---\ntitle: Verify Reuse 768\npublishForSection1: true\n---\n\n%s\n' "$TC_WORDS" > "$TC_PAGE"
./deploy.sh EXC2O 1 --to-folder "$TC_OUT" --non-interactive --image "$DEV_TEST_IMAGE" \
  >/tmp/verify_reuse_added.log 2>&1 || true
if [[ "$(grep -c "Something in this course has changed since its site was last built" /tmp/verify_reuse_added.log)" == "1" ]] \
   && grep -rqF "$TC_WORDS" "$TC_OUT/section1" 2>/dev/null; then
  pass "a page added since the last build: the deploy built once, said why, and deployed the page (#768)"
else
  fail "a page added since the last build was not built and deployed (#768)"
  tail -20 /tmp/verify_reuse_added.log
fi
rm -f "$TC_PAGE"
./deploy.sh EXC2O 1 --to-folder "$TC_OUT" --non-interactive --image "$DEV_TEST_IMAGE" \
  >/tmp/verify_reuse_deleted.log 2>&1 || true
if grep -q "Something in this course has changed since its site was last built" /tmp/verify_reuse_deleted.log \
   && ! grep -rqF "$TC_WORDS" "$TC_OUT/section1" 2>/dev/null; then
  pass "a page deleted since the last build: the deploy built again and the page left the site (#741)"
else
  fail "a page deleted since the last build stayed on the deployed site (#741)"
  tail -20 /tmp/verify_reuse_deleted.log
fi
if [[ "$(( $(tc_trail_count "$TC_PAGES_LINE") - TC_PAGES_BEFORE ))" == "2" ]]; then
  pass "and the trail says, for each, that something in the course had changed (#768)"
else
  fail "the trail does not have one 'something in the course had changed' line for each of those deploys (#768)"
fi
./deploy.sh EXC2O 1 --to-folder "$TC_OUT" --non-interactive --image "$DEV_TEST_IMAGE" \
  >/tmp/verify_reuse_again.log 2>&1 || true
if ! grep -q "🔁" /tmp/verify_reuse_again.log; then
  pass "and the deploy after that reused the build (#768)"
else
  fail "the deploy after a build built again, so every deploy would (#768)"
  tail -20 /tmp/verify_reuse_again.log
fi
# #793: after deploys to a folder, the last of them reusing the build, the
# folder holds no map for the Coverage tab and names none, and the map beside
# the site is still the one its build made: about.json's buildId is the
# section's .build-id, and the page it names is there.
TC_MAP_OWNER="$(tr -d '[:space:]' < "$TC_SECTION/.build-id" 2>/dev/null || true)"
TC_MAP_ID="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1])).get("buildId",""))' "$TC_SECTION/.coverage-tab/about.json" 2>/dev/null || true)"
TC_MAP_PAGE="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1])).get("page") or "")' "$TC_SECTION/.coverage-tab/about.json" 2>/dev/null || true)"
if [[ -z "$(find "$TC_OUT" -name '.coverage-tab' 2>/dev/null)" ]] \
   && ! grep -rqF "plantoir-coverage" "$TC_OUT" 2>/dev/null \
   && [[ -n "$TC_MAP_OWNER" && "$TC_MAP_ID" == "$TC_MAP_OWNER" ]] \
   && [[ -n "$TC_MAP_PAGE" && -f "$TC_SECTION/.coverage-tab/$TC_MAP_PAGE" ]]; then
  pass "and the folder publish carries no map for the Coverage tab, while the map beside the reused build is still that build's (#793)"
else
  fail "a folder publish carries the Coverage tab's map, or after a reused build the map is not that build's (owner '${TC_MAP_OWNER:-none}', map '${TC_MAP_ID:-none}', page '${TC_MAP_PAGE:-none}') (#793)"
fi
rm -rf "$TC_OUT"
# END the old-workspace and reuse checks (#746, #748, #768)

RUNNING_IMAGE="$(docker inspect -f '{{.Config.Image}}' "$CONTAINER_NAME" 2>/dev/null || echo '(none)')"
if [[ "$RUNNING_IMAGE" == "$DEV_TEST_IMAGE" ]]; then
  pass "Container '$CONTAINER_NAME' is running from $DEV_TEST_IMAGE"
else
  fail "Container '$CONTAINER_NAME' is running from '$RUNNING_IMAGE', not $DEV_TEST_IMAGE"
fi

# The files step 2 onward run by name are written in tests_run_by_name_later
# so that the discovery in step 0.5 does not run them too (#1052). That list
# and what those steps named must agree: a run named later but not listed was
# also run by the discovery, and a file listed but never named later ran
# nowhere.
_named_later="$(sed -n '/^--discovery--$/,$p' "$_ran_by_name_list" | grep -v '^--discovery--$' | sort -u || true)"
_later_mismatch=""
for _later_name in $_named_later; do
  case " $tests_run_by_name_later " in
    *" $_later_name "*) ;;
    *) _later_mismatch="$_later_mismatch $_later_name (run by name after step 0.5 but not in tests_run_by_name_later)" ;;
  esac
done
for _later_name in $tests_run_by_name_later; do
  if ! grep -qxF "$_later_name" <<<"$_named_later"; then
    _later_mismatch="$_later_mismatch $_later_name (in tests_run_by_name_later but not run by name after step 0.5)"
  fi
done
if [ -z "$_later_mismatch" ]; then
  pass "tests_run_by_name_later matches the scripts/test_*.py files run by name after step 0.5 (#1052)"
else
  fail "tests_run_by_name_later does not match the files run by name after step 0.5 (#1052):$_later_mismatch"
fi

# The run got to its end, so this folder's own container stays, as the notes
# below say; only a run stopped before here removes it (#934).
keep_container "$CONTAINER_NAME"

# -------------------- Summary --------------------
echo ""
echo "==================== verify.sh summary ===================="
for line in "${RESULTS[@]}"; do echo "$line"; done
echo "==========================================================="
# A browser left by an earlier check of this checkout (#906) was named once,
# before the browser checks; it is named again here, where the last lines are
# read, whether the run passed or not.
case "${LEFTOVER_BROWSERS:-NONE:}" in
  NONE:*) ;;
  *) echo "⚠️  $LEFTOVER_BROWSERS" ;;
esac
if [[ "$FAILED" == "true" ]]; then
  echo "❌ Verification FAILED — see items above."
  exit 1
fi
# A SKIP checked nothing; the last lines say how many and which, so one can
# never scroll past under a green line (#597 implementation review M5).
SKIPPED_RESULTS=()
for line in "${RESULTS[@]}"; do
  [[ "$line" == "⏭️ "* ]] && SKIPPED_RESULTS+=("$line")
done
if (( ${#SKIPPED_RESULTS[@]} > 0 )); then
  echo "✅ All checks that ran passed, but ${#SKIPPED_RESULTS[@]} SKIPPED check(s) checked nothing:"
  for line in "${SKIPPED_RESULTS[@]}"; do echo "   $line"; done
  if [[ -n "$RENDERED_NOT_RUN" ]]; then
    echo "   ⚠️  The rendered check (#597) did NOT run in: $RENDERED_NOT_RUN. PLANTOIR_REQUIRE_ENGINES=chromium,webkit makes that a failure."
  fi
else
  echo "✅ All checks passed."
fi
echo ""
echo "ℹ️  Notes:"
echo "   • The '$CONTAINER_NAME' container was left running from $DEV_TEST_IMAGE"
echo "     so you can poke at it (e.g., ./preview.sh EXC2O 1 --image $DEV_TEST_IMAGE)."
echo "   • To return to the normal image, run:  docker rm -f $CONTAINER_NAME"
echo "     (the next ./setup.sh or ./preview.sh run recreates it automatically)."
echo "   • Colima was left exactly as it was found — never stopped by this script."

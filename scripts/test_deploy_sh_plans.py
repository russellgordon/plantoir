#!/usr/bin/env python3
"""
`deploy.sh <CODE> --plans …` (#709), the REAL launcher, with the Keychain,
Cloudflare and the website builder stubbed. Nothing is sent anywhere, nothing
is written to the teacher's Keychain, and no container is started.

What is proved:
  * plans mode goes to Cloudflare and nowhere else: it never reads the
    course's saved destinations (#668), and --to-folder and --target netlify
    are refused with the contract's sentences;
  * a plan flag without --plans is refused;
  * the username and password are asked for only by a protected share with
    none saved, are refused under --non-interactive, and their prompts name
    no other credential;
  * protection is sticky: a marker that last asked for it makes a share with
    no flag a protected one;
  * the username and password reach the website builder on stdin only:
    never in the arguments of any docker call;
  * the plans guard refuses while `deploy.sh C --plans` runs in this folder,
    and is not refused by `deploy.sh C 1`, nor the other way round.

The plan's own stubs are inserted at the markers named below; a marker that
moves fails the test rather than skipping it. Run with:

    python3 scripts/test_deploy_sh_plans.py
"""
import datetime as dt
import launcher_test_trail  # noqa: E402,F401  every launcher run here keeps its trail in a temp folder (#738)
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

from test_deploy_sh_questions import HAS_BASH, NOBODY, ON_A_MAC, REPOSITORY_ROOT  # noqa: E402
from test_deploy_sh_questions import no_request_was_made, the_network_refused  # noqa: E402
from test_preview_while_deploying import FAKE_PS_FOR_THE_REAL_LAUNCHER, PretendMac  # noqa: E402

SHARE = json.loads((REPOSITORY_ROOT / "contracts" / "shared-rules.json").read_text(encoding="utf-8"))["unitPlanning"]["share"]
PROMPTS = json.loads((REPOSITORY_ROOT / "contracts" / "app-rules.json").read_text(encoding="utf-8"))["credentialPrompts"]["cases"]

USERNAME = "colleague709"
PASSWORD = "Kettle-Sunflower 42"

CF_MARKER = "# -------------------- Cloudflare token and account ---------------------\n"
PLAN_MARKER = 'if [[ "$PLANS_MODE" == "true" ]]; then\n  if [[ -z "$PLAN_YEAR" ]]; then'
CONTAINER_START = "# ==================== Container runtime (Colima) ====================\n"
CONTAINER_END = 'if [[ "$PLANS_MODE" == "true" ]]; then\n  if [[ "$PLAN_STOP" == "true" ]]; then\n    echo "🚀 Stopping'

CF_STUBS = r'''
get_cf_token_keychain() { echo "fake-cloudflare-token-709"; }
token_check_answer() { echo accepted; }
discover_cf_account() { printf '%s' "0123456789abcdef0123456789abcdef"; }
set_cf_account_keychain() { :; }
delete_cf_account_keychain() { :; }
delete_cf_token_keychain() { :; }
'''

PLAN_STUBS = r'''
get_plan_credential_keychain() {
  if [[ -f "$STUB/plan_item_${COURSE_CODE}" ]]; then cat "$STUB/plan_item_${COURSE_CODE}";
  elif [[ -f "$STUB/plan_item" ]]; then cat "$STUB/plan_item"; fi
}
set_plan_credential_keychain() { [[ -z "${KEYCHAIN_REFUSES:-}" ]] || return 1; printf '%s' "$1" > "$STUB/plan_item_set"; }
delete_plan_credential_keychain() { : > "$STUB/plan_item_deleted"; }
'''

DOCKER_STUB = r'''
CONTAINER_NAME="teaching-quartz-test"
docker() {
  printf 'ARGS %s\n' "$*" >> "$STUB/docker.log"
  case "$*" in
    *"mktemp -d /tmp/plan_cred."*)
      # As the website builder does it: a fresh private folder per share.
      local folder
      folder="$(mktemp -d "$STUB/plan_cred.XXXXXX")"
      cat > "$folder/cred"
      cat "$folder/cred" >> "$STUB/docker.stdin"; printf '\n--\n' >> "$STUB/docker.stdin"
      printf %s "$folder/cred"
      return 0 ;;
    *"mktemp -d /tmp/deploy_pat."*)
      # The token's own hand-off (#835 F1): a private file whose NAME comes
      # back, the shape deploy.sh's TOKEN HAND-OFF BLOCK checks for.
      cat >> "$STUB/docker.stdin"; printf '\n--\n' >> "$STUB/docker.stdin"
      printf %s "/tmp/deploy_pat.stubbed/pat"
      return 0 ;;
  esac
  case " $* " in
    *" -i "*) cat >> "$STUB/docker.stdin"; printf '\n--\n' >> "$STUB/docker.stdin" ;;
  esac
  case "$*" in
    # SHARE_RC fails only the share itself, after every step before it.
    *"share_plan.py"*)
      # SHARE_WRITES: the marker this share leaves; SHARE_DUE: one still to
      # be put back (#992).
      if [[ -n "${SHARE_WRITES:-}" ]]; then printf '%s' "$SHARE_WRITES" > "$PLAN_MARKER_HOST"; fi
      if [[ -n "${SHARE_DUE:-}" ]]; then printf '%s' '{"phase": "sending"}' > "${PLAN_MARKER_HOST%.json}.before"; fi
      # What share_plan.py leaves of a note (#1153): a record of its own.
      if [[ "$*" == *"--new-password-waiting"* ]]; then
        if [[ -f "$STUB/plan_item_set" ]]; then : > "$STUB/saved_before_the_note"; fi
        if [[ -n "${NOTE_LEAVES:-}" ]]; then
          printf '%s' '{"phase": "asking"}' > "${PLAN_MARKER_HOST%.json}.before"
          if [[ "$NOTE_LEAVES" == "kept" ]]; then printf earlier > "${PLAN_MARKER_HOST%.json}.before-kept"; fi
        fi
        echo "PLANTOIR_PLAN_PASSWORD_SAVED: SNC2D 2026 waiting"
      fi
      return "${SHARE_RC:-${DOCKER_RC:-0}}" ;;
  esac
  return "${DOCKER_RC:-0}"
}
'''


def the_school_year() -> int:
    today = dt.date.today()
    return today.year if today.month >= 8 else today.year - 1


def stubbed_launcher(folder: Path) -> None:
    text = (REPOSITORY_ROOT / "deploy.sh").read_text(encoding="utf-8")
    for marker in (CF_MARKER, PLAN_MARKER, CONTAINER_START, CONTAINER_END):
        if text.count(marker) != 1:
            raise AssertionError(f"deploy.sh no longer carries {marker!r} once")
    text = text.replace(CF_MARKER, CF_STUBS + CF_MARKER)
    text = text.replace(PLAN_MARKER, PLAN_STUBS + PLAN_MARKER)
    start = text.index(CONTAINER_START)
    end = text.index(CONTAINER_END)
    text = text[:start] + DOCKER_STUB + text[end:]
    (folder / "deploy.sh").write_text(text, encoding="utf-8")


def a_folder(tmp: str, config: dict | None = None) -> Path:
    folder = Path(tmp)
    stubbed_launcher(folder)
    course = folder / "courses" / "SNC2D"
    (course / ".internal" / "planning").mkdir(parents=True)
    (course / "course_config.json").write_text(json.dumps(config or {"course_code": "SNC2D"}), encoding="utf-8")
    (folder / "stub").mkdir()
    return folder


def run(folder: Path, arguments: list, answer: str = "", extra_env: dict | None = None):
    environment = the_network_refused(folder, dict(os.environ, USER=NOBODY, STUB=str(folder / "stub")))
    environment.update(extra_env or {})
    done = subprocess.run(["bash", str(folder / "deploy.sh"), "SNC2D", "--plans", "--image", "unused:tag"] + arguments,
                          capture_output=True, timeout=180, cwd=str(folder), input=answer.encode("utf-8"),
                          env=environment)
    no_request_was_made(folder)
    return done.returncode, done.stdout.decode("utf-8", "replace") + done.stderr.decode("utf-8", "replace")


def docker_args(folder: Path) -> str:
    log = folder / "stub" / "docker.log"
    return log.read_text(encoding="utf-8") if log.exists() else ""


def docker_stdin(folder: Path) -> str:
    log = folder / "stub" / "docker.stdin"
    return log.read_text(encoding="utf-8") if log.exists() else ""


@unittest.skipUnless(HAS_BASH and ON_A_MAC, "deploy.sh's credential path runs on a Mac")
class PlansModeTests(unittest.TestCase):

    def test_plans_go_to_cloudflare_and_never_read_the_saved_destinations(self):
        config = {"course_code": "SNC2D", "deploy_target": "local_folder", "deploy_folder_path": "/tmp/x",
                  "additional_deploy_targets": [{"type": "netlify"}]}
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp, config)
            status, out = run(folder, [])
            self.assertEqual(status, 0, out)
            self.assertNotIn("🎯", out)
            self.assertNotIn("Netlify token", out)
            self.assertIn("share_plan.py", docker_args(folder))
            self.assertNotIn("deploy.py", docker_args(folder))

    def test_to_a_folder_and_netlify_are_refused_with_the_contracts_sentences(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            status, out = run(folder, ["--to-folder", "out"])
            self.assertEqual(status, 1)
            self.assertIn("❌ " + SHARE["refusals"]["notToAFolder"], out)
            status, out = run(folder, ["--target", "netlify"])
            self.assertEqual(status, 1)
            self.assertIn("❌ " + SHARE["refusals"]["netlifyNever"], out)
            self.assertEqual(docker_args(folder), "")
            status, out = run(folder, ["--target", "cloudflare"])
            self.assertEqual(status, 0, out)

    def test_a_plan_flag_without_plans_is_refused(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            for flag in ("--protect", "--remove-password", "--change-password", "--password-only", "--include-answer-keys", "--send-answer-keys-openly", "--stop-sharing"):
                with self.subTest(flag=flag):
                    done = subprocess.run(["bash", str(folder / "deploy.sh"), "SNC2D", "1", flag, "--image", "x"],
                                          capture_output=True, text=True, cwd=str(folder), timeout=60,
                                          env=the_network_refused(folder, dict(os.environ, USER=NOBODY, STUB=str(folder / "stub"))))
                    no_request_was_made(folder)
                    self.assertEqual(done.returncode, 1)
                    self.assertIn(f"❌ {flag} is for sharing unit plans: use it with --plans.", done.stdout)

    def test_protect_and_remove_password_together_are_refused(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            status, out = run(folder, ["--protect", "--remove-password"])
            self.assertEqual(status, 1)
            self.assertEqual(docker_args(folder), "")

    def test_an_open_share_asks_for_no_password(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            status, out = run(folder, ["--non-interactive"])
            self.assertEqual(status, 0, out)
            self.assertNotIn("username", out.lower())
            self.assertNotIn("--protect", docker_args(folder))
            self.assertIn(f"--year {the_school_year()}", docker_args(folder))
            self.assertNotIn("plan_cred", docker_args(folder))
            self.assertNotIn("--credential-file", docker_args(folder))

    def test_a_protected_share_with_nothing_saved_refuses_under_non_interactive(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            status, out = run(folder, ["--protect", "--non-interactive"])
            self.assertEqual(status, 3, out)
            self.assertIn("Choose a username for these unit plans", out)
            self.assertEqual(docker_args(folder), "")

    def test_the_two_questions_save_the_answer_and_hand_it_over_on_stdin_only(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            answer = "bad name!\n" + USERNAME + "\nshort\n" + PASSWORD + "\n"
            status, out = run(folder, ["--protect"], answer)
            self.assertEqual(status, 0, out)
            self.assertEqual((folder / "stub" / "plan_item_set").read_text(), f"{USERNAME}:{PASSWORD}")
            arguments = docker_args(folder)
            self.assertNotIn(PASSWORD, arguments)
            self.assertNotIn(USERNAME, arguments)
            self.assertIn("mktemp -d /tmp/plan_cred.", arguments)
            self.assertRegex(arguments, r"--credential-file \S+/plan_cred\.[A-Za-z0-9]+/cred")
            self.assertIn("--protect", arguments)
            self.assertIn(f"{USERNAME}:{PASSWORD}\n--", docker_stdin(folder))
            self.assertNotIn(PASSWORD, out)

    def test_two_courses_shared_at_once_each_hand_over_their_own_file(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            other = folder / "courses" / "ICS3U"
            (other / ".internal" / "planning").mkdir(parents=True)
            (other / "course_config.json").write_text('{"course_code": "ICS3U"}', encoding="utf-8")
            (folder / "stub" / "plan_item_SNC2D").write_text("snc:Password-for-SNC2D")
            (folder / "stub" / "plan_item_ICS3U").write_text("ics:Password-for-ICS3U")
            environment = the_network_refused(folder, dict(os.environ, USER=NOBODY, STUB=str(folder / "stub")))
            runs = []
            for course in ("SNC2D", "ICS3U"):
                runs.append(subprocess.Popen(
                    ["bash", str(folder / "deploy.sh"), course, "--plans", "--image", "unused:tag",
                     "--protect", "--non-interactive"],
                    cwd=str(folder), env=environment, stdin=subprocess.DEVNULL,
                    stdout=subprocess.PIPE, stderr=subprocess.STDOUT))
            for run in runs:
                out = run.communicate(timeout=180)[0].decode("utf-8", "replace")
                self.assertEqual(run.returncode, 0, out)
            no_request_was_made(folder)
            files = []
            for line in docker_args(folder).splitlines():
                if "share_plan.py" in line:
                    files.append(line.split("--credential-file ")[1].split(" ")[0])
            self.assertEqual(len(files), 2)
            self.assertNotEqual(files[0], files[1])
            contents = set()
            for name in files:
                contents.add(Path(name).read_text())
            self.assertEqual(contents, {"snc:Password-for-SNC2D", "ics:Password-for-ICS3U"})
            self.assertEqual(oct(Path(files[0]).parent.stat().st_mode & 0o777), oct(0o700))

    def test_a_password_with_spaces_at_its_ends_is_kept_as_typed(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            status, out = run(folder, ["--protect"], USERNAME + "\n  spaced password  \n")
            self.assertEqual(status, 0, out)
            self.assertEqual((folder / "stub" / "plan_item_set").read_text(), f"{USERNAME}:  spaced password  ")
            self.assertNotIn(USERNAME, out, "the username was echoed into the console")

    def test_a_saved_credential_is_used_without_asking(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            (folder / "stub" / "plan_item").write_text(f"{USERNAME}:{PASSWORD}")
            status, out = run(folder, ["--protect", "--non-interactive"])
            self.assertEqual(status, 0, out)
            self.assertIn(f"{USERNAME}:{PASSWORD}", docker_stdin(folder))
            self.assertFalse((folder / "stub" / "plan_item_set").exists())

    def test_change_password_asks_again_even_with_one_saved(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            (folder / "stub" / "plan_item").write_text("old:OldPassword1")
            status, out = run(folder, ["--protect", "--change-password"], f"{USERNAME}\n{PASSWORD}\n")
            self.assertEqual(status, 0, out)
            self.assertEqual((folder / "stub" / "plan_item_set").read_text(), f"{USERNAME}:{PASSWORD}")

    def test_password_only_saves_the_new_password_and_shares_nothing(self):
        """#833 changePasswordCases: Change Password saves, then the app offers Share Again."""
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            (folder / "stub" / "plan_item").write_text("old:OldPassword1")
            status, out = run(folder, ["--protect", "--change-password", "--password-only"], f"{USERNAME}\n{PASSWORD}\n")
            self.assertEqual(status, 0, out)
            self.assertEqual((folder / "stub" / "plan_item_set").read_text(), f"{USERNAME}:{PASSWORD}")
            self.assertIn("--new-password-waiting", docker_args(folder))
            self.assertNotIn("--credential-file", docker_args(folder))
            self.assertNotIn(PASSWORD, docker_stdin(folder))

    def test_a_new_password_is_saved_last_and_a_run_that_ends_before_saves_none(self):
        """#1153: until the year's marker says the password waits, nothing is
        in the Keychain, so a cancelled Change Password changes nothing."""
        for leaves in ("yes", "kept"):
            with self.subTest(leaves=leaves), tempfile.TemporaryDirectory() as tmp:
                folder = a_folder(tmp)
                markers = folder / "courses" / "SNC2D" / ".cloudflare_sites"
                markers.mkdir()
                flags = ["--protect", "--change-password", "--password-only", "--year", "2026"]
                answers = f"{USERNAME}\n{PASSWORD}\n"
                stub = folder / "stub"
                status, out = run(folder, flags, answers, extra_env={"SHARE_RC": "130"})
                self.assertNotEqual(status, 0, out)
                self.assertFalse((stub / "plan_item_set").exists(), "a cancelled run saved the password")
                self.assertNotIn("PLANTOIR_PLAN_PASSWORD_SAVED", out)
                self.assertIn("PLANTOIR_PLAN_STEP: SNC2D handedOver", out)

                status, out = run(folder, flags, answers, extra_env={"NOTE_LEAVES": leaves})
                self.assertEqual(status, 0, out)
                self.assertFalse((stub / "saved_before_the_note").exists())
                self.assertTrue((stub / "plan_item_set").exists())
                self.assertIn("PLANTOIR_PLAN_PASSWORD_SAVED: SNC2D 2026 waiting", out)
                before = markers / "plans-2026.before"
                if leaves == "kept":
                    self.assertEqual(before.read_text(), "earlier")
                else:
                    self.assertFalse(before.exists())
                self.assertFalse((markers / "plans-2026.before-kept").exists())

    def test_a_keychain_that_refuses_takes_the_note_back(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            status, out = run(folder, ["--protect", "--change-password", "--password-only"],
                              f"{USERNAME}\n{PASSWORD}\n", extra_env={"KEYCHAIN_REFUSES": "yes"})
            self.assertEqual(status, 1, out)
            self.assertIn("--new-password-not-saved", docker_args(folder))
            self.assertNotIn("PLANTOIR_PLAN_PASSWORD_SAVED", out)
            self.assertNotIn("Saved the username and password", out)

    def test_a_stop_finished_by_the_putting_back_deletes_the_saved_password(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            markers = folder / "courses" / "SNC2D" / ".cloudflare_sites"
            markers.mkdir()
            flags = ["--put-back", "--cancelled", "--year", "2026", "--non-interactive"]
            (markers / "plans-2026.before").write_text(json.dumps({"phase": "sending"}, indent=2))
            self.assertEqual(run(folder, flags)[0], 0)
            self.assertFalse((folder / "stub" / "plan_item_deleted").exists())
            (markers / "plans-2026.before").write_text(json.dumps({"phase": "stopping"}, indent=2))
            self.assertEqual(run(folder, flags)[0], 0)
            self.assertTrue((folder / "stub" / "plan_item_deleted").exists())

    def test_only_a_stop_and_a_change_password_say_they_are_handed_over(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            self.assertIn("SNC2D handedOver", run(folder, ["--stop-sharing", "--non-interactive"])[1])
            self.assertNotIn("handedOver", run(folder, ["--non-interactive"])[1])

    def test_password_only_goes_only_with_change_password(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            for flags in (["--password-only"], ["--protect", "--password-only"],
                          ["--change-password", "--password-only", "--include-answer-keys"]):
                with self.subTest(flags=flags):
                    status, out = run(folder, flags)
                    self.assertEqual(status, 1, out)
                    self.assertIn("--password-only goes with --change-password", out)

    def test_protection_is_sticky_through_the_years_marker(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            markers = folder / "courses" / "SNC2D" / ".cloudflare_sites"
            markers.mkdir()
            (markers / f"plans-{the_school_year()}.json").write_text(
                json.dumps({"name": "x", "asked": "protected", "protected": True}, indent=2))
            (folder / "stub" / "plan_item").write_text(f"{USERNAME}:{PASSWORD}")
            status, out = run(folder, ["--non-interactive"])
            self.assertEqual(status, 0, out)
            self.assertIn("--protect", docker_args(folder))
            status, out = run(folder, ["--remove-password", "--non-interactive"])
            self.assertEqual(status, 0, out)
            self.assertTrue((folder / "stub" / "plan_item_deleted").exists())

    def test_remove_password_keeps_the_keychain_item_when_the_share_fails(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            status, out = run(folder, ["--remove-password", "--non-interactive"], extra_env={"DOCKER_RC": "1"})
            self.assertEqual(status, 1, out)
            self.assertFalse((folder / "stub" / "plan_item_deleted").exists())

    def test_stop_sharing_deletes_the_item_only_when_no_year_is_left(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            markers = folder / "courses" / "SNC2D" / ".cloudflare_sites"
            markers.mkdir()
            (markers / "plans-2025.json").write_text(json.dumps({"name": "x", "address": "https://x.pages.dev/"}, indent=2))
            status, out = run(folder, ["--stop-sharing", "--year", "2026", "--non-interactive"])
            self.assertEqual(status, 0, out)
            self.assertIn("--stop", docker_args(folder))
            self.assertFalse((folder / "stub" / "plan_item_deleted").exists())
            (markers / "plans-2025.json").unlink()
            (markers / "plans-2024.previous-20260901T120000Z.json").write_text("{}")
            status, out = run(folder, ["--stop-sharing", "--year", "2025", "--non-interactive"])
            self.assertEqual(status, 0, out)
            self.assertTrue((folder / "stub" / "plan_item_deleted").exists())

    def test_a_marker_holding_only_the_choices_is_no_year_still_shared(self):
        """#833 review L3: the app's choices alone name no site."""
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            markers = folder / "courses" / "SNC2D" / ".cloudflare_sites"
            markers.mkdir()
            (markers / "plans-2027.json").write_text(json.dumps({"documents": {"u/pdfs/A.pdf": "notShared"}}, indent=2))
            status, out = run(folder, ["--stop-sharing", "--year", "2026", "--non-interactive"])
            self.assertEqual(status, 0, out)
            self.assertTrue((folder / "stub" / "plan_item_deleted").exists())

    def test_a_first_protected_share_that_fails_keeps_no_password(self):
        """#833 review L3: a password asked for a share that never happened."""
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            for failing in ({"DOCKER_RC": "1"}, {"SHARE_RC": "1"}):
                with self.subTest(failing=failing):
                    status, out = run(folder, ["--protect"], f"{USERNAME}\n{PASSWORD}\n", extra_env=failing)
                    self.assertEqual(status, 1, out)
                    self.assertFalse((folder / "stub" / "plan_item_set").exists(), "a password nothing uses was kept")

    def test_a_share_that_reached_an_address_keeps_the_password_it_used(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            markers = folder / "courses" / "SNC2D" / ".cloudflare_sites"
            markers.mkdir()
            before = json.dumps({"name": "x", "address": "https://x.pages.dev/", "state": "shared"}, indent=2)
            after = json.dumps({"name": "x", "address": "https://x.pages.dev/", "state": "sending"}, indent=2)
            marker = markers / f"plans-{the_school_year()}.json"
            saved = folder / "stub" / "plan_item_set"
            # Put back (#992): the address asks for the password before.
            for leaves in ({}, {"SHARE_WRITES": before}, {"SHARE_WRITES": after, "SHARE_DUE": "yes"}):
                marker.write_text(before)
                status, out = run(folder, ["--protect", "--change-password"], f"{USERNAME}\n{PASSWORD}\n",
                                  extra_env=dict(leaves, SHARE_RC="1"))
                self.assertEqual(status, 1, out)
                self.assertFalse(saved.exists(), leaves)
            (markers / f"plans-{the_school_year()}.before").unlink()
            marker.write_text(before)
            status, out = run(folder, ["--protect", "--change-password"], f"{USERNAME}\n{PASSWORD}\n",
                              extra_env={"SHARE_RC": "1", "SHARE_WRITES": after})
            self.assertEqual(status, 1, out)
            self.assertEqual(saved.read_text(), f"{USERNAME}:{PASSWORD}")

    def test_put_back_asks_nothing_and_hands_over_its_flags(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            markers = folder / "courses" / "SNC2D" / ".cloudflare_sites"
            markers.mkdir()
            # The stopped share asked for a password, and none is saved.
            (markers / "plans-2026.json").write_text(json.dumps(
                {"name": "x", "address": "https://x.pages.dev/", "asked": "protected", "protected": True}, indent=2))
            status, out = run(folder, ["--put-back", "--cancelled", "--do-not-wait", "--year", "2026", "--non-interactive"])
            self.assertEqual(status, 0, out)
            arguments = docker_args(folder)
            self.assertIn("--year 2026 --put-back --cancelled --do-not-wait --non-interactive", arguments)
            self.assertNotIn("plan_cred", arguments)
            self.assertNotIn("Sharing SNC2D", out)
            self.assertFalse((folder / "stub" / "plan_item_deleted").exists())
            for flags in (["--put-back", "--protect"], ["--put-back", "--stop-sharing"], ["--cancelled"], ["--do-not-wait"]):
                self.assertEqual(run(folder, flags)[0], 1, flags)

    def test_a_failed_share_keeps_a_password_saved_before_it(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            (folder / "stub" / "plan_item").write_text(f"{USERNAME}:{PASSWORD}")
            status, out = run(folder, ["--protect", "--non-interactive"], extra_env={"DOCKER_RC": "1"})
            self.assertEqual(status, 1, out)
            self.assertFalse((folder / "stub" / "plan_item_deleted").exists())

    def test_send_answer_keys_openly_reaches_share_plan_and_only_with_a_share(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            status, out = run(folder, ["--send-answer-keys-openly", "--non-interactive"])
            self.assertEqual(status, 0, out)
            self.assertIn("--send-answer-keys-openly", docker_args(folder))
            status, out = run(folder, ["--stop-sharing", "--send-answer-keys-openly"])
            self.assertEqual(status, 1, out)
            self.assertIn("--send-answer-keys-openly goes with a share", out)

    def test_a_stop_that_cannot_be_confirmed_keeps_the_saved_password(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            status, out = run(folder, ["--stop-sharing", "--year", "2026", "--non-interactive"],
                              extra_env={"DOCKER_RC": "1"})
            self.assertEqual(status, 1, out)
            self.assertFalse((folder / "stub" / "plan_item_deleted").exists())

    def test_include_answer_keys_reaches_share_plan(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            status, out = run(folder, ["--include-answer-keys", "--non-interactive"])
            self.assertEqual(status, 0, out)
            self.assertIn("--include-answer-keys", docker_args(folder))

    def test_a_bad_year_is_refused(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = a_folder(tmp)
            status, out = run(folder, ["--year", "26"])
            self.assertEqual(status, 1)


class PromptWordsTests(unittest.TestCase):

    def plan_prompts(self) -> list:
        text = (REPOSITORY_ROOT / "deploy.sh").read_text(encoding="utf-8")
        start = text.index("ask_for_the_plan_credential() {")
        body = text[start:text.index("\n}\n", start)]
        import re
        return re.findall(r'read -rs?p "([^"]+)"', body)

    def test_the_prompts_name_no_other_credential(self):
        prompts = self.plan_prompts()
        self.assertEqual(len(prompts), 4)
        for prompt in prompts:
            for word in ("netlify", "cloudflare", "token", "last name", "website name", "account id"):
                self.assertNotIn(word, prompt.lower())

    def test_every_prompt_is_a_credential_prompt_case(self):
        listed = set()
        for case in PROMPTS:
            listed.add(case["prompt"].strip())
        for prompt in self.plan_prompts():
            self.assertIn(prompt.strip(), listed)


@unittest.skipUnless(HAS_BASH and sys.platform == "darwin" and Path("/bin/ps").exists(),
                     "needs a Mac: the pretend ps walks the real table with /bin/ps -o")
class PlansGuardTests(unittest.TestCase):
    """The real deploy.sh from its first line to just after a guard's call."""

    PLANS_CALL = 'refuse_while_these_plans_share "$COURSE_CODE"\nfi\n'
    SECTION_CALL = 'refuse_while_this_section_deploys "$COURSE_CODE" "$SECTION_NUM" deploy\nfi\n'

    def run_prefix(self, call: str, arguments: list, running: str):
        text = (REPOSITORY_ROOT / "deploy.sh").read_text(encoding="utf-8")
        self.assertEqual(text.count(call), 1)
        prefix = text[:text.index(call) + len(call)] + "echo REACHED\nexit 0\n"
        with tempfile.TemporaryDirectory() as tmp:
            mac = PretendMac(Path(tmp))
            (mac.bin / "ps").write_text(FAKE_PS_FOR_THE_REAL_LAUNCHER, encoding="utf-8")
            (mac.here / "deploy.sh").write_text(prefix, encoding="utf-8")
            (mac.here / "courses" / "SNC2D").mkdir(parents=True)
            (mac.here / "courses" / "SNC2D" / "course_config.json").write_text('{"deploy_target": "cloudflare_pages"}')
            mac.lay_out({"processes": [[801, 1, running]], "cwd": {"801": "here"}})
            environment = {"HOME": str(mac.home), "FAKE": str(mac.fake), "PATH": f"{mac.bin}:/usr/bin:/bin",
                           "PLANTOIR_TRAIL_DIR": str(mac.scratch / "trail")}
            return subprocess.run(["/bin/bash", "./deploy.sh"] + arguments, cwd=mac.here, env=environment,
                                  capture_output=True, text=True, timeout=60)

    def test_a_share_refuses_while_the_plans_are_being_shared(self):
        done = self.run_prefix(self.PLANS_CALL, ["SNC2D", "--plans"], "/bin/bash ./deploy.sh SNC2D --plans --protect")
        self.assertEqual(done.returncode, 1, done.stdout + done.stderr)
        self.assertIn("❌ " + SHARE["refusals"]["stillSharing"], done.stdout)
        self.assertNotIn("REACHED", done.stdout)

    def test_a_share_is_not_refused_by_a_sections_deploy(self):
        done = self.run_prefix(self.PLANS_CALL, ["SNC2D", "--plans"], "/bin/bash ./deploy.sh SNC2D 1")
        self.assertEqual(done.returncode, 0, done.stdout + done.stderr)
        self.assertIn("REACHED", done.stdout)

    def test_a_sections_deploy_is_not_refused_by_a_share(self):
        done = self.run_prefix(self.SECTION_CALL, ["SNC2D", "1"], "/bin/bash ./deploy.sh SNC2D --plans")
        self.assertEqual(done.returncode, 0, done.stdout + done.stderr)
        self.assertIn("REACHED", done.stdout)

    def test_a_share_runs_the_section_guard_with_no_place(self):
        done = self.run_prefix(self.SECTION_CALL, ["SNC2D", "--plans"], "/bin/bash ./deploy.sh SNC2D 1")
        self.assertEqual(done.returncode, 0, done.stdout + done.stderr)
        self.assertIn("REACHED", done.stdout)


if __name__ == "__main__":
    unittest.main(verbosity=1)

#!/usr/bin/env python3
"""
verify-deploy.sh's Stop Sharing leg (#1087), the REAL functions cut from it by
their markers, against a stand-in launcher and a stand-in Cloudflare. Nothing
is sent anywhere.

A stop that cannot see every address closed says "unconfirmed", keeps the
year's marker and is finished by Try Again. The leg used to call every such
stop a failure and, two lines on, to pass "said stopped only once the address
had stopped answering" though stopped was never said (2026-12-24).

The same leg's header checks (#1173) are held here too, against a stand-in curl,
and so are the facts that are not in a header and may come a moment late
(LateFactTests), cut by their own markers.

    python3 scripts/test_verify_deploy_stop.py
"""
import json
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

import launcher_test_trail  # noqa: F401  every launcher run here keeps its trail in a temp folder (#738)

sys.dont_write_bytecode = True

import launcher_test_trail  # noqa: E402,F401

REPOSITORY = Path(__file__).resolve().parent.parent

MAIN = "https://plans.example/"
COPY = "https://copy.plans.example/"
LISTED = '{"result": [{"url": "https://copy.plans.example"}]}'

HARNESS = r'''
set -u
WORK="$1"; PLANS_MARKER="$WORK/marker.json"; PLANS_URL="@MAIN@"; PLANS_NAME=plans
MEASURED=()
ok() { echo "OK $1"; }
no() { echo "NO $1"; }
sleep() { command sleep 0.05; }
plans_api() { cat "$WORK/listed"; }
# What each address answers now is a file the stand-in launcher writes. Once
# it has said stopped, $WORK/later-main and later-copy hold one answer a look,
# in order, and then the file's again.
plan_status() {
  local which=copy next; [ "$1" = "$PLANS_URL" ] && which=main
  if [ -e "$WORK/stopped" ] && [ -s "$WORK/later-$which" ]; then
    next=$(head -n 1 "$WORK/later-$which"); tail -n +2 "$WORK/later-$which" >"$WORK/rest"; mv "$WORK/rest" "$WORK/later-$which"
    printf '%s' "$next"
  else cat "$WORK/$which"; fi
}
plans_share() {  # one line of $WORK/stops per press: exit, word, main, copy, stillOpen
  local press code word main copy open
  press=$(cat "$WORK/press"); echo $((press+1)) >"$WORK/press"
  read -r code word main copy open <<<"$(sed -n "${press}p" "$WORK/stops")"
  printf '%s' "$main" >"$WORK/main"; printf '%s' "$copy" >"$WORK/copy"
  command sleep 0.4
  echo "PLANTOIR_PLAN_STOPPED: ICS3U 2099 $PLANS_URL $word" >"$1"
  if [ "$code" = 0 ]; then : >"$WORK/stopped"; [ -e "$WORK/keeps-marker" ] || rm "$PLANS_MARKER"
  elif [ -e "$WORK/marker-after" ]; then cat "$WORK/marker-after" >"$PLANS_MARKER"
  elif [ "$open" = none ]; then echo '{"state": "stopping"}' >"$PLANS_MARKER"
  else echo "{\"state\": \"stopping\", \"stillOpen\": [\"$open\"]}" >"$PLANS_MARKER"; fi
  return "$code"
}
'''.replace("@MAIN@", MAIN)


@unittest.skipUnless(shutil.which("bash") and sys.platform != "win32", "needs bash")
class StopLegTests(unittest.TestCase):

    def run_leg(self, *stops, copy_before="200", listed=LISTED, **files):
        source = (REPOSITORY / "verify-deploy.sh").read_text(encoding="utf-8")
        found = re.search(r"^# BEGIN plans_stop_leg$.*?^# END plans_stop_leg$", source, re.S | re.M)
        self.assertIsNotNone(found, "the leg's markers moved")
        with tempfile.TemporaryDirectory() as folder:
            work = Path(folder)
            (work / "stops").write_text("\n".join(stops) + "\n")
            (work / "press").write_text("1")
            (work / "main").write_text("200")
            (work / "copy").write_text(copy_before)
            (work / "listed").write_text(listed)
            for name, text in files.items():
                (work / name.replace("_", "-")).write_text(text)
            (work / "marker.json").write_text(json.dumps({"state": "shared"}))
            script = HARNESS + found.group(0) + '\nplans_stop_leg\nprintf "MEASURED %s\\n" "${MEASURED[@]}"\n'
            done = subprocess.run(["bash", "-c", script, "leg", folder], capture_output=True, text=True, timeout=60)
            self.assertEqual(done.stderr, "")
            return done.stdout

    def test_a_stop_that_closes_at_once_passes(self):
        text = self.run_leg("0 deleted 522 404 none")
        self.assertNotIn("NO ", text)
        self.assertIn("OK Stop Sharing removed the year's marker", text)
        self.assertIn("Try Agains needed: 0", text)

    def test_an_unconfirmed_stop_that_was_true_passes_once_try_again_confirms_it(self):
        text = self.run_leg(f"1 unconfirmed 522 200 {COPY}", "0 alreadyGone 522 522 none")
        self.assertNotIn("NO ", text)
        self.assertIn(f"they were: {COPY}", text)
        self.assertNotIn("OK Stop Sharing said stopped", text, "it never said stopped")
        self.assertIn("Try Agains needed: 1", text)
        self.assertRegex(text, rf"MEASURED Stop Sharing, .*{re.escape(COPY)} last answered with the plans")

    def test_still_opens_is_wrong_when_the_check_saw_the_address_closed(self):
        text = self.run_leg(f"1 unconfirmed 522 522 {COPY}", copy_before="522")
        self.assertIn(f"NO Stop Sharing said {COPY} still opens", text)

    def test_could_not_check_is_a_failure_here(self):
        self.assertIn("NO Stop Sharing could not check", self.run_leg("1 unconfirmed 522 522 none"))

    def test_plans_that_never_close_fail(self):
        still = f"1 unconfirmed 522 200 {COPY}"
        self.assertIn("NO the plans were still open after Stop Sharing and 3 Try Agains",
                      self.run_leg(still, still, still, still))

    def test_a_refused_stop_fails(self):
        self.assertIn("NO Stop Sharing failed", self.run_leg("1 failed 200 200 none"))

    def test_stopped_while_a_copy_still_opens_fails(self):
        text = self.run_leg("0 deleted 522 200 none")
        self.assertIn(f"NO Stop Sharing said stopped while an address still answered with the plans: {COPY} (200)", text)

    def test_an_address_that_opens_again_after_stopped_fails(self):
        # Seen in the real run: the main address gave the plans again at 18 s
        # and 33 s, one look each. 200 without a password, 401 with one.
        for which, address in (("later_main", MAIN), ("later_copy", COPY)):
            for answer in ("200", "401"):
                with self.subTest(which=which, answer=answer):
                    text = self.run_leg("0 deleted 530 404 none", **{which: "530\n" * 20 + answer + "\n"})
                    self.assertRegex(text, rf"NO Stop Sharing said stopped and {re.escape(address)} answered with the plans again")
                    self.assertNotIn("OK Stop Sharing ended with every address closed", text)

    def test_addresses_that_stay_closed_after_stopped_are_watched_and_pass(self):
        text = self.run_leg("0 deleted 530 404 none", later_main="530\n" * 20 + "522\n")
        self.assertNotIn("NO ", text)
        self.assertIn("OK every address stayed closed for 60 s after Stop Sharing said stopped", text)

    def test_an_unconfirmed_stop_that_does_not_keep_the_marker_as_stopping_fails(self):
        text = self.run_leg(f"1 unconfirmed 522 200 {COPY}",
                            marker_after=json.dumps({"state": "shared", "stillOpen": [COPY]}))
        self.assertIn("NO Stop Sharing could not confirm the stop and did not keep the year's marker as stopping", text)

    def test_stopped_with_the_marker_left_behind_fails(self):
        text = self.run_leg("0 deleted 522 404 none", keeps_marker="")
        self.assertIn("NO Stop Sharing said stopped and left the year's marker", text)

    def test_no_copy_listed_fails(self):
        text = self.run_leg("0 deleted 522 404 none", listed='{"result": []}')
        self.assertIn("NO Cloudflare listed no copy of the plans", text)


# One line of $WORK/main or $WORK/missing per look: the status, the share's id
# and the X-Robots-Tag ("-" for none). The last line goes on being the answer.
HEADER_HARNESS = r'''
set -u
WORK="$1"; PLANS_URL="@MAIN@"; PLANS_SEEN=""; PLANS_SHARE_OPEN=0ld1d
MEASURED=()
ok() { echo "OK $1"; }
no() { echo "NO $1"; }
sleep() { :; }
curl() {
  local url which=main status share robots
  for url in "$@"; do :; done
  [ "$url" = "$PLANS_URL" ] || which=missing
  read -r status share robots <"$WORK/$which"
  if [ "$(wc -l <"$WORK/$which")" -gt 1 ]; then tail -n +2 "$WORK/$which" >"$WORK/rest"; mv "$WORK/rest" "$WORK/$which"; fi
  [ "$status" = 000 ] && return 28
  printf 'HTTP/2 %s \r\n' "$status"
  [ "$share" = - ] || printf 'X-Plantoir-Share: %s\r\n' "$share"
  [ "$robots" = - ] || printf 'x-robots-tag: %s\r\n' "$robots"
  printf '\r\n'
}
'''.replace("@MAIN@", MAIN)

ROBOTS = "noindex, nofollow"


@unittest.skipUnless(shutil.which("bash") and sys.platform != "win32", "needs bash")
class HeaderChecksTests(unittest.TestCase):
    """The leg's own calls, run as they are written in the script."""

    def look(self, label, main, missing=("404 abc " + ROBOTS,)):
        source = (REPOSITORY / "verify-deploy.sh").read_text(encoding="utf-8")
        found = re.search(r"^# BEGIN plans_expect_header$.*?^# END plans_expect_header$", source, re.S | re.M)
        self.assertIsNotNone(found, "the header check's markers moved")
        calls = re.findall(r'^ +plans_expect_header "' + re.escape(label) + '.*$', source, re.M)
        self.assertEqual(len(calls), 1, f"the leg's call for {label!r} moved")
        with tempfile.TemporaryDirectory() as folder:
            (Path(folder) / "main").write_text("\n".join(main) + "\n")
            (Path(folder) / "missing").write_text("\n".join(missing) + "\n")
            script = (HEADER_HARNESS + found.group(0) + "\n" + calls[0]
                      + '\necho "SEEN $PLANS_SEEN"\nprintf "MEASURED %s\\n" ${MEASURED[@]+"${MEASURED[@]}"}\n')
            done = subprocess.run(["bash", "-c", script, "leg", folder], capture_output=True, text=True, timeout=60)
            self.assertEqual(done.stderr, "")
            return done.stdout

    def test_answers_that_name_the_share_pass_at_once(self):
        text = self.look("open: every answer", ["200 abc " + ROBOTS])
        self.assertIn("OK open: every answer carries the share's own id\nSEEN abc\n", text)
        self.assertNotIn("look 1", text)

    def test_an_answer_that_was_not_the_workers_is_asked_again_and_written_down(self):
        for first in ("522 - -", "404 - -", "000 - -"):
            with self.subTest(first=first):
                status = first.split()[0]
                text = self.look("open: every answer", ["200 abc " + ROBOTS], [first, "404 abc " + ROBOTS])
                self.assertIn("OK open: every answer", text)
                self.assertIn(f"{MAIN}no-such-page answered {status} with x-plantoir-share 'none'", text)
                text = self.look("open: X-Robots-Tag", [first, "200 abc " + ROBOTS])
                self.assertIn("OK open: X-Robots-Tag is sent", text)
                self.assertIn(f"{MAIN} answered {status} with x-robots-tag 'none'", text)

    def test_a_worker_that_does_not_name_itself_fails(self):
        named, unnamed = "abc " + ROBOTS, "- " + ROBOTS
        for main, missing in ((unnamed, unnamed), (unnamed, named), (named, unnamed)):
            with self.subTest(main=main, missing=missing):
                text = self.look("open: every answer", ["200 " + main], ["404 " + missing])
                self.assertIn("NO open: an answer without the share's own id", text)
                self.assertNotIn("OK ", text)

    def test_two_answers_from_two_shares_fail(self):
        text = self.look("open: every answer", ["200 abc " + ROBOTS], ["404 def " + ROBOTS])
        self.assertIn("NO open: an answer without the share's own id", text)

    def test_no_or_another_robots_header_fails(self):
        for answer in ("200 abc -", "200 abc noindex"):
            with self.subTest(answer=answer):
                self.assertIn("NO open: no X-Robots-Tag", self.look("open: X-Robots-Tag", [answer]))

    def test_a_header_late_twice_is_waited_for_and_one_that_never_comes_ends_at_the_bound(self):
        good, robots, share = "200 abc " + ROBOTS, "open: X-Robots-Tag", "open: every answer"
        for label, main, missing in (
            (robots, ["200 abc -", "200 abc -", good], [good]),
            (share, [good], ["404 old " + ROBOTS, "404 - -", "404 abc " + ROBOTS]),
            ("protected: the 401 comes from", ["401 0ld1d -", "401 - -", "401 abc -"], [good]),
        ):
            with self.subTest(label=label):
                text = self.look(label, main, missing)
                self.assertIn("OK " + label, text)
                self.assertIn("look 2 (#1173)", text)
                self.assertNotIn("look 3 (#1173)", text)
        text = self.look(robots, ["200 abc noindex"])
        self.assertIn("NO " + "open: no X-Robots-Tag", text)
        self.assertIn("look 15 (#1173)", text)
        self.assertNotIn("look 16 (#1173)", text)

    def test_the_protected_answer_must_come_from_the_new_share(self):
        label = "protected: the 401 comes from"
        self.assertIn("OK " + label, self.look(label, ["401 0ld1d " + ROBOTS, "401 abc " + ROBOTS]))
        for answer in ("401 0ld1d " + ROBOTS, "401 - " + ROBOTS):
            with self.subTest(answer=answer):
                self.assertIn("NO protected: the 401 does not carry", self.look(label, [answer]))


FACTS = r'''
set -u
WORK="$1"; PLANS_URL="https://plans.example/"; PLANS_NAME=plans
MEASURED=()
sleep() { echo x >>"$WORK/slept"; }
# Each ask reads the next line of its own file; the last line stays.
next() {
  local line; line=$(head -n 1 "$WORK/$1")
  if [ "$(wc -l <"$WORK/$1")" -gt 1 ]; then tail -n +2 "$WORK/$1" >"$WORK/rest"; mv "$WORK/rest" "$WORK/$1"; fi
  printf '%b' "$line"
}
curl() { next robots-txt; }
plans_api() { case "$1" in */deployments) next deployments ;; *) next project ;; esac; }
'''


@unittest.skipUnless(shutil.which("bash") and sys.platform != "win32", "needs bash")
class LateFactTests(unittest.TestCase):
    """A fact about a just-published site is asked for until it is so, and one
    that never is still fails: single fetches failed good shares twice."""

    CLOSED = '{"result": {"deployment_configs": {"production": {"fail_open": false}, "preview": {"fail_open": false}}}}'
    OPEN = CLOSED.replace("false}, \"preview", "true}, \"preview")

    def ask(self, command, **answers):
        source = (REPOSITORY / "verify-deploy.sh").read_text(encoding="utf-8")
        found = re.search(r"^# BEGIN plans_facts$.*?^# END plans_facts$", source, re.S | re.M)
        self.assertIsNotNone(found, "the facts' markers moved")
        with tempfile.TemporaryDirectory() as folder:
            for name, lines in answers.items():
                (Path(folder) / name.replace("_", "-")).write_text("\n".join(lines) + "\n")
            script = (FACTS + found.group(0) + f'\nplans_fact "it" {command}; echo "EXIT $?"\n'
                      'printf "MEASURED %s\\n" ${MEASURED[@]+"${MEASURED[@]}"}\n')
            done = subprocess.run(["bash", "-c", script, "facts", folder], capture_output=True, text=True, timeout=60)
            self.assertEqual(done.stderr, "")
            slept = Path(folder) / "slept"
            return done.stdout, len(slept.read_text().split()) if slept.exists() else 0

    def test_each_fact_late_at_first_passes_and_is_counted(self):
        two_lines = "User-agent: *\\r\\nDisallow: /\\r\\n"
        for command, answers in (
            ("plans_robots_two_lines", {"robots_txt": ["", "<html>", two_lines]}),
            ("plans_fail_closed", {"project": ["", self.OPEN, self.CLOSED]}),
            ("plans_one_deployment", {"deployments": ["", '{"result": [1, 2]}', '{"result": [1]}']}),
        ):
            with self.subTest(command=command):
                text, slept = self.ask(command, **answers)
                self.assertIn("EXIT 0", text)
                self.assertIn("MEASURED unit plans, it: so at ask 3, not the first", text)
                self.assertEqual(slept, 2)

    def test_a_fact_true_at_once_is_asked_once(self):
        text, slept = self.ask("plans_one_deployment", deployments=['{"result": [1]}'])
        self.assertIn("EXIT 0", text)
        self.assertNotIn("so at ask", text)
        self.assertEqual(slept, 0)

    def test_a_fact_that_never_comes_fails_at_the_bound(self):
        for command, answers in (
            ("plans_robots_two_lines", {"robots_txt": ["User-agent: *"]}),
            ("plans_fail_closed", {"project": [self.OPEN]}),
            ("plans_one_deployment", {"deployments": ['{"result": [1, 2]}']}),
        ):
            with self.subTest(command=command):
                text, slept = self.ask(command, **answers)
                self.assertIn("EXIT 1", text)
                self.assertEqual(slept, 14)


class WindowsLegTests(unittest.TestCase):
    """verify-deploy.ps1's leg, read and not run: its own -SelfTest runs it."""

    def text(self, name):
        return (REPOSITORY / name).read_text(encoding="utf-8-sig").replace("\r", "")

    def test_what_it_cuts_from_the_launcher_is_there(self):
        # deploy.ps1's class moved into a function (#1129), and the leg could
        # no longer find it: it would have shared nothing and said so.
        patterns = re.findall(r'\[regex\]::Match\(\$launcher, "(.*)"\)', self.text("verify-deploy.ps1"))
        self.assertEqual(len(patterns), 2, "the cuts moved")
        for pattern in patterns:
            with self.subTest(pattern=pattern[:60]):
                self.assertEqual(len(re.findall(pattern.replace("`", ""), self.text("deploy.ps1"))), 1)

    def test_it_asks_what_the_mac_asks_in_the_macs_order(self):
        mac = re.findall(r'^ +plans_expect "([^"]*)" ([0-9]{3}) |^ +plans_expect_header "([^"]*)" "([^"]*)" ([a-z-]+)|^ +plans_fact "([^"]*)"',
                         self.text("verify-deploy.sh"), re.M)
        windows = re.findall(r"^ +Expect-Plans \"([^\"]*)\" ([0-9]{3}) |^ +Expect-PlansHeader \"([^\"]*)\" \"([^\"]*)\" '([a-z-]+)'|^ +if \(Test-PlansFact \"([^\"]*)\"",
                             self.text("verify-deploy.ps1"), re.M)
        self.assertGreater(len(mac), 20)
        self.assertEqual(windows, mac)


if __name__ == "__main__":
    unittest.main()

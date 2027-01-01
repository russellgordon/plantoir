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

FirstPublishStateTests holds what a first publish moves aside: a hidden
original is never written over.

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

    def leg(self, name, start, end):
        text = self.text(name)
        return text[text.index(start):text.index(end, text.index(start))]

    def filled_in(self, value, known):
        """One argument as both platforms would say it: the site's address as
        <url>, the passwords as <first> and <second>, the user as <user>."""
        for _ in range(4):  # a name may stand for text that holds another
            for name, meaning in known:
                value = value.replace(name, meaning)
        value = value.replace('"', "").replace("'", "")
        self.assertNotIn("$", value.replace("$path", ""), f"a name this test does not know: {value}")
        return value

    def test_it_asks_what_the_mac_asks_in_the_macs_order(self):
        """Every check: its words, the answer wanted, the address AND the
        password it is asked with, and every share's flags between them."""
        mac_known = [("$PLANS_USER:$PLANS_PASS2", "<second>"), ("$PLANS_USER:$PLANS_PASS", "<first>"), ("$PLANS_USER", "<user>"),
                     ("${PLANS_URL}", "<url>"), ("$PLANS_URL", "<url>"), ("$PLANS_SHARE_OPEN", "<share>")]
        mac = []
        for line in self.leg("verify-deploy.sh", "# BEGIN plans_leg\n", "# END plans_leg\n").splitlines():
            line = line.strip()
            words = [self.filled_in(word, mac_known) for word in re.findall(r'"[^"]*"|[^\s"]+', line)] \
                if re.match(r"plans_(expect|expect_header) ", line) else []
            if line.startswith("plans_expect "):
                mac.append(("asks", words[1], words[2], words[3], words[4] if len(words) > 4 else ""))
            elif line.startswith("plans_expect_header "):
                mac.append(("header", *words[1:5], tuple(words[5:])))
            elif found := re.match(r'plans_fact "([^"]*)" (\w+)', line):
                mac.append(("fact", found[1], found[2].replace("_", "")))
            elif found := re.match(r'plans_share "\$WORK/([^"]*)"( --[a-z-]+)?', line):
                mac.append(("share", found[1], (found[2] or "").strip()))
            elif found := re.match(r"for path in (.*); do", line):
                mac.append(("paths", tuple(re.findall(r'"([^"]*)"', found[1]))))

        text = self.leg("verify-deploy.ps1", 'Hdr "Sharing unit plans - ', "\n# ---")
        windows_known = [("$($script:PlansShareOpen)", "<share>")]
        for name in ("quiz", "key", "first", "second"):
            windows_known.append((f"${name}", re.search(rf"^ *\${name} = ['\"](.*)['\"]$", text, re.M)[1]))
        windows_known += [("$($script:PlansUser):$($script:PlansPass2)", "<second>"), ("$($script:PlansUser):$($script:PlansPass)", "<first>"),
                          ("$($script:PlansUser)", "<user>"), ("${url}", "<url>"), ("$url", "<url>")]
        windows = []
        for line in text.splitlines():
            line = line.strip()
            words = [self.filled_in(word, windows_known) for word in re.findall(r""""(?:[^"])*"|'[^']*'|[^\s"',@()]+""", line)] \
                if re.match(r"Expect-Plans(Header)? ", line) else []
            if line.startswith("Expect-Plans "):
                windows.append(("asks", words[1], words[2], words[3], words[4] if len(words) > 4 else ""))
            elif line.startswith("Expect-PlansHeader "):
                windows.append(("header", *words[1:5], tuple(words[5:])))
            elif found := re.match(r'if \(Test-PlansFact "([^"]*)" \{ Test-(\w+) \}\)', line):
                windows.append(("fact", found[1], found[2].lower()))
            elif found := re.match(r"\$share = Invoke-PlansShare \(Join-Path \$work '([^']*)'\)(?: @\('([^']*)'\))?$", line):
                windows.append(("share", found[1], found[2] or ""))
            elif found := re.match(r"foreach \(\$path in (.*)\) \{", line):
                windows.append(("paths", tuple(self.filled_in(path, windows_known) for path in found[1].split(", "))))

        self.assertEqual([check[0] for check in mac].count("asks"), 16)
        self.assertEqual([check[0] for check in mac].count("share"), 5)
        self.assertEqual(windows, mac)

    def test_the_last_line_is_the_macs_and_a_run_without_the_leg_fails(self):
        text = self.text("verify-deploy.ps1")
        said = r"SHARING LEG: |so this run is not a pass|DID NOT RUN \((?:the run never|no Cloud)[^)]*\)|DID NOT RUN to its end[^'\"]*"
        self.assertEqual(sorted(set(re.findall(said, text))), sorted(set(re.findall(said, self.text("verify-deploy.sh")))))
        # Nothing is printed after it, and it decides the exit code too.
        self.assertRegex(text, r"\n\}\n\$shared = Write-PlansLeg\nif \(\$script:Fail -gt 0 -or -not \$shared\) \{ exit 1 \}\nexit 0\n")
        # RAN is said in one place: straight after Stop Sharing.
        self.assertEqual(text.count("$script:PlansLeg = 'RAN'"), 1)
        self.assertRegex(text, r"if \(\(Invoke-PlansStopLeg\)[^\n]*\n *\$script:PlansLeg = 'RAN'\n")
        # Every way past the leg says why it did not run.
        leg = self.leg("verify-deploy.ps1", "if (-not $haveCloudflare) {\n    $script:PlansLeg", "    $hidden = $true")
        for branch in re.split(r"^(?:\} else|if )[^\n]*\{\n", leg, flags=re.M)[1:]:
            self.assertRegex(branch, r"^    \$script:PlansLeg = 'DID NOT RUN ")

    def test_a_credential_manager_that_fails_is_not_nothing_kept(self):
        text = self.text("verify-deploy.ps1")
        self.assertIn("[CredApi]::HasSecret($script:PlansTarget)", text)
        self.assertNotIn("[CredApi]::CredRead", text)
        self.assertIn("public static int HasSecret(string target)", self.text("deploy.ps1"))


class WindowsStubTests(unittest.TestCase):
    """The self-test's stand-in servers: each reads the port of its OWN start."""

    def setUp(self):
        text = (REPOSITORY / "verify-deploy.ps1").read_text(encoding="utf-8-sig").replace("\r", "")
        self.self_test = text[text.index("function Invoke-SelfTest {"):text.index("\nif ($SelfTest) { Invoke-SelfTest }")]
        self.ports = re.findall(r"(?m)^ *\$(\w*port\w*) = Join-Path \$st '([^']+)'$", self.self_test, re.IGNORECASE)

    def test_every_port_file_has_a_name_of_its_own(self):
        servers = self.self_test.count("server.serve_forever()")
        self.assertEqual(servers, 5)
        self.assertEqual(len(self.ports), servers)
        self.assertEqual(len({name.lower() for _, name in self.ports}), servers, self.ports)

    def test_an_old_port_file_goes_before_its_server_starts(self):
        for variable, _ in self.ports:
            with self.subTest(variable=variable):
                start = self.self_test.index(f"Remove-Item -LiteralPath ${variable} ")
                following = self.self_test[start:].split("\n", 4)
                self.assertIn("Start-Process -FilePath $python", following[1])
                self.assertIn(f"${variable} + '", following[1] + following[2])
                self.assertIn(f"(Get-Item -LiteralPath ${variable}).Length -gt 0", following[2] + following[3])

    def test_a_stand_in_that_does_not_answer_is_told_apart(self):
        plans = self.self_test[self.self_test.index('Hdr "Self-test - sharing unit plans (#824)"'):]
        self.assertLess(plans.index("if ($first.Code -eq 401) { Ok "), plans.index("$locked = "))
        for seen in ("$($first.Why)", "GetBaseException().Message", "HasExited", "$plansErrors -ErrorAction"):
            self.assertIn(seen, plans[:plans.index("$locked = ")])


class WindowsRenderedTests(unittest.TestCase):
    """verify-deploy.ps1's rendered check, second deploy, sharing card and
    questions (#893, #917), read and not run: its own -SelfTest runs them."""

    @classmethod
    def setUpClass(cls):
        cls.mac = (REPOSITORY / "verify-deploy.sh").read_text(encoding="utf-8")
        cls.windows = (REPOSITORY / "verify-deploy.ps1").read_text(encoding="utf-8")
        cls.live = cls.windows[cls.windows.index("if ($SelfTest) { Invoke-SelfTest }"):]
        cls.rules = json.loads((REPOSITORY / "contracts" / "app-rules.json").read_text(encoding="utf-8"))

    def function(self, name):
        found = re.search(r"^function " + re.escape(name) + r"\b.*?^\}\n", self.windows, re.M | re.S)
        self.assertIsNotNone(found, name)
        return found[0]

    def in_order(self, text, *pieces):
        places = []
        for piece in pieces:
            self.assertIn(piece, text)
            places.append(text.index(piece))
        self.assertEqual(places, sorted(places), pieces)

    def test_the_hosts_are_the_macs(self):
        mac = re.search(r"^RENDER_HOSTS=\(([^)]*)\)", self.mac, re.M)[1].split()
        windows = re.findall(r"'([^']+)'", re.search(r"^\$script:RenderHosts = @\(([^)]*)\)", self.windows, re.M)[1])
        self.assertEqual(windows, mac)
        for host in mac:
            # One record with an address, one saying why there is none.
            self.assertEqual(len(re.findall(rf"^ *Add-RenderTarget '{host}' ", self.live, re.M)), 2, host)

    def test_the_stubs_are_the_macs_byte_for_byte(self):
        for name, variable in (("pages.py", "pagesStub"), ("checker.py", "checkerStub"), ("stub.py", "stub"), ("files.py", "filesStub"), ("whole.py", "wholeStub")):
            mac = re.search(r"cat >\"\$ST_DIR/" + re.escape(name) + r"\" <<'STUB'\n(.*?)\nSTUB\n", self.mac, re.S)
            windows = re.search(r"^ *\$" + variable + r" = @'\n(.*?)\n'@\n", self.windows, re.M | re.S)
            self.assertEqual(windows[1], mac[1], name)

    def test_the_run_is_in_the_macs_order(self):
        self.in_order(self.live, "Add-RenderedPages\n", '".\\preview.bat', 'Hdr "Destination 4 of 4', "\nInvoke-RenderedSection\n",
                      "\nInvoke-SecondDeploys\n", 'Hdr "Sharing unit plans', 'Hdr "Pairing 1 of 3', "\nWrite-RenderedResult\n")
        # Taking the pages out edits the settings, so it comes before the
        # settings go back, on every exit.
        self.in_order(self.live[self.live.index("\nfinally {"):], "    Remove-RenderedPages\n", "    Restore-Config\n")

    def test_edge_is_required_and_a_missing_webkit_is_only_a_skip(self):
        check = self.function("Invoke-RenderedCheck")
        self.assertIn("$env:PLANTOIR_REQUIRE_ENGINES = 'chromium'\n", check)
        self.assertIn("$noWebKit.Count -eq $skips.Count", check)
        self.assertIn("$ran -cnotcontains 'chromium'", check)
        for name in ("PLANTOIR_REQUIRE_ENGINES", "PLANTOIR_BROWSERS_CACHE", "PLANTOIR_PYTHON"):
            self.assertIn(name, (REPOSITORY / "browser-checks" / "rendered_features.mjs").read_text(encoding="utf-8"))

    def test_what_a_ruling_leaves_out_is_held_against_the_list(self):
        # Ruling 288: by name, on every run, and nothing beside the list.
        for name, kind in (("Check-RenderedHost", "rows"), ("Invoke-RenderedHere", "rows"), ("Invoke-RenderedHere", "sabotages")):
            self.assertIn(f"Get-AllowedProblem $log '{kind}' ", self.function(name))
            self.assertIn("Write-Allowed ", self.function(name))
        self.assertIn("{ Skipped $said }", self.function("Write-Allowed"))
        self.assertIn("a Mac skips nothing", self.mac)
        for script in (self.mac, self.windows):
            self.assertIn("test_allowed_by_ruling.mjs", script)
            self.assertIn("test_sketch_lines.mjs", script)
            self.assertNotIn("SKIPPED|ALLOWED", script)

    # The tests in browser-checks/lib that a release script leaves out, and why.
    NOT_A_RELEASE_SCRIPTS = {
        "test_own_processes.mjs": "POSIX signals, and a real Chrome: verify.sh runs it",
        "test_verdict.mjs": "its stand-in browsers are shell scripts: verify.sh runs it",
        "test_real_press.mjs": "needs Chrome for Testing: verify.sh runs it",
        "test_quiz_on_paper.mjs": "judges the handout check, not the rendered one: verify.sh runs it",
        "test_refused_sketch.mjs": "judges the GeoGebra check, not the rendered one: verify.sh runs it",
    }
    # Its server stands in for a host only in -RenderedHere (and in verify.sh).
    ONLY_RENDERED_HERE = "test_site_server.mjs"

    def test_every_test_of_the_checker_is_run_by_both_release_scripts(self):
        # test_site_path.mjs was in no list at all, so a PC never ran it (#669).
        there = {file.name for file in (REPOSITORY / "browser-checks" / "lib").glob("test_*.mjs")}
        self.assertLessEqual(set(self.NOT_A_RELEASE_SCRIPTS) | {self.ONLY_RENDERED_HERE}, there)
        wanted = there - set(self.NOT_A_RELEASE_SCRIPTS)
        on_the_mac = set(re.search(r"^  for lib_test in (.*); do$", self.mac, re.M)[1].split())
        on_the_mac |= set(re.findall(r'^ *(?:el)?if node "\$SCRIPT_REPO/browser-checks/lib/(test_\w+\.mjs)"', self.mac, re.M))
        loops = re.findall(r"^ *foreach \(\$test in ('test_[^)]*)\) \{$", self.windows, re.M)
        self.assertEqual(len(loops), 2, "-RenderedHere's list, and the self-test's")
        rendered_here, self_test = (set(re.findall(r"'([^']+)'", loop)) for loop in loops)
        self.assertEqual(rendered_here, wanted, "verify-deploy.ps1 -RenderedHere")
        self.assertEqual(self_test, wanted - {self.ONLY_RENDERED_HERE}, "verify-deploy.ps1 -SelfTest")
        self.assertEqual(on_the_mac, wanted - {self.ONLY_RENDERED_HERE}, "verify-deploy.sh --self-test")

    def test_every_leg_judges_its_sharing_card(self):
        self.assertEqual(self.live.count("        Check-SharingCard "), 7)
        self.assertEqual(self.live.count("        Check-PageLinks "), 7)

    def test_a_plain_run_asks_again(self):
        self.assertIn("{ 'true' } else { 'plain' }", self.function("Check-PageLinks"))
        self.assertIn("$script:NsCallWait, $script:NsPlainFirst)", self.function("Check-PageLinks"))
        self.assertIn("{ Wait-NsPlainFirst } else { Wait-NsPoll }", self.function("Get-CheckedResponse"))

    def test_the_live_reload_rule_is_the_contracts(self):
        for name in ("Check-Folder", "Check-Url"):
            self.assertIn("Judge-LiveReload", self.function(name))
            self.assertNotIn("ws://localhost", self.function(name))
        signature = self.rules["buildFreshness"]["previewBuild"]["signature"]
        self.assertIn('    return [regex]::Escape($signature.scriptTag) + "[$between]*" + [regex]::Escape($signature.client)\n', self.function("Get-LiveReloadRule"))
        self.assertIn("foreach ($character in $signature.between) {", self.function("Get-LiveReloadRule"))
        for byte in signature["between"]:
            self.assertEqual(len(byte), 1)
        # The pattern as the function builds it finds the client as Quartz writes it.
        between = "".join("\\u%04x" % ord(byte) for byte in signature["between"])
        rule = re.escape(signature["scriptTag"]) + f"[{between}]*" + re.escape(signature["client"])
        self.assertRegex(signature["asQuartzWritesIt"], rule)

    def test_the_questions_come_from_the_contract(self):
        self.assertIn("$script:PromptRules = @(Get-PromptRules $script:Surname)\n", self.windows)
        self.assertNotIn("Pattern = 'last name", self.windows)
        answered = re.search(r"\$replies = @\{([^}]*(?:\{ENTER\}[^}]*)*)\}\n", self.function("Get-PromptRules"))[1]
        self.assertEqual(sorted(re.findall(r"(\w+) = ", answered)), ["repositoryNameConflict", "siteName", "siteNameConflict", "teacherSurname"])
        cases = self.rules["credentialPrompts"]["cases"]
        self.assertEqual(len([one for one in cases if one["expectRequest"] in ("repositoryNameConflict", "siteName", "siteNameConflict", "teacherSurname") and one["prompt"].rstrip().endswith(":")]), 5)
        # What the run is willing to have answered is those five questions.
        expected = re.findall(r"^    ['\"]\^(.*)\$['\"],?$", re.search(r"\$script:ExpectedQuestions = @\((.*?)\n\)", self.windows, re.S)[1], re.M)
        self.assertEqual(len(expected), 5)

    def test_a_second_deploy_is_judged_on_every_run(self):
        self.assertNotIn("FirstPublish", self.function("Invoke-SecondDeploys") + self.function("Judge-SecondDeploy"))
        self.in_order(self.function("Invoke-SecondDeploys"), "settling before the second deploy", "$settled.ExitCode -ne 0", "a second deploy with nothing changed", "Judge-SecondDeploy")

    def test_rendered_here_reaches_no_publishing_host(self):
        # Both of these can end in a DELETE.
        for call in ("Initialize-Plans", "Complete-FirstPublish"):
            before = self.live[:self.live.index(call)].rstrip().split("\n")
            self.assertRegex("\n".join(before[-2:]), r"if \([^\n]*-not \$RenderedHere\b")
        self.assertIn("    if ($RenderedHere) { return }\n    Restore-FirstPublishState\n    Remove-SitesMade\n", self.function("Complete-FirstPublish"))
        self.assertNotRegex(self.live, r"(?m)^ *(Restore-FirstPublishState|Remove-SitesMade)\b")
        self.assertIn("if ($RenderedHere -and $FirstPublish) {", self.live)
        here = self.function("Invoke-RenderedHere")
        self.assertNotRegex(here, r"--target|Invoke-RenderedSection|Invoke-SecondDeploys|Get-Plans")

    def test_rendered_here_rebuilds_from_scratch_after_a_new_recipe(self):
        self.in_order(self.function("Invoke-RenderedHere"), "if ($script:MirrorChanged.Count -gt 0) {", "'--full-rebuild', '--build-only'",
                      "if ($scratch.ExitCode -ne 0) { No ", "'--to-folder'")

    def test_only_a_site_this_run_made_is_deleted(self):
        delete = self.function("Remove-SitesMade")
        self.in_order(delete, "foreach ($site in $script:SitesMade)", "-cnotmatch '^vd[a-z]{8}$'", ".Contains($site.Surname)", "Send-SiteDelete ")
        self.assertEqual(delete.count("Send-SiteDelete "), 1)
        self.assertEqual(delete.count("            continue\n"), 3)
        # Sites come from the records alone, and the surname from the sentinel.
        self.assertEqual(len(re.findall(r"\$script:SitesMade \+= ", self.windows)), 1)
        self.assertIn("Surname = $surname }", self.function("Restore-FirstPublishState"))
        self.assertIn("$surname = [string]$said.surname", self.function("Restore-FirstPublishState"))
        self.assertIn("'vd' + (-join (1..8 ", self.live)
        # A request to delete is sent in two places: here, and the plans leg's.
        code = "\n".join(line for line in self.windows.split("\n") if not line.lstrip().startswith("#"))
        self.assertEqual(code.count("'DELETE'"), 2)

    def test_a_hidden_original_is_never_written_over(self):
        # Refused before the killed run's sentinel is replaced or a file moves.
        self.in_order(self.function("Hide-FirstPublishState"), 'if (Test-Path -LiteralPath "$path.verify-deploy-hidden") {\n            return "',
                      "$script:HideSurname = $script:Surname", "Write-HideSentinel", "Move-Item ")
        # And no run goes on while one is still hidden.
        self.in_order(self.live, "    Complete-FirstPublish\n", "    if (Test-AnythingHidden) {\n", "        exit 1\n", "were put back first", "$script:Surname = 'Testing'")

    def test_only_a_record_the_test_wrote_is_taken_away(self):
        self.in_order(self.function("Restore-FirstPublishState"), "$thereWasNone = $recorded[$path] -eq 'absent'",
                      "if ((Test-Path -LiteralPath $path) -and ($originalIsSafe -or $thereWasNone)) {", "$script:SitesMade += ", "Remove-Item -LiteralPath $path ")

    def test_a_run_killed_in_another_section_is_put_right_too(self):
        self.in_order(self.function("Restore-FirstPublishState"), "$paths = @($script:FirstPublishState)", "foreach ($path in @($recorded.Keys)) {",
                      "$paths -notcontains $path) { $paths += $path }", "foreach ($path in $paths) {", "Move-Item ", "Remove-Item -LiteralPath $script:Sentinel")

    def test_a_put_back_that_fails_at_the_end_fails_the_run(self):
        end = self.live[self.live.index("- finishing\n"):]
        self.in_order(end, "\nComplete-FirstPublish\nif (Test-AnythingHidden) { No ", 'Hdr "Result"', "if ($script:Fail -gt 0 -or -not $shared) { exit 1 }")

    def test_the_teaching_folder_is_refused_first(self):
        self.assertIn("-eq 'Class Websites'", self.function("Test-TeachingFolder"))
        refusal = self.live[self.live.index("if (Test-TeachingFolder $WorkingFolder) {"):self.live.index('Hdr "Preflight')]
        self.assertIn("    exit 1\n}\n", refusal)

    def test_the_new_code_is_ascii(self):
        # Windows PowerShell 5.1 reads a file with no byte-order mark as ANSI.
        for name in ("verify-deploy.ps1", "browser-checks/fetch-browsers.ps1"):
            for number, line in enumerate((REPOSITORY / name).read_text(encoding="utf-8").split("\n"), 1):
                if not line.isascii():
                    self.assertTrue(line.lstrip().startswith("#") or number < 100, f"{name}:{number}")


LEG_HARNESS = r"""
set -u
PASS=0; FAIL=0; SKIP=0; MEASURED=(); SITES_MADE=()
ok() { echo "OK $1"; }
no() { echo "NO $1"; FAIL=$((FAIL+1)); }
skip() { echo "SKIP $1"; SKIP=$((SKIP+1)); }
hdr() { :; }
sleep() { :; }
WORK="$1"; REPO="$2"; HAVE_CLOUDFLARE="$3"; KEYCHAIN="$4"; SHARES="$5"
COURSE=ICS3U; CF_ACCOUNT=none; PLANS_YEAR=2099; PLANS_ACCOUNT=test; PLANS_USER=u; PLANS_PASS=p; PLANS_PASS2=q
PLANS_DIR="$WORK/course/.internal/planning"; PLANS_MARKER="$WORK/course/.cloudflare_sites/plans-2099.json"
PLANS_STORED=false; PLANS_SEEN=id
# The stand-in Keychain: a file of the codes it answers with, one a look.
printf '%s\n' $KEYCHAIN >"$WORK/keychain"
security() { local code; code=$(head -n 1 "$WORK/keychain"); tail -n +2 "$WORK/keychain" >"$WORK/rest"; mv "$WORK/rest" "$WORK/keychain"; return "$code"; }
keychain_save_secret() { echo "SAVED"; }
plans_share() { echo "SHARED"; [ "$SHARES" = yes ] || return 1; mkdir -p "$(dirname "$PLANS_MARKER")"; echo '{"name": "x-plans-2099", "address": "https://plans.example/"}' >"$PLANS_MARKER"; echo "https://0123abcd.x.pages.dev" >"$1"; }
plans_expect() { :; }
plans_expect_header() { :; }
plans_fact() { :; }
plan_status() { echo 200; }
plans_stop_leg() { echo "STOPPED"; _stopped=true; }
restore_the_plans_leg() { :; }
"""


@unittest.skipUnless(shutil.which("bash") and sys.platform != "win32", "needs bash")
class SharingLegLineTests(unittest.TestCase):
    """The REAL leg and the REAL end of verify-deploy.sh, with nothing sent: a
    run that did not share says so on its last line and is not a pass."""

    def run_leg(self, cloudflare="true", keychain="44 44", shares="yes", failures=0):
        text = (REPOSITORY / "verify-deploy.sh").read_text(encoding="utf-8")
        line = re.search(r"^# BEGIN plans_leg_line\n.*?^# END plans_leg_line\n", text, re.M | re.S)[0]
        leg = re.search(r"^# BEGIN plans_leg\n.*?^# END plans_leg\n", text, re.M | re.S)[0]
        end = text[text.index("# BEGIN the last line\n"):]
        work = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, work, True)
        # What the leg itself judged is not what is asked here: only the line.
        script = LEG_HARNESS + line + leg + f"FAIL={failures}\n" + end
        ran = subprocess.run(["bash", "-c", script, "leg", work, str(REPOSITORY), cloudflare, keychain, shares],
                             capture_output=True, text=True, timeout=60)
        return ran.returncode, ran.stdout.rstrip("\n").split("\n"), ran.stderr

    def assert_did_not_run(self, result, why):
        code, lines, _ = result
        self.assertEqual(code, 1)
        self.assertTrue(lines[-1].startswith("  SHARING LEG: DID NOT RUN"), lines[-1])
        self.assertIn(why, lines[-1])
        self.assertNotIn("STOPPED", lines)

    def test_a_leg_that_ran_says_so_last_and_passes(self):
        code, lines, errors = self.run_leg()
        self.assertEqual((code, lines[-1]), (0, "  SHARING LEG: RAN"), errors)
        self.assertEqual(lines.count("SHARED"), 5)

    def test_a_failure_elsewhere_still_fails_the_run_and_keeps_the_line(self):
        code, lines, _ = self.run_leg(failures=1)
        self.assertEqual((code, lines[-1]), (1, "  SHARING LEG: RAN"))

    def test_no_cloudflare_is_not_a_pass(self):
        self.assert_did_not_run(self.run_leg(cloudflare="false"), "no Cloudflare credentials")

    def test_a_password_kept_already_is_not_a_pass_and_is_left_alone(self):
        result = self.run_leg(keychain="0")
        self.assert_did_not_run(result, "already keeps a username and password")
        self.assertNotIn("SAVED", result[1])

    def test_a_keychain_that_does_not_answer_is_not_nothing_kept(self):
        result = self.run_leg(keychain="36")
        self.assert_did_not_run(result, "the Keychain did not say")
        self.assertNotIn("SHARED", result[1])
        self.assertNotIn("SAVED", result[1])

    def test_a_share_that_gave_no_address_did_not_run_to_its_end(self):
        self.assert_did_not_run(self.run_leg(shares="no"), "to its end")

    def test_a_keychain_that_does_not_answer_after_remove_password_is_a_failure(self):
        lines = self.run_leg(keychain="44 36")[1]
        self.assertIn("NO the Keychain did not say whether Remove Password removed its item", lines)


# delete_sites_made is a stand-in: no Keychain is read and no host is asked.
# `mv` is the real one, but a put-back of the file named in $WORK/stuck fails.
STATE_HARNESS = r"""
set -u
WORKING_FOLDER="$1"; FIRST_PUBLISH="$2"; COURSE=ICS3U; SECTION="$3"
ok() { echo "OK $1"; }
no() { echo "NO $1"; }
mv() {
  if [ "$1" = -f ] && [ -e "$WORKING_FOLDER/stuck" ] && [ "$2" = "$(cat "$WORKING_FOLDER/stuck")" ]; then return 1; fi
  command mv "$@"
}
delete_sites_made() { SITES_MADE=(); }
"""


@unittest.skipUnless(shutil.which("bash") and sys.platform != "win32", "needs bash")
class FirstPublishStateTests(unittest.TestCase):
    """The REAL functions and the REAL preflight of verify-deploy.sh, after a
    first publish that was killed: the section's own records are its only
    copies, so no run goes on, and none is written over, while one is hidden."""

    def setUp(self):
        text = (REPOSITORY / "verify-deploy.sh").read_text(encoding="utf-8")
        def cut(name):
            return re.search(rf"^# BEGIN {name}\n.*?^# END {name}\n", text, re.M | re.S)[0]
        self.functions = cut("first_publish_state")
        self.preflight = cut("first_publish_preflight")
        self.end = cut("first_publish_end")
        self.refusal = cut("teaching_folder")
        self.work = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.work, True)
        courses = self.work / "courses"
        self.profile = courses / ".internal/profile.json"
        self.netlify = courses / "ICS3U/.netlify_sites/section1.json"
        self.cloudflare = courses / "ICS3U/.cloudflare_sites/section1.json"
        self.github = courses / "ICS3U/.github_sites/section1.json"
        self.address = courses / "ICS3U/.github_sites/section1.address.json"
        self.records = [self.profile, self.netlify, self.cloudflare, self.github, self.address]
        self.sentinel = courses / ".verify-deploy-first-publish.txt"
        self.plant_a_killed_run()

    def plant_a_killed_run(self):
        # Every original hidden, the killed run's records in their places.
        said = "surname\tTestingabcdef\n"
        for path in self.records:
            path.parent.mkdir(parents=True, exist_ok=True)
            self.hidden(path).write_text(self.own(path))
            path.write_text('{"name": "made-by-the-killed-run"}')
            said += f"hidden\t{path}\n"
        self.sentinel.write_text(said)

    def hidden(self, path):
        return Path(f"{path}.verify-deploy-hidden")

    def own(self, path):
        return json.dumps({"name": f"own {path.parent.name}"})

    def run_state(self, body, first_publish="true", section="1"):
        ran = subprocess.run(["bash", "-c", STATE_HARNESS + self.functions + body, "state", str(self.work), first_publish, section],
                             capture_output=True, text=True, timeout=60)
        return ran.returncode, ran.stdout, ran.stderr

    def run_preflight(self, first_publish, section="1"):
        # The trap is the script's own: whatever happens, it puts things back.
        return self.run_state("trap restore_first_publish_state EXIT\n" + self.preflight + "echo WENT ON\n", first_publish, section)

    def assert_own_records_are_safe(self):
        for path in self.records:
            kept = [one.read_text() for one in (path, self.hidden(path)) if one.exists()]
            self.assertIn(self.own(path), kept, path)

    def test_a_killed_runs_records_are_put_back_and_the_run_goes_on(self):
        for first_publish in ("false", "true"):
            with self.subTest(first_publish=first_publish):
                self.plant_a_killed_run()
                code, text, errors = self.run_preflight(first_publish)
                self.assertEqual(code, 0, text + errors)
                self.assertIn("were put back first", text)
                self.assertIn("WENT ON", text)
                for path in self.records:
                    self.assertEqual(path.read_text(), self.own(path))
                    self.assertFalse(self.hidden(path).exists())
                self.assertFalse(self.sentinel.exists())

    def test_no_run_goes_on_while_a_record_could_not_be_put_back(self):
        # The FIRST put-back fails, so the later records are still hidden with
        # the killed run's in their places: what a second hiding writes over.
        (self.work / "stuck").write_text(str(self.hidden(self.profile)))
        for first_publish in ("false", "true"):
            with self.subTest(first_publish=first_publish):
                code, text, errors = self.run_preflight(first_publish)
                self.assertEqual(code, 1, text + errors)
                self.assertIn("the section's own records could not all be put back", text)
                self.assertNotIn("were put back first", text)
                self.assertNotIn("WENT ON", text)
                self.assert_own_records_are_safe()
                self.assertIn("Testingabcdef", self.sentinel.read_text())
        # Once it can be moved, the next run puts every record back.
        (self.work / "stuck").unlink()
        self.assertEqual(self.run_preflight("false")[0], 0)
        for path in self.records:
            self.assertEqual(path.read_text(), self.own(path))

    def test_a_hidden_original_is_never_written_over(self):
        before = self.sentinel.read_text()
        code, text, errors = self.run_state("hide_first_publish_state\n")
        self.assertEqual(code, 1, text + errors)
        self.assertIn("is still there from a run that was stopped, and it is the section's own record", text)
        for path in self.records:
            self.assertEqual(self.hidden(path).read_text(), self.own(path))
            self.assertIn("made-by-the-killed-run", path.read_text())
        self.assertEqual(self.sentinel.read_text(), before)

    def test_a_run_for_another_section_puts_the_killed_ones_records_back(self):
        for first_publish in ("false", "true"):
            with self.subTest(first_publish=first_publish):
                self.plant_a_killed_run()
                # Section 1 had no Netlify record: the killed run's is taken away.
                self.hidden(self.netlify).unlink()
                self.sentinel.write_text(self.sentinel.read_text().replace(f"hidden\t{self.netlify}", f"absent\t{self.netlify}"))
                code, text, errors = self.run_preflight(first_publish, section="2")
                self.assertEqual(code, 0, text + errors)
                self.assertIn("were put back first", text)
                self.assertFalse(self.netlify.exists())
                for path in (self.profile, self.cloudflare):
                    self.assertEqual(path.read_text(), self.own(path))
                    self.assertFalse(self.hidden(path).exists())
                self.assertFalse(self.sentinel.exists())

    def test_another_sections_record_that_stays_hidden_stops_the_run(self):
        (self.work / "stuck").write_text(str(self.hidden(self.cloudflare)))
        code, text, errors = self.run_preflight("true", section="2")
        self.assertEqual(code, 1, text + errors)
        self.assertNotIn("were put back first", text)
        self.assertTrue(self.sentinel.exists())
        self.assert_own_records_are_safe()

    def test_a_put_back_that_fails_at_the_end_fails_the_run(self):
        said = "NO the section's own records could not all be put back; the file is named above"
        (self.work / "stuck").write_text(str(self.hidden(self.profile)))
        self.assertIn(said, self.run_state(self.end)[1])
        (self.work / "stuck").unlink()
        self.assertNotIn("NO ", self.run_state(self.end)[1])

    def test_the_teaching_folder_is_refused_wherever_it_stands(self):
        for name, refused in (("Class Websites", True), ("class websites", True), ("plantoir-overnight", False)):
            with self.subTest(name=name):
                folder = self.work / "Documents" / name
                folder.mkdir(parents=True, exist_ok=True)
                ran = subprocess.run(["bash", "-c", 'set -u; WORKING_FOLDER="$1"\n' + self.refusal + "echo WENT ON\n", "refusal", str(folder)],
                                     capture_output=True, text=True, timeout=60)
                self.assertEqual((ran.returncode, "WENT ON" in ran.stdout), (1, False) if refused else (0, True), ran.stdout + ran.stderr)

    def test_both_computers_say_the_same(self):
        for words in ("is still there from a run that was stopped, and it is the section's own record",
                      "A FIRST-publish run before this one was stopped half way, and the section's own records could not all be put back.",
                      "the section's own records could not all be put back; the file is named above"):
            for name in ("verify-deploy.sh", "verify-deploy.ps1"):
                self.assertIn(words, (REPOSITORY / name).read_text(encoding="utf-8"), name)


if __name__ == "__main__":
    unittest.main()

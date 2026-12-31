#!/usr/bin/env python3
"""
Every question a script can ask carries its name (#1019;
`contracts/app-rules.json` -> `scriptQuestions`).

Run by the app (PLANTOIR_RUN_BY_APP=1), a script prints one
`PLANTOIR_QUESTION: <id> <json>` line before each question. One the app has
no answer for then stops with exit 3 and never waits. Run by hand it asks as
it always did, and prints no such line.

The Mac's launchers and the shared Python are held here. The three `.ps1`
launchers' rows are held by windows-app's ScriptQuestionsContractTests.

No Docker, no network, no credentials: see test_deploy_sh_questions.py, whose
copied launcher, shut network and stubs this file uses.

    python3 scripts/test_script_questions.py
"""

import ast
import contextlib
import io
import json
import os
import re
import select
import signal
import subprocess
import tempfile
import time
import unittest
from pathlib import Path
from unittest import mock

import launcher_test_trail  # noqa: F401  every launcher run here keeps its trail in a temp folder (#738)

os.environ.setdefault("PLANTOIR_CONTRACTS_DIR", str(Path(__file__).resolve().parent.parent / "contracts"))

import contracts  # noqa: E402
import deploy  # noqa: E402
import machine_line  # noqa: E402
import setup_course  # noqa: E402
import share_plan  # noqa: E402
import test_deploy_sh_questions as launcher_tests  # noqa: E402

ROOT = Path(__file__).resolve().parent.parent
RULES = contracts.section("app-rules", "scriptQuestions")
ROWS = {row["id"]: row for row in RULES["questions"]}
SHELL = ("deploy.sh", "preview.sh", "setup.sh")
RUN_BY_APP = {RULES["variable"]: RULES["value"]}
LINE = re.compile(r"^PLANTOIR_QUESTION: (\S+) (\{.*\})$", re.MULTILINE)

NAMES_A_QUESTION = re.compile(r"^\s*(?:assert_can_ask|name_the_question) ([A-Za-z]+)\b")
#: `read` where a command stands, not the word in a sentence.
READS = re.compile(r"(?:^|[;&|{]|\$\(|\b(?:while|until|if|do|then|else|!))\s*(?:[A-Za-z_]\w*=\S*\s+)*read(?=\s+[-A-Za-z_<\"$]|\s*[;<]|$)")


def reads_typing(line: str) -> bool:
    """Whether a line of shell waits for someone to type: a `read` with a
    prompt or from the terminal, or one that is given nothing else to read."""
    code = line.strip()
    if code.startswith("#") or not READS.search(code):
        return False
    if re.search(r"\bread\s+(?:-\S+\s+)*-[a-z]*p\b", code) or "/dev/tty" in code:
        return True
    fed = "<<<" in code or re.search(r"\s-u\s*[3-9]\b", code) or re.match(r"while\b", code)
    return not fed


#: Its output is captured, so it is named where it is called.
NAMED_WHERE_IT_IS_CALLED = "prompt_for_cf_account"


def shell_lines(launcher: str) -> list:
    return (ROOT / launcher).read_text(encoding="utf-8").splitlines()


def shell_function(launcher: str, name: str) -> str:
    text = (ROOT / launcher).read_text(encoding="utf-8")
    found = re.findall(r"^" + name + r"\(\) \{\n.*?^\}\n", text, re.MULTILINE | re.DOTALL)
    assert len(found) == 1, f"{launcher} holds {name}() {len(found)} times"
    return found[0]


def python_files() -> list:
    kept = []
    for path in sorted((ROOT / "scripts").glob("*.py")):
        if not path.name.startswith("test_"):
            kept.append(path)
    return kept


def questions_named_in_python(path: Path) -> set:
    """The ids a file names, wherever it names them."""
    named = set()
    for node in ast.walk(ast.parse(path.read_text(encoding="utf-8"))):
        if not isinstance(node, ast.Call):
            continue
        called = node.func.attr if isinstance(node.func, ast.Attribute) else getattr(node.func, "id", "")
        if ast.unparse(node.func) in ("machine_line.ask", "machine_line.name_the_question") and node.args and isinstance(node.args[0], ast.Constant):
            named.add(node.args[0].value)
        if called == "prompt":
            for keyword in node.keywords:
                if keyword.arg == "question":
                    named.add(keyword.value.value)
    return named


class EveryQuestionIsNamed(unittest.TestCase):

    def test_no_python_script_reads_typing_outside_the_helper(self):
        outside = []
        for path in python_files():
            tree = ast.parse(path.read_text(encoding="utf-8"))
            allowed = set()
            for node in ast.walk(tree):
                if isinstance(node, ast.FunctionDef) and (path.name, node.name) in (
                        ("machine_line.py", "ask"), ("setup_course.py", "getch")):
                    allowed.update(id(inner) for inner in ast.walk(node))
            for node in ast.walk(tree):
                if not isinstance(node, ast.Call) or id(node) in allowed:
                    continue
                said = ast.unparse(node.func)
                typed = said in ("input", "sys.stdin.readline", "msvcrt.getwch", "msvcrt.getch",
                                 "getpass.getpass", "getpass")
                if typed or (said == "sys.stdin.read" and node.args):
                    outside.append(f"{path.name}:{node.lineno}")
        self.assertEqual([], outside, "a question nobody named")

    def test_every_question_a_launcher_asks_is_named_just_before(self):
        for launcher in SHELL:
            lines = shell_lines(launcher)
            asked = 0
            function = ""
            for number, line in enumerate(lines):
                opened = re.match(r"^([A-Za-z_]\w*)\(\) \{", line)
                if opened:
                    function = opened.group(1)
                elif line.startswith("}"):
                    function = ""
                if not reads_typing(line):
                    continue
                asked += 1
                if function == NAMED_WHERE_IT_IS_CALLED:
                    continue
                named = ""
                above = number - 1
                while above >= 0 and not named:
                    found = NAMES_A_QUESTION.match(lines[above])
                    if found:
                        named = found.group(1)
                    elif re.search(r"\bread\s+-", lines[above]) or lines[above].startswith("}"):
                        break
                    above -= 1
                with self.subTest(launcher=launcher, line=number + 1):
                    self.assertIn(named, ROWS, "a question nobody named")
                    self.assertIn(launcher, ROWS[named]["scripts"])
            self.assertGreater(asked, 0, launcher)

    def test_the_scan_knows_every_way_of_reading_typing(self):
        for line in ('read -rp "Name: " x', 'IFS= read -rsp "P: " x; echo', "read -r answer </dev/tty", "  read answer",
                     "echo Name; read -r answer", 'read -r -p "Name: " x', "read"):
            self.assertTrue(reads_typing(line), line)
        for line in ("while read -r pid; do", 'read -r a b <<<"$checked"', "while read -r -u 3 a; do",
                     "# read -rp it", 'echo "It is read once a day"', "save checks a token (read from a pipe)", 'read -r -n 1 -u 3 slot_taken'):
            self.assertFalse(reads_typing(line), line)

    def test_the_account_question_is_named_where_it_is_called(self):
        lines = shell_lines("deploy.sh")
        calls = [n for n, line in enumerate(lines) if f"$({NAMED_WHERE_IT_IS_CALLED})" in line
                 and not line.lstrip().startswith("#")]
        self.assertEqual(1, len(calls))
        self.assertIn("assert_can_ask cloudflareAccountID ", lines[calls[0] - 1])

    def test_the_contract_and_the_scripts_name_the_same_questions(self):
        named = {}
        for launcher in SHELL:
            named[launcher] = {found.group(1) for found in map(NAMES_A_QUESTION.match, shell_lines(launcher)) if found}
        for path in python_files():
            ids = questions_named_in_python(path)
            if ids:
                named[path.name] = ids
        expected = {}
        for row in ROWS.values():
            for script in row["scripts"]:
                if not script.endswith(".ps1"):
                    expected.setdefault(script, set()).add(row["id"])
        self.assertEqual(expected, named)
        self.assertEqual(len(ROWS), len(RULES["questions"]), "an id is used twice")
        self.assertEqual({"nobody", "settings", "sheet"}, set(RULES["answeredBy"]))
        for row in ROWS.values():
            self.assertIn(row["answeredBy"], RULES["answeredBy"], row["id"])

    def test_the_helper_is_one_function_in_all_three_launchers(self):
        self.assertEqual(1, len({shell_function(launcher, "name_the_question") for launcher in SHELL}))
        self.assertEqual(RULES["variable"], machine_line.RUN_BY_APP_VARIABLE)

    def test_a_launcher_stops_at_exactly_the_questions_nobody_answers(self):
        for launcher in ("deploy.sh", "preview.sh"):
            stops = set(re.search(r"^\s*([A-Za-z|]+)\) exit 3 ;;$", shell_function(launcher, "assert_can_ask"),
                                  re.MULTILINE).group(1).split("|"))
            nobody = {row["id"] for row in ROWS.values()
                      if row["answeredBy"] == "nobody" and launcher in row["scripts"]}
            self.assertEqual(nobody, stops, launcher)


@unittest.skipUnless(launcher_tests.HAS_BASH, "no bash here that can reach a scratch folder")
@unittest.skipUnless(launcher_tests.ON_A_MAC, "these are the mac's launchers")
class ALauncherRunByTheAppNamesItsQuestion(unittest.TestCase):

    def named_in(self, said: str) -> list:
        """The (id, facts) of every line, each held to its contract row."""
        found = [(question, json.loads(facts)) for question, facts in LINE.findall(said)]
        for question, facts in found:
            self.assertEqual(ROWS[question]["facts"], list(facts), question)
        return found

    def run_it(self, arguments: list, launcher: str = "deploy.sh", answer: str = "",
               by_the_app: bool = True, stubbed: bool = False, course: str = "ICS3U"):
        with tempfile.TemporaryDirectory() as tmp:
            folder = launcher_tests.a_working_folder(tmp, course=course)
            if launcher == "preview.sh":
                (folder / launcher).write_bytes((ROOT / launcher).read_bytes())
            if stubbed:
                launcher = launcher_tests.with_credentials_stubbed(folder)
            changed = RUN_BY_APP if by_the_app else {RULES["variable"]: ""}
            with mock.patch.dict(os.environ, changed):
                result = launcher_tests.run_launcher(folder, arguments, answer=answer, launcher=launcher)
            return result.returncode, result.stdout + result.stderr

    def test_the_course_code_question_stops_and_takes_no_default(self):
        for launcher in ("deploy.sh", "preview.sh"):
            with self.subTest(launcher=launcher):
                code, said = self.run_it(["ICS30", "1", "--image", "unused:tag"], launcher, answer="y\n")
                self.assertEqual(RULES["exitCode"], code, said)
                self.assertEqual([("courseCodeZero", {"course": "ICS30", "suggested": "ICS3O"})], self.named_in(said))
                self.assertNotIn("Using corrected course code", said)
                self.assertNotIn("Continuing with", said)
                self.assertNotIn("set to happen on its own", said, "a teacher is watching this run")

    def test_by_hand_the_course_code_question_is_asked_as_it_was(self):
        for launcher in ("deploy.sh", "preview.sh"):
            with self.subTest(launcher=launcher):
                code, said = self.run_it(["ICS30", "1", "--image", "unused:tag"], launcher,
                                         answer="y\n", by_the_app=False)
                self.assertNotEqual(RULES["exitCode"], code, said)
                self.assertIn("Using corrected course code: ICS3O", said)
                self.assertNotIn("PLANTOIR_QUESTION", said)

    def test_a_course_whose_own_code_ends_in_a_zero_is_not_asked_about(self):
        """S3: the folder courses/ICS30 is there, so the code is not a slip."""
        for launcher in ("deploy.sh", "preview.sh"):
            for by_the_app in (True, False):
                with self.subTest(launcher=launcher, by_the_app=by_the_app):
                    _, said = self.run_it(["ICS30", "1", "--image", "unused:tag"], launcher,
                                          by_the_app=by_the_app, course="ICS30")
                    self.assertNotIn("courseCodeZero", said)
                    self.assertNotIn("ends with zero", said)
                    self.assertNotIn("ICS3O", said)

    def test_that_course_is_not_refused_when_nobody_is_there(self):
        for launcher in ("deploy.sh", "preview.sh"):
            with self.subTest(launcher=launcher):
                _, said = self.run_it(["ICS30", "1", "--image", "unused:tag", "--non-interactive"],
                                      launcher, course="ICS30")
                self.assertNotIn("Fix course code", said)

    def test_stop_for_that_course_stops_its_own_section(self):
        """`preview.sh ICS30 1 --stop`: never asked, and the sweep is for
        ICS30, never for ICS3O. The website builder is a stand-in that says it
        is running."""
        for by_the_app in (True, False):
            with self.subTest(by_the_app=by_the_app), tempfile.TemporaryDirectory() as tmp:
                folder = launcher_tests.a_working_folder(tmp, course="ICS30")
                (folder / "courses" / "ICS30" / "course_config.json").write_text("{}", encoding="utf-8")
                text = (ROOT / "preview.sh").read_text(encoding="utf-8")
                name = 'CONTAINER_NAME="teaching-quartz-${WORKDIR_ID}"\n'
                self.assertEqual(1, text.count(name))
                stand_in = ('docker() { case "$1" in ps) echo stand-in ;; exec) cat >/dev/null; '
                            'echo "SWEPT $*" ;; esac; }\n'
                            'resolve_build_context() { printf %s ' + repr(str(ROOT)) + '; }\n')
                stop = "# -------------------- Stop mode ----------------------------------------\n"
                self.assertEqual(1, text.count(stop))
                text = text.replace(name, 'CONTAINER_NAME="stand-in"\n').replace(stop, stand_in + stop)
                (folder / "preview.sh").write_text(text, encoding="utf-8")
                with mock.patch.dict(os.environ, RUN_BY_APP if by_the_app else {RULES["variable"]: ""}):
                    result = launcher_tests.run_launcher(folder, ["ICS30", "1", "--image", "unused:tag", "--stop"],
                                                         launcher="preview.sh")
                said = result.stdout + result.stderr
                self.assertEqual(0, result.returncode, said)
                self.assertNotIn("courseCodeZero", said)
                self.assertIn("SWEPT exec -i stand-in", said)
                self.assertIn("--course ICS30 --section 1", said)
                self.assertNotIn("ICS3O", said)

    def test_the_refusal_sends_nobody_to_plantoir_to_answer_it(self):
        """Nothing there answers it any more, so it says no such thing."""
        for launcher in ("deploy.sh", "preview.sh"):
            with self.subTest(launcher=launcher):
                code, said = self.run_it(["ICS30", "1", "--image", "unused:tag", "--non-interactive"], launcher)
                self.assertEqual(RULES["exitCode"], code)
                self.assertIn("Fix course code to 'ICS3O'?", said)
                self.assertNotIn("where you can answer it", said)

    def test_the_account_questions_are_named(self):
        netlify = ["ICS3U", "1", "--image", "unused:tag"]
        cloudflare = netlify + ["--target", "cloudflare"]
        for question, arguments, stubbed in (("netlifyToken", netlify, False),
                                             ("cloudflareToken", cloudflare, False),
                                             ("cloudflareAccountID", cloudflare, True)):
            with self.subTest(question=question):
                code, said = self.run_it(arguments, stubbed=stubbed)
                self.assertEqual([(question, {})], self.named_in(said))
                self.assertNotEqual(RULES["exitCode"], code, "a sheet answers it, so it is asked")
                _, by_hand = self.run_it(arguments, stubbed=stubbed, by_the_app=False)
                self.assertNotIn("PLANTOIR_QUESTION", by_hand)

    def test_under_non_interactive_it_is_named_and_refused(self):
        code, said = self.run_it(["ICS3U", "1", "--image", "unused:tag", "--non-interactive"])
        self.assertEqual(RULES["exitCode"], code)
        self.assertEqual([("netlifyToken", {})], self.named_in(said))
        self.assertIn(launcher_tests.REFUSAL_HEADLINE, said)

    def test_the_settings_token_question_stops_on_a_terminal(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = launcher_tests.a_working_folder(tmp)
            with mock.patch.dict(os.environ, RUN_BY_APP):
                code, said = launcher_tests.run_token_mode_on_a_terminal(folder, ["save", "--target", "netlify"])
        self.assertEqual(RULES["exitCode"], code, said)
        self.assertEqual([("settingsToken", {})], self.named_in(said.replace("\r", "")))
        self.assertNotIn("Paste the token: ", said)

    def run_shell(self, text: str, answers: str, by_the_app: bool):
        environment = dict(os.environ)
        environment.pop(RULES["variable"], None)
        if by_the_app:
            environment.update(RUN_BY_APP)
        with tempfile.TemporaryDirectory() as tmp:
            script = Path(tmp) / "lifted.sh"
            script.write_text(text, encoding="utf-8")
            result = subprocess.run(["bash", str(script)], input=answers.encode(), capture_output=True,
                                    timeout=60, env=environment)
        return result.returncode, (result.stdout + result.stderr).decode("utf-8")

    def test_the_plans_username_and_password_are_named_at_every_try(self):
        lifted = "set -euo pipefail\nNON_INTERACTIVE=false\nCOURSE_CODE='AP CALC'\n"
        for name in ("name_the_question", "assert_can_ask", "ask_for_the_plan_credential"):
            lifted += shell_function("deploy.sh", name)
        lifted += 'ask_for_the_plan_credential\n[[ "$PLAN_CRED" == "colleagues: a long one " ]] && echo TAKEN\n'
        answers = "two words\ncolleagues\nshort\n a long one \n"
        code, said = self.run_shell(lifted, answers, by_the_app=True)
        self.assertEqual(0, code, said)
        self.assertIn("TAKEN", said)
        self.assertEqual(["unitPlanUsername"] * 2 + ["unitPlanPassword"] * 2,
                         [question for question, _ in self.named_in(said)])
        self.assertEqual({"course": "AP CALC"}, self.named_in(said)[0][1])
        code, said = self.run_shell(lifted, answers, by_the_app=False)
        self.assertIn("TAKEN", said)
        self.assertNotIn("PLANTOIR_QUESTION", said)

    def ask_on_a_terminal(self, answers: dict) -> tuple:
        """Runs the real question on a real terminal and types each answer the
        moment the words before it appear, as the app does (#1019). What the
        terminal showed, and whether it shows typing afterwards."""
        import pty

        script = "set -euo pipefail\nNON_INTERACTIVE=false\nCOURSE_CODE=SNC2D\n"
        for name in ("name_the_question", "assert_can_ask", "ask_for_the_plan_credential"):
            script += shell_function("deploy.sh", name)
        script += "ask_for_the_plan_credential\n"
        script += '[[ "$PLAN_CRED" == "colleagues: a long one " ]] && echo TAKEN\n'
        environment = {"PATH": "/usr/bin:/bin", **RUN_BY_APP}
        ours, theirs = pty.openpty()
        # The outer shell outlives the questions and says how they left things.
        outer = '/bin/bash -c "$0"; echo; stty -a'
        process = subprocess.Popen(
            ["/bin/bash", "-c", outer, script], env=environment, stdin=theirs, stdout=theirs, stderr=theirs,
            start_new_session=True)
        os.close(theirs)
        shown = b""
        waiting = dict(answers)
        # Words that never come must fail the test, never hold it for ever.
        limit = 20
        ran_out = False
        end = time.monotonic() + limit
        while True:
            if not select.select([ours], [], [], max(0, end - time.monotonic()))[0]:
                ran_out = True
                os.killpg(process.pid, signal.SIGKILL)
                break
            try:
                chunk = os.read(ours, 65536)
            except OSError:
                break
            if not chunk:
                break
            shown += chunk
            for words in list(waiting):
                if words in shown:
                    os.write(ours, waiting.pop(words))
        process.wait()
        os.close(ours)
        if ran_out:
            self.fail(f"the questions still waited after {limit} seconds; not seen: "
                      f"{[words.decode() for words in waiting]}; shown: {shown.decode('utf-8', 'replace')!r}")
        said = shown.decode("utf-8")
        return said, "echo" in said.replace(";", " ").split()

    @unittest.skipUnless(os.path.exists("/usr/bin/security"), "deploy.sh is the Mac's")
    def test_a_password_typed_the_moment_it_is_asked_for_never_shows(self):
        answers = {b"Choose a username for": b"colleagues\n", b"Choose a password for": b" a long one \n"}
        for _ in range(60):
            shown, shows_typing = self.ask_on_a_terminal(answers)
            self.assertIn("TAKEN", shown)
            self.assertNotIn("a long one", shown)
            self.assertNotIn("colleagues\r", shown)
            self.assertTrue(shows_typing, "the next question's answer would not show")

    def test_the_no_backup_question_stops(self):
        text = (ROOT / "setup.sh").read_text(encoding="utf-8")
        block = re.search(r"^# Only test for --no-backup.*?^fi\n", text, re.MULTILINE | re.DOTALL).group(0)
        lifted = shell_function("setup.sh", "name_the_question") + "PASSTHRU_ARGS=(--no-backup)\n" + block
        code, said = self.run_shell(lifted, "yes\n", by_the_app=True)
        self.assertEqual(RULES["exitCode"], code, said)
        self.assertEqual([("noBackup", {})], self.named_in(said))
        self.assertNotIn("Proceeding without backup", said)
        code, said = self.run_shell(lifted, "yes\n", by_the_app=False)
        self.assertEqual(0, code, said)
        self.assertIn("Proceeding without backup", said)
        self.assertNotIn("PLANTOIR_QUESTION", said)

    def test_a_fact_with_quotes_in_it_is_still_json(self):
        awkward = 'A"B\\C é'
        lifted = shell_function("deploy.sh", "name_the_question") + "name_the_question courseCodeZero course '" + \
            awkward + "' suggested $'x\\ny'\n"
        _, said = self.run_shell(lifted, "", by_the_app=True)
        self.assertEqual([("courseCodeZero", {"course": awkward, "suggested": "xy"})], self.named_in(said))

    def test_the_variable_reaches_the_scripts_in_the_website_builder(self):
        carried = '-e PLANTOIR_RUN_BY_APP="${PLANTOIR_RUN_BY_APP:-}"'
        self.assertEqual(2, (ROOT / "deploy.sh").read_text(encoding="utf-8").count(carried))
        self.assertEqual(1, (ROOT / "setup.sh").read_text(encoding="utf-8").count(carried))


class APythonScriptRunByTheAppNamesItsQuestion(unittest.TestCase):

    def said_by(self, act, answers: list, by_the_app: bool = True):
        """What `act` printed, each question as it was put, and its result."""
        waiting = list(answers)
        said = io.StringIO()

        def answered(words=""):
            print(words)
            return waiting.pop(0)

        changed = RUN_BY_APP if by_the_app else {RULES["variable"]: ""}
        with mock.patch.dict(os.environ, changed), mock.patch("builtins.input", answered), \
                mock.patch("sys.stdin.isatty", return_value=True), contextlib.redirect_stdout(said):
            result = act()
        self.assertEqual([], waiting, "an answer was never asked for")
        return said.getvalue(), result

    def check(self, act, answers: list, expected: list):
        said, by_the_app = self.said_by(act, answers)
        self.assertEqual(expected, [(question, json.loads(facts)) for question, facts in LINE.findall(said)])
        for question, facts in expected:
            self.assertEqual(ROWS[question]["facts"], list(facts))
        said_by_hand, by_hand = self.said_by(act, answers, by_the_app=False)
        self.assertEqual(LINE.sub("", said).replace("\n", ""), said_by_hand.replace("\n", ""),
                         "by hand, the same words without the line")
        self.assertEqual(by_hand, by_the_app)

    def test_the_last_name(self):
        with mock.patch.object(deploy, "load_teacher_last_name", return_value=None), \
                mock.patch.object(deploy, "save_teacher_last_name"):
            self.check(deploy.get_or_prompt_teacher_last_name, ["12", "Quillfeather"],
                       [("teacherSurname", {}), ("teacherSurname", {})])

    def test_what_is_printed_above_them_is_what_the_sheets_say(self):
        """The deploy's own lines use the sheets' ruled words (318.1, 316),
        and never "surname"."""
        words = contracts.section("shared-rules", "websiteAddress")["words"]
        with mock.patch.object(deploy, "load_teacher_last_name", return_value=None), \
                mock.patch.object(deploy, "save_teacher_last_name"):
            said, _ = self.said_by(deploy.get_or_prompt_teacher_last_name, ["Quillfeather"])
        for key in ("lastNameOnlyTitle", "lastNameOnlyExplanation", "lastNameNote"):
            self.assertIn(words[key], said.splitlines(), key)
        self.assertNotIn("surname", LINE.sub("", said).lower())

        def act():
            with mock.patch.object(deploy, "netlify_api", side_effect=[RuntimeError("taken"), {"id": "1"}]):
                return deploy.maybe_create_netlify_site_simple("t", None, "ICS3U", "2", "quillfeather")
        with mock.patch.object(deploy, "suggest_site_base", return_value="ics3u-s2"), \
                mock.patch.object(deploy, "_is_netlify_name_conflict", return_value=True):
            said, _ = self.said_by(act, ["", ""])
        self.assertIn("⚠️ " + words["takenTitle"], said.splitlines())

    def test_the_website_address_and_one_already_taken(self):
        with mock.patch.object(deploy, "suggest_site_base", return_value="ics3u-s2"), \
                mock.patch.object(deploy, "_is_netlify_name_conflict", return_value=True):
            def act():
                with mock.patch.object(deploy, "netlify_api", side_effect=[RuntimeError("taken"), {"id": "1"}]):
                    return deploy.maybe_create_netlify_site_simple("t", None, "ICS3U", "2", "quillfeather")
            self.check(act, ["", ""],
                       [("siteName", {"suggested": "ics3u-s2"}),
                        ("siteNameConflict", {"taken": "ics3u-s2", "suggested": "ics3u-s2-01"})])

    def test_a_name_taken_on_github(self):
        self.check(lambda: deploy.ask_for_another_repository_name(["ics3u-s2"]), [""],
                   [("repositoryNameConflict", {"taken": "ics3u-s2", "suggested": "ics3u-s2-2"})])

    def test_the_plans_lists(self):
        tree = ast.parse((ROOT / "scripts" / "share_plan.py").read_text(encoding="utf-8"))
        asked = [node for node in ast.walk(tree) if isinstance(node, ast.Call)
                 and ast.unparse(node.func) == "machine_line.ask"]
        self.assertEqual(1, len(asked))
        self.assertEqual("unitPlanLists", asked[0].args[0].value)
        self.assertEqual(ROWS["unitPlanLists"]["facts"], [keyword.arg for keyword in asked[0].keywords])
        self.assertIs(machine_line, share_plan.machine_line)

    def test_new_courses_questions_all_go_by_one_name(self):
        self.check(lambda: setup_course.prompt_with_default("Enter header font family", "Lato"), [""],
                   [("newCourseSettings", {"asks": "Enter header font family [Default: Lato]:"})])


if __name__ == "__main__":
    unittest.main()

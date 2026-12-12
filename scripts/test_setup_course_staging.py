#!/usr/bin/env python3
"""
A new course, or the example course, is built whole inside a hidden staging
folder the app made, and nothing else in courses/ is written (GitHub issue
#899, U4c row 6). The app then takes the folder in by one rename, as one Undo
step.

The cases are deserialised from `contracts/course-management.json` ->
courseCode.setupNewCourseIntoStaging, never retyped. Each one drives the REAL
setup in-process, the way scripts/test_setup_course_reference_staging.py
does: `input` and `setup_course.getch` are replaced so every prompt is
answered with Return, COURSES_DIR is pointed at a temporary folder, and
QUARTZ_DIR at a folder that does not exist. No terminal, pty or Docker is
needed; verify.sh runs it on the mac host and Windows' PythonToolchainTests
discovers it.

Every case starts from the same working folder: a LIVE courses/ICS3U (and,
where the case says so, a live courses/EXC2O). Afterwards everything in
courses/ outside the staging folder is compared byte for byte with how it
started.

Run with:

    python3 scripts/test_setup_course_staging.py
"""
import builtins
import contextlib
import hashlib
import io
import json
import os
import shutil
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import contracts  # noqa: E402
import setup_course  # noqa: E402
import toolchain_paths  # noqa: E402

REPOSITORY = Path(__file__).resolve().parent.parent

# A run that asks more than this has stopped accepting Return somewhere.
MOST_PROMPTS = 300


class RunStopped(BaseException):
    """Stands for the run being killed part way: no `except Exception` in
    setup catches it, as none would catch the process ending."""


def tree_manifest(root: Path) -> dict:
    """Every file and folder under root, with a digest of each file."""
    manifest = {}
    for path in sorted(root.rglob("*")):
        relative = str(path.relative_to(root))
        if path.is_symlink():
            manifest[relative] = "link:" + os.readlink(path)
        elif path.is_dir():
            manifest[relative] = "folder"
        else:
            manifest[relative] = hashlib.sha1(path.read_bytes()).hexdigest()
    return manifest


def outside_the_folder(manifest: dict, folder_name: str) -> dict:
    """The entries of a courses/ manifest that are not the staging folder's."""
    kept = {}
    for name, digest in manifest.items():
        if name == folder_name or name.startswith(folder_name + os.sep):
            continue
        kept[name] = digest
    return kept


def course_settings(code: str, kind: str) -> dict:
    """What the app writes into the staging folder before the run."""
    settings = {
        "course_code": code,
        "course_name": "A new course",
        "num_sections": 2,
        "section_numbers": [1, 2],
        "prepopulate_example_content": True,
        "include_curriculum_pages": True,
        "use_skeleton": False,
        "deploy_target": "cloudflare_pages",
    }
    if kind == "reference":
        settings["kept_for_reference"] = True
        settings["reference_school_year"] = 2026
    return settings


class SetupNewCourseIntoStaging(unittest.TestCase):

    @classmethod
    def setUpClass(cls):
        repo_contracts = REPOSITORY / "contracts"
        if repo_contracts.is_dir():
            toolchain_paths.CONTRACTS_DIR = repo_contracts
        contracts.reset_cache()
        cls.rule = contracts.section("course-management", "courseCode", "setupNewCourseIntoStaging")
        cls.refused = contracts.section("course-management", "courseCode", "setupIntoStaging")["said"]["refused"]

    # MARK: - The working folder

    def make_working_folder(self, live_example: bool = False) -> Path:
        temporary = Path(tempfile.mkdtemp(prefix="plantoir-staging-"))
        self.addCleanup(shutil.rmtree, temporary, True)
        courses = temporary / "courses"
        live = courses / "ICS3U"
        (live / "section1").mkdir(parents=True)
        (live / "course_config.json").write_text(json.dumps({
            "course_code": "ICS3U",
            "course_name": "The live course",
            "num_sections": 1,
            "section_numbers": [1],
            "deploy_target": "cloudflare_pages",
        }, indent=2) + "\n", encoding="utf-8")
        (live / "section1" / "index.md").write_text(
            "---\ntitle: Live front page\npublish: true\n---\nTaught this year.\n", encoding="utf-8")
        if live_example:
            example = courses / "EXC2O"
            example.mkdir()
            (example / "course_config.json").write_text(
                json.dumps({"course_code": "EXC2O"}) + "\n", encoding="utf-8")
            (example / "Mine.md").write_text("The teacher's own example.\n", encoding="utf-8")
        return temporary

    def stage(self, courses: Path, case: dict) -> None:
        staging = courses / case["folder"]
        staging.mkdir()
        if case["settings"] == "none":
            return
        settings = course_settings(case["code"], case["settings"])
        (staging / "course_config.json").write_text(
            json.dumps(settings, indent=2) + "\n", encoding="utf-8")

    # MARK: - Running setup

    def with_setup_redirected(self, temporary: Path, action, answer_code=None, install=None):
        """Runs action() with setup pointed at the temporary working folder;
        returns (exit code or None, result, output, prompts)."""
        original_courses = toolchain_paths.COURSES_DIR
        original_quartz = toolchain_paths.QUARTZ_DIR
        original_input = builtins.input
        original_getch = setup_course.getch
        original_install = setup_course.install_example_content
        prompts = []

        def answer(prompt: str = "") -> str:
            prompts.append(str(prompt))
            if len(prompts) > MOST_PROMPTS:
                raise RuntimeError("setup kept asking; it is looping")
            if answer_code is not None and "enter the course code" in str(prompt).lower():
                return answer_code
            return ""

        def press_return() -> str:
            return "ENTER"

        toolchain_paths.COURSES_DIR = temporary / "courses"
        toolchain_paths.QUARTZ_DIR = temporary / "no-quartz-here"
        builtins.input = answer
        setup_course.getch = press_return
        if install is not None:
            setup_course.install_example_content = install
        output = io.StringIO()
        exit_code = None
        result = None
        try:
            with contextlib.redirect_stdout(output):
                result = action()
        except SystemExit as stopped:
            exit_code = stopped.code
        finally:
            toolchain_paths.COURSES_DIR = original_courses
            toolchain_paths.QUARTZ_DIR = original_quartz
            builtins.input = original_input
            setup_course.getch = original_getch
            setup_course.install_example_content = original_install
        return exit_code, result, output.getvalue(), prompts

    def run_case(self, temporary: Path, case: dict):
        courses = temporary / "courses"
        mode = case["mode"]

        def action():
            if mode == "course":
                return setup_course.setup_course(staging_folder=case["folder"])
            if mode == "example":
                return setup_course.install_example_course_noninteractive(
                    courses, staging_folder=case["folder"])
            if mode == "plainCourse":
                return setup_course.setup_course(no_backup=True)
            if mode == "plainExample":
                return setup_course.install_example_course_noninteractive(courses)
            raise AssertionError("unknown mode " + mode)

        return self.with_setup_redirected(temporary, action, answer_code=case.get("code"))

    # MARK: - Tests

    def test_the_contract_has_its_cases(self):
        expectations = set()
        modes = set()
        for case in self.rule["cases"]:
            expectations.add(case["expect"])
            modes.add(case["mode"])
        self.assertGreaterEqual(len(self.rule["cases"]), 7)
        self.assertEqual(expectations, {"setUp", "refused", "exampleInstalled", "unchanged"})
        self.assertEqual(modes, {"course", "example", "plainCourse", "plainExample"})

    def test_the_refusal_is_the_reference_doors_sentence(self):
        self.assertEqual(setup_course.REFERENCE_STAGING_REFUSED, self.refused)

    def test_the_flag_is_read_from_the_command_line(self):
        original_argv = sys.argv
        sys.argv = ["setup_course.py", "--install-example", "--staging-folder", ".plantoir-importing-x"]
        try:
            arguments = setup_course.parse_args()
        finally:
            sys.argv = original_argv
        self.assertEqual(arguments.staging_folder, ".plantoir-importing-x")
        self.assertTrue(arguments.install_example)

    def test_every_case(self):
        for case in self.rule["cases"]:
            with self.subTest(case["name"]):
                temporary = self.make_working_folder(live_example=case.get("liveExample", False))
                courses = temporary / "courses"
                if case["mode"] in ("course", "example"):
                    self.stage(courses, case)
                courses_before = tree_manifest(courses)
                outside_before = tree_manifest(temporary)

                exit_code, result, output, prompts = self.run_case(temporary, case)

                self.assertFalse((temporary / "no-quartz-here").exists())
                expect = case["expect"]

                if expect == "unchanged":
                    self.check_unchanged(case, courses, exit_code, result, output)
                    continue

                for prompt in prompts:
                    self.assertNotIn("enter the course code", prompt.lower(),
                                     "the code prompt was asked")
                    self.assertNotIn("install the example course", prompt.lower(),
                                     "the Example Course offer was asked")
                self.assertFalse((courses / "_backups").exists(), "a backup was made")
                folder = case["folder"]
                self.assertEqual(outside_the_folder(tree_manifest(courses), folder),
                                 outside_the_folder(courses_before, folder),
                                 "something in courses/ outside the staging folder changed")

                if expect == "refused":
                    if case["mode"] == "course":
                        self.assertEqual(exit_code, 1, output)
                    else:
                        self.assertIsNone(exit_code, output)
                        self.assertFalse(result, output)
                    self.assertIn(self.refused, output)
                    self.assertEqual(tree_manifest(temporary), outside_before,
                                     "a refused run wrote something")
                    continue

                staging = courses / folder
                if expect == "setUp":
                    self.assertIsNone(exit_code, output)
                    code = case["code"]
                    self.assertIn(f"Course '{code}' set up successfully", output)
                    self.assertIn(f"You can preview {code}, section 1", output)
                    self.assertIn(f"You can deploy {code}, section 2", output)
                    self.assertNotIn(folder + ",", output, "a command names the hidden folder")
                    # Show details prints this transcript; a teacher reads
                    # where the course will land, never the hidden folder.
                    self.assertNotIn(folder, output, "a line names the hidden folder")
                    landing = courses / code
                    self.assertIn(f"set up successfully at: {landing}\n", output)
                    self.assertIn(f"   {landing / 'Media'}\n", output)
                    self.assertIn(f"Obsidian defaults installed to {landing / '.obsidian'} (", output)
                    self.assertTrue((staging / "section1" / "index.md").is_file())
                    self.assertTrue((staging / "section2").is_dir())
                    self.assertTrue((staging / "Media").is_dir())
                    written = json.loads((staging / "course_config.json").read_text(encoding="utf-8"))
                    self.assertEqual(written.get("course_code"), code)
                    self.assertNotIn("kept_for_reference", written)
                    self.assertFalse((courses / code).exists(), "the course was built under its code")
                    continue

                self.assertEqual(expect, "exampleInstalled")
                self.assertIsNone(exit_code, output)
                self.assertTrue(result, output)
                written = json.loads((staging / "course_config.json").read_text(encoding="utf-8"))
                printed = None
                for line in output.splitlines():
                    if line.startswith("EXAMPLE_COURSE_CODE="):
                        printed = line[len("EXAMPLE_COURSE_CODE="):]
                self.assertIsNotNone(printed, output)
                self.assertEqual(written.get("course_code"), printed)
                self.assertTrue((staging / ".obsidian").is_dir(), "no Obsidian defaults in the staged example")
                self.assertNotIn(folder, output, "a line names the hidden folder")
                landing = courses / printed
                self.assertIn(f"Example Course installed to: {landing}\n", output)
                self.assertIn(f"Obsidian defaults installed to {landing / '.obsidian'} (", output)
                self.assertGreater(len(list(staging.rglob("*.md"))), 5)
                if case["exampleCode"] == "EXC2O":
                    self.assertEqual(printed, "EXC2O")
                    self.assertFalse((courses / "EXC2O").exists(), "the example was copied under its code")
                else:
                    self.assertNotEqual(printed, "EXC2O")
                    self.assertTrue(printed.endswith("2O"), printed)
                    self.assertFalse((courses / printed).exists())

    def check_unchanged(self, case: dict, courses: Path, exit_code, result, output: str):
        self.assertIsNone(exit_code, output)
        if case["mode"] == "plainCourse":
            code = case["code"]
            self.assertTrue((courses / code / "section1" / "index.md").is_file())
            self.assertIn(f"You can preview {code}, section 1", output)
            return
        self.assertTrue(result, output)
        code = case["exampleCode"]
        self.assertIn(f"EXAMPLE_COURSE_CODE={code}", output)
        written = json.loads((courses / code / "course_config.json").read_text(encoding="utf-8"))
        self.assertEqual(written.get("course_code"), code)

    def test_a_run_stopped_part_way_writes_nothing_outside_the_folder(self):
        """A run killed while the pages go in leaves courses/ untouched apart
        from the staging folder, which the app removes."""
        case = {"folder": ".plantoir-importing-ICS4U-1", "settings": "live", "code": "ICS4U"}
        temporary = self.make_working_folder()
        courses = temporary / "courses"
        self.stage(courses, case)
        courses_before = tree_manifest(courses)

        def install_that_stops(*arguments, **keywords):
            raise RunStopped()

        stopped = False
        try:
            self.with_setup_redirected(
                temporary,
                lambda: setup_course.setup_course(staging_folder=case["folder"]),
                install=install_that_stops)
        except RunStopped:
            stopped = True
        self.assertTrue(stopped, "the stand-in for the kill was never reached")
        self.assertEqual(outside_the_folder(tree_manifest(courses), case["folder"]),
                         outside_the_folder(courses_before, case["folder"]))
        self.assertFalse((courses / "ICS4U").exists())
        self.assertFalse((courses / "_backups").exists())


if __name__ == "__main__":
    unittest.main()

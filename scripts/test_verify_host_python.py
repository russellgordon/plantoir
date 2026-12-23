#!/usr/bin/env python3
"""
`verify.sh` refuses a python3 older than 3.10 before it runs a test (#935).

The shared scripts use Python 3.10's syntax, and macOS's own python3 is 3.9:
a second Mac's first run failed a dozen tests for that one reason. The check
is cut out of the repository's `verify.sh` between its HOST PYTHON markers,
not retyped, and run under bash with a python3 on PATH that answers as the
version a case names.

**Windows.** Skipped where there is no bash that can run a program;
`verify.sh` is a mac gate and Windows has nothing to mirror.

Pure stdlib, and written so 3.9 can run it. Run with:

    python3 scripts/test_verify_host_python.py
"""

import shlex
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

sys.dont_write_bytecode = True

from test_deploy_sh_questions import HAS_BASH, REPOSITORY_ROOT

BASH = "/bin/bash" if Path("/bin/bash").exists() else "bash"
CALL = "\nrequire_host_python\n"


def the_script() -> str:
    return (REPOSITORY_ROOT / "verify.sh").read_text(encoding="utf-8")


def the_check() -> str:
    text = the_script()
    start = text.find("# >>> HOST PYTHON >>>")
    end = text.find("# <<< HOST PYTHON <<<")
    if start < 0 or end < 0:
        raise AssertionError("verify.sh has no HOST PYTHON markers")
    return text[start:end]


@unittest.skipUnless(HAS_BASH, "no bash here that can run a program")
class TheHostPython(unittest.TestCase):

    def setUp(self):
        self.scratch = tempfile.TemporaryDirectory()
        self.addCleanup(self.scratch.cleanup)
        self.folder = Path(self.scratch.name)

    def run_with(self, version):
        """The check with a python3 that says it is `version`, or with none."""
        if version is not None:
            stand_in = self.folder / "python3"
            # This Python, told it is another version, runs what it is handed.
            pretend = "import sys; sys.version_info = %r; exec(sys.argv[1])" % (version,)
            stand_in.write_text("#!/bin/sh\nexec %s -c %s \"$2\"\n"
                                % (shlex.quote(sys.executable), shlex.quote(pretend)), encoding="utf-8")
            stand_in.chmod(0o755)
        return subprocess.run(
            [BASH, "-c", "set -euo pipefail\n" + the_check() + CALL + "echo WENT ON\n"],
            env={"PATH": str(self.folder)}, capture_output=True, timeout=60)

    def test_an_older_python_is_refused_in_plain_words(self):
        for version in ((3, 9, 6), (2, 7, 18)):
            with self.subTest(version=version):
                result = self.run_with(version)
                said = result.stdout.decode("utf-8")
                self.assertEqual(result.returncode, 1, said + result.stderr.decode("utf-8"))
                self.assertIn("needs Python 3.10 or later", said)
                self.assertIn("%d.%d.%d" % version, said)
                self.assertIn(str(self.folder / "python3"), said)
                self.assertNotIn("WENT ON", said)

    def test_a_new_enough_python_is_named_and_the_run_goes_on(self):
        for version in ((3, 10, 0), (3, 14, 4), (4, 0, 0)):
            with self.subTest(version=version):
                result = self.run_with(version)
                said = result.stdout.decode("utf-8")
                self.assertEqual(result.returncode, 0, said + result.stderr.decode("utf-8"))
                self.assertIn("Python %d.%d.%d: %s" % (version + (self.folder / "python3",)), said)
                self.assertIn("WENT ON", said)

    def test_no_python_at_all_is_refused(self):
        result = self.run_with(None)
        said = result.stdout.decode("utf-8")
        self.assertEqual(result.returncode, 1, said + result.stderr.decode("utf-8"))
        self.assertIn("there is no python3", said)
        self.assertNotIn("WENT ON", said)

    def test_it_is_asked_before_the_lock_and_any_test(self):
        text = the_script()
        asked = text.find(CALL)
        self.assertGreater(asked, 0, "verify.sh never checks its python3")
        self.assertLess(text.find("if [[ ! -t 0 ]]"), asked, "the terminal check should come first")
        self.assertLess(asked, text.find("\ntake_verify_lock\n"), "the python3 check should come before the lock")
        self.assertLess(asked, text.find(">/tmp/verify_"), "a test runs before the python3 check")


if __name__ == "__main__":
    unittest.main(verbosity=2)

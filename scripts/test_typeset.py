#!/usr/bin/env python3
"""
A .tex file made into a PDF, and a page of a PDF into a picture, for an
outside assistant (#1254). Two halves:

  - scripts/typeset.py, the program in the website builder, with stand-ins for
    Tectonic and Poppler: what it says, and that it never asks for the network;
  - setup.sh's MATERIALS BLOCK, lifted whole and run against a stand-in
    `docker`, so no website builder is started: where the PDF lands, and what
    is said when it does not. Skipped on Windows, which has no such launcher.

The words are contracts/assist-cases.json -> outsideAssistantTools.materials.

    python3 scripts/test_typeset.py
"""
import contextlib
import io
import os
import re
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest import mock

SCRIPTS = Path(__file__).resolve().parent
ROOT = SCRIPTS.parent
sys.path.insert(0, str(SCRIPTS))
os.environ.setdefault("PLANTOIR_CONTRACTS_DIR", str(ROOT / "contracts"))
import contracts  # noqa: E402
import typeset  # noqa: E402

RULE = contracts.load("assist-cases.json")["outsideAssistantTools"]["materials"]
SAYS = RULE["says"]


class ProgramTests(unittest.TestCase):

    def setUp(self):
        self.place = tempfile.TemporaryDirectory()
        self.addCleanup(self.place.cleanup)
        self.folder = Path(self.place.name) / "Materials"
        (self.folder / "Unit 1").mkdir(parents=True)
        (self.folder / "Unit 1" / "Warm Up.tex").write_text("x", encoding="utf-8")
        (self.folder / "Set.pdf").write_bytes(b"%PDF")
        (self.folder.parent / "outside.tex").write_text("x", encoding="utf-8")
        self.commands = []
        self.pages = "Pages:           3\n"
        self.tectonic_says = ""
        self.tectonic_ends = 0
        self.stuck = ""
        self.picture_fails = False

    def stand_in(self, command, **settings):
        self.commands.append((command, settings))
        program = Path(command[0]).stem
        if program == "tectonic":
            if self.tectonic_ends is None:
                self.assertIn("timeout", settings, "it would be waited for without end")
                raise subprocess.TimeoutExpired(command, settings["timeout"])
            if self.tectonic_ends == 0:
                out = Path(command[command.index("--outdir") + 1])
                (out / "texput.pdf").write_bytes(b"THE PDF")
            return SimpleNamespace(returncode=self.tectonic_ends, stdout=self.tectonic_says.encode("utf-8"))
        self.assertIn("timeout", settings, f"{program} would be waited for without end")
        if program == self.stuck:
            raise subprocess.TimeoutExpired(command, settings["timeout"])
        if program == "pdfinfo":
            return SimpleNamespace(returncode=0 if self.pages else 1, stdout=self.pages)
        if self.picture_fails:
            raise subprocess.CalledProcessError(1, command)
        Path(command[-1] + ".png").write_bytes(b"THE PICTURE")
        return SimpleNamespace(returncode=0, stdout="")

    def run_it(self, *arguments):
        """(exit code, what came out, the lines said)"""
        out = SimpleNamespace(buffer=io.BytesIO())
        said = io.StringIO()
        with mock.patch.object(typeset.subprocess, "run", self.stand_in), \
                mock.patch.object(typeset.sys, "stdout", out), contextlib.redirect_stderr(said):
            code = typeset.main(["--shown-folder", "/Users/t/Materials", "--", *arguments])
        lines = []
        for line in said.getvalue().splitlines():
            self.assertTrue(line.startswith(RULE["saidAfter"]), line)
            lines.append(line[len(RULE["saidAfter"]):])
        return code, out.buffer.getvalue(), lines

    def test_a_tex_file_comes_out_as_a_pdf_with_its_pages_counted(self):
        code, out, said = self.run_it("pdf", str(self.folder), "Unit 1/Warm Up.tex")
        self.assertEqual((code, out), (0, b"THE PDF"))
        shown = str(Path("Unit 1/Warm Up.pdf"))
        self.assertEqual(said, [SAYS["made"].format(pdf=shown, folder="/Users/t/Materials", pages=3)])

    def test_tectonic_uses_only_what_it_has_and_reads_beside_the_file(self):
        self.run_it("pdf", str(self.folder), "Unit 1/Warm Up.tex")
        command, settings = self.commands[0]
        self.assertIn("--only-cached", command)
        self.assertEqual(Path(settings["cwd"]), self.folder / "Unit 1")
        self.assertIn("shell-escape", command)
        # On standard input: minted stops on a job name with a space in it.
        self.assertEqual((command[-1], settings["input"]), ("-", b"x"))
        self.assertNotIn(str(self.folder), command[command.index("--outdir") + 1])

    def test_warnings_about_the_page_are_passed_on(self):
        self.pages = "Pages: 1\n"
        self.tectonic_says = (
            "warning: texput.tex:12: Overfull \\hbox (9.0pt too wide)\nwarning: texput.tex:12: Overfull \\hbox (9.0pt too wide)\n"
            "warning: texput.tex:14: Underfull \\hbox (badness 1394)\n"
            "warning: simplekv.tex:2: Invalid UTF-8\nwarning: could not represent character \"x\" (0x78) in font \"F\"\n"
        )
        _, _, said = self.run_it("pdf", str(self.folder), "Unit 1/Warm Up.tex")
        self.assertEqual(said[0], SAYS["madeOnePage"].format(pdf=str(Path("Unit 1/Warm Up.pdf")), folder="/Users/t/Materials"))
        self.assertEqual(said[1:], [
            SAYS["warningsLead"],
            SAYS["warningLine"].format(warning="Warm Up.tex:12: Overfull \\hbox (9.0pt too wide)"),
            SAYS["warningLine"].format(warning="could not represent character \"x\" (0x78) in font \"F\""),
        ])

    def test_an_error_in_the_file_is_said_in_tectonics_own_line(self):
        self.tectonic_ends = 1
        cases = (
            ("error: texput.tex:3: Undefined control sequence\nerror: halted on potentially-recoverable error as specified\n",
             "Warm Up.tex:3: Undefined control sequence"),
            ("error: something bad happened inside XeTeX, but no output was logged\n"
             "error: the XeTeX engine had an unrecoverable error\ncaused by: failed to create linebreak iterator, status=2\n",
             "failed to create linebreak iterator, status=2"),
        )
        for printed, line in cases:
            self.tectonic_says = printed
            code, out, said = self.run_it("pdf", str(self.folder), "Unit 1/Warm Up.tex")
            self.assertEqual((code, out), (1, b""))
            self.assertEqual(said, [SAYS["texError"].format(file="Unit 1/Warm Up.tex", line=line)])

    def test_a_page_that_never_ends_is_stopped(self):
        self.tectonic_ends = None
        code, _, said = self.run_it("pdf", str(self.folder), "Unit 1/Warm Up.tex")
        self.assertEqual((code, said), (1, [SAYS["tookTooLong"].format(file="Unit 1/Warm Up.tex", minutes=5)]))

    def test_one_stopped_for_its_memory_and_one_that_says_nothing(self):
        for ends, key in ((-9, "neededTooMuchMemory"), (1, "couldNotFinish")):
            self.tectonic_ends = ends
            code, out, said = self.run_it("pdf", str(self.folder), "Unit 1/Warm Up.tex")
            self.assertEqual((code, out, said), (1, b"", [SAYS[key].format(file="Unit 1/Warm Up.tex")]))

    def test_a_picture_that_cannot_be_made_is_said(self):
        words = [SAYS["noPictureOfPage"].format(file="Set.pdf", page=2)]
        self.picture_fails = True
        self.assertEqual(self.run_it("picture", str(self.folder), "Set.pdf", "2"), (1, b"", words))
        self.picture_fails = False
        self.stuck = "pdftoppm"
        self.assertEqual(self.run_it("picture", str(self.folder), "Set.pdf", "2"), (1, b"", words))
        self.stuck = "pdfinfo"
        self.assertEqual(self.run_it("picture", str(self.folder), "Set.pdf", "2"),
                         (1, b"", [SAYS["notReadAsAPdf"].format(file="Set.pdf")]))

    def test_only_a_file_of_the_right_kind_inside_the_folder(self):
        for name in ("Missing.tex", "../outside.tex", str(self.folder.parent / "outside.tex"), "Set.pdf", ""):
            code, out, said = self.run_it("pdf", str(self.folder), name)
            self.assertEqual((code, out), (4, b""), name)
            self.assertEqual(said, [SAYS["noSuchTexFile"].format(file=name, folder="/Users/t/Materials")])
        self.assertEqual(self.commands, [])
        code, _, said = self.run_it("picture", str(self.folder), "Unit 1/Warm Up.tex", "1")
        self.assertEqual((code, said), (4, [SAYS["noSuchPdf"].format(file="Unit 1/Warm Up.tex", folder="/Users/t/Materials")]))

    def test_a_page_comes_out_as_a_picture(self):
        code, out, said = self.run_it("picture", str(self.folder), "Set.pdf", "2")
        self.assertEqual((code, out), (0, b"THE PICTURE"))
        self.assertEqual(said, [SAYS["pageOf"].format(page=2, pages=3, file="Set.pdf")])
        command, _ = self.commands[-1]
        self.assertEqual(command[command.index("-f") + 1], "2")
        self.assertEqual(command[command.index("-l") + 1], "2")

    def test_a_page_that_is_not_there_and_a_file_that_is_no_pdf(self):
        for page in ("0", "4", "-1", "two", ""):
            code, _, said = self.run_it("picture", str(self.folder), "Set.pdf", page)
            self.assertEqual((code, said), (1, [SAYS["noSuchPage"].format(file="Set.pdf", pages=3, page=page)]))
        self.pages = "Pages: 1\n"
        self.assertEqual(self.run_it("picture", str(self.folder), "Set.pdf", "2")[2],
                         [SAYS["noSuchPageOfOne"].format(file="Set.pdf", page=2)])
        self.pages = ""
        self.assertEqual(self.run_it("picture", str(self.folder), "Set.pdf", "1")[2],
                         [SAYS["notReadAsAPdf"].format(file="Set.pdf")])

    def test_on_a_pc_every_program_is_plantoirs_own(self):
        """By its whole path: another Poppler on the computer is never used."""
        with mock.patch.object(typeset, "ON_A_PC", True), mock.patch.object(typeset.typesetting_files, "ON_A_PC", True):
            self.run_it("pdf", str(self.folder), "Unit 1/Warm Up.tex")
            self.run_it("picture", str(self.folder), "Set.pdf", "2")
        programs = []
        for command, _ in self.commands:
            programs.append(command[0])
        poppler = typeset.toolchain_paths.VENDOR_DIR / "poppler" / "bin"
        self.assertEqual(programs, [
            str(typeset.toolchain_paths.VENDOR_DIR / "typesetting" / "tectonic.exe"),
            str(poppler / "pdfinfo.exe"), str(poppler / "pdfinfo.exe"), str(poppler / "pdftoppm.exe"),
        ])
        settings = self.commands[0][1]
        self.assertNotIn("vendor", settings["env"]["FONTCONFIG_FILE"])

    def test_it_runs_on_a_python_that_does_not_look_beside_the_script(self):
        """A PC's Python in Plantoir's runtime folder is such a one, as -I is."""
        run = subprocess.run(
            [sys.executable, "-I", "-X", "utf8", "-B", str(SCRIPTS / "typeset.py"), "--", "pdf", str(self.folder), "Missing.tex"],
            capture_output=True, encoding="utf-8",
        )
        self.assertEqual(run.returncode, 4, run.stderr)
        self.assertIn(SAYS["noSuchTexFile"].format(file="Missing.tex", folder=str(self.folder)), run.stderr)


@unittest.skipIf(os.name == "nt", "setup.sh is the Mac's launcher")
class LauncherTests(unittest.TestCase):

    def setUp(self):
        self.place = tempfile.TemporaryDirectory()
        self.addCleanup(self.place.cleanup)
        self.home = Path(self.place.name).resolve()
        self.folder = self.home / 'Materials, 26:27 "B"'
        self.folder.mkdir()
        (self.folder / "Set 1.tex").write_text("x", encoding="utf-8")
        (self.folder / "Set 1.pdf").write_bytes(b"THE OLD PDF")
        self.temporary = self.home / "tmp"
        self.temporary.mkdir()

    def run_launcher(self, *arguments, docker: str):
        """Runs the block as setup.sh does, with `docker` standing in."""
        launcher = (ROOT / "setup.sh").read_text(encoding="utf-8")
        block = re.search(r"^# >>> MATERIALS BLOCK >>>.*?^# <<< MATERIALS BLOCK <<<\n.*?^fi\n", launcher, re.S | re.M).group(0)
        mount = re.search(r"^bind_mount_argument\(\) \{.*?^\}\n", launcher, re.S | re.M).group(0)
        cases = re.search(r"^    --typeset-pdf\)\n.*?^    --\) ", launcher, re.S | re.M).group(0)
        cases = cases[:cases.rindex("    --) ")]
        defaults = re.search(r'^MATERIALS_WHAT="".*?^MATERIALS_PAGE=""[^\n]*\n', launcher, re.S | re.M).group(0)
        script = (
            "set -euo pipefail\nIMAGE=teaching-quartz:src-test\nPREPARE_BUILDER=\n" + defaults
            + 'docker() {\n  printf "%s\\n" "$@" > "$HOME/asked"\n' + docker + "\n}\n"
            + 'while [[ $# -gt 0 ]]; do case "$1" in\n' + cases + "  esac; done\n"
            + mount + block
            + 'echo "went on to the rest of the launcher"\n'
        )
        run = subprocess.run(
            ["/bin/bash", "-c", script, "setup.sh", *arguments], capture_output=True, text=True,
            env={"HOME": str(self.home), "TMPDIR": str(self.temporary) + "/", "PATH": "/usr/bin:/bin"},
        )
        self.assertEqual(run.stderr, "")
        self.assertNotIn("went on", run.stdout)
        return run

    def launch(self, *arguments, docker: str):
        """(exit code, the lines said, what is left in the temporary folder)"""
        run = self.run_launcher(*arguments, docker=docker)
        said = []
        for line in run.stdout.splitlines():
            self.assertTrue(line.startswith(RULE["saidAfter"]), line)
            said.append(line[len(RULE["saidAfter"]):])
        left = []
        for entry in self.temporary.iterdir():
            left.append(entry.name)
        return run.returncode, said, left

    def typeset(self, docker: str, file: str = "Set 1.tex"):
        return self.launch("--typeset-pdf", str(self.folder), file, docker=docker)

    def test_the_pdf_lands_beside_the_tex_file(self):
        code, said, left = self.typeset('  printf "THE NEW PDF"; echo "PLANTOIR_MATERIALS: made" >&2')
        self.assertEqual((code, said, left), (0, ["made"], []))
        self.assertEqual((self.folder / "Set 1.pdf").read_bytes(), b"THE NEW PDF")
        self.assertEqual(sorted(entry.name for entry in self.folder.iterdir()), ["Set 1.pdf", "Set 1.tex"])

    def test_a_container_of_its_own_with_no_network_and_the_folder_only_read(self):
        self.typeset('  printf "THE NEW PDF"')
        asked = (self.home / "asked").read_text(encoding="utf-8").splitlines()
        self.assertEqual(asked[:4], ["run", "--rm", "--network", "none"])
        quoted = str(self.folder).replace('"', '""')
        self.assertEqual(asked[5], f'type=bind,"source={quoted}","target=/materials",readonly')
        self.assertEqual(asked[asked.index("--") + 1:], ["pdf", "/materials", "Set 1.tex"])

    def test_one_file_takes_nothing_from_a_running_preview(self):
        self.typeset('  printf "THE NEW PDF"')
        asked = (self.home / "asked").read_text(encoding="utf-8").splitlines()
        for limit in ("--memory", "--memory-swap", "--pids-limit"):
            self.assertIn(limit, asked)
            self.assertLess(asked.index(limit), asked.index("teaching-quartz:src-test"))

    def test_an_end_with_no_reason_is_said_as_that(self):
        """And never as a builder that is not there, which it is."""
        for ends, key in ((1, "couldNotFinish"), (137, "neededTooMuchMemory")):
            code, said, left = self.typeset(f"  return {ends}")
            self.assertEqual((code, said, left), (1, [SAYS[key].format(file="Set 1.tex")], []))
        self.assertEqual((self.folder / "Set 1.pdf").read_bytes(), b"THE OLD PDF")

    def test_a_picture_that_could_not_be_saved_is_not_announced(self):
        (self.temporary / "plantoir-pages").write_text("in the way", encoding="utf-8")
        code, said, _ = self.launch(
            "--picture-of-page", str(self.folder), "Set 1.pdf", "2",
            docker='  printf "ONE"; echo "PLANTOIR_MATERIALS: page" >&2',
        )
        self.assertEqual((code, said), (1, [SAYS["couldNotSavePicture"]]))

    def test_a_failure_leaves_the_pdf_that_was_there(self):
        code, said, left = self.typeset('  printf "HALF"; echo "PLANTOIR_MATERIALS: Tectonic stopped" >&2; return 1')
        self.assertEqual((code, said, left), (1, ["Tectonic stopped"], []))
        self.assertEqual((self.folder / "Set 1.pdf").read_bytes(), b"THE OLD PDF")

    def test_a_folder_the_builder_cannot_reach_is_said(self):
        words = [SAYS["folderNotReachable"].format(folder=self.folder)]
        for docker in (
            '  echo "docker: invalid mount config: bind source path does not exist: /x" >&2; return 125',
            '  echo "PLANTOIR_MATERIALS: no such file" >&2; return 4',
        ):
            self.assertEqual(self.typeset(docker)[:2], (1, words))

    def test_a_file_that_is_not_there_asks_the_builder_nothing(self):
        code, said, _ = self.typeset("  return 0", file="Set 2.tex")
        self.assertEqual((code, said), (1, [SAYS["noSuchTexFile"].format(file="Set 2.tex", folder=self.folder)]))
        self.assertFalse((self.home / "asked").exists())
        code, said, _ = self.launch("--picture-of-page", str(self.folder), "Set 2.pdf", "1", docker="  return 0")
        self.assertEqual((code, said), (1, [SAYS["noSuchPdf"].format(file="Set 2.pdf", folder=self.folder)]))

    def test_a_folder_that_cannot_be_changed_is_said(self):
        self.folder.chmod(0o500)
        self.addCleanup(self.folder.chmod, 0o700)
        code, said, left = self.typeset('  printf "THE NEW PDF"')
        self.assertEqual((code, said, left), (1, [SAYS["couldNotSave"].format(folder=self.folder)], []))

    def test_the_builders_own_trouble_says_nothing_of_the_file(self):
        """The app has the sentence for it (builderNotReady)."""
        run = self.run_launcher(
            "--typeset-pdf", str(self.folder), "Set 1.tex",
            docker='  echo "Cannot connect to the Docker daemon" >&2; return 125',
        )
        self.assertEqual(run.returncode, 1)
        self.assertNotIn(RULE["saidAfter"], run.stdout)

    def test_a_picture_is_put_where_it_can_be_opened_and_written_over(self):
        for picture in ("ONE", "TWO"):
            code, said, left = self.launch(
                "--picture-of-page", str(self.folder), "Set 1.pdf", "2",
                docker=f'  printf "{picture}"; echo "PLANTOIR_MATERIALS: page" >&2',
            )
            place = self.temporary / "plantoir-pages" / "Set 1 - page 2.png"
            self.assertEqual((code, said), (0, ["page", SAYS["pictureAt"].format(picture=place)]))
            self.assertEqual(left, ["plantoir-pages"])
            self.assertEqual(place.read_text(encoding="utf-8"), picture)
        asked = (self.home / "asked").read_text(encoding="utf-8").splitlines()
        self.assertEqual(asked[asked.index("--") + 1:], ["picture", "/materials", "Set 1.pdf", "2"])


if __name__ == "__main__":
    unittest.main()

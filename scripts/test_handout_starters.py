#!/usr/bin/env python3
"""
The plantoir-handouts skill's starters, patterns and checker (#859).

The owner's bar for #859: teachers get handouts at the quality he makes on
his own computer. An assistant imitates what it is shown, so the starters
are finished sheets and the rules an assistant keeps breaking are checked
by something that fails. This file proves both:

- every pattern and the checker named in contracts/shared-rules.json ->
  printablePages.agentGuidance.handoutsSkill ships and is named in the
  skill, every pinned macro is defined and named, and every mustSay phrase
  for the handouts and printing skills is said;
- the two richer patterns repeat starters/Handout.tex's preamble line for
  line, so a box copied from them needs nothing added;
- the checker's own --self-test passes;
- with tectonic and Poppler: every starter and pattern compiles in every
  copy it has, leaves only its PDFs beside its sources, is letter paper in
  Latin Modern, keeps the key's answers off the student copy, makes a
  hints sheet of hints alone, and compiles its question copy to the same
  text with or without the hints block; the checker finds nothing in any of
  them; and a broken copy of the starter for each rule makes the checker
  name that rule (and, for a centred negative column, prints "use N" on
  the page).

Stdlib only. The compile cases skip, saying so, without tectonic or
Poppler; Windows' PythonToolchainTests discovers this file.
"""
import importlib.util
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
import zlib
from pathlib import Path

import contracts
import print_settings
import toolchain_paths

REPOSITORY = Path(__file__).resolve().parents[1]
SKILLS = REPOSITORY / "support" / "agent_guidance" / "skills"
SKILL = SKILLS / "plantoir-handouts"
CHECKER = SKILL / "tools" / "check_handout.py"
SHARED_RULES = REPOSITORY / "contracts" / "shared-rules.json"
PREAMBLE_START = "% ---------- The starter's preamble, line for line (a test keeps it so) ----------\n"
PREAMBLE_END = "% ---------- End of the starter's preamble ----------\n"
CODE_START = "% ---------- Coloured code: copy from here to the line that ends it ----------\n"
CODE_END = "% ---------- End of the coloured code ----------\n"
CARRIED_FILES = REPOSITORY / "support" / "typesetting" / "warm" / "files.txt"
HAVE_PYGMENTS = shutil.which("pygmentize") is not None
HAVE_TOOLS = all(shutil.which(tool) for tool in ("tectonic", "pdftotext", "pdfinfo", "pdffonts"))


def guidance():
    with open(SHARED_RULES, encoding="utf-8") as handle:
        return json.load(handle)["printablePages"]["agentGuidance"]


def fold(text):
    return re.sub(r"\s+", " ", text)


def starter_preamble(name="Handout.tex"):
    text = (SKILL / "starters" / name).read_text(encoding="utf-8")
    return text[text.index("\\documentclass"):text.index("\n\\begin{document}") + 1]


def code_block():
    """The block patterns/code.tex offers for a paper with code on it."""
    text = (SKILL / "patterns" / "code.tex").read_text(encoding="utf-8")
    return text[text.index(CODE_START):text.index(CODE_END) + len(CODE_END)]


def options_around(text, position):
    """The options an axis setting stands among: a graph style's braces, or the brackets after
    `\\begin{axis}`. None when it stands in a sentence."""
    depth = 0
    start = position - 1
    while start >= 0:
        if text[start] in "}]":
            depth += 1
        elif text[start] in "{[":
            if depth == 0:
                break
            depth -= 1
        start -= 1
    if start < 0 or not text[:start].endswith((".style=", "\\begin{axis}")):
        return None
    depth = 0
    for end in range(start, len(text)):
        if text[end] in "{[":
            depth += 1
        elif text[end] in "}]":
            depth -= 1
            if depth == 0:
                return text[start:end + 1]
    return None


def run_text(command, **options):
    """A tool's output as text. Every tool here writes UTF-8, whatever this
    computer's own encoding is (cp1252 on Windows, #910)."""
    return subprocess.run(command, capture_output=True, text=True, encoding="utf-8", errors="replace", **options)


def full_solutions_example():
    """The working with side notes that the skill's section 6 shows."""
    skill = (SKILL / "SKILL.md").read_text(encoding="utf-8")
    section = skill[skill.index("**Full solutions are the paper itself"):skill.index("\n## 7. ")]
    found = re.search(r"```latex\n(.*?)```", section, re.DOTALL)
    if found is None:
        raise AssertionError("the skill's full solutions show no example of side notes")
    return found.group(1)


def opened_streams(pdf):
    """A PDF's compressed streams, opened."""
    streams = []
    for stream in re.findall(rb"stream\r?\n(.*?)endstream", pdf.read_bytes(), re.DOTALL):
        try:
            streams.append(zlib.decompressobj().decompress(stream).decode("latin-1"))
        except zlib.error:
            continue   # a stream that is not compressed this way holds no text
    return streams


def drawing_commands(pdf):
    """Every page's drawing commands in a PDF."""
    return "\n".join(opened_streams(pdf))


def pages_drawn(pdf):
    """The pages alone, to compare two PDFs: the time and the fonts' tags differ from one typesetting to the next."""
    return [stream for stream in opened_streams(pdf) if re.search(r"/F\d+ [\d.]+ Tf", stream) and "TJ" in stream]


def run_checker(*arguments):
    return run_text([sys.executable, "-B", str(CHECKER)] + [str(argument) for argument in arguments], timeout=120)


def fill_in(text):
    """What a teacher's copy changes: the code and the title."""
    text = text.replace("\\newcommand{\\coursecode}{COURSE}", "\\newcommand{\\coursecode}{MTH1W}")
    text = text.replace("{Handout Title}", "{Graphing Lines}").replace("{Quiz Title}", "{Equations Quiz}")
    text = text.replace("{Cards Title}", "{Five Playing Cards}")
    return text


def compile_tex(folder, name, options=("-Z", "shell-escape")):
    result = run_text(["tectonic", *options, name], cwd=folder, timeout=600)
    return result.returncode, result.stdout + result.stderr


def pdf_text(path):
    """The words on a PDF. Raises when they could not be read, so two copies
    that both failed are never found equal (#910)."""
    result = run_text(["pdftotext", "-layout", str(path), "-"], timeout=60)
    if result.returncode != 0 or not result.stdout:
        raise AssertionError("pdftotext read nothing from " + str(path) + ": " + str(result.stderr))
    return result.stdout


class TheContractNamesWhatShips(unittest.TestCase):

    def test_every_pattern_and_the_checker_ship_and_are_named(self):
        handouts = guidance()["handoutsSkill"]
        skill = (SKILL / "SKILL.md").read_text(encoding="utf-8")
        listed = set(handouts["patterns"])
        on_disk = set()
        for path in (SKILL / "patterns").iterdir():
            if path.is_file():
                on_disk.add("patterns/" + path.name)
        self.assertEqual(listed, on_disk, "patterns lists every file under patterns/, and only those")
        for pattern in handouts["patterns"]:
            self.assertIn("`" + pattern + "`", skill, pattern + " must be named in the skill")
        self.assertTrue((SKILL / handouts["checker"]).is_file())
        self.assertIn("`" + handouts["checker"] + "`", skill)

    def test_every_pinned_macro_is_defined_and_named(self):
        handouts = guidance()["handoutsSkill"]
        skill = (SKILL / "SKILL.md").read_text(encoding="utf-8")
        for starter, macros in handouts["starterMacros"].items():
            source = (SKILL / starter).read_text(encoding="utf-8")
            for macro in macros:
                defined = ("\\newcommand{" + macro + "}") in source or ("\\newlength{" + macro + "}") in source
                self.assertTrue(defined, starter + " must define " + macro)
                self.assertIn("`" + macro, skill, "the skill must name " + macro)

    def test_the_handouts_and_printing_skills_say_what_they_must(self):
        must_say = guidance()["mustSay"]
        for name in ("plantoir-handouts", "plantoir-math-graphs", "plantoir-page-authoring", "plantoir-printing"):
            skill = fold((SKILLS / name / "SKILL.md").read_text(encoding="utf-8"))
            for phrase in must_say[name]:
                self.assertIn(fold(phrase), skill, name + " must say: " + phrase)

    def test_the_rich_patterns_repeat_the_starters_preamble(self):
        for name, starter in (("worked_examples.tex", "Handout.tex"), ("graphs.tex", "Handout.tex"), ("code.tex", "Quiz.tex")):
            preamble = starter_preamble(starter)
            text = (SKILL / "patterns" / name).read_text(encoding="utf-8")
            self.assertIn(PREAMBLE_START, text, name)
            between = text[text.index(PREAMBLE_START) + len(PREAMBLE_START):text.index(PREAMBLE_END)]
            self.assertEqual(between, preamble, name + " must repeat starters/" + starter + "'s preamble line for line")

    @unittest.skipUnless(CARRIED_FILES.is_file(), "the list of typesetting files Plantoir carries is not here (#1254); skipped")
    def test_every_package_used_is_one_plantoir_carries(self):
        """A starter that asks for a file outside the carried set stops on every teacher's computer."""
        carried = set(CARRIED_FILES.read_text(encoding="utf-8").split())
        for path in list((SKILL / "starters").glob("*.tex")) + list((SKILL / "patterns").glob("*.tex")):
            source = re.sub(r"(?<!\\)%.*", "", path.read_text(encoding="utf-8"))
            for names in re.findall(r"\\usepackage\s*(?:\[[^\]]*\])?\s*\{([^}]*)\}", source):
                for name in names.split(","):
                    self.assertIn(name.strip() + ".sty", carried, path.name)
            for font in re.findall(r"\[([\w-]+\.(?:otf|ttf))\]", source):
                self.assertIn(font, carried, path.name)

    def test_the_slash_totals_are_the_sums_of_the_marks_column(self):
        for name in ("starters/Quiz.tex", "patterns/code.tex"):
            source = (SKILL / name).read_text(encoding="utf-8")
            body = source[source.index("\n\\begin{document}"):]
            sums = {}
            for category, marks in re.findall(r"\\score\{([A-Z]) (\d+)\}", body):
                sums[category] = sums.get(category, 0) + int(marks)
            totals = {}
            for category, marks in re.findall(r"\\slashtotal\{([A-Z]) (\d+)\}", body):
                totals[category] = int(marks)
            self.assertEqual(totals, sums, name)
            self.assertIn(str(sum(sums.values())) + " marks", body, name + " says how many marks there are")

    def test_no_starter_or_pattern_carries_a_placeholder_school(self):
        for path in list((SKILL / "starters").iterdir()) + list((SKILL / "patterns").iterdir()):
            text = path.read_text(encoding="utf-8")
            self.assertNotIn("School Name", text, path.name)


    def test_no_shipped_working_runs_along_one_line(self):
        """#859 (the owner's ruling of 2026-12-18): one step per line. A piece of maths with two equals
        signs on one line of the source is a working run along the line; an assistant imitates it."""
        for path in list((SKILL / "starters").glob("*.tex")) + list((SKILL / "patterns").glob("*.tex")):
            text = path.read_text(encoding="utf-8")
            if "\n\\begin{document}" not in text:
                continue   # a two-line wrapper
            body = text[text.index("\n\\begin{document}"):]
            for number, line in enumerate(body.splitlines(), start=1):
                if line.lstrip().startswith("%"):
                    continue
                for formula in re.findall(r"(?<!\\)\$([^$]*)\$|\\\[(.*?)\\\]", line):
                    written = formula[0] or formula[1]
                    self.assertLess(written.count("="), 2, path.name + " line " + str(number) + ": " + line)
        quiz = (SKILL / "starters" / "Quiz.tex").read_text(encoding="utf-8")
        for line in quiz.splitlines():
            if "\\work{" in line and not line.startswith(("%", "\\newcommand")):
                self.assertNotIn("\\qquad", line, "Quiz.tex sets two steps side by side: " + line)

    def test_no_skill_shows_working_along_one_line(self):
        """The same ruling, in what the skills' own text shows. Anywhere: one formula with two equals signs.
        In an example (a fenced block): also two equations on one line joined by "so", "then" and the like."""
        for path in sorted(SKILLS.rglob("*.md")):
            fenced = False
            display = False
            for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), start=1):
                where = path.parent.name + " line " + str(number) + ": " + line
                bare = line.strip().lstrip("> ").strip()
                if bare.startswith("```"):
                    fenced = not fenced
                    continue
                if bare == "$$":
                    display = not display
                    continue
                if display:
                    self.assertLess(line.count("="), 2, where)
                formulas = re.findall(r"(?<!\\)\$([^$]*)\$", line)
                equations = 0
                for formula in formulas:
                    self.assertLess(formula.count("="), 2, where)
                    if "=" in formula:
                        equations += 1
                if fenced and equations > 1:
                    self.assertNotRegex(line, r"\b(so|then|gives|therefore|thus|hence)\b", where)

    def test_the_three_tints_are_the_same_everywhere(self):
        """The skill's hex values, the page example's and every file that defines the tints."""
        skill = (SKILL / "SKILL.md").read_text(encoding="utf-8")
        page = (SKILLS / "plantoir-page-authoring" / "SKILL.md").read_text(encoding="utf-8")
        values = {}
        for name in ("squaredtint", "firsttint", "constanttint"):
            stated = re.findall(r"`" + name + r"`,\s+`(#[0-9A-F]{6})`", skill)
            self.assertEqual(len(stated), 1, name + " is given one value in the skill")
            values[name] = stated[0]
            for file in ("starters/Handout.tex", "starters/Quiz.tex", "patterns/worked_examples.tex",
                         "patterns/graphs.tex"):
                source = (SKILL / file).read_text(encoding="utf-8")
                defined = re.search(r"\\definecolor\{" + name + r"\}\{RGB\}\{(\d+),(\d+),(\d+)\}", source)
                self.assertIsNotNone(defined, file + " must define " + name)
                self.assertEqual("#%02X%02X%02X" % tuple(int(part) for part in defined.groups()), values[name],
                                 file + " " + name)
        for used in re.findall(r"\\colorbox\{(#[0-9A-Fa-f]{6})\}", page):
            self.assertIn(used, values.values(), "plantoir-page-authoring")

    def test_the_graphs_skills_tint_is_the_handouts_skills(self):
        """The example in plantoir-math-graphs tints a term and its part of a drawing with the one blue."""
        skill = (SKILL / "SKILL.md").read_text(encoding="utf-8")
        graphs = (SKILLS / "plantoir-math-graphs" / "SKILL.md").read_text(encoding="utf-8")
        blue = re.search(r"`squaredtint`,\s+`(#[0-9A-F]{6})`", skill).group(1)
        self.assertEqual(re.findall(r"\\colorbox\{(#[0-9A-Fa-f]{6})\}", graphs), [blue], "the term in the page's maths")
        drawn = []
        for red, green, other in re.findall(r"\\definecolor\{squaredtint\}\{RGB\}\{(\d+),(\d+),(\d+)\}", graphs):
            drawn.append("#%02X%02X%02X" % (int(red), int(green), int(other)))
        self.assertEqual(drawn, [blue], "its part of the drawing")

    def test_no_guide_names_another_blue(self):
        """#859 (ruling 350.2): a class page uses the sheets' blue, so the guides name no second tint for a page."""
        reserved = []
        handouts = (SKILL / "SKILL.md").read_text(encoding="utf-8")
        for name in ("squaredtint", "firsttint", "constanttint"):
            reserved.append(re.search(r"`" + name + r"`,\s+`(#[0-9A-F]{6})`", handouts).group(1))
        for path in sorted(SKILLS.glob("*/SKILL.md")):
            guide = path.read_text(encoding="utf-8")
            # The two paler blues of the 2026-12-28 comment, written the way a diagram writes them.
            self.assertNotRegex(guide, r"\b(?:207,\s*224,\s*251|232,\s*240,\s*252)\b", path.parent.name)
            # A colour in backticks, or one that fills a term; a front matter value is neither.
            for colour in re.findall(r"(?:`|\\colorbox\{)(#[0-9A-Fa-f]{6})\b", guide):
                self.assertIn(colour.upper(), reserved, path.parent.name + " names a colour that is not one of the three")

    def test_every_axis_shown_has_an_arrowhead_at_both_ends(self):
        """#859 (the owner's ruling of 2026-12-31): "the axes (everywhere) should have arrows on both ends".
        `axis lines=middle` alone, or with {-latex}, draws one; an assistant copies whichever it is shown."""
        shown = {}
        for path in sorted(SKILLS.rglob("*")):
            if path.suffix not in (".md", ".tex"):
                continue
            name = path.relative_to(SKILLS).as_posix()
            text = path.read_text(encoding="utf-8")
            for found in re.finditer(r"axis lines\s*=\s*(?:middle|center)", text):
                options = options_around(text, found.start())
                if options is None:
                    continue   # a sentence that speaks of the setting, not an axis
                shown[name] = shown.get(name, 0) + 1
                where = name + " line " + str(text.count("\n", 0, found.start()) + 1)
                self.assertRegex(options, r"axis line style=\{latex-latex\b", where + " draws one arrowhead on an axis")
        for name in ("plantoir-handouts/starters/Handout.tex", "plantoir-handouts/patterns/graphs.tex",
                     "plantoir-handouts/patterns/worked_examples.tex", "plantoir-math-graphs/SKILL.md"):
            self.assertIn(name, shown, name + " shows no axis, so nothing was checked there")

    def test_a_full_solutions_side_note_is_red(self):
        """#859 (the owner's ruling A3 of 2026-11-15): side notes beside a line of working in full solutions
        "are all in one colour (red), every one". The handout's `\\sidenote` is blue, so Quiz.tex has its own."""
        quiz = (SKILL / "starters" / "Quiz.tex").read_text(encoding="utf-8")
        macro = re.search(r"\\newcommand\{\\stepnote\}\[1\]\{.*\\color\{(\w+)\}#1", quiz)
        self.assertIsNotNone(macro, "Quiz.tex must define \\stepnote with a colour of its own")
        colour = re.search(r"\\definecolor\{" + macro.group(1) + r"\}\{RGB\}\{(\d+),(\d+),(\d+)\}", quiz)
        self.assertIsNotNone(colour, "Quiz.tex must define the colour " + macro.group(1))
        red, green, blue = (int(part) for part in colour.groups())
        self.assertGreaterEqual(red, 180, "the side notes' colour is red")
        self.assertLessEqual(max(green, blue), 60, "the side notes' colour is red")
        self.assertNotIn("\\sidenote", quiz, "the blue note has no place in a quiz or test")
        self.assertIn("\\stepnote{", full_solutions_example(), "the skill's example shows a side note")


class TheCheckerChecksItself(unittest.TestCase):

    def test_the_checker_names_a_file_in_any_language(self):
        """On Windows a pipe is cp1252 unless the checker says otherwise: a name
        outside it stopped the checker with an error (#910)."""
        environment = dict(os.environ, PYTHONUTF8="0", PYTHONIOENCODING="cp1252")
        result = subprocess.run([sys.executable, "-B", str(CHECKER), "Équations 数学.tex"],
                                capture_output=True, env=environment, timeout=120)
        self.assertIn("check_handout: no file Équations 数学.tex", result.stdout.decode("utf-8"),
                      result.stderr.decode("utf-8", "replace"))

    def test_self_test(self):
        result = run_checker("--self-test")
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn("self-test passed", result.stdout)


class TheCheckerWantsThePrintFilesBlanks(unittest.TestCase):
    """The website's paper and a handout carry the same blanks (#1031, ruling
    221.15): the checker cannot read the contract where it is shipped, so its
    words are held here to what print_settings.py composes."""

    @classmethod
    def setUpClass(cls):
        toolchain_paths.CONTRACTS_DIR = REPOSITORY / "contracts"
        contracts.reset_cache()
        specification = importlib.util.spec_from_file_location("check_handout", CHECKER)
        cls.checker = importlib.util.module_from_spec(specification)
        written = sys.dont_write_bytecode
        sys.dont_write_bytecode = True
        try:
            specification.loader.exec_module(cls.checker)
        finally:
            sys.dont_write_bytecode = written

    def test_the_word_is_the_print_files_for_every_class_noun(self):
        for noun in (None, "", "class", "meeting", " Meeting ", "lesson", 5):
            settings = {"class_noun": noun}
            self.assertEqual(self.checker.class_number_word(settings),
                             print_settings.site_settings(settings, "CODING")["words"]["blankClassNumber"], repr(noun))
        self.assertEqual(self.checker.class_number_word({}),
                         print_settings.site_settings({}, "ICS3U")["words"]["blankClassNumber"])

    def test_a_handout_with_the_blanks_the_paper_prints_passes(self):
        cases = contracts.section("shared-rules", "printablePages", "corners", "cases")
        join = contracts.section("shared-rules", "printablePages", "corners")["blankJoin"]
        clubs = 0
        for case in cases:
            top_right = print_settings.compose(case["settings"], case["folder"])["topRight"]
            blanks = []
            for piece in top_right.split(join):
                word = piece.rstrip("_").strip()
                if word:
                    blanks.append("\\fillblank{" + word.replace("#", "\\#") + "}{1.4cm}")
            if "Meeting \\#" in "".join(blanks):
                clubs += 1
            text = "\\fancyhead[R]{" + "\\quad".join(blanks) + "}\n\\begin{document}\n"
            with tempfile.TemporaryDirectory() as temporary:
                config = Path(temporary) / "course_config.json"
                config.write_text(json.dumps(case["settings"]), encoding="utf-8")
                problems = []
                self.checker.check_corners(text, config, problems)
            for rule, line, message in problems:
                self.assertNotIn("blank", message, case["name"])
        self.assertGreaterEqual(clubs, 1, "no corners case is a club's")


@unittest.skipUnless(HAVE_TOOLS, "needs tectonic and Poppler (pdftotext, pdfinfo, pdffonts); skipped")
class EveryStarterAndPatternCompilesAndPasses(unittest.TestCase):

    @classmethod
    def setUpClass(cls):
        cls.temporary = tempfile.TemporaryDirectory()
        cls.folder = Path(cls.temporary.name) / "handouts"
        cls.folder.mkdir()
        for source in list((SKILL / "starters").glob("*.tex")) + list((SKILL / "patterns").glob("*.tex")):
            (cls.folder / source.name).write_text(fill_in(source.read_text(encoding="utf-8")), encoding="utf-8")
        for stem in ("worked_examples", "graphs", "tables", "finite_differences", "code", "planning_grid"):
            (cls.folder / (stem + " - Answers.tex")).write_text(
                "\\def\\showanswers{}\n\\input{" + stem + ".tex}\n", encoding="utf-8")
        cls.outputs = {}
        if not HAVE_PYGMENTS:
            (cls.folder / "code.tex").unlink()
            (cls.folder / "code - Answers.tex").unlink()
        for path in sorted(cls.folder.glob("*.tex")):
            code, log = compile_tex(cls.folder, path.name)
            cls.outputs[path.name] = (code, log)

    @classmethod
    def tearDownClass(cls):
        cls.temporary.cleanup()

    def test_every_copy_compiles_and_leaves_only_pdfs(self):
        for name, (code, log) in self.outputs.items():
            self.assertEqual(code, 0, name + ":\n" + log[-2000:])
        for entry in self.folder.iterdir():
            self.assertIn(entry.suffix, (".tex", ".pdf"), "left behind: " + entry.name)
        for name in self.outputs:
            self.assertTrue((self.folder / (name[:-4] + ".pdf")).exists(), name)

    def test_words_that_could_not_be_read_are_a_failure(self):
        with self.assertRaises(AssertionError):
            pdf_text(self.folder / "Not There.pdf")

    def test_the_checker_never_reads_a_tool_in_the_computers_own_encoding(self):
        """`-X warn_default_encoding` warns on any computer where Windows would
        read a tool's UTF-8 as cp1252 (#910); here the warning is an error."""
        result = run_text([sys.executable, "-B", "-X", "warn_default_encoding", "-W", "error::EncodingWarning",
                           str(CHECKER), str(self.folder / "Handout.tex")], timeout=120)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)

    def test_letter_paper_in_latin_modern(self):
        for pdf in sorted(self.folder.glob("*.pdf")):
            info = run_text(["pdfinfo", str(pdf)]).stdout
            self.assertRegex(info, r"Page size:\s+612 x 792", pdf.name)
            fonts = run_text(["pdffonts", str(pdf)]).stdout
            self.assertRegex(fonts, r"LM(Roman|Sans)", pdf.name)

    def test_the_student_copy_holds_no_answer_and_the_key_holds_them(self):
        questions = pdf_text(self.folder / "Handout.pdf")
        answers = pdf_text(self.folder / "Handout - Answers.pdf")
        for answer in ("goes down by 2", "13.5", "x = 8"):
            self.assertIn(answer, answers.replace("−", "-"), answer)
        for answer in ("goes down by 2", "x = 8"):
            self.assertNotIn(answer, questions.replace("−", "-"), answer)
        self.assertNotIn("use N", questions + answers, "no centred column of negatives in the starter")

    def test_the_hints_sheet_is_the_hints_alone(self):
        hints = pdf_text(self.folder / "Handout - Hints.pdf")
        for number in range(1, 8):
            self.assertIn("Question " + str(number), hints)
        self.assertNotIn("Evaluate each expression", hints)
        self.assertNotIn("Substitute and Evaluate\n", hints.replace("“", "").replace("”", ""))

    def test_the_hints_block_changes_nothing_in_the_other_copies(self):
        source = (self.folder / "Handout.tex").read_text(encoding="utf-8")
        start = source.index("\\ifhints\n{\\LARGE")
        end = source.index("\\end{document}\n\\fi\n", start) + len("\\end{document}\n\\fi\n")
        with tempfile.TemporaryDirectory() as other:
            other_folder = Path(other)
            (other_folder / "Handout.tex").write_text(source[:start] + source[end:], encoding="utf-8")
            (other_folder / "Handout - Answers.tex").write_text(
                "\\def\\showanswers{}\n\\input{Handout.tex}\n", encoding="utf-8")
            for name in ("Handout.tex", "Handout - Answers.tex"):
                code, log = compile_tex(other_folder, name)
                self.assertEqual(code, 0, log[-2000:])
                self.assertEqual(pdf_text(other_folder / (name[:-4] + ".pdf")),
                                 pdf_text(self.folder / (name[:-4] + ".pdf")), name)

    def pages(self, name):
        found = re.search(r"(?m)^Pages:\s+(\d+)", run_text(["pdfinfo", str(self.folder / name)]).stdout)
        self.assertIsNotNone(found, name)
        return int(found.group(1))

    def test_the_marking_key_is_only_on_the_solutions_copy(self):
        """#859 (the owner's ruling of 2026-12-20 to 2026-12-23): the marks and the marker's notes are
        printed on the Solutions copy, whose answers sit in slots, so both copies have the same pages."""
        questions = pdf_text(self.folder / "Quiz.pdf")
        solutions = pdf_text(self.folder / "Quiz - Solutions.pdf")
        for words in ("The answer alone earns one", "follows through", "Marking key."):
            self.assertIn(words, solutions)
            self.assertNotIn(words, questions)
        self.assertEqual(self.pages("Quiz.pdf"), self.pages("Quiz - Solutions.pdf"))

    def test_full_solutions_need_no_wrapper_and_match_the_papers_pages(self):
        """A source of its own, made as the skill says; the checker compares its pages with the paper's."""
        quiz = (self.folder / "Quiz.tex").read_text(encoding="utf-8")
        switch = "\\ifdefined\\showanswers \\answerstrue \\fi"
        self.assertIn(switch, quiz)
        full = quiz.replace(switch, "\\answerstrue", 1)
        with tempfile.TemporaryDirectory() as other:
            folder = Path(other)
            shutil.copy(self.folder / "Quiz.tex", folder / "Quiz.tex")
            shutil.copy(self.folder / "Quiz.pdf", folder / "Quiz.pdf")
            os.utime(folder / "Quiz.pdf")
            source = folder / "Quiz - Full Solutions.tex"
            source.write_text(full, encoding="utf-8")
            result = run_checker(source)
            self.assertRegex(result.stdout, r"(?m)^full-solutions:.*marking key", "the marks are still in it")
            before, body = full.split("\n\\begin{document}", 1)
            body = re.sub(r"\\markflag\{[A-Z]\}", "", body)
            body = re.sub(r"\\markernote\{[^{}]*\}", "", body)
            full = before + "\n\\begin{document}" + body
            source.write_text(full, encoding="utf-8")
            code, log = compile_tex(folder, source.name)
            self.assertEqual(code, 0, log[-2000:])
            result = run_checker(source)
            self.assertEqual(result.returncode, 0, result.stdout)
            source.write_text(full.replace("\\end{questions}", "\\end{questions}\\newpage One more page.", 1), encoding="utf-8")
            code, log = compile_tex(folder, source.name)
            self.assertEqual(code, 0, log[-2000:])
            result = run_checker(source)
            self.assertEqual(result.returncode, 1, result.stdout)
            self.assertRegex(result.stdout, r"(?m)^full-solutions:")

    def test_the_skills_side_notes_print_red_in_full_solutions(self):
        """The skill's own example, put where question 2's working is, compiled: every note is drawn in red."""
        quiz = (self.folder / "Quiz.tex").read_text(encoding="utf-8")
        full = quiz.replace("\\ifdefined\\showanswers \\answerstrue \\fi", "\\answerstrue", 1)
        before, body = full.split("\n\\begin{document}", 1)
        body = re.sub(r"\\markflag\{[A-Z]\}", "", body)
        body = re.sub(r"\\markernote\{[^{}]*\}", "", body)
        start = body.index("\\work{$\\begin{aligned}\n  4 + 2k")
        end = body.index("\\end{aligned}$}", start) + len("\\end{aligned}$}")
        example = full_solutions_example()
        notes = re.findall(r"\\stepnote\{([^{}]*)\}", example)
        self.assertGreaterEqual(len(notes), 2)
        body = body[:start] + example.strip() + body[end:]
        with tempfile.TemporaryDirectory() as other:
            folder = Path(other)
            shutil.copy(self.folder / "Quiz.pdf", folder / "Quiz.pdf")
            shutil.copy(self.folder / "Quiz.tex", folder / "Quiz.tex")
            source = folder / "Quiz - Full Solutions.tex"
            source.write_text(before + "\n\\begin{document}" + body, encoding="utf-8")
            code, log = compile_tex(folder, source.name)
            self.assertEqual(code, 0, log[-2000:])
            result = run_checker(source)
            self.assertEqual(result.returncode, 0, result.stdout)
            printed = pdf_text(folder / "Quiz - Full Solutions.pdf")
            for note in notes:
                self.assertIn(note, printed)
            reds = 0
            for colour in re.findall(r"([\d.]+) ([\d.]+) ([\d.]+) rg", drawing_commands(folder / "Quiz - Full Solutions.pdf")):
                red, green, blue = (float(part) for part in colour)
                if red >= 0.7 and green <= 0.25 and blue <= 0.25:
                    reds += 1
            self.assertEqual(reds, len(notes), "each side note, and nothing else, is drawn in red")

    def test_the_checker_finds_nothing_in_any_of_them(self):
        for name in ("Handout.tex", "Quiz.tex", "Task Cards.tex", "worked_examples.tex", "graphs.tex", "tables.tex",
                     "finite_differences.tex", "code.tex", "planning_grid.tex"):
            if name == "code.tex" and not HAVE_PYGMENTS:
                continue
            result = run_checker(self.folder / name)
            self.assertEqual(result.returncode, 0, name + ":\n" + result.stdout)

    def test_each_answer_is_on_the_back_of_its_own_card(self):
        """The backs are in mirrored order, so a sheet turned on its long edge puts each answer behind its card."""
        printed = pdf_text(self.folder / "Task Cards.pdf").split("\f")
        self.assertEqual(self.pages("Task Cards.pdf"), 2)
        rows = re.findall(r"(?m)^\s*(\d)(?: \(extension\))? — answer(?:\s+(\d)(?: \(extension\))? — answer)?", printed[1])
        self.assertEqual(rows, [("1", ""), ("3", "2"), ("5", "4")])
        for words in ("denominator", "Stuck:"):
            self.assertNotIn(words, printed[0], "the face of a card gives no answer and no note")
        self.assertIn("denominator", printed[1])
        self.assertNotIn("Stuck:", printed[1], "the notes are for the teacher set")
        teacher = pdf_text(self.folder / "Task Cards - Answers.pdf")
        for words in ("denominator", "Stuck:", "Teacher Set"):
            self.assertIn(words, teacher)

    def test_a_sheet_of_six_sets_its_backs_in_mirrored_order_too(self):
        source = (self.folder / "Task Cards.tex").read_text(encoding="utf-8")
        six = source.replace("\n\\widesheet{1}{2}{3}{4}{5}", "\n\\cardsheet{2}{3}{4}{5}{2}{none}", 1)
        self.assertNotEqual(six, source)
        with tempfile.TemporaryDirectory() as other:
            folder = Path(other)
            (folder / "Six.tex").write_text(six, encoding="utf-8")
            code, log = compile_tex(folder, "Six.tex")
            self.assertEqual(code, 0, log[:1500])
            backs = pdf_text(folder / "Six.pdf").split("\f")[1]
            labels = re.findall(r"(\d)(?: \(extension\))? — answer", backs)
            self.assertEqual(labels, ["3", "2", "5", "4", "2"])
            last = [line for line in backs.splitlines() if "2 — answer" in line][-1]
            self.assertGreater(last.index("2 — answer"), 30, "the back of a card on the left is on the right")

    def test_a_card_that_holds_too_much_stops_the_page(self):
        source = (self.folder / "Task Cards.tex").read_text(encoding="utf-8")
        full = source.replace("  Look at your five cards.", "  Look at your five cards. " * 40, 1)
        self.assertNotEqual(full, source)
        with tempfile.TemporaryDirectory() as other:
            folder = Path(other)
            (folder / "Task Cards.tex").write_text(full, encoding="utf-8")
            code, log = compile_tex(folder, "Task Cards.tex")
            self.assertNotEqual(code, 0)
            self.assertRegex(log, r"Package card-height Error: The face of card 2 is [\d.]+pt too tall")

    def typeset_changed(self, name, old, new, answers=False):
        """(exit code, log, words, number of pages) of a shipped page with one thing changed."""
        source = (self.folder / name).read_text(encoding="utf-8")
        self.assertEqual(source.count(old), 1, old)
        with tempfile.TemporaryDirectory() as other:
            folder = Path(other)
            (folder / "Changed.tex").write_text(("\\def\\showanswers{}\n" if answers else "") + source.replace(old, new), encoding="utf-8")
            code, log = compile_tex(folder, "Changed.tex")
            if code != 0:
                return code, log, "", 0
            words = pdf_text(folder / "Changed.pdf")
            return code, log, words, words.count("\f")

    def test_a_title_too_long_for_one_line_stops_the_cards(self):
        """A title that wrapped would push the last row to a page of its own, and later backs behind the wrong cards."""
        title = "\\newcommand{\\cardstitle}{Five Playing Cards}"
        for answers in (False, True):
            code, log, words, pages = self.typeset_changed("Task Cards.tex", title, title.replace("Five", "Five Well Mixed and Carefully Counted"), answers)
            self.assertNotEqual(code, 0, "the cards must stop")
            self.assertRegex(log, r"Package card-title Error: The title of the cards is [\d.]+pt too long for one line")
        code, log, words, pages = self.typeset_changed("Task Cards.tex", title, title.replace("Five", "The Five Well Mixed"))
        self.assertEqual((code, pages), (0, 2))

    def test_a_sheet_is_always_two_pages(self):
        height = "{\\cardheight}{2.72in}"
        code, log, words, pages = self.typeset_changed("Task Cards.tex", height, "{\\cardheight}{2.9in}")
        self.assertNotEqual(code, 0, "the sheet must stop")
        self.assertIn("Package card-sheet Error: This side of a sheet of cards takes more than one page", log)
        sheet = "\n\\widesheet{1}{2}{3}{4}{5}"
        code, log, words, pages = self.typeset_changed("Task Cards.tex", sheet, "\nA cover." + sheet + "\\cardsheet{1}{2}{3}{4}{5}{none}")
        self.assertEqual((code, pages), (0, 6), "a sheet after a cover starts on the front of a new piece of paper")
        printed = words.split("\f")
        self.assertEqual(printed[1].split(), ["Five", "Playing", "Cards", "·", "MTH1W", "Page", "2"])
        self.assertIn("Backs", printed[3])
        self.assertIn("Backs", printed[5])

    def test_fronts_and_backs_lie_over_each_other(self):
        """The first card's label is at the same height on both sides of the sheet."""
        heights = []
        for page in ("1", "2"):
            words = run_text(["pdftotext", "-bbox", "-f", page, "-l", page, "Task Cards.pdf", "-"], cwd=self.folder).stdout
            heights.append(re.search(r'yMin="([\d.]+)"[^>]*>1</word>', words).group(1))
        self.assertEqual(heights[0], heights[1])

    def test_the_marks_stand_in_their_own_column(self):
        words = run_text(["pdftotext", "-bbox", "-l", "1", "Quiz.pdf", "-"], cwd=self.folder).stdout
        lefts = re.findall(r'xMin="([\d.]+)"[^>]*>([^<]*)</word>', words)
        marks = [float(left) for left, word in lefts if re.fullmatch(r"K\d?", word) and float(left) < 300]
        numbers = [float(left) for left, word in lefts if word in ("1.", "2.", "3.")]
        self.assertEqual(len(marks), 3)
        for mark in marks:
            self.assertAlmostEqual(mark, 54, delta=2, msg="the marks start at the edge of the corners, 0.75 in")
        self.assertGreater(min(numbers), max(marks) + 30)

    def test_the_planning_grid_takes_more_rows_or_stops(self):
        rows = "{\\gridrows}{8}"
        with_eight = self.typeset_changed("planning_grid.tex", rows, rows)
        self.assertEqual(with_eight[0], 0)
        code, log, words, pages = self.typeset_changed("planning_grid.tex", rows, "{\\gridrows}{12}", True)
        self.assertEqual((code, pages), (0, 1), log[:800])
        code, log, words, pages = self.typeset_changed("planning_grid.tex", rows, "{\\gridrows}{13}")
        self.assertNotEqual(code, 0, "the grid must stop")
        self.assertIn("Package grid-size Error: A grid of 13 rows and 16 columns has squares too small", log)
        row = "\\layerrow{4}{Sun}{*}{Row 1, columns 12 and 13.}\n"
        code, log, words, pages = self.typeset_changed("planning_grid.tex", row, row + row)
        self.assertNotEqual(code, 0, "the half must stop")
        self.assertRegex(log, r"Package half-sheet Error: Half of the sheet is [\d.]+pt too full")

    def test_no_macro_that_carries_an_answer_prints_it_on_the_student_copy(self):
        """Each answer-carrying macro of each page, given a word of its own: the key prints it, the question copy never."""
        carriers = {"qa": "\\qa{}{ANSWER}", "onlya": "\\onlya{ANSWER}", "fillin": "\\fillin{ANSWER}",
                    "answerroom": "\\answerroom{2cm}{ANSWER}", "partbox": "\\partbox{2cm}{a}{Ask.}{ANSWER}",
                    "hand": "\\hand{ANSWER}", "markernote": "\\markernote{ANSWER}",
                    "work": "\\work{ANSWER}", "bal": "\\bal{ANSWER}", "stepnote": "\\stepnote{ANSWER}", "markflag": "\\markflag{ANSWER}",
                    "answercode": "\\begin{saveanswer}{zq}\nANSWER\n\\end{saveanswer}\n\\answercode{zq}"}
        seen = set()
        for path in sorted(self.folder.glob("*.tex")):
            source = path.read_text(encoding="utf-8")
            if "\n\\begin{document}" not in source:
                continue
            uses = []
            for name, use in carriers.items():
                if re.search(r"\\newcommand\{\\" + name + r"\}", source):
                    uses.append((name, use.replace("ANSWER", "ZQ" + name.upper())))
                    seen.add(name)
            page = source[:source.index("\n\\begin{document}")] + "\n\\begin{document}\n" + "\n\n".join(use for name, use in uses) + "\nEnd.\n\\end{document}\n"
            for answers in (False, True):
                with tempfile.TemporaryDirectory() as other:
                    (Path(other) / "Page.tex").write_text(("\\def\\showanswers{}\n" if answers else "") + page, encoding="utf-8")
                    code, log = compile_tex(Path(other), "Page.tex")
                    self.assertEqual(code, 0, path.name + log[:800])
                    words = pdf_text(Path(other) / "Page.pdf")
                for name, use in uses:
                    self.assertEqual("ZQ" + name.upper() in words, answers, path.name + ": an answer in \\" + name
                                     + (" is missing from the key" if answers else " is on the STUDENT copy"))
        self.assertEqual(seen, set(carriers) - (set() if HAVE_PYGMENTS else {"answercode"}))

    def test_nothing_on_the_student_copy_tells_the_right_option_or_a_blanks_answer(self):
        """The student copy is drawn the same whichever option is right and whatever a blank's answer is."""
        changes = [("Quiz.tex", "\\rch{", "\\ch{")]
        if HAVE_PYGMENTS:
            changes += [("code.tex", "\\rch{", "\\ch{"), ("code.tex", "\ntemperature >= 26\n", "\nx\n")]
        for name, old, new in changes:
            source = (self.folder / name).read_text(encoding="utf-8")
            body = source.index("\n\\begin{document}")
            changed = source[:body] + source[body:].replace(old, new)
            self.assertNotEqual(changed, source)
            with tempfile.TemporaryDirectory() as other:
                (Path(other) / name).write_text(changed, encoding="utf-8")
                code, log = compile_tex(Path(other), name)
                self.assertEqual(code, 0, log[:800])
                drawn = pages_drawn(Path(other) / (Path(name).stem + ".pdf"))
                shipped = pages_drawn(self.folder / (Path(name).stem + ".pdf"))
                self.assertEqual(len(shipped), self.pages(Path(name).stem + ".pdf"), "every page is compared")
                self.assertTrue(drawn == shipped,
                                name + ": the STUDENT copy shows which option is right, or a blank's answer")
        for name in ("Quiz", "code", "planning_grid"):
            if (self.folder / (name + ".pdf")).exists():
                self.assertNotRegex(drawing_commands(self.folder / (name + ".pdf")), r"0\.0784?3? 0\.196\d* 0\.549\d*",
                                    name + ": the answers' blue is on the STUDENT copy")

    def test_the_planning_grid_shows_its_answers_only_in_the_key(self):
        self.assertNotIn("Hull", pdf_text(self.folder / "planning_grid.pdf"))
        self.assertEqual(pdf_text(self.folder / "planning_grid - Answers.pdf").count("Hull"), 2)


PAGE_WITH_CODE = r"""
\begin{document}
Look at \cd{let score = 4}, and at \cd[python]{print(f"\{a\} \% b") \# c}.
\begin{codebox}{swift}
struct Boat {
    var riders: Int = 4   // a comment
}
\end{codebox}
\begin{codebox}{python}
[1, 2]
def area(width):
    return width * 2.5   # a comment
\end{codebox}
\begin{codebox}{java}
int total = 0;
\end{codebox}
\begin{savecode}{saved}{sql}
SELECT name FROM birds;
\end{savecode}
\begin{saveanswer}{twice}
func twice(total_score: Int) -> Int {
    return 2 * total_score   // 50% & #1, ~ "x\n"
}
\end{saveanswer}
\begin{saveanswer}{greeting}
"Hello" + 'x'  # {a_b}
\end{saveanswer}
\begin{codebox}{python}
print(~\codeblank{greeting}{6cm}~)
\end{codebox}
\begin{savecode}{1}{python}
numbered_one = ~5
\end{savecode}
\begin{savecode}{my loop}{python}
spaced_name = 2
\end{savecode}
\cd[python]{after_one = 1}
\qa{\showcode{saved}}{\answercode{twice}}
\showcode{1}\showcode{my loop}
\cdplain{let plain = { total_score }} and \cdplain{\{50\% \& \#1 \\n\}}
\end{document}
"""


@unittest.skipUnless(HAVE_TOOLS and HAVE_PYGMENTS, "needs tectonic, Poppler and Pygments; skipped")
class CodeOnAPrintedPage(unittest.TestCase):
    """#1262: the block patterns/code.tex offers, in each starter it is for."""

    def typeset(self, starter, body, answers=False, options=("-Z", "shell-escape")):
        folder = Path(self.enterContext(tempfile.TemporaryDirectory()))
        source = starter_preamble(starter) + code_block() + body
        # A name with a space and a sign in it, as teachers write them.
        (folder / "Unit 2 & 3.tex").write_text(("\\def\\showanswers{}\n" if answers else "") + source, encoding="utf-8")
        code, log = compile_tex(folder, "Unit 2 & 3.tex", options)
        return folder, code, log

    def colours(self, pdf):
        return set(re.findall(r"([\d.]+ [\d.]+ [\d.]+) rg", drawing_commands(pdf)))

    def test_the_block_works_in_every_starter(self):
        for starter in ("Handout.tex", "Quiz.tex", "Task Cards.tex"):
            for answers in (False, True):
                folder, code, log = self.typeset(starter, PAGE_WITH_CODE, answers)
                self.assertEqual(code, 0, starter + ":\n" + "\n".join(line for line in log.splitlines() if line.startswith("error:")))
                left = sorted(entry.name for entry in folder.iterdir())
                self.assertEqual(left, ["Unit 2 & 3.pdf", "Unit 2 & 3.tex"], "no build file is left")
                printed = pdf_text(folder / "Unit 2 & 3.pdf")
                for words in ("let score = 4", 'print(f"{a} % b") # c', "struct Boat {", "[1, 2]", "def area(width):",
                              "int total = 0;", "let plain = { total_score }", "{50% & #1 \\n}",
                              "numbered_one = ~5", "spaced_name = 2", "after_one = 1"):
                    self.assertIn(words, printed, starter)
                self.assertEqual("SELECT name" in printed, not answers, starter)
                for words in ("func twice(total_score: Int) -> Int {", 'return 2 * total_score   // 50% & #1, ~ "x\\n"',
                              "\"Hello\" + 'x'  # {a_b}"):
                    # Without spaces: the PDF reader may see one between two colours or boxes.
                    self.assertEqual(words.replace(" ", "") in printed.replace(" ", ""), answers, starter + ": " + words)
                self.assertEqual(printed.count("}"), 6 if answers else 4, starter + ": every brace is printed")
                self.assertNotIn("codeblank", printed, starter)
                found = self.colours(folder / "Unit 2 & 3.pdf")
                self.assertIn("1 0.985 0.86", found, "the pale yellow box")
                for colour, what in (("0.66 0.05 0.57", "a keyword"), ("0.11 0.01 0.81", "a number"),
                                     ("0.09 0.46 0", "a comment"), ("0.77 0.1 0.09", "a string")):
                    self.assertTrue(any(same_colour(colour, other) for other in found),
                                    starter + ": " + what + " in Xcode's colour; found " + str(sorted(found)))

    def test_plain_code_has_no_colour(self):
        folder, code, log = self.typeset("Quiz.tex", "\n\\begin{document}\n\\thispagestyle{empty}\\cdplain{let plain = 1}\n\\end{document}\n")
        self.assertEqual(code, 0, log[:1500])
        self.assertEqual(self.colours(folder / "Unit 2 & 3.pdf"), set())

    def test_a_line_wider_than_its_box_stops_the_page(self):
        wide = PAGE_WITH_CODE.replace("int total = 0;", "int total = " + "1 + " * 40 + "0;")
        folder, code, log = self.typeset("Handout.tex", wide)
        self.assertNotEqual(code, 0)
        self.assertRegex(log, r"Package code-width Error: A line of code is [\d.]+pt wider than its yellow box")
        self.assertFalse((folder / "Unit 2 & 3.pdf").exists())

    def stops(self, body, words, options=("-Z", "shell-escape")):
        """The page stops in both copies, and the first error is the line that says what to do."""
        for answers in (False, True):
            folder, code, log = self.typeset("Handout.tex", "\n\\begin{document}\n" + body + "\n\\end{document}\n", answers, options)
            self.assertNotEqual(code, 0, "the page must stop: " + words)
            self.assertFalse((folder / "Unit 2 & 3.pdf").exists())
            first = [line for line in log.splitlines() if line.startswith("error:")][0]
            self.assertRegex(first, words)

    def test_without_pygments_the_page_stops_and_says_so(self):
        self.stops("\\begin{codebox}{python}\nx = 1\n\\end{codebox}", "Package code-colour Error: Pygments did not colour the code", ())

    def test_a_language_pygments_does_not_know_stops_the_page(self):
        self.stops("\\begin{codebox}{swiftt}\nx = 1\n\\end{codebox}", r'Package code-colour Error: .*check the language \("swiftt"\)')

    def test_a_blank_that_cannot_be_made_stops_the_page(self):
        """Pygments makes no blank inside a string: the page would print the macro as typed."""
        saved = "\\begin{saveanswer}{hi}\nHello\n\\end{saveanswer}\n"
        for line in ('print("~\\codeblank{hi}{3cm}~")', "x = '~\\codeblank{hi}{3cm}~'  # hi", 'print(~\\codeblank{"Hello"}{3cm}~)'):
            self.stops(saved + "\\begin{codebox}{python}\n" + line + "\n\\end{codebox}", "Package code-blank Error: A blank in the code at line \\d+ was not made")

    def test_code_saved_under_a_number_is_the_code_that_prints(self):
        """Cards are keyed 1, 2, 3, and the block numbers its own pieces: neither may print the other's code."""
        body = ("\n\\begin{document}\n\\begin{savecode}{2}{python}\nsaved_two = 2\n\\end{savecode}\n"
                "\\cd[python]{first_piece = 1} \\cd[python]{second_piece = 2}\n\n\\showcode{2}\n\\end{document}\n")
        folder, code, log = self.typeset("Handout.tex", body)
        self.assertEqual(code, 0, log[:1500])
        printed = pdf_text(folder / "Unit 2 & 3.pdf")
        for words in ("saved_two = 2", "first_piece = 1", "second_piece = 2"):
            self.assertEqual(printed.count(words), 1, "the wrong code prints: " + words)

    def test_code_shown_by_a_name_nothing_was_saved_under_stops_the_page(self):
        self.stops("What does this print?\\par\\showcode{loop}", 'Package code-name Error: No savecode above this line is named "loop"')

    def test_a_blank_in_a_comment_is_made(self):
        for language, line in (("python", "x = 1  # returns ~\\codeblank{hi}{3cm}~ here"), ("swift", "let x = 1  // returns ~\\codeblank{hi}{3cm}~ here")):
            body = ("\n\\begin{document}\n\\begin{saveanswer}{hi}\nHello\n\\end{saveanswer}\n"
                    "\\begin{codebox}{" + language + "}\n" + line + "\n\\end{codebox}\n\\end{document}\n")
            for answers in (False, True):
                folder, code, log = self.typeset("Handout.tex", body, answers)
                self.assertEqual(code, 0, log[:1500])
                printed = pdf_text(folder / "Unit 2 & 3.pdf")
                self.assertEqual("Hello" in printed, answers, language)
                self.assertNotIn("codeblank", printed, language)

    def test_an_answer_typed_in_the_block_stops_the_page(self):
        self.stops("\\begin{codebox}{python}\nif ~\\codeblank{x > 1}{3cm}~:\n\\end{codebox}", 'Package code-name Error: No saveanswer above this line is named "x > 1"')

    def test_an_answer_wider_than_its_blank_stops_the_page(self):
        self.stops("\\begin{saveanswer}{hi}\nHello, every one of you\n\\end{saveanswer}\n"
                   "\\begin{codebox}{python}\nx = ~\\codeblank{hi}{2cm}~\n\\end{codebox}", r"Package code-blank Error: The answer hi is [\d.]+pt wider than its blank")

    def test_a_block_longer_than_a_page_stops_the_page(self):
        self.stops("\\begin{codebox}{python}\n" + "x = 1\n" * 60 + "\\end{codebox}", "Package code-height Error: A block of code is longer than a page")

    def test_code_on_a_card(self):
        source = fill_in((SKILL / "starters" / "Task Cards.tex").read_text(encoding="utf-8"))
        saved = ("\\renewcommand{\\codesize}{\\fontsize{8pt}{10pt}\\selectfont}\n"
                 "\\begin{savecode}{loop}{python}\nwhile cards > 0:\n    cards -= 1\n\\end{savecode}\n")
        before, after = source.split("% =====================================================================\n% The cards.", 1)
        source = before + code_block() + saved + "% The cards." + after
        saved = "\\begin{saveanswer}{drop}\ncards = cards - 1\n\\end{saveanswer}\n"
        source = source.replace("% The cards.", saved + "% The cards.", 1).replace("  {Two of the five cards are black", "  {\\answercode{drop} Two of the five cards are black", 1)
        source = source.replace("  Look at your five cards.", "  \\showcode{loop} Look at \\cd[python]{cards}.", 1)
        folder = Path(self.enterContext(tempfile.TemporaryDirectory()))
        (folder / "Cards.tex").write_text(source, encoding="utf-8")
        (folder / "Cards - Answers.tex").write_text("\\def\\showanswers{}\n\\input{Cards.tex}\n", encoding="utf-8")
        for name in ("Cards", "Cards - Answers"):
            code, log = compile_tex(folder, name + ".tex")
            self.assertEqual(code, 0, log[:1500])
            printed = pdf_text(folder / (name + ".pdf"))
            self.assertIn("cards -= 1", printed)
            self.assertEqual("cards = cards - 1" in printed.split("\f")[0], False, "the face of a card gives no answer")
            self.assertEqual(printed.count("cards = cards - 1"), 1, "the answer is on the card's back, and in the teacher set")
            self.assertIn("1 0.985 0.86", self.colours(folder / (name + ".pdf")))


def same_colour(wanted, found):
    for one, other in zip(wanted.split(), found.split()):
        if abs(float(one) - float(other)) > 0.02:
            return False
    return True


BROKEN = [
    # (rule, old, new): one deliberate break of the starter per rule
    ("negative-column", "\\begin{NiceTabular}{N{$3$}N{$5$}}[hvlines]", "\\begin{NiceTabular}{N{$3$}C}[hvlines]"),
    ("mixed-column", "\\begin{NiceTabular}{CN{$18.0$}}[hvlines]", "\\begin{NiceTabular}{CC}[hvlines]"),
    ("decimal-places", "$2$ & \\qa{}{$9.0$} \\\\", "$2$ & \\qa{}{$9$} \\\\"),
    ("table-border", "\\begin{NiceTabular}{N{$3$}N{$5$}}[hvlines]", "\\begin{NiceTabular}{N{$3$}N{$5$}}"),
    ("blank-strut", "\\llap{\\rule[-0.2em]{#1}{0.4pt}}}\\rule[-0.2em]{0pt}{2.1em}}", "\\llap{\\rule[-0.2em]{#1}{0.4pt}}}}"),
    ("key-layout", "\\begin{tikzpicture}\\begin{axis}[gridgraph, x=0.42cm, y=0.42cm,\n    xmin=-4,",
     "\\begin{tikzpicture}\\begin{axis}[gridgraph, x=\\qa{0.42cm}{0.3cm}, y=0.42cm,\n    xmin=-4,"),
    ("arrowheads", "domain=-1.45:3.95]{-2*x + 3}", "domain=-4:6]{-2*x + 3}"),
    ("arrowheads", "domain=-1.45:3.95]{-2*x + 3}", "domain=0:2]{-2*x + 3}"),
    ("context-graph", "\\addplot[lineA, domain=0:4]{4.5*x};", "\\addplot[lineA, <->, >=latex, domain=0:4]{4.5*x};"),
    ("corners", "\\newcommand{\\schoolname}{}", "\\newcommand{\\schoolname}{School Name}"),
    ("hints", "\\end{document}\n\\fi\n", "\\fi\n"),
    ("firearms", "A cyclist starts a ride", "firearms. A cyclist starts a ride"),   # the word alone, no context
]


class EachBreakIsNamed(unittest.TestCase):

    def test_a_broken_copy_of_the_starter_names_its_rule(self):
        starter = fill_in((SKILL / "starters" / "Handout.tex").read_text(encoding="utf-8"))
        with tempfile.TemporaryDirectory() as temporary:
            folder = Path(temporary)
            (folder / "Handout - Answers.tex").write_text("\\def\\showanswers{}\n\\input{Handout.tex}\n", encoding="utf-8")
            (folder / "Handout - Hints.tex").write_text("\\def\\showhints{}\n\\input{Handout.tex}\n", encoding="utf-8")
            (folder / "Handout.tex").write_text(starter, encoding="utf-8")
            clean = run_checker(folder / "Handout.tex")
            self.assertEqual(clean.returncode, 0, clean.stdout)
            for rule, old, new in BROKEN:
                self.assertIn(old, starter, "the break for " + rule + " no longer applies")
                (folder / "Handout.tex").write_text(starter.replace(old, new, 1), encoding="utf-8")
                result = run_checker(folder / "Handout.tex")
                self.assertEqual(result.returncode, 1, rule + ": " + result.stdout)
                self.assertRegex(result.stdout, r"(?m)^" + rule + ":", rule)
            # The owner's ruling: a graph only in the key is a note, printed once, never a problem.
            key_only = starter.replace("\\begin{tikzpicture}\\begin{axis}[gridgraph, answerlegend",
                                       "\\onlya{\\begin{tikzpicture}\\begin{axis}[xmin=0]\\end{axis}\\end{tikzpicture}}"
                                       "\\begin{tikzpicture}\\begin{axis}[gridgraph, answerlegend", 1)
            self.assertNotEqual(key_only, starter)
            (folder / "Handout.tex").write_text(key_only, encoding="utf-8")
            result = run_checker(folder / "Handout.tex")
            self.assertEqual(result.returncode, 0, result.stdout)
            self.assertEqual(len(re.findall(r"(?m)^note: key-only-graph:", result.stdout)), 1, result.stdout)
            # The director's direction on his templates: a changed tasks column count is a note too.
            columns = starter.replace("\\begin{tasks}(3)\n  \\task \\qa{$3x + y$}", "\\begin{tasks}(\\qa{3}{2})\n  \\task \\qa{$3x + y$}", 1)
            self.assertNotEqual(columns, starter)
            (folder / "Handout.tex").write_text(columns, encoding="utf-8")
            result = run_checker(folder / "Handout.tex")
            self.assertEqual(result.returncode, 0, result.stdout)
            self.assertRegex(result.stdout, r"(?m)^note: key-columns:")
            # A negative in a centred tabularx column, and in a table whose first column is words.
            for table in ("\\begin{tabularx}{8cm}{|>{\\centering\\arraybackslash}X|>{\\centering\\arraybackslash}X|}\\hline\n"
                          "$x$ & $y$ \\\\ \\hline\n$1$ & $-2$ \\\\ \\hline\n$2$ & $-4$ \\\\ \\hline\n\\end{tabularx}",
                          "\\begin{tabular}{|l|c|}\\hline\nDay & Low \\\\ \\hline\nMonday & $4$ \\\\ \\hline\n"
                          "Tuesday & $-3$ \\\\ \\hline\nFriday & $-1$ \\\\ \\hline\n\\end{tabular}"):
                (folder / "Handout.tex").write_text(starter.replace("\\end{questions}\n\n\\end{document}",
                                                                    "\\end{questions}\n" + table + "\n\\end{document}", 1),
                                                    encoding="utf-8")
                result = run_checker(folder / "Handout.tex")
                self.assertRegex(result.stdout, r"(?m)^negative-column:", table[:30])
            # "Bullet points" and a glue gun are not firearms.
            (folder / "Handout.tex").write_text(starter.replace("A cyclist starts a ride",
                                                                "Use bullet points and a glue gun. A cyclist starts a ride", 1),
                                                encoding="utf-8")
            self.assertEqual(run_checker(folder / "Handout.tex").returncode, 0)
            # The answers file in the course's Media folder during the hints period.
            course = Path(temporary) / "courses" / "MTH1W"
            (course / "Media").mkdir(parents=True)
            config = course / "course_config.json"
            config.write_text("{}", encoding="utf-8")
            (folder / "Handout.tex").write_text(starter, encoding="utf-8")
            self.assertEqual(run_checker(folder / "Handout.tex", "--course-config", config).returncode, 0)
            (course / "Media" / "Handout - with Hints.pdf").write_bytes(b"%PDF-1.4\n")
            (course / "Media" / "Handout - with Answers.pdf").write_bytes(b"%PDF-1.4\n")
            result = run_checker(folder / "Handout.tex", "--course-config", config)
            self.assertEqual(result.returncode, 1, result.stdout)
            self.assertRegex(result.stdout, r"(?m)^answers-in-media:")
            (folder / "Handout.tex").write_text(starter, encoding="utf-8")
            (folder / "Handout.log").write_text("", encoding="utf-8")
            (folder / "Handout-1.png").write_bytes(b"")
            result = run_checker(folder / "Handout.tex")
            self.assertRegex(result.stdout, r"(?m)^build-files:.*Handout\.log")
            self.assertRegex(result.stdout, r"(?m)^build-files:.*Handout-1\.png")

    @unittest.skipUnless(HAVE_TOOLS, "needs tectonic and pdftotext; skipped")
    def test_a_centred_negative_column_prints_use_n_on_the_page(self):
        starter = fill_in((SKILL / "starters" / "Handout.tex").read_text(encoding="utf-8"))
        broken = starter.replace("\\begin{NiceTabular}{N{$3$}N{$5$}}[hvlines]", "\\begin{NiceTabular}{CC}[hvlines]", 1)
        self.assertNotEqual(broken, starter)
        with tempfile.TemporaryDirectory() as temporary:
            folder = Path(temporary)
            (folder / "Handout.tex").write_text(broken, encoding="utf-8")
            code, log = compile_tex(folder, "Handout.tex")
            self.assertEqual(code, 0, log[-2000:])
            self.assertIn("use N", pdf_text(folder / "Handout.pdf"))


SCRIPTS = REPOSITORY / "scripts"


def frontmatter_available():
    try:
        import frontmatter  # noqa: F401
        return True
    except ImportError:
        return False


class TheAnswersCopyStaysHidden(unittest.TestCase):
    """
    The Fable sweep's F1: a copy of a published SHARED exercise page keeps its
    publishForSection<N>: true lines, and the build lets a section's own line
    win over `publish:`. So the skill hides the answers copy by setting EVERY
    per-section line false, and the checker fails a copy that would publish.
    """

    COPY_AS_MADE = "---\ntitle: Practice - Answers\npublishForSection1: true\npublishForSection2: true\npublish: false\n---\nx\n"
    EVERY_LINE_FALSE = "---\ntitle: Practice - Answers\npublishForSection1: false\npublishForSection2: false\n---\nx\n"

    @unittest.skipUnless(frontmatter_available(), "needs python-frontmatter, which the image carries; skipped")
    def test_the_build_publishes_a_copy_that_only_adds_publish_false(self):
        sys.path.insert(0, str(SCRIPTS))
        import build_site
        import frontmatter
        with tempfile.TemporaryDirectory() as temporary:
            page = Path(temporary) / "Practice - Answers.md"
            for text, expected in ((self.COPY_AS_MADE, True), (self.EVERY_LINE_FALSE, False)):
                for section in (1, 2):
                    page.write_text(text, encoding="utf-8")
                    build_site.process_frontmatter(page, section)
                    self.assertEqual(bool(frontmatter.load(page).get("publish")), expected, (text, section))

    def test_the_checker_fails_the_copy_and_passes_it_hidden(self):
        starter = fill_in((SKILL / "starters" / "Handout.tex").read_text(encoding="utf-8"))
        with tempfile.TemporaryDirectory() as temporary:
            folder = Path(temporary) / "handouts"
            folder.mkdir()
            (folder / "Handout.tex").write_text(starter, encoding="utf-8")
            (folder / "Handout - Answers.tex").write_text("\\def\\showanswers{}\n\\input{Handout.tex}\n", encoding="utf-8")
            (folder / "Handout - Hints.tex").write_text("\\def\\showhints{}\n\\input{Handout.tex}\n", encoding="utf-8")
            course = Path(temporary) / "courses" / "MTH1W"
            (course / "Exercises").mkdir(parents=True)
            (course / "Media").mkdir()
            config = course / "course_config.json"
            config.write_text(json.dumps({"section_numbers": [1, 2]}), encoding="utf-8")
            (course / "Exercises" / "Practice.md").write_text(
                "---\ntitle: Practice\npublishForSection1: true\npublishForSection2: true\n"
                "printPdf: \"[[Handout - with Hints.pdf]]\"\n---\n", encoding="utf-8")
            (course / "Media" / "Handout - with Hints.pdf").write_bytes(b"%PDF-1.4\n")
            twin = course / "Exercises" / "Practice - Answers.md"
            twin.write_text(self.COPY_AS_MADE, encoding="utf-8")
            result = run_checker(folder / "Handout.tex", "--course-config", config)
            self.assertEqual(result.returncode, 1, result.stdout)
            self.assertRegex(result.stdout, r"(?m)^answers-copy-published:")
            twin.write_text(self.EVERY_LINE_FALSE, encoding="utf-8")
            result = run_checker(folder / "Handout.tex", "--course-config", config)
            self.assertEqual(result.returncode, 0, result.stdout)
            # The swap, as the skill writes it: the checker stays quiet afterwards.
            (course / "Exercises" / "Practice.md").rename(course / "Exercises" / "Practice - Hints.md")
            (course / "Exercises" / "Practice - Hints.md").write_text(
                "---\ntitle: Practice - Hints\npublishForSection1: false\npublishForSection2: false\n---\n", encoding="utf-8")
            twin.rename(course / "Exercises" / "Practice.md")
            (course / "Exercises" / "Practice.md").write_text(
                "---\ntitle: Practice\npublishForSection1: true\npublishForSection2: true\n"
                "printPdf: \"[[Handout - with Answers.pdf]]\"\n---\n", encoding="utf-8")
            (course / "Media" / "Handout - with Answers.pdf").write_bytes(b"%PDF-1.4\n")
            (course / "Media" / "Handout - with Hints.pdf").unlink()
            result = run_checker(folder / "Handout.tex", "--course-config", config)
            self.assertEqual(result.returncode, 0, result.stdout)


if __name__ == "__main__":
    unittest.main()

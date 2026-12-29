#!/usr/bin/env python3
"""
Diagrams and plots inside a self-check quiz (#511): the pages themselves.

A course is built as test_plots_on_the_site.py builds one, with every kind of
drawing in a quiz's question, in a choice and in its explanation, and once on a
page with no quiz. The drawing in the quiz is the one outside it, byte for
byte, and the site's search and the page's summary read a drawing on a page
with a quiz as they read it on any other page: its description, never its
lettering or the lines typed for it.

It needs the Quartz test_raw_html_pages.py speaks of, and is skipped where that
says. verify.sh runs it in the image with no network. That the drawings can be
SEEN in a browser is browser-checks/rendered_features.mjs, row "quiz drawings".

    python3 -B scripts/test_quiz_diagrams_on_the_site.py
"""
import html
import json
import re
import unittest

from test_plots_on_the_site import BuiltSite, WithQuartz, fence, words_of


class Kind:
    """One kind of drawing: its block, what a screen reader is told of it, and
    words of its own that a student's search must never find."""

    def __init__(self, language: str, body: str, described: str, inner: list):
        self.language = language
        self.body = body
        self.described = described
        self.inner = inner


KINDS = {
    "Triangle": Kind(
        "tikz",
        "% alt: A right triangle with its sides labelled\n\\begin{document}\n\\begin{tikzpicture}\n"
        "  \\draw[thick] (0,0) -- (4,0) -- (4,3) -- cycle;\n  \\node at (2,-0.4) {zebra};\n"
        "\\end{tikzpicture}\n\\end{document}",
        "A right triangle with its sides labelled", ["zebra"]),
    "Circuit": Kind(
        "tikz",
        "% alt: A battery and a resistor in one loop\n\\usepackage{circuitikz}\n\\begin{document}\n"
        "\\begin{circuitikz}\n  \\draw (0,0) to[battery1] (0,3) to[R, l={ohms}] (3,3) -- (3,0) -- (0,0);\n"
        "\\end{circuitikz}\n\\end{document}",
        "A battery and a resistor in one loop", ["ohms"]),
    "Graph": Kind(
        "functionplot", "---\nalt: A line going up\n---\ny = 2x + 7",
        "A line going up", ["2x + 7"]),
    "Statistics": Kind(
        "plot", "type: dotplot\ntitle: Pets\nxLabel: Pets at home\n---\n5, 6, 6, 7, 7, 10",
        "Dot plot: Pets. Pets at home. 6 values, from 5 to 10.", ["5, 6, 6", "Data"]),
    # Quartz gives a Mermaid diagram no description, and the site's search
    # reads its lines on every page, with a quiz or without one.
    "Mermaid": Kind("mermaid", "graph LR\n  A[Seed] --> B[Plant]", "", []),
}


def quoted(text: str, marks: str) -> str:
    lines = []
    for line in text.rstrip("\n").split("\n"):
        lines.append((marks + line).rstrip())
    return "\n".join(lines) + "\n"


def quiz_with(block: str, place: str) -> str:
    """A quiz with `block` in its question, its first choice or its explanation."""
    typed = "> [!quiz] Which one is right?\n"
    if place == "question":
        typed += ">\n" + quoted(block, "> ") + ">\n"
    typed += "> - [ ] First choice\n"
    if place == "choice":
        typed += ">\n" + quoted(block, ">   ") + ">\n"
    typed += "> - [x] Second choice\n"
    if place == "explanation":
        typed += ">\n> > [!explain]- Why\n> > Held back.\n> >\n" + quoted(block, "> > ")
    return typed


PLACES = ("question", "choice", "explanation")


def page_name(name: str, place: str) -> str:
    return f"{name} in {'an' if place == 'explanation' else 'a'} {place}"


def pages() -> dict:
    typed = {}
    for name, kind in KINDS.items():
        block = fence(kind.body, kind.language)
        typed[name] = block
        typed[f"{name} beside a quiz"] = "> [!quiz] Which one?\n> - [ ] First choice\n> - [x] Second choice\n\n" + block
        for place in PLACES:
            typed[page_name(name, place)] = quiz_with(block, place)
    return typed


# The part of a quiz each place is: what it opens with, and what comes after it.
OPENS = {
    "question": '<div class="callout-content"',
    "choice": '<div class="plantoir-quiz-choice-more"',
    "explanation": '<div class="plantoir-quiz-explain"',
}
ENDS = {"question": "<fieldset", "choice": "Second choice", "explanation": "</article>"}


class QuizDiagramsOnTheSiteTests(WithQuartz):

    @classmethod
    def setUpClass(cls) -> None:
        cls.typed = pages()
        cls.site = BuiltSite(cls.a_folder(), cls.typed)
        cls.content = {}
        if cls.site.public is not None:
            index = json.loads((cls.site.public / "static" / "contentIndex.json").read_text(encoding="utf-8"))
            for entry in index.values():
                cls.content[entry["title"]] = html.unescape(entry["content"])

    def drawings(self, markup: str, kind: Kind) -> list:
        # A page written on a PC may end its lines with a carriage return, and
        # a block outside a quiz keeps it in the source it offers to copy,
        # where a block inside a quiz does not. The drawing is the same, so
        # the comparison leaves the carriage returns out (seen on the PC, in
        # tree twenty-eight's suite).
        markup = markup.replace("\\r\\n", "\\n").replace("\r\n", "\n")
        if kind.language == "mermaid":
            return re.findall(r'<pre><button class="expand-button".*?<code class="mermaid".*?</pre>', markup, re.DOTALL)
        engine = "statplot" if kind.language == "plot" else kind.language
        return re.findall(rf'<figure class="pl-figure pl-{engine}".*?</figure>', markup, re.DOTALL)

    def article(self, page: str) -> str:
        self.assertIn(page, self.site.pages, self.site.said[-3000:])
        found = re.search(r"<article.*?</article>", self.site.pages[page], re.DOTALL)
        self.assertIsNotNone(found, page)
        return found.group(0)

    def summaries(self, page: str) -> list:
        """What a search engine and a link's preview are given of the page."""
        found = []
        for said in re.findall(r'<meta (?:name|property)="(?:og:|twitter:)?description" content="([^"]*)"',
                               self.site.pages[page]):
            found.append(html.unescape(said))
        self.assertTrue(found, page)
        return found

    def test_the_site_builds_and_every_quiz_can_be_checked(self) -> None:
        self.assertEqual(self.site.ended, 0, self.site.said[-3000:])
        self.assertEqual(sorted(self.site.pages), sorted(self.typed), self.site.said[-3000:])
        self.assertNotIn("plantoir: error:", self.site.said)
        for name in KINDS:
            for place in PLACES:
                self.assertIn('data-quiz-kind="single"', self.article(page_name(name, place)), (name, place))

    def assert_drawn_the_same_in(self, place: str) -> None:
        for name, kind in KINDS.items():
            with self.subTest(kind=name):
                alone = self.drawings(self.article(name), kind)
                self.assertEqual(len(alone), 1, "not drawn on a page of its own")
                if kind.language in ("tikz", "plot"):
                    self.assertIn("<svg", alone[0])
                article = self.article(page_name(name, place))
                self.assertEqual(self.drawings(article, kind), alone)
                self.assertEqual(article.count(OPENS[place]), 1)
                part = article.split(OPENS[place])[1].split(ENDS[place])[0]
                self.assertEqual(self.drawings(part, kind), alone, f"not in the {place}")

    def test_a_drawing_in_a_question_is_the_one_outside_a_quiz(self) -> None:
        self.assert_drawn_the_same_in("question")

    def test_a_drawing_in_a_choice_is_the_one_outside_a_quiz(self) -> None:
        self.assert_drawn_the_same_in("choice")

    def test_a_drawing_in_an_explanation_is_the_one_outside_a_quiz(self) -> None:
        self.assert_drawn_the_same_in("explanation")

    def assert_search_reads_the_description_alone(self, name: str) -> None:
        kind = KINDS[name]
        for page in (name, f"{name} beside a quiz", page_name(name, "question"), page_name(name, "choice")):
            with self.subTest(page=page):
                for said in [self.content[page]] + self.summaries(page):
                    self.assertIn(kind.described, said)
                    for word in kind.inner:
                        self.assertNotIn(word, said)
        held_back = page_name(name, "explanation")
        for said in [self.content[held_back]] + self.summaries(held_back):
            for word in kind.inner + [kind.described, "Held back"]:
                self.assertNotIn(word, said)

    def test_search_never_reads_a_diagrams_lettering(self) -> None:
        # The word is there to be found: in the drawing, a letter or a run at a time.
        self.assertIn("zebra", words_of(self.article("Triangle")).replace(" ", ""))
        self.assert_search_reads_the_description_alone("Triangle")

    def test_search_never_reads_a_circuits_lettering(self) -> None:
        self.assertIn("ohms", words_of(self.article("Circuit")).replace(" ", ""))
        self.assert_search_reads_the_description_alone("Circuit")

    def test_search_never_reads_a_graphs_typed_lines(self) -> None:
        self.assertIn("2x + 7", words_of(self.article("Graph")))
        self.assert_search_reads_the_description_alone("Graph")

    def test_search_never_reads_a_plots_numbers(self) -> None:
        self.assertIn("5, 6, 6", words_of(self.article("Statistics")))
        self.assert_search_reads_the_description_alone("Statistics")

    def test_a_choice_that_is_only_a_drawing_is_described_by_it(self) -> None:
        """The box of the choice is read with the drawing's description."""
        for name, kind in KINDS.items():
            if kind.described == "":
                continue
            with self.subTest(kind=name):
                article = self.article(page_name(name, "choice"))
                described_by = re.search(r'aria-describedby="([^"]+-choice-1)"', article)
                self.assertIsNotNone(described_by)
                part = article.split(f'id="{described_by.group(1)}"')[1]
                caption = re.search(r'<figcaption class="pl-sr-only">(.*?)</figcaption>', part, re.DOTALL)
                self.assertEqual(words_of(caption.group(1)), kind.described)


if __name__ == "__main__":
    unittest.main()

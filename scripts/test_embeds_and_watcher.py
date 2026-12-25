#!/usr/bin/env python3
"""
Small changes build_site.py makes to a section's own copy of Quartz
v4.5.0, on every build, so a section made by a released version gets them too:

- #1058 a bulleted list or checklist shown from another page keeps the indent
  it has on its own page (`patch_embedded_list_indent`, styles/base.scss);
- #1081 `![[clip.mp4|400]]` draws the video 400 px wide, as it does a picture
  (`patch_video_embed_size`, plugins/transformers/ofm.ts), and #1128 so does
  `![words|400](Media/clip.mp4)`; the same change names the video, and #1168 a
  sound file and a PDF, for a screen reader;
- #1140 `![words|400](Media/picture.png)` draws the picture 400 px wide, as
  `![[picture.png|400]]` does (`patch_picture_embed_size`, the same file);
- #1174 `![words](Media/handout.pdf)` and `![words](Media/market.mp3)` are the
  frame and the player the double bracket form gives
  (`patch_pdf_and_sound_as_pictures`, the same file), and a build that cannot
  make that change stops;
- #940 a picture in a folder whose name ends in v is not a YouTube video
  (`patch_youtube_addresses`, plugins/transformers/ofm.ts), and every video in
  a ready-made course has words in its brackets, which are its player's title;
- #703 the preview server's watcher reads Windows' paths and passes over a
  file that is gone again (`patch_quartz_watcher_paths`, build.ts).

What the site makes of them is checked where Quartz is: the video's HTML in
scripts/check_video_rules_against_the_site.py, the list's place on the page
in browser-checks/task_boxes.mjs.

Stdlib only, so Windows' PythonToolchainTests discovers and runs it too.

Run with:

    python3 scripts/test_embeds_and_watcher.py
"""
import contextlib
import io
import itertools
import json
import re
import shutil
import tempfile
import textwrap
import unittest
from pathlib import Path

import build_site

REPOSITORY = Path(__file__).resolve().parent.parent

# Read from the image's own Quartz v4.5.0, 2026-12-22.
STOCK_BASE_SCSS = '''ul.overflow,
ol.overflow {
  max-height: 400px;
}

.transclude {
  ul {
    padding-left: 1rem;
  }
}

.katex-display {
  overflow-x: auto;
}
'''

STOCK_OFM = '''const videoExtensionRegex = new RegExp(/\\.(mp4|webm|ogg|avi|mov|flv|wmv|mkv|mpg|mpeg|3gp|m4v)$/)
                  if ([".png", ".jpg", ".jpeg", ".gif", ".bmp", ".svg", ".webp"].includes(ext)) {
                    const match = wikilinkImageEmbedRegex.exec(alias ?? "")
                    const alt = match?.groups?.alt ?? ""
                  } else if ([".mp4", ".webm", ".ogv", ".mov", ".mkv"].includes(ext)) {
                    return {
                      type: "html",
                      value: `<video src="${url}" controls></video>`,
                    }
                  } else if (
                    [".mp3", ".webm", ".wav", ".m4a", ".ogg", ".3gp", ".flac"].includes(ext)
                  ) {
                    return {
                      type: "html",
                      value: `<audio src="${url}" controls></audio>`,
                    }
                  } else if ([".pdf"].includes(ext)) {
                    return {
                      type: "html",
                      value: `<iframe src="${url}" class="pdf"></iframe>`,
                    }
                  } else {
            visit(tree, "image", (node, index, parent) => {
              if (parent && index != undefined && videoExtensionRegex.test(node.url)) {
                const newNode: Html = {
                  type: "html",
                  value: `<video controls src="${node.url}"></video>`,
                }
              if (node.tagName === "img" && typeof node.properties.src === "string") {
                const match = node.properties.src.match(ytLinkRegex)
'''


class OneFilePatch(unittest.TestCase):

    def setUp(self):
        self.folder = Path(tempfile.mkdtemp(prefix="embeds-and-watcher-"))
        self.file = self.folder / "quartz-file"

    def tearDown(self):
        shutil.rmtree(self.folder, ignore_errors=True)

    def patched(self, patch, text):
        """What `patch` leaves of `text`, its answer, and what it printed."""
        self.file.write_bytes(text.encode("utf-8"))
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            answer = patch(self.file)
        return self.file.read_bytes().decode("utf-8"), answer, printed.getvalue()

    def assert_made_once_and_only_where_it_fits(self, patch, stock):
        once, answer, _ = self.patched(patch, stock)
        self.assertTrue(answer)
        self.assertNotEqual(once, stock)
        twice, answer, _ = self.patched(patch, once)
        self.assertTrue(answer)
        self.assertEqual(twice, once)
        # Windows: an earlier step of the same build rewrites the file with
        # CR LF, and Quartz itself may have been cloned with it.
        windows, answer, said = self.patched(patch, stock.replace("\n", "\r\n"))
        self.assertTrue(answer, said)
        self.assertEqual(windows, once.replace("\n", "\r\n"))
        twice, answer, _ = self.patched(patch, windows)
        self.assertTrue(answer)
        self.assertEqual(twice, windows)
        other, answer, said = self.patched(patch, "/* another shape */\n")
        self.assertFalse(answer)
        self.assertEqual(other, "/* another shape */\n")
        self.assertIn("⚠️", said)
        self.file.unlink()
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertFalse(patch(self.file))


class EmbeddedListIndentTests(OneFilePatch):

    def test_a_list_in_an_embed_no_longer_has_quartzs_smaller_indent(self):
        text, _, _ = self.patched(build_site.patch_embedded_list_indent, STOCK_BASE_SCSS)
        rule = text[text.index(".transclude {"):text.index(".katex-display")]
        self.assertNotIn("padding-left: 1rem", rule)
        self.assertIn("padding-left: revert;", rule)
        # Nothing else in the file is touched.
        self.assertTrue(text.startswith(STOCK_BASE_SCSS[:STOCK_BASE_SCSS.index(".transclude {")]))
        self.assertTrue(text.endswith(STOCK_BASE_SCSS[STOCK_BASE_SCSS.index("\n.katex-display"):]))

    def test_made_once_and_only_where_it_fits(self):
        self.assert_made_once_and_only_where_it_fits(build_site.patch_embedded_list_indent, STOCK_BASE_SCSS)


class VideoEmbedSizeTests(OneFilePatch):

    def test_the_videos_tag_carries_the_size_typed_after_the_bar(self):
        text, _, _ = self.patched(build_site.patch_video_embed_size, STOCK_OFM)
        self.assertNotIn('<video src="${url}" controls>', text)
        self.assertIn("max-width: 100%", text)
        # The picture's branch, and all else before the video's, is Quartz's own.
        branches = STOCK_OFM.index("                  if ([")
        self.assertIn(STOCK_OFM[branches:STOCK_OFM.index('                  } else if ([".mp4"')], text)

    def test_both_forms_say_what_the_video_is(self):
        # Ruling 209.24L. What a screen reader is given for each way of typing
        # it is in scripts/check_video_rules_against_the_site.py.
        text, _, _ = self.patched(build_site.patch_video_embed_size, STOCK_OFM)
        self.assertEqual(text.count("const plantoirVideoLabel = "), 1)
        self.assertIn('<video src="${url}" aria-label="${plantoirVideoLabel(alias, fp, anchor)}"${sized} controls>', text)
        self.assertIn('<video controls src="${node.url}" aria-label="${plantoirVideoLabel(node.alt, node.url)}"${sized}>', text)

    def test_a_sound_file_and_a_pdf_are_named_by_the_videos_own_rule(self):
        # #1168, ruling 213.12. A sound player is named by aria-label, a frame
        # by its title. What a screen reader is given for each way of typing it
        # is in scripts/check_video_rules_against_the_site.py.
        text, _, _ = self.patched(build_site.patch_video_embed_size, STOCK_OFM)
        self.assertIn('<audio src="${url}" aria-label="${plantoirVideoLabel(alias, fp, anchor)}" controls></audio>', text)
        self.assertIn('<iframe src="${url}${plantoirPdfPage(anchor)}" class="pdf" title="${plantoirVideoLabel(alias, fp, anchor)}"></iframe>', text)
        self.assertNotIn('<audio src="${url}" controls>', text)
        self.assertNotIn('class="pdf"></iframe>', text)

    def test_a_video_is_known_by_its_ending_in_any_capitals(self):
        # Ruling 222.6. Quartz's own list, read without regard to capitals.
        text, _, _ = self.patched(build_site.patch_video_embed_size, STOCK_OFM)
        stock = STOCK_OFM[:STOCK_OFM.index("\n")]
        self.assertTrue(text.startswith(stock.replace("$/)", "$/i)") + "\n"))

    def test_a_video_whose_name_ends_in_m4v_plays_in_the_double_bracket_form_too(self):
        # Ruling 225.G4. Quartz's own list, with the one ending added; the
        # picture form's list has always held it.
        text, _, _ = self.patched(build_site.patch_video_embed_size, STOCK_OFM)
        endings = re.search(r'\[("\.mp4".*?)\]\.includes\(ext\)', text).group(1)
        stock = re.search(r'\[("\.mp4".*?)\]\.includes\(ext\)', STOCK_OFM).group(1)
        self.assertEqual(endings, stock + ', ".m4v"')
        self.assertIn("|m4v)$/i)", text)

    def test_the_picture_form_reads_a_size_by_the_same_expression(self):
        # #1128: ![words|400](Media/clip.mp4), whose words Quartz hands over
        # as the picture's alt.
        text, _, _ = self.patched(build_site.patch_video_embed_size, STOCK_OFM)
        self.assertNotIn('<video controls src="${node.url}">', text)
        read = re.findall(r"const size = /(.+)/\.exec\((alias|node\.alt) \?\? \"\"\)\?\.groups", text)
        self.assertEqual([source for _, source in read], ["alias", "node.alt"])
        self.assertEqual(read[0][0], read[1][0])

    def test_a_number_at_the_end_of_a_videos_words_is_not_a_size(self):
        text, _, _ = self.patched(build_site.patch_video_embed_size, STOCK_OFM)
        written = re.search(r'const size = /(.+)/\.exec\(alias \?\? ""\)\?\.groups', text)
        self.assertIsNotNone(written, "the video's size is not read by an expression of its own")
        size = re.compile(written.group(1).replace("(?<", "(?P<"))
        # What follows the first bar, as Quartz hands it over.
        for typed, expected in (("400", ("400", None)), ("400x300", ("400", "300")),
                                ("the finished game|400", ("400", None)),
                                ("the finished game | 400x300 ", ("400", "300")),
                                ("Lesson 3", None), ("Unit 1, Day 4", None),
                                ("Demo 2026-12-22", None), ("Lesson3", None),
                                ("the finished game", None), ("", None)):
            found = size.search(typed)
            self.assertEqual((found["width"], found["height"]) if found else None, expected, typed)

    def test_made_once_and_only_where_it_fits(self):
        self.assert_made_once_and_only_where_it_fits(build_site.patch_video_embed_size, STOCK_OFM)


class PictureEmbedSizeTests(OneFilePatch):

    def test_a_picture_reads_its_size_as_a_video_does(self):
        # #1140: ![words|400](Media/picture.png). What the site makes of it is
        # in scripts/check_video_rules_against_the_site.py.
        text, _, _ = self.patched(build_site.patch_picture_embed_size, STOCK_OFM)
        text, _, _ = self.patched(build_site.patch_video_embed_size, text)
        read = re.findall(r"= /(.+)/\.exec\((?:alias|node\.alt|words)(?: \?\? \"\")?\)", text)
        self.assertEqual(len(read), 3, "both forms of a video and the picture form of a picture")
        self.assertEqual(len(set(read)), 1, "a size is not read by one expression")

    def test_the_order_of_the_two_changes_does_not_matter(self):
        picture_first, _, _ = self.patched(build_site.patch_picture_embed_size, STOCK_OFM)
        picture_first, _, _ = self.patched(build_site.patch_video_embed_size, picture_first)
        video_first, _, _ = self.patched(build_site.patch_video_embed_size, STOCK_OFM)
        video_first, _, _ = self.patched(build_site.patch_picture_embed_size, video_first)
        self.assertEqual(picture_first, video_first)

    def test_made_once_and_only_where_it_fits(self):
        self.assert_made_once_and_only_where_it_fits(build_site.patch_picture_embed_size, STOCK_OFM)


class PdfPageInCapitalsTests(OneFilePatch):

    # Ruling 222.7. Read from the image's own quartz/util/path.ts, v4.5.0.
    STOCK_PATH = '''export function splitAnchor(link: string): [string, string] {
  let [fp, anchor] = link.split("#", 2)
  if (fp.endsWith(".pdf")) {
    return [fp, anchor === undefined ? "" : `#${anchor}`]
  }
'''

    def test_a_pdf_is_known_by_its_ending_in_any_capitals(self):
        text, _, _ = self.patched(build_site.patch_pdf_page_in_capitals, self.STOCK_PATH)
        self.assertIn('if (fp.toLowerCase().endsWith(".pdf")) {', text)

    def test_made_once_and_only_where_it_fits(self):
        self.assert_made_once_and_only_where_it_fits(build_site.patch_pdf_page_in_capitals, self.STOCK_PATH)

    def test_every_build_makes_the_change(self):
        source = (REPOSITORY / "scripts" / "build_site.py").read_text(encoding="utf-8")
        self.assertIn('    patch_pdf_page_in_capitals(output_dir / "quartz" / "util" / "path.ts")\n', source)


class PdfAndSoundAsPicturesTests(OneFilePatch):

    # #1174, ruling 220.9. What the site makes of each way of typing it, and
    # that a picture is the same to the byte, is in
    # scripts/check_video_rules_against_the_site.py.

    def test_each_is_the_tag_the_double_bracket_form_gives(self):
        text, _, _ = self.patched(build_site.patch_video_embed_size, STOCK_OFM)
        text, _, _ = self.patched(build_site.patch_pdf_and_sound_as_pictures, text)
        for tag, name in (("iframe", "title"), ("audio", "aria-label")):
            written = re.findall(rf'<{tag} src="\$\{{(?:url|address)\}}(?:\$\{{plantoirPdfPage\(anchor\)\}})?"[^`]*</{tag}>', text)
            self.assertEqual(len(written), 2, tag)
            bracket = written[0].replace("${url}", "").replace("${plantoirPdfPage(anchor)}", "").replace("plantoirVideoLabel(alias, fp, anchor)", "label")
            self.assertEqual(written[1].replace("${address}", ""), bracket)
            self.assertIn(name + '="${label}"', bracket)

    def test_the_sound_endings_are_quartzs_own_less_its_video_ones(self):
        text, _, _ = self.patched(build_site.patch_pdf_and_sound_as_pictures, STOCK_OFM)
        listed = re.search(r'\[("\.mp3".*?)\]\.includes\(ext\)', STOCK_OFM).group(1)
        videos = re.search(r"\(mp4\|(.+?)\)", STOCK_OFM).group(0).strip("()").split("|")
        sounds = []
        for ending in re.findall(r'"\.(\w+)"', listed):
            if ending not in videos:
                sounds.append(ending)
        self.assertIn(r"/\.(?:" + "|".join(sounds) + r")$/i.test(plantoirFile)", text)

    def test_the_order_of_the_three_changes_does_not_matter(self):
        changes = (build_site.patch_video_embed_size, build_site.patch_picture_embed_size,
                   build_site.patch_pdf_and_sound_as_pictures)
        results = set()
        for order in itertools.permutations(changes):
            text = STOCK_OFM
            for change in order:
                text, answer, said = self.patched(change, text)
                self.assertTrue(answer, said)
            results.add(text)
        self.assertEqual(len(results), 1)

    def test_made_once_and_only_where_it_fits(self):
        self.assert_made_once_and_only_where_it_fits(build_site.patch_pdf_and_sound_as_pictures, STOCK_OFM)

    def test_a_build_that_cannot_make_the_change_stops(self):
        # The build's own lines, run on a Quartz file of another shape, on one
        # only the video's change fits, and on one that fits both.
        source = (REPOSITORY / "scripts" / "build_site.py").read_text(encoding="utf-8")
        start = source.index("    videos_changed = patch_video_embed_size(")
        end = source.index("        sys.exit(1)\n", start) + len("        sys.exit(1)\n")
        lines = textwrap.dedent(source[start:end])
        ofm = self.folder / "quartz" / "plugins" / "transformers" / "ofm.ts"
        ofm.parent.mkdir(parents=True)
        without_the_picture_step = STOCK_OFM.replace("index != undefined && videoExtensionRegex", "videoExtensionRegex")
        self.assertNotEqual(without_the_picture_step, STOCK_OFM)
        for text, stops in (("/* another shape */\n", True), (without_the_picture_step, True), (STOCK_OFM, False)):
            ofm.write_text(text, encoding="utf-8")
            stopped = False
            printed = io.StringIO()
            with contextlib.redirect_stdout(printed):
                try:
                    exec(lines, dict(vars(build_site), output_dir=self.folder))
                except SystemExit as stop:
                    stopped = True
                    self.assertEqual(stop.code, 1)
            self.assertEqual(stopped, stops, text[:60])
            self.assertEqual("is not the shape this build knows" in printed.getvalue(), stops)


class YouTubeAddressTests(OneFilePatch):

    def test_quartzs_own_step_reads_a_youtube_address_only(self):
        # #940: Media/Dev/diagram.png is a picture. What the site makes of it
        # is in scripts/check_video_rules_against_the_site.py.
        text, _, _ = self.patched(build_site.patch_youtube_addresses, STOCK_OFM)
        written = re.search(r"&& /(\^.+)/i\.test\(node\.properties\.src\)\) \{", text)
        self.assertIsNotNone(written, "Quartz's YouTube step is not limited to YouTube's addresses")
        rules = (REPOSITORY / "support" / "quartz" / "plugins" / "transformers" / "videoRules.js").read_text(
            encoding="utf-8")
        self.assertIn(f"const YOUTUBE_ADDRESS = /{written.group(1)}/i\n", rules,
                      "the site's two YouTube steps do not agree on what a YouTube address is")

    def test_made_once_and_only_where_it_fits(self):
        self.assert_made_once_and_only_where_it_fits(build_site.patch_youtube_addresses, STOCK_OFM)


class NotAVideoTests(unittest.TestCase):

    def test_the_site_says_the_contracts_sentence_for_each_host(self):
        # Ruling 209.22. Which addresses get it is in
        # scripts/check_video_rules_against_the_site.py.
        shared = json.loads((REPOSITORY / "contracts" / "shared-rules.json").read_text(encoding="utf-8"))
        sentences = shared["videoEmbeds"]["notes"]["notAVideo"]
        self.assertEqual(sorted(sentences), ["vimeo", "youtube"])
        rules = (REPOSITORY / "support" / "quartz" / "plugins" / "transformers" / "videoRules.js").read_text(
            encoding="utf-8")
        for host, sentence in sentences.items():
            self.assertIn(f'  {host}:\n    "{sentence}",\n', rules, host)


class WatcherPathTests(OneFilePatch):

    def stock_build_ts(self):
        """patches/build.ts as it was before #703, which is what a section
        made by a released version carries."""
        text = (REPOSITORY / "patches" / "build.ts").read_text(encoding="utf-8")
        for before, after in build_site.WATCHER_PATHS_REPLACEMENTS:
            self.assertEqual(text.count(after), 1, after)
            text = text.replace(after, before)
        self.assertNotIn(build_site.WATCHER_PATHS_MARKER, text)
        return text

    def test_a_released_sections_copy_becomes_the_images_own(self):
        text, answer, _ = self.patched(build_site.patch_quartz_watcher_paths, self.stock_build_ts())
        self.assertTrue(answer)
        self.assertEqual(text, (REPOSITORY / "patches" / "build.ts").read_text(encoding="utf-8"))

    def test_every_event_of_the_watcher_is_read_with_forward_slashes(self):
        text = (REPOSITORY / "patches" / "build.ts").read_text(encoding="utf-8")
        for event in ("add", "change", "unlink"):
            start = text.index(f'.on("{event}", (')
            handler = text[start:text.index("changes.push", start)]
            self.assertIn("const fp = toPosixPath(rawFp)", handler, event)
            self.assertLess(handler.index("toPosixPath"), handler.index("buildData.ignored(fp)"), event)

    def test_a_file_that_is_gone_again_is_passed_over_before_any_page_is_read(self):
        text = (REPOSITORY / "patches" / "build.ts").read_text(encoding="utf-8")
        gone = text.index('if (type !== "delete" && !existsSync(')
        self.assertLess(text.index("changesSinceLastBuild[change.path] = change.type"), gone)
        self.assertLess(gone, text.index("await parseMarkdown(ctx, pathsToParse)"))

    def test_made_once_and_only_where_it_fits(self):
        self.assert_made_once_and_only_where_it_fits(
            build_site.patch_quartz_watcher_paths, self.stock_build_ts())


class ReadyMadeCourseVideoTests(unittest.TestCase):
    """#940: the words in the brackets are a player's title, which a screen
    reader reads out, so every video in a ready-made course has them."""

    VIDEO = re.compile(r"!\[([^\]]*)\]\((https?://[^)\s]*(?:youtube|youtu\.be|vimeo)[^)\s]*)\)")

    def videos_in(self, folder, pattern):
        """Every (page, line, words, whole form) under folder."""
        found = []
        for page in sorted(folder.glob(pattern)):
            lines = page.read_text(encoding="utf-8").splitlines()
            for number, line in enumerate(lines, start=1):
                for video in self.VIDEO.finditer(line):
                    words = re.sub(r"\|\s*\d+(x\d+)?\s*$", "", video.group(1)).strip()
                    found.append((page.relative_to(REPOSITORY).as_posix(), number, words, video.group(0)))
        return found

    def test_every_video_in_a_ready_made_course_says_what_it_is(self):
        videos = self.videos_in(REPOSITORY / "support" / "example_content", "**/*.md")
        self.assertGreaterEqual(len(videos), 6, "the ready-made courses' videos were not found")
        untitled = [f"{page} line {line}" for page, line, words, _ in videos if words == ""]
        self.assertEqual(untitled, [])

    def test_two_videos_on_one_page_do_not_share_a_title(self):
        titles = {}
        for page, line, words, _ in self.videos_in(REPOSITORY / "support" / "example_content", "**/*.md"):
            self.assertNotIn((page, words), titles, f"{page} line {line}")
            titles[(page, words)] = line

    def test_help_shows_a_ready_made_courses_video_as_the_course_has_it(self):
        in_courses = {form for _, _, _, form in
                      self.videos_in(REPOSITORY / "support" / "example_content", "**/*.md")}
        in_help = self.videos_in(REPOSITORY / "help" / "pages", "subject-*.md")
        self.assertGreaterEqual(len(in_help), 3, "Help's subject pages show no video")
        for page, line, _, form in in_help:
            self.assertIn(form, in_courses, f"{page} line {line}")


class WiringTests(unittest.TestCase):

    def test_every_build_makes_the_six_changes(self):
        # In the part of build_section that runs on EVERY build: after the
        # block that only a new or fully rebuilt section goes through.
        source = (REPOSITORY / "scripts" / "build_site.py").read_text(encoding="utf-8")
        always = source.index("    install_quartz_additions(output_dir)\n")
        for call in ('patch_embedded_list_indent(output_dir / "quartz" / "styles" / "base.scss")',
                     'videos_changed = patch_video_embed_size(output_dir / "quartz" / "plugins" / "transformers" / "ofm.ts")',
                     'pdf_and_sound_changed = patch_pdf_and_sound_as_pictures(output_dir / "quartz" / "plugins" / "transformers" / "ofm.ts")',
                     'patch_picture_embed_size(output_dir / "quartz" / "plugins" / "transformers" / "ofm.ts")',
                     'patch_youtube_addresses(output_dir / "quartz" / "plugins" / "transformers" / "ofm.ts")',
                     'patch_quartz_watcher_paths(output_dir / "quartz" / "build.ts")'):
            self.assertEqual(source.count("\n    " + call), 1, call)
            self.assertGreater(source.index("\n    " + call), always, call)


if __name__ == "__main__":
    unittest.main()

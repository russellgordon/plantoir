#!/usr/bin/env python3
"""
Unit tests for what build.py reads from data rather than from the pages.

The counts a page quotes, the Mac-only notes and the download cards all
come from `support/` and `site.json`, and two
`--check` refusals keep them that way: a count typed into a page, and a word
for the machinery. Pure stdlib, no network. Run with:

    python3 website/test_build_data.py
"""
import json
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import build  # noqa: E402
import update_feeds  # noqa: E402
import windows_feed  # noqa: E402


def expected_pin(site_version: str, platform_version: str):
    """The version a download card is pinned to, or None (#500, #861).

    ``platform_version`` is the newest release in that platform's update
    feed. A platform whose feed is at (or, mid-cut, above) the site's version
    line has its asset in the newest release; one below it does not, and its
    card points at the feed's newest release, the last one its installer
    joined."""
    if windows_feed.version_key(platform_version) >= windows_feed.version_key(site_version):
        return None
    return platform_version


def last_shipped_versions(feeds: dict) -> dict:
    """The version each platform's card is judged against (#500, #861): the
    newest release in that platform's update feed, the last one its
    installer joined. Until #861 this read each platform's project file;
    since #861 that number names the release being BUILT, raised on `dev`
    when work starts, so it says nothing about what shipped."""
    return {
        "Windows": windows_feed.newest_item(feeds["Windows"].read_bytes())["version"],
        "macOS": update_feeds.newest_version(feeds["macOS"]),
    }


def card_pin_problems(site: dict, feeds: dict) -> list:
    """Every card whose pin is not the one its feed calls for, or that points
    at a release whose feed has no such download (a 404)."""
    versions = last_shipped_versions(feeds)
    problems: list = []
    for entry in site["downloads"]:
        platform = entry["platform"]
        version = versions[platform]
        if version is None:
            problems.append(f"{platform}: its feed offers nothing")
            continue
        pin = entry.get("pinned")
        wanted_pin = expected_pin(site["version"], version)
        if pin != wanted_pin:
            problems.append(f"{platform}: pinned {pin}, but its feed is at {version} and the site at "
                            f"{site['version']}, so it should be {wanted_pin}")
            continue
        if pin is None:
            continue
        if windows_feed.version_key(pin) >= windows_feed.version_key(site["version"]):
            problems.append(f"{platform}: pinned {pin}, at or above the site's {site['version']}")
        wanted = f"/releases/download/v{pin}/{entry['asset']}"
        found = False
        for item in update_feeds.items_of(feeds[platform]):
            if item["url"].endswith(wanted):
                found = True
        if not found:
            problems.append(f"no {platform} feed item downloads {wanted}: the pinned card would 404")
    return problems


MAC_FEED_ITEM = ('<item><sparkle:version>{build}</sparkle:version>'
                 '<sparkle:shortVersionString>{version}</sparkle:shortVersionString>'
                 '<enclosure url="https://github.com/russellgordon/plantoir/releases/download/v{version}/'
                 'Plantoir-macOS.dmg" length="1" /></item>')
WINDOWS_FEED_ITEM = ('<item><sparkle:version>{version}</sparkle:version>'
                     '<enclosure url="https://github.com/russellgordon/plantoir/releases/download/v{version}/'
                     'PlantoirSetup.exe" sparkle:version="{version}" length="1" /></item>')


def write_feed(path: Path, items: list) -> Path:
    path.write_text('<?xml version="1.0" encoding="utf-8"?><rss version="2.0" '
                    'xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle"><channel>'
                    + "".join(items) + "</channel></rss>", encoding="utf-8")
    return path


def make_support(root: Path, payloads: dict, catalogue: list) -> Path:
    """A folder shaped like support/: payload manifests and the Ontario list."""
    support = root / "support"
    for code, jurisdiction in payloads.items():
        folder = support / "example_content" / code
        folder.mkdir(parents=True)
        manifest: dict = {"shared_folders": []}
        if jurisdiction is not None:
            manifest["jurisdiction"] = jurisdiction
        (folder / "manifest.json").write_text(json.dumps(manifest), encoding="utf-8")
    listing: dict = {}
    for code in catalogue:
        listing[code] = {"formal_name": code, "short_name": code}
    (support / "ontario_secondary_courses.json").write_text(json.dumps(listing), encoding="utf-8")
    return support


class CountsTests(unittest.TestCase):

    def test_counts_follow_the_folders(self):
        catalogue: list = []
        for number in range(260):
            catalogue.append(f"AAA{number:03d}")
        with tempfile.TemporaryDirectory() as temporary:
            support = make_support(
                Path(temporary),
                {"AAA000": None, "AAA001": "ON", "BCX11": "BC"},
                catalogue,
            )
            counts = build.site_counts(support)
        self.assertEqual(counts["ready_made_ontario"], "2")
        self.assertEqual(counts["ready_made_bc"], "1")
        self.assertEqual(counts["ready_made_other_sentence"], ", and one British Columbia course")
        self.assertEqual(counts["skeleton_codes_exact"], "258")
        self.assertEqual(counts["skeleton_codes"], "300")

    def test_two_british_columbia_courses_are_counted_in_words(self):
        with tempfile.TemporaryDirectory() as temporary:
            support = make_support(Path(temporary), {"A": "BC", "B": "BC"}, ["X"])
            counts = build.site_counts(support)
        self.assertEqual(counts["ready_made_other_sentence"], ", and two British Columbia courses")

    def test_no_other_jurisdiction_says_nothing(self):
        with tempfile.TemporaryDirectory() as temporary:
            support = make_support(Path(temporary), {"A": None}, ["A", "B"])
            counts = build.site_counts(support)
        self.assertEqual(counts["ready_made_other_sentence"], "")

    def test_real_counts_are_consistent(self):
        counts = build.site_counts()
        payloads = list((build.SUPPORT / "example_content").glob("*/manifest.json"))
        self.assertEqual(int(counts["ready_made_ontario"]) + int(counts["ready_made_bc"]), len(payloads))
        # One of the payloads is British Columbia's; "39 Ontario" was wrong.
        self.assertGreaterEqual(int(counts["ready_made_bc"]), 1)
        catalogue = json.loads((build.SUPPORT / "ontario_secondary_courses.json").read_text(encoding="utf-8"))
        ontario_payload_codes: set = set()
        for manifest_path in payloads:
            manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
            if str(manifest.get("jurisdiction", "ON")).upper() == "ON":
                ontario_payload_codes.add(manifest_path.parent.name)
        outline_codes = 0
        for code in catalogue:
            if code not in ontario_payload_codes:
                outline_codes += 1
        self.assertEqual(counts["skeleton_codes_exact"], str(outline_codes))

    def test_about_rounds_to_the_nearest_hundred(self):
        self.assertEqual(build.about(1892), "1,900")
        self.assertEqual(build.about(1849), "1,800")


class TypedCountTests(unittest.TestCase):

    def test_typed_count_is_refused(self):
        problems = build.typed_count_problems("x.html", "<p>For 38 Ontario courses, a ready-made course.</p>")
        self.assertEqual(len(problems), 1)
        self.assertIn("x.html:1", problems[0])

    def test_line_number_points_at_the_source(self):
        problems = build.typed_count_problems("x.html", "<p>one</p>\n<p>about 1,900 other codes</p>", first_line=10)
        self.assertEqual(len(problems), 1)
        self.assertIn("x.html:11", problems[0])

    def test_placeholder_is_not_a_typed_count(self):
        problems = build.typed_count_problems("x.html", "<p>For {{ready_made_ontario}} Ontario courses.</p>")
        self.assertEqual(problems, [])

    def test_a_number_in_another_sentence_is_not_a_count(self):
        body = "<p>Windows 10 or 11 (64-bit). A few gigabytes, plus whatever your courses need.</p>"
        self.assertEqual(build.typed_count_problems("x.html", body), [])

    def test_a_school_year_is_not_a_count(self):
        self.assertEqual(build.typed_count_problems("x", "Reference Courses, 2025–26, and a course"), [])

    def test_the_real_pages_type_no_count(self):
        for page in build.load_pages():
            self.assertEqual(build.typed_count_problems(page["slug"], page["body"], page["body_line"]), [])


class MachineryTests(unittest.TestCase):

    def test_machinery_word_is_refused(self):
        problems = build.machinery_problems("x.html", "<p>The toolchain builds it.</p>")
        self.assertEqual(len(problems), 1)

    def test_code_and_comments_are_not_read(self):
        body = "<p>Set <code>SUEnableAutomaticChecks</code>.</p><!-- the docker image -->"
        self.assertEqual(build.machinery_problems("x.html", body), [])

    def test_an_api_token_is_allowed(self):
        # Cloudflare asks for an "API token" by that name.
        self.assertEqual(build.machinery_problems("x.html", "<p>Create an API token.</p>"), [])

    def test_the_real_pages_name_no_machinery(self):
        for page in build.load_pages():
            self.assertEqual(build.machinery_problems(page["slug"], page["body"], page["body_line"]), [])

    def test_a_3d_model_is_allowed_and_a_bare_model_is_not(self):
        # #691: the feature's own name, and its button's. Any other "model"
        # is still a language model to this check.
        for sentence in ("A 3D model opens in the page.", "3D models turn.", "A button named Open the model."):
            with self.subTest(sentence=sentence):
                self.assertEqual(build.machinery_problems("x.html", f"<p>{sentence}</p>"), [])
        for sentence in ("The model opens in the page.", "A language model reads it."):
            with self.subTest(sentence=sentence):
                self.assertEqual(len(build.machinery_problems("x.html", f"<p>{sentence}</p>")), 1)

    def test_what_runs_the_code_is_never_named(self):
        # #562: the Code page says what students get, never what runs it.
        for sentence in ("Python runs on Pyodide.", "Swift is compiled to WebAssembly.",
                         "A wasm file per block.", "It runs in a worker.", "Two web workers."):
            with self.subTest(sentence=sentence):
                self.assertEqual(len(build.machinery_problems("x.html", f"<p>{sentence}</p>")), 1)


class AvailabilityTests(unittest.TestCase):

    SITE = {"availability": {"note": "On the Mac.", "features": {"clubs": {"windows": False},
                                                                 "maps": {"windows": True}}}}

    def test_availability_renders_until_windows_has_it(self):
        problems: list = []
        self.assertIn("On the Mac.", build.expand_availability("{{availability:clubs}}", self.SITE, problems, "x"))
        self.assertEqual(build.expand_availability("{{availability:maps}}", self.SITE, problems, "x"), "")
        self.assertEqual(problems, [])

    def test_an_unknown_key_is_a_problem(self):
        problems: list = []
        build.expand_availability("{{availability:nothing}}", self.SITE, problems, "x")
        self.assertEqual(len(problems), 1)

    def test_every_key_the_pages_use_is_known(self):
        site = build.read_json(build.WEBSITE / "site.json")
        for page in build.load_pages():
            problems: list = []
            build.expand_availability(page["body"], site, problems, page["slug"])
            self.assertEqual(problems, [])


class DownloadTests(unittest.TestCase):

    def test_download_cards_from_data(self):
        site = {"downloads": [
            {"platform": "macOS", "asset": "Plantoir-macOS.dmg", "meta": "Mac", "pinned": None},
            {"platform": "Windows", "asset": "PlantoirSetup.exe", "meta": "PC", "pinned": "1.1.0"},
        ]}
        html = build.download_cards_html(site)
        self.assertIn("{{repo_url}}/releases/latest/download/Plantoir-macOS.dmg", html)
        self.assertIn("{{repo_url}}/releases/download/v1.1.0/PlantoirSetup.exe", html)
        self.assertIn("PC &middot; version 1.1.0", html)
        self.assertNotIn("Mac &middot; version", html)

    def test_the_expected_pin_follows_the_newest_release_in_the_feed(self):
        # #500, #861: the rule, without the real files. A platform whose feed
        # offers the site's version shipped in the newest release, so its
        # card is unpinned; one whose feed lags is pinned to the feed's
        # newest release, the last one its installer joined.
        self.assertIsNone(expected_pin("1.9.3", "1.9.3"))
        self.assertEqual(expected_pin("1.9.3", "1.9.0"), "1.9.0")
        self.assertEqual(expected_pin("2.0.0", "1.9.3"), "1.9.3")
        # A feed rebuilt ahead of the site's version line is a cut in
        # progress for that platform: it is shipping, so it is not pinned.
        self.assertIsNone(expected_pin("1.9.3", "1.9.4"))

    def test_the_cards_are_pinned_exactly_where_the_newest_release_lacks_an_installer(self):
        # #500: this test used to compare the Windows pin with a literal
        # ("1.4.5", then "1.7.1", ... "1.9.0") that had to be edited at every
        # mac-only cut and every Windows catch-up, and failed in between. The
        # expectation now comes from the data a cut already moves: the update
        # feeds, whose newest item is the last release each platform's
        # installer joined, and whose items name the release each was
        # uploaded to (the proof that a pinned card points at a release that
        # HAS the asset, rather than at a 404). Until #861 it read each
        # platform's project version instead; since #861 that number names
        # the release being BUILT, raised on `dev` when work starts, so it
        # says nothing about what shipped. The history of which card was
        # pinned when is in site.json's downloads_note.
        site = build.read_json(build.WEBSITE / "site.json")
        feeds = {
            "Windows": build.WEBSITE / "updates" / "windows.xml",
            "macOS": build.WEBSITE / "updates" / "macos.xml",
        }
        seen: set = set()
        for entry in site["downloads"]:
            seen.add(entry["platform"])
        self.assertEqual(seen, {"Windows", "macOS"})
        self.assertEqual(card_pin_problems(site, feeds), [])

    def test_a_cut_that_skips_the_mac_pins_its_card_while_its_number_is_ahead(self):
        # #861, the behaviour that changed, with the REAL mac-app/project.yml,
        # whose MARKETING_VERSION names the release being built (2.0.0 when
        # this was written). A Windows-only cut one patch above the mac's
        # last release: the site's version line moves, the Windows feed
        # gains that release, the mac feed does not, so the mac card is
        # pinned to the mac's last release. Judged by the project number, as
        # before #861, the mac looked like it was shipping and the right pin
        # was called wrong.
        mac_released = update_feeds.newest_version(build.WEBSITE / "updates" / "macos.xml")
        parts = mac_released.split(".")
        windows_only = f"{parts[0]}.{parts[1]}.{int(parts[2]) + 1}"
        self.assertGreater(windows_feed.version_key(update_feeds.marketing_version(
            build.REPO / "mac-app" / "project.yml")), windows_feed.version_key(windows_only),
            "this case needs MARKETING_VERSION ahead of the Windows-only cut")
        with tempfile.TemporaryDirectory() as temporary:
            folder = Path(temporary)
            feeds = {
                "macOS": write_feed(folder / "macos.xml", [MAC_FEED_ITEM.format(version=mac_released, build=1)]),
                "Windows": write_feed(folder / "windows.xml", [WINDOWS_FEED_ITEM.format(version=mac_released),
                                                              WINDOWS_FEED_ITEM.format(version=windows_only)]),
            }
            site = {"version": windows_only, "downloads": [
                {"platform": "macOS", "asset": "Plantoir-macOS.dmg", "pinned": mac_released},
                {"platform": "Windows", "asset": "PlantoirSetup.exe"},
            ]}
            self.assertEqual(card_pin_problems(site, feeds), [])
            site["downloads"][0]["pinned"] = None
            self.assertEqual(len(card_pin_problems(site, feeds)), 1, "a forgotten pin must be caught")


class ShortcutTests(unittest.TestCase):

    def test_math_lands_on_the_diagrams_and_graphs_section(self):
        # #486 promised /math; it lands on a section of the Visualizations
        # page (called Interactive until DECISIONS 41 renamed it).
        site = build.read_json(build.WEBSITE / "site.json")
        destinations = {}
        for shortcut in build.shortcuts(site):
            destinations[shortcut["from"]] = shortcut["to"]
        self.assertEqual(destinations.get("math"), "visualizations/#diagrams-and-graphs")
        page = build.shortcut_page(site, destinations["math"])
        self.assertIn('url=../visualizations/#diagrams-and-graphs"', page)

    def test_a_shortcut_to_a_missing_section_or_page_is_a_problem(self):
        site = {"shortcuts": {"to": [{"from": "math", "to": "interactive/#nowhere"},
                                     {"from": "x", "to": "missing/"},
                                     {"from": "features", "to": "interactive/"}]}}
        rendered = {"interactive": '<section id="here"></section>', "features": ""}
        problems = build.shortcut_problems(site, ["interactive", "features"], rendered)
        self.assertEqual(len(problems), 3, problems)

    def test_no_element_is_called_math_on_a_page_with_a_graph(self):
        # function-plot reads window.math, which an element with id="math"
        # becomes: every graph on the page then fails (measured 2026-10-09).
        for name in ("visualizations.html", "printing.html"):
            page = (build.WEBSITE / "pages" / name).read_text(encoding="utf-8")
            self.assertNotIn('id="math"', page, name)


class FragmentTests(unittest.TestCase):

    def test_a_link_to_a_missing_section_is_a_problem(self):
        rendered = {"index": '<a href="./features/#nowhere">x</a>', "features": '<section id="here"></section>'}
        self.assertEqual(len(build.broken_fragment_problems(rendered)), 1)

    def test_a_link_to_a_section_that_exists_is_fine(self):
        rendered = {"index": '<a href="./features/#here">x</a>', "features": '<section id="here"></section>'}
        self.assertEqual(build.broken_fragment_problems(rendered), [])


class RedirectTests(unittest.TestCase):
    """A page that moved keeps its old address (#443: /publishing/ became
    /deploying/), and nothing on the site still points at the old one."""

    SITE = {"nav": ["index", "deploying"], "redirects": {"moved": [{"from": "publishing", "to": "deploying"}]}}

    def test_the_old_address_and_everything_under_it_redirect_permanently(self):
        text = build.redirects_text(self.SITE)
        self.assertIn("/publishing    /deploying/    301!", text)
        self.assertIn("/publishing/*    /deploying/:splat    301!", text)

    def test_the_real_site_moves_publishing_to_deploying(self):
        site = json.loads((build.WEBSITE / "site.json").read_text(encoding="utf-8"))
        self.assertIn({"from": "publishing", "to": "deploying"}, build.moved_pages(site))
        self.assertIn("deploying", site["nav"])
        self.assertNotIn("publishing", site["nav"])
        self.assertFalse((build.WEBSITE / "pages" / "publishing.html").exists())
        self.assertTrue((build.WEBSITE / "pages" / "deploying.html").exists())

    def test_the_real_site_moves_interactive_to_visualizations(self):
        # DECISIONS 41: the header reads in nouns. /interactive/ answers 301
        # with /visualizations/, printing has a page of its own, and the old
        # #printing section is kept on Visualizations as the sentence that
        # points at /printing/, so an old link still lands somewhere useful.
        site = json.loads((build.WEBSITE / "site.json").read_text(encoding="utf-8"))
        self.assertIn({"from": "interactive", "to": "visualizations"}, build.moved_pages(site))
        self.assertEqual(site["nav"], ["index", "features", "visualizations", "printing", "quizzes", "code",
                                       "day-to-day", "deploying", "support"])
        self.assertFalse((build.WEBSITE / "pages" / "interactive.html").exists())
        visualizations = (build.WEBSITE / "pages" / "visualizations.html").read_text(encoding="utf-8")
        self.assertIn('id="printing"', visualizations)
        self.assertIn('href="{{up}}printing/"', visualizations)
        self.assertNotIn("{{shot:print-", visualizations)
        printing = (build.WEBSITE / "pages" / "printing.html").read_text(encoding="utf-8")
        self.assertIn("{{shot:print-page}}", printing)
        self.assertIn("{{shot:print-handout}}", printing)

    def test_a_clean_move_has_no_problems(self):
        rendered = {"features": '<a href="../deploying/#on-a-schedule">how</a>'}
        self.assertEqual(build.redirect_problems(self.SITE, ["index", "deploying"], rendered), [])

    def test_a_link_to_the_old_address_is_a_problem(self):
        rendered = {"features": '<a href="../publishing/#on-a-schedule">how</a>'}
        problems = build.redirect_problems(self.SITE, ["index", "deploying"], rendered)
        self.assertEqual(len(problems), 1)
        self.assertIn("features.html links to publishing/", problems[0])

    def test_a_root_relative_or_absolute_link_to_the_old_address_is_a_problem(self):
        for href in ("/publishing/", "/publishing/#on-a-schedule", "https://plantoir.app/publishing/"):
            rendered = {"features": f'<a href="{href}">how</a>'}
            problems = build.redirect_problems(self.SITE, ["index", "deploying"], rendered)
            self.assertEqual(len(problems), 1, href)

    def test_a_link_that_only_ends_in_the_old_name_is_not_a_problem(self):
        rendered = {"features": '<a href="https://example.com/publishing/">elsewhere</a>'}
        self.assertEqual(build.redirect_problems(self.SITE, ["index", "deploying"], rendered), [])

    def test_serve_answers_head_and_get_for_the_old_address_with_the_same_301(self):
        import functools
        import http.client
        import socketserver
        import threading

        class QuietHandler(build.MovedPagesHandler):
            def log_message(self, format, *arguments):
                pass

        with tempfile.TemporaryDirectory() as temporary:
            handler = functools.partial(QuietHandler, directory=temporary)
            with socketserver.ThreadingTCPServer(("127.0.0.1", 0), handler) as server:
                thread = threading.Thread(target=server.serve_forever, daemon=True)
                thread.start()
                try:
                    port = server.server_address[1]
                    for method in ("GET", "HEAD"):
                        for path, expected in (("/publishing", "/deploying/"),
                                               ("/publishing/", "/deploying/"),
                                               ("/publishing/index.html", "/deploying/index.html")):
                            connection = http.client.HTTPConnection("127.0.0.1", port, timeout=5)
                            connection.request(method, path)
                            response = connection.getresponse()
                            response.read()
                            connection.close()
                            self.assertEqual(response.status, 301, f"{method} {path}")
                            self.assertEqual(response.getheader("Location"), expected, f"{method} {path}")
                finally:
                    server.shutdown()

    def test_a_missing_new_page_or_a_lingering_old_one_is_a_problem(self):
        self.assertEqual(len(build.redirect_problems(self.SITE, ["index"], {})), 1)
        self.assertEqual(len(build.redirect_problems(self.SITE, ["index", "deploying", "publishing"], {})), 1)

    def test_the_old_pages_built_copy_is_removed(self):
        with tempfile.TemporaryDirectory() as temporary:
            output = Path(temporary)
            (output / "publishing").mkdir()
            (output / "publishing" / "index.html").write_text("old", encoding="utf-8")
            (output / "deploying").mkdir()
            build.remove_moved_output(self.SITE, output)
            self.assertFalse((output / "publishing").exists())
            self.assertTrue((output / "deploying").exists())


class DeployWordTests(unittest.TestCase):
    """DEPLOY puts a site online; PUBLISH only marks a page (#443). Every
    "publish" the site shows must be one of the page-marking sentences build.py
    names; the rest say deploy. The site's half of scripts/test_deploy_words.py,
    turned round: an allowlist rather than a list of old phrases, because the
    site is small enough to name every sentence that may say publish."""

    def test_the_sites_own_words_say_deploy_for_a_deploy(self):
        found: list[str] = []
        for page in build.load_pages():
            name = page["slug"] + ".html"
            found += build.deploy_word_problems(name, page["body"])
            for key in ("title", "description", "nav_label"):
                found += build.deploy_word_problems(f"{name} {key}", page[key], readable=False)
        for layout in sorted((build.WEBSITE / "layout").glob("*.html")):
            found += build.deploy_word_problems(layout.name, layout.read_text(encoding="utf-8"))
        shots = json.loads((build.WEBSITE / "shots.json").read_text(encoding="utf-8"))["shots"]
        for shot in shots:
            for key, text in build.shot_texts(shot):
                found += build.deploy_word_problems(f"shots.json {shot['id']} {key}", text, readable=False)
        site = json.loads((build.WEBSITE / "site.json").read_text(encoding="utf-8"))
        for key, text in build.site_json_texts(site):
            found += build.deploy_word_problems(f"site.json {key}", text, readable=False)
        self.assertEqual(found, [], "the site says publish for a deploy (#443)")

    def test_a_deploy_in_the_old_word_is_refused(self):
        self.assertTrue(build.deploy_word_problems("x", "<p>A failed publish changes nothing.</p>"))
        self.assertTrue(build.deploy_word_problems("x", "Publish on a schedule, and hear how it went.", readable=False))
        self.assertTrue(build.deploy_word_problems("x", "<h2>Publishing</h2>"))
        self.assertTrue(build.deploy_word_problems("x", "It is never published.", readable=False))

    def test_marking_a_page_is_allowed_and_code_is_not_read(self):
        self.assertEqual(build.deploy_word_problems("x", "<p>Publishing or hiding a page uses no credits.</p>"), [])
        self.assertEqual(build.deploy_word_problems("x", "<p>A line reading <code>publishForSection1: true</code>.</p>"), [])
        # The allowed sentence still counts when the page wraps it over two lines.
        self.assertEqual(build.deploy_word_problems("x", "<p>until you publish it\n  and deploy.</p>"), [])

    def test_a_shot_waiting_for_its_retake_is_read_by_its_new_words(self):
        shot = {"id": "s", "alt": "saying it published on its own.", "retake": {"alt": "saying it deployed on its own."},
                "parts": {"banner": {"expectText": ["deployed on its own"]}}}
        keys = [key for key, _ in build.shot_texts(shot)]
        self.assertEqual(keys, ["retake alt", "banner expectText"])
        shot["parts"]["banner"]["expectText"] = ["published on its own"]
        found = []
        for key, text in build.shot_texts(shot):
            found += build.deploy_word_problems(key, text, readable=False)
        self.assertEqual(len(found), 1)


class HelpOnTheSiteTests(unittest.TestCase):
    """#840: Plantoir Help is part of the site, at /help/, with the PC's
    pages at /help/windows/ (help/README.md, "The website's Mac and Windows
    switch")."""

    class Finished:
        def __init__(self, returncode: int, stdout: str = "", stderr: str = "") -> None:
            self.returncode = returncode
            self.stdout = stdout
            self.stderr = stderr

    NOT_READY = "Help: 3 pages written\nFAILED: the web copy is not ready to go live (2 refusals):\n  a is still a stub\n"

    def test_each_kind_of_build_asks_help_for_its_own_form(self):
        out = Path("/somewhere/site")
        self.assertEqual(build.help_command(False, False, out)[4:], ["--web", str(out / "help")])
        # A deploy asks for the release form, which refuses a stub, a
        # placeholder picture and what Windows' form of a page still owes.
        # So does --check, to say beforehand what a deploy would refuse.
        self.assertEqual(build.help_command(False, True, out)[4:], ["--release-web", str(out / "help")])
        self.assertEqual(build.help_command(True, False, out)[4:], ["--release-web", str(out / "help")])
        self.assertEqual(build.help_command(False, True, out)[1:3], ["-I", "-B"])

    def test_a_help_build_that_fails_is_a_problem_with_its_last_lines(self):
        def refused(command, **_keywords):
            return self.Finished(1, self.NOT_READY)
        found = build.help_problems(False, True, Path("/nowhere"), run=refused)
        self.assertEqual(len(found), 1)
        self.assertIn("Help did not build for the site (--release-web)", found[0])
        self.assertIn("a is still a stub", found[0])

    def test_a_check_says_unfinished_help_as_a_note_with_the_count(self):
        # The code review's M1: --deploy refuses unfinished Help after the
        # release is public, so --check must say so before the tag.
        asked: list = []

        def refused(command, **_keywords):
            asked.append(command)
            return self.Finished(1, self.NOT_READY)
        notes: list = []
        self.assertEqual(build.help_problems(True, False, Path("/nowhere"), run=refused, notes=notes), [])
        self.assertEqual(len(notes), 1)
        self.assertIn("Help is not finished: 2 things stop a deploy", notes[0])
        # It was built in a scratch folder, never in the site's own.
        self.assertEqual(asked[0][4], "--release-web")
        self.assertFalse(asked[0][5].startswith("/nowhere"))
        self.assertFalse(Path(asked[0][5]).exists())

    def test_a_check_fails_when_help_itself_is_broken(self):
        def broken(command, **_keywords):
            return self.Finished(1, "FAILED: 1 failure\n  a.md:3 links to a page that is not there\n")
        notes: list = []
        found = build.help_problems(True, False, Path("/nowhere"), run=broken, notes=notes)
        self.assertEqual(len(found), 1)
        self.assertEqual(notes, [])

    def test_a_help_builder_that_crashes_shows_its_reason(self):
        def crashed(command, **_keywords):
            return self.Finished(1, "", "Traceback (most recent call last):\nSyntaxError: invalid syntax\n")
        found = build.help_problems(False, False, Path("/nowhere"), run=crashed)
        self.assertIn("SyntaxError: invalid syntax", found[0])

    def test_an_address_the_apps_open_must_be_written(self):
        with tempfile.TemporaryDirectory() as scratch:
            out = Path(scratch)
            (out / "help").mkdir()
            (out / "help" / "publish-and-deploy.html").write_text("x", encoding="utf-8")

            def fine(command, **_keywords):
                return self.Finished(0)
            found = build.help_problems(False, False, out, run=fine)
            missing = "is an address the apps open, and the Help build did not write it"
            self.assertEqual(found, [f"/help/deploy-tokens.html {missing}",
                                     f"/help/windows/publish-and-deploy.html {missing}",
                                     f"/help/windows/deploy-tokens.html {missing}"])
            # --check writes nothing, so it looks for no file.
            self.assertEqual(build.help_problems(True, False, out, run=fine), [])

    def test_the_addresses_the_apps_open_are_pages_of_help(self):
        outline = json.loads((build.REPO / "help" / "outline.json").read_text(encoding="utf-8"))
        ids = set()
        for section in outline["sections"]:
            for entry in section["pages"]:
                ids.add(entry["id"])
        for page_id in build.HELP_PAGES_THE_APPS_OPEN:
            self.assertIn(page_id.removeprefix("windows/"), ids)

    def test_the_real_help_checks_out(self):
        self.assertEqual(build.help_problems(True, False, notes=[]), [])

    def test_a_preview_notices_a_change_to_help(self):
        # --serve rebuilds when a source is newer than the last build, and
        # /help/ is built from help/.
        newest_page = 0.0
        for page in (build.REPO / "help" / "pages").glob("*.md"):
            newest_page = max(newest_page, page.stat().st_mtime)
        self.assertGreaterEqual(build.newest_source_time(), newest_page)


class ToneTests(unittest.TestCase):
    """#840, ruled 2026-11-13: "the same mechanical check for marketing
    tells" as Help's, from Help's own list (help/tone.json)."""

    def test_a_marketing_tell_on_a_page_is_a_problem(self):
        found = build.tone_problems("x.html", "<p>Plain.</p>\n<p>A powerful way to plan!</p>")
        self.assertEqual(len(found), 2)
        self.assertIn("x.html:2 says 'powerful'", found[0])

    def test_a_typed_example_is_not_the_sites_voice(self):
        self.assertEqual(build.tone_problems("x.html", "<pre>print(\"Best score!\")</pre><p>Plain.</p>"), [])

    def test_line_of_best_fit_is_allowed_and_a_bare_best_is_not(self):
        # Ruling 318.10: the words mathematics teachers use for the line a
        # scatter plot takes. That one phrase only; any other "best" is praise.
        self.assertEqual(build.tone_problems("x.html", "<p>A scatter plot with its line of best fit.</p>"), [])
        for sentence in ("The best line for the points.", "A line that fits best."):
            with self.subTest(sentence=sentence):
                self.assertEqual(len(build.tone_problems("x.html", f"<p>{sentence}</p>")), 1)

    def test_every_page_and_caption_is_free_of_them(self):
        for page in sorted((build.WEBSITE / "pages").glob("*.html")):
            body = page.read_text(encoding="utf-8").split("---", 2)[2]
            with self.subTest(page=page.name):
                self.assertEqual(build.tone_problems(page.name, body), [])
        manifest = json.loads((build.WEBSITE / "shots.json").read_text(encoding="utf-8"))
        for shot in manifest["shots"]:
            with self.subTest(shot=shot["id"]):
                self.assertEqual(build.tone_problems(shot["id"], shot.get("caption", "")), [])


class ReleaseReadinessTests(unittest.TestCase):

    def test_a_missing_awaited_picture_is_not_deployed(self):
        site = {"version": "1.4.0"}
        shots = {"shots": [{"id": "no-such-shot-anywhere", "awaiting_capture": True}]}
        self.assertIn("no-such-shot-anywhere", build.release_readiness_refusal(site, shots))

    def test_a_missing_picture_waiting_on_a_named_issue_is_deployed(self):
        site = {"version": "1.4.0"}
        shots = {"shots": [{"id": "no-such-shot-anywhere", "awaiting_capture": True, "waiting_on": "#367"}]}
        self.assertIsNone(build.release_readiness_refusal(site, shots))

    def test_waiting_on_must_name_an_issue(self):
        site = {"version": "1.4.0"}
        shots = {"shots": [{"id": "no-such-shot-anywhere", "awaiting_capture": True, "waiting_on": "later"}]}
        self.assertIn("no-such-shot-anywhere", build.release_readiness_refusal(site, shots))

    def test_a_ready_release_deploys(self):
        site = {"version": "1.4.1"}
        self.assertIsNone(build.release_readiness_refusal(site, {"shots": []}))


# A Windows picture that cannot be taken yet, each with what blocks it. Every
# other id must be `windows: true` (Russell, 2026-10-04). Empty again since
# 2026-10-15: v1.7.0's two print pictures (`print-page`, `print-handout`),
# mac only at first, were taken on Windows by `capture_windows.py
# --print-set` on the first unlocked desktop after the 1.7.1 catch-up.
WINDOWS_PICTURE_OWED: dict = {
    # The Code page (#562) and the Quizzes page (#587). Since #590,
    # capture_windows.py --code / --quizzes takes every one of these, from
    # native previews of ~/School Web Space and
    # ~/Teaching (preview_pages_windows.py) -- at exactly 2x only (#557), so
    # they are taken in a 4K session at 200%. A shot leaves this list in the
    # commit that marks it `windows: true` (`capture_windows.py --promote`
    # checks the pictures first), which is the release commit whose installer
    # has the feature. The reasons below are what each one still waits on.
    # code-swift and code-swift-live left this list on 2026-10-23, their 2x
    # pictures taken in a 4K session (Swift runs on Windows since v1.8.6,
    # #570), and site.json's runnable-swift became windows: true with them.
    # quiz-math, quiz-code-run and geogebra-sketch left this list on
    # 2026-10-31 (#590), taken at 2x in a 4K session: the two quizzes once
    # their shared prepare scripts' margins became 16/24 pt (they were too
    # tall for the 1280 x 860 window under 40/56), the GeoGebra figure by
    # capture_windows.py --geogebra once the runtime carried the engine
    # (#687). site.json's geogebra flag is the release's, not this list's.
    # The v2.0.0 rewrite (#840): ten new picture places, none taken yet on
    # either platform (`awaiting_capture`). They are taken LAST, with the
    # other pictures, at the release cut (#804, #797), and each leaves this
    # list in the commit that marks it `windows: true`.
    "hero-science": "v2.0.0 hero trio, taken at the release cut (#840)",
    "hero-physics": "v2.0.0 hero trio, taken at the release cut (#840, #674)",
    "hero-mathematics": "v2.0.0 hero trio, taken at the release cut (#840)",
    "hero-english": "v2.0.0 hero trio, taken at the release cut (#840)",
    "hero-computer-science": "v2.0.0 hero trio, taken at the release cut (#840)",
    "coverage-tab": "the Coverage tab, taken at the release cut (#804)",
    "planning-tab": "the Planning tab, taken at the release cut (#804)",
    "phet-projectile": "science example, taken at the release cut (#840, from #485)",
    "phet-gas-laws": "science example, taken at the release cut (#840, from #485)",
    "phet-biology": "science example, taken at the release cut (#840, from #485)",
}


class CodePagePictureTests(unittest.TestCase):

    def test_every_picture_on_the_code_page_is_there_in_both_appearances(self):
        # #562: each figure on /code/ is a page of a class site after Run or
        # Check, photographed in light AND dark (capture.py --code). A shot
        # with one appearance missing would show a dark-mode visitor the
        # other one, or nothing.
        import re
        page = (build.WEBSITE / "pages" / "code.html").read_text(encoding="utf-8")
        identifiers = re.findall(r"\{\{shot:([a-z0-9-]+)\}\}", page)
        self.assertEqual(identifiers, ["code-python", "code-python-live", "code-python-error", "code-swift-live", "code-swift", "code-quiz"])
        manifest = json.loads((build.WEBSITE / "shots.json").read_text(encoding="utf-8"))
        shots = {shot["id"]: shot for shot in manifest["shots"]}
        for identifier in identifiers:
            with self.subTest(shot=identifier):
                self.assertEqual(shots[identifier]["capture"]["scene"], "code")
                self.assertNotIn("awaiting_capture", shots[identifier])
                for suffix in ("light", "dark"):
                    for extension in ("png", "webp"):
                        picture = build.IMAGE_DIR / f"{identifier}-{suffix}.{extension}"
                        self.assertTrue(picture.is_file(), f"{picture.name} is missing")


class QuizzesPagePictureTests(unittest.TestCase):

    def test_every_picture_on_the_quizzes_page_is_there_in_both_appearances(self):
        # #587: one figure per subject, each a planted quiz page just checked,
        # photographed in light AND dark (capture.py --quizzes), and the Code
        # page's code-quiz again for code highlighted in a question's stem.
        import re
        page = (build.WEBSITE / "pages" / "quizzes.html").read_text(encoding="utf-8")
        identifiers = re.findall(r"\{\{shot:([a-z0-9-]+)\}\}", page)
        self.assertEqual(identifiers, ["quiz-math", "quiz-chemistry", "quiz-english", "code-quiz", "quiz-code-run"])
        manifest = json.loads((build.WEBSITE / "shots.json").read_text(encoding="utf-8"))
        shots = {shot["id"]: shot for shot in manifest["shots"]}
        for identifier in identifiers:
            with self.subTest(shot=identifier):
                expected_scene = "code" if identifier == "code-quiz" else "quizzes"
                self.assertEqual(shots[identifier]["capture"]["scene"], expected_scene)
                self.assertNotIn("awaiting_capture", shots[identifier])
                for suffix in ("light", "dark"):
                    for extension in ("png", "webp"):
                        picture = build.IMAGE_DIR / f"{identifier}-{suffix}.{extension}"
                        self.assertTrue(picture.is_file(), f"{picture.name} is missing")


class VisualizationsPageGeoGebraTests(unittest.TestCase):

    def test_the_geogebra_section_shows_its_picture_in_both_appearances(self):
        # #578: the GeoGebra section of /visualizations/ shows MPM2D's
        # slope-angle page with its sketch opened (capture.py --geogebra),
        # light AND dark. The Windows runtime carries the engine since #687
        # (Windows 1.9.0) and the Windows twin was taken on 2026-10-31 (#590,
        # capture_windows.py --geogebra), so both the availability flag and
        # the Windows picture are true.
        import re
        page = (build.WEBSITE / "pages" / "visualizations.html").read_text(encoding="utf-8")
        self.assertIn('<section id="geogebra">', page)
        # Since the v2.0.0 rewrite (#840) the page shows other pictures too
        # (the guide by subject, the PhET section): the GeoGebra section
        # itself still shows this one and no other.
        section = page[page.index('<section id="geogebra">'):]
        section = section[:section.index("</section>")]
        self.assertEqual(re.findall(r"\{\{shot:([a-z0-9-]+)\}\}", section), ["geogebra-sketch"])
        self.assertIn("{{availability:geogebra}}", page)
        self.assertNotIn("next release", page)
        manifest = json.loads((build.WEBSITE / "shots.json").read_text(encoding="utf-8"))
        shot = {entry["id"]: entry for entry in manifest["shots"]}["geogebra-sketch"]
        self.assertEqual(shot["capture"]["scene"], "geogebra")
        self.assertNotIn("awaiting_capture", shot)
        self.assertIs(shot.get("windows"), True)
        self.assertTrue((build.WEBSITE / "shots" / "prepare" / shot["capture"]["prepare"]).is_file())
        site = json.loads((build.WEBSITE / "site.json").read_text(encoding="utf-8"))
        self.assertIs(site["availability"]["features"]["geogebra"]["windows"], True)
        for suffix in ("light", "dark", "windows-light", "windows-dark"):
            for extension in ("png", "webp"):
                picture = build.IMAGE_DIR / f"geogebra-sketch-{suffix}.{extension}"
                self.assertTrue(picture.is_file(), f"{picture.name} is missing")

    @unittest.skipUnless(sys.platform == "darwin", "capture.py is the Mac's")
    def test_the_geogebra_scene_takes_only_its_own(self):
        sys.path.insert(0, str(build.WEBSITE / "shots"))
        import capture
        self.assertEqual([shot["id"] for shot in capture.shots_of_kind("preview-page", scene="geogebra")],
                         ["geogebra-sketch"])
        self.assertEqual([shot["id"] for shot in capture.shots_of_kind("preview-page", scene="print-set")],
                         ["print-page"])


class FrontPageQuizTests(unittest.TestCase):

    def test_the_front_page_shows_a_quiz_and_links_the_quizzes_page(self):
        index = (build.WEBSITE / "pages" / "index.html").read_text(encoding="utf-8")
        self.assertIn("{{shot:quiz-chemistry}}", index)
        self.assertIn('href="{{up}}quizzes/"', index)

    def test_how_to_write_a_quiz_is_the_quizzes_page(self):
        features = (build.WEBSITE / "pages" / "features.html").read_text(encoding="utf-8")
        self.assertIn('href="{{up}}quizzes/"', features)
        self.assertIn('href="{{up}}quizzes/"', (build.WEBSITE / "pages" / "code.html").read_text(encoding="utf-8"))
        self.assertIn('href="{{up}}quizzes/"', (build.WEBSITE / "pages" / "visualizations.html").read_text(encoding="utf-8"))
        for page in sorted((build.WEBSITE / "pages").glob("*.html")):
            with self.subTest(page=page.name):
                self.assertNotIn("code/#quizzes", page.read_text(encoding="utf-8"))


class PreviewPageSceneTests(unittest.TestCase):
    """A `preview-page` shot is a page of ONE local preview, named by its
    scene. The print set (both platforms) previews MPM2D only, so it must
    take only its own: given the Code page's ICS3U and ICS4U pages it asked
    MPM2D's preview for them, which answers 404, and webwindow refuses a 404
    — the whole print-set run stopped (#562's plan review, S12)."""

    def manifest_shots(self) -> list:
        return json.loads((build.WEBSITE / "shots.json").read_text(encoding="utf-8"))["shots"]

    def test_every_preview_shot_names_a_scene_that_takes_it(self):
        for shot in self.manifest_shots():
            if shot["capture"].get("kind") in ("preview-page", "handout"):
                with self.subTest(shot=shot["id"]):
                    self.assertIn(shot["capture"].get("scene"), ("print-set", "code", "quizzes", "geogebra"))

    def test_the_windows_print_set_takes_only_its_own(self):
        sys.path.insert(0, str(build.WEBSITE / "shots"))
        import print_set_windows
        self.assertEqual([shot["id"] for shot in print_set_windows.shots_of_kind("preview-page")], ["print-page"])
        self.assertEqual([shot["id"] for shot in print_set_windows.shots_of_kind("handout")], ["print-handout"])

    def test_the_windows_code_and_quiz_passes_take_only_their_own(self):
        # #590: capture_windows.py --code / --quizzes (preview_pages_windows.py)
        # take each scene's own pages -- the Swift two as well since their 2x
        # pictures were taken on 2026-10-23 (they were left out until then).
        # Plain Python, so it runs on either machine.
        sys.path.insert(0, str(build.WEBSITE / "shots"))
        import preview_pages_windows
        self.assertEqual([shot["id"] for shot in preview_pages_windows.preview_page_shots("code")],
                         ["code-python", "code-python-live", "code-python-error", "code-swift-live", "code-swift",
                          "code-quiz"])
        self.assertEqual([shot["id"] for shot in preview_pages_windows.preview_page_shots("quizzes")],
                         ["quiz-math", "quiz-chemistry", "quiz-english", "quiz-code-run"])
        self.assertEqual([shot["id"] for shot in preview_pages_windows.preview_page_shots("code", ["code-swift"])],
                         ["code-swift"])
        # --geogebra (#590, #687): the Visualizations page's one figure, which
        # --promote may mark too.
        self.assertEqual([shot["id"] for shot in preview_pages_windows.preview_page_shots("geogebra")],
                         ["geogebra-sketch"])
        self.assertIn("geogebra-sketch", preview_pages_windows.windows_preview_ids())
        # Each figure's page, named as the planting steps name it, so the
        # changed-page guard can match their report: a page planted from
        # CODE_PAGES or folders.json, or one of the ready-made course's.
        import demo_folders
        import marketing_folder
        known = set()
        for code, place, _ in marketing_folder.CODE_PAGES:
            known.add(f"{code}/{place}")
        for page in demo_folders.planted_pages():
            known.add(f"{page['course']}/{page['place']}")
        for scene in ("code", "quizzes"):
            for shot in preview_pages_windows.preview_page_shots(scene):
                capture = shot["capture"]
                label = preview_pages_windows.page_label(capture)
                with self.subTest(shot=shot["id"], label=label):
                    place = label.split("/", 1)[1]
                    shared = build.REPO / "support" / "example_content" / capture["course"] / "shared" / place
                    self.assertTrue(label in known or shared.is_file(), label)
        self.assertEqual(preview_pages_windows.page_label({"course": "ICS3U", "path": "/Warm-Ups/Spot-the-Bug"}),
                         "ICS3U/Warm-Ups/Spot the Bug.md")
        for shot in preview_pages_windows.preview_page_shots("code") + preview_pages_windows.preview_page_shots("quizzes"):
            with self.subTest(shot=shot["id"]):
                self.assertTrue((build.WEBSITE / "shots" / "prepare" / shot["capture"]["prepare"]).exists())
                self.assertIn(shot["capture"]["workspace"], ("marketing", "demo"))

    @unittest.skipUnless(sys.platform == "darwin", "capture.py is the Mac's")
    def test_the_mac_print_set_and_code_set_take_only_their_own(self):
        sys.path.insert(0, str(build.WEBSITE / "shots"))
        import capture
        self.assertEqual([shot["id"] for shot in capture.shots_of_kind("preview-page", scene="print-set")], ["print-page"])
        self.assertEqual([shot["id"] for shot in capture.shots_of_kind("preview-page", scene="code")],
                         ["code-python", "code-python-live", "code-python-error", "code-swift-live", "code-swift", "code-quiz"])
        for shot in capture.shots_of_kind("preview-page", scene="code"):
            with self.subTest(shot=shot["id"]):
                self.assertTrue((capture.PREPARE_DIR / shot["capture"]["prepare"]).is_file())

    @unittest.skipUnless(sys.platform == "darwin", "capture.py is the Mac's")
    def test_the_quiz_set_takes_one_figure_per_subject_from_its_folder(self):
        sys.path.insert(0, str(build.WEBSITE / "shots"))
        import capture
        shots = capture.shots_of_kind("preview-page", scene="quizzes")
        found: list = []
        for shot in shots:
            found.append((shot["id"], shot["capture"]["workspace"], shot["capture"]["course"]))
            with self.subTest(shot=shot["id"]):
                self.assertTrue((capture.PREPARE_DIR / shot["capture"]["prepare"]).is_file())
                # No windows: false assertion any more (dropped in 020a51c57,
                # #686): every quiz shot has its Windows twin since #590, and
                # a shot still owed one is pinned in WINDOWS_PICTURE_OWED and
                # checked by test_every_shot_has_its_windows_picture.
        self.assertEqual(found, [("quiz-math", "demo", "MCV4U"), ("quiz-chemistry", "demo", "SCH3U"),
                                 ("quiz-english", "demo", "ENG2D"), ("quiz-code-run", "marketing", "ICS3U")])


class WindowsSwapTests(unittest.TestCase):

    def test_windows_false_shows_the_mac_picture_to_everybody(self):
        # `preview` has -windows files on disk; with `windows: false` they are
        # not offered, because the alt text and caption describe the Mac one.
        shot = {"id": "preview", "alt": "a", "caption": "c", "windows": False}
        self.assertNotIn("data-win-src", build.picture_element(shot, [], "", "./"))
        shot["windows"] = True
        self.assertIn("data-win-src", build.picture_element(shot, [], "", "./"))

    def test_windows_false_covers_a_static_figure_too(self):
        # #375: colour-schemes and light-and-dark are one image each; their
        # Windows versions carried drawn corners, so Windows visitors are
        # shown the Mac figure until Windows retakes them with real ones.
        # A -windows file on disk is still not offered.
        import shutil
        real = build.IMAGE_DIR / "colour-schemes.png"
        with tempfile.TemporaryDirectory() as scratch:
            folder = Path(scratch)
            shutil.copy(real, folder / "colour-schemes.png")
            shutil.copy(real, folder / "colour-schemes-windows.png")
            saved = build.IMAGE_DIR
            build.IMAGE_DIR = folder
            try:
                shot = {"id": "colour-schemes", "alt": "a", "caption": "c", "static": True, "windows": False}
                self.assertNotIn("data-win", build.picture_element(shot, [], "", "./"))
                del shot["windows"]
                self.assertIn("data-win-src", build.picture_element(shot, [], "", "./"))
            finally:
                build.IMAGE_DIR = saved

    def test_every_shot_has_its_windows_picture(self):
        # Russell, 2026-10-04: "Every screenshot must be windows." No id may
        # show a Windows visitor the Mac picture, so every one is marked
        # `windows: true` and its files are there (#380, #370).
        manifest = json.loads((build.WEBSITE / "shots.json").read_text(encoding="utf-8"))
        for shot in manifest["shots"]:
            if shot["id"] in WINDOWS_PICTURE_OWED:
                # Still owed, by name, and only while it is still false.
                self.assertIs(shot.get("windows"), False, shot["id"] + " has its picture now: take it off WINDOWS_PICTURE_OWED")
                continue
            with self.subTest(shot=shot["id"]):
                self.assertIs(shot.get("windows"), True)
                html = build.picture_element(shot, [], "", "./")
                self.assertIn("data-win-src", html)

    def test_a_windows_alt_is_swapped_only_with_a_windows_picture(self):
        # `windowsAlt`: words for the Windows picture where the shared alt
        # names something only the Mac picture shows. The Mac's alt is
        # untouched; base.html swaps data-win-alt as it swaps the image.
        shot = {"id": "preview", "alt": "the mac words", "caption": "c", "windowsAlt": "the windows words"}
        html = build.picture_element(shot, [], "", "./")
        self.assertIn('alt="the mac words"', html)
        self.assertIn('data-win-alt="the windows words"', html)
        shot["windows"] = False
        self.assertNotIn("data-win-alt", build.picture_element(shot, [], "", "./"))
        layout = (build.WEBSITE / "layout" / "base.html").read_text(encoding="utf-8")
        self.assertIn("data-win-alt", layout)


class DarkStaticFigureTests(unittest.TestCase):
    """A static figure marked `dark: true` gives a dark page its Dark Mode
    file, keeps `<id>.png` as the light one, and is a PROBLEM when the dark
    file is missing (colour-schemes, Russell 2026-10-04)."""

    def test_the_real_manifest_marks_colour_schemes_dark_and_its_files_exist(self):
        manifest = json.loads((build.WEBSITE / "shots.json").read_text(encoding="utf-8"))
        shot = [entry for entry in manifest["shots"] if entry["id"] == "colour-schemes"][0]
        self.assertTrue(shot.get("static"))
        self.assertTrue(shot.get("dark"))
        problems: list = []
        html = build.picture_element(shot, problems, "", "./")
        self.assertEqual(problems, [])
        self.assertIn('srcset="./img/colour-schemes-dark.webp"', html)
        self.assertIn('media="(prefers-color-scheme: dark)"', html)
        self.assertIn('src="./img/colour-schemes.png"', html)

    def test_a_missing_dark_file_is_a_problem(self):
        import shutil
        real = build.IMAGE_DIR / "colour-schemes.png"
        with tempfile.TemporaryDirectory() as scratch:
            folder = Path(scratch)
            shutil.copy(real, folder / "colour-schemes.png")
            shutil.copy(real.with_suffix(".webp"), folder / "colour-schemes.webp")
            saved = build.IMAGE_DIR
            build.IMAGE_DIR = folder
            try:
                problems: list = []
                shot = {"id": "colour-schemes", "alt": "a", "caption": "c", "static": True, "dark": True}
                html = build.picture_element(shot, problems, "", "./")
                self.assertEqual(len(problems), 1, problems)
                self.assertIn("colour-schemes-dark.png", problems[0])
                self.assertNotIn("prefers-color-scheme", html)
            finally:
                build.IMAGE_DIR = saved


class WindowsPrintDensityTests(unittest.TestCase):

    def test_the_windows_print_pictures_are_twice_their_window(self):
        # #544: the Windows print pictures stand beside the mac's 2x ones in
        # the same <picture>, so they are taken at 2x of the very windows the
        # harness opens -- in a 3840 x 2034 session at 200% (2026-10-16) --
        # and served unscaled (`images.prepare`). At the 1080-pixel console's
        # fitted scale they were 736 x 962 and 1427 x 961, and looked soft.
        import sys
        from PIL import Image
        sys.path.insert(0, str(build.WEBSITE / "shots"))
        from print_set_windows import HANDOUT_SIZE_DIP, PAGE_SIZE_DIP
        with Image.open(build.IMAGE_DIR / "print-handout-windows.png") as handout:
            self.assertEqual(handout.size, (2 * HANDOUT_SIZE_DIP[0], 2 * HANDOUT_SIZE_DIP[1]))
        for theme in ("light", "dark"):
            with Image.open(build.IMAGE_DIR / f"print-page-windows-{theme}.png") as page:
                self.assertEqual(page.size, (2 * PAGE_SIZE_DIP[0], 2 * PAGE_SIZE_DIP[1]), theme)


class AwaitingCaptureTests(unittest.TestCase):

    def test_a_shot_awaiting_capture_renders_nothing_and_is_not_a_problem(self):
        problems: list = []
        shot = {"id": "no-such-shot-anywhere", "alt": "a", "caption": "c", "awaiting_capture": True}
        self.assertEqual(build.picture_element(shot, problems, "", "./"), "")
        self.assertEqual(problems, [])
        notes = build.awaiting_capture_notes({"no-such-shot-anywhere": shot})
        self.assertEqual(len(notes), 1)
        self.assertIn("capture.py --only no-such-shot-anywhere", notes[0])

    def test_a_place_with_no_scene_written_names_no_capture_command(self):
        # The v2.0.0 places (#840) are `capture.kind: owed`: capture.py has
        # no scene for them, so the note must not name one.
        shot = {"id": "no-such-shot-anywhere", "alt": "a", "caption": "c", "awaiting_capture": True,
                "capture": {"kind": "owed"}}
        notes = build.awaiting_capture_notes({"no-such-shot-anywhere": shot})
        self.assertEqual(len(notes), 1)
        self.assertNotIn("capture.py", notes[0])

    def test_a_missing_shot_without_the_flag_is_still_a_problem(self):
        problems: list = []
        shot = {"id": "no-such-shot-anywhere", "alt": "a", "caption": "c"}
        build.picture_element(shot, problems, "", "./")
        self.assertEqual(len(problems), 1)


if __name__ == "__main__":
    unittest.main()

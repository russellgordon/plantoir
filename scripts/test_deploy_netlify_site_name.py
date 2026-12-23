#!/usr/bin/env python3
"""
The Netlify site name a teacher types is tidied before it is sent (#918).

Netlify takes a name with a capital and gives the typed spelling back when the
site is made, but answers in lower case ever after. deploy.py saves what it
was first given, so a build made from that record named one address and the
next deploy compared it with the other.

Pure stdlib, no Docker, no network, no credentials. Run with:

    python3 scripts/test_deploy_netlify_site_name.py
"""
import io
import json
import tempfile
import unittest
from contextlib import redirect_stdout
from pathlib import Path
from unittest import mock

import build_site
import deploy


class TheTypedNameIsTidied(unittest.TestCase):

    SUGGESTED = "ada1o-s1-2026-testing"

    def names_sent(self, answers: list, taken: int = 0) -> list:
        """The names Netlify is asked for when the teacher types `answers`,
        the first `taken` of them being in use already."""
        sent: list = []
        waiting = list(answers)

        def fake_prompt(question, default=None, **named):
            return waiting.pop(0)

        def fake_netlify(method, path, token, payload=None, **named):
            sent.append(payload["name"])
            if len(sent) <= taken:
                raise RuntimeError('Netlify API error 422: {"errors":{"subdomain":["must be unique"]}}')
            return {"id": "an-id", "name": payload["name"]}

        terminal = mock.Mock()
        terminal.isatty.return_value = True
        with mock.patch.object(deploy, "prompt", fake_prompt), \
             mock.patch.object(deploy, "netlify_api", fake_netlify), \
             mock.patch.object(deploy, "suggest_site_base", lambda *arguments: self.SUGGESTED), \
             mock.patch.object(deploy.sys, "stdin", terminal), \
             redirect_stdout(io.StringIO()):
            deploy.maybe_create_netlify_site_simple("a-token", None, "ADA1O", "1", "Testing")
        self.assertEqual(waiting, [], "every answer was asked for")
        return sent

    def test_the_first_answer_is_tidied(self):
        for typed, expected in (("ADA1O-Testing", "ada1o-testing"),
                                ("my drama_site", "my-drama-site"),
                                ("  Drama!  ", "drama"),
                                ("Théâtre-10", "theatre-10"),
                                ("École", "ecole"),
                                ("É", "e"),
                                (self.SUGGESTED, self.SUGGESTED)):
            with self.subTest(typed=typed):
                self.assertEqual(self.names_sent([typed]), [expected])

    def test_an_answer_with_nothing_usable_in_it_gets_the_suggested_name(self):
        for typed in ("", "   ", "!!!", "--"):
            with self.subTest(typed=typed):
                self.assertEqual(self.names_sent([typed]), [self.SUGGESTED])

    def test_a_name_typed_as_site_is_kept(self):
        # sanitize_netlify_name answers "site" for an empty name; a teacher
        # who types that word means it.
        self.assertEqual(self.names_sent(["Site"]), ["site"])

    def test_the_second_answer_follows_the_same_rule(self):
        self.assertEqual(self.names_sent(["Drama", "Drama Two"], taken=1), ["drama", "drama-two"])
        self.assertEqual(self.names_sent(["Drama", "!!!"], taken=1), ["drama", f"{self.SUGGESTED}-01"])


class ASiteAlreadyMadeWithACapital(unittest.TestCase):
    """A record saved before the fix keeps its capital. A build made outside a
    deploy names that spelling, and Netlify answers in lower case."""

    def rebuilds(self, baked: str, target: str) -> list:
        asked: list = []
        with tempfile.TemporaryDirectory() as temporary:
            section_dir = Path(temporary) / "section1"
            section_dir.mkdir()
            (section_dir / "quartz.config.ts").write_text(f'baseUrl: "{baked}",\n', encoding="utf-8")
            with mock.patch.object(deploy.toolchain_paths, "WORK_DIR", Path(temporary) / "work"), \
                 mock.patch.object(deploy, "why_this_deploy_builds_first", lambda *arguments: None), \
                 mock.patch.object(deploy, "rebuild_for_production",
                                   lambda course, section, host, address="": asked.append(address)), \
                 redirect_stdout(io.StringIO()):
                deploy.ensure_base_url_and_rebuild(section_dir, target, "ADA1O", "1", "mac")
        return asked

    def test_a_capital_in_the_record_does_not_rebuild_the_site(self):
        with tempfile.TemporaryDirectory() as temporary:
            course_dir = Path(temporary)
            (course_dir / ".netlify_sites").mkdir()
            (course_dir / ".netlify_sites" / "section1.json").write_text(
                json.dumps({"name": "ada1o-testing", "ssl_url": "https://ADA1O-Testing.netlify.app"}),
                encoding="utf-8")
            baked = build_site.resolve_section_domain(course_dir, {"deploy_target": "netlify"}, 1)
        self.assertEqual(baked, "ADA1O-Testing.netlify.app", "the build uses the record's spelling")
        self.assertEqual(self.rebuilds(baked, "https://ada1o-testing.netlify.app"), [])

    def test_another_address_still_rebuilds(self):
        self.assertEqual(self.rebuilds("ada1o-other.netlify.app", "https://ada1o-testing.netlify.app"),
                         ["ada1o-testing.netlify.app"])

    def test_a_capital_after_the_host_still_counts(self):
        # Only a host name ignores case; the path after it does not.
        self.assertEqual(self.rebuilds("school.ca/CS", "https://School.ca/cs"), ["School.ca/cs"])


if __name__ == "__main__":
    unittest.main(verbosity=2)

#!/usr/bin/env python3
"""
What a deploy's published-pages record is CALLED, and when GitHub Pages had
the new version up (#1233; contracts/file-formats.json -> publishedPagesRecord).

The website check finds a section's website by that name. Until 2026-12-31 both
apps looked for names no deploy writes, and their tests, which had made the
names up, were green. So the names are made here by the real writer, and the
contract's own cases, which both apps run, must hold no other.

No network, no container. Run with:

    python3 scripts/test_published_page_names.py
"""
import ast
import json
import os
import re
import shutil
import tempfile
import unittest
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parent.parent
os.environ.setdefault("PLANTOIR_CONTRACTS_DIR", str(REPOSITORY / "contracts"))

import deploy  # noqa: E402
import models_engine  # noqa: E402

RECORD = json.loads((REPOSITORY / "contracts" / "file-formats.json").read_text(encoding="utf-8"))["publishedPagesRecord"]
CHECK = json.loads((REPOSITORY / "contracts" / "shared-rules.json").read_text(encoding="utf-8"))["websiteCheck"]
# What a teacher reads for each.
SERVICES = json.loads((REPOSITORY / "contracts" / "app-rules.json").read_text(encoding="utf-8"))["savedDestinations"]["sentences"]["where"]
NAMES = {kind: name for kind, name in RECORD["recordNames"].items() if kind != "note"}


class PublishedPageNames(unittest.TestCase):

    def setUp(self):
        self.temporary = Path(tempfile.mkdtemp(prefix="plantoir-page-names-"))
        self.addCleanup(shutil.rmtree, self.temporary, ignore_errors=True)
        self.section = self.temporary / "section1"
        self.section.mkdir()
        (self.section / ".visible-pages.json").write_text('{"buildId": "b1", "places": ["Unit 1/Rocks"]}', encoding="utf-8")
        (self.section / ".build-id").write_text("b1", encoding="utf-8")

    def written(self, kind):
        return deploy.record_published_pages(self.temporary / "ABC1O", self.section, 1, kind)

    def test_every_record_has_the_name_deploys_have_always_written(self):
        found = {}
        for kind in NAMES:
            stamp, name = self.written(kind).stem.split("-", 1)
            self.assertRegex(stamp, r"^\d{8}T\d{6}Z$")
            found[kind] = name
        self.assertEqual(found, {"netlify": "netlify", "cloudflare_pages": "cloudflare",
                                 "github_pages": "github", "local_folder": "folder"})

    def test_every_deploy_is_recorded_by_a_destination_the_contract_names(self):
        tree = ast.parse((REPOSITORY / "scripts" / "deploy.py").read_text(encoding="utf-8"))
        asked = {call.args[3].value for call in ast.walk(tree)
                 if isinstance(call, ast.Call) and getattr(call.func, "id", "") == "record_published_pages"}
        # A folder deploy never enters deploy.py: its launcher names it.
        self.assertEqual(asked, set(NAMES) - {"local_folder"})
        for launcher, call in (("deploy.sh", r'^ *record_published_pages "\$.*"(\w+)"$'),
                               ("deploy.ps1", r'^ *Record-PublishedPages \$.*"(\w+)"$')):
            text = (REPOSITORY / launcher).read_text(encoding="utf-8")
            self.assertEqual(re.findall(call, text, flags=re.MULTILINE), [NAMES["local_folder"]], launcher)

    def test_the_website_checks_cases_hold_only_names_a_deploy_writes(self):
        websites = set(NAMES.values()) - {NAMES["local_folder"]}
        held = [case["deploy"] for case in CHECK["newVersion"]["asks"]["cases"]]
        for case in CHECK["when"]["owed"]["cases"]:
            held += [name for name in (case["newestDeploy"], case["lastChecked"]) if name]
        self.assertEqual({name.split("-", 1)[1] for name in held}, websites)
        self.assertTrue({case["destination"] for case in CHECK["website"]["cases"]} <= set(NAMES))

    def test_the_contract_names_every_service_whose_websites_are_checked(self):
        """The sentence about the menu's command named two services after the
        check had learned the third (#1233). Every sentence that names them
        names them all, by the names a teacher reads."""
        rules = json.loads((REPOSITORY / "contracts" / "shared-rules.json").read_text(encoding="utf-8"))
        services = [SERVICES[kind] for kind in NAMES if kind != "local_folder"]
        self.assertEqual(len(services), 3)
        for where, sentence in (("situationKeys.hasWebsiteToCheck", rules["subjectMenus"]["situationKeys"]["hasWebsiteToCheck"]),
                                ("websiteCheck.when.byItself", CHECK["when"]["byItself"]),
                                ("websiteCheck.when.byCommand", CHECK["when"]["byCommand"])):
            for service in services:
                self.assertIn(service, sentence, where)

    def test_the_moment_it_was_up_is_added_and_nothing_else_is_changed(self):
        fragment = self.written("github_pages")
        before = json.loads(fragment.read_text(encoding="utf-8"))
        deploy.note_when_served(fragment)
        after = json.loads(fragment.read_text(encoding="utf-8"))
        self.assertRegex(after.pop("servedAt", ""), r"^\d{8}T\d{6}Z$")
        self.assertEqual(after, before)
        self.assertEqual([one.name for one in fragment.parent.iterdir()], [fragment.name])
        deploy.note_when_served(None)  # Nothing was recorded: nothing to add to.


class WhatAModelsPageNeeds(unittest.TestCase):

    def test_the_check_asks_for_the_files_a_website_carries(self):
        """A file dropped from the viewer would answer 404 for ever, and every
        refusal would then be called the website's fault."""
        script = (REPOSITORY / "website-check" / "judgements.js").read_text(encoding="utf-8")
        listed = re.search(r"const VIEWER_FILES = \[(.*?)\]", script, flags=re.DOTALL).group(1)
        carried = {name for _, name in models_engine.KEPT if name.endswith(".js")}
        carried |= {file.name for file in (REPOSITORY / "support" / "gated" / "three").glob("*.js")}
        self.assertEqual(set(re.findall(r'"([^"]+)"', listed)), carried)


if __name__ == "__main__":
    unittest.main()

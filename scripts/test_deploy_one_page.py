#!/usr/bin/env python3
"""
One page uploaded in place of a section's class site (#1071 D4c).

An Undo of a section's first deploy keeps the website's address and shows
one page, "This class website is not available right now.", in place of the
class site (Round 9 Q1, Round 12 R2). The app makes that page in a folder
and asks deploy.py, with `--one-page <folder>`, to upload it to the website
the section's record names, through the same upload a deploy uses:

  * Netlify's upload is a draft (the website changes only when Plantoir
    makes it live by Netlify's restore); Cloudflare Pages' is live;
  * it prints the one PLANTOIR_DEPLOY_REPLACED: line, naming the page's
    version as `after`;
  * nothing is built, no site is made, the pages are not recorded as
    published, and the built site on disk is left as it was;
  * a section with no website record is refused and nothing is uploaded.

No real host is ever called: every Netlify and Cloudflare call is a fake.
Run with:

    python3 scripts/test_deploy_one_page.py
"""

import json
import sys
import tempfile
import shutil
import unittest
from pathlib import Path
from unittest import mock

REPOSITORY_ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(REPOSITORY_ROOT / "scripts"))

from test_deploy_says_what_it_replaced import (  # noqa: E402
    ADeployThroughMain, FakeNetlify, SITE_ID, the_one_line, marker_lines,
)
import deploy  # noqa: E402

PAGE_WORDS = "This class website is not available right now."


class TheOnePage(ADeployThroughMain):

    def setUp(self):
        super().setUp()
        self.page = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.page, ignore_errors=True)
        page = f"<!DOCTYPE html><html lang=\"en\"><title>{PAGE_WORDS}</title><p>{PAGE_WORDS}</p></html>"
        (self.page / "index.html").write_text(page, encoding="utf-8")
        (self.page / "404.html").write_text(page, encoding="utf-8")
        self.built = self.course / ".merged_output" / "section1" / "public" / "index.html"
        self.uploads: list = []

    def one_page_argv(self, target: str):
        return mock.patch.object(sys, "argv", ["deploy.py", "--course", "ICS4U", "--section", "1",
                                               "--target", target, "--one-page", str(self.page)])

    def never(self, name: str):
        def refuse(*arguments, **keywords):
            raise AssertionError(f"{name} must not run for the one page")
        return mock.patch.object(deploy, name, refuse)

    def nothing_else_runs(self) -> list:
        return [self.never("ensure_base_url_and_rebuild"), self.never("rebuild_for_production"),
                self.never("maybe_create_netlify_site_simple"), self.never("ensure_pages_project"),
                self.never("write_netlify_headers_file")]

    # ---- Netlify ----

    def netlify_page_patches(self, fake: FakeNetlify) -> list:
        def fake_manifest(site_id, token, root, draft=False, async_req=False, own_host=""):
            self.uploads.append(("manifest", site_id, Path(root), draft))
            return {"id": "deploy-page", "required": ["a"], "_sha_to_pairs": {}}

        def fake_upload(deploy_id, token, root, required_shas, sha_to_pairs):
            # A draft: what the site shows does not change.
            self.uploads.append(("upload", deploy_id, Path(root)))

        return [
            mock.patch.object(deploy, "netlify_api", fake),
            mock.patch.object(deploy, "create_delta_deploy", fake_manifest),
            mock.patch.object(deploy, "_upload_required_files", fake_upload),
            mock.patch.object(deploy, "wait_until_netlify_can_publish", lambda deploy_id, token: deploy.NetlifyWait("publishable")),
        ]

    def test_netlify_uploads_the_page_as_a_draft_and_names_its_version(self):
        self.save_netlify_site()
        fake = FakeNetlify(live={"id": "deploy-class", "created_at": "2026-12-13T09:00:00.000Z"})
        output, status = self.run_main("netlify", self.netlify_page_patches(fake)
                                       + self.nothing_else_runs() + [self.one_page_argv("netlify")])
        self.assertEqual(status, 0, output)
        line = the_one_line(self, output)
        self.assertEqual(line, {"destination": "netlify", "site": SITE_ID, "before": "deploy-class",
                                "beforeCreated": "2026-12-13T09:00:00.000Z", "after": "deploy-page"})
        self.assertEqual(self.uploads, [("manifest", SITE_ID, self.page, True),
                                        ("upload", "deploy-page", self.page)])
        self.assertEqual(self.events, [], "the one page is never recorded as published")
        self.assertEqual(self.built.read_text(encoding="utf-8"), "<html>site</html>")

    def test_netlify_names_no_version_until_it_will_publish_the_draft(self):
        self.save_netlify_site()
        fake = FakeNetlify(live={"id": "deploy-class", "created_at": "2026-12-13T09:00:00.000Z"})
        never_ready = mock.patch.object(deploy, "wait_until_netlify_can_publish", lambda deploy_id, token: deploy.NetlifyWait("timedOut"))
        output, status = self.run_main("netlify", self.netlify_page_patches(fake) + [never_ready]
                                       + self.nothing_else_runs() + [self.one_page_argv("netlify")])
        self.assertEqual(status, 1, output)
        self.assertNotIn("PLANTOIR_DEPLOY_REPLACED", output)
        self.assertIn("Netlify did not finish taking in the page", output)

    def test_a_refused_token_while_waiting_is_reported_as_what_it_is(self):
        self.save_netlify_site()
        fake = FakeNetlify(live={"id": "deploy-class", "created_at": "2026-12-13T09:00:00.000Z"})
        refused = mock.patch.object(deploy, "wait_until_netlify_can_publish",
                                    lambda deploy_id, token: deploy.NetlifyWait("tokenRefused", "Netlify API error 401: Access Denied"))
        output, status = self.run_main("netlify", self.netlify_page_patches(fake) + [refused]
                                       + self.nothing_else_runs() + [self.one_page_argv("netlify")])
        self.assertEqual(status, 1, output)
        self.assertNotIn("PLANTOIR_DEPLOY_REPLACED", output)
        self.assertIn("Netlify refused the deploy token", output)
        self.assertIn(" Details: Netlify API error 401", output)

    def test_netlify_with_no_website_record_uploads_nothing(self):
        fake = FakeNetlify(live=None)
        output, status = self.run_main("netlify", self.netlify_page_patches(fake)
                                       + self.nothing_else_runs() + [self.one_page_argv("netlify")])
        self.assertEqual(status, 1, output)
        self.assertEqual(marker_lines(output), [])
        self.assertEqual(self.uploads, [])

    def test_a_folder_with_no_page_uploads_nothing(self):
        self.save_netlify_site()
        (self.page / "index.html").unlink()
        fake = FakeNetlify(live={"id": "deploy-class", "created_at": None})
        output, status = self.run_main("netlify", self.netlify_page_patches(fake)
                                       + self.nothing_else_runs() + [self.one_page_argv("netlify")])
        self.assertEqual(status, 1, output)
        self.assertEqual(self.uploads, [])

    def test_the_token_is_never_printed(self):
        self.save_netlify_site()
        fake = FakeNetlify(live={"id": "deploy-class", "created_at": None})
        output, status = self.run_main("netlify", self.netlify_page_patches(fake)
                                       + [self.one_page_argv("netlify")])
        self.assertEqual(status, 0, output)
        self.assertNotIn("a-token", output)

    # ---- Cloudflare Pages ----

    def test_cloudflare_uploads_the_page_through_wrangler_and_names_its_version(self):
        self.save_cloudflare_project()

        def fake_upload(public_dir, project_name, token, account_id, commit_message=""):
            self.uploads.append(("wrangler", Path(public_dir), project_name, commit_message))
            return "cf-page"

        patches = [
            mock.patch.object(deploy, "cloudflare_live_deployment", lambda *arguments: "cf-class"),
            mock.patch.object(deploy, "deploy_to_cloudflare", fake_upload),
            mock.patch.object(deploy, "cloudflare_api", lambda *arguments, **keywords: {}),
        ]
        output, status = self.run_main("cloudflare", patches + self.nothing_else_runs()
                                       + [self.never("publish_to_cloudflare"), self.one_page_argv("cloudflare")])
        self.assertEqual(status, 0, output)
        line = the_one_line(self, output)
        self.assertEqual(line, {"destination": "cloudflare_pages", "project": "ics4u-s1",
                                "before": "cf-class", "after": "cf-page"})
        # #1071 D4e: the page carries the message a recovery knows it by.
        self.assertEqual(self.uploads, [("wrangler", self.page, "ics4u-s1", "Plantoir one page")])
        self.assertEqual(self.events, [])
        self.assertEqual(self.built.read_text(encoding="utf-8"), "<html>site</html>")

    def test_a_failed_wrangler_run_says_the_page_was_not_uploaded(self):
        # #1071 D4c review, L1: the launcher's own line, not a traceback.
        self.save_cloudflare_project()

        def failing_upload(*arguments, **keywords):
            raise RuntimeError("wrangler failed")

        patches = [
            mock.patch.object(deploy, "cloudflare_live_deployment", lambda *arguments: "cf-class"),
            mock.patch.object(deploy, "deploy_to_cloudflare", failing_upload),
            mock.patch.object(deploy, "cloudflare_api", lambda *arguments, **keywords: {}),
        ]
        output, status = self.run_main("cloudflare", patches + [self.one_page_argv("cloudflare")])
        self.assertEqual(status, 1, output)
        self.assertIn("❌ The page could not be uploaded to Cloudflare.", output)
        self.assertNotIn("Traceback", output)

    def test_a_netlify_reply_with_no_id_uploads_nothing_and_says_so(self):
        # #1071 D4c review, L2: the id is checked before any file is sent.
        self.save_netlify_site()
        fake = FakeNetlify(live={"id": "deploy-class", "created_at": None})

        def no_id_manifest(site_id, token, root, draft=False, async_req=False, own_host=""):
            return {"required": ["a"], "_sha_to_pairs": {}}

        def fake_upload(*arguments, **keywords):
            self.uploads.append("upload")

        patches = [
            mock.patch.object(deploy, "netlify_api", fake),
            mock.patch.object(deploy, "create_delta_deploy", no_id_manifest),
            mock.patch.object(deploy, "_upload_required_files", fake_upload),
        ]
        output, status = self.run_main("netlify", patches + [self.one_page_argv("netlify")])
        self.assertEqual(status, 1, output)
        self.assertIn("❌ Netlify did not say which version it made.", output)
        self.assertEqual(self.uploads, [])

    def test_cloudflare_with_no_website_record_uploads_nothing(self):
        patches = [mock.patch.object(deploy, "deploy_to_cloudflare",
                                     lambda *arguments: self.uploads.append("wrangler"))]
        output, status = self.run_main("cloudflare", patches + self.nothing_else_runs()
                                       + [self.one_page_argv("cloudflare")])
        self.assertEqual(status, 1, output)
        self.assertEqual(self.uploads, [])


class NetlifyTakesTheDraftIn(unittest.TestCase):
    """A draft is named only once Netlify will publish it (#1071 real-hosts
    test, 2026-12-17: "processing" was refused with 422, "processed" taken)."""

    def setUp(self):
        self.timeouts = []

    def states(self, *answers):
        replies = list(answers)
        asked = []

        def fake(method, path, token, payload=None, headers=None, data=None, timeout=60):
            self.timeouts.append(timeout)
            asked.append((method, path))
            reply = replies.pop(0) if replies else replies_end
            if isinstance(reply, Exception):
                raise reply
            return {"state": reply}
        replies_end = answers[-1]
        return fake, asked

    def wait(self, fake, seconds=5.0):
        with mock.patch.object(deploy, "netlify_api", fake), mock.patch.object(deploy.time, "sleep", lambda _: None):
            return deploy.wait_until_netlify_can_publish("deploy-page", "secret", seconds=seconds)

    def test_processing_is_waited_out_until_processed(self):
        fake, asked = self.states("processing", "processing", "processed")
        self.assertEqual(self.wait(fake).outcome, "publishable")
        self.assertEqual(asked, [("GET", "/deploys/deploy-page")] * 3)

    def test_ready_is_taken_at_once(self):
        fake, asked = self.states("ready")
        self.assertEqual(self.wait(fake).outcome, "publishable")
        self.assertEqual(len(asked), 1)

    def test_an_unanswered_reading_is_asked_again(self):
        fake, _ = self.states(RuntimeError("Netlify API error 503"), "processed")
        self.assertEqual(self.wait(fake).outcome, "publishable")

    def test_error_is_not_named(self):
        fake, _ = self.states("processing", "error")
        self.assertEqual(self.wait(fake).outcome, "rejected")

    def test_rejected_is_final_at_once(self):
        fake, asked = self.states("processing", "rejected")
        waited = self.wait(fake)
        self.assertEqual(waited.outcome, "rejected")
        self.assertEqual(len(asked), 2)
        self.assertIn("rejected", waited.details)

    def test_never_ready_gives_up_at_the_limit(self):
        fake, _ = self.states("processing")
        self.assertEqual(self.wait(fake, seconds=0.0).outcome, "timedOut")

    def test_a_refused_token_is_said_at_once_with_its_cause_and_never_the_token(self):
        fake, asked = self.states(RuntimeError('Netlify API error 401: {"code":401,"message":"Access Denied"}'), "processed")
        waited = self.wait(fake)
        self.assertEqual(waited.outcome, "tokenRefused")
        self.assertEqual(len(asked), 1, "not retried for a minute")
        self.assertIn("401", waited.details)
        self.assertNotIn("secret", waited.details)

    def test_a_site_that_is_gone_is_said_at_once(self):
        fake, asked = self.states(RuntimeError('Netlify API error 404: {"code":404,"message":"Not Found"}'), "processed")
        self.assertEqual(self.wait(fake).outcome, "siteGone")
        self.assertEqual(len(asked), 1)

    def test_each_request_is_given_only_the_time_left(self):
        fake, _ = self.states("processing", "processed")
        self.wait(fake, seconds=5.0)
        for timeout in self.timeouts:
            self.assertLessEqual(timeout, 5.0)


class TheLauncherPassesItThrough(unittest.TestCase):
    """The container command builds its options as a string, so these are
    read from deploy.sh rather than run without Docker."""

    def setUp(self):
        self.launcher = (REPOSITORY_ROOT / "deploy.sh").read_text(encoding="utf-8")

    def test_the_flag_is_parsed_and_reaches_deploy_py_as_one_word(self):
        self.assertIn("    --one-page)\n", self.launcher)
        self.assertIn('-e ONE_PAGE="${ONE_PAGE}"', self.launcher)
        self.assertIn('set -- --one-page "$ONE_PAGE"', self.launcher)
        self.assertNotIn('opts="$opts --one-page', self.launcher,
                         "the builds folder's name has a space; opts is split on spaces")

    def test_no_build_is_asked_for_and_a_folder_destination_is_refused(self):
        self.assertIn('"$PLANS_MODE" != "true" && -z "${ONE_PAGE}${PUT_BACK_VERSION}" ]]; then\n  _ASKED_COURSE=', self.launcher)
        self.assertIn('if [[ -n "$ONE_PAGE" && ( -n "$TO_FOLDER" || "$TARGET_WAS_GIVEN" != "true" ) ]]; then',
                      self.launcher)

    def test_the_contract_lists_the_flag(self):
        rules = json.loads((REPOSITORY_ROOT / "contracts" / "app-rules.json").read_text(encoding="utf-8"))
        named = [entry["flag"] for entry in rules["launcherFlags"]["deployExtras"]]
        self.assertIn("--one-page <folder>", named)


if __name__ == "__main__":
    unittest.main(verbosity=2)

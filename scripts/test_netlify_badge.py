#!/usr/bin/env python3
"""
Unit tests for netlify_badge.py in isolation.

Pure stdlib, no Docker and no network. scripts/test_deploy_netlify_headers.py
already exercises this logic thoroughly through `deploy`'s re-export (and
must keep doing so, since that is what the two apps' callers actually use),
but netlify_badge.py is now imported directly by a second caller
(website/netlify_deploy.py) and deserves its own coverage that does not go
through deploy.py at all — so a change to deploy.py's re-export, or a future
caller that imports netlify_badge.py some other way, is caught here rather
than only where deploy.py happens to be exercised. Run with:

    python3 scripts/test_netlify_badge.py
"""
import base64
import hashlib
import tempfile
import unittest
from pathlib import Path

import netlify_badge


def _digest(body: str) -> str:
    return "'sha256-" + base64.b64encode(hashlib.sha256(body.encode("utf-8")).digest()).decode("ascii") + "'"


class NetlifyBadgeModuleTests(unittest.TestCase):

    def test_module_exposes_the_two_public_functions_deploy_py_re_exports(self):
        self.assertTrue(callable(netlify_badge._collect_inline_script_policy))
        self.assertTrue(callable(netlify_badge.write_netlify_headers_file))

    def test_an_inline_script_is_hashed_by_its_exact_content(self):
        body = "console.log('hello directly from netlify_badge');"
        with tempfile.TemporaryDirectory() as tmp:
            public_dir = Path(tmp)
            (public_dir / "index.html").write_text(f"<script>{body}</script>", encoding="utf-8")
            hashes, hosts = netlify_badge._collect_inline_script_policy(public_dir)
            self.assertEqual(hashes, [_digest(body)])
            self.assertEqual(hosts, [])

    def test_writes_a_headers_file_with_only_script_src(self):
        with tempfile.TemporaryDirectory() as tmp:
            public_dir = Path(tmp)
            (public_dir / "index.html").write_text("<script>1+1;</script>", encoding="utf-8")
            count = netlify_badge.write_netlify_headers_file(public_dir)
            self.assertEqual(count, 1)

            text = (public_dir / "_headers").read_text(encoding="utf-8")
            self.assertIn("Content-Security-Policy: script-src 'self'", text)
            self.assertNotIn("default-src", text)

    def test_allows_unsafe_eval_but_never_unsafe_inline(self):
        """
        'unsafe-eval' has to be in the policy — Quartz's Explorer sidebar
        (patches/explorer.inline.ts) builds its sort/filter/map functions via
        `new Function(...)`, and without it every page's sidebar silently
        stayed empty on a real Netlify deploy while Cloudflare (no CSP at
        all) was unaffected — caught by A/B testing the two targets and
        reading the browser's own `unhandledrejection`. 'unsafe-inline' must
        stay absent regardless, since that is the one keyword Netlify's own
        badge needs to render at all — the two are independent CSP keywords,
        and adding the former must never let the latter back in.
        """
        with tempfile.TemporaryDirectory() as tmp:
            public_dir = Path(tmp)
            (public_dir / "index.html").write_text("<script>1+1;</script>", encoding="utf-8")
            netlify_badge.write_netlify_headers_file(public_dir)

            text = (public_dir / "_headers").read_text(encoding="utf-8")
            self.assertIn("'unsafe-eval'", text)
            self.assertNotIn("'unsafe-inline'", text)


# Copied from the inline <script type="module"> of a real built page
# (ICS3U section 1, Style/What-This-Site-Can-Do.html, 2026-10-19): Quartz's
# Mermaid loader, minified, as the browser received it until #566 gave the site
# its own copy; kept as the shape a teacher's own script may still have.
QUARTZ_MERMAID_LOADER = (
    'document.addEventListener("nav",async()=>{let t=document.querySelector(".center")'
    '.querySelectorAll("code.mermaid");if(t.length===0)return;'
    'H||=await import("https://cdnjs.cloudflare.com/ajax/libs/mermaid/11.4.0/mermaid.esm.min.mjs");'
    'let a=H.default,i=new WeakMap;});'
)


class ScriptsThatLoadCodeAreAllowedTheirHostsTests(unittest.TestCase):
    """#594: script-src governs a dynamic import() as it governs a
    <script src>. The policy collected only <script src> hosts, so Quartz's
    Mermaid loader - an inline module importing from cdnjs - was blocked on
    every Netlify site and every diagram stayed as source text."""

    def hosts_for(self, files: dict) -> list:
        with tempfile.TemporaryDirectory() as tmp:
            public_dir = Path(tmp)
            for name, text in files.items():
                path = public_dir / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text(text, encoding="utf-8")
            hashes, hosts = netlify_badge._collect_inline_script_policy(public_dir)
            return hosts

    def test_quartzs_own_mermaid_loader_allows_cdnjs(self):
        hosts = self.hosts_for({"Style/What-This-Site-Can-Do.html":
                                f'<script type="module">{QUARTZ_MERMAID_LOADER}</script>'})
        # Mermaid's own chunks load from the same host, so nothing else.
        self.assertEqual(hosts, ["https://cdnjs.cloudflare.com"])

    def test_the_policy_written_to_headers_names_cdnjs(self):
        with tempfile.TemporaryDirectory() as tmp:
            public_dir = Path(tmp)
            (public_dir / "index.html").write_text(
                f'<script type="module">{QUARTZ_MERMAID_LOADER}</script>', encoding="utf-8")
            netlify_badge.write_netlify_headers_file(public_dir)
            text = (public_dir / "_headers").read_text(encoding="utf-8")
            self.assertIn(" https://cdnjs.cloudflare.com;", text)
            self.assertNotIn("'unsafe-inline'", text)

    def test_an_inline_module_importing_from_cdnjs_allows_it(self):
        hosts = self.hosts_for({"index.html":
                                "<script type=\"module\">const m = await import('https://cdnjs.cloudflare.com/x/y.mjs')</script>"})
        self.assertEqual(hosts, ["https://cdnjs.cloudflare.com"])

    def test_the_same_import_inside_postscript_js_allows_it(self):
        hosts = self.hosts_for({"index.html": '<script src="./postscript.js" type="module"></script>',
                                "postscript.js": QUARTZ_MERMAID_LOADER})
        self.assertEqual(hosts, ["https://cdnjs.cloudflare.com"])

    def test_an_import_in_a_teachers_own_mjs_in_static_allows_its_host(self):
        hosts = self.hosts_for({"index.html": "<p>Hello</p>",
                                "static/demo/widget.mjs": "export const w = () => import(`https://esm.sh/canvas-confetti@1`)"})
        self.assertEqual(hosts, ["https://esm.sh"])

    def test_a_fetch_is_not_a_script_source_and_allows_nothing(self):
        hosts = self.hosts_for({"index.html": '<script>fetch("https://api.example/data.json")</script>',
                                "postscript.js": 'fetch("https://api.example/other");const u="https://api.example/x.mjs"'})
        self.assertEqual(hosts, [])

    def test_same_origin_imports_need_no_host(self):
        hosts = self.hosts_for({"index.html": '<script type="module">import("./x.mjs");import("/static/x.mjs")</script>',
                                "postscript.js": 'await import("./chunk.mjs")'})
        self.assertEqual(hosts, [])

    def test_a_template_with_a_substitution_names_no_fixed_host(self):
        hosts = self.hosts_for({"postscript.js": "await import(`https://${cdn}/x.mjs`)"})
        self.assertEqual(hosts, [])

    def test_a_method_named_import_is_not_a_dynamic_import(self):
        hosts = self.hosts_for({"postscript.js": 'this.index[t].import("https://not.a.script/x")'})
        self.assertEqual(hosts, [])

    def test_a_static_import_from_another_host_allows_it(self):
        hosts = self.hosts_for({"index.html":
                                '<script type="module">import confetti from "https://esm.sh/canvas-confetti@1";'
                                "import { a, b } from 'https://unpkg.com/lib@2/x.mjs'</script>"})
        self.assertEqual(hosts, ["https://esm.sh", "https://unpkg.com"])

    def test_a_bare_import_of_another_host_allows_it(self):
        hosts = self.hosts_for({"postscript.js": 'import "https://side.example/effects.mjs";'})
        self.assertEqual(hosts, ["https://side.example"])

    def test_a_re_export_from_another_host_allows_it(self):
        hosts = self.hosts_for({"static/demo/index.mjs":
                                'export { x } from "https://re.example/x.mjs";export * from "https://re2.example/y.mjs"'})
        self.assertEqual(hosts, ["https://re.example", "https://re2.example"])

    def test_same_origin_static_imports_and_import_meta_give_nothing(self):
        hosts = self.hosts_for({"index.html": '<script type="module">import x from "./local.mjs";'
                                'import "/static/y.mjs";const here = import.meta.url;'
                                'new URL("https://not.a.script/x", import.meta.url)</script>',
                                "postscript.js": 'export { z } from "./z.mjs"'})
        self.assertEqual(hosts, [])

    def test_import_hosts_and_script_src_hosts_are_one_sorted_list(self):
        hosts = self.hosts_for({
            "a.html": '<script src="https://cdn.jsdelivr.net/npm/x.js"></script>'
                      f'<script type="module">{QUARTZ_MERMAID_LOADER}</script>',
            "b.html": f'<script type="module">{QUARTZ_MERMAID_LOADER}</script>',
            "postscript.js": QUARTZ_MERMAID_LOADER,
        })
        self.assertEqual(hosts, ["https://cdn.jsdelivr.net", "https://cdnjs.cloudflare.com"])


class ASimulationsGreyedControlsTests(unittest.TestCase):
    """#1230: PhET marks each greyed control in a simulation's hidden list for
    screen readers with onclick="return false". A site with a simulation gets a
    second rule, for static/phet/ alone and AFTER the site-wide one (Netlify
    sends only the last rule's policy, measured 2026-12-28), that lets exactly
    that handler run and nothing wider."""

    HANDLER = _digest("return false")

    def site(self, tmp: str, simulation: bool = True) -> Path:
        public_dir = Path(tmp)
        (public_dir / "index.html").write_text("<script>1+1;</script>", encoding="utf-8")
        if simulation:
            folder = public_dir / "static" / "phet" / "gas-properties"
            folder.mkdir(parents=True)
            (folder / "index.html").write_text("<script>2+2;</script>", encoding="utf-8")
        return public_dir

    def rules(self, public_dir: Path) -> list:
        """[(path, policy)] in the order _headers holds them."""
        netlify_badge.write_netlify_headers_file(public_dir)
        found = []
        path = None
        for line in (public_dir / "_headers").read_text(encoding="utf-8").splitlines():
            if line.startswith("/"):
                path = line
            elif "Content-Security-Policy:" in line:
                found.append((path, line.split(":", 1)[1].strip()))
        return found

    def test_the_simulations_own_rule_comes_last_and_adds_only_the_one_handler(self):
        with tempfile.TemporaryDirectory() as tmp:
            rules = self.rules(self.site(tmp))
        self.assertEqual([path for path, _ in rules], ["/*", "/static/phet/*"])
        everywhere = rules[0][1].rstrip(";").split()
        simulation = rules[1][1].rstrip(";").split()
        self.assertEqual(simulation, everywhere + ["'unsafe-hashes'", self.HANDLER])

    def test_the_rest_of_the_site_is_not_loosened_and_nothing_allows_unsafe_inline(self):
        with tempfile.TemporaryDirectory() as tmp:
            rules = self.rules(self.site(tmp))
        self.assertNotIn("'unsafe-hashes'", rules[0][1])
        self.assertNotIn(self.HANDLER, rules[0][1])
        for _, policy in rules:
            self.assertNotIn("'unsafe-inline'", policy)

    def test_a_site_with_no_simulation_gets_no_second_rule(self):
        with tempfile.TemporaryDirectory() as tmp:
            rules = self.rules(self.site(tmp, simulation=False))
        self.assertEqual([path for path, _ in rules], ["/*"])
        self.assertNotIn("'unsafe-hashes'", rules[0][1])

    def test_a_second_deploy_changes_no_byte_and_keeps_somebody_elses_lines(self):
        with tempfile.TemporaryDirectory() as tmp:
            public_dir = self.site(tmp)
            (public_dir / "_headers").write_text("/static/phet/*\n  X-Teacher: kept\n", encoding="utf-8")
            self.assertEqual(len(self.rules(public_dir)), 2)
            first = (public_dir / "_headers").read_bytes()
            self.assertEqual(len(self.rules(public_dir)), 2)
            self.assertEqual((public_dir / "_headers").read_bytes(), first)
            self.assertIn(b"/static/phet/*\n  X-Teacher: kept\n", first)

    def test_the_rule_goes_when_the_last_simulation_goes(self):
        with tempfile.TemporaryDirectory() as tmp:
            public_dir = self.site(tmp)
            self.rules(public_dir)
            (public_dir / "static" / "phet" / "gas-properties" / "index.html").unlink()
            rules = self.rules(public_dir)
            text = (public_dir / "_headers").read_text(encoding="utf-8")
        self.assertEqual([path for path, _ in rules], ["/*"])
        self.assertNotIn("/static/phet/*", text)


class DeployPyReExportsTheSameFunctionsTests(unittest.TestCase):
    """
    deploy.py imports these two functions from netlify_badge rather than
    defining its own copies — pinned here as an identity check (not merely
    "behaves the same") so a future refactor that quietly forks the logic
    back into deploy.py is caught immediately, before behaviour has any
    chance to drift.
    """

    def test_deploy_and_netlify_badge_share_the_exact_same_function_objects(self):
        import deploy

        self.assertIs(deploy._collect_inline_script_policy, netlify_badge._collect_inline_script_policy)
        self.assertIs(deploy.write_netlify_headers_file, netlify_badge.write_netlify_headers_file)


if __name__ == "__main__":
    unittest.main()

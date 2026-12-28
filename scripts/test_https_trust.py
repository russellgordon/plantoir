#!/usr/bin/env python3
"""
#1228: every https address Plantoir's own Python opens is opened through
https_trust.py, which on Windows has Windows check the certificate and
elsewhere is urllib unchanged; and nothing turns the check off.

Stdlib only, and nothing here reaches a network.
"""

import ast
import contextlib
import json
import os
import re
import ssl
import sys
import tempfile
import types
import unittest
import urllib.request
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parent))
os.environ.setdefault("PLANTOIR_CONTRACTS_DIR", str(Path(__file__).resolve().parents[1] / "contracts"))

import deploy
import geogebra
import https_trust
import kept_downloads
import share_plan
import swift_windows_fetch

SCRIPTS = Path(__file__).resolve().parent
REPOSITORY = SCRIPTS.parent

# Every way the standard library, or a package, opens a web address or makes
# the context that checks one.
OPENS_AN_ADDRESS = {
    "urlopen", "build_opener", "install_opener", "OpenerDirector", "URLopener", "FancyURLopener", "urlretrieve",
    "HTTPSHandler", "HTTPSConnection", "HTTPConnection", "SSLContext", "create_default_context", "wrap_socket",
}
OTHER_CLIENTS = {"truststore", "requests", "httpx", "urllib3", "aiohttp", "pycurl", "certifi"}
ASKS_FOR_THEM = {"curl", "curl.exe", "wget", "Invoke-WebRequest"}

# Written in two halves, so this file does not hold what it looks for.
TURNS_THE_CHECK_OFF = [
    "CERT" + "_NONE", "CERT" + "_OPTIONAL", "_create" + "_unverified", "verify" + "=False",
    "check_hostname" + " = False", "check_hostname" + "=False", "inject" + "_into_ssl", "import" + " certifi",
    "NODE_TLS" + "_REJECT_UNAUTHORIZED", "ServerCertificate" + "CustomValidationCallback",
    "ServerCertificate" + "ValidationCallback", "DangerousAccept" + "AnyServerCertificateValidator",
    "SkipCertificate" + "Check", "--in" + "secure", "Import" + "-Certificate", "certutil" + " -addstore",
]


def shipped_python() -> list[Path]:
    """Every Python file a teacher's computer may run, tests left out."""
    found = []
    for folder in ("scripts", "support", "windows-app"):
        for path in sorted((REPOSITORY / folder).rglob("*.py")):
            inside = path.relative_to(REPOSITORY).parts
            if "Vendor" in inside or "bin" in inside or "obj" in inside or path.name.startswith("test_"):
                continue
            found.append(path)
    return found


def own_openings(source: str) -> list[str]:
    """What in this source opens an address, or checks one, by itself."""
    found = []
    for node in ast.walk(ast.parse(source)):
        if isinstance(node, ast.Attribute) and node.attr in OPENS_AN_ADDRESS:
            found.append(node.attr)
        elif isinstance(node, ast.Name) and node.id in OPENS_AN_ADDRESS:
            found.append(node.id)
        elif isinstance(node, ast.Import):
            for alias in node.names:
                if alias.name.split(".")[0] in OTHER_CLIENTS:
                    found.append(alias.name)
        elif isinstance(node, ast.ImportFrom):
            if (node.module or "").split(".")[0] in OTHER_CLIENTS:
                found.append(node.module)
            for alias in node.names:
                if alias.name in OPENS_AN_ADDRESS:
                    found.append(alias.name)
        elif isinstance(node, (ast.List, ast.Tuple)) and node.elts:
            first = node.elts[0]
            if isinstance(first, ast.Constant) and first.value in ASKS_FOR_THEM:
                found.append(first.value)
    return found


class OneSharedPlace(unittest.TestCase):

    def test_no_script_opens_an_address_of_its_own(self):
        looked_at = shipped_python()
        self.assertGreater(len(looked_at), 50)
        for path in looked_at:
            if path == SCRIPTS / "https_trust.py":
                continue
            with self.subTest(script=str(path.relative_to(REPOSITORY))):
                self.assertEqual(own_openings(path.read_text(encoding="utf-8")), [],
                                 "ask through https_trust.open_address or https_trust.opener (#1228)")

    def test_the_scan_sees_each_way(self):
        """A guard on the guard."""
        for source in ("import urllib.request\nurllib.request.urlopen('x')",
                       "from urllib.request import urlopen",
                       "from urllib import request\nrequest.build_opener()",
                       "ask = opener or urllib.request.urlopen",
                       "http.client.HTTPSConnection('x')",
                       "ssl.create_default_context()",
                       "import requests",
                       "from truststore import SSLContext",
                       "subprocess.run(['curl', '-L', url])"):
            with self.subTest(source=source):
                self.assertNotEqual(own_openings(source), [])
        self.assertEqual(own_openings("https_trust.open_address(request, timeout=5)"), [])

    def test_nothing_turns_the_check_off(self):
        looked_at = 0
        kinds = {".py", ".ps1", ".psm1", ".cs", ".csproj", ".iss", ".sh", ".bat", ".cmd", ".js", ".mjs"}
        places = [SCRIPTS, REPOSITORY / "windows-app"]
        files = []
        for place in places:
            for folder, folders, names in os.walk(place):
                for skipped in ("bin", "obj", "runtime", "node_modules", "__pycache__"):
                    if skipped in folders:
                        folders.remove(skipped)
                for name in names:
                    files.append(Path(folder) / name)
        for name in os.listdir(REPOSITORY):
            files.append(REPOSITORY / name)
        for path in files:
            if path.suffix.lower() not in kinds or not path.is_file():
                continue
            looked_at += 1
            text = path.read_text(encoding="utf-8-sig", errors="replace")
            for words in TURNS_THE_CHECK_OFF:
                if words in text:
                    self.fail(f"{path.relative_to(REPOSITORY)} names {words} (#1228)")
        self.assertGreater(looked_at, 300)


class WindowsOwnContext(ssl.SSLContext):
    """Stands in for truststore.SSLContext on a computer without it."""


@contextlib.contextmanager
def windows():
    """As on Windows, with a stand-in for the package its runtime carries."""
    package = types.ModuleType("truststore")
    package.SSLContext = WindowsOwnContext
    with mock.patch.object(https_trust, "on_windows", lambda: True), \
            mock.patch.dict(sys.modules, {"truststore": package}):
        yield


@contextlib.contextmanager
def another_system():
    """As on a Mac, where the package is not there to be found."""
    with mock.patch.object(https_trust, "on_windows", lambda: False), \
            mock.patch.dict(sys.modules, {"truststore": None}):
        yield


class Asked:
    """Notes how urlopen was asked, and gives back an empty answer."""

    status = 200
    headers: dict = {}

    def __init__(self):
        self.calls = []

    def __call__(self, request, data=None, **rest):
        self.calls.append(rest)
        return self

    def __enter__(self):
        return self

    def __exit__(self, *problem):
        return False

    def read(self, *amount):
        return b""


def https_contexts(opener) -> list:
    """The context of each handler that would open an https address."""
    contexts = []
    for handler in opener.handle_open["https"]:
        contexts.append(handler._context)
    return contexts


class WhoChecksTheCertificate(unittest.TestCase):

    def openers(self):
        yield "a sketch", geogebra.MaterialFetcher().opener
        yield "a kept download", kept_downloads.Fetcher(["phet.colorado.edu"]).opener

    def ask_each_address(self, asked):
        with mock.patch.object(urllib.request, "urlopen", asked):
            deploy.netlify_api("GET", "/user", "a-token")
            deploy.cloudflare_api("GET", "/accounts", "a-token", timeout=7)
            with contextlib.suppress(swift_windows_fetch.Failed, FileNotFoundError):
                swift_windows_fetch.download("https://download.swift.org/x", self.folder / "x", 5)

    def setUp(self):
        scratch = tempfile.TemporaryDirectory()
        self.addCleanup(scratch.cleanup)
        self.folder = Path(scratch.name)

    def test_on_windows_windows_checks_it(self):
        with windows():
            for name, opener in self.openers():
                with self.subTest(opener=name):
                    contexts = https_contexts(opener)
                    self.assertEqual(len(contexts), 1, "Python's own https handler must not be there as well")
                    self.assertIsInstance(contexts[0], WindowsOwnContext)
            asked = Asked()
            self.ask_each_address(asked)
        self.assertEqual(len(asked.calls), 3)
        for call in asked.calls:
            self.assertIsInstance(call["context"], WindowsOwnContext)
        # One each, never one kept for all: deploy.py uploads on five threads.
        self.assertEqual(len({id(call["context"]) for call in asked.calls}), 3)

    def test_a_share_asks_the_same_way(self):
        made = []
        real = urllib.request.build_opener

        def build(*handlers):
            made.append(real(*handlers))
            raise RuntimeError("no address is asked in a test")

        with windows(), mock.patch.object(urllib.request, "build_opener", build), \
                contextlib.suppress(RuntimeError):
            share_plan.fetch_address("https://x.pages.dev/")
        self.assertEqual(len(made), 1)
        self.assertIsInstance(https_contexts(made[0])[0], WindowsOwnContext)

    def test_elsewhere_nothing_changes(self):
        with another_system():
            for name, opener in self.openers():
                with self.subTest(opener=name):
                    kinds = []
                    for handler in opener.handle_open["https"]:
                        kinds.append(type(handler))
                    self.assertEqual(kinds, [urllib.request.HTTPSHandler])
                    self.assertNotIsInstance(https_contexts(opener)[0], WindowsOwnContext)
            asked = Asked()
            self.ask_each_address(asked)
        self.assertEqual(asked.calls, [{"timeout": 60}, {"timeout": 7}, {"timeout": 60}])

    def test_the_certificate_and_the_name_are_both_checked(self):
        with windows():
            context = https_trust.windows_context()
        self.assertEqual(context.verify_mode, ssl.CERT_REQUIRED)
        self.assertTrue(context.check_hostname)

    def test_a_windows_runtime_without_the_package_fails_and_does_not_fall_back(self):
        with mock.patch.object(https_trust, "on_windows", lambda: True), \
                mock.patch.dict(sys.modules, {"truststore": None}):
            with self.assertRaises(ImportError):
                https_trust.opener()

    @unittest.skipUnless(os.name == "nt", "the package is in Windows' runtime only")
    def test_the_real_package_is_what_checks_on_windows(self):
        import truststore
        self.assertTrue(https_trust.on_windows())
        context = https_trust.windows_context()
        self.assertIs(type(context), truststore.SSLContext)
        self.assertEqual(context.verify_mode, ssl.CERT_REQUIRED)
        self.assertTrue(context.check_hostname)
        self.assertEqual(len(https_contexts(https_trust.opener())), 1)


class TheRuntimeCarriesIt(unittest.TestCase):
    """The wheel is pinned by version and hash, recorded in the manifest,
    asked for by the app's build, and named with its licence."""

    def text(self, *parts) -> str:
        return REPOSITORY.joinpath(*parts).read_text(encoding="utf-8-sig")

    def test_the_recipe_the_build_and_the_notices_agree(self):
        recipe = self.text("windows-app", "Vendor", "fetch-runtime.ps1")
        wheel = re.search(r'(?m)^    "truststore==([0-9.]+) --hash=sha256:[0-9a-f]{64}",?$', recipe)
        self.assertIsNotNone(wheel, "$PythonWheels has no pinned truststore")
        version = wheel.group(1)
        self.assertIn(f'\n$PythonPackages = "truststore {version}"\n', recipe)
        pins = re.search(r"(?ms)^\$BasePins\s*=\s*\[ordered\]@\{(.*?)^\}", recipe).group(1)
        self.assertRegex(pins, r"(?m)^    pythonPackages\s*=\s*\$PythonPackages$")
        self.assertIn("\n        $fields.pythonPackages = $PythonPackages\n", recipe)
        self.assertIn('-c "import frontmatter, PIL, truststore;', recipe)

        project = self.text("windows-app", "Plantoir", "Plantoir.csproj")
        self.assertIn(f"<_PlantoirRuntimePythonPackages>truststore {version}</_PlantoirRuntimePythonPackages>", project)
        self.assertIn("$(_PlantoirRuntimeManifest), $(_PlantoirRuntimePythonPackagesPattern))", project)

        notices = self.text("THIRD_PARTY_LICENSES.md")
        self.assertRegex(notices, rf"(?m)^\| \*\*truststore\*\* .*\| {re.escape(version)} \| MIT, ")

    def test_the_image_does_not_carry_it(self):
        """The Mac's builder trusts Debian's store (pins -> caCertificates)."""
        self.assertNotIn("truststore", self.text("Dockerfile"))
        names = []
        for pin in json.loads(self.text("contracts", "toolchain.json"))["pins"]:
            names.append(pin["pin"])
        self.assertIn("caCertificates", names)


if __name__ == "__main__":
    unittest.main()

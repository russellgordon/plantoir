#!/usr/bin/env python3
"""Tests for signing the updater into a release, and the checks that refuse a bad one (#204).

    python3 mac-app/release/test_release_signing.py

Everything here is signed AD-HOC ("-") in a temporary folder — never with a
Developer ID, never notarized. What ad-hoc CAN prove: the signing order
verifies, the entitlement and hardened-runtime checks fire, and the team
check refuses an ad-hoc app and every item of one against a real team. What
it cannot: the positive team check, which needs a Developer ID and is
measured at the dress rehearsal's first signed build (RELEASING.md → "The
dress rehearsal"). macOS only, which is why it is not in scripts/. Run by the
cut-release skill before a cut and by hand after touching mac-app/release/
or publish.sh. FAILS, naming fetch-sparkle.sh, when the framework is absent.
"""

from __future__ import annotations

import os
import plistlib
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

RELEASE = Path(__file__).resolve().parent
MAC_APP = RELEASE.parent
FRAMEWORK = MAC_APP / "Vendor" / "Sparkle" / "Sparkle.framework"
ENTITLEMENTS = MAC_APP / "QuartzTeachers" / "QuartzTeachers.entitlements"
FETCH_HELPERS = MAC_APP / "Vendor" / "fetch-helpers.sh"
HELPER_PROGRAMS = ["bin/colima", "bin/limactl", "bin/docker", "cli-plugins/docker-buildx"]
REAL_TEAM = "U2ZN2W2UQJ"


def run(*arguments: str) -> subprocess.CompletedProcess:
    return subprocess.run(list(arguments), capture_output=True, text=True)


class ReleaseSigningTests(unittest.TestCase):

    @classmethod
    def setUpClass(cls) -> None:
        if not FRAMEWORK.is_dir():
            raise AssertionError(f"{FRAMEWORK} is missing — run mac-app/Vendor/fetch-sparkle.sh "
                                 f"(these tests fail rather than skip).")
        cls.folder = Path(tempfile.mkdtemp(prefix="plantoir-signing-test-"))

    @classmethod
    def tearDownClass(cls) -> None:
        shutil.rmtree(cls.folder, ignore_errors=True)

    def fake_app(self, name: str, feed: str = "https://plantoir.app/updates/macos.xml",
                 automatic: bool = False) -> Path:
        """A bundle shaped like a staged release: an executable, the updater, the real entitlements' target."""
        app = self.folder / name / "Plantoir.app"
        (app / "Contents" / "MacOS").mkdir(parents=True)
        (app / "Contents" / "Frameworks").mkdir()
        shutil.copyfile("/usr/bin/true", app / "Contents" / "MacOS" / "Plantoir")
        (app / "Contents" / "MacOS" / "Plantoir").chmod(0o755)
        with open(app / "Contents" / "Info.plist", "wb") as handle:
            plistlib.dump({
                "CFBundleIdentifier": "ca.russellgordon.Plantoir",
                "CFBundleExecutable": "Plantoir",
                "CFBundlePackageType": "APPL",
                "CFBundleShortVersionString": "1.3.2",
                "CFBundleVersion": "3100",
                "SUFeedURL": feed,
                "SUPublicEDKey": "lYt8VK8iKB4jMy+b06j1m+GAedeTChAbX5NkMW2FSMw=",
                "SUAllowsAutomaticUpdates": automatic,
            }, handle)
        # ditto keeps the framework's version symlinks as symlinks.
        subprocess.run(["ditto", str(FRAMEWORK), str(app / "Contents" / "Frameworks" / "Sparkle.framework")],
                       check=True)
        # The website builder's helper programs (#312): real Mach-O files standing in for
        # Colima, limactl, the Docker CLI and buildx, signed ad-hoc as upstream ships them,
        # the `lima` wrapper (a script) and a MANIFEST.
        helpers = app / "Contents" / "Resources" / "helpers"
        for relative in HELPER_PROGRAMS:
            (helpers / relative).parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile("/usr/bin/true", helpers / relative)
            (helpers / relative).chmod(0o755)
            run("codesign", "--force", "--timestamp=none", "--sign", "-", str(helpers / relative))
        (helpers / "bin" / "lima").write_text("#!/bin/sh\nexec limactl shell \"$@\"\n", encoding="utf-8")
        (helpers / "bin" / "lima").chmod(0o755)
        (helpers / "vm").mkdir()
        (helpers / "vm" / "disk.raw.gz").write_bytes(b"not a program")
        manifest = run(str(FETCH_HELPERS), "--manifest-only", str(helpers))
        self.assertEqual(manifest.returncode, 0, manifest.stdout + manifest.stderr)
        return app

    def sign_the_release_way(self, app: Path) -> None:
        result = run(str(RELEASE / "sign-updater.sh"), str(app), "-", "--no-timestamp")
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        result = run(str(RELEASE / "sign-helpers.sh"), str(app), "-", "--no-timestamp")
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        result = run("codesign", "--force", "--timestamp=none", "--options", "runtime",
                     "--entitlements", str(ENTITLEMENTS), "--sign", "-", str(app))
        self.assertEqual(result.returncode, 0, result.stderr)

    @staticmethod
    def cdhash(item: Path) -> str:
        info = run("codesign", "-dvvv", str(item)).stderr
        for line in info.splitlines():
            if line.startswith("CDHash="):
                return line
        raise AssertionError(f"{item} has no CDHash")

    def check(self, app: Path, *options: str) -> subprocess.CompletedProcess:
        return run(str(RELEASE / "check-signatures.sh"), str(app), *options)

    # MARK: the order publish.sh signs in

    def test_the_release_order_verifies_and_passes_every_check_but_the_team(self) -> None:
        app = self.fake_app("right")
        self.sign_the_release_way(app)
        verify = run("codesign", "--verify", "--deep", "--strict", str(app))
        self.assertEqual(verify.returncode, 0, verify.stderr)
        passed = self.check(app, "--ad-hoc-for-tests")
        self.assertEqual(passed.returncode, 0, passed.stdout)

    def test_an_ad_hoc_app_is_refused(self) -> None:
        app = self.fake_app("adhoc")
        self.sign_the_release_way(app)
        refused = self.check(app)
        self.assertEqual(refused.returncode, 1)
        self.assertIn("NOT SIGNED BY A TEAM", refused.stdout)

    def test_every_item_off_the_team_is_named(self) -> None:
        app = self.fake_app("offteam")
        self.sign_the_release_way(app)
        refused = self.check(app, "--expect-team", REAL_TEAM)
        self.assertEqual(refused.returncode, 1)
        for item in ("Autoupdate", "Updater.app", "Sparkle.framework", "Plantoir.app",
                     "helpers/bin/colima", "helpers/bin/limactl", "helpers/bin/docker",
                     "helpers/cli-plugins/docker-buildx"):
            self.assertIn(item, refused.stdout, f"{item} was not named")
        self.assertEqual(refused.stdout.count("WRONG TEAM"), 8)
        # Signed --timestamp=none, as every item here is: refused outside the tests.
        self.assertEqual(refused.stdout.count("NO SECURE TIMESTAMP"), 8)

    def test_the_updaters_helpers_left_as_fetched_are_caught_by_the_team_and_not_by_verify(self) -> None:
        """The failure the check exists for: the app re-signed, the helpers left as Sparkle ships them."""
        app = self.fake_app("untouched")
        # Only the framework's top level and the app — what Xcode's Code Sign On Copy plus a
        # publish.sh without sign-updater.sh would leave.
        run("codesign", "--force", "--timestamp=none", "--options", "runtime", "--sign", "-",
            str(app / "Contents" / "Frameworks" / "Sparkle.framework"))
        run("codesign", "--force", "--timestamp=none", "--options", "runtime",
            "--entitlements", str(ENTITLEMENTS), "--sign", "-", str(app))
        verify = run("codesign", "--verify", "--deep", "--strict", str(app))
        self.assertEqual(verify.returncode, 0, "verify --deep --strict is expected to PASS here — that is the point")
        # The helper really is the one Sparkle shipped: its code-signature hash is the vendored
        # copy's. (After sign-updater.sh it is not — asserted below — so this test tells the two
        # bundles apart, which a team comparison alone cannot do ad-hoc: the slice-2 review's L1.)
        autoupdate = "Contents/Frameworks/Sparkle.framework/Versions/B/Autoupdate"
        self.assertEqual(self.cdhash(app / autoupdate), self.cdhash(FRAMEWORK / "Versions" / "B" / "Autoupdate"))
        signed = self.fake_app("untouched-then-signed")
        self.sign_the_release_way(signed)
        self.assertNotEqual(self.cdhash(signed / autoupdate), self.cdhash(FRAMEWORK / "Versions" / "B" / "Autoupdate"))
        refused = self.check(app, "--expect-team", REAL_TEAM)
        self.assertEqual(refused.returncode, 1)
        self.assertIn("Autoupdate", refused.stdout)

    def test_the_apps_entitlements_on_the_helpers_are_refused(self) -> None:
        app = self.fake_app("deep")
        result = run("codesign", "--force", "--deep", "--timestamp=none", "--options", "runtime",
                     "--entitlements", str(ENTITLEMENTS), "--sign", "-", str(app))
        self.assertEqual(result.returncode, 0, result.stderr)
        refused = self.check(app, "--ad-hoc-for-tests")
        self.assertEqual(refused.returncode, 1)
        self.assertIn("CARRIES THE APP'S ENTITLEMENTS: Contents/Frameworks/Sparkle.framework/Versions/B/Autoupdate",
                      refused.stdout)

    def test_a_helper_without_the_hardened_runtime_is_refused(self) -> None:
        app = self.fake_app("noruntime")
        self.sign_the_release_way(app)
        framework = app / "Contents" / "Frameworks" / "Sparkle.framework"
        run("codesign", "--force", "--timestamp=none", "--sign", "-", str(framework / "Versions" / "B" / "Autoupdate"))
        run("codesign", "--force", "--timestamp=none", "--options", "runtime", "--sign", "-", str(framework))
        run("codesign", "--force", "--timestamp=none", "--options", "runtime",
            "--entitlements", str(ENTITLEMENTS), "--sign", "-", str(app))
        refused = self.check(app, "--ad-hoc-for-tests")
        self.assertEqual(refused.returncode, 1)
        self.assertIn("NO HARDENED RUNTIME: Contents/Frameworks/Sparkle.framework/Versions/B/Autoupdate",
                      refused.stdout)

    # MARK: the website builder's helper programs (#312)

    def resign_app(self, app: Path) -> None:
        run("codesign", "--force", "--timestamp=none", "--options", "runtime",
            "--entitlements", str(ENTITLEMENTS), "--sign", "-", str(app))

    def test_the_helpers_are_signed_limactl_with_its_own_entitlements(self) -> None:
        app = self.fake_app("helpers-right")
        self.sign_the_release_way(app)
        helpers = app / "Contents" / "Resources" / "helpers"
        limactl = run("codesign", "-d", "--entitlements", "-", "--xml", str(helpers / "bin" / "limactl")).stdout
        self.assertIn("com.apple.security.virtualization", limactl)
        self.assertNotIn("disable-library-validation", limactl)
        for relative in HELPER_PROGRAMS:
            info = run("codesign", "-dvv", str(helpers / relative)).stderr
            self.assertIn("runtime", info, relative)
        checked = subprocess.run("grep '^[0-9a-f]\\{64\\}  ' MANIFEST | shasum -a 256 -c --status",
                                 shell=True, cwd=helpers)
        self.assertEqual(checked.returncode, 0, "the MANIFEST does not describe the signed helpers")

    def test_a_helper_left_as_upstream_ships_it_is_refused(self) -> None:
        app = self.fake_app("helpers-untouched")
        run(str(RELEASE / "sign-updater.sh"), str(app), "-", "--no-timestamp")
        self.resign_app(app)
        verify = run("codesign", "--verify", "--deep", "--strict", str(app))
        self.assertEqual(verify.returncode, 0, "verify --deep --strict does not look inside Resources")
        refused = self.check(app, "--ad-hoc-for-tests")
        self.assertEqual(refused.returncode, 1, refused.stdout)
        self.assertIn("NO HARDENED RUNTIME: Contents/Resources/helpers/bin/limactl", refused.stdout)
        self.assertIn("CANNOT START THE WEBSITE BUILDER", refused.stdout)

    def test_a_limactl_without_the_virtualization_entitlement_is_refused(self) -> None:
        app = self.fake_app("helpers-no-vz")
        self.sign_the_release_way(app)
        helpers = app / "Contents" / "Resources" / "helpers"
        run("codesign", "--force", "--timestamp=none", "--options", "runtime", "--sign", "-",
            str(helpers / "bin" / "limactl"))
        run(str(FETCH_HELPERS), "--manifest-only", str(helpers))
        self.resign_app(app)
        refused = self.check(app, "--ad-hoc-for-tests")
        self.assertEqual(refused.returncode, 1, refused.stdout)
        self.assertIn("CANNOT START THE WEBSITE BUILDER (no com.apple.security.virtualization): "
                      "Contents/Resources/helpers/bin/limactl", refused.stdout)

    def test_a_helper_carrying_the_apps_entitlements_is_refused(self) -> None:
        app = self.fake_app("helpers-app-entitlements")
        self.sign_the_release_way(app)
        helpers = app / "Contents" / "Resources" / "helpers"
        run("codesign", "--force", "--timestamp=none", "--options", "runtime", "--entitlements", str(ENTITLEMENTS),
            "--sign", "-", str(helpers / "bin" / "docker"))
        run(str(FETCH_HELPERS), "--manifest-only", str(helpers))
        self.resign_app(app)
        refused = self.check(app, "--ad-hoc-for-tests")
        self.assertEqual(refused.returncode, 1, refused.stdout)
        self.assertIn("CARRIES THE APP'S ENTITLEMENTS: Contents/Resources/helpers/bin/docker", refused.stdout)

    def test_a_manifest_older_than_the_signatures_is_refused(self) -> None:
        app = self.fake_app("helpers-stale-manifest")
        self.sign_the_release_way(app)
        helpers = app / "Contents" / "Resources" / "helpers"
        run("codesign", "--force", "--timestamp=none", "--options", "runtime",
            "--identifier", "something.else", "--sign", "-", str(helpers / "bin" / "colima"))
        self.resign_app(app)
        refused = self.check(app, "--ad-hoc-for-tests")
        self.assertEqual(refused.returncode, 1, refused.stdout)
        self.assertIn("MANIFEST DOES NOT MATCH THE SIGNED HELPERS", refused.stdout)

    def test_a_missing_program_is_refused(self) -> None:
        app = self.fake_app("helpers-no-limactl")
        self.sign_the_release_way(app)
        helpers = app / "Contents" / "Resources" / "helpers"
        (helpers / "bin" / "limactl").unlink()
        run(str(FETCH_HELPERS), "--manifest-only", str(helpers))
        self.resign_app(app)
        refused = self.check(app, "--ad-hoc-for-tests")
        self.assertEqual(refused.returncode, 1, refused.stdout)
        self.assertIn("MISSING FROM THE HELPERS: Contents/Resources/helpers/bin/limactl", refused.stdout)

    def test_helpers_of_other_versions_are_refused(self) -> None:
        app = self.fake_app("helpers-other-pins")
        self.sign_the_release_way(app)
        manifest = app / "Contents" / "Resources" / "helpers" / "MANIFEST"
        text = manifest.read_text(encoding="utf-8")
        manifest.write_text(text.replace("pins v", "pins v9.", 1), encoding="utf-8")
        self.resign_app(app)
        refused = self.check(app, "--ad-hoc-for-tests")
        self.assertEqual(refused.returncode, 1, refused.stdout)
        self.assertIn("NOT THE VERSIONS setup.sh PINS", refused.stdout)

    def test_an_app_without_helpers_is_refused(self) -> None:
        app = self.fake_app("helpers-none")
        shutil.rmtree(app / "Contents" / "Resources" / "helpers")
        run(str(RELEASE / "sign-updater.sh"), str(app), "-", "--no-timestamp")
        self.resign_app(app)
        refused = self.check(app, "--ad-hoc-for-tests")
        self.assertEqual(refused.returncode, 1, refused.stdout)
        self.assertIn("NO HELPER PROGRAMS", refused.stdout)

    # MARK: the update keys in the built bundle

    def test_the_update_keys_are_checked_in_the_built_bundle(self) -> None:
        keys = str(RELEASE / "check-update-keys.sh")
        self.assertEqual(run(keys, str(self.fake_app("keys-ok"))).returncode, 0)
        self.assertEqual(run(keys, str(self.fake_app("keys-nofeed", feed=""))).returncode, 1)
        self.assertEqual(run(keys, str(self.fake_app("keys-auto", automatic=True))).returncode, 1)
        rehearsal = "https://plantoir.app/updates/rehearsal-204/macos.xml"
        self.assertEqual(run(keys, str(self.fake_app("keys-rehearsal", feed=rehearsal)), rehearsal).returncode, 0)
        self.assertEqual(run(keys, str(self.fake_app("keys-rehearsal-2", feed=rehearsal))).returncode, 1)

    # MARK: no compiled Python in the toolchain the bundle carries (#747)

    def toolchain_app(self, name: str) -> Path:
        """A bundle's Resources with the four folders the launchers hash, and one script in each."""
        app = self.folder / name / "Plantoir.app"
        resources = app / "Contents" / "Resources"
        for folder in ["patches", "scripts", "support", "contracts"]:
            (resources / folder).mkdir(parents=True)
            (resources / folder / "kept.txt").write_text("recipe\n", encoding="utf-8")
        return app

    def test_bytecode_in_the_bundle_is_refused(self) -> None:
        check = str(RELEASE / "check-no-bytecode.sh")
        self.assertEqual(run(check, str(self.toolchain_app("bytecode-clean"))).returncode, 0)
        in_a_cache = self.toolchain_app("bytecode-cache")
        cache = in_a_cache / "Contents" / "Resources" / "support" / "swift" / "__pycache__"
        cache.mkdir(parents=True)
        (cache / "marker.cpython-314.pyc").write_bytes(b"\x00")
        result = run(check, str(in_a_cache))
        self.assertEqual(result.returncode, 1)
        self.assertIn("support/swift/__pycache__", result.stdout)
        loose = self.toolchain_app("bytecode-loose")
        (loose / "Contents" / "Resources" / "scripts" / "stray.pyc").write_bytes(b"\x00")
        result = run(check, str(loose))
        self.assertEqual(result.returncode, 1)
        self.assertIn("scripts/stray.pyc", result.stdout)
        self.assertEqual(run(check, str(self.folder / "bytecode-nothing")).returncode, 1)
        old_name = self.toolchain_app("bytecode-pyo")
        (old_name / "Contents" / "Resources" / "patches" / "old.pyo").write_bytes(b"\x00")
        result = run(check, str(old_name))
        self.assertEqual(result.returncode, 1)
        self.assertIn("patches/old.pyo", result.stdout)

    def test_a_folder_the_bytecode_check_cannot_read_fails_it(self) -> None:
        check = str(RELEASE / "check-no-bytecode.sh")
        app = self.toolchain_app("bytecode-unreadable")
        locked = app / "Contents" / "Resources" / "support" / "locked"
        locked.mkdir()
        locked.chmod(0o000)
        try:
            result = run(check, str(app))
        finally:
            locked.chmod(0o755)
        self.assertEqual(result.returncode, 1, result.stdout + result.stderr)
        self.assertIn("Permission denied", result.stderr)

    def test_a_recipe_folder_that_is_a_link_fails_the_bytecode_check(self) -> None:
        check = str(RELEASE / "check-no-bytecode.sh")
        app = self.toolchain_app("bytecode-link")
        contracts = app / "Contents" / "Resources" / "contracts"
        shutil.rmtree(contracts)
        contracts.symlink_to(self.folder)
        self.assertEqual(run(check, str(app)).returncode, 1)

    # MARK: the app's own ticket (#970)

    # Stands in for Apple's `xcrun`: no test here contacts the notary service.
    # A "ticket" is the file stapler really writes, Contents/CodeResources.
    STAND_IN_XCRUN = """#!/bin/bash
echo "$*" >> "$FAKE_LOG"
[[ -n "${FAKE_REFUSE_IMAGE:-}" && "$3" == *.dmg ]] && FAKE_STATUS=Invalid
# End publish.sh itself (this program's parent's parent) while "Apple" is answering.
[[ -n "${FAKE_END_BY:-}" && "$3" == *.dmg ]] && kill -s "$FAKE_END_BY" "$(ps -o ppid= -p "$PPID" | tr -d ' ')"
case "$1 $2" in
  "notarytool submit")
    echo '{"id": "an-id", "status": "'"$FAKE_STATUS"'"}'; exit "${FAKE_SUBMIT_EXIT:-0}" ;;
  "notarytool log") echo "the log from Apple" ;;
  "stapler staple")
    [[ "$FAKE_STAPLE" == fails ]] && exit 65
    if [[ -d "$3" ]]; then echo ticket > "$3/Contents/CodeResources"; fi ;;
  "stapler validate")
    if [[ -d "$3" ]]; then [[ -f "$3/Contents/CodeResources" ]]; fi ;;
  *) exit 99 ;;
esac
"""

    def with_stand_in(self, script: str, *arguments: str, status: str = "Accepted",
                      staple: str = "works", submit_exit: str = "0") -> tuple[subprocess.CompletedProcess, str]:
        tools = Path(tempfile.mkdtemp(dir=self.folder))
        (tools / "xcrun").write_text(self.STAND_IN_XCRUN, encoding="utf-8")
        (tools / "xcrun").chmod(0o755)
        log = tools / "log.txt"
        log.touch()
        environment = dict(os.environ, PATH=f"{tools}:{os.environ['PATH']}", FAKE_LOG=str(log),
                           FAKE_STATUS=status, FAKE_STAPLE=staple, FAKE_SUBMIT_EXIT=submit_exit)
        result = subprocess.run([str(RELEASE / script), *arguments], capture_output=True, text=True, env=environment)
        return result, log.read_text(encoding="utf-8")

    def small_app(self) -> Path:
        app = Path(tempfile.mkdtemp(dir=self.folder)) / "Plantoir.app"
        (app / "Contents" / "MacOS").mkdir(parents=True)
        shutil.copy("/usr/bin/true", app / "Contents" / "MacOS" / "Plantoir")
        with open(app / "Contents" / "Info.plist", "wb") as file:
            plistlib.dump({"CFBundleExecutable": "Plantoir", "CFBundleIdentifier": "test.plantoir"}, file)
        signed = run("codesign", "--force", "--sign", "-", str(app))
        self.assertEqual(signed.returncode, 0, signed.stderr)
        return app

    def image_of(self, app: Path) -> Path:
        """The image made the way publish.sh makes it: `cp -a`, create, convert."""
        folder = Path(tempfile.mkdtemp(dir=self.folder))
        (folder / "stage").mkdir()
        for step in (["cp", "-a", str(app), str(folder / "stage")],
                     ["hdiutil", "create", "-fs", "APFS", "-volname", "Plantoir", "-srcfolder",
                      str(folder / "stage"), "-format", "UDZO", str(folder / "first.dmg")],
                     ["hdiutil", "convert", str(folder / "first.dmg"), "-format", "ULMO", "-o",
                      str(folder / "final.dmg"), "-quiet"]):
            made = run(*step)
            self.assertEqual(made.returncode, 0, made.stderr)
        return folder / "final.dmg"

    def test_an_app_stapled_before_the_image_keeps_its_ticket_inside_it(self) -> None:
        app = self.small_app()
        result, log = self.with_stand_in("notarize-and-staple.sh", str(app), "a-profile")
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertRegex(log, r"notarytool submit \S+/Plantoir\.zip --keychain-profile a-profile --wait")
        self.assertIn(f"stapler staple {app}\n", log)
        checked, _ = self.with_stand_in("check-stapled-image.sh", str(self.image_of(app)))
        self.assertEqual(checked.returncode, 0, checked.stdout + checked.stderr)

    def test_an_image_whose_app_has_no_ticket_is_refused(self) -> None:
        checked, _ = self.with_stand_in("check-stapled-image.sh", str(self.image_of(self.small_app())))
        self.assertEqual(checked.returncode, 1)
        self.assertIn("has no valid notarization ticket", checked.stdout)

    def test_a_submission_apple_refuses_stops_before_stapling(self) -> None:
        # Refused with exit 0, and an "Accepted" that did not exit 0.
        for status, submit_exit in (("Invalid", "0"), ("Accepted", "1")):
            with self.subTest(status=status):
                result, log = self.with_stand_in("notarize-and-staple.sh", str(self.small_app()), "a-profile",
                                                 status=status, submit_exit=submit_exit)
                self.assertEqual(result.returncode, 1)
                self.assertIn("Notarization of Plantoir.app failed", result.stdout)
                self.assertIn("the log from Apple", result.stdout)
                self.assertNotIn("stapler", log)

    def test_a_ticket_that_cannot_be_stapled_stops_the_release(self) -> None:
        result, _ = self.with_stand_in("notarize-and-staple.sh", str(self.small_app()), "a-profile", staple="fails")
        self.assertEqual(result.returncode, 1)
        self.assertIn("could not be stapled", result.stdout)

    def publish_with_stand_ins(self, *arguments: str, build_works: bool = True,
                                end_by: str = "") -> tuple[subprocess.CompletedProcess, Path]:
        """A COPY of publish.sh, with every tool that builds, signs or reaches Apple replaced."""
        root = Path(tempfile.mkdtemp(dir=self.folder))
        mac, tools = root / "mac-app", root / "tools"
        for folder in (mac / "release", mac / "Vendor", mac / "dist", tools):
            folder.mkdir(parents=True)
        shutil.copy(MAC_APP / "publish.sh", mac)
        shutil.copy(RELEASE / "notarize-and-staple.sh", mac / "release")
        (mac / "dist" / "Plantoir-macOS.dmg").write_text("the last release", encoding="utf-8")
        nothing = "#!/bin/bash\nexit 0\n"
        programs = {tools / name: nothing for name in ("xcodegen", "codesign", "security", "spctl")}
        for name in ("fetch-llama", "fetch-sparkle", "fetch-helpers", "fetch-obsidian-addons"):
            programs[mac / "Vendor" / f"{name}.sh"] = nothing
        for name in ("check-update-keys", "check-no-bytecode", "sign-updater", "sign-helpers",
                     "check-signatures", "check-stapled-image"):
            programs[mac / "release" / f"{name}.sh"] = nothing
        programs[tools / "xcrun"] = self.STAND_IN_XCRUN
        programs[tools / "xcodebuild"] = ("#!/bin/bash\n[[ $1 == -version ]] && exit 0\n" + (
            "mkdir -p build/DerivedData/Build/Products/Release/Plantoir.app/Contents\n" if build_works else "exit 65\n"))
        programs[tools / "create-dmg"] = '#!/bin/bash\necho "this run" > "${@: -2:1}"\n'
        programs[tools / "hdiutil"] = '#!/bin/bash\n[[ $1 == convert ]] && cp "$2" "$6"\n'
        for path, text in programs.items():
            path.write_text(text, encoding="utf-8")
            path.chmod(0o755)
        environment = dict(os.environ, PATH=f"{tools}:{os.environ['PATH']}", FAKE_LOG=str(root / "log.txt"),
                           FAKE_STATUS="Accepted", FAKE_STAPLE="works", FAKE_REFUSE_IMAGE="yes" if "refuse" in arguments else "",
                           FAKE_END_BY=end_by)
        passed = [argument for argument in arguments if argument != "refuse"]
        result = subprocess.run([str(mac / "publish.sh"), *passed], capture_output=True, text=True, env=environment)
        return result, mac / "dist"

    def test_only_a_finished_run_leaves_an_image_under_the_release_name(self) -> None:
        signed = ("-Sign", "--identity", "Stand-in")
        with self.subTest("finished"):
            result, dist = self.publish_with_stand_ins(*signed)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertEqual(sorted(path.name for path in dist.iterdir()),
                             ["Plantoir-macOS-PREVIOUS.dmg", "Plantoir-macOS.dmg"])
        with self.subTest("the image refused by Apple"):
            result, dist = self.publish_with_stand_ins(*signed, "refuse")
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("Notarization of Plantoir-macOS.dmg failed", result.stdout)
            self.assertIn("The release stopped", result.stderr)
            self.assertEqual(sorted(path.name for path in dist.iterdir()),
                             ["Plantoir-macOS-PREVIOUS.dmg", "Plantoir-macOS-REFUSED.dmg"])
        for signal in ("TERM", "HUP"):
            with self.subTest("ended while Apple was answering about the image", signal=signal):
                result, dist = self.publish_with_stand_ins(*signed, end_by=signal)
                self.assertNotEqual(result.returncode, 0)
                self.assertEqual(sorted(path.name for path in dist.iterdir()),
                                 ["Plantoir-macOS-PREVIOUS.dmg", "Plantoir-macOS-REFUSED.dmg"])
                self.assertIn("Do not release it", result.stderr)
        with self.subTest("the build failed"):
            result, dist = self.publish_with_stand_ins(*signed, build_works=False)
            self.assertNotEqual(result.returncode, 0)
            self.assertEqual([path.name for path in dist.iterdir()], ["Plantoir-macOS-PREVIOUS.dmg"])

    # MARK: publish.sh calls them, in order

    def test_publish_sh_runs_each_step_in_its_place(self) -> None:
        text = (MAC_APP / "publish.sh").read_text(encoding="utf-8")

        def at(needle: str) -> int:
            index = text.find(needle)
            self.assertNotEqual(index, -1, f"publish.sh never says {needle}")
            return index

        self.assertLess(at("./Vendor/fetch-sparkle.sh"), at("xcodegen generate"))
        self.assertLess(at("./Vendor/fetch-helpers.sh"), at("xcodegen generate"))
        sign_helpers = at('./release/sign-helpers.sh "${STAGE_APP}" "${IDENTITY}"')
        self.assertLess(at('"${LLAMA_SERVER}"'), sign_helpers)
        self.assertLess(sign_helpers, at("Signing Plantoir.app with entitlements"))
        # ULMO before the DMG is signed: converting drops the signature.
        self.assertLess(at("-format ULMO"), at('codesign --force --timestamp --sign "${IDENTITY}" "${DMG_PATH}"'))
        # The CALLS, not a mention in a comment.
        sign_updater = at('./release/sign-updater.sh "${STAGE_APP}" "${IDENTITY}"')
        check_signatures = at('./release/check-signatures.sh "${STAGE_APP}"')
        self.assertLess(at("xcodebuild -project"), at('./release/check-update-keys.sh "${STAGE_APP}"'))
        # The bytecode check reads the staged copy, before anything is signed.
        no_bytecode = at('./release/check-no-bytecode.sh "${STAGE_APP}"')
        self.assertLess(at('cp -a "${APP_SOURCE}" "${STAGE_APP}"'), no_bytecode)
        self.assertLess(no_bytecode, sign_updater)
        self.assertLess(sign_updater, at('-name "*.dylib"'))
        self.assertLess(sign_updater, at("Signing Plantoir.app with entitlements"))
        self.assertLess(at("Signing Plantoir.app with entitlements"), check_signatures)
        # The app is stapled after its last signature and before the image is
        # made from it; the image after it is signed, and looked inside last (#970).
        staple_app = at('./release/notarize-and-staple.sh "${STAGE_APP}"')
        sign_image = at('--sign "${IDENTITY}" "${DMG_PATH}"')
        staple_image = at('./release/notarize-and-staple.sh "${DMG_PATH}"')
        check_image = at('./release/check-stapled-image.sh "${DMG_PATH}"')
        self.assertLess(check_signatures, staple_app)
        self.assertLess(staple_app, at('cp -a "${STAGE_APP}" "${DMG_STAGE}/"'))
        self.assertLess(staple_app, at("hdiutil create"))
        self.assertLess(at("hdiutil convert"), sign_image)
        self.assertLess(sign_image, staple_image)
        self.assertLess(staple_image, check_image)
        for line in text.splitlines():
            if line.strip().startswith("codesign") and "--sign" in line:
                self.assertNotIn("--deep", line, "a signing line uses --deep")


if __name__ == "__main__":
    unittest.main(verbosity=2)

#!/usr/bin/env python3
"""Tests for the mac's update feed: building it at a cut, and checking it (#204).

macOS only by construction — hdiutil, codesign and Sparkle's own tools — which
is why it lives in website/ and not scripts/ (Windows' PythonToolchainTests
discovers only scripts/test_*.py). Run by the cut-release skill before a cut
and by hand after touching website/update_feed.py or website/update_feeds.py:

    python3 website/test_update_feed.py
    python3 website/test_update_feed.py MacUpdateWindowNotesTests -v   # the notes only: no hdiutil, no Sparkle

Every signature here is made with a THROWAWAY key generated in a temporary
folder (openssl ed25519 → its 32-byte seed), never the plantoir-macos key.
FAILS, naming fetch-sparkle.sh, when the Sparkle tools are absent.
"""

from __future__ import annotations

import base64
import plistlib
import shutil
import subprocess
import sys
import tempfile
import unittest
import xml.etree.ElementTree as ElementTree
from pathlib import Path

WEBSITE = Path(__file__).resolve().parent
sys.path.insert(0, str(WEBSITE))

import build  # noqa: E402
import update_feed  # noqa: E402
import update_feeds  # noqa: E402

OPENSSL = shutil.which("openssl") or "/usr/bin/openssl"


def make_key(folder: Path) -> tuple[Path, str]:
    """A throwaway ed25519 key: (private key file for --ed-key-file, public key)."""
    der = folder / "throwaway.der"
    subprocess.run([OPENSSL, "genpkey", "-algorithm", "ed25519", "-outform", "DER", "-out", str(der)],
                   check=True, capture_output=True)
    seed = der.read_bytes()[-32:]
    private = folder / "throwaway-private.txt"
    private.write_text(base64.b64encode(seed).decode())
    public_der = subprocess.run([OPENSSL, "pkey", "-inform", "DER", "-in", str(der), "-pubout", "-outform", "DER"],
                                check=True, capture_output=True).stdout
    return private, base64.b64encode(public_der[-32:]).decode()


def make_dmg(folder: Path, version: str, build_number: str, public_key: str, oldest_macos: str = "15.7.7") -> Path:
    """A DMG holding a tiny signed app shaped like Plantoir, the way publish.sh packs one.
    `oldest_macos` is the oldest macOS it opens on (#966: 15.7.7; 15.0 up to 1.9.3)."""
    stage = folder / f"stage-{build_number}"
    app = stage / "Plantoir.app"
    (app / "Contents" / "MacOS").mkdir(parents=True)
    shutil.copyfile("/usr/bin/true", app / "Contents" / "MacOS" / "Plantoir")
    (app / "Contents" / "MacOS" / "Plantoir").chmod(0o755)
    with open(app / "Contents" / "Info.plist", "wb") as handle:
        plistlib.dump({
            "CFBundleIdentifier": "ca.russellgordon.Plantoir",
            "CFBundleName": "Plantoir",
            "CFBundleExecutable": "Plantoir",
            "CFBundlePackageType": "APPL",
            "CFBundleShortVersionString": version,
            "CFBundleVersion": build_number,
            "LSMinimumSystemVersion": oldest_macos,
            "SUPublicEDKey": public_key,
            "SURequireSignedFeed": True,
            "SUVerifyUpdateBeforeExtraction": True,
        }, handle)
    subprocess.run(["codesign", "--force", "--sign", "-", str(app)], check=True, capture_output=True)
    (stage / "Applications").symlink_to("/Applications")
    dmg = folder / f"Plantoir-{build_number}.dmg"
    subprocess.run(["hdiutil", "create", "-fs", "APFS", "-volname", "Plantoir", "-srcfolder", str(stage),
                    "-ov", "-format", "UDZO", str(dmg)], check=True, capture_output=True)
    return dmg


class MacUpdateWindowNotesTests(unittest.TestCase):
    """What the Mac's update window shows from the approved notes. No DMG, no
    hdiutil and no Sparkle, so it runs on its own (the module docstring says how)."""

    def test_the_approved_notes_render_for_the_mac_window(self) -> None:
        """The cut-release skill's own notes shape (website/testdata/release-notes-template.md,
        kept in step with the skill below): headings, bullets, bold, code and links become
        HTML; the Downloads section, its checksum table, Windows-only lines and the
        one-platform sentence about Windows are not shown to a Mac (the slice-2 review's M1)."""
        template = (WEBSITE / "testdata" / "release-notes-template.md").read_text(encoding="utf-8")
        section = update_feed.notes_section("1.3.2", "3100", template, False)
        for gone in ("|", "**", "SHA-256", "Downloads", "Course Settings opens faster", "Windows:",
                     "(macOS)", "(Mac)", "(Windows)", "5708cc", "no changes", "stays at 1.3.1"):
            self.assertNotIn(gone, section, f"{gone!r} reached the update window")
        for kept in ("<p>Plantoir 1.3.2 is for the Mac. Plantoir 1.4.0 or later on the Mac will offer this update by itself.</p>",
                     "<h3>New</h3>", "<h3>Improved</h3>", "<h3>Fixed</h3>",
                     "<li>Plantoir finds its own new versions and asks before installing one.</li>",
                     '<a href="https://plantoir.app/support.html">the support page</a>',
                     "<code>brackets</code>"):
            self.assertIn(kept, section)
        skill = (WEBSITE.parent / ".claude" / "skills" / "cut-release" / "SKILL.md").read_text(encoding="utf-8")
        for shape in ("| File | Size | SHA-256 |", '"(Windows)" / "(Mac)"', "**New**, **Improved**, **Fixed**"):
            self.assertIn(shape, skill, f"The skill no longer writes {shape!r}; update the fixture and the renderer")

    def test_the_renderers_edge_cases(self) -> None:
        """An emptied heading is dropped, a quote is a quote, and backticks keep their stars."""
        notes = "**New**\n\n- Mac thing.\n\n**Fixed**\n\n- Only Windows. (Windows)\n\n> Update both Macs first.\n\n- Use `**star**` here."
        section = update_feed.notes_section("1.3.2", "3100", notes, False)
        self.assertIn("<h3>New</h3>", section)
        self.assertIn("<h3>Fixed</h3>", section, "Fixed still has the quote and the code line under it")
        only_windows = update_feed.notes_section("1.3.2", "3100", "**New**\n\n- Mac.\n\n**Fixed**\n\n- Windows. (Windows)", False)
        self.assertNotIn("<h3>Fixed</h3>", only_windows, "An emptied heading was shown")
        self.assertIn("<blockquote><p>Update both Macs first.</p></blockquote>", section)
        self.assertNotIn("&gt; Update", section)
        self.assertIn("<code>**star**</code>", section)
        self.assertNotIn("<code><strong>", section)

    def test_the_macs_own_label_is_dropped_however_it_is_spelled(self) -> None:
        """ "(Mac)" is what the notes have said since #841, "(macOS)" what they said
        before. Every line in this window is about the Mac, so neither is shown."""
        expected = {
            "- {label} A deploy you scheduled keeps the fault.": "<li>A deploy you scheduled keeps the fault.</li>",
            "- Previews open sooner. {label}": "<li>Previews open sooner.</li>",
            "- {label} **Before you update**, close it.": "<li><strong>Before you update</strong>, close it.</li>",
            "{label} Update soon.": "<p>Update soon.</p>",
        }
        for label in ("(Mac)", "(macOS)"):
            for line, shown in expected.items():
                with self.subTest(label=label, line=line):
                    section = update_feed.notes_section("2.0.0", "9000", line.format(label=label), False)
                    self.assertIn(shown, section)

    def test_notes_are_text_never_markup(self) -> None:
        section = update_feed.notes_section("1.3.2", "3100", "- <script>alert(1)</script>", False)
        self.assertNotIn("<script>", section)
        self.assertIn("&lt;script&gt;", section)

    def test_the_windows_sentence_goes_wherever_it_sits(self) -> None:
        """The skill's "Windows: no changes" sentence is taken out of the Mac's notes whether it
        is a line of its own or a sentence inside the first paragraph, plain or bold (#658).
        The first four inputs are real: 1.8.7, 1.8.6, 1.7.2 and 1.4.4 as they were approved.
        The last two mention Windows without being that sentence, and must survive."""
        cases = [
            ("Plantoir 1.8.7 is for the Mac. **Windows: no changes** — the Windows download stays at 1.8.6 "
             "on plantoir.app until it catches up. Plantoir 1.4.0 or later on the Mac will offer this update "
             "by itself. The fixes to your class websites reach each site the next time you deploy it.",
             "Plantoir 1.8.7 is for the Mac. Plantoir 1.4.0 or later on the Mac will offer this update by itself. "
             "The fixes to your class websites reach each site the next time you deploy it."),
            ("Plantoir 1.8.6 is for the Mac. **Windows: no changes** — the Windows download stays at 1.8.5 "
             "on plantoir.app until it catches up.",
             "Plantoir 1.8.6 is for the Mac."),
            ("Plantoir 1.7.2 is for the Mac. Windows: no changes — the Windows download stays at 1.7.1, and "
             "Windows gets these in a later release. Plantoir 1.4.0 or later on the Mac will offer this update "
             "by itself.",
             "Plantoir 1.7.2 is for the Mac. Plantoir 1.4.0 or later on the Mac will offer this update by itself."),
            ("Plantoir 1.4.4 is for the Mac. Windows: no changes in this release; the Windows download stays "
             "at 1.4.3. Plantoir 1.4.0 or later on a Mac will offer this update by itself.",
             "Plantoir 1.4.4 is for the Mac. Plantoir 1.4.0 or later on a Mac will offer this update by itself."),
            ("Windows: no changes in this release — the Windows download is still 1.3.1.", None),
            ("**Windows: no changes.** The Mac gets two fixes.", "The Mac gets two fixes."),
            ("- On Windows: the window opens faster.", "- On Windows: the window opens faster."),
            ("Plantoir 1.8.7 is for the Mac and for Windows.", "Plantoir 1.8.7 is for the Mac and for Windows."),
        ]
        for given, expected in cases:
            with self.subTest(given=given[:40]):
                kept = update_feed.notes_for_the_mac(given)
                if expected is None:
                    self.assertEqual(kept, [], "The whole line is the sentence, so nothing is left")
                else:
                    self.assertEqual(kept, [expected])


def images_attached_under(folder: Path) -> list:
    """(image path, whole-disk device) for every image file under ``folder``
    that the Mac still has attached (#872). Read from ``hdiutil info``
    directly, so it does not lean on the code under test."""
    result = subprocess.run(["hdiutil", "info", "-plist"], capture_output=True, check=True)
    root = str(Path(folder).resolve()) + "/"
    found: list = []
    for entry in plistlib.loads(result.stdout).get("images", []):
        path = str(Path(entry.get("image-path", "")).resolve())
        if not path.startswith(root):
            continue
        devices: list = []
        for entity in entry.get("system-entities", []):
            devices.append(entity.get("dev-entry", ""))
        devices.sort(key=len)
        found.append((path, devices[0] if devices else ""))
    return found


def let_go_of(image: Path) -> None:
    """Detach every attachment of this one image file, forced."""
    for path, device in images_attached_under(image.parent):
        if Path(path).name == image.name:
            subprocess.run(["hdiutil", "detach", device, "-force"], capture_output=True)


def leave_attached(image: Path, mount: Path) -> None:
    """Attach an image and leave it, as a run that stopped half way does. On a
    busy Mac hdiutil can fail and still leave the image attached (#1186), so
    a failed try is let go of before the next, and hdiutil's own words are
    said when none works."""
    said: list = []
    for _ in range(3):
        result = subprocess.run(["hdiutil", "attach", "-readonly", "-nobrowse", "-mountpoint", str(mount),
                                 str(image)], capture_output=True, text=True)
        if result.returncode == 0:
            return
        said.append(update_feed._said(result))
        let_go_of(image)
    raise AssertionError(f"the test could not attach {image.name}: {'; '.join(said)}")


class UpdateFeedTests(unittest.TestCase):

    @classmethod
    def setUpClass(cls) -> None:
        for name in ("generate_appcast", "sign_update"):
            if not (update_feed.SPARKLE_BIN / name).is_file():
                raise AssertionError(f"{update_feed.SPARKLE_BIN / name} is missing — run "
                                     f"mac-app/Vendor/fetch-sparkle.sh (these tests fail rather than skip).")
        # generate_appcast caches what it unpacks here; tidied afterwards only
        # when these tests made it, so a cache someone else had is left alone.
        cls.cache = Path.home() / "Library" / "Caches" / "Sparkle_generate_appcast"
        cls.cache_existed = cls.cache.exists()
        cls.folder = Path(tempfile.mkdtemp(prefix="plantoir-feed-test-"))
        cls.key, cls.public = make_key(cls.folder)
        cls.dmg_one = make_dmg(cls.folder, "1.3.2", "3100", cls.public, oldest_macos="15.0")
        cls.dmg_two = make_dmg(cls.folder, "1.3.3", "3150", cls.public)
        cls.dmg_three = make_dmg(cls.folder, "1.3.4", "3200", cls.public)
        cls.dmg_four = make_dmg(cls.folder, "1.3.5", "3250", cls.public)

    @classmethod
    def tearDownClass(cls) -> None:
        # #872: nothing this run attached may outlive it, a failed test
        # included. An image left attached makes every later attach of the
        # same file fail with "Resource busy", and stays on the Mac.
        for path, device in images_attached_under(cls.folder):
            print(f"Detaching {Path(path).name}, left attached by this run ({device}).", file=sys.stderr)
            subprocess.run(["hdiutil", "detach", device, "-force"], capture_output=True)
        shutil.rmtree(cls.folder, ignore_errors=True)
        if not cls.cache_existed:
            shutil.rmtree(cls.cache, ignore_errors=True)

    def setUp(self) -> None:
        self.updates = Path(tempfile.mkdtemp(prefix="updates-", dir=self.folder))

    def test_a_volume_held_open_is_still_detached(self) -> None:
        # #872, the must-fail: something else reading the mounted volume (a
        # file held open in it, as another process can) makes a plain
        # detach fail with "Resource busy". Before #872 that failure was
        # ignored and the image stayed attached.
        held: list = []
        real_load = update_feed.plistlib.load

        def load_and_hold(handle, *arguments, **keywords):
            # plistlib is one module for everybody, so only the app's own
            # Info.plist, read from the mounted volume, is held open.
            name = getattr(handle, "name", "")
            if isinstance(name, str) and name.endswith("Info.plist"):
                held.append(open(name, "rb"))
            return real_load(handle, *arguments, **keywords)

        update_feed.plistlib.load = load_and_hold
        try:
            version, build_number = update_feed.read_dmg_version(self.dmg_three)
        finally:
            update_feed.plistlib.load = real_load
            for handle in held:
                handle.close()
        self.assertEqual((version, build_number), ("1.3.4", "3200"))
        self.assertNotIn(self.dmg_three.name, self.names_attached(), "the image stayed attached")

    def test_an_image_left_attached_is_let_go_of_before_attaching_it(self) -> None:
        # #872: a run that stopped half way can leave an image attached, and
        # hdiutil refuses a second attach of it ("Resource busy").
        mount = Path(tempfile.mkdtemp(prefix="left-", dir=self.folder))
        leave_attached(self.dmg_four, mount)
        self.assertEqual(update_feed.read_dmg_version(self.dmg_four), ("1.3.5", "3250"))
        self.assertNotIn(self.dmg_four.name, self.names_attached())

    def names_attached(self) -> list:
        """The names of this run's images that are attached now."""
        names: list = []
        for path, device in images_attached_under(self.folder):
            names.append(Path(path).name)
        return names

    def with_hdiutil(self, stand_in) -> None:
        """Every hdiutil call of the code under test goes through `stand_in`,
        which is given the real one, until this test ends."""
        real = update_feed._hdiutil
        update_feed._hdiutil = lambda arguments: stand_in(real, arguments)
        self.addCleanup(setattr, update_feed, "_hdiutil", real)

    def test_a_detach_that_only_unmounted_the_volume_is_finished(self) -> None:
        # #1186: on a busy Mac a failed detach can have unmounted the volume
        # and left the disk attached. Its mount point is then gone, so every
        # later try by mount point says "No such file or directory".
        # `diskutil unmount` leaves exactly that state.
        self.addCleanup(let_go_of, self.dmg_three)
        failed: list = []

        def half_a_detach(real, arguments):
            if arguments[0] == "detach" and not failed:
                failed.append(arguments[1])
                subprocess.run(["diskutil", "unmount", arguments[1]], check=True, capture_output=True)
                return subprocess.CompletedProcess(arguments, 1, "", "hdiutil: detach failed")
            return real(arguments)

        self.with_hdiutil(half_a_detach)
        self.assertEqual(update_feed.read_dmg_version(self.dmg_three), ("1.3.4", "3200"))
        self.assertEqual(len(failed), 1)
        self.assertNotIn(self.dmg_three.name, self.names_attached(), "the disk stayed attached")

    def test_a_detach_that_worked_and_said_it_failed_is_done(self) -> None:
        # #1186: nothing is attached any more, so there is nothing to refuse.
        self.addCleanup(let_go_of, self.dmg_three)

        def detached_but_failed(real, arguments):
            result = real(arguments)
            if arguments[0] == "detach":
                return subprocess.CompletedProcess(arguments, 1, "", "hdiutil: detach failed")
            return result

        self.with_hdiutil(detached_but_failed)
        self.assertEqual(update_feed.read_dmg_version(self.dmg_three), ("1.3.4", "3200"))
        self.assertNotIn(self.dmg_three.name, self.names_attached())

    def test_a_disk_that_cannot_be_detached_is_still_refused(self) -> None:
        # #872 stands: an image left attached is an error with hdiutil's own
        # words, and so is one that cannot be looked up.
        self.addCleanup(let_go_of, self.dmg_three)
        self.with_hdiutil(lambda real, arguments: subprocess.CompletedProcess(arguments, 1, "", "hdiutil: busy")
                          if arguments[0] == "detach" else real(arguments))
        for cannot_be_read in (False, True):
            with self.subTest(cannot_be_read=cannot_be_read):
                let_go_of(self.dmg_three)
                if cannot_be_read:
                    real_look = update_feed.attached_devices
                    looks: list = []

                    def look(image):
                        # The look before the attach is answered; the ones
                        # after a failed detach are not.
                        looks.append(image)
                        return real_look(image) if len(looks) == 1 else None

                    update_feed.attached_devices = look
                    self.addCleanup(setattr, update_feed, "attached_devices", real_look)
                with self.assertRaises(update_feed.Refusal) as caught:
                    update_feed.read_dmg_version(self.dmg_three)
                self.assertIn("hdiutil could not detach ", str(caught.exception))
                self.assertIn("hdiutil: busy", str(caught.exception))

    def test_a_failed_attach_says_what_hdiutil_said(self) -> None:
        # #872: the reason used to be thrown away (capture_output, check=True).
        not_an_image = self.updates / "Plantoir-0.dmg"
        not_an_image.write_bytes(b"not a disk image")
        with self.assertRaises(update_feed.Refusal) as caught:
            update_feed.read_dmg_version(not_an_image)
        self.assertIn("hdiutil could not attach Plantoir-0.dmg: ", str(caught.exception))
        self.assertNotIn("nothing printed", str(caught.exception))

    def earlier(self, item: dict, folder: Path) -> Path:
        """An earlier release's DMG, handed over rather than downloaded."""
        self.fetched.append(item["build"])
        return {"3100": self.dmg_one, "3150": self.dmg_two, "3200": self.dmg_three,
                "3250": self.dmg_four}[item["build"]]

    def cut(self, version: str, dmg: Path, notes: str, required: bool = False) -> Path:
        self.fetched = []
        return update_feed.build_feed(version, dmg, notes, required, self.updates, ed_key_file=self.key,
                                      earlier_dmg=self.earlier)

    def verifies(self, feed: Path) -> bool:
        result = subprocess.run([str(update_feed.SPARKLE_BIN / "sign_update"), "--verify",
                                 "--ed-key-file", str(self.key), str(feed)], capture_output=True)
        return result.returncode == 0

    # MARK: building

    def test_a_first_cut_is_signed_and_points_at_its_own_release(self) -> None:
        feed = self.cut("1.3.2", self.dmg_one, "- Something new.")
        self.assertTrue(self.verifies(feed))
        newest = update_feeds.newest_item(feed)
        self.assertEqual(newest["build"], "3100")
        self.assertEqual(newest["url"], update_feeds.RELEASE_DOWNLOADS + "v1.3.2/Plantoir-macOS.dmg")
        self.assertEqual(newest["length"], str(self.dmg_one.stat().st_size))
        self.assertEqual(update_feeds.problems_with(feed), [])
        self.assertNotIn(b"criticalUpdate", feed.read_bytes())

    def test_one_changed_byte_breaks_the_signature(self) -> None:
        feed = self.cut("1.3.2", self.dmg_one, "- Something new.")
        data = feed.read_bytes().replace(b"Something new", b"Something neW", 1)
        tampered = self.updates / "tampered.xml"
        tampered.write_bytes(data)
        self.assertFalse(self.verifies(tampered))

    def test_a_second_cut_keeps_the_first_item_and_the_notes_are_cumulative(self) -> None:
        first = self.cut("1.3.2", self.dmg_one, "- First.").read_bytes()
        feed = self.cut("1.3.3", self.dmg_two, "- Second.")
        self.assertTrue(self.verifies(feed))
        builds = sorted(item["build"] for item in update_feeds.items_of(feed))
        self.assertEqual(builds, ["3100", "3150"])
        notes = (self.updates / "macos-notes.html").read_text(encoding="utf-8")
        self.assertLess(notes.index('data-sparkle-version="3150"'), notes.index('data-sparkle-version="3100"'))
        self.assertEqual(notes.count(update_feed.STYLE_LINE), 1)
        self.assertIn(b"3100", first)

    # MARK: deltas (#312)

    def test_a_second_cut_carries_a_delta_from_the_first_and_leaves_its_item_alone(self) -> None:
        first = self.cut("1.3.2", self.dmg_one, "- First.")
        self.assertEqual(self.fetched, [], "a first cut has nothing to make a delta from")
        first_item = update_feed.items_by_build(first)["3100"]
        feed = self.cut("1.3.3", self.dmg_two, "- Second.")
        self.assertEqual(self.fetched, ["3100"], "the delta source is the build in the feed")
        self.assertTrue(self.verifies(feed))
        self.assertEqual(update_feed.items_by_build(feed)["3100"], first_item, "the first release's item changed")
        deltas = update_feed.deltas_of(feed, "3150")
        self.assertEqual(len(deltas), 1, feed.read_text(encoding="utf-8"))
        self.assertEqual(deltas[0]["from"], "3100")
        name = deltas[0]["url"].rsplit("/", 1)[-1]
        self.assertEqual(deltas[0]["url"], update_feeds.RELEASE_DOWNLOADS + "v1.3.3/" + name)
        self.assertTrue(name.endswith(".delta"), name)
        written = self.dmg_two.parent / name
        self.assertTrue(written.is_file(), "the delta is not beside the DMG, to be uploaded")
        self.assertEqual(str(written.stat().st_size), deltas[0]["length"])
        self.assertEqual(update_feeds.problems_with(feed), [])
        written.unlink()

    def test_each_release_asks_for_the_macos_it_opens_on(self) -> None:
        """#966: a release that needs macOS 15.7.7 says so in its own item, so an older
        Mac is not offered an update it cannot open, and the releases before it keep 15.0."""
        self.cut("1.3.2", self.dmg_one, "- First.")
        feed = self.cut("1.3.3", self.dmg_two, "- Second.")
        namespace = "{" + update_feed.SPARKLE_NS + "}"
        asked: dict[str, str] = {}
        for item in ElementTree.parse(feed).getroot().iter("item"):
            asked[item.findtext(namespace + "version")] = item.findtext(namespace + "minimumSystemVersion")
        self.assertEqual(asked, {"3150": "15.7.7", "3100": "15.0"})

    def test_four_cuts_keep_every_item_unchanged(self) -> None:
        """generate_appcast keeps three versions by default and dropped the oldest from the
        fourth cut on (the implementation review's M1): every release stays in the feed."""
        items: dict[str, bytes] = {}
        feed = None
        for version, dmg in [("1.3.2", self.dmg_one), ("1.3.3", self.dmg_two),
                             ("1.3.4", self.dmg_three), ("1.3.5", self.dmg_four)]:
            feed = self.cut(version, dmg, f"- {version}.")
            now = update_feed.items_by_build(feed)
            for build, item in items.items():
                self.assertIn(build, now, f"cutting {version} dropped build {build}")
                self.assertEqual(now[build], item, f"cutting {version} changed build {build}")
            items = now
            for delta in update_feed.deltas_of(feed, max(now)):
                (dmg.parent / delta["url"].rsplit("/", 1)[-1]).unlink(missing_ok=True)
        self.assertEqual(sorted(items), ["3100", "3150", "3200", "3250"])
        self.assertEqual(sorted(delta["from"] for delta in update_feed.deltas_of(feed, "3250")),
                         ["3100", "3150", "3200"])
        self.assertTrue(self.verifies(feed))

    def test_a_delta_that_is_not_under_its_own_release_is_refused_by_the_check(self) -> None:
        self.cut("1.3.2", self.dmg_one, "- First.")
        feed = self.cut("1.3.3", self.dmg_two, "- Second.")
        for delta in update_feed.deltas_of(feed, "3150"):
            (self.dmg_two.parent / delta["url"].rsplit("/", 1)[-1]).unlink(missing_ok=True)
        moved = self.updates / "check-delta" / "macos.xml"
        moved.parent.mkdir()
        data = feed.read_bytes()
        index = data.index(b".delta")
        start = data.rindex(b'url="', 0, index)
        moved.write_bytes(data[:start] + data[start:index].replace(b"/v1.3.3/", b"/v1.3.2/") + data[index:])
        self.assertTrue(any("delta" in problem for problem in update_feeds.problems_with(moved)),
                        update_feeds.problems_with(moved))

    def test_a_required_warning_makes_the_release_critical_and_keeps_it_critical_below_it(self) -> None:
        feed = self.cut("1.3.2", self.dmg_one, "- Update both Macs first.", required=True)
        self.assertIn(b"criticalUpdate", feed.read_bytes())
        self.assertIn('data-sparkle-version="3100" data-required-warning',
                      (self.updates / "macos-notes.html").read_text(encoding="utf-8"))
        feed = self.cut("1.3.3", self.dmg_two, "- Ordinary.")
        self.assertIn(b'sparkle:criticalUpdate sparkle:version="3100"', feed.read_bytes())

    def test_a_dmg_of_another_version_is_refused(self) -> None:
        with self.assertRaises(update_feed.Refusal):
            self.cut("1.3.3", self.dmg_one, "- Wrong bundle.")
        self.assertFalse((self.updates / "macos.xml").exists())

    def test_a_rehearsal_never_touches_the_real_feed(self) -> None:
        real = self.cut("1.3.2", self.dmg_one, "- Real.")
        before = real.read_bytes()
        notes_before = (self.updates / "macos-notes.html").read_bytes()
        rehearsal = self.updates / "rehearsal-204" / "macos.xml"
        written = update_feed.build_feed(
            "1.3.3", self.dmg_two, "- Rehearsal.", False, self.updates, ed_key_file=self.key,
            rehearsal=rehearsal,
            download_prefix="https://github.com/russellgordon/plantoir/releases/download/v1.3.3-rehearsal-204/")
        self.assertEqual(written, rehearsal)
        self.assertTrue(self.verifies(rehearsal))
        self.assertTrue(update_feeds.newest_item(rehearsal)["url"].endswith("/Plantoir-macOS-REHEARSAL.dmg"))
        self.assertEqual(real.read_bytes(), before)
        self.assertEqual((self.updates / "macos-notes.html").read_bytes(), notes_before)
        with self.assertRaises(update_feed.Refusal):
            update_feed.build_feed("1.3.3", self.dmg_two, "- x", False, self.updates, ed_key_file=self.key,
                                   rehearsal=self.updates / "macos.xml", download_prefix="https://x/")

    # MARK: checking (website/update_feeds.py, run by build.py)

    def test_the_check_refuses_the_other_platforms_download_and_a_wrong_release(self) -> None:
        feed = self.cut("1.3.2", self.dmg_one, "- Something.")
        data = feed.read_bytes()
        wrong_platform = self.updates / "check-a" / "macos.xml"
        wrong_platform.parent.mkdir()
        wrong_platform.write_bytes(data.replace(b"Plantoir-macOS.dmg", b"PlantoirSetup.exe"))
        self.assertTrue(any("PlantoirSetup.exe" in problem for problem in update_feeds.problems_with(wrong_platform)))
        wrong_release = self.updates / "check-b" / "macos.xml"
        wrong_release.parent.mkdir()
        wrong_release.write_bytes(data.replace(b"/v1.3.2/", b"/v1.3.1/"))
        self.assertTrue(update_feeds.problems_with(wrong_release))

    def test_the_check_refuses_an_unsigned_or_reserialised_feed(self) -> None:
        feed = self.cut("1.3.2", self.dmg_one, "- Something.")
        data = feed.read_bytes()
        unsigned = self.updates / "check-c" / "macos.xml"
        unsigned.parent.mkdir()
        unsigned.write_bytes(data[:data.index(b"<!-- sparkle-signatures:")])
        self.assertTrue(any("signature" in problem for problem in update_feeds.problems_with(unsigned)))
        import xml.etree.ElementTree as ElementTree
        reserialised = self.updates / "check-d" / "macos.xml"
        reserialised.parent.mkdir()
        reserialised.write_bytes(ElementTree.tostring(ElementTree.fromstring(data)))
        self.assertTrue(update_feeds.problems_with(reserialised), "A re-serialised feed passed the check")
        self.assertFalse(self.verifies(reserialised))

    def test_the_site_copies_the_feed_byte_for_byte(self) -> None:
        feed = self.cut("1.3.2", self.dmg_one, "- Something.")
        destination = self.updates / "site-updates"
        copied = update_feeds.copy_feeds(self.updates, destination)
        self.assertIn(destination / "macos.xml", copied)
        self.assertNotIn(destination / "macos-notes.html", copied, "The notes are not served")
        self.assertEqual((destination / "macos.xml").read_bytes(), feed.read_bytes())

    def test_deploy_refuses_a_feed_for_another_version(self) -> None:
        # #861: the feed is held to the release site.json says the mac
        # shipped in, not to MARKETING_VERSION, which names the release
        # being built and runs ahead of the feed between cuts.
        feed = self.cut("1.3.2", self.dmg_one, "- Something.")
        project = self.updates / "project.yml"
        project.write_text('        MARKETING_VERSION: "1.3.2"\n')
        shipped_here = {"version": "1.3.2", "downloads": [{"platform": "macOS"}]}
        self.assertIsNone(build.feed_version_refusal(feed, project, shipped_here))
        # The site's version line moved for a mac cut whose feed was not rebuilt.
        not_rebuilt = {"version": "1.3.3", "downloads": [{"platform": "macOS"}]}
        self.assertIn("shipped in 1.3.3", build.feed_version_refusal(feed, project, not_rebuilt))
        self.assertIsNone(build.feed_version_refusal(self.updates / "absent.xml", project, not_rebuilt))

    def test_deploy_accepts_a_number_raised_for_the_release_being_built(self) -> None:
        # #861: between cuts, and after a cut that attaches no DMG, the
        # number in project.yml is ahead of the feed. That is the design.
        feed = self.cut("1.3.2", self.dmg_one, "- Something.")
        project = self.updates / "project.yml"
        project.write_text('        MARKETING_VERSION: "2.0.0"\n')
        between_cuts = {"version": "1.3.2", "downloads": [{"platform": "macOS"}]}
        self.assertIsNone(build.feed_version_refusal(feed, project, between_cuts))
        windows_only_cut = {"version": "1.3.3", "downloads": [{"platform": "macOS", "pinned": "1.3.2"}]}
        self.assertIsNone(build.feed_version_refusal(feed, project, windows_only_cut))
        # A number moved BELOW the feed is still refused.
        project.write_text('        MARKETING_VERSION: "1.3.1"\n')
        self.assertIn("which is older", build.feed_version_refusal(feed, project, between_cuts))

    def test_a_number_ahead_of_the_released_one_does_not_stop_a_deploy(self) -> None:
        # #861, the behaviour that changed: the committed feed and site, with
        # MARKETING_VERSION one major release ahead of what the feed offers,
        # as it is on `dev` between cuts. Before #861 this was refused.
        committed = build.WEBSITE / "updates" / "macos.xml"
        released = update_feeds.newest_version(committed)
        ahead = f"{int(released.split('.')[0]) + 1}.0.0"
        project = self.updates / "project.yml"
        project.write_text(f'        MARKETING_VERSION: "{ahead}"\n')
        self.assertIsNone(build.feed_version_refusal(committed, project))

    def test_the_committed_feed_agrees_with_the_committed_site(self) -> None:
        site = build.read_json(build.WEBSITE / "site.json")
        self.assertIsNone(build.feed_version_refusal(build.WEBSITE / "updates" / "macos.xml",
                                                     build.REPO / "mac-app" / "project.yml", site))

    def test_the_live_check_catches_a_changed_feed_and_a_missing_download(self) -> None:
        feed = self.cut("1.3.2", self.dmg_one, "- Something.")
        good = feed.read_bytes()
        size = str(self.dmg_one.stat().st_size)

        def site(feed_bytes: bytes, download_status: int):
            def fetch(url: str, method: str):
                if url.endswith("/updates/macos.xml"):
                    return 200, {}, feed_bytes
                return download_status, {"Content-Length": size}, b""
            return fetch

        self.assertEqual(update_feeds.verify_live("https://plantoir.app", feed, site(good, 200)), "match")
        self.assertEqual(update_feeds.verify_live("https://plantoir.app", feed, site(good + b" ", 200)), "mismatch")
        self.assertEqual(update_feeds.verify_live("https://plantoir.app", feed, site(good, 404)), "mismatch")

    def test_the_live_check_catches_a_delta_that_was_not_uploaded(self) -> None:
        self.cut("1.3.2", self.dmg_one, "- First.")
        feed = self.cut("1.3.3", self.dmg_two, "- Second.")
        for delta in update_feed.deltas_of(feed, "3150"):
            (self.dmg_two.parent / delta["url"].rsplit("/", 1)[-1]).unlink(missing_ok=True)
        good = feed.read_bytes()
        size = str(self.dmg_two.stat().st_size)

        def site(delta_status: int):
            def fetch(url: str, method: str):
                if url.endswith("/updates/macos.xml"):
                    return 200, {}, good
                if url.endswith(".delta"):
                    return delta_status, {}, b""
                return 200, {"Content-Length": size}, b""
            return fetch

        self.assertEqual(update_feeds.verify_live("https://plantoir.app", feed, site(200)), "match")
        self.assertEqual(update_feeds.verify_live("https://plantoir.app", feed, site(404)), "mismatch")


if __name__ == "__main__":
    unittest.main(verbosity=2)

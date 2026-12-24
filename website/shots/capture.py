#!/usr/bin/env python3
"""Take every screenshot plantoir.app uses, without anyone touching a mouse.

Run it from the top of the repository::

    python3 website/shots/capture.py            # everything
    python3 website/shots/capture.py --app      # just the app windows
    python3 website/shots/capture.py --sites    # just the class websites

    # The v1.4.0 scenes, in the kept marketing folder (~/Plantoir Marketing):
    python3 website/shots/capture.py --provision          # make or reuse the folder
    python3 website/shots/capture.py --scenes             # all eleven scenes
    python3 website/shots/capture.py --only reference     # one scene (or several, a,b)
    python3 website/shots/capture.py --dry-run            # prove every scene can be set up

    # What printing does (v1.7.0): a printable maths page and its handout,
    # from a preview in a folder of its own (~/Plantoir Print, made when absent):
    python3 website/shots/capture.py --print-set

    # The Code page (#562): runnable Python and Swift blocks after Run, and a
    # quiz just checked, from previews of the kept marketing folder:
    python3 website/shots/capture.py --code

    # The Visualizations page's GeoGebra figure (#578): MPM2D's slope-angle
    # page with its sketch opened, from a preview in --print-folder, which
    # this one REQUIRES (a folder made before the page was in the example
    # content is refused before anything is written into it):
    python3 website/shots/capture.py --geogebra --print-folder ~/some/new/folder

See website/README.md, "Regenerating every image", and scenes.py.

What it does, in order:

1. **Provisions a demo working folder** (``~/Desktop/Teaching`` by default,
   ``--provision-demo``) by driving the app's own new-course panel for ENG2D,
   MCV4U and SCH3U -- three subjects chosen so the class sites between them
   show prose, typeset mathematics and chemistry -- then gives it the state
   ``marketing/folders.json`` describes (``demo_folders.py``, #445). The
   courses are skipped when already there; every state step says "already
   there" on a second run. (Until v1.4.0 this step only wrote launchers and site
   markers and never ran the course-making test, although this docstring said
   it did; it runs it now.)
2. **Builds and publishes** each of those sections, so the address bar in a
   screenshot reads like a real class site rather than like localhost.
3. **Photographs the app** by running the marketing UI tests, once with the
   Mac in light appearance and once in dark.
4. **Photographs the class sites** in Safari, and on an iPhone in the
   Simulator, again in both appearances.
5. **Rebuilds the site** so the new images are in the pages.

Everything it borrows, it puts back: the Mac's appearance, the app's
remembered window size, the frontmost application, and any Safari window it
opened. It also holds off sleep while it runs, so a capture started at night
survives the displays going dark -- though the Mac itself must stay awake and
unlocked.
"""

from __future__ import annotations

import argparse
import json
import os
import shutil
import sqlite3
import subprocess
import sys
import time
from datetime import date
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

from appearance import Appearance          # noqa: E402
from images import (  # noqa: E402
    prepare,
    serve_as_captured,
    WIDEST_PHONE_PIXELS,
)
from composite import native_cascade, native_fan, native_side_by_side    # noqa: E402
from shadow import capture_active_window, problems_with_shadow, NATIVE_MARGINS  # noqa: E402
from corners import corner_problems, images_the_pages_show  # noqa: E402
from safari import SafariWindow, verify_appearance, verify_address_bar  # noqa: E402
import scenes as scene_book  # noqa: E402
import demo_folders  # noqa: E402

REPO = Path(__file__).resolve().parent.parent.parent
WEBSITE = REPO / "website"
IMAGE_DIR = REPO / "site" / "img"
SCRATCH = Path(os.environ.get("TMPDIR", "/tmp")) / "plantoir-marketing-shots"

MAC_APP = REPO / "mac-app"

# A DerivedData folder of the run's own, when a worktree must not build into
# the shared ~/Library/Developer/Xcode/DerivedData (where Russell's Dock icon
# points). Unset, xcodebuild uses its default per-project folder, as before.
DERIVED_DATA = os.environ.get("PLANTOIR_DERIVED_DATA", "")


def derived_data_flags() -> list[str]:
    if DERIVED_DATA:
        return ["-derivedDataPath", DERIVED_DATA]
    return []
APP_BUNDLE_DEFAULTS_DOMAIN = "ca.russellgordon.Plantoir"

# The Debug build wears the "BETA" ribbon icon so Russell can tell it from the
# released app in his Dock (mac-app/project.yml). The screenshots are taken
# from a Debug build and the notification banner shows the app icon, so every
# build this script starts names the plain icon instead. The side effect is
# that the Dock's Debug bundle is ribbonless after a capture run until the
# next ordinary build. A notification-only run starts NO build (with
# --skip-preflight), so the banner scene reads the bundle's own icon name
# first — see bundle_icon_name() — rather than trusting which path built it.
PLAIN_APP_ICON = "ASSETCATALOG_COMPILER_APPICON_NAME=Plantoir"

# ~/Desktop/Teaching, not ~/Teaching: the plain ~/Teaching folder on this
# Mac now holds REAL courses (ADA1O, MCR3U), and a default pointing there
# would provision demo courses into a teacher's actual working folder.
DEFAULT_WORKSPACE = Path.home() / "Desktop" / "Teaching"

# The kept marketing folder the v1.4.0 scenes are taken in (marketing_folder.py).
MARKETING_FOLDER = Path.home() / "Plantoir Marketing"

# The courses the marketing shots are taken from, and the Netlify site each is
# published to: marketing/folders.json → demo.courses, the one place both
# demo folders are described (#445), read by the Windows capture and the UI
# tests too. The naming scheme is per-SECTION — <code>-s<n>-2026-gordon —
# matching the sites Russell redeployed on 2026-08-19; the browser and phone
# shots use each course's section 1. The authoritative record of a site's
# Netlify id is the KEPT working folder itself:
# courses/<CODE>/.netlify_sites/section<n>.json, never committed.
DEMO_COURSES = demo_folders.demo_courses()
# The course the app windows, the assistant and the progress shot are taken in.
FIRST_DEMO_COURSE = DEMO_COURSES[0]["code"]

# The simulator used for the phone shot, and the RocketSim helper that draws
# the device around it. "iPhone 17 Pro" because the plain iPhone 17 simulator
# no longer exists on this Mac (device lists change with Xcode updates), and
# simulator_udid() exits when the name matches nothing.
SIMULATOR_DEVICE = "iPhone 17 Pro"
ROCKETSIM = Path("/Applications/RocketSim.app/Contents/Helpers/rocketsim")

# Window frames the app remembers between launches. The UI tests override them
# for the duration of a capture; these are saved and put back afterwards so a
# capture run does not resize the windows somebody was working in.
REMEMBERED_FRAME_KEYS = [
    "NSWindow Frame SwiftUI.ModifiedContent<QuartzTeachers.WindowRootView, "
    "SwiftUI._FlexFrameLayout>-1-AppWindow-1",
    # The assistant keeps its own frame under its own key rather than an
    # autosave name — SwiftUI owns the autosave name for that window and
    # overwrites anything put there.
    # The first demo course's section 1, as MarketingScreenshotTests.swift
    # names it (`assistantFrameKey`), both from folders.json.
    f"AssistantWindowFrame-{DEMO_COURSES[0]['code']}-1",
]
ASSISTANT_FRAME_KEY = REMEMBERED_FRAME_KEYS[-1]

# Where the assistant window should sit for its portrait. Written into the
# app's own preference before the run and put back afterwards, because a
# launch argument does not reliably win against a value the app applies by
# hand after the window is shown.
ASSISTANT_FRAME = "{{500, 60}, {560, 760}}"

# The assistant photograph is of the "Shall I go ahead?" card — but that card
# only appears when plan mode is on, and plan mode follows a Settings toggle
# the developer's own Mac may have turned OFF. With it off the assistant
# CARRIES OUT the request instead: the capture then shows "1 page
# is now hidden.", and the demo course really has a page hidden in it afterwards. So
# the setting is staged on for the run and put back, exactly like the window
# frames. (The Windows capture harness has the same dependency if it ever
# photographs an approval card — its app keeps an equivalent setting.)
ASSISTANT_ASKS_KEY = "assistantAsksBeforeChanging"

# ---------- Running things ----------

def announce(message: str) -> None:
    print(f"\n▶︎ {message}", flush=True)


def run(command: list[str], **keywords) -> subprocess.CompletedProcess:
    print(f"   $ {' '.join(str(part) for part in command)}", flush=True)
    return subprocess.run(command, **keywords)


def stay_awake() -> subprocess.Popen:
    """Hold off sleep -- including display sleep, which is what triggers the
    screen lock that would otherwise break a capture running overnight."""
    return subprocess.Popen(["caffeinate", "-disu", "-w", str(os.getpid())])


# ---------- The app's remembered window sizes ----------

def read_defaults(key: str) -> str | None:
    result = subprocess.run(
        ["defaults", "read", APP_BUNDLE_DEFAULTS_DOMAIN, key],
        capture_output=True, text=True,
    )
    if result.returncode != 0:
        return None
    return result.stdout.rstrip("\n")


def write_defaults(key: str, value: str | None) -> None:
    if value is None:
        subprocess.run(
            ["defaults", "delete", APP_BUNDLE_DEFAULTS_DOMAIN, key],
            capture_output=True,
        )
        return
    # -string is not optional. A frame is written "{{500, 40}, {560, 940}}",
    # and to `defaults` those braces are old-style plist syntax: it tries to
    # parse the value as a DICTIONARY, fails with "Could not parse", writes
    # nothing, and exits without anybody noticing. The assistant window then
    # opened at its default size in every capture, which is why it kept coming
    # back too wide to hold the conversation.
    result = subprocess.run(
        ["defaults", "write", APP_BUNDLE_DEFAULTS_DOMAIN, key, "-string", value],
        capture_output=True, text=True,
    )
    if result.returncode != 0:
        print(f"   Could not set {key}: {result.stderr.strip()}", file=sys.stderr)


class RememberedWindowFrames:
    """Puts back whatever window sizes and settings the app had before the capture."""

    def __enter__(self) -> "RememberedWindowFrames":
        self.saved: dict[str, str | None] = {}
        for key in REMEMBERED_FRAME_KEYS + [ASSISTANT_ASKS_KEY]:
            self.saved[key] = read_defaults(key)
        return self

    def __exit__(self, exc_type, exc_value, traceback) -> bool:
        for key, value in self.saved.items():
            write_defaults(key, value)
        return False

    def stage_assistant_frame(self) -> None:
        """Put the assistant window where its portrait wants it, and check.

        The app applies this frame by hand when the window appears, so a value
        that never landed shows up only as a badly proportioned screenshot half
        an hour later. Reading it back costs nothing.
        """
        write_defaults(ASSISTANT_FRAME_KEY, ASSISTANT_FRAME)
        written = read_defaults(ASSISTANT_FRAME_KEY)
        if written != ASSISTANT_FRAME:
            print(f"   The assistant window frame did not take: wanted {ASSISTANT_FRAME}, "
                  f"got {written!r}", file=sys.stderr)
        else:
            print(f"   Assistant window staged at {ASSISTANT_FRAME}")

        main_key = (
            "NSWindow Frame SwiftUI.ModifiedContent<QuartzTeachers.WindowRootView, "
            "SwiftUI._FlexFrameLayout>-1-AppWindow-1"
        )
        write_defaults(main_key, "40 60 1280 800 0 0 1512 982")

        # Plan mode on, whatever this Mac's own setting is, so the assistant
        # answers with the card the photograph is of. -bool, not -string: the
        # app reads it as a boolean.
        subprocess.run(
            ["defaults", "write", APP_BUNDLE_DEFAULTS_DOMAIN,
             ASSISTANT_ASKS_KEY, "-bool", "true"],
            capture_output=True,
        )
        print("   Plan mode staged on, so the assistant asks before changing anything.")


# ---------- The UI tests ----------

def run_ui_test(test_identifier: str, workspace: Path, label: str,
                allow_failure: bool = False) -> Path:
    """Run one marketing UI test and return its result bundle.

    With ``allow_failure`` the bundle is returned even when a test failed. The
    captures are independent of one another, and a run where the assistant was
    slow to start should still deliver the five shots that did work rather
    than throwing them away with the sixth.
    """
    bundle = SCRATCH / f"{label}.xcresult"
    if bundle.exists():
        shutil.rmtree(bundle)
    bundle.parent.mkdir(parents=True, exist_ok=True)

    environment = os.environ.copy()
    # xcodebuild does not hand its own environment to the test runner. A
    # variable named TEST_RUNNER_<NAME> arrives there as <NAME>, which is the
    # documented way in; the unprefixed one is set too, for a test run started
    # by hand from Xcode.
    environment["MARKETING_WORKSPACE"] = str(workspace)
    environment["TEST_RUNNER_MARKETING_WORKSPACE"] = str(workspace)
    # The spec the tests read their course codes and sections from, and the
    # school year a reference copy is filed under: READ from the folder's own
    # copy once it has one, the year before this one for a folder about to
    # be given one (#445, ruling 4).
    environment["MARKETING_FOLDERS_SPEC"] = str(demo_folders.SPEC_FILE)
    environment["TEST_RUNNER_MARKETING_FOLDERS_SPEC"] = str(demo_folders.SPEC_FILE)
    reference_year = str(demo_folders.reference_school_year(workspace, date.today()))
    environment["MARKETING_REFERENCE_YEAR"] = reference_year
    environment["TEST_RUNNER_MARKETING_REFERENCE_YEAR"] = reference_year

    # Several identifiers may arrive comma-separated, so a re-shoot of three
    # wrong captures costs one run rather than three preflights and six
    # appearance flips.
    only_flags: list[str] = []
    for identifier in test_identifier.split(","):
        only_flags.append("-only-testing:" + identifier)

    result = run(
        [
            "xcodebuild",
            "-project", str(MAC_APP / "Plantoir.xcodeproj"),
            "-scheme", "Plantoir",
            "-configuration", "Debug",
            *derived_data_flags(),
            PLAIN_APP_ICON,
            "test",
            *only_flags,
            "-resultBundlePath", str(bundle),
        ],
        cwd=MAC_APP,
        env=environment,
        capture_output=True,
        text=True,
    )
    if result.returncode != 0:
        failures = [line for line in result.stdout.splitlines() if " error: " in line]
        for line in failures[:10]:
            print(f"   ✗ {line.strip()}", file=sys.stderr)
        if not failures:
            print("\n".join(result.stdout.splitlines()[-30:]), file=sys.stderr)
        if not allow_failure:
            raise SystemExit(f"The UI test {test_identifier} failed.")
        print(f"   Some captures failed; keeping the ones that worked.", file=sys.stderr)
    return bundle


def export_attachments(bundle: Path, suffix: str, parts: set[str] | None = None,
                       staging: Path | None = None) -> list[str]:
    """Copy a result bundle's screenshots into site/img/<name>-<suffix>.png.

    A name in ``parts`` is a piece of a composite, not a picture a page shows,
    so it goes to the scratch parts folder instead; so does a name starting
    "demo-" (the demo folder's old window shots, kept only as parts). With
    ``staging``, EVERYTHING goes there, to be checked before it is promoted.
    """
    exported = SCRATCH / f"{bundle.stem}-attachments"
    if exported.exists():
        shutil.rmtree(exported)
    run(
        ["xcrun", "xcresulttool", "export", "attachments",
         "--path", str(bundle), "--output-path", str(exported)],
        capture_output=True, check=True,
    )

    manifest_path = exported / "manifest.json"
    if not manifest_path.exists():
        return []

    IMAGE_DIR.mkdir(parents=True, exist_ok=True)
    saved: list[str] = []
    with manifest_path.open(encoding="utf-8") as handle:
        manifest = json.load(handle)
    for entry in manifest:
        for attachment in entry.get("attachments", []):
            readable = attachment.get("suggestedHumanReadableName", "")
            shot_name = readable.split("_")[0]
            if not shot_name or not readable.endswith(".png"):
                continue
            source = exported / attachment["exportedFileName"]
            destination = IMAGE_DIR / f"{shot_name}-{suffix}.png"
            if (parts and shot_name in parts) or shot_name.startswith("demo-"):
                PARTS.mkdir(parents=True, exist_ok=True)
                destination = PARTS / f"{shot_name}-{suffix}.png"
            if staging is not None:
                staging.mkdir(parents=True, exist_ok=True)
                destination = staging / f"{shot_name}-{suffix}.png"
            shutil.copy2(source, destination)
            # No corner masking and no scaling: the attachment came from
            # `screencapture -x -l`, which hands back the real curve and the
            # window's natural shadow. See images.py and shadow.py (#434).
            if staging is None and destination.parent == IMAGE_DIR:
                serve_as_captured(destination)
            saved.append(destination.name)
    return saved


# ---------- Provisioning and publishing ----------

def app_bundle_resources() -> Path:
    """The Resources folder of the Debug build the UI tests run against.

    That is the build of THIS checkout's project, found by the WorkspacePath
    DerivedData records for it. It used to be whichever Plantoir-* folder
    sorted last, and on a Mac with several clones that was a two-day-old
    bundle from another one — launchers and a build recipe the app under
    test did not carry.
    """
    import plistlib
    if DERIVED_DATA:
        resources = Path(DERIVED_DATA) / "Build/Products/Debug/Plantoir.app/Contents/Resources"
        if resources.is_dir():
            return resources
        raise SystemExit(f"No built Plantoir.app in PLANTOIR_DERIVED_DATA ({DERIVED_DATA}).")
    project = (MAC_APP / "Plantoir.xcodeproj").resolve()
    for derived in sorted((Path.home() / "Library/Developer/Xcode/DerivedData").glob("Plantoir-*")):
        try:
            with (derived / "info.plist").open("rb") as handle:
                recorded = plistlib.load(handle).get("WorkspacePath", "")
        except (OSError, plistlib.InvalidFileException):
            continue
        if not recorded or Path(recorded).resolve() != project:
            continue
        resources = derived / "Build/Products/Debug/Plantoir.app/Contents/Resources"
        if resources.is_dir():
            return resources
    raise SystemExit(
        f"No built Plantoir.app found for {project}. Build it first:\n"
        "  cd mac-app && xcodebuild -project Plantoir.xcodeproj -scheme Plantoir "
        "-configuration Debug build"
    )


def _recipe_folders() -> list:
    """
    The toolchain recipe's folders, from the contract rather than a fourth copy.

    Raises rather than guessing: a wrong answer here stages a demo workspace
    whose Dockerfile COPYs a folder that is not present, which fails the build
    outright and cannot produce preview.sh's friendly "missing the build recipe"
    message, because the Dockerfile IS there.
    """
    import json
    for parent in Path(__file__).resolve().parents:
        candidate = parent / "contracts" / "toolchain.json"
        if candidate.is_file():
            data = json.loads(candidate.read_text(encoding="utf-8"))
            folders = data.get("recipeFolders", {}).get("folders")
            if folders:
                return list(folders)
            break
    raise RuntimeError(
        "Cannot read contracts/toolchain.json -> recipeFolders, which is the "
        "one home for the toolchain recipe's folder list."
    )


def mirror_toolchain(workspace: Path, resources: Path | None = None) -> None:
    """Put the app's build recipe into the demo folder's `.toolchain/`.

    The app does this itself whenever it touches a working folder — except
    under a UI test, where it deliberately leaves the folder alone so test
    fixtures can keep their stub launchers. The demo folder is a real folder
    being driven by a UI test, so it falls in the gap: without this, creating
    a course fails with "this folder is missing the recipe for its website
    builder" (worded "the toolchain's build recipe" until #382),
    and the test then waits half an hour for a course that will never appear.

    The FOLDER list is not held here: it is read from
    `contracts/toolchain.json` -> recipeFolders, the same data
    `WorkspaceModel.refreshToolchain` and Windows' `ToolchainMirror` are pinned
    against. This used to be a fourth hand-maintained copy, with a comment
    telling the next person to keep it in step, and it was the one that did
    not — a `.toolchain/` holding the new Dockerfile without the folder that
    Dockerfile COPYs is not stale, it is UNBUILDABLE.

    `resources` is where the recipe is copied from: the app bundle's
    Resources by default; the repository itself for the code figures (#562),
    which need no app — the bundle carries exactly these files.
    """
    if resources is None:
        resources = app_bundle_resources()
    toolchain = workspace / ".toolchain"
    toolchain.mkdir(parents=True, exist_ok=True)

    root_files = [
        "Dockerfile",
        "setup.sh", "preview.sh", "deploy.sh",
        "setup.bat", "preview.bat", "deploy.bat",
        "setup.ps1", "preview.ps1", "deploy.ps1",
    ]
    for name in root_files:
        source = resources / name
        if source.exists():
            shutil.copy2(source, toolchain / name)

    for folder in _recipe_folders():
        source = resources / folder
        if not source.exists():
            # Skipping is what made the ORIGINAL failure possible: the
            # Dockerfile is copied unconditionally above, so a recipe folder
            # missing here stages a workspace whose Dockerfile COPYs something
            # that is not there — an unbuildable folder, not a stale one, and
            # preview.sh cannot say so because the Dockerfile IS present.
            # app_bundle_resources() takes the NEWEST DerivedData bundle, so
            # this fires when the app was last built before the folder existed.
            raise RuntimeError(
                f"The app bundle has no '{folder}' folder, which "
                f"contracts/toolchain.json lists as part of the toolchain "
                f"recipe. Rebuild the mac app before capturing: staging a "
                f".toolchain/ without it produces a workspace that cannot "
                f"build at all."
            )
        subprocess.run(
            ["rsync", "-a", "--delete", f"{source}/", str(toolchain / folder) + "/"],
            check=True,
        )
    print(f"   Mirrored the build recipe into {toolchain}")


def workspace_has_course(workspace: Path, code: str) -> bool:
    return (workspace / "courses" / code / "course_config.json").exists()


def ensure_launchers(workspace: Path, resources: Path | None = None) -> None:
    """A brand-new folder needs the three launchers before anything else —
    and a `courses/` folder. The app reads a folder with launchers and no
    `courses/` as a problem ("There are no courses in this folder yet") and
    keeps the folder picker up, so the new-course button a provisioning test
    clicks is never shown; that is how the first marketing set-up failed.
    `resources` as for mirror_toolchain."""
    (workspace / "courses").mkdir(parents=True, exist_ok=True)
    if resources is None:
        resources = app_bundle_resources()
    for name in ["setup.sh", "preview.sh", "deploy.sh"]:
        destination = workspace / name
        source = resources / name
        if source.exists():
            shutil.copy2(source, destination)
            destination.chmod(0o755)


def provision(workspace: Path) -> None:
    """The demo folder (hero and class-site shots): launchers, the build
    recipe, the three courses THROUGH THE APP, then folders.json's demo state
    (demo_folders.py): each section's colour scheme, the teacher's last name,
    the live sites' markers, and every front page on the latest class dated on
    or before January 15 with every class after it unpublished — that last
    part asked of the app's own door (`Plantoir --mcp-stdio`), so the app
    repoints the front page itself.

    Idempotent: a course already there is not made again (the UI test skips
    it), and every step of the state says "already there" on a second run.
    """
    announce(f"Provisioning the demo courses in {workspace}")
    workspace.mkdir(parents=True, exist_ok=True)
    ensure_launchers(workspace)
    mirror_toolchain(workspace)

    missing: list[str] = []
    for course in DEMO_COURSES:
        if not workspace_has_course(workspace, course["code"]):
            missing.append(course["code"])
    if missing:
        print(f"   Making {', '.join(missing)} through the app's own new-course panel…")
        run_ui_test("QuartzTeachersUITests/DemoWorkspaceProvisioning/testCreateDemoCourses",
                    workspace, "provision-demo")
    else:
        print("   The demo courses are already there.")

    import marketing_folder
    report = marketing_folder.Report()
    app_binary = app_bundle_resources().parent / "MacOS" / "Plantoir"
    state = SCRATCH / "demo-state-dir"
    state.mkdir(parents=True, exist_ok=True)
    left = demo_folders.apply_demo_state(workspace, demo_folders.mac_server(app_binary, workspace, state), report)
    print(f"   {marketing_folder.summary(report)}")
    if left:
        raise SystemExit("The demo folder does not match marketing/folders.json:\n   - " + "\n   - ".join(left))


def build_section(workspace: Path, code: str) -> None:
    """Build a section's site, which is what publishing needs.

    ``--build-only`` writes the pages without then serving them, so this can
    wait for the command to finish rather than watching for files to appear.
    """
    built = workspace / "courses" / code / ".merged_output" / "section1" / "public" / "index.html"
    if built.exists():
        print(f"   {code} is already built.")
        return

    print(f"   Building {code} — the first one also builds the site builder…")
    result = subprocess.run(
        ["./preview.sh", code, "1", "--build-only"],
        cwd=workspace,
        stdin=subprocess.DEVNULL,
        capture_output=True,
        text=True,
        timeout=3600,
    )
    if result.returncode != 0 or not built.exists():
        print("\n".join(result.stdout.splitlines()[-30:]), file=sys.stderr)
        raise SystemExit(f"{code} did not build; nothing to deploy.")


def remember_teacher_name(workspace: Path) -> None:
    """Answer the one question a first publish asks about the teacher.

    Publishing asks for a last name once per working folder, to suggest a site
    name from it. Writing the answer straight into the profile it would save
    means the only thing left on the prompt queue is the site name — and a
    queue of answers that can slip by one is a queue that names a site after
    the wrong prompt. The name is folders.json's `teacherLastName`.
    """
    demo_folders.remember_teacher_name(workspace)


def publish_section(workspace: Path, code: str, site_name: str) -> None:
    print(f"   Deploying {code} to {site_name}.netlify.app…")
    answers = f"{site_name}\n\n\n\n"
    result = subprocess.run(
        ["./deploy.sh", code, "1"],
        cwd=workspace,
        input=answers,
        capture_output=True,
        text=True,
    )
    print("\n".join(result.stdout.splitlines()[-15:]))
    if result.returncode != 0:
        raise SystemExit(f"Deploying {code} failed.")


def publish_demo_sites(workspace: Path) -> None:
    announce("Building and deploying the demo class sites")
    mirror_toolchain(workspace)
    remember_teacher_name(workspace)
    for course in DEMO_COURSES:
        build_section(workspace, course["code"])
        publish_section(workspace, course["code"], course["site"])


# ---------- Capturing ----------

def clear_built_site(workspace: Path, code: str, section: int) -> None:
    """Throw away one section's built pages, so previewing it really builds.

    The progress capture needs a build that takes long enough to photograph.
    Quartz serves the PREVIOUS build the moment the container is up, so a
    section that has been previewed before comes back almost at once — the
    first two attempts at this photographed the finished site and filed it as
    progress. Deleting the output is what makes the picture honest.
    """
    built = workspace / "courses" / code / ".merged_output" / f"section{section}"
    if built.exists():
        shutil.rmtree(built)
        print(f"   Cleared the built pages for {code} section {section}, so its preview really builds.")


def kill_orphaned_model_servers() -> None:
    """Sweep up assistant model servers whose app has been killed.

    The app spawns the assistant's engine as a child process, and a UI test
    run ends by KILLING the app — so the engine outlives every capture that
    opened the assistant. Each orphan holds gigabytes of memory and a share
    of the GPU, and four of them once slowed the machine enough that
    keystroke synthesis timed out mid-test, which reads as a flaky test
    rather than as a loaded machine. Swept before and after the capture:
    at both moments no app instance is (or is about to stay) running, so
    every engine from the app bundle is an orphan by definition.
    """
    # Only engines from THIS checkout's build, and only orphans (parent 1).
    # The sweep used to `pkill -f Resources/llama/llama-server`, which on a
    # Mac where other sessions run UI tests from their own clones killed
    # THEIR engines too (2026-09-27: one from ~/plantoir-r mid-run).
    try:
        ours = str(app_bundle_resources() / "llama" / "llama-server")
    except SystemExit:
        return
    listing = subprocess.run(["ps", "-axo", "pid=,ppid=,command="], capture_output=True, text=True).stdout
    for line in listing.splitlines():
        parts = line.strip().split(None, 2)
        if len(parts) < 3:
            continue
        pid, ppid, command = parts
        if ppid == "1" and command.startswith(ours):
            subprocess.run(["kill", pid], capture_output=True)


class KeyboardNavigationOff:
    """Keyboard navigation off for the run, put back afterwards.

    With it on (System Settings › Keyboard › Keyboard navigation, the global
    `AppleKeyboardUIMode` 2), every sheet opens with a focus ring round its
    first control — the start-of-year plan's first list, in the 2026-09-27
    capture. Most teachers have it off, so the pictures should too. Passing
    `-AppleKeyboardUIMode 0` to the app under test was tried first and did
    not take: AppKit reads it from the global domain. So the global value is
    borrowed and restored exactly — including its absence (CLAUDE.md rule 9).
    """

    def __enter__(self) -> "KeyboardNavigationOff":
        read = subprocess.run(["defaults", "read", "-g", "AppleKeyboardUIMode"], capture_output=True, text=True)
        self.saved: str | None = read.stdout.strip() if read.returncode == 0 else None
        # A run ended by SIGTERM or SIGHUP (a closed terminal, a killed
        # shell) would skip __exit__: Python has no handler for either, so
        # turn both into SystemExit and the `with` unwinds as for Ctrl-C.
        import signal
        self.previous_handlers: dict = {}
        for number in (signal.SIGTERM, signal.SIGHUP):
            self.previous_handlers[number] = signal.signal(number, KeyboardNavigationOff.exit_on_signal)
        if self.saved not in (None, "0"):
            subprocess.run(["defaults", "write", "-g", "AppleKeyboardUIMode", "-int", "0"], capture_output=True)
            print(f"   Keyboard navigation off for the run (was {self.saved}; put back afterwards — if this run "
                  f"is killed hard, restore it with: defaults write -g AppleKeyboardUIMode -int {self.saved}).")
        return self

    @staticmethod
    def exit_on_signal(number, frame) -> None:
        raise SystemExit(128 + number)

    def __exit__(self, exc_type, exc_value, traceback) -> bool:
        import signal
        for number, handler in self.previous_handlers.items():
            signal.signal(number, handler)
        if self.saved is None:
            subprocess.run(["defaults", "delete", "-g", "AppleKeyboardUIMode"], capture_output=True)
        elif self.saved != "0":
            subprocess.run(["defaults", "write", "-g", "AppleKeyboardUIMode", "-int", self.saved], capture_output=True)
            print(f"   Keyboard navigation put back ({self.saved}).")
        return False


class BackupsSetAside:
    """Keep the teacher's course backups out of frame, without touching them.

    Backups accumulate whenever the assistant changes a section, and each
    adds a row to the sidebar's Backups group — so the same capture taken a
    week apart would differ by whatever work happened in between, and a
    backup named after a course once made every query for that course
    ambiguous mid-test ("Multiple matching elements found"). The `_backups`
    folder is renamed aside for the run and put back whole afterwards;
    nothing inside it is read, altered, or deleted.
    """

    def __init__(self, workspace: Path) -> None:
        self.backups: Path = workspace / "courses" / "_backups"
        self.aside: Path = workspace / "courses" / "_backups.set-aside-for-capture"

    def __enter__(self) -> "BackupsSetAside":
        if self.backups.exists() and not self.aside.exists():
            self.backups.rename(self.aside)
            print("   Set the course backups aside, so the sidebar photographs the same every run.")
        return self

    def __exit__(self, exc_type, exc_value, traceback) -> bool:
        if self.aside.exists():
            if self.backups.exists():
                # Something recreated _backups mid-run; fold the set-aside
                # contents back in rather than losing either side.
                for course_dir in self.aside.iterdir():
                    target = self.backups / course_dir.name
                    if target.exists():
                        for item in course_dir.iterdir():
                            shutil.move(str(item), str(target / item.name))
                        course_dir.rmdir()
                    else:
                        shutil.move(str(course_dir), str(target))
                self.aside.rmdir()
            else:
                self.aside.rename(self.backups)
            print("   Put the course backups back.")
        return False


def capture_app(workspace: Path, only: str | None = None) -> None:
    """Photograph the app, once per appearance.

    ``only`` names a single test to run — `test6Assistant`, say — so a shot
    that needs another attempt does not cost a re-run of the five that were
    already right.
    """
    announce("Photographing the app")
    kill_orphaned_model_servers()
    remember_teacher_name(workspace)
    target = "QuartzTeachersUITests/MarketingScreenshots"
    if only:
        target = ",".join(f"{target}/{name}" for name in only.split(","))
    with RememberedWindowFrames() as frames, BackupsSetAside(workspace):
        frames.stage_assistant_frame()
        for dark in (False, True):
            # Section 2 ONLY, and per appearance: the progress capture
            # previews section 2, and clearing its output is what makes a
            # real build happen — clearing it only once left the second
            # pass photographing the first pass's finished build as
            # "progress". Section 1 is deliberately NOT cleared: the
            # preview capture photographs the FINISHED site, which the
            # existing build shows identically and minutes sooner — a
            # fresh section 1 build per appearance was most of a run's
            # dead time. (The container is left running for the same
            # reason: a warm section 2 rebuild still holds the progress
            # view up for several seconds, and the 20 Hz poll in the test
            # needs only one of them.)
            clear_built_site(workspace, FIRST_DEMO_COURSE, 2)
            suffix = "dark" if dark else "light"
            print(f"   {suffix} appearance")
            with Appearance(dark=dark):
                time.sleep(2)
                bundle = run_ui_test(
                    target,
                    workspace,
                    f"app-{suffix}",
                    allow_failure=True,
                )
            saved = export_attachments(bundle, suffix)
            print(f"   saved {len(saved)} image(s): {', '.join(saved)}")
    kill_orphaned_model_servers()


def site_address(code: str) -> str:
    for course in DEMO_COURSES:
        if course["code"] == code:
            return f"https://{course['site']}.netlify.app"
    raise SystemExit(f"No demo site is configured for {code}.")


# Captures that exist only to be assembled into the two static figures. They
# are not referred to by any page, so they live outside site/img/.
PARTS = SCRATCH / "parts"


def capture_parts(suffix: str) -> None:
    """Photograph the three course home pages, for the two colour figures.

    In a plain window with no browser around it (`webwindow.swift`), not in
    Safari: those figures are about the SITES, and three toolbars read as
    three browsers. The window's own edge is the picture's edge, so its real
    corners are kept — never a Safari capture with the toolbar cut off and
    corners painted back on, which is what this used to be.
    """
    PARTS.mkdir(parents=True, exist_ok=True)
    helper = Path(__file__).resolve().parent / "webwindow.swift"
    for course in DEMO_COURSES:
        destination = PARTS / f"home-{course['code'].lower()}-{suffix}.png"
        result = subprocess.run(
            ["swift", str(helper), site_address(course["code"]) + "/", "1280", "860",
             str(destination), "3.5"],
            capture_output=True, text=True,
        )
        if result.returncode != 0 or not destination.exists():
            raise SystemExit(f"Could not photograph {course['code']}'s home page: {result.stderr.strip()}")
        verify_appearance(destination, suffix == "dark", course["code"])
        print(f"   part {destination.name}")


def capture_obsidian(workspace: Path, suffix: str) -> None:
    """Capture Obsidian showing the ENG2D course note."""
    PARTS.mkdir(parents=True, exist_ok=True)
    note_path = workspace / "courses" / FIRST_DEMO_COURSE / "section2" / "index.md"
    if not note_path.exists():
        note_path = workspace / FIRST_DEMO_COURSE / "section2" / "index.md"

    run(["open", f"obsidian://open?path={note_path}"], capture_output=True)
    time.sleep(2.5)

    script = """
    tell application "Obsidian" to activate
    delay 0.4
    tell application "System Events"
      tell process "Obsidian"
        set position of window 1 to {60, 60}
        set size of window 1 to {1280, 800}
      end tell
    end tell
    """
    subprocess.run(["osascript", "-e", script], capture_output=True)
    time.sleep(1.5)

    helper = Path(__file__).resolve().parent / "windowid.swift"
    # Bounds match the position and size set just above — so a second
    # Obsidian window somewhere else can never be the one photographed.
    result = subprocess.run(
        ["swift", str(helper), "Obsidian", "60", "60", "1280", "800"],
        capture_output=True, text=True,
    )
    if result.returncode != 0 or not result.stdout.strip():
        print("   Could not find Obsidian window to capture.", file=sys.stderr)
        return

    window_id = result.stdout.strip()
    destination = PARTS / f"obsidian-{suffix}.png"
    # Active when photographed, so its shadow is the active window's (#434).
    capture_active_window("Obsidian", window_id, destination)
    print(f"   part {destination.name}")

    subprocess.run(["osascript", "-e", 'tell application "iTerm" to activate'], capture_output=True)


def build_hero_figures() -> None:
    """Assemble the diagonal hero for light and dark: Obsidian at the back,
    Plantoir in the middle, Safari in front, each a whole capture with its
    natural shadow (#434).

    A source whose shadow margin is not an active window's is refused rather
    than placed: it was taken inactive (a smaller, lighter shadow), with -o,
    or cropped, and the three windows would not match.
    """
    announce("Assembling the hero figures")
    for suffix in ("light", "dark"):
        sources = [
            PARTS / f"obsidian-{suffix}.png",
            IMAGE_DIR / f"hero-plantoir-{suffix}.png",
            IMAGE_DIR / f"site-eng2d-{suffix}.png",
        ]
        missing = [path.name for path in sources if not path.exists()]
        if missing:
            print(f"   Missing hero part(s) for {suffix}: {', '.join(missing)}", file=sys.stderr)
            continue
        refused: list[str] = []
        for path in sources:
            refused.extend(problems_with_shadow(path))
        if refused:
            for problem in refused:
                print(f"   ✗ hero-{suffix} not built: {problem}", file=sys.stderr)
            continue
        dest = IMAGE_DIR / f"hero-{suffix}.png"
        native_cascade(sources, dest, stagger_ratio=0.20)
        for problem in problems_with_shadow(dest, expected_margins=None):
            print(f"   ✗ {problem}", file=sys.stderr)
        print(f"   saved {dest.name} (sources' margins {NATIVE_MARGINS})")


def build_static_figures() -> None:
    """Assemble the figures whose subject is composite or colour."""
    build_colour_figures()
    build_hero_figures()


def build_colour_figures() -> None:
    """The fanned colour schemes and the light/dark pair, from whole captures
    with their natural shadows, placed whole (#434)."""
    announce("Assembling the colour figures")
    fanned = [PARTS / f"home-{course['code'].lower()}-light.png" for course in DEMO_COURSES]
    missing = [path.name for path in fanned if not path.exists()]
    if missing:
        print(f"   Missing parts: {', '.join(missing)} — run --sites first.", file=sys.stderr)
    else:
        native_fan(fanned, IMAGE_DIR / "colour-schemes.png")
        print("   saved colour-schemes.png")
    # The same fan taken in Dark Mode, for a page in dark mode (shots.json
    # "dark": true). colour-schemes.png keeps its name as the light one.
    fanned_dark = [PARTS / f"home-{course['code'].lower()}-dark.png" for course in DEMO_COURSES]
    missing_dark = [path.name for path in fanned_dark if not path.exists()]
    if missing_dark:
        print(f"   Missing parts: {', '.join(missing_dark)} — run --colour-figures.", file=sys.stderr)
    elif any(problems_with_shadow(path) for path in fanned + fanned_dark if path.exists()):
        # The fan is judged on its edge only (its windows overlap), so its
        # parts are held to an active window's margin here instead.
        for path in fanned + fanned_dark:
            for problem in problems_with_shadow(path):
                print(f"   ✗ colour-schemes part: {problem}", file=sys.stderr)
    else:
        native_fan(fanned_dark, IMAGE_DIR / "colour-schemes-dark.png")
        print("   saved colour-schemes-dark.png")

    pair = [PARTS / "home-eng2d-light.png", PARTS / "home-eng2d-dark.png"]
    if all(path.exists() for path in pair):
        native_side_by_side(pair, IMAGE_DIR / "light-and-dark.png")
        print("   saved light-and-dark.png")
    else:
        print("   Missing the dark half of the light/dark pair.", file=sys.stderr)


def shows_any(picture: Path, words: list[str]) -> list[str]:
    """Which of `words` text recognition FINDS on the picture."""
    seen = scene_book.recognised_text(picture).replace(" ", "").lower()
    found: list[str] = []
    for word in words:
        if word.replace(" ", "").lower() in seen:
            found.append(word)
    return found


def refuse_a_missed_anchor(picture: Path, path: str, what: str) -> None:
    """Stop the run when a page photographed for an anchor (`…#diagrams`)
    does not show that heading near the top of the page column.

    v1.4.3 shipped site-sch3u and site-sch3u-chemistry both showing the
    page's "Backlinks" end instead of the chemistry and the flowchart their
    captions promise; every other check passed. The photograph itself is
    read, so nothing between the scroll and the shutter can move it unseen.
    """
    if "#" not in path:
        return
    from safari import anchor_heading_problem
    problem = anchor_heading_problem(picture, path.split("#", 1)[1])
    if problem is not None:
        raise SystemExit(f"{what}: {problem}. Nothing past this point was taken.")


def capture_search(window: "SafariWindow", shot: dict, suffix: str) -> None:
    """A class site with its search panel open and a query typed in.

    Quartz binds the search panel to Command-K, which avoids clicking a target
    whose position depends on the window size.
    """
    capture = shot["capture"]
    window.load(site_address(capture["course"]) + capture.get("path", "/"), settle_seconds=3.5)
    window.press("k", using="command down")
    window.press(capture.get("query", "thesis"))
    time.sleep(2.0)
    destination = IMAGE_DIR / f"{shot['id']}-{suffix}.png"
    window.capture(destination)
    verify_appearance(destination, suffix == "dark", shot["id"])
    verify_address_bar(destination, shot["id"])
    serve_as_captured(destination)
    print(f"   saved {destination.name}")


def browser_shots() -> list[dict]:
    """The shots taken in a browser, from the manifest the pages read.

    Each names the course and the page to open. Two of them open the course's
    own "What This Site Can Do" page rather than its front page, because that
    is where the typeset mathematics and the chemistry notation are — a course
    home page shows the shape of a site but not what it can carry.
    """
    return shots_of_kind("browser")


def search_shots() -> list[dict]:
    return shots_of_kind("browser-search")


def shots_of_kind(kind: str, scene: str | None = None) -> list[dict]:
    """The shots captured as `kind`, and only those of `scene` when one is
    named. A `preview-page` shot is a page of a local preview, and which
    preview depends on its scene: `print-set` photographs MPM2D in
    ~/Plantoir Print, `code` photographs ICS3U and ICS4U in the marketing
    folder (#562), `geogebra` MPM2D's slope-angle page in a folder of its
    own (#578). Taking every preview-page shot against the print preview
    would ask MPM2D's site for ICS3U's pages, and webwindow refuses the 404."""
    manifest = json.loads((WEBSITE / "shots.json").read_text(encoding="utf-8"))
    wanted: list[dict] = []
    for shot in manifest["shots"]:
        if shot["capture"].get("kind") != kind:
            continue
        if scene is not None and shot["capture"].get("scene") != scene:
            continue
        wanted.append(shot)
    return wanted


def capture_browser_shots(identifiers: list[str]) -> None:
    """Re-take just these class-site shots, in both appearances.

    For a shot that is new or wrong, without re-taking every other picture
    `--sites` makes (the phone, search, Obsidian and the hero among them).
    """
    wanted: list[dict] = []
    for shot in browser_shots():
        if shot["id"] in identifiers:
            wanted.append(shot)
    if len(wanted) != len(identifiers):
        raise SystemExit(f"Not every one of {identifiers} is a class-site shot in shots.json.")
    announce("Photographing " + ", ".join(identifiers))
    for dark in (False, True):
        suffix = "dark" if dark else "light"
        with Appearance(dark=dark):
            time.sleep(2)
            with SafariWindow(1280, 860) as window:
                for shot in wanted:
                    capture = shot["capture"]
                    window.load(site_address(capture["course"]) + capture.get("path", "/"), settle_seconds=3.5)
                    destination = IMAGE_DIR / f"{shot['id']}-{suffix}.png"
                    window.capture(destination)
                    refuse_a_missed_anchor(destination, capture.get("path", "/"), shot["id"])
                    verify_appearance(destination, dark, shot["id"])
                    verify_address_bar(destination, shot["id"])
                    serve_as_captured(destination)
                    print(f"   saved {destination.name}")


def capture_colour_figures() -> None:
    """Photograph the three home pages in both appearances and assemble the
    two colour figures from them — nothing else."""
    announce("Photographing the course home pages for the colour figures")
    for dark in (False, True):
        with Appearance(dark=dark):
            time.sleep(2)
            capture_parts("dark" if dark else "light")
    build_colour_figures()


def capture_sites(workspace: Path) -> None:
    announce("Photographing the class websites")
    IMAGE_DIR.mkdir(parents=True, exist_ok=True)
    shots = browser_shots()
    for dark in (False, True):
        suffix = "dark" if dark else "light"
        print(f"   {suffix} appearance")
        with Appearance(dark=dark):
            time.sleep(2)
            capture_obsidian(workspace, suffix)
            with SafariWindow(1280, 860) as window:
                for shot in shots:
                    capture = shot["capture"]
                    url = site_address(capture["course"]) + capture.get("path", "/")
                    window.load(url, settle_seconds=3.5)
                    destination = IMAGE_DIR / f"{shot['id']}-{suffix}.png"
                    window.capture(destination)
                    refuse_a_missed_anchor(destination, capture.get("path", "/"), shot["id"])
                    # Before the resize, while the page is still full size.
                    verify_appearance(destination, dark, shot["id"])
                    verify_address_bar(destination, shot["id"])
                    serve_as_captured(destination)
                    print(f"   saved {destination.name}")

                for shot in search_shots():
                    capture_search(window, shot, suffix)

            capture_parts(suffix)
        capture_phone(dark=dark)


def simulator_udid(device_name: str) -> str:
    result = subprocess.run(
        ["xcrun", "simctl", "list", "devices", "available", "--json"],
        capture_output=True, text=True, check=True,
    )
    catalogue = json.loads(result.stdout)["devices"]
    newest = ""
    for runtime in sorted(catalogue.keys()):
        for device in catalogue[runtime]:
            if device["name"] == device_name:
                newest = device["udid"]
    if not newest:
        raise SystemExit(f"No simulator named {device_name} is available.")
    return newest


def forget_site_theme(udid: str, url: str) -> None:
    """Remove the light/dark choice a class site saved in the simulator's
    Mobile Safari, so the page follows the phone's own appearance.

    Quartz keeps it as the localStorage key `theme`. WebKit stores each
    origin's localStorage in an SQLite file beside a small `origin` file
    naming the host, under the Safari app's data container. The simulator's
    Safari is terminated first, since a running WebKit holds the file and
    would write its copy back. Only the `theme` key of that one site is
    removed; nothing else in the simulator is touched.
    """
    host = url.split("//", 1)[-1].split("/", 1)[0]
    run(["xcrun", "simctl", "terminate", udid, "com.apple.mobilesafari"], capture_output=True)
    time.sleep(1)
    devices = Path.home() / "Library" / "Developer" / "CoreSimulator" / "Devices" / udid / "data"
    applications = devices / "Containers" / "Data" / "Application"
    for origin in applications.glob("*/Library/WebKit/com.apple.mobilesafari/WebsiteData/Default/*/*/origin"):
        if host.encode() not in origin.read_bytes():
            continue
        database = origin.parent / "LocalStorage" / "localstorage.sqlite3"
        if not database.exists():
            continue
        connection = sqlite3.connect(str(database))
        try:
            connection.execute("DELETE FROM ItemTable WHERE key = 'theme'")
            connection.commit()
        finally:
            connection.close()
        print(f"   Took away {host}'s saved light/dark choice in the simulator's Safari.")


def capture_phone(dark: bool) -> None:
    """One iPhone screenshot of a class site, inside a device."""
    suffix = "dark" if dark else "light"
    udid = simulator_udid(SIMULATOR_DEVICE)
    was_booted = simulator_is_booted(udid)

    if not was_booted:
        run(["xcrun", "simctl", "boot", udid], capture_output=True)
        time.sleep(20)
    run(["open", "-g", "-a", "Simulator"], capture_output=True)
    time.sleep(4)

    run(["xcrun", "simctl", "ui", udid, "appearance", "dark" if dark else "light"],
        capture_output=True)
    run(["xcrun", "simctl", "status_bar", udid, "override",
         "--time", "9:41", "--batteryState", "charged", "--batteryLevel", "100",
         "--dataNetwork", "wifi", "--wifiBars", "3", "--cellularBars", "4"],
        capture_output=True)

    url = site_address(FIRST_DEMO_COURSE) + "/"
    # The site remembers a light/dark choice in Mobile Safari's own storage,
    # which outranks the simulator's appearance: the committed "light" phone
    # shot had been dark all along (median luminance 18, measured
    # 2026-09-27). Tapping the site's own switch through RocketSim by its
    # label ("Light mode") was tried and did nothing. So the saved choice is
    # taken away instead, with the simulator's Safari closed, and the site
    # follows the phone. The shot is still checked below and named if wrong.
    forget_site_theme(udid, url)
    run(["xcrun", "simctl", "openurl", udid, url], capture_output=True)
    time.sleep(9)
    dismiss_safari_onboarding(udid)

    destination = IMAGE_DIR / f"site-phone-{suffix}.png"
    with destination.open("wb") as handle:
        result = subprocess.run(
            # --udid, not the focused simulator. Without it RocketSim
            # photographs whichever simulator is in front — which, on a Mac
            # with another one already booted, was somebody else's home
            # screen rather than the class site.
            [str(ROCKETSIM), "screenshot", "--udid", udid,
             "--background", "transparent", "--bezel", "device"],
            stdout=handle, stderr=subprocess.PIPE, text=False,
        )
    if result.returncode != 0:
        print(f"   RocketSim could not draw the device: {result.stderr.decode()[:300]}",
              file=sys.stderr)
        # A plain simulator screenshot is better than no phone shot at all.
        run(["xcrun", "simctl", "io", udid, "screenshot", str(destination)],
            capture_output=True)
    prepare(destination, WIDEST_PHONE_PIXELS)
    from safari import page_is_dark
    if page_is_dark(destination) != dark:
        print(f"   ✗ {destination.name} came out {'light' if dark else 'dark'}: the site has the other "
              "theme saved in the simulator's Safari. Open it there, tap the site's light/dark switch "
              "until it follows the phone, and re-take with --phone. Do not commit this one.",
              file=sys.stderr)
    print(f"   saved {destination.name}")

    if not was_booted:
        run(["xcrun", "simctl", "shutdown", udid], capture_output=True)


def simulator_is_booted(udid: str) -> bool:
    result = subprocess.run(
        ["xcrun", "simctl", "list", "devices", "--json"],
        capture_output=True, text=True, check=True,
    )
    catalogue = json.loads(result.stdout)["devices"]
    for devices in catalogue.values():
        for device in devices:
            if device["udid"] == udid:
                return device["state"] == "Booted"
    return False


def dismiss_safari_onboarding(udid: str) -> None:
    """Close the first-run popover Mobile Safari shows over the page."""
    if not ROCKETSIM.exists():
        return
    # With a timeout: when there is no popover (every run after the first),
    # the tap waits for a "Close" that never comes. It hung a phone run for
    # over ten minutes on 2026-09-27.
    try:
        subprocess.run(
            [str(ROCKETSIM), "interact", "tap", "--udid", udid, "--label", "Close"],
            capture_output=True, timeout=20,
        )
    except subprocess.TimeoutExpired:
        pass
    time.sleep(1.5)


# ---------- Putting the site back together ----------

def rebuild_site() -> None:
    announce("Rebuilding the site")
    run([sys.executable, str(WEBSITE / "build.py")], cwd=REPO)


def preflight_permissions() -> None:
    """Trip both permission dialogs immediately, so a human can grant them
    and walk away instead of finding one part way through an hour-long run.

    Each dialog blocks whatever triggers it until a human answers, and macOS
    only asks once it is actually needed -- Safari's the first time this
    process sends it an AppleEvent, XCTest's the first time xcodebuild enables
    UI automation. Left alone, that means the Safari prompt appears minutes
    into a --sites run and the XCTest one minutes into --app, which is the
    opposite of "grant it and leave".

    The XCTest half is tripped with the fixture-based smoke test rather than
    anything from MarketingScreenshots: it launches against a disposable
    workspace built into the test bundle, needs no demo folder, no network,
    and no already-published sites, and normally finishes in well under a
    minute. Any UI test would trigger the SAME dialog -- xcodebuild asks
    before the test's own logic runs -- so this one is chosen for speed, not
    for anything it captures.

    The two halves run in PARALLEL, slow one first. The XCTest dialog cannot
    appear until xcodebuild has built and launched the test runner -- most of
    a minute -- so run in sequence, it surfaced long after the person who
    granted the Safari prompt had walked away. Started in the background
    before Safari is poked, that build runs while the first dialog is being
    answered, and both prompts land as early as each mechanically can.
    """
    announce("Requesting permissions up front (Safari control, then UI automation)")
    print("   If a system dialog appears for either one, approve it now --")
    print("   the second can take up to a minute to surface. Both granted and")
    print("   remembered, the rest of the run needs nobody at the keyboard.")

    smoke_command: list[str] = [
        "xcodebuild", "-project", str(MAC_APP / "Plantoir.xcodeproj"),
        "-scheme", "Plantoir", "-configuration", "Debug", *derived_data_flags(), PLAIN_APP_ICON, "test",
        "-only-testing:QuartzTeachersUITests/QuartzTeachersUITests/testSidebarShowsExampleCourse",
    ]
    print(f"   $ {' '.join(smoke_command)}  (in the background)")
    smoke = subprocess.Popen(
        smoke_command, cwd=MAC_APP,
        stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
    )

    try:
        # `get version`, NOT `activate`. Any Apple Event to Safari raises the
        # same "wants access to control Safari" dialog, and this one does not
        # bring Safari forward — `activate` fronted whatever the teacher had
        # open, in whatever profile, in the middle of a capture run.
        subprocess.run(
            ["osascript", "-e", 'tell application "Safari" to get version'],
            capture_output=True, text=True, timeout=60,
        )
    except subprocess.TimeoutExpired:
        print("   Safari did not respond within a minute -- the dialog may still be waiting.")

    try:
        returncode: int = smoke.wait(timeout=300)
    except subprocess.TimeoutExpired:
        smoke.kill()
        smoke.wait()
        returncode = -1
    if returncode != 0:
        print("   The preflight test did not pass -- if a permission dialog is still on screen, "
              "answer it and re-run.", file=sys.stderr)
    else:
        print("   Both permissions are in place.")


# ---------- The v1.4.0 scenes, in the kept marketing folder ----------

def ced_on_this_mac(folder: Path) -> Path | None:
    """The Course and Exam Description, if it is already on this Mac."""
    codes = json.loads((Path(__file__).resolve().parent / "marketing" / "csp-codes.json").read_text(encoding="utf-8"))
    candidates: list[Path] = []
    if os.environ.get("PLANTOIR_CED_PDF"):
        candidates.append(Path(os.environ["PLANTOIR_CED_PDF"]))
    candidates.append(folder / ".sources" / codes["source"]["fileName"])
    for candidate in candidates:
        if candidate.is_file():
            return candidate
    return None


def provision_marketing(folder: Path) -> int:
    """Make the kept marketing folder when it is absent; reuse it when present.

    In order, each step saying "made" or "already there":
    the launchers and build recipe; ICS3U (1, 2) and ICS4U (1) through the
    app; the College Board pages from the public document (fetched once into
    .sources/, hash-checked), into both courses; each course's correlation
    embeds and folder destination, ICS4U's declared second curriculum and
    How I Teach (marketing_folder.py); and a reference copy of ICS3U filed
    under the school year before this one (folders.json), through the app.
    Declaring ICS3U's second curriculum is NOT
    here: the curriculum-settings scene does it through Course Settings,
    because that is the picture.
    """
    import marketing_folder
    import college_board

    announce(f"Setting up the marketing folder, {folder}")
    marketing_folder.refuse_foreign_courses(folder)
    marketing_folder.mark_as_ours(folder)
    ensure_launchers(folder)
    mirror_toolchain(folder)

    missing: list[str] = []
    for course in marketing_folder.COURSES:
        if not workspace_has_course(folder, course["code"]):
            missing.append(course["code"])
    if missing:
        print(f"   Making {', '.join(missing)} through the app's new-course panel, from the ready-made content…")
        run_ui_test(f"{scene_book.PROVISIONING_CLASS}/testCreateMarketingCourses", folder, "provision-marketing")
    else:
        print("   ICS3U and ICS4U are already there.")

    sources = folder / ".sources"
    try:
        pdf = college_board.fetch_ced(sources)
    except college_board.SourceChanged as changed:
        print(f"   ✗ {changed}", file=sys.stderr)
        return 1
    extraction = college_board.build_pages(pdf, overrides=sources / college_board.OVERRIDES_NAME)
    for problem in extraction.problems:
        print(f"   ✗ {problem}", file=sys.stderr)
    if extraction.problems:
        print("   The College Board pages were not written: the document's copies disagree somewhere above. "
              "Read those, then record a ruling in marketing/csp-codes.json -> whereCopiesDiffer.", file=sys.stderr)
        return 1
    if extraction.needs_a_person:
        drafts = sources / college_board.DRAFTS_NAME
        drafts.mkdir(parents=True, exist_ok=True)
        for code, draft in extraction.needs_a_person.items():
            path = drafts / f"{code}.md"
            if not path.exists():
                path.write_text(draft, encoding="utf-8")
        print(f"   {len(extraction.needs_a_person)} learning objectives quote drawn code and need a person: "
              f"{', '.join(sorted(extraction.needs_a_person))}.\n"
              f"   Drafts are in {drafts}; set each out from the document and save it in "
              f"{sources / college_board.OVERRIDES_NAME}, then run --provision again.")

    report = marketing_folder.apply_file_steps(folder, extraction.pages)
    print(f"   {marketing_folder.summary(report)}")

    if not any(True for _ in reference_copies_of(folder, demo_folders.load_spec()["marketing"]["referenceCopy"]["of"])):
        title = demo_folders.year_title(demo_folders.reference_school_year(folder, date.today()))
        print(f"   Keeping a copy of ICS3U for reference ({title}), through the app…")
        run_ui_test(f"{scene_book.PROVISIONING_CLASS}/testKeepACopyForReference", folder, "provision-reference")
    else:
        print("   A reference copy of ICS3U is already there.")
    return 1 if extraction.needs_a_person else 0


def reference_copies_of(folder: Path, code: str):
    courses = folder / "courses"
    if not courses.is_dir():
        return
    for entry in courses.iterdir():
        config_path = entry / "course_config.json"
        if not config_path.is_file():
            continue
        try:
            config = json.loads(config_path.read_text(encoding="utf-8"))
        except ValueError:
            continue
        if config.get("kept_for_reference") is True and config.get("course_code") == code:
            yield entry


def capture_note_in_obsidian(note: Path, destination: Path) -> bool:
    """Obsidian showing one note, photographed as its own window."""
    from urllib.parse import quote
    # Percent-encoded: the folder and the note both have spaces in their names.
    run(["open", f"obsidian://open?path={quote(str(note), safe='/')}"], capture_output=True)
    time.sleep(2.5)
    script = """
    tell application "Obsidian" to activate
    delay 0.4
    tell application "System Events"
      tell process "Obsidian"
        set position of window 1 to {60, 60}
        set size of window 1 to {1280, 800}
      end tell
    end tell
    """
    subprocess.run(["osascript", "-e", script], capture_output=True)
    time.sleep(1.5)
    helper = Path(__file__).resolve().parent / "windowid.swift"
    result = subprocess.run(["swift", str(helper), "Obsidian", "60", "60", "1280", "800"],
                            capture_output=True, text=True)
    if result.returncode != 0 or not result.stdout.strip():
        return False
    # Active when photographed, so its shadow is the active window's (#434).
    capture_active_window("Obsidian", result.stdout.strip(), destination)
    subprocess.run(["osascript", "-e", 'tell application "iTerm" to activate'], capture_output=True)
    return True


def image_path(name: str, suffix: str) -> Path:
    """Where a scene's picture lands: a composite's part in the scratch parts
    folder, anything a page shows in site/img/."""
    for composite in scene_book.COMPOSITES.values():
        if name in composite["of"]:
            return PARTS / f"{name}-{suffix}.png"
    return IMAGE_DIR / f"{name}-{suffix}.png"


def bundle_icon_name(app_binary: Path) -> str:
    """The icon the built bundle names in its Info.plist, or "" if unreadable."""
    import plistlib
    info = app_binary.parent.parent / "Info.plist"
    try:
        with info.open("rb") as handle:
            return str(plistlib.load(handle).get("CFBundleIconName", ""))
    except (OSError, plistlib.InvalidFileException):
        return ""


def plain_icon_problem(app_binary: Path) -> str | None:
    """Make sure the bundle the banner comes from wears the plain icon.

    The notification banner shows the app icon, and the Debug build wears
    the Beta ribbon (#372) unless it was built with PLAIN_APP_ICON. A UI-test
    scene or the preflight builds it plain; a notification-only run with
    --skip-preflight builds nothing, and would photograph whatever the last
    ordinary Debug build left. So the BUNDLE is asked, and rebuilt plain when
    it says otherwise. Returns a sentence naming the problem, or None.
    """
    if bundle_icon_name(app_binary) == "Plantoir":
        return None
    print("   The Debug build wears the Beta icon; rebuilding it with the plain one for the banner.")
    result = run(
        [
            "xcodebuild",
            "-project", str(MAC_APP / "Plantoir.xcodeproj"),
            "-scheme", "Plantoir",
            "-configuration", "Debug",
            *derived_data_flags(),
            PLAIN_APP_ICON,
            "build",
        ],
        cwd=MAC_APP,
        capture_output=True,
        text=True,
    )
    named = bundle_icon_name(app_binary)
    if result.returncode != 0 or named != "Plantoir":
        return (f"the Debug build wears the Beta icon ({named or 'no icon name'}) and rebuilding it with "
                f"the plain one did not take, so the banner would show the ribbon; build with "
                f"{PLAIN_APP_ICON} and re-take with --only notification-banner")
    return None


# Every Mac picture shows ONE ordinary teacher's working folder: the demo
# folder's ~/Desktop/Teaching ("Desktop > Teaching" in the window's path bar,
# /Users/<you>/Desktop/Teaching/School Web Space as a folder destination).
# Russell, 2026-10-04: "I also want a better path than one that says
# 'Plantoir Marketing'" — that name read as the product's own machinery, and
# showed in nine scenes and in the schedule sheet's sentence and banner. The
# marketing folder keeps its own home between runs; for the scenes it is
# moved to this path, and put back after (MarketingFolderShownAsTeaching).
SHOWN_FOLDER = Path.home() / "Desktop" / "Teaching"
DEMO_SET_ASIDE = Path.home() / "Desktop" / ".Teaching (demo folder, set aside by capture.py)"

# Words no picture may show: the marketing folder's own name.
WORDS_NO_PICTURE_SHOWS = ["Plantoir Marketing"]


class MarketingFolderShownAsTeaching:
    """Move the marketing folder to ~/Desktop/Teaching for the scenes, with
    the demo folder that lives there set aside, and put both back.

    A MOVE, not a symlink: the app resolves a folder to its canonical path
    (FolderIdentity.canonicalPath), so a link would still read "Plantoir
    Marketing". The courses' own absolute paths (a folder destination) are
    rewritten to the shown path once and kept there (`rewrite` says why). A run killed half-way leaves the
    set-aside folder behind, and the next run refuses until it is put back
    by hand — the message says how.
    """

    def __init__(self, marketing: Path) -> None:
        self.marketing = marketing
        self.moved = False

    def configs(self, root: Path) -> list[Path]:
        found: list[Path] = []
        courses = root / "courses"
        if courses.is_dir():
            for entry in sorted(courses.iterdir()):
                for name in ("course_config.json", "course_config.backup.json"):
                    candidate = entry / name
                    if candidate.is_file():
                        found.append(candidate)
        return found

    def rewrite(self, root: Path, old: str, new: str) -> None:
        """Point the courses' absolute paths at the shown folder, ONCE.

        They are left pointing there afterwards, never rewritten back: a
        section's "— Edited" marker compares a fingerprint of its files'
        sizes and modification times with the one recorded at its last
        deploy, so a config rewritten on every run made ICS3U section 1
        read "ICS3U-S1 — Edited" in every light picture (measured
        2026-10-04: the light pass before the scene's own deploy, never the
        dark one after it). Kept at the shown path, the config changes once,
        the next deploy records it, and every later run is clean. Outside a
        run the marketing folder is only provisioned, never deployed from.

        The paths are searched for as they are written INSIDE a JSON string
        (#461): a Windows path's backslashes are doubled there, so the raw
        path never matched and nothing was rewritten. The Windows twin
        (app_scenes_windows.ShownAsTeaching.rewrite) does the same. A mac
        path with no backslash or quote reads the same either way, and
        ensure_ascii=False keeps a non-ASCII name in the raw form it had.
        """
        escaped_old = json.dumps(old, ensure_ascii=False)[1:-1]
        escaped_new = json.dumps(new, ensure_ascii=False)[1:-1]
        for config in self.configs(root):
            text = config.read_text(encoding="utf-8")
            if escaped_old in text:
                config.write_text(text.replace(escaped_old, escaped_new), encoding="utf-8")

    def __enter__(self) -> Path:
        if self.marketing == SHOWN_FOLDER:
            return SHOWN_FOLDER
        if DEMO_SET_ASIDE.exists():
            raise SystemExit(
                f"A previous run left the demo folder set aside at {DEMO_SET_ASIDE}. Put things back by hand: "
                f"if {SHOWN_FOLDER} holds the marketing courses (ICS3U), move it to {self.marketing}; then move "
                f"the set-aside folder to {SHOWN_FOLDER}.")
        if not (self.marketing / ".plantoir-marketing-folder").exists():
            raise SystemExit(f"{self.marketing} is not the marketing folder (no .plantoir-marketing-folder).")
        if SHOWN_FOLDER.exists():
            if (SHOWN_FOLDER / ".plantoir-marketing-folder").exists() or not (SHOWN_FOLDER / "courses" / FIRST_DEMO_COURSE).is_dir():
                raise SystemExit(f"{SHOWN_FOLDER} is not the demo folder this harness keeps there; "
                                 "refusing to move it.")
            SHOWN_FOLDER.rename(DEMO_SET_ASIDE)
        self.marketing.rename(SHOWN_FOLDER)
        self.moved = True
        self.rewrite(SHOWN_FOLDER, str(self.marketing), str(SHOWN_FOLDER))
        print(f"   The marketing folder is at {SHOWN_FOLDER} for the scenes; the demo folder is set aside.")
        return SHOWN_FOLDER

    def __exit__(self, exc_type, exc_value, traceback) -> bool:
        if self.moved:
            SHOWN_FOLDER.rename(self.marketing)
            if DEMO_SET_ASIDE.exists():
                DEMO_SET_ASIDE.rename(SHOWN_FOLDER)
            print(f"   Put the marketing folder back at {self.marketing}, and the demo folder at {SHOWN_FOLDER}.")
        return False


def run_scenes(folder: Path, chosen: list) -> int:
    with MarketingFolderShownAsTeaching(folder) as shown:
        return run_scenes_in(shown, chosen)


def run_scenes_in(folder: Path, chosen: list) -> int:
    """Photograph the chosen scenes in both appearances, then check them.

    A scene FAILS, and is named, when a picture it should make is missing or
    does not show the words shots.json expects of it. The exit code says so:
    "judge it by the count, never the exit code" (the skill) is the exit code
    now.
    """
    import marketing_folder
    announce(f"Photographing {len(chosen)} scene(s) in {folder}")
    if not (folder / "courses" / marketing_folder.CURRICULUM_COURSE / "course_config.json").exists():
        print("   The marketing folder is not set up yet — run capture.py --provision first.", file=sys.stderr)
        return 1
    app_binary = app_bundle_resources().parent / "MacOS" / "Plantoir"
    parts: set[str] = set()
    for composite in scene_book.COMPOSITES.values():
        parts.update(composite["of"])

    tests: list[str] = []
    for scene in chosen:
        if scene.kind == "ui-test" and scene.test not in tests:
            tests.append(scene.test)

    failures: list[str] = []
    passed: list[str] = []          # "<name>-<suffix>", checked and promoted
    icon_problem: str | None = None
    for scene in chosen:
        if scene.kind == "notification":
            icon_problem = plain_icon_problem(app_binary)
            if icon_problem is not None:
                failures.append(f"{scene.name}: {icon_problem}")
            break
    staging: Path = SCRATCH / "scenes-staged"
    if staging.exists():
        shutil.rmtree(staging)
    kill_orphaned_model_servers()
    try:
        with RememberedWindowFrames(), BackupsSetAside(folder), KeyboardNavigationOff():
            for dark in (False, True):
                suffix = "dark" if dark else "light"
                print(f"   {suffix} appearance")
                with Appearance(dark=dark):
                    time.sleep(2)
                    if tests:
                        target = ",".join(f"{scene_book.SCENE_CLASS}/{test}" for test in tests)
                        bundle = run_ui_test(target, folder, f"scenes-{suffix}", allow_failure=True)
                        saved = export_attachments(bundle, suffix, staging=staging)
                        print(f"   staged {len(saved)} image(s): {', '.join(saved)}")
                    for scene in chosen:
                        if scene.kind == "notification":
                            if icon_problem is not None:
                                continue
                            destination = staging / f"notification-banner-{suffix}.png"
                            staging.mkdir(parents=True, exist_ok=True)
                            for problem in scene_book.capture_notification(app_binary, folder, destination):
                                failures.append(f"{scene.name} ({suffix}): {problem}")
                        elif scene.kind == "obsidian":
                            note = folder / "courses" / marketing_folder.CURRICULUM_COURSE / marketing_folder.HOW_I_TEACH_NAME
                            with scene_book.ObsidianRegistryKept() as registry:
                                if not registry.register(note.parent):
                                    failures.append(f"{scene.name} ({suffix}): Obsidian is open, and opening a "
                                                    "note in it would need its list of vaults changed under it; "
                                                    "quit Obsidian (it is not the capture's to quit) and re-take "
                                                    "with --only how-i-teach")
                                elif not capture_note_in_obsidian(note, staging / f"how-i-teach-{suffix}.png"):
                                    failures.append(f"{scene.name} ({suffix}): Obsidian's window was not found")
                    # Checked in STAGING, and only what passes is promoted —
                    # to site/img, or to the parts folder for a composite. A
                    # wrong picture never replaces a right one.
                    for scene in chosen:
                        for name in scene.produces:
                            picture = staging / f"{name}-{suffix}.png"
                            if not picture.exists():
                                failures.append(f"{scene.name} ({suffix}): {picture.name} was not made")
                                continue
                            drawn = corner_problems(picture)
                            if drawn:
                                failures.append(f"{scene.name} ({suffix}): {picture.name} is not a whole window "
                                                f"capture with its own corners — {drawn[0]}")
                                continue
                            # Every scene picture but the banner is one whole
                            # window, so it must carry an active window's whole
                            # shadow (#434). The banner is Notification Center's
                            # card, whose shadow is its own.
                            if name != "notification-banner":
                                shadow = problems_with_shadow(picture)
                                if shadow:
                                    failures.append(f"{scene.name} ({suffix}): {shadow[0]}")
                                    continue
                            shown = shows_any(picture, WORDS_NO_PICTURE_SHOWS)
                            if shown:
                                failures.append(f"{scene.name} ({suffix}): {picture.name} shows {shown} — the "
                                                f"scene was not taken in {SHOWN_FOLDER}")
                                continue
                            missing = scene_book.missing_words(picture, scene_book.expected_text(name))
                            if missing:
                                failures.append(f"{scene.name} ({suffix}): {picture.name} does not show {missing} "
                                                f"(kept for a look in {staging})")
                                continue
                            final = image_path(name, suffix)
                            final.parent.mkdir(parents=True, exist_ok=True)
                            shutil.copy2(picture, final)
                            if final.parent == IMAGE_DIR:
                                serve_as_captured(final)
                            passed.append(f"{name}-{suffix}")
    finally:
        kill_orphaned_model_servers()
        for scene in chosen:
            if scene.kind == "notification":
                scene_book.cancel_leftover_schedule(app_binary, folder)
                record = scene_book.scheduled_record(folder, demo_folders.load_spec()["marketing"]["curriculumCourse"], 1)
                if record.exists():
                    record.unlink()
                print("   Cleared the scheduled run's record for this folder. The delivered notification stays "
                      "in Notification Center: a script cannot withdraw another app's notification.")

    compose_scene_figures(passed)
    promote_captured_shots(passed)
    for failure in failures:
        print(f"   ✗ {failure}", file=sys.stderr)
    if failures:
        print(f"\n   {len(failures)} scene check(s) failed. Nothing above counts as done until each is re-taken.",
              file=sys.stderr)
        return 1
    print("   Every scene made every picture it owes, and each says what its caption says.")
    return 0


def compose_scene_figures(passed: list[str]) -> None:
    """Assemble each composite whose parts ALL passed this run, per appearance."""
    from composite import banner_over_window
    for name, composite in scene_book.COMPOSITES.items():
        for suffix in ("light", "dark"):
            if not all(f"{part}-{suffix}" in passed for part in composite["of"]):
                continue
            sources = [PARTS / f"{part}-{suffix}.png" for part in composite["of"]]
            destination = IMAGE_DIR / f"{name}-{suffix}.png"
            if composite["arrange"] == "banner":
                banner_over_window(sources[0], sources[1], destination)
            else:
                native_side_by_side(sources, destination)
            drawn = corner_problems(destination)
            if drawn:
                print(f"   ✗ {destination.name}: {drawn[0]}", file=sys.stderr)
                continue
            passed.append(f"{name}-{suffix}")
            print(f"   saved {destination.name}")


def pictures_with_drawn_corners() -> list[str]:
    """Every picture the pages show whose corners are not a real window's.

    Run before a picture is called finished: the same check as
    `test_native_corners.py`. A drawn, cropped or square corner is refused,
    never fixed up — the capture that made it is what is wrong.
    """
    problems: list[str] = []
    for picture in images_the_pages_show(WEBSITE, IMAGE_DIR):
        problems.extend(corner_problems(picture))
    return problems


def refuse_drawn_corners(only_ids: list[str] | None = None) -> int:
    """Name every picture with a square or drawn corner, and exit non-zero.

    Pictures written straight to site/img (the class sites, the figures) are
    already there when this runs: a failure here means "do not commit them",
    and the exit code says so. Scene pictures are checked earlier, in
    staging, and a failing one never reaches site/img.
    """
    from shadow import shadow_problems_on_the_site
    problems: list[str] = []
    found: list[str] = pictures_with_drawn_corners()
    # And every Mac window's natural shadow: whole, never cut off, and the
    # same margin on every single-window picture (#434).
    found.extend(shadow_problems_on_the_site(WEBSITE, IMAGE_DIR))
    for problem in found:
        if only_ids is None or any(problem.startswith(f"{identifier}-") for identifier in only_ids):
            problems.append(problem)
    for problem in problems:
        print(f"   ✗ {problem}", file=sys.stderr)
    if problems:
        print(f"\n   {len(problems)} picture problem(s): a corner that is not a real window's, or a shadow "
              "that is cut off or not an active window's. Re-take them; do not commit them.", file=sys.stderr)
        return 1
    print("   Every picture the pages show has its window's own corners and whole natural shadow.")
    return 0


def promote_captured_shots(passed: list[str]) -> None:
    """Bring shots.json up to date with pictures that now exist.

    Only pictures whose corners are a real window's are promoted: a shot
    with a drawn or square corner stays as it was, and is named.

    A shot taken in BOTH appearances this run loses `awaiting_capture`, and a
    retaken one has its new words (`retake` → alt, caption, expectText, test)
    promoted in the same change as its picture, so the words never describe a
    picture that is not there. Written back in the file's own shape.
    """
    path = WEBSITE / "shots.json"
    manifest = json.loads(path.read_text(encoding="utf-8"))
    changed: list[str] = []
    for shot in manifest["shots"]:
        identifier = shot["id"]
        if f"{identifier}-light" not in passed or f"{identifier}-dark" not in passed:
            continue
        drawn: list[str] = []
        for suffix in ("light", "dark"):
            picture = IMAGE_DIR / f"{identifier}-{suffix}.png"
            if picture.exists():
                drawn.extend(corner_problems(picture))
        if drawn:
            print(f"   ✗ {identifier} not promoted: {drawn[0]}", file=sys.stderr)
            continue
        if shot.pop("awaiting_capture", None):
            changed.append(f"{identifier}: taken")
        issue = shot.pop("waiting_on", None)
        if issue:
            changed.append(f"{identifier}: no longer waiting on {issue} — close it when every shot it names is taken")
        retake = shot.pop("retake", None)
        if retake:
            for key in ("alt", "caption", "expectText"):
                if key in retake:
                    shot[key] = retake[key]
            if "test" in retake:
                shot.setdefault("capture", {})["test"] = retake["test"]
            changed.append(f"{identifier}: its new alt text and caption promoted")
    if changed:
        path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        for line in changed:
            print(f"   shots.json — {line}")


# ---------- What printing does (v1.7.0, DECISIONS 35) ----------

# The print pictures are of a PREVIEW of a maths example course, built in a
# working folder of their own: the published demo sites (ENG2D, MCV4U, SCH3U)
# carry no printable page, and a preview is what a teacher presses Print on.
# The folder is made from the example content by setup.sh itself, answered the
# way the app's New Course panel answers it (NewCourseCreator presses Return at
# every prompt and types the code where asked), so nothing in it is hand-made.
PRINT_FOLDER = Path.home() / "Plantoir Print"
# The course itself is print_set.py's, shared with capture_windows.py.
from print_set import PRINT_COURSE_CONFIG, write_course_config  # noqa: E402


def provision_print_course(folder: Path, resources: Path | None = None) -> None:
    """Make MPM2D in the print folder from its example content, unless it is
    there. A payload page changed since then reaches the folder only when the
    folder is made again: delete it and run --print-set. `resources` as for
    mirror_toolchain (the GeoGebra figure passes the committed recipe)."""
    code = PRINT_COURSE_CONFIG["course_code"]
    ensure_launchers(folder, resources=resources)
    mirror_toolchain(folder, resources=resources)
    if workspace_has_course(folder, code) and (folder / "courses" / code / "Exercises").is_dir():
        print(f"   {code} is already there.")
        return
    course = folder / "courses" / code
    write_course_config(course)
    print(f"   Making {code} from its example content…")
    import pty
    import re
    import select
    child, terminal = pty.fork()
    if child == 0:
        os.chdir(folder)
        os.execv("/bin/bash", ["/bin/bash", "./setup.sh"])
    said = b""
    quiet_since = time.time()
    answered = 0
    while answered < 300:
        ready, _, _ = select.select([terminal], [], [], 0.4)
        if ready:
            try:
                chunk = os.read(terminal, 65536)
            except OSError:
                break
            if not chunk:
                break
            said += chunk
            quiet_since = time.time()
            continue
        if said and time.time() - quiet_since > 0.8:
            plain = re.sub(rb"\x1b\[[0-9;?]*[A-Za-z]", b"", said).decode("utf-8", "replace").rstrip(" ")
            last = (plain.splitlines() or [""])[-1]
            # The colour-scheme browser ends on its own instruction line
            # rather than a question; Enter takes the scheme it shows, as
            # the New Course panel's Return does (measured 2026-10-24: the
            # print set's provisioning sat on it for ten minutes).
            if last.rstrip().endswith((":", "?", "]", ")")) or "Enter to select" in last:
                os.write(terminal, ((code if "Enter the course code" in last else "") + "\n").encode())
                answered += 1
                said = b""
    _, status = os.waitpid(child, 0)
    if os.waitstatus_to_exitcode(status) != 0 or not (course / "Exercises").is_dir():
        raise SystemExit(f"setup.sh did not make {code} in {folder}.")


def chrome_for_testing() -> str:
    """The Chrome for Testing verify.sh prints handouts with (PLANTOIR_CHROME
    names another)."""
    named = os.environ.get("PLANTOIR_CHROME", "")
    if named:
        return named
    pattern = "Library/Caches/Plantoir-dev/browsers/chrome/*/chrome-mac-*/Google Chrome for Testing.app/Contents/MacOS/Google Chrome for Testing"
    found = sorted(Path.home().glob(pattern))
    if not found:
        raise SystemExit("No Chrome for Testing to print the handout with; set PLANTOIR_CHROME.")
    return str(found[-1])


def must_show(picture: Path, shot: dict) -> None:
    words = shot.get("expectText", [])
    found = shows_any(picture, words)
    missing = [word for word in words if word not in found]
    if missing:
        raise SystemExit(f"{picture.name} does not show {', '.join(missing)}. Nothing past this point was taken.")


def capture_print_set(folder: Path) -> None:
    """The print pictures: a printable maths page as students see it, with
    its Print button, in both colour schemes; then the handout that button
    prints, as paper (light only, `static` in shots.json).

    The page is photographed in a plain window with no browser around it
    (webwindow.swift), because a preview's address is localhost. The handout
    is printed by the page itself in Chrome for Testing (handout_pdf.mjs), and
    the PDF is shown in the same kind of window, so both pictures are whole
    window captures with their own corners and shadow (#434).
    """
    page_shots = shots_of_kind("preview-page", scene="print-set")
    handout_shots = shots_of_kind("handout", scene="print-set")
    announce(f"Photographing what printing does, in {folder}")
    provision_print_course(folder)
    code = PRINT_COURSE_CONFIG["course_code"]
    helper = Path(__file__).resolve().parent / "webwindow.swift"
    server = subprocess.Popen(
        ["./preview.sh", code, "1", "--non-interactive"], cwd=folder,
        stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
    )
    try:
        address = None
        for line in server.stdout:
            if "Preview will be available at:" in line:
                address = line.split("at:", 1)[1].strip().rstrip("/")
            if "Started a Quartz server" in line:
                break
        if address is None:
            raise SystemExit(f"The preview of {code} did not start.")
        print(f"   The preview is at {address}")
        for shot in page_shots:
            url = address + shot["capture"]["path"]
            for dark in (False, True):
                suffix = "dark" if dark else "light"
                with Appearance(dark=dark):
                    time.sleep(2)
                    destination = IMAGE_DIR / f"{shot['id']}-{suffix}.png"
                    result = subprocess.run(["swift", str(helper), url, "1280", "860", str(destination), "4"],
                                            capture_output=True, text=True)
                    if result.returncode != 0 or not destination.exists():
                        raise SystemExit(f"Could not photograph {url}: {result.stderr.strip()}")
                    verify_appearance(destination, dark, shot["id"])
                    must_show(destination, shot)
                    serve_as_captured(destination)
                    print(f"   saved {destination.name}")
        for shot in handout_shots:
            capture = shot["capture"]
            pdf = SCRATCH / f"{shot['id']}.pdf"
            SCRATCH.mkdir(parents=True, exist_ok=True)
            printer = Path(__file__).resolve().parent / "handout_pdf.mjs"
            result = subprocess.run(["node", str(printer), chrome_for_testing(), address + capture["path"], str(pdf),
                                     capture.get("mode", "questionsOnly"), capture.get("paper", "portrait")],
                                    capture_output=True, text=True)
            print(f"   {result.stdout.strip()}")
            if result.returncode != 0:
                raise SystemExit(f"The handout of {capture['path']} was not printed.")
            with Appearance(dark=False):
                time.sleep(2)
                destination = IMAGE_DIR / f"{shot['id']}.png"
                # A letter page and the viewer's margin round it, at the size
                # a reader holds it: 680 points wide shows the type at about
                # the size it has on paper.
                result = subprocess.run(["swift", str(helper), pdf.resolve().as_uri(), "680", "880", str(destination), "3"],
                                        capture_output=True, text=True)
                if result.returncode != 0 or not destination.exists():
                    raise SystemExit(f"Could not photograph the handout: {result.stderr.strip()}")
                must_show(destination, shot)
                serve_as_captured(destination)
                print(f"   saved {destination.name}")
    finally:
        subprocess.run(["./preview.sh", code, "1", "--stop"], cwd=folder, capture_output=True)
        server.terminate()


# ---------- The Code page (#562) ----------

# Where the prepare scripts live: each puts a page into the state its figure
# promises (presses Run and waits for "Finished.", answers a quiz and presses
# Check) before webwindow.swift photographs it.
PREPARE_DIR = Path(__file__).resolve().parent / "prepare"


def committed_recipe() -> Path:
    """The tree's recipe exactly as committed (`git archive HEAD`), never the
    working tree: an uncommitted edit or an untracked file (a __pycache__)
    must not ride into the kept folder's .toolchain/ (#562's review, N5)."""
    destination = SCRATCH / "committed-recipe"
    if destination.exists():
        shutil.rmtree(destination)
    destination.mkdir(parents=True)
    archive = subprocess.run(["git", "-C", str(REPO), "archive", "--format=tar", "HEAD"],
                             capture_output=True, check=True)
    subprocess.run(["tar", "-x", "-C", str(destination)], input=archive.stdout, check=True)
    return destination


def start_preview(folder: Path, code: str) -> tuple[subprocess.Popen, str]:
    """`preview.sh <code> 1` in the folder, and the address it serves at,
    once Quartz says it has started. Its output is echoed, so the first
    preview's long steps (building the website builder, compiling Swift) are
    seen happening rather than waited on in silence."""
    server = subprocess.Popen(
        ["./preview.sh", code, "1", "--non-interactive"], cwd=folder,
        stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
    )
    address = None
    for line in server.stdout:
        print(f"   | {line.rstrip()}", flush=True)
        if "Preview will be available at:" in line:
            address = line.split("at:", 1)[1].strip().rstrip("/")
        if "Started a Quartz server" in line:
            break
    if address is None:
        server.terminate()
        raise SystemExit(f"The preview of {code} did not start.")
    return server, address


def capture_code_set(folder: Path, only: list[str] | None = None) -> list[str]:
    """The Code page's figures: runnable Python (after Run, and ending in a
    traceback), runnable Swift with its input, and a quiz just checked.

    Taken in the kept marketing folder (ICS3U and ICS4U), from previews built
    by THIS tree's recipe — its committed files (`git archive HEAD`), not an app
    bundle, because these are pictures of the class site and the app plays no
    part in them. The folder is first given what the figures need
    (`marketing_folder.apply_code_steps`): ICS3U's runnable pages brought up to
    date from the ready-made course, and the Swift and quiz pages planted.
    Each page is photographed whole in a plain window (webwindow.swift) after
    its prepare script has pressed Run or Check and seen the result, in both
    appearances; Vision must read `expectText` on each picture. The folder is
    NOT moved to ~/Desktop/Teaching: no path shows in these pictures.

    Returns the pictures taken, as `<id>-light` / `<id>-dark`.
    """
    import marketing_folder
    shots: list[dict] = []
    for shot in shots_of_kind("preview-page", scene="code"):
        if only is None or shot["id"] in only:
            shots.append(shot)
    if only is not None and len(shots) != len(only):
        raise SystemExit(f"Not every one of {only} is a Code page figure in shots.json.")
    announce(f"Photographing the Code page's figures, in {folder}")
    marketing_folder.refuse_foreign_courses(folder)
    report = marketing_folder.Report()
    marketing_folder.apply_code_steps(folder, report)
    print(f"   {marketing_folder.summary(report)}")
    if report.named_and_skipped:
        raise SystemExit("The marketing folder is missing what the code figures need. "
                         "Make it first: capture.py --provision.")
    recipe = committed_recipe()
    ensure_launchers(folder, resources=recipe)
    mirror_toolchain(folder, resources=recipe)
    return photograph_preview_shots(folder, shots)


def photograph_preview_shots(folder: Path, shots: list[dict]) -> list[str]:
    """Each `preview-page` shot of `shots`, from a preview of its course in
    `folder` (one preview per course, stopped after its shots): the prepare
    script presses Run or Check and sees the result, webwindow.swift
    photographs the page in light then dark, and Vision must read
    `expectText` on each picture. Returns the pictures taken, as
    `<id>-light` / `<id>-dark`. Shared by the Code page's figures and the
    Quizzes page's (#587)."""
    helper = Path(__file__).resolve().parent / "webwindow.swift"
    taken: list[str] = []
    courses: list[str] = []
    for shot in shots:
        if shot["capture"]["course"] not in courses:
            courses.append(shot["capture"]["course"])
    for code in courses:
        server, address = start_preview(folder, code)
        try:
            print(f"   The preview of {code} is at {address}")
            for shot in shots:
                capture = shot["capture"]
                if capture["course"] != code:
                    continue
                url = address + capture["path"]
                script = PREPARE_DIR / capture["prepare"]
                for dark in (False, True):
                    suffix = "dark" if dark else "light"
                    with Appearance(dark=dark):
                        time.sleep(2)
                        destination = IMAGE_DIR / f"{shot['id']}-{suffix}.png"
                        result = subprocess.run(
                            ["swift", str(helper), url, "1280", "860", str(destination), "4",
                             "--prepare", str(script), "--prepare-timeout", "120"],
                            capture_output=True, text=True,
                        )
                        if result.returncode != 0 or not destination.exists():
                            raise SystemExit(f"Could not photograph {url}: {result.stderr.strip()}")
                        verify_appearance(destination, dark, shot["id"])
                        must_show(destination, shot)
                        serve_as_captured(destination)
                        taken.append(f"{shot['id']}-{suffix}")
                        print(f"   saved {destination.name}")
        finally:
            subprocess.run(["./preview.sh", code, "1", "--stop"], cwd=folder, capture_output=True)
            server.terminate()
    return taken


# ---------- GeoGebra sketches on the Visualizations page (#578) ----------

def capture_geogebra_set(folder: Path) -> list[str]:
    """The Visualizations page's GeoGebra figure: MPM2D's The Slope-Angle
    Conjecture with its sketch opened (a tap) and drawn, light and dark.

    A preview of MPM2D made from its example content in a folder of its own
    (`--print-folder`; the course is the print set's), built by THIS tree's
    recipe as committed (`git archive HEAD`), as the Code page's figures are:
    the app plays no part in a picture of a class site, and the engine is in
    the website builder that recipe makes. `--print-folder` has no default
    here: ~/Plantoir Print is the print set's, and one made before the page
    was in the example content does not have it. A folder whose MPM2D does not have the page is
    refused rather than photographed as a 404 - BEFORE the recipe is
    mirrored into it when the course is already there, so a refused folder
    is left as it was: name a new folder, or delete that one.

    Returns the pictures taken, as `<id>-light` / `<id>-dark`.
    """
    shots = shots_of_kind("preview-page", scene="geogebra")
    if not shots:
        raise SystemExit("shots.json has no preview-page shot in the geogebra scene.")
    announce(f"Photographing the GeoGebra figure, in {folder}")
    code = PRINT_COURSE_CONFIG["course_code"]
    if workspace_has_course(folder, code):
        # Already made: look for the page before anything is written here.
        refuse_folder_without_geogebra_pages(folder, shots)
    recipe = committed_recipe()
    provision_print_course(folder, resources=recipe)
    refuse_folder_without_geogebra_pages(folder, shots)
    return photograph_preview_shots(folder, shots)


def refuse_folder_without_geogebra_pages(folder: Path, shots: list[dict]) -> None:
    """Stop, naming the page, when a shot's page is not in the folder's course."""
    for shot in shots:
        # The address is the file's path with each space a dash; the file's
        # own dashes stay (The-Slope-Angle-Conjecture is The Slope-Angle
        # Conjecture.md), so the page is looked for by its address.
        *folders, name = shot["capture"]["path"].strip("/").split("/")
        place = folder / "courses" / shot["capture"]["course"] / Path(*folders) if folders else \
            folder / "courses" / shot["capture"]["course"]
        found = False
        if place.is_dir():
            for entry in place.iterdir():
                if entry.suffix == ".md" and entry.stem.replace(" ", "-") == name:
                    found = True
        if not found:
            raise SystemExit(f"{shot['capture']['path']} is not in {folder}: it was made before the page was in "
                             "the example content. Name another folder with --print-folder, or delete this one.")


# ---------- The Quizzes page (#587) ----------

def capture_quiz_set(marketing: Path, demo: Path, only: list[str] | None = None) -> list[str]:
    """The Quizzes page's figures: one self-check question from each
    subject, just checked — mathematics (MCV4U), chemistry (SCH3U) and
    English (ENG2D) from the demo folder, computer science (ICS3U, a program
    run inside the question, and the page's score) from the marketing folder.

    Each folder is first given its planted pages — the demo folder's three
    quiz pages (folders.json → demo.plantedPages) and the marketing folder's
    Check Your Loops, brought up to date if it is still an earlier version —
    then this tree's committed recipe, and is previewed course by course
    (`photograph_preview_shots`). The demo folder is refused unless it HOLDS
    the demo courses (`demo_folders.identify`): while the v1.4.0 scenes run,
    the marketing folder sits at ~/Desktop/Teaching. Neither folder is
    moved: no path shows in these pictures.

    Returns the pictures taken, as `<id>-light` / `<id>-dark`.
    """
    import marketing_folder
    shots: list[dict] = []
    for shot in shots_of_kind("preview-page", scene="quizzes"):
        if only is None or shot["id"] in only:
            shots.append(shot)
    if only is not None and len(shots) != len(only):
        raise SystemExit(f"Not every one of {only} is a Quizzes page figure in shots.json.")
    folders: dict[str, Path] = {"demo": demo, "marketing": marketing}
    wanted: list[str] = []
    for shot in shots:
        if shot["capture"]["workspace"] not in wanted:
            wanted.append(shot["capture"]["workspace"])
    if "demo" in wanted and demo_folders.identify(demo) != "demo":
        raise SystemExit(f"{demo} does not hold the demo courses (ENG2D, MCV4U, SCH3U) and nothing else. "
                         "If the v1.4.0 scenes stopped part-way, the marketing folder may still be there: "
                         "put the folders back first.")
    if "marketing" in wanted:
        marketing_folder.refuse_foreign_courses(marketing)
    recipe = committed_recipe()
    taken: list[str] = []
    for workspace in wanted:
        folder = folders[workspace]
        announce(f"Photographing the Quizzes page's figures in {folder}")
        report = marketing_folder.Report()
        if workspace == "demo":
            demo_folders.apply_planted_pages(folder, report)
            if demo_folders.planted_page_problems(folder):
                raise SystemExit("The demo folder is missing a quiz page: "
                                 + "; ".join(demo_folders.planted_page_problems(folder)))
        else:
            marketing_folder.add_code_pages(folder, report)
            if report.named_and_skipped:
                raise SystemExit("The marketing folder is missing what the quiz figure needs. "
                                 "Make it first: capture.py --provision.")
        print(f"   {marketing_folder.summary(report)}")
        # Only the pages these figures show matter here: another planted
        # page (the Code page's Swift program) may be mid-revision for its
        # own figure, and is that figure's business.
        for shot in shots:
            capture = shot["capture"]
            if capture["workspace"] != workspace:
                continue
            page = capture["path"].strip("/").replace("-", " ")
            changed = f"left as you changed it: {capture['course']}/{page}.md"
            if changed in report.lines:
                raise SystemExit(f"{capture['course']}/{page}.md was changed by hand, so {shot['id']} would not be "
                                 "of the committed page. Put it back, or delete it to have it planted again.")
        ensure_launchers(folder, resources=recipe)
        mirror_toolchain(folder, resources=recipe)
        mine: list[dict] = []
        for shot in shots:
            if shot["capture"]["workspace"] == workspace:
                mine.append(shot)
        taken.extend(photograph_preview_shots(folder, mine))
    return taken


def main() -> int:
    parser = argparse.ArgumentParser(description="Capture every screenshot plantoir.app uses.")
    parser.add_argument("--workspace", default=str(DEFAULT_WORKSPACE),
                        help="the demo working folder (must be inside your home folder)")
    parser.add_argument("--provision", action="store_true",
                        help="make or reuse the kept marketing folder (ICS3U, ICS4U, the College Board "
                             "pages and both courses' correlations) for the v1.4.0 scenes")
    parser.add_argument("--provision-demo", action="store_true",
                        help="only create the demo courses (ENG2D, MCV4U, SCH3U) in the demo folder")
    parser.add_argument("--scenes", action="store_true", help="photograph every v1.4.0 scene")
    parser.add_argument("--dry-run", action="store_true",
                        help="prove each scene's set-up is reachable, launching nothing and changing nothing")
    parser.add_argument("--marketing-folder", default=str(MARKETING_FOLDER),
                        help="the kept marketing folder (must be inside your home folder)")
    parser.add_argument("--publish", action="store_true", help="only build and publish the demo sites")
    parser.add_argument("--app", action="store_true", help="only photograph the app")
    parser.add_argument("--only", default=None,
                        help="run just these, comma-separated: scene names (reference, two-maps, … — "
                             "see scenes.py) or, with --app, test names (test4Progress,test6Assistant)")
    parser.add_argument("--sites", action="store_true", help="only photograph the class websites")
    parser.add_argument("--phone", action="store_true",
                        help="only photograph the class site on the phone, both appearances")
    parser.add_argument("--skip-preflight", action="store_true",
                        help="skip the permission preflight — for back-to-back runs, when both "
                             "grants were exercised minutes ago and macOS still remembers them")
    parser.add_argument("--figures", action="store_true",
                        help="only reassemble the static figures from parts already captured")
    parser.add_argument("--colour-figures", action="store_true",
                        help="only re-take the three home pages and rebuild colour-schemes and light-and-dark")
    parser.add_argument("--browser-shots", default=None,
                        help="only re-take these class-site shots, comma-separated ids from shots.json")
    parser.add_argument("--print-set", action="store_true",
                        help="only photograph what printing does: a printable maths page with its Print "
                             "button, both appearances, and the handout it prints (v1.7.0)")
    parser.add_argument("--print-folder", default=None,
                        help="the working folder the print pictures are taken in (made when absent; "
                             "must be inside your home folder; ~/Plantoir Print for --print-set, "
                             "and required for --geogebra)")
    parser.add_argument("--geogebra", action="store_true",
                        help="only the Visualizations page's GeoGebra figure: a preview of MPM2D in "
                             "--print-folder, which it requires (#578)")
    parser.add_argument("--code", action="store_true",
                        help="only photograph the Code page's figures: runnable Python and Swift blocks "
                             "after Run, and a quiz just checked, from previews of the marketing folder (#562)")
    parser.add_argument("--code-shots", default=None,
                        help="with --code, only these figures, comma-separated ids (code-python,…)")
    parser.add_argument("--quizzes", action="store_true",
                        help="only photograph the Quizzes page's figures: a self-check question from each "
                             "subject, just checked, from previews of the demo and marketing folders (#587)")
    parser.add_argument("--quiz-shots", default=None,
                        help="with --quizzes, only these figures, comma-separated ids (quiz-math,…)")
    parser.add_argument("--hero", action="store_true",
                        help="only reassemble the hero composite from parts already captured")
    arguments = parser.parse_args()

    workspace = Path(arguments.workspace).expanduser()
    if Path.home() not in workspace.parents:
        raise SystemExit("The demo folder has to be inside your home folder, or the site builder sees it as empty.")

    marketing = Path(arguments.marketing_folder).expanduser()
    if Path.home() not in marketing.parents:
        raise SystemExit("The marketing folder has to be inside your home folder, or the site builder sees it as empty.")

    if arguments.dry_run:
        return scene_book.dry_run(marketing, ced_on_this_mac(marketing))

    only_scenes: list = []
    if arguments.only and not arguments.app:
        only_scenes = scene_book.scenes_for(arguments.only.split(","))
    if arguments.provision or arguments.scenes or only_scenes:
        SCRATCH.mkdir(parents=True, exist_ok=True)
        keeping_awake = stay_awake()
        try:
            if not arguments.skip_preflight:
                preflight_permissions()
            result = 0
            if arguments.provision:
                result = provision_marketing(marketing)
            if result == 0 and (arguments.scenes or only_scenes):
                result = run_scenes(marketing, only_scenes or list(scene_book.SCENES))
                rebuild_site()
                announce("Checking every picture's corners")
                if refuse_drawn_corners() != 0:
                    result = 1
        finally:
            keeping_awake.terminate()
        return result

    if arguments.colour_figures or arguments.browser_shots:
        keeping_awake = stay_awake()
        try:
            if not arguments.skip_preflight:
                preflight_permissions()
            if arguments.browser_shots:
                capture_browser_shots(arguments.browser_shots.split(","))
            if arguments.colour_figures:
                capture_colour_figures()
        finally:
            keeping_awake.terminate()
        rebuild_site()
        announce("Checking every picture's corners")
        return refuse_drawn_corners()

    if arguments.print_set:
        folder = Path(arguments.print_folder or PRINT_FOLDER).expanduser()
        if Path.home() not in folder.parents:
            raise SystemExit("The print folder has to be inside your home folder, or the site builder sees it as empty.")
        SCRATCH.mkdir(parents=True, exist_ok=True)
        keeping_awake = stay_awake()
        try:
            capture_print_set(folder)
        finally:
            keeping_awake.terminate()
        rebuild_site()
        announce("Checking every picture's corners")
        return refuse_drawn_corners()

    if arguments.geogebra:
        if not arguments.print_folder:
            parser.error("--geogebra needs --print-folder: a new folder inside your home folder "
                         "(~/Plantoir Print is the print set's, and may predate the sketch's page)")
        folder = Path(arguments.print_folder).expanduser()
        if Path.home() not in folder.parents:
            raise SystemExit("The folder has to be inside your home folder, or the site builder sees it as empty.")
        SCRATCH.mkdir(parents=True, exist_ok=True)
        keeping_awake = stay_awake()
        try:
            taken = capture_geogebra_set(folder)
        finally:
            keeping_awake.terminate()
        announce("Checking every picture's corners")
        result = refuse_drawn_corners()
        promote_captured_shots(taken)
        rebuild_site()
        return result

    if arguments.code:
        SCRATCH.mkdir(parents=True, exist_ok=True)
        keeping_awake = stay_awake()
        try:
            only_code = arguments.code_shots.split(",") if arguments.code_shots else None
            taken = capture_code_set(marketing, only_code)
        finally:
            keeping_awake.terminate()
        announce("Checking every picture's corners")
        result = refuse_drawn_corners()
        promote_captured_shots(taken)
        rebuild_site()
        return result

    if arguments.quizzes:
        SCRATCH.mkdir(parents=True, exist_ok=True)
        keeping_awake = stay_awake()
        try:
            only_quizzes = arguments.quiz_shots.split(",") if arguments.quiz_shots else None
            taken = capture_quiz_set(marketing, workspace, only_quizzes)
        finally:
            keeping_awake.terminate()
        announce("Checking every picture's corners")
        result = refuse_drawn_corners()
        promote_captured_shots(taken)
        rebuild_site()
        return result

    if arguments.hero:
        build_hero_figures()
        rebuild_site()
        return refuse_drawn_corners(["hero"])

    if arguments.phone:
        # No preflight: the phone shot is simctl and RocketSim end to end —
        # no Safari control, no UI automation — so neither permission dialog
        # can appear, and the smoke test would only cost a minute.
        announce("Photographing the class site on the phone")
        IMAGE_DIR.mkdir(parents=True, exist_ok=True)
        keeping_awake = stay_awake()
        try:
            for dark in (False, True):
                capture_phone(dark=dark)
        finally:
            keeping_awake.terminate()
        rebuild_site()
        return 0

    everything = not (arguments.provision_demo or arguments.publish or arguments.app
                      or arguments.sites or arguments.figures)
    SCRATCH.mkdir(parents=True, exist_ok=True)

    keeping_awake = stay_awake()
    try:
        if arguments.skip_preflight:
            print("   Skipping the permission preflight, as asked. If a capture "
                  "stalls on a system dialog, re-run without --skip-preflight.")
        else:
            preflight_permissions()
        if everything or arguments.provision_demo:
            provision(workspace)
        if everything or arguments.publish:
            publish_demo_sites(workspace)
        if everything or arguments.app:
            capture_app(workspace, only=arguments.only)
        if everything or arguments.sites:
            capture_sites(workspace)
            build_static_figures()
        if arguments.figures and not (everything or arguments.sites):
            build_static_figures()
        if everything or arguments.app or arguments.sites or arguments.figures:
            rebuild_site()
    finally:
        keeping_awake.terminate()

    announce("Checking every picture's corners")
    if refuse_drawn_corners() != 0:
        return 1
    announce("Done.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

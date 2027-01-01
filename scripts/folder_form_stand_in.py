"""
For the tests that run deploy.sh over a built site they wrote by hand: the
folder's form of that site (#849), made by the real folder_site.py as a build
for deploying makes it, and a build id for it to belong to.

`IN_A_STAND_IN_BUILD` is the same for a stand-in preview.sh, whose site is one
front page: shell, with `$built` the section's build folder.
"""
import os
import sys
from pathlib import Path

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import folder_site  # noqa: E402

IN_A_STAND_IN_BUILD = (
    'mkdir -p "$built/folder-site"\n'
    'cp -p "$built/public/index.html" "$built/folder-site/index.html"\n'
    'echo a-stand-in-build > "$built/.build-id"\n'
    'echo a-stand-in-build > "$built/.folder-site-build-id"\n'
)


def made_ready_for_a_folder(section: Path, build_id: str = "a-build") -> None:
    """`section` holds `public/`; give it the rest of what a build leaves."""
    (section / ".build-id").write_text(build_id + "\n", encoding="utf-8")
    folder_site.make_for_section(section / "public", section, build_id)

"""
Makes support/webfonts/: the fonts Plantoir offers, as a class website carries
them (#566). Run on purpose, by a person, never by a build:

    python3 support/webfonts/make_webfonts.py <a new, empty folder>

then read the difference and copy the folders and webfonts.json here. It asks
Google Fonts for each font exactly as scripts/site_fonts.py does (one request
for each role), and google/fonts for the font's own licence.
"""

import datetime
import hashlib
import json
import sys
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPOSITORY / "scripts"))
sys.dont_write_bytecode = True

import site_fonts  # noqa: E402

LICENCE_ADDRESS = "https://raw.githubusercontent.com/google/fonts/main/{folder}/{file}"
# The licence folder in google/fonts, where it is not ofl/<name>.
# Source Sans Pro is Source Sans 3's earlier name, and its folder went with it.
OTHER_LICENCE_FOLDERS = {
    "Source Sans Pro": ("ofl/sourcesans3", "OFL.txt"),
    "Ubuntu Mono": ("ufl/ubuntumono", "UFL.txt"),
}


def ask_for_the_plain_files(address: str) -> bytes:
    """
    Google answers some requests with files cut for that one request
    (fonts.gstatic.com/l/font?kit=...) and others with the font's plain files
    (/s/...), and changes between them from one minute to the next (measured
    2026-12-31: Inter and Roboto). The plain files are the ones a family's
    three requests share, so this asks until it is given those.
    """
    for _ in range(40):
        data = site_fonts.ask(address)
        if b"/l/font" not in data:
            return data
    raise SystemExit(f"Google kept answering with files of one request: {address}")


def main(target: Path) -> None:
    rules = json.loads((REPOSITORY / "contracts" / "shared-rules.json").read_text(encoding="utf-8"))
    families = {}
    for name in rules["siteFonts"]["carried"]:
        folder = name.lower().replace(" ", "-")
        source, licence = OTHER_LICENCE_FOLDERS.get(name, (f"ofl/{name.lower().replace(' ', '')}", "OFL.txt"))
        files = {}
        for role in site_fonts.ROLES:
            blocks, faces = site_fonts.faces_of(name, role, ask_for_the_plain_files)
            site_fonts.write_faces(target / folder, role, blocks, faces)
        (target / folder / licence).write_bytes(
            site_fonts.ask(LICENCE_ADDRESS.format(folder=source, file=licence)).replace(b"\r\n", b"\n"))
        for path in sorted((target / folder).iterdir()):
            files[path.name] = hashlib.sha256(path.read_bytes()).hexdigest()
        families[name] = {"folder": folder, "licence": licence, "files": files}
        print(f"{name}: {len(files)} files")
    manifest = {
        "note": "Made by make_webfonts.py from Google Fonts. Every file by its SHA-256; scripts/test_site_fonts.py checks them.",
        "made": datetime.date.today().isoformat(),
        "families": families,
    }
    (target / site_fonts.MANIFEST).write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main(Path(sys.argv[1]))

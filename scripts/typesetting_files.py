#!/usr/bin/env python3
"""
What the website builder carries to turn a `.tex` file into a PDF (#1254):
Tectonic, the line-breaking rules it needs, the Noto Sans fonts for
translations, and every typesetting file a handout or a vocabulary set uses,
fetched while the builder is MADE so that nothing is fetched while it is used.

    python3 typesetting_files.py programs <folder>        Tectonic, rules, fonts
    python3 typesetting_files.py files <folder> <pages>   the typesetting files
    python3 typesetting_files.py list <folder> <pages>    writes <pages>/files.txt
    python3 typesetting_files.py pack <folder> <archive>  makes Plantoir's own copy
    python3 typesetting_files.py versions                 what is pinned, in words

Each download is pinned and checked. The typesetting files are parts of one
very large file of Tectonic's own, its bundle. `files` fetches the ones named in
<pages>/files.txt, many at a time, typesets each page there, and then checks
that what it has is, byte for byte, the set pinned in FILES_SHA256. When Tectonic's
server does not give that set, the copies at FILES_COPY_ADDRESSES are asked.

`list` is for whoever works on Plantoir: after changing a page or FAMILIES it
lets Tectonic fetch what it needs one file at a time (five minutes), writes the
new files.txt and says the new FILES_SHA256.

The pins are `contracts/toolchain.json` -> pins (tectonic, lineBreakRules,
translationFonts); scripts/test_typesetting_files.py holds the two equal.
Standard library only, and https_trust.py beside it.

On a PC windows-app/Vendor/fetch-runtime.ps1 runs the same `programs` and
`files` while the installer is made: Tectonic is the project's own build for
Windows, and everything else is the same file.
"""
import gzip
import hashlib
import os
import platform
import re
import shutil
import struct
import subprocess
import sys
import tarfile
import tempfile
import time
import zipfile
from concurrent.futures import ThreadPoolExecutor
from io import BytesIO
from pathlib import Path
from xml.sax.saxutils import escape

# The Python a PC has in its runtime folder does not look beside the script.
sys.path.insert(0, str(Path(__file__).resolve().parent))
import https_trust  # noqa: E402

ON_A_PC = os.name == "nt"

TECTONIC_VERSION = "0.17.0"
TECTONIC_ADDRESS = (
    "https://github.com/tectonic-typesetting/tectonic/releases/download/"
    "tectonic%40{version}/tectonic-{version}-{machine}-unknown-linux-musl.tar.gz"
)
TECTONIC_SHA256 = {
    "aarch64": "b10954a95404f3ab2328d2fa59a5ebab8e657f893fab096f98be8db7c0c979b8",
    "x86_64": "8533d07f9ccbd7a65824b9e0459041bca34af1eb33daba48f59215593753a3b7",
}
# The project's own build for Windows, for the PC's runtime folder. There is none
# for Windows on ARM, where this one runs under Windows' own translation.
WINDOWS_TECTONIC_ADDRESS = (
    "https://github.com/tectonic-typesetting/tectonic/releases/download/"
    "tectonic%400.17.0/tectonic-0.17.0-x86_64-pc-windows-msvc.zip"
)
WINDOWS_TECTONIC_SHA256 = "f61ce51f0b0ade1015b7de7ef368541c5424e9756ecbd0d7af97d6d48030845f"
# The bundle of typesetting files this version uses: its address, as Tectonic
# writes it for a file's name, and Tectonic's own name for what is in it.
BUNDLE_NAME = "https,58,,47,,47,relay.fullyjustified.net,47,default_bundle_v33.tar"
BUNDLE_DIGEST = "6ffe055852f8faf66c0acbe1a7fb27f87b869a90bad1204f3bf4d9683f597c7c"
FILES_SHA256 = "05b99d187f8144561e6f0e660aaf52fc5825170c071c0030b5ff18529cfbe16a"

# Where Plantoir's own copy of the typesetting files is, asked in this order
# when Tectonic's server does not give them (as GeoGebra's zip has a second and
# a third address). plantoir.app's copy joins them, LAST (#1273), once the
# website serves it (RELEASING.md step 6). How a copy is made: documentation/02 ->
# "/opt/vendor/typesetting". It needs no checksum of its own: FILES_SHA256
# judges the files whichever address they came from.
FILES_COPY_ADDRESSES = (
    "https://github.com/russellgordon/plantoir/releases/download/mirror-typesetting-05b99d187f81/tectonic-files-05b99d187f81.tar.gz",
)

# Tectonic's own licence, and the licence of the parts of it that are not MIT.
TECTONIC_LICENCE = (
    f"https://raw.githubusercontent.com/tectonic-typesetting/tectonic/tectonic%40{TECTONIC_VERSION}/LICENSE",
    "814a258f76e420b25cb3c07172eb2b3956f34cefbf0a650413b78e65c425f306",
)
# Debian has the two texts in the website builder; a PC takes the repository's.
SYSTEM_LICENCES = Path("/usr/share/common-licenses")
OWN_LICENCES = Path(__file__).resolve().parent.parent / "support" / "typesetting" / "licences"
ABOUT_TECTONIC = f"""Tectonic {TECTONIC_VERSION}, unmodified, from its project's release.
Its own code is under the MIT License (LICENSE). The part that writes the PDF
is dvipdfmx's, under the GNU General Public License, version 2 or any later
version (GPL-2), and a few files are under the GNU Lesser General Public
License (LGPL-2.1). Source of this very version:
https://github.com/tectonic-typesetting/tectonic/tree/tectonic%40{TECTONIC_VERSION}
"""

# Tectonic for Linux leaves out the rules that say where a line of Chinese or
# Japanese may break, and stops on a page that asks for them
# ("failed to create linebreak iterator"). They are ICU's, and the version is
# the one inside that Tectonic.
ICU_VERSION = "71.1"
ICU_ADDRESS = "https://github.com/unicode-org/icu/releases/download/release-71-1/icu4c-71_1-data-bin-l.zip"
ICU_SHA256 = "a55588cb4064202b2d840e66c6147d48940795e30d9da11c1a5fc068b8b9a993"
ICU_PACKAGE = "icudt71l"

CJK_VERSION = "2.004"
CJK_COMMIT = "f8d157532fbfaeda587e826d4cd5b21a49186f7c"
LATIN_COMMIT = "0a1451a5c3f2aa196656118fa9ef1195a2186d7a"
CJK_ADDRESS = f"https://raw.githubusercontent.com/notofonts/noto-cjk/{CJK_COMMIT}/Sans/"
LATIN_ADDRESS = f"https://raw.githubusercontent.com/notofonts/notofonts.github.io/{LATIN_COMMIT}/fonts/"
# A server that answers nothing is given up on, so the second address is asked.
SECONDS_FOR_ONE_FILE = 90
# name -> (address, SHA-256)
FONTS = {
    "NotoSans-Regular.ttf": (LATIN_ADDRESS + "NotoSans/hinted/ttf/NotoSans-Regular.ttf", "478c558ea716033cd60c03438f628dfa75694dcf6b5f6d505a2f05fd2b4f3823"),
    "NotoSans-Bold.ttf": (LATIN_ADDRESS + "NotoSans/hinted/ttf/NotoSans-Bold.ttf", "1df075a380fc7cb898acf64c1f7b3b4dd780de3caa860178bf929de35817a913"),
    "NotoSansSC-Regular.otf": (CJK_ADDRESS + "SubsetOTF/SC/NotoSansSC-Regular.otf", "faa6c9df652116dde789d351359f3d7e5d2285a2b2a1f04a2d7244df706d5ea9"),
    "NotoSansSC-Bold.otf": (CJK_ADDRESS + "SubsetOTF/SC/NotoSansSC-Bold.otf", "c6cb5a93abaa9edc8ee7463b7ebb7f42d618d40e6ed2f7a5371c97b0b64767c0"),
    "NotoSansTC-Regular.otf": (CJK_ADDRESS + "SubsetOTF/TC/NotoSansTC-Regular.otf", "5bab0cb3c1cf89dde07c4a95a4054b195afbcfe784d69d75c340780712237537"),
    "NotoSansTC-Bold.otf": (CJK_ADDRESS + "SubsetOTF/TC/NotoSansTC-Bold.otf", "55420b259eb119bf5f2a0aadba10cf9d736c12d64ab93e78546d69ef5f43558b"),
    "NotoSansJP-Regular.otf": (CJK_ADDRESS + "SubsetOTF/JP/NotoSansJP-Regular.otf", "dff723ba59d57d136764a04b9b2d03205544f7cd785a711442d6d2d085ac5073"),
    "NotoSansJP-Bold.otf": (CJK_ADDRESS + "SubsetOTF/JP/NotoSansJP-Bold.otf", "1b0edfb500b73a4fa8a4fcaae1bbbd403994e08e73e3e0da37e70d3853f42c5f"),
    "NotoSansKR-Regular.otf": (CJK_ADDRESS + "SubsetOTF/KR/NotoSansKR-Regular.otf", "69975a0ac8472717870aefeab0a4d52739308d90856b9955313b2ad5e0148d68"),
    "NotoSansKR-Bold.otf": (CJK_ADDRESS + "SubsetOTF/KR/NotoSansKR-Bold.otf", "5a6ceb287ed2fc6cfc6213144ebea68cbd94b20fc9eb873d8486493bf02d9bda"),
    "OFL-NotoSans.txt": (LATIN_ADDRESS + "LICENSE", "f2095b08bed08b23a6fe26112fcd679a2bee3f002eef077eb05d215ed1051bd8"),
    "OFL.txt": (CJK_ADDRESS + "LICENSE", "6a73f9541c2de74158c0e7cf6b0a58ef774f5a780bf191f2d7ec9cc53efe2bf2"),
}

# Whole families out of Tectonic's bundle, taken by name: a page that sets one
# word in a size, a language or a shape the warm pages do not must still find
# its file here.
FAMILIES = (
    r"cm[a-z]*\d+\.(pfb|tfm)",                # Computer Modern, the maths
    r"(ms[ab]m|eu[a-z]+|rsfs)\d+\.(pfb|tfm)",  # the AMS signs, Fraktur, script
    r"(ec|ts1|rm)-lm.*\.tfm",                 # Latin Modern, the classic way
    r"lm[a-z0-9]*\.(pfb|tfm)",
    r"lm.*\.otf",                             # Latin Modern for fontspec
    r"[a-z0-9-]*\.ldf",                       # babel's languages
    r"babel.*",
    r"tikzlibrary.*",
    r"lst.*",                                 # listings' languages
    r"tcb.*",
    # How LaTeX finds those fonts, in every encoding, and its signs (pifont).
    r"(t1|ts1|ot1|oml|oms|omx|tu|u)(lm|cm|ms|eu|pzd|psy|rsfs)[a-z]*\.fd",
    r"uzdr\.(pfb|tfm)|upzd\.fd|pzdr\.tfm",
    # Times, Helvetica and Courier, for a page that asks for them.
    r"u(tm|hv|cr)[a-z0-9]+\.pfb|(p(tm|hv|cr)|z(ptm|psy))[a-z0-9]+\.(tfm|vf)",
    r"(t1|ts1|ot1|oml|oms|omx)(ptm|phv|pcr|ztm)[a-z]*\.fd|(mathptmx|helvet|courier)\.sty",
    r"DejaVuSans(Mono|Condensed)?(-[A-Za-z]+)?\.ttf",  # code, and signs Noto Sans has not
    # The classes a worksheet or a test is written in, and their sizes.
    r"(article|report|book|letter|exam|extarticle|extreport|standalone|minimal)\.cls",
    r"(size|bk)\d+\.clo",
)


# ---- Downloads -----------------------------------------------------------

def fetched(address: str, sha256: str) -> bytes:
    """The bytes at `address`, tried five times, and only ever the pinned ones."""
    trouble = ""
    for attempt in range(5):
        if attempt:
            time.sleep(5)
        try:
            with https_trust.open_address(address, timeout=60) as answer:
                content = answer.read()
        except OSError as error:
            trouble = str(error)
            continue
        found = hashlib.sha256(content).hexdigest()
        if found == sha256:
            return content
        trouble = f"its SHA-256 is {found}, not the pinned {sha256}"
    raise SystemExit(f"{address} did not give the pinned file: {trouble}")


def files_in_icu_package(content: bytes, folder: str) -> dict:
    """The files of one folder of an ICU data package (`icudt71l.dat`), by the
    name ICU looks for them under. The package is a header, a count, that many
    pairs of offsets (name, content), then the names and the contents."""
    start = struct.unpack_from("<H", content, 0)[0]
    count = struct.unpack_from("<I", content, start)[0]
    entries = []
    for index in range(count):
        entries.append(struct.unpack_from("<II", content, start + 4 + 8 * index))
    found = {}
    for index, (name_at, content_at) in enumerate(entries):
        name_start = start + name_at
        name = content[name_start:content.index(b"\0", name_start)].decode("ascii")
        end = start + entries[index + 1][1] if index + 1 < count else len(content)
        if name.split("/")[1] == folder:
            found[name] = content[start + content_at:end]
    return found


def font_list(fonts: Path, cache: Path) -> str:
    """Fontconfig's settings: the carried fonts and no others, so every computer
    makes the same PDF."""
    return (
        '<?xml version="1.0"?>\n<!DOCTYPE fontconfig SYSTEM "fonts.dtd">\n<fontconfig>\n'
        f"  <dir>{escape(str(fonts))}</dir>\n  <cachedir>{escape(str(cache))}</cachedir>\n</fontconfig>\n"
    )


# What the minted package runs, by this name, to colour code. On a PC pip's own
# pygmentize.exe holds the whole path of the Python it was installed with, and
# Plantoir's runtime folder is made on one computer and used on another, so
# this pair finds the Python and Pygments by where they are beside it.
PYGMENTIZE_CMD = '@"%~dp0..\\..\\..\\python\\python.exe" -X utf8 -B "%~dp0pygmentize.py" %*\r\n'
PYGMENTIZE_PY = """import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "pygments"))
from pygments.cmdline import main

sys.exit(main(sys.argv))
"""


def tectonic_in(folder: Path) -> Path:
    return folder / ("tectonic.exe" if ON_A_PC else "tectonic")


def tectonics_program() -> bytes:
    """Tectonic itself, out of its project's archive for this computer."""
    if ON_A_PC:
        with zipfile.ZipFile(BytesIO(fetched(WINDOWS_TECTONIC_ADDRESS, WINDOWS_TECTONIC_SHA256))) as packed:
            return packed.read("tectonic.exe")
    machine = platform.machine().lower()
    machine = {"arm64": "aarch64", "amd64": "x86_64"}.get(machine, machine)
    archive = fetched(TECTONIC_ADDRESS.format(version=TECTONIC_VERSION, machine=machine), TECTONIC_SHA256[machine])
    with tarfile.open(fileobj=BytesIO(archive)) as packed:
        return packed.extractfile("tectonic").read()


def write_pygmentize(folder: Path) -> None:
    programs = folder / "programs"
    programs.mkdir(exist_ok=True)
    (programs / "pygmentize.cmd").write_bytes(PYGMENTIZE_CMD.encode("ascii"))
    (programs / "pygmentize.py").write_bytes(PYGMENTIZE_PY.encode("ascii"))


def get_programs(folder: Path) -> None:
    folder.mkdir(parents=True, exist_ok=True)
    tectonic_in(folder).write_bytes(tectonics_program())
    tectonic_in(folder).chmod(0o755)
    if ON_A_PC:
        write_pygmentize(folder)

    licences = folder / "tectonic-licences"
    licences.mkdir(exist_ok=True)
    (licences / "README.txt").write_text(ABOUT_TECTONIC, encoding="utf-8")
    (licences / "LICENSE").write_bytes(fetched(*TECTONIC_LICENCE))
    for name in ("GPL-2", "LGPL-2.1"):
        shutil.copyfile((OWN_LICENCES if ON_A_PC else SYSTEM_LICENCES) / name, licences / name)

    with zipfile.ZipFile(BytesIO(fetched(ICU_ADDRESS, ICU_SHA256))) as packed:
        rules = files_in_icu_package(packed.read(ICU_PACKAGE + ".dat"), "brkitr")
        licence = packed.read("LICENSE")
    for name, content in rules.items():
        place = folder / "line-breaks" / name
        place.parent.mkdir(parents=True, exist_ok=True)
        place.write_bytes(content)
    (folder / "line-breaks" / "LICENSE").write_bytes(licence)

    fonts = folder / "fonts"
    fonts.mkdir(exist_ok=True)
    for name, (address, sha256) in FONTS.items():
        (fonts / name).write_bytes(fetched(address, sha256))
    (folder / "fonts.conf").write_text(font_list(fonts, folder / "font-cache"), encoding="utf-8")


# ---- The typesetting files ------------------------------------------------

class NotGiven(Exception):
    """One address did not give the pinned typesetting files."""


def surroundings(folder: Path, work: Path = None) -> dict:
    """The environment Tectonic runs in: everything it reads is in `folder`.

    On a PC `folder` was filled on the computer that made the installer, so the
    list of fonts inside it names folders of that computer: a list of this
    computer's is written in `work`, which is thrown away. There too the page's
    own programs, pygmentize and python, are Plantoir's and come first."""
    environment = dict(os.environ)
    environment["TECTONIC_CACHE_DIR"] = str(folder / "files")
    environment["ICU_DATA"] = str(folder / "line-breaks")
    environment["FONTCONFIG_FILE"] = str(folder / "fonts.conf")
    if ON_A_PC:
        environment["PATH"] = os.pathsep.join(
            (str(folder / "programs"), str(Path(sys.executable).parent), environment.get("PATH", ""))
        )
        if work is not None:
            fonts = work / "fonts.conf"
            fonts.write_text(font_list(folder / "fonts", work / "font-cache"), encoding="utf-8")
            environment["FONTCONFIG_FILE"] = str(fonts)
    return environment


def names_in_families(index_text: str) -> list:
    """The bundle's files that belong to FAMILIES, out of its own index (one
    `name offset length` a line)."""
    wanted = re.compile("|".join(f"(?:{family})" for family in FAMILIES))
    names = set()
    for line in index_text.splitlines():
        parts = line.split(" ")
        if len(parts) == 3 and wanted.fullmatch(parts[0]):
            names.add(parts[0])
    return sorted(names)


def fetch_named(folder: Path, names: list) -> None:
    """Every file named, fetched by Tectonic itself (`bundle cat`, which keeps
    what it fetches) sixteen at a time. Tectonic and not this program, because
    the server that holds the bundle refuses Python's own downloads."""
    def fetch(name: str) -> None:
        command = [str(tectonic_in(folder)), "-X", "bundle", "cat", name]
        said = b""
        for attempt in range(4):
            if attempt:
                time.sleep(5)
            try:
                run = subprocess.run(
                    command, env=surroundings(folder), cwd=folder, capture_output=True, timeout=SECONDS_FOR_ONE_FILE,
                )
            except subprocess.TimeoutExpired:
                said = b"no answer"
                continue
            if run.returncode == 0:
                return
            said = run.stderr[-500:]
        raise NotGiven(f"{name} could not be fetched: {said.decode('utf-8', 'replace')}")

    fetch(names[0])  # alone: the first also fetches the bundle's index
    with ThreadPoolExecutor(max_workers=16) as workers:
        for _ in workers.map(fetch, names):
            pass


def page_that_opens(names: list) -> str:
    """A page that opens every file named, which makes Tectonic fetch it."""
    lines = [r"\documentclass{article}", r"\newread\carried", r"\begin{document}x"]
    for name in names:
        lines.append(rf"\openin\carried={name}\relax\closein\carried")
    lines.append(r"\end{document}")
    return "\n".join(lines) + "\n"


def hash_of_files(data: Path) -> str:
    """One SHA-256 over every typesetting file: its name, then its bytes."""
    whole = hashlib.sha256()
    for path in sorted(data.iterdir(), key=lambda entry: entry.name):
        whole.update(path.name.encode("utf-8") + b"\0")
        whole.update(hashlib.sha256(path.read_bytes()).digest())
    return whole.hexdigest()


def typeset(folder: Path, page: Path, out: Path, only_cached: bool = False) -> None:
    """One page typeset, with the network unless `only_cached`, tried five
    times: a dropped connection leaves what already came, and the next try
    carries on."""
    command = [str(tectonic_in(folder))]
    if only_cached:
        command.append("--only-cached")
    command += [
        "-Z", "shell-escape", "-Z", f"shell-escape-cwd={out}",
        "--outdir", str(out), str(page),
    ]
    said = ""
    for attempt in range(5):
        if attempt:
            time.sleep(5)
        run = subprocess.run(command, env=surroundings(folder), capture_output=True, text=True, errors="replace")
        if run.returncode == 0:
            return
        said = run.stdout[-1500:] + run.stderr[-1500:]
    raise NotGiven(f"{page.name} could not be typeset while the website builder was made:\n{said}")


def typeset_every(folder: Path, pages: Path, and_families: bool, only_cached: bool = False) -> None:
    out = Path(tempfile.mkdtemp())
    try:
        for page in sorted(pages.glob("*.tex")):
            typeset(folder, page, out, only_cached)
        if and_families:
            index = data_folder(folder).with_name(BUNDLE_DIGEST + ".index").read_text(encoding="utf-8")
            families = out / "families.tex"
            families.write_text(page_that_opens(names_in_families(index)), encoding="utf-8")
            typeset(folder, families, out)
    finally:
        shutil.rmtree(out)


def data_folder(folder: Path) -> Path:
    return folder / "files" / "bundles" / "data" / BUNDLE_DIGEST


def from_tectonics_server(folder: Path, pages: Path) -> None:
    names = (pages / "files.txt").read_text(encoding="utf-8").split()
    fetch_named(folder, names)
    typeset_every(folder, pages, and_families=False)


def packed_files(folder: Path) -> bytes:
    """Plantoir's own copy: the carried files and nothing else, in one archive
    that is the same bytes every time it is made."""
    plain = BytesIO()
    with tarfile.open(fileobj=plain, mode="w", format=tarfile.USTAR_FORMAT) as archive:
        for path in sorted(data_folder(folder).iterdir(), key=lambda entry: entry.name):
            member = tarfile.TarInfo(path.name)
            member.size = path.stat().st_size
            with path.open("rb") as content:
                archive.addfile(member, content)
    return gzip.compress(plain.getvalue(), compresslevel=9, mtime=0)


def unpack_files(folder: Path, archive: bytes) -> None:
    """Puts the copy where Tectonic looks, as if Tectonic had fetched it: the
    files, a list of them, and which bundle they belong to."""
    data = data_folder(folder)
    data.mkdir(parents=True)
    index = []
    try:
        with tarfile.open(fileobj=BytesIO(archive), mode="r:gz") as packed:
            for member in packed:
                if not member.isfile() or "/" in member.name or member.name in ("", ".", ".."):
                    raise NotGiven(f"it holds something that is no typesetting file: {member.name}")
                content = packed.extractfile(member).read()
                (data / member.name).write_bytes(content)
                index.append(f"{member.name} 0 {len(content)}\n")
    except (tarfile.TarError, EOFError, OSError) as error:
        raise NotGiven(str(error))
    data.with_name(BUNDLE_DIGEST + ".index").write_text("".join(index), encoding="utf-8")
    hashes = folder / "files" / "bundles" / "hashes"
    hashes.mkdir(parents=True)
    (hashes / BUNDLE_NAME).write_text(BUNDLE_DIGEST + "\n", encoding="utf-8")


def from_a_copy(folder: Path, pages: Path, address: str) -> None:
    try:
        with https_trust.open_address(address, timeout=60) as answer:
            archive = answer.read()
    except Exception as error:  # an answer cut short is no OSError
        raise NotGiven(f"{type(error).__name__}: {error}")
    unpack_files(folder, archive)
    typeset_every(folder, pages, and_families=False, only_cached=True)


TECTONICS_SERVER = "Tectonic's own server"


def get_files(folder: Path, pages: Path) -> None:
    """The pinned files, from Tectonic's own server, else from Plantoir's copy.
    The same hash judges both, so an address that gives anything else is
    passed over like one that did not answer."""
    for address in ("", *FILES_COPY_ADDRESSES):
        shutil.rmtree(folder / "files", ignore_errors=True)
        try:
            if address:
                from_a_copy(folder, pages, address)
            else:
                from_tectonics_server(folder, pages)
            found = hash_of_files(data_folder(folder))
            if found == FILES_SHA256:
                return
            trouble = f"FILES_SHA256 would be {found}"
        except NotGiven as error:
            trouble = str(error)
        print(f"{address or TECTONICS_SERVER} did not give the pinned typesetting files: {trouble}", flush=True)
    raise SystemExit("No address gave the pinned typesetting files.")


def list_files(folder: Path, pages: Path) -> None:
    typeset_every(folder, pages, and_families=True)
    names = sorted(path.name for path in data_folder(folder).iterdir())
    (pages / "files.txt").write_text("\n".join(names) + "\n", encoding="utf-8")
    print(f"{len(names)} files. FILES_SHA256 is {hash_of_files(data_folder(folder))}")


def main(arguments: list) -> None:
    if arguments == ["versions"]:
        print(f"Tectonic {TECTONIC_VERSION}, ICU {ICU_VERSION}, Noto Sans CJK {CJK_VERSION}")
    elif len(arguments) == 3 and arguments[0] == "pack":
        archive = packed_files(Path(arguments[1]))
        Path(arguments[2]).write_bytes(archive)
        print(f"{len(archive)} bytes, SHA-256 {hashlib.sha256(archive).hexdigest()}")
    elif len(arguments) == 2 and arguments[0] == "programs":
        get_programs(Path(arguments[1]))
    elif len(arguments) == 3 and arguments[0] == "files":
        get_files(Path(arguments[1]), Path(arguments[2]))
    elif len(arguments) == 3 and arguments[0] == "list":
        list_files(Path(arguments[1]), Path(arguments[2]))
    else:
        raise SystemExit(__doc__)


if __name__ == "__main__":
    main(sys.argv[1:])

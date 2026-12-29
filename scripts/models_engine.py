#!/usr/bin/env python3
"""
What turns a 3D model on a class website (#691): the ONE recipe that takes
three.js's own package and keeps the files a site carries.

    python3 models_engine.py adapt <three-0.188.0.tgz> <out folder>
    python3 models_engine.py version     # the pinned version, which the
                                         # Dockerfile checks against its own

Run by the Dockerfile into /opt/vendor/three, and by Windows'
fetch-runtime.ps1 into runtime\\vendor\\three, so both platforms carry
byte-identical files. Standard library only.

What it does, and refuses:

1. checks the package's SHA-256 against TGZ_SHA256 (the pin in
   contracts/toolchain.json -> pins -> three; test_models_engine.py holds the
   two together) and refuses any other file;
2. keeps the EIGHT modules in KEPT (the library's two, the readers of STL and
   GLB files, the camera's controls, the light a model stands in, and the two
   helpers the GLB reader needs) and the licence, side by side in one folder.
   Everything else is left out, the Draco and KTX2 readers among them: they
   start a `blob:` worker, which a published site's content security policy
   refuses (scripts/netlify_badge.py), so a model packed that way is a Problem
   instead (modelFences.words.reasons.packed);
3. makes one exact replacement for each address a module imports another by
   (REPLACEMENTS): `three` and `../utils/...` become the file beside it; and
   takes an example address out of two comments. Each must match EXACTLY
   ONCE, or the recipe refuses: three.js has changed its files and the list
   has to be read again;
4. writes a README.txt naming the version, the licence and what was changed;
5. writes everything into a temporary folder beside <out> and renames it into
   place only when every step has succeeded, so a refusal writes nothing.

REJECTED: a bundler (esbuild) that makes one minified file. The package holds
no minified build, so it would add a program to both platforms' recipes to
save a student about 0.2 MB once; and an import map in the page, which is an
inline script the policy would need another fingerprint for. The page's own
half, plantoir-viewer.js, is laid over this folder from support/gated/three/
(page_features.install_print_engine), as Python's worker is.
"""

from __future__ import annotations

import hashlib
import os
import shutil
import sys
import tarfile
import tempfile
from pathlib import Path

# The pin: contracts/toolchain.json -> pins -> three (`value`, `sha256`). A
# literal, because the image layer that runs this has no contracts/ yet; the
# test holds the two together.
VERSION = "0.188.0"
TGZ_SHA256 = "6a831e501974e52888e996ef7f02dd6e4d964e469717f3171249a14049d8b8d9"
SOURCE = "https://registry.npmjs.org/three/-/three-0.188.0.tgz"

# (where it is in the package, what it is called in a site).
KEPT = (
    ("package/build/three.module.js", "three.module.js"),
    ("package/build/three.core.js", "three.core.js"),
    ("package/examples/jsm/loaders/STLLoader.js", "STLLoader.js"),
    ("package/examples/jsm/loaders/GLTFLoader.js", "GLTFLoader.js"),
    ("package/examples/jsm/controls/OrbitControls.js", "OrbitControls.js"),
    ("package/examples/jsm/environments/RoomEnvironment.js", "RoomEnvironment.js"),
    ("package/examples/jsm/utils/BufferGeometryUtils.js", "BufferGeometryUtils.js"),
    ("package/examples/jsm/utils/SkeletonUtils.js", "SkeletonUtils.js"),
    ("package/LICENSE", "LICENSE"),
)

_LIBRARY = ("} from 'three';", "} from './three.module.js';")
# (file, the text three.js ships, what it becomes).
REPLACEMENTS = (
    ("STLLoader.js",) + _LIBRARY,
    ("GLTFLoader.js",) + _LIBRARY,
    ("GLTFLoader.js", "from '../utils/BufferGeometryUtils.js';", "from './BufferGeometryUtils.js';"),
    ("GLTFLoader.js", "from '../utils/SkeletonUtils.js';", "from './SkeletonUtils.js';"),
    # A comment's example address, which reads as an import to the check that
    # writes a site's content security policy (netlify_badge): that policy
    # would have allowed a host nobody named.
    ("GLTFLoader.js", "will be loaded from 'https://my-cnd-server.com/assets/models/model.bin'", "will be loaded from there"),
    ("GLTFLoader.js", "will be loaded from 'https://my-cnd-server.com/assets/textures/texture.png'",
     "will be loaded from there"),
    ("OrbitControls.js",) + _LIBRARY,
    ("RoomEnvironment.js",) + _LIBRARY,
    ("BufferGeometryUtils.js",) + _LIBRARY,
    ("SkeletonUtils.js",) + _LIBRARY,
)

# The largest kept file is 1.5 MB; a package that claims more is not the one
# that was read.
MAX_FILE_BYTES = 8 * 1024 * 1024


class Refusal(Exception):
    """The package is not the one this recipe was written for. Nothing is written."""


def sha256_of(path: Path) -> str:
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        for block in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def apply_replacements(name: str, text: str, replacements=REPLACEMENTS) -> str:
    """Every replacement for `name`, each required to match exactly once."""
    for file, old, new in replacements:
        if file != name:
            continue
        found = text.count(old)
        if found != 1:
            raise Refusal(f"{name}: expected {old!r} exactly once, found it {found} time(s). three.js has "
                          f"changed this file; read it again before the pin moves.")
        text = text.replace(old, new)
    return text


def readme_text() -> str:
    lines = [
        f"three.js {VERSION}, as a Plantoir class website carries it (#691): what lets a",
        "student turn a 3D model.",
        "",
        "MIT licence, Copyright (c) 2010-2026 three.js authors: the LICENSE file beside this one.",
        "",
        f"Source: {SOURCE}",
        f"SHA-256 of that package: {TGZ_SHA256}",
        "",
        "Kept: the library's two modules, STLLoader, GLTFLoader, OrbitControls,",
        "RoomEnvironment, BufferGeometryUtils and SkeletonUtils.",
        "Changed: the addresses those modules import each other by, so the files work side",
        "by side in this folder, and an example address in two comments.",
        "plantoir-viewer.js and plantoir-view-rules.js are Plantoir's own.",
        "",
    ]
    return "\n".join(lines)


def adapt(tgz_path, out_dir, expected_sha256: str = TGZ_SHA256) -> dict:
    """
    Make the site's copy at `out_dir`. Answers {"files": count, "bytes":
    total}. Raises Refusal, and writes nothing, when the package or a
    replacement is not what was read.
    """
    tgz_path = Path(tgz_path)
    out_dir = Path(out_dir)
    actual = sha256_of(tgz_path)
    if actual != expected_sha256:
        raise Refusal(f"{tgz_path.name} has SHA-256 {actual}, not the pinned {expected_sha256}.")

    out_dir.parent.mkdir(parents=True, exist_ok=True)
    staging = Path(tempfile.mkdtemp(prefix=".three-staging-", dir=str(out_dir.parent)))
    try:
        total = 0
        with tarfile.open(tgz_path, "r:gz") as package:
            for inside, name in KEPT:
                try:
                    member = package.getmember(inside)
                except KeyError:
                    raise Refusal(f"the package has no {inside}.") from None
                if not member.isfile() or member.size > MAX_FILE_BYTES:
                    raise Refusal(f"{inside} is not the file that was read.")
                data = package.extractfile(member).read()
                if name.endswith(".js"):
                    data = apply_replacements(name, data.decode("utf-8")).encode("utf-8")
                (staging / name).write_bytes(data)
                total += len(data)
        readme = readme_text().encode("utf-8")
        (staging / "README.txt").write_bytes(readme)
        total += len(readme)

        # mkdtemp makes the folder 0700, and the rename keeps that: the site
        # build runs as another user and must be able to read it.
        os.chmod(staging, 0o755)
        previous = None
        if out_dir.exists():
            previous = out_dir.with_name(out_dir.name + ".previous")
            if previous.exists():
                shutil.rmtree(previous)
            os.replace(out_dir, previous)
        os.replace(staging, out_dir)
        if previous is not None:
            shutil.rmtree(previous, ignore_errors=True)
        return {"files": len(KEPT) + 1, "bytes": total}
    finally:
        if staging.exists():
            shutil.rmtree(staging, ignore_errors=True)


def main(argv) -> int:
    if len(argv) == 2 and argv[1] == "version":
        print(VERSION)
        return 0
    if len(argv) != 4 or argv[1] != "adapt":
        print("Usage: models_engine.py adapt <three-0.188.0.tgz> <out folder>", file=sys.stderr)
        return 2
    try:
        outcome = adapt(argv[2], argv[3])
    except Refusal as refusal:
        print(f"What shows 3D models was not set up: {refusal}", file=sys.stderr)
        return 1
    print(f"three.js {VERSION}: {outcome['files']} files, {outcome['bytes']:,} bytes.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv))

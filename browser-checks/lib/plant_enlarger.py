#!/usr/bin/env python3
"""Plants the page browser-checks/picture_enlarger.mjs reads (#1060).

    python3 browser-checks/lib/plant_enlarger.py plant  <course folder>
    python3 browser-checks/lib/plant_enlarger.py remove <course folder>

A script of its own, not a piece of verify.sh, so the same check can be run
on Windows. Two plain pages and three plain pictures; `remove` takes out
exactly those files, by name.
"""

import struct
import sys
import zlib
from pathlib import Path

PAGE = "Picture Enlarger Fixture.md"
OTHER_PAGE = "Picture Enlarger Target.md"
# name -> (width, height). The large one is wider and taller than the check's
# window; the middling one is larger than it is shown and smaller than the
# window, so there is an outside to press; the small one is shown whole.
PICTURES = {
    "plantoir-enlarger-large.png": (2800, 1800),
    "plantoir-enlarger-middling.png": (900, 400),
    "plantoir-enlarger-small.png": (200, 100),
    "plantoir-enlarger-icon.png": (128, 128),
    "plantoir-enlarger-nearly.png": (410, 200),
}


def png(width: int, height: int) -> bytes:
    """A picture of plain stripes, in greys."""
    rows = bytearray()
    for y in range(height):
        rows.append(0)
        rows.extend(bytes([200 if (y // 20) % 2 == 0 else 120]) * width)

    def chunk(kind: bytes, body: bytes) -> bytes:
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))

    header = struct.pack(">IIBBBBB", width, height, 8, 0, 0, 0, 0)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
            + chunk(b"IDAT", zlib.compress(bytes(rows))) + chunk(b"IEND", b""))


def paragraphs(first: int, count: int) -> str:
    text = ""
    for number in range(first, first + count):
        text += (f"Paragraph {number}: the class works out the slope of a line through two given points, "
                 "then checks it against a graph drawn on the board.\n\n")
    return text


def page() -> str:
    return (
        "---\ntitle: Picture Enlarger Fixture\n---\n"
        "Pictures shown smaller than they are (plantoir-enlarger-1060).\n\n"
        + paragraphs(1, 12)
        + "![The whole window|600](Media/plantoir-enlarger-large.png)\n\n"
        + paragraphs(13, 4)
        + "![[plantoir-enlarger-middling.png|400]]\n\n"
        + paragraphs(17, 4)
        + "![A small picture](Media/plantoir-enlarger-small.png)\n\n"
        + "[![A picture that is a link|300](Media/plantoir-enlarger-large.png)](Picture%20Enlarger%20Target.md)\n\n"
        + "Press the button that looks like ![An icon|24](Media/plantoir-enlarger-icon.png) in the toolbar.\n\n"
        + "![Nearly its own size|400](Media/plantoir-enlarger-nearly.png)\n\n"
        + "> [!note]- A folded box\n> ![A picture in a folded box|300](Media/plantoir-enlarger-large.png)\n\n"
        + paragraphs(21, 12))


def main() -> int:
    if len(sys.argv) != 3 or sys.argv[1] not in ("plant", "remove"):
        print(__doc__)
        return 2
    course = Path(sys.argv[2])
    if not course.is_dir():
        print(f"plant_enlarger: no course folder at {course}")
        return 1
    media = course / "Media"
    if sys.argv[1] == "remove":
        for path in [course / PAGE, course / OTHER_PAGE] + [media / name for name in PICTURES]:
            path.unlink(missing_ok=True)
        return 0
    media.mkdir(exist_ok=True)
    for name, (width, height) in PICTURES.items():
        (media / name).write_bytes(png(width, height))
    (course / PAGE).write_text(page(), encoding="utf-8")
    (course / OTHER_PAGE).write_text(
        "---\ntitle: Picture Enlarger Target\n---\nWhere the picture that is a link leads.\n", encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main())

#!/usr/bin/env python3
"""
Small 3D model files made in code, for the tests and the rendered checks of
#691. Every one is a cube (or a deliberately broken one), so no file of a
teacher's, and nothing with a licence of its own, is ever kept in this
repository. Not used by a build.
"""

import json
import struct

_CORNERS = [(x, y, z) for x in (0, 10) for y in (0, 10) for z in (0, 10)]
_SIDES = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]


def triangles() -> list:
    """A 10 by 10 by 10 cube's twelve triangles, each three corners."""
    found = []
    for a, b, c, d in _SIDES:
        found.append((_CORNERS[a], _CORNERS[b], _CORNERS[c]))
        found.append((_CORNERS[a], _CORNERS[c], _CORNERS[d]))
    return found


def binary_stl(header: bytes = b"made in code", after: bytes = b"") -> bytes:
    data = header.ljust(80, b" ")[:80] + struct.pack("<I", 12)
    for corners in triangles():
        data += struct.pack("<3f", 0, 0, 0)
        for corner in corners:
            data += struct.pack("<3f", *corner)
        data += struct.pack("<H", 0)
    return data + after


def text_stl() -> bytes:
    lines = ["solid cube"]
    for corners in triangles():
        lines += ["facet normal 0 0 0", " outer loop"]
        lines += [f"  vertex {x} {y} {z}" for x, y, z in corners]
        lines += [" endloop", "endfacet"]
    lines.append("endsolid cube")
    return ("\n".join(lines) + "\n").encode("ascii")


def glb(change=None) -> bytes:
    """A minimal GLB of the cube, red. `change(said)` may alter its
    description first, for the ones a site must refuse."""
    positions = b""
    for corners in triangles():
        for corner in corners:
            positions += struct.pack("<3f", *corner)
    said = {
        "asset": {"version": "2.0"}, "scene": 0, "scenes": [{"nodes": [0]}], "nodes": [{"mesh": 0}],
        "meshes": [{"primitives": [{"attributes": {"POSITION": 0}, "material": 0}]}],
        "materials": [{"pbrMetallicRoughness": {"baseColorFactor": [0.8, 0.1, 0.1, 1],
                                                "metallicFactor": 0, "roughnessFactor": 0.6}}],
        "accessors": [{"bufferView": 0, "componentType": 5126, "count": 36, "type": "VEC3",
                       "min": [0, 0, 0], "max": [10, 10, 10]}],
        "bufferViews": [{"buffer": 0, "byteLength": len(positions)}],
        "buffers": [{"byteLength": len(positions)}],
    }
    if change is not None:
        change(said)
    text = json.dumps(said).encode("utf-8")
    text += b" " * (-len(text) % 4)
    body = struct.pack("<I4s", len(text), b"JSON") + text
    body += struct.pack("<I4s", len(positions), b"BIN\0") + positions
    return struct.pack("<4sII", b"glTF", 2, 12 + len(body)) + body

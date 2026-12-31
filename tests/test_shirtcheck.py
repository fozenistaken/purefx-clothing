import math
import struct
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import main, run_engine, write_json


def tube(radius, facing_out=True, n=48, rows=10, z0=0.0, z1=0.5):
    """A closed tube round the z axis: points, triangles (outward-facing unless facing_out is False)."""
    pts = [(radius * math.cos(2 * math.pi * i / n), radius * math.sin(2 * math.pi * i / n), z0 + (z1 - z0) * j / rows)
           for j in range(rows + 1) for i in range(n)]
    tris = []
    for j in range(rows):
        for i in range(n):
            a, b = j * n + i, j * n + (i + 1) % n
            c, d = a + n, b + n
            quad = [(a, b, d), (a, d, c)]
            tris += [t if facing_out else (t[0], t[2], t[1]) for t in quad]
    return pts, tris


def merge(*meshes):
    pts, tris = [], []
    for p, t in meshes:
        base = len(pts)
        pts += p
        tris += [tuple(i + base for i in tri) for tri in t]
    return pts, tris


def write_bin(path, mesh, bone=lambda p: 0):
    pts, tris = mesh
    flat = [i for t in tris for i in t]
    data = struct.pack("<II", len(pts), len(flat)) + b"".join(struct.pack("<fff", *p) for p in pts)
    data += b"".join(bytes([bone(p), 0, 0, 0]) for p in pts) + bytes([255, 0, 0, 0] * len(pts)) + struct.pack(f"<{len(flat)}I", *flat)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(data)


class ShirtCheck(unittest.TestCase):
    """Body skin at 12 cm round the middle; the shirt must stay under the top's outside."""

    def check(self, top, shirt):
        with tempfile.TemporaryDirectory(prefix="purefx-shirtcheck-") as tmp:
            w = Path(tmp)
            write_bin(w / "assets" / "arm15.bin", tube(0.12))
            write_bin(w / "tops" / "top_m_x_1.bin", top)
            write_bin(w / "fit" / "t" / "shirt" / "m_x_1.bin", shirt)
            write_json(w / "state.json", {"Picks": {"m:x:1": {}}, "Optional": [], "TeeOnly": []})
            r = run_engine("shirtcheck", w)
            self.assertIn(r.returncode, (0, 1), r.stdout + r.stderr)
            return r.returncode, r.stdout

    def test_shirt_under_the_top_passes(self):
        code, out = self.check(tube(0.15), tube(0.13))
        self.assertEqual(code, 0, out)

    def test_shirt_in_front_of_the_top_fails(self):
        code, out = self.check(tube(0.14), tube(0.15))
        self.assertEqual(code, 1, out)
        self.assertIn("FAIL m:x:1 t", out)

    def test_top_inside_the_skin_still_covers(self):
        # a top made on a slimmer chest: its outside lies 1 cm inside the reference skin
        code, out = self.check(tube(0.11), tube(0.125))
        self.assertEqual(code, 1, out)

    def test_shirt_inside_double_sided_cloth_is_hidden(self):
        # outer face at 16 cm, the cloth's inner face (facing the body) at 14.5 cm, shirt between them
        code, out = self.check(merge(tube(0.16), tube(0.145, facing_out=False)), tube(0.15))
        self.assertEqual(code, 0, out)


if __name__ == "__main__":
    main()

import math
import struct
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import main, run_engine
from test_shirtcheck import tube, write_bin

UPPER_ARM = 40
ARM = tube(0.05, rows=25)


def sleeve(upto, radius=0.056):
    pts, tris = tube(radius, rows=50)
    return pts, [t for t in tris if max(pts[i][2] for i in t) < upto + 0.001]


class Sleeve(unittest.TestCase):
    """An arm 5 cm round the middle and 50 cm long; sleeves cover it from below."""

    def write_arm(self, path, arm=ARM, bone=UPPER_ARM):
        write_bin(path, arm)
        data, n = bytearray(path.read_bytes()), len(arm[0])
        data[8 + 12 * n:8 + 16 * n] = bytes([bone, 0, 0, 0] * n)
        path.write_bytes(data)

    def points(self, *tops, bone=UPPER_ARM, body=ARM):
        with tempfile.TemporaryDirectory(prefix="purefx-sleeve-") as tmp:
            arm, cloth = Path(tmp) / "arm.bin", [Path(tmp) / f"top_{i}.bin" for i in range(len(tops))]
            self.write_arm(arm, body, bone)
            for f, t in zip(cloth, tops):
                write_bin(f, t)
            r = run_engine("sleevehidden", arm, *cloth)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            return {tuple(round(x, 3) for x in body[0][int(i)]) for i in r.stdout.split("hidden:")[1].split()}

    def hidden(self, *tops, **kw):
        return {p[2] for p in self.points(*tops, **kw)}

    def test_skin_deep_in_the_sleeve_goes_and_the_hem_keeps_its_skin(self):
        gone = self.hidden(sleeve(0.4))
        self.assertIn(0.2, gone)
        self.assertLess(max(gone), 0.38)

    def test_an_arm_two_tops_wear_keeps_what_one_of_them_shows(self):
        self.assertLess(max(self.hidden(sleeve(0.4), sleeve(0.3))), 0.28)

    def test_a_bare_arm_stays_whole(self):
        self.assertEqual(self.hidden(sleeve(0.4), sleeve(0.02)), set())

    def test_skin_that_pokes_through_the_sleeve_is_not_bare(self):
        pts, tris = sleeve(0.4)
        dent = [(x * 0.8, y * 0.8, z) if x > 0.04 and 0.15 < z < 0.25 else (x, y, z) for x, y, z in pts]
        self.assertIn(0.2, self.hidden((dent, tris)))

    def test_a_hole_in_the_sleeve_keeps_its_skin(self):
        pts, tris = sleeve(0.4)
        torn = [t for t in tris if not all(pts[i][0] > 0 and 0.17 < pts[i][2] < 0.23 for i in t)]
        kept = self.points((pts, tris)) - self.points((pts, torn))
        self.assertTrue(any(p[0] > 0.04 and p[2] == 0.2 for p in kept))
        self.assertEqual({p[2] for p in kept if not 0.12 < p[2] < 0.28}, set())

    def radius(self, height, top):
        """How thick a thinned arm (3 cm inside the sleeve, 5 cm outside) is at a height once it is filled."""
        with tempfile.TemporaryDirectory(prefix="purefx-sleeve-") as tmp:
            arm, cloth, full, out = (Path(tmp) / f"{n}.bin" for n in ("arm", "top", "full", "out"))
            pts, tris = ARM
            self.write_arm(arm, ([(x * 0.6, y * 0.6, z) if z < 0.39 else (x, y, z) for x, y, z in pts], tris))
            self.write_arm(full)
            write_bin(cloth, top)
            r = run_engine("sleevefilled", arm, cloth, full, out)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            made = struct.iter_unpack("<3f", out.read_bytes()[8:8 + 12 * len(pts)])
            return max(math.hypot(x, y) for x, y, z in made if abs(z - height) < 0.005)

    def test_inside_a_loose_hem_the_arm_has_its_own_size(self):
        self.assertAlmostEqual(self.radius(0.36, sleeve(0.4, 0.07)), 0.05, places=3)
        self.assertAlmostEqual(self.radius(0.2, sleeve(0.4, 0.07)), 0.03, places=3)

    def test_inside_a_tight_hem_it_stays_under_the_cloth(self):
        self.assertLess(self.radius(0.36, sleeve(0.4, 0.045)), 0.045)

    def test_the_body_is_not_cut(self):
        self.assertEqual(self.hidden(sleeve(0.4), bone=0), set())

    def dented(self, low, high):
        """A jacket the skin comes through on one side between two heights."""
        pts, tris = tube(0.056, rows=50)
        return [(x * 0.8, y * 0.8, z) if x > 0.04 and low < z < high else (x, y, z) for x, y, z in pts], tris

    def test_body_skin_that_comes_through_a_jacket_goes(self):
        gone = self.points(self.dented(0.2, 0.3), bone=0)
        self.assertIn((0.05, 0.0, 0.24), gone)
        self.assertEqual({p for p in gone if p[0] < 0 or not 0.15 < p[2] < 0.35}, set())

    def test_the_neckline_keeps_its_skin(self):
        self.assertEqual(self.points(self.dented(0.4, 0.46), bone=0), set())

    def test_an_opening_narrower_than_the_skin_triangles_keeps_its_skin(self):
        body = tube(0.05, n=8, rows=5)
        pts, tris = tube(0.045, rows=50)
        middle = math.radians(22.5)
        slit = [t for t in tris if any(abs(math.atan2(pts[i][1], pts[i][0]) - middle) > 0.2 for i in t)]
        beside = {(0.05, 0.0, 0.2), (0.035, 0.035, 0.2)}
        self.assertLessEqual(beside, self.points((pts, tris), bone=0, body=body))
        self.assertFalse(beside & self.points((pts, slit), bone=0, body=body))


if __name__ == "__main__":
    main()

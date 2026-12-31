import math
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import main, run_engine
from test_shirtcheck import tube, write_bin

BODY = tube(0.12)


def top(radius, upto=0.351, n=96, rows=50):
    """A shirt round the body up to a height, its distance from the middle given by radius(angle, height)."""
    pts, tris = tube(1.0, n=n, rows=rows)
    pts = [(x * radius(math.atan2(y, x), z), y * radius(math.atan2(y, x), z), z) for x, y, z in pts]
    return pts, [t for t in tris if max(pts[i][2] for i in t) < upto]


class Opening(unittest.TestCase):
    """A body 12 cm round the middle and 50 cm high; the shirt ends at 35 cm, the neck is above."""

    def heights(self, shirt, bone=lambda p: 0):
        with tempfile.TemporaryDirectory(prefix="purefx-opening-") as tmp:
            body, cloth = Path(tmp) / "body.bin", Path(tmp) / "top.bin"
            write_bin(body, BODY, bone)
            write_bin(cloth, shirt)
            r = run_engine("opening", body, cloth)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            return [BODY[0][int(i)] for i in r.stdout.split("opening:")[1].split()]

    def test_skin_above_the_shirt_is_the_opening(self):
        seen = self.heights(top(lambda a, z: 0.125))
        self.assertTrue(any(p[2] > 0.45 for p in seen))
        self.assertTrue(all(p[2] > 0.24 for p in seen), sorted({round(p[2], 2) for p in seen}))

    def test_an_edge_tucked_into_the_skin_belongs_to_it(self):
        seen = self.heights(top(lambda a, z: 0.115 if z > 0.29 else 0.125))
        self.assertTrue(any(0.29 < p[2] < 0.31 for p in seen), sorted({round(p[2], 2) for p in seen}))

    def test_a_fold_inside_the_body_is_no_opening(self):
        seen = self.heights(top(lambda a, z: 0.115 if abs(a) < 0.5 and 0.08 < z < 0.17 else 0.125))
        self.assertTrue(any(p[2] > 0.45 for p in seen))
        self.assertTrue(all(p[2] > 0.24 for p in seen), sorted({round(p[2], 2) for p in seen}))

    def test_a_tight_shirt_under_the_skin_is_no_opening(self):
        seen = self.heights(top(lambda a, z: 0.115, upto=0.46))
        self.assertTrue(all(p[2] > 0.34 for p in seen), sorted({round(p[2], 2) for p in seen}))

    def test_a_sheet_behind_the_opening_is_no_top(self):
        shirt = top(lambda a, z: 0.125 if z < 0.2 else 0.1, upto=0.49)
        seen = self.heights(shirt)
        self.assertTrue(any(0.24 < p[2] < 0.31 for p in seen), sorted({round(p[2], 2) for p in seen}))
        self.assertTrue(all(p[2] > 0.14 for p in seen), sorted({round(p[2], 2) for p in seen}))

    def bare_shoulder(self, sheet):
        """Cloth sheet(angle) from the middle under one side of the neckline, none near the rest; the arm starts at 0.6."""
        arm = lambda p: 41 if abs(math.atan2(p[1], p[0])) < 0.6 and p[2] > 0.22 else 0
        shirt = top(lambda a, z: 0.125 if z < 0.2 else sheet(a) if 0 < a < 1.2 else 0.05, upto=0.495)
        return [p for p in self.heights(shirt, arm) if arm(p)]

    def test_a_bare_shoulder_over_a_sheet_keeps_the_corners_on_the_arm(self):
        seen = self.bare_shoulder(lambda a: 0.1)
        self.assertTrue(any(0.24 < p[2] < 0.41 and p[1] > 0 for p in seen), seen)

    def test_a_shoulder_that_pokes_through_a_tight_top_is_no_opening(self):
        self.assertEqual([p for p in self.bare_shoulder(lambda a: 0.115) if p[1] > 0 and p[2] < 0.41], [])

    def test_a_shoulder_close_over_the_cloth_beside_a_sheet_is_no_opening(self):
        seen = self.bare_shoulder(lambda a: 0.1175 if a < 0.8 else 0.09)
        self.assertEqual([p for p in seen if p[1] > 0.02 and p[2] < 0.41], [])

    def test_a_chest_outside_a_closed_top_is_no_opening(self):
        shirt = top(lambda a, z: 0.065 if abs(a - math.pi / 2) < 1.2 and z > 0.2 else 0.112, upto=0.495)
        self.assertEqual(self.heights(shirt), [])

    def test_a_shirt_that_lies_on_the_skin_covers_it(self):
        pts, tris = tube(0.1202)
        seen = self.heights((pts, [t for t in tris if max(pts[i][2] for i in t) < 0.351]))
        self.assertTrue(any(p[2] > 0.45 for p in seen))
        self.assertTrue(all(p[2] > 0.24 for p in seen), sorted({round(p[2], 2) for p in seen}))


if __name__ == "__main__":
    main()

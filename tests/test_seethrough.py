import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import fixtures, main, run_engine
from test_shirtcheck import tube, write_bin

BODY = tube(0.12)
TOP = tube(0.13, rows=16, z1=0.8)


def part(mesh, keep):
    pts, tris = mesh
    return pts, [t for t in tris if keep(min(pts[i][2] for i in t))]


class Texture(unittest.TestCase):
    """A shirt with a solid colour and one that is a mesh on half of the cloth."""

    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory(prefix="purefx-seethrough-")
        cls.addClassCleanup(cls.tmp.cleanup)
        cls.dir = fixtures(Path(cls.tmp.name) / "src") / "seethrough"

    def solid(self, piece):
        r = run_engine("seethrough", self.dir / f"jbib_{piece:03d}_u.ydd", Path(self.tmp.name) / "out.bin")
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        words = next(l for l in r.stdout.splitlines() if "are solid" in l).split()
        return int(words[0]), int(words[2])

    def test_mesh_in_any_colour_is_not_solid(self):
        left, of = self.solid(0)
        self.assertTrue(0 < left < of, (left, of))

    def test_alpha_on_a_solid_shader_means_nothing(self):
        left, of = self.solid(1)
        self.assertEqual(left, of)


class Lacks(unittest.TestCase):
    """A closed top, taller than the body of 12 cm; its upper half is a mesh in `solid`."""

    def lacks(self, solid, *arms):
        with tempfile.TemporaryDirectory(prefix="purefx-lacks-") as tmp:
            files = []
            for i, mesh in enumerate((BODY, TOP, solid, tube(0.01, z0=2, z1=2.1), *arms)):
                files.append(Path(tmp) / f"{i}.bin")
                write_bin(files[-1], mesh)
            r = run_engine("lacks", *files)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            return [int(x) for x in r.stdout.split("lacks:")[1].split()]

    def test_skin_behind_mesh_is_missed(self):
        whole, half = self.lacks(part(TOP, lambda z: z < 0.24), BODY, part(BODY, lambda z: z < 0.24))
        self.assertEqual(whole, 0)
        self.assertGreater(half, 1000)

    def test_skin_behind_solid_cloth_is_not(self):
        base, half = self.lacks(TOP, BODY, part(BODY, lambda z: z < 0.24))
        self.assertLess(half - base, 100)

    def test_skin_pressed_in_behind_mesh_is_there(self):
        self.assertEqual(self.lacks(part(TOP, lambda z: z < 0.24), tube(0.093)), [0])

    def test_a_top_that_is_all_mesh(self):
        self.assertGreater(self.lacks((TOP[0], []), part(BODY, lambda z: z < 0.24))[0], 1000)


if __name__ == "__main__":
    main()

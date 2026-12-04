import json
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import fixtures, fixtures_exe, main, run_engine


class LosslessDxt1(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="purefx-dxt1-")
        self.root = Path(self.tmp.name)
        self.src = fixtures(self.root / "src") / "dxt" / "blocks.ytd"

    def tearDown(self):
        self.tmp.cleanup()

    def compare(self, mode):
        out = self.root / mode / "blocks.ytd"
        out.parent.mkdir()
        shutil.copy(self.src, out)
        r = run_engine("texfix", 0, mode, out)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertIn("3 textures changed", r.stdout)
        r = subprocess.run([str(fixtures_exe()), "dxtcompare", str(self.src), str(out)], capture_output=True, text=True, timeout=120)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        return {t["name"]: t for t in map(json.loads, r.stdout.splitlines())}

    def test_opaque_blocks_move_to_dxt1_without_a_changed_texel(self):
        for mode in ("balanced", "small"):
            found = self.compare(mode)
            for name in ("opaque", "dxt3"):
                t = found[name]
                self.assertEqual((t["to"], t["converted"], t["levels"], t["texels"], t["diff"]), ("D3DFMT_DXT1", True, 2, 80, 0), (mode, name))
                self.assertEqual(t["bytesAfter"] * 2, t["bytesBefore"], (mode, name))

    def test_levels_under_4x4_are_dropped_and_the_rest_moves_exactly(self):
        for mode in ("balanced", "small"):
            t = self.compare(mode)["under"]
            self.assertEqual((t["to"], t["converted"], t["levels"], t["texels"], t["diff"], t["bytesAfter"]), ("D3DFMT_DXT1", True, 2, 80, 0, 32 + 8), mode)

    def test_alpha_in_use_decoder_dependent_or_odd_sides_keeps_the_texture(self):
        for mode in ("balanced", "small"):
            found = self.compare(mode)
            for name in ("alpha", "near", "odd"):
                t = found[name]
                self.assertEqual((t["to"], t["converted"], t["bytesAfter"]), ("D3DFMT_DXT5", False, t["bytesBefore"]), (mode, name))


if __name__ == "__main__":
    main()

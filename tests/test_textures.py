import re
import shutil
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import fixtures, main, run_engine

LINE = re.compile(r"^\s+(\S+): (\S+) (\d+)x(\d+), (\d+) levels, stride (\d+), data (\d+) bytes$")
# 16 x 16 with 3 levels (16, 8, 4): Stride = the first level's bytes / 16, data = all levels' blocks
DXT1, BLOCK16, RAW = ("D3DFMT_DXT1", 8, 128 + 32 + 8), 336, ("D3DFMT_A8R8G8B8", 64, 1024 + 256 + 64)


class TextureStride(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="purefx-stride-")
        self.root = Path(self.tmp.name)
        self.src = fixtures(self.root / "src") / "stride"

    def tearDown(self):
        self.tmp.cleanup()

    def info(self, f):
        r = run_engine("ytdinfo", f)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        return {m[1]: (m[2], int(m[6]), int(m[7])) for m in (LINE.match(l) for l in r.stdout.splitlines()) if m}

    def fixed(self, name, mode):
        f = self.root / mode / name
        f.parent.mkdir(exist_ok=True)
        shutil.copy(self.src / name, f)
        r = run_engine("texfix", 0, mode, f)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        return f

    def test_written_textures_read_back_at_their_own_size(self):
        self.assertEqual(self.info(self.src / "plain.ytd")["plain"], RAW)
        self.assertEqual(self.info(self.fixed("plain.ytd", "balanced"))["plain"], ("D3DFMT_BC7", 16, BLOCK16))
        self.assertEqual(self.info(self.fixed("plain.ytd", "small"))["plain"], DXT1)
        self.assertEqual(self.info(self.fixed("see.ytd", "small"))["see"], ("D3DFMT_DXT5", 16, BLOCK16))

    def test_a_block_row_stride_is_set_right_when_its_file_is_written(self):
        self.assertEqual(self.info(self.src / "mixed.ytd")["wide"], ("D3DFMT_DXT1", 32, 672))
        kept = self.fixed("mixed.ytd", "off")
        self.assertEqual(kept.read_bytes(), (self.src / "mixed.ytd").read_bytes())
        written = self.info(self.fixed("mixed.ytd", "balanced"))
        self.assertEqual((written["wide"], written["plain"]), (DXT1, ("D3DFMT_BC7", 16, BLOCK16)))


if __name__ == "__main__":
    main()

import json
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import fixtures, main, run_engine, write_json

LOG = "\n".join([
    "-- 11:00:00 optimise: D:\\My Packs\\Server Files\\engine.exe [\"x\"]",  # leakscan:ignore
    "error at 'C:\\Users\\Some Body\\Documents\\a b\\shirt one.ydd' while reading",  # leakscan:ignore
    "copy from \\\\fileserver\\shared clothes\\pack\\jbib_000_u.ytd done",
    "json: [\"D:\\\\Space Dir\\\\inner dir\\\\c.json\"]",  # leakscan:ignore
    "contact someone@example.com",  # leakscan:ignore
])


class ProblemZipTest(unittest.TestCase):
    def test_zip_has_the_piece_and_clean_text(self):
        with tempfile.TemporaryDirectory(prefix="purefx-problemzip-") as tmp:
            tmp = Path(tmp)
            packs = fixtures(tmp / "fx")
            out = tmp / "out" / "reports" / "test.zip"
            job = {"gta": "", "gameBuild": 0, "packs": [str(packs / "testpack")], "key": "m:testpack_m:11:0", "out": str(out),
                   "texts": {"log.txt": LOG, "problems.json": json.dumps([{"file": "D:\\My Packs\\Server Files\\x.ydd"}])}}  # leakscan:ignore
            r = run_engine("problemzip", write_json(tmp / "job.json", job))
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            with zipfile.ZipFile(out) as z:
                names = z.namelist()
                text = "\n".join(z.read(n).decode("utf8") for n in names if n.endswith((".json", ".txt")))
            self.assertTrue(any(n.startswith("piece/") and n.endswith(".ydd") for n in names), names)
            self.assertTrue(any(n.startswith("piece/") and n.endswith(".ytd") for n in names), names)
            self.assertFalse(any(":" in n or n.startswith("/") for n in names), names)
            for leak in ("My Packs", "Server Files", "Some Body", "Documents", "a b\\", "fileserver", "shared clothes", "Space Dir", "inner dir", "example.com", ":\\"):
                self.assertNotIn(leak, text)
            for kept in ("engine.exe", "shirt one.ydd", "jbib_000_u.ytd done", "c.json", "x.ydd"):
                self.assertIn(kept, text)


if __name__ == "__main__":
    main()

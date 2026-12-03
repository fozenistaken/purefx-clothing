import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import fixtures, json_lines, main, run_engine


class Tags(unittest.TestCase):
    def test_measured_and_read(self):
        with tempfile.TemporaryDirectory(prefix="purefx-tags-") as tmp:
            root = fixtures(tmp)
            stream, extra = root / "testpack" / "stream", root / "tags"
            piece = lambda name: stream / f"mp_m_freemode_01_testpack_m^{name}_u.ydd"

            def tags(key, file, *names):
                r = run_engine("tags", key, file, *names)
                self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
                return json_lines(r)[0]["tags"]

            self.assertEqual(tags("m:a:11:0", piece("jbib_000")), ["short sleeves"])
            self.assertEqual(tags("m:a:8:1", piece("accs_001")), ["sleeveless"])
            self.assertEqual(tags("m:a:11:3", piece("jbib_003")), ["short sleeves", "long"])
            self.assertEqual(tags("m:a:11:0", extra / "hoodie.ydd"), ["long sleeves", "hood"])
            self.assertEqual(tags("m:a:11:0", extra / "open.ydd"), ["sleeveless", "open front"])
            self.assertEqual(tags("m:a:11:0", extra / "crop.ydd"), ["sleeveless", "cropped"])
            self.assertEqual(tags("m:a:4:0", piece("lowr_000")), [])
            self.assertEqual(tags("m:a:9:0", piece("accs_002")), [])
            self.assertEqual(tags("m:a:p0:0", stream / "mp_m_freemode_01_p_testpack_m^p_head_000.ydd"), [])

            hoodie = extra / "hoodie.ydd"
            measured = ["long sleeves", "hood"]
            self.assertEqual(tags("m:a:11:0", hoodie, "NikeTechHoodie_diff"), measured + ["hoodie"])
            self.assertEqual(tags("m:a:11:0", hoodie, "puffer-jacket_spec", "T-Shirt_2", "graphic_tee"), measured + ["jacket", "puffer", "t-shirt"])
            self.assertEqual(tags("m:a:11:0", hoodie, "investor", "jbib_diff_000_a_uni", "committee"), measured)
            self.assertEqual(tags("m:a:6:0", piece("lowr_000"), "Nike_sneakers"), ["sneakers"])


if __name__ == "__main__":
    main()

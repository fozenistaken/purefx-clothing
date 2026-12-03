import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import json_lines, main, run_engine


class Keys(unittest.TestCase):
    def test_keys(self):
        r = run_engine("keycheck", "m:pack_a:11:225", "f:pack_a:p0:4", "m::3:15", "m:base:3:15", "M:Pack_A:8:0")
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        a, b, c, d, e = json_lines(r)
        self.assertEqual(a, {"key": "m:pack_a:11:225", "gender": "m", "coll": "pack_a", "comp": "jbib", "slot": 11, "index": 225})
        self.assertEqual(b, {"key": "f:pack_a:p0:4", "gender": "f", "coll": "pack_a", "comp": "p_head", "slot": "p0", "index": 4})
        self.assertEqual(c["key"], "m:base:3:15")
        self.assertEqual(c, d)
        self.assertEqual(e["key"], "m:Pack_A:8:0")

    def test_bad_keys(self):
        bad = ["x:y:z", "m:a:12:1", "m:a:11:-1", "m:a:p99:1", "q:a:11:1", "m:a:jbib:1", "m:a:11:1:2", ""]
        for line in json_lines(run_engine("keycheck", *bad)):
            self.assertIn("error", line)
        self.assertEqual(len(json_lines(run_engine("keycheck", *bad))), len(bad))


if __name__ == "__main__":
    main()

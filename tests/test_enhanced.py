import shutil
import struct
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import fixtures, json_lines, main, read_json, run_engine, write_json

MODELS = {".ydd": (165, 159), ".ytd": (13, 5)}


def version(path):
    head = path.read_bytes()[:8]
    return struct.unpack("<4sI", head) if len(head) == 8 else (b"", -1)


def files(folder):
    return {p.relative_to(folder).as_posix(): p.read_bytes() for p in sorted(folder.rglob("*")) if p.is_file()}


class EnhancedTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory(prefix="purefx-enhanced-")
        cls.root = Path(cls.tmp.name)
        fixtures(cls.root / "src")
        cls.server = cls.root / "server"
        pack = cls.server / "testpack"
        shutil.copytree(cls.root / "src" / "testpack", pack)
        shutil.copytree(cls.root / "src" / "enhancedrules", cls.server / "enhancedrules")
        script = cls.server / "[menus]" / "wardrobe"
        (script / "html").mkdir(parents=True)
        (script / "fxmanifest.lua").write_text("fx_version 'cerulean'\ngame 'gta5'\nclient_script 'client.lua'\n")
        (script / "client.lua").write_text("print('hi')\n")
        (script / "html" / "index.html").write_text("<p>hi</p>")
        (cls.server / "server.cfg.txt").write_text("ensure testpack\n")
        cls.before = files(cls.server)
        cls.out = cls.root / "enhanced"
        cls.result = cls.convert(cls.out)

    @classmethod
    def tearDownClass(cls):
        cls.tmp.cleanup()

    @classmethod
    def convert(cls, out, code=0, **more):
        r = run_engine("gen9", write_json(cls.root / "gen9.json", {"from": str(cls.server), "out": str(out), "load": 0.5, **more}))
        if r.returncode != code:
            raise AssertionError(r.stdout + r.stderr)
        return r

    def test_models_and_textures_are_enhanced(self):
        made = files(self.out / "testpack")
        models = [n for n in made if Path(n).suffix in MODELS]
        self.assertGreater(len(models), 10)
        for n in models:
            self.assertTrue(n.startswith("stream_enhanced/"), n)
            mark, v = version(self.out / "testpack" / n)
            self.assertEqual((mark, v), (b"RSC7", MODELS[Path(n).suffix][1]), n)

    def test_everything_else_is_byte_for_byte(self):
        after = files(self.out)
        left = {p["file"] for p in read_json(self.out / "enhanced_report.json")["problems"]}
        for name, data in self.before.items():
            moved = name.replace("/stream/", "/stream_enhanced/")
            if name in left:
                continue
            self.assertIn(moved, after, name)
            if Path(name).suffix not in MODELS or "/stream/" not in name:
                self.assertEqual(after[moved], data, name)
        self.assertFalse(any("/stream/" in n for n in after), "a stream folder is left beside stream_enhanced")

    def test_the_source_is_not_touched(self):
        self.assertEqual(files(self.server), self.before)

    def test_same_bytes_every_run(self):
        again = self.root / "again"
        self.convert(again)
        self.assertEqual(files(again), files(self.out))

    def test_report(self):
        report = read_json(self.out / "enhanced_report.json")
        self.assertEqual(set(report), {"converted", "copied", "ymt", "problems", "fixed", "notes"})
        self.assertEqual(report["ymt"], len(list(self.out.rglob("*.ymt"))))
        self.assertEqual(report["ymt"], 3)
        stream = [n for n in self.before if "/stream/" in n and Path(n).suffix in MODELS]
        broken = {"testpack/stream/mp_m_freemode_01_testpack_m^jbib_004_u.ydd"}
        left = {p["file"] for p in report["problems"]}
        self.assertEqual(report["converted"] + len(left), len(stream))
        self.assertTrue(broken <= left, left)
        self.assertIn("progress: enhanced 100%", self.result.stdout)

    def test_rules(self):
        report = read_json(self.out / "enhanced_report.json")
        why = {p["file"].split("^")[-1]: p["reason"] for p in report["problems"] if p["file"].startswith("enhancedrules/")}
        self.assertIn("shader", why.get("jbib_000_u.ydd", ""))
        self.assertIn("128 parts", why.get("jbib_001_u.ydd", ""))
        self.assertIn("escrow", why.get("jbib_002_u.ydd", ""))
        stream = self.out / "enhancedrules" / "stream_enhanced"
        for left in why:
            self.assertFalse((stream / f"mp_m_freemode_01_rules_m^{left}").exists(), left)
        fixed = {f["file"].split("^")[-1]: f["done"] for f in report["fixed"]}
        self.assertIn("script_rt_tag", fixed.get("jbib_diff_003_a_uni.ytd", ""))
        self.assertEqual(version(stream / "mp_m_freemode_01_rules_m^jbib_diff_003_a_uni.ytd"), (b"RSC7", 5))

    def test_round_trip_keeps_the_pieces(self):
        legacy = run_engine("import", write_json(self.root / "a.json", {"sources": [str(self.server / "testpack" / "stream")], "into": str(self.root / "a" / "added"), "gender": "auto"}))
        self.assertEqual(legacy.returncode, 0, legacy.stdout + legacy.stderr)
        back = run_engine("import", write_json(self.root / "b.json", {"sources": [str(self.out / "testpack" / "stream_enhanced")], "into": str(self.root / "b" / "added"), "gender": "auto"}))
        self.assertEqual(back.returncode, 0, back.stdout + back.stderr)
        keys = lambda d: {a["key"] for a in read_json(self.root / d / "added" / "import_report.json")["added"]}
        self.assertEqual(keys("a") - keys("b"), {"m:added_m1:11:4"})
        facts = lambda f: json_lines(run_engine("facts", f))[0]
        models = lambda d: {p.name.split("^")[-1]: p for p in (self.root / d / "added" / "stream").glob("*.ydd")}
        a, b = models("a"), models("b")
        self.assertEqual(set(a) - set(b), {"jbib_004_u.ydd"})
        for name in b:
            fa, fb = facts(a[name]), facts(b[name])
            self.assertEqual(fa["triangles"], fb["triangles"], name)
            self.assertAlmostEqual(fa["area"], fb["area"], places=4, msg=name)

    def test_a_stale_stream_enhanced_is_made_again(self):
        server = self.root / "stale"
        shutil.copytree(self.server / "testpack", server / "testpack")
        old = server / "testpack" / "stream_enhanced"
        old.mkdir()
        (old / "left_over.ydd").write_bytes(b"old")
        out = self.root / "stale_out"
        r = run_engine("gen9", write_json(self.root / "stale.json", {"from": str(server), "out": str(out)}))
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertFalse((out / "testpack" / "stream_enhanced" / "left_over.ydd").exists())
        self.assertTrue(any("made again" in n["reason"] for n in read_json(out / "enhanced_report.json")["notes"]))

    def both(self, name):
        pack = self.root / name / "testpack"
        shutil.copytree(self.server / "testpack", pack)
        shutil.copytree(self.out / "testpack" / "stream_enhanced", pack / "stream_enhanced")
        return pack

    def test_import_takes_stream_not_its_enhanced_copy(self):
        pack = self.both("import_both")
        r = run_engine("import", write_json(self.root / "ib.json", {"sources": [str(pack)], "into": str(self.root / "ib" / "added"), "gender": "auto"}))
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        report = read_json(self.root / "ib" / "added" / "import_report.json")
        copies = [s for s in report["skipped"] if "Enhanced copy" in s["reason"]]
        self.assertEqual([Path(s["from"]).name for s in copies], ["stream_enhanced"])
        self.assertEqual(report["changed"], [])
        self.assertEqual(len(report["added"]), 13)

    def test_packs_leave_stream_enhanced_alone(self):
        pack = self.both("optimise_both")
        out = self.root / "optimised_both"
        r = run_engine("optimise", write_json(self.root / "ob.json", {"packs": [str(pack)], "out": str(out), "combine": False, "fixWeights": False, "partGB": 0}))
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        reasons = [f["reason"] for f in read_json(out / "flags_input.json") + read_json(out / "flags.json")]
        self.assertTrue(any("is not read" in x for x in reasons), reasons)
        self.assertFalse(any("made for GTA V Enhanced" in x for x in reasons), reasons)
        self.assertFalse((out / "testpack" / "stream_enhanced").exists())
        self.assertTrue((out / "testpack" / "stream").exists())

        only = self.root / "only" / "testpack"
        shutil.copytree(self.out / "testpack", only)
        r = run_engine("optimise", write_json(self.root / "oo.json", {"packs": [str(only)], "out": str(self.root / "oo"), "analyse": True}))
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertTrue(any("holds only GTA V Enhanced files" in f["reason"] for f in read_json(self.root / "oo" / "flags.json")))

    def test_out_must_be_empty_or_its_own(self):
        busy = self.root / "busy"
        busy.mkdir()
        (busy / "mine.txt").write_text("keep")
        r = run_engine("gen9", write_json(self.root / "busy.json", {"from": str(self.server), "out": str(busy)}))
        self.assertNotEqual(r.returncode, 0)
        self.assertEqual((busy / "mine.txt").read_text(), "keep")
        r = run_engine("gen9", write_json(self.root / "inside.json", {"from": str(self.server), "out": str(self.server / "x")}))
        self.assertNotEqual(r.returncode, 0)
        self.assertFalse((self.server / "x").exists())


if __name__ == "__main__":
    main()

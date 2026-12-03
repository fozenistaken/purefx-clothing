import hashlib
import os
import re
import shutil
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import fixtures, main, read_json, run_engine, write_json

FINDS = {
    "m:testpack_m:4:0": [], "m:testpack_m:4:1": ["legless"], "m:testpack_m:4:2": ["duplicate"], "m:testpack_m:8:0": ["wrongSlot"],
    "m:testpack_m:8:1": [], "m:testpack_m:8:2": ["wrongSlot"], "m:testpack_m:11:0": ["job"], "m:testpack_m:11:1": [],
    "m:testpack_m:11:2": ["empty"], "m:testpack_m:11:3": [], "m:testpack_m:11:4": [], "m:testpack_m:p0:0": [],
}
NAMES = "black white grey red orange yellow green blue purple pink brown beige".split()


def tree(folder):
    return {str(f.relative_to(folder)): hashlib.sha1(f.read_bytes()).hexdigest() for f in sorted(folder.rglob("*")) if f.is_file()}


def classify(test, tmp, packs, genders=("m", "f"), name="analyse", **more):
    out = Path(tmp) / "project" / name
    job = {"genders": list(genders), "packs": [str(p) for p in packs], "out": str(out), **more}
    r = run_engine("classify", write_json(Path(tmp) / "classify.json", job))
    test.assertEqual(r.returncode, 0, r.stdout + r.stderr)
    return r, {g: read_json(out / f"classify_{g}.json") for g in genders}


def second_pack(first, into):
    shutil.copytree(first, into)
    for f in sorted(into.rglob("*")):
        if f.is_file():
            if f.suffix in (".meta", ".lua"):
                f.write_text(f.read_text(encoding="utf8").replace("testpack_", "other_"), encoding="utf8")
            f.rename(f.with_name(f.name.replace("testpack_", "other_")))
    return into


def prints(found, genders="mf"):
    return {p["key"]: p["fingerprint"] for g in genders for p in found[g]["pieces"]}


class FingerprintTest(unittest.TestCase):
    def test_same_after_reordering_rerunning_and_combining(self):
        with tempfile.TemporaryDirectory(prefix="purefx-print-") as tmp:
            tmp = Path(tmp)
            a = fixtures(tmp / "src") / "testpack"
            b = second_pack(a, tmp / "src" / "otherpack")
            first = prints(classify(self, tmp, [a, b])[1])
            self.assertEqual(prints(classify(self, tmp, [b, a], name="reordered")[1]), first)
            self.assertEqual(prints(classify(self, tmp, [a, b], name="rerun")[1]), first)
            self.assertEqual(prints(classify(self, tmp, [b], name="alone")[1]), {k: f for k, f in first.items() if ":other_" in k})
            self.assertEqual(first["m:testpack_m:11:1"], first["m:other_m:11:1"])

            out = tmp / "project" / "optimised"
            r = run_engine("optimise", write_json(tmp / "optimise.json", {"packs": [str(a), str(b)], "out": str(out), "outName": "all", "combine": True, "checkFiles": False, "fixParts": False, "fixMipmaps": False, "fixWeights": False}))
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            places = read_json(out / "all" / "combine_map.json")
            combined = prints(classify(self, tmp, [out / "all"], name="combined")[1])
            self.assertEqual(len(combined), len(first))
            prefix = {"4": "lowr", "8": "accs", "11": "jbib", "p0": "p_head"}
            for key, fingerprint in first.items():
                g, coll, slot, n = key.split(":")
                place = places[f"mp_{g}_freemode_01|{coll}"]
                self.assertEqual(combined[f"{g}:{place['collection']}:{slot}:{int(n) + place['offsets'][prefix[slot]]}"], fingerprint, key)


class ClassifyTest(unittest.TestCase):
    def test_fixture_pack(self):
        with tempfile.TemporaryDirectory(prefix="purefx-classify-") as tmp:
            pack = fixtures(tmp) / "testpack"
            before = tree(pack)
            r, out = classify(self, tmp, [pack])
            self.assertEqual(tree(pack), before)
            self.assertRegex(r.stdout, r"progress: classify \d+%, about \d\d:\d\d:\d\d left \(done ~\d\d:\d\d\)")  # leakscan:ignore
            self.assertEqual(out["m"]["version"], 1)
            pieces = {p["key"]: p for p in out["m"]["pieces"]}
            self.assertEqual({k: [f["kind"] for f in p["finds"]] for k, p in pieces.items()}, FINDS)
            self.assertEqual([p["key"] for p in out["f"]["pieces"]], ["f:testpack_f:11:0"])
            for p in pieces.values():
                self.assertEqual(set(p), {"key", "fingerprint", "pack", "slot", "global", "textures", "picture", "colours", "tags", "finds"})
                self.assertRegex(p["fingerprint"], r"^[0-9a-f]{40}$")
                self.assertEqual(p["pack"], "testpack")
                self.assertEqual(p["slot"], p["key"].split(":")[2] if ":p" in p["key"] else int(p["key"].split(":")[2]))
                self.assertIsInstance(p["global"], int)
                for c in p["colours"]:
                    self.assertEqual(set(c), {"texture", "main", "name"})
                    self.assertRegex(c["main"], r"^#[0-9a-f]{6}$")
                    self.assertIn(c["name"], NAMES)
            self.assertEqual([c["name"] for c in pieces["m:testpack_m:11:1"]["colours"]], ["red", "black"])
            self.assertEqual([c["name"] for c in pieces["m:testpack_m:p0:0"]["colours"]], ["yellow", "purple"])
            self.assertEqual(pieces["m:testpack_m:4:2"]["finds"][0]["suggest"], {"sameAs": "m:testpack_m:4:0"})
            self.assertEqual(pieces["m:testpack_m:11:0"]["finds"][0]["suggest"], {"job": "police"})
            self.assertIn("police_badge_01", pieces["m:testpack_m:11:0"]["finds"][0]["reason"])
            self.assertEqual(pieces["m:testpack_m:11:1"]["textures"], 2)
            self.assertEqual(pieces["m:testpack_m:11:1"]["tags"], ["short sleeves"])
            self.assertEqual(pieces["m:testpack_m:8:1"]["tags"], ["sleeveless"])
            self.assertEqual(pieces["m:testpack_m:4:0"]["tags"], [])
            self.assertEqual(len({p["fingerprint"] for p in pieces.values()}), len(pieces))

            moved = Path(tmp) / "moved" / "other_pack"
            shutil.copytree(pack, moved)
            for f in list((moved / "stream").glob("*^jbib_*001_*")):
                shutil.copy(f, f.with_name(f.name.replace("001_", "011_")))
            for f in list((moved / "stream").iterdir()):
                name = re.sub(r"testpack_m\^jbib_(diff_)?001", r"testpack_m^jbib_\g<1>009", f.name)
                f.rename(f.with_name(name))
            _, again = classify(self, tmp, [moved], ("m",), "again")
            moved_prints = {p["key"]: p["fingerprint"] for p in again["m"]["pieces"]}
            self.assertEqual(moved_prints["m:testpack_m:11:9"], pieces["m:testpack_m:11:1"]["fingerprint"])
            self.assertEqual(moved_prints["m:testpack_m:11:11"], moved_prints["m:testpack_m:11:9"])

    def test_missing_pack_is_a_note(self):
        with tempfile.TemporaryDirectory(prefix="purefx-classify-") as tmp:
            r, out = classify(self, tmp, [Path(tmp) / "nothing"], ("m",))
            self.assertEqual(out["m"]["pieces"], [])
            self.assertIn("pack folder not found", r.stdout)

    def test_picture_of_a_combined_pack(self):
        with tempfile.TemporaryDirectory(prefix="purefx-classify-") as tmp:
            pack = fixtures(tmp) / "testpack"
            project = Path(tmp) / "project"
            write_json(project / "optimised" / "x" / "combine_map.json", {"mp_m_freemode_01|testpack_m": {"collection": "all_m1", "offsets": {"jbib": 7}, "collections": {}}})
            picture = project / "pictures" / "m" / "all_m1" / "jbib_008_a.webp"
            plain = project / "pictures" / "f" / "testpack_f" / "jbib_000_a.webp"
            for f in (picture, plain):
                f.parent.mkdir(parents=True)
                f.write_bytes(b"x")
            _, out = classify(self, tmp, [pack])
            by_key = {p["key"]: p["picture"] for g in "mf" for p in out[g]["pieces"]}
            self.assertTrue(os.path.samefile(by_key["m:testpack_m:11:1"], picture))
            self.assertTrue(os.path.samefile(by_key["f:testpack_f:11:0"], plain))
            self.assertIsNone(by_key["m:testpack_m:11:0"])


if __name__ == "__main__":
    main()

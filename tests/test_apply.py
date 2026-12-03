import shutil
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import fixtures, json_lines, main, read_json, run_engine, write_json
from test_classify import classify, second_pack, tree

PIECES = "shorts legless trousers shirt colours coat hat".split()
KEYS = dict(zip(PIECES, ("m:testpack_m:8:0", "m:testpack_m:4:1", "m:testpack_m:4:0", "m:testpack_m:11:0", "m:testpack_m:11:1", "m:testpack_m:11:3", "m:testpack_m:p0:0")))


class ApplyTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="purefx-apply-")
        self.root = Path(self.tmp.name)
        self.src = fixtures(self.root / "src")
        self.pack = self.src / "testpack"
        self.out = self.root / "project" / "applied"
        _, found = classify(self, self.root, [self.pack])
        self.before = {p["key"]: p for g in "mf" for p in found[g]["pieces"]}

    def tearDown(self):
        self.tmp.cleanup()

    def apply(self, edits, packs=None, code=0, **more):
        pieces = {}
        for key, edit in edits.items():
            pieces[self.before[key]["fingerprint"] if key in self.before else f"{len(pieces):040d}"] = {"key": key, **edit}
        library = write_json(self.root / "project" / "library.json", {"version": 1, "pieces": pieces})
        job = {"library": library, "packs": [str(p) for p in packs or [self.pack]], "out": str(self.out),
               "legs": {"ydd": str(self.src / "legs.ydd"), "ytd": str(self.src / "legs.ytd")}, **more}
        r = run_engine("apply", write_json(self.root / "apply.json", job))
        self.assertEqual(r.returncode, code, r.stdout + r.stderr)
        if code:
            return r.stdout
        self.assertRegex(r.stdout, r"progress: apply \d+%")
        return read_json(self.out / "apply_report.json"), read_json(self.out / "script_data.json")

    def after(self, packs=("testpack",)):
        _, found = classify(self, self.root, [self.out / p for p in packs], name="after")
        return {p["key"]: p for g in "mf" for p in found[g]["pieces"]}

    def edits(self):
        return {
            KEYS["shorts"]: {"slot": 4, "label": "Basketball shorts", "answers": {"wrongSlot": "yes"}},
            KEYS["legless"]: {"addLegs": True},
            KEYS["trousers"]: {"removed": True},
            KEYS["shirt"]: {"job": "police", "price": 250, "hidden": False, "arm": "auto"},
            KEYS["colours"]: {"hidden": True},
            KEYS["coat"]: {"slot": 9, "price": 90, "colours": {"0": {"price": 120}}, "item": {"weight": 300}},
            KEYS["hat"]: {"label": "Cap", "slot": 0},
            "m:nowhere:11:5": {"hidden": True},
            "m:base:11:4": {"hidden": True},
        }

    def test_edits(self):
        source = tree(self.pack)
        report, data = self.apply(self.edits())
        self.assertEqual(tree(self.pack), source)
        changes = {(c["kind"], c["oldKey"]): c["newKey"] for c in report["changes"]}
        self.assertEqual(changes, {
            ("moved", KEYS["shorts"]): "m:testpack_m:4:4", ("legs", KEYS["shorts"]): "m:testpack_m:4:4", ("legs", KEYS["legless"]): "m:testpack_m:4:3",
            ("removed", KEYS["trousers"]): KEYS["trousers"], ("data", KEYS["shirt"]): KEYS["shirt"], ("hidden", KEYS["colours"]): KEYS["colours"],
            ("moved", KEYS["coat"]): "m:testpack_m:9:0", ("data", KEYS["hat"]): KEYS["hat"], ("data", "m:base:11:4"): "m:base:11:4",
        })
        for c in report["changes"]:
            self.assertEqual(set(c), {"kind", "oldKey", "newKey", "fingerprint"})
        self.assertEqual([(s["key"], s["reason"]) for s in report["skipped"]], [("m:nowhere:11:5", "the piece is not in the packs")])
        self.assertEqual(data, {"version": 1, "pieces": {
            KEYS["shorts"]: {"hidden": True}, "m:testpack_m:4:4": {"label": "Basketball shorts"}, KEYS["legless"]: {"hidden": True},
            KEYS["trousers"]: {"removed": True, "hidden": True}, KEYS["shirt"]: {"job": "police", "price": 250}, KEYS["colours"]: {"hidden": True},
            KEYS["coat"]: {"hidden": True}, "m:testpack_m:9:0": {"price": 90, "colours": {"0": {"price": 120}}, "item": {"weight": 300}},
            KEYS["hat"]: {"label": "Cap"}, "m:base:11:4": {"hidden": True},
        }})

        after = self.after()
        self.assertEqual(set(after) - set(self.before), {"m:testpack_m:4:3", "m:testpack_m:4:4", "m:testpack_m:9:0"})
        for key, piece in self.before.items():
            self.assertEqual(after[key]["textures"], piece["textures"], key)
            if key != KEYS["trousers"]:
                self.assertEqual(after[key]["fingerprint"], piece["fingerprint"], key)
        self.assertEqual([f["kind"] for f in after[KEYS["trousers"]]["finds"]], ["empty"])
        for key in ("m:testpack_m:4:3", "m:testpack_m:4:4"):
            self.assertNotIn("legless", [f["kind"] for f in after[key]["finds"]])
        self.assertEqual(after["m:testpack_m:4:4"]["textures"], 2)
        self.assertEqual([f["kind"] for f in after["m:testpack_m:4:2"]["finds"]], [])

        stream = self.out / "testpack" / "stream"
        r = run_engine("facts", stream / "mp_m_freemode_01_testpack_m^lowr_004_u.ydd")
        self.assertGreater(sum(json_lines(r)[0]["leg"][14:23]) / 9, 0.9)

        first = tree(self.out / "testpack")
        again, data_again = self.apply(self.edits())
        self.assertEqual((again, data_again), (report, data))
        self.assertEqual(tree(self.out / "testpack"), first)

    def test_repair(self):
        pack = self.src / "stiffpack" / "testpack"
        shutil.copytree(self.pack, pack)
        shutil.copy(self.src / "tags" / "stiff.ydd", pack / "stream" / "mp_m_freemode_01_testpack_m^jbib_001_u.ydd")
        _, found = classify(self, self.root, [pack], name="stiff")
        piece = {p["key"]: p for p in found["m"]["pieces"]}[KEYS["colours"]]
        self.assertEqual([f["kind"] for f in piece["finds"]], ["stiff"])
        source = tree(pack)
        self.before = {p["key"]: p for g in "mf" for p in found[g]["pieces"]}
        report, _ = self.apply({KEYS["colours"]: {"repair": True}}, [pack], body=[str(pack / "stream" / "mp_m_freemode_01_testpack_m^jbib_000_u.ydd"), str(self.src / "legs.ydd")])
        self.assertEqual(tree(pack), source)
        self.assertEqual([(c["kind"], c["newKey"]) for c in report["changes"]], [("repaired", KEYS["colours"])])
        self.assertEqual(report["skipped"], [])
        after = self.after()
        self.assertEqual([f["kind"] for f in after[KEYS["colours"]]["finds"]], [])
        self.assertEqual(set(after), set(self.before))
        for key, p in self.before.items():
            if key != KEYS["colours"]:
                self.assertEqual(after[key]["fingerprint"], p["fingerprint"], key)

    def apply_library(self, library, packs, **more):
        path = write_json(self.root / "project" / "library.json", {"version": 1, "pieces": library})
        r = run_engine("apply", write_json(self.root / "apply.json", {"library": path, "packs": [str(p) for p in packs], "out": str(self.out), **more}))
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        return read_json(self.out / "apply_report.json"), read_json(self.out / "script_data.json")["pieces"]

    def test_copies_have_their_own_edits(self):
        other = second_pack(self.pack, self.src / "otherpack")
        shirt, shirt2 = KEYS["shirt"], KEYS["shirt"].replace("testpack_", "other_")
        fp = self.before[shirt]["fingerprint"]
        library = {fp: {"key": shirt, "price": 10, "copies": {shirt2: {"price": 20, "removed": True}}}}
        for packs in ([self.pack, other], [other, self.pack]):
            report, data = self.apply_library(library, packs)
            self.assertEqual(data, {shirt: {"price": 10}, shirt2: {"price": 20, "removed": True, "hidden": True}})
            self.assertEqual(report["skipped"], [])
        stream = self.out / "testpack" / "stream"
        source = self.pack / "stream"
        for f in source.glob("*jbib_000_u.ydd"):
            self.assertEqual((stream / f.name).read_bytes(), f.read_bytes())

        only_copy = {fp: {"key": shirt2, "price": 30}}
        self.assertEqual(self.apply_library(only_copy, [self.pack, other])[1], {shirt2: {"price": 30}})

        renamed = {fp: {"key": "m:gone:11:0", "price": 40}}
        self.assertEqual(self.apply_library(renamed, [self.pack])[1], {shirt: {"price": 40}})
        report, data = self.apply_library(renamed, [self.pack, other])
        self.assertEqual(data, {})
        self.assertEqual([s["reason"] for s in report["skipped"]], ["2 identical copies exist and none is at this key"])
        report, data = self.apply_library({fp: {"key": "m:gone:11:0", "price": 40, "copies": {shirt2: {"price": 50}}}}, [self.pack, other])
        self.assertEqual(data, {shirt: {"price": 40}, shirt2: {"price": 50}})

    def test_optimised_packs_are_found_through_their_sources(self):
        report, data = self.apply_library({self.before[KEYS["shirt"]]["fingerprint"]: {"key": KEYS["shirt"], "price": 7}}, [self.pack], sources=[str(self.pack)])
        self.assertEqual(data, {KEYS["shirt"]: {"price": 7}})
        changed = self.src / "changed" / "testpack"
        shutil.copytree(self.pack, changed)
        model = changed / "stream" / "mp_m_freemode_01_testpack_m^jbib_000_u.ydd"
        model.write_bytes(model.with_name("mp_m_freemode_01_testpack_m^jbib_001_u.ydd").read_bytes())
        edit = {self.before[KEYS["shirt"]]["fingerprint"]: {"key": KEYS["shirt"], "price": 7}}
        self.assertEqual(self.apply_library(edit, [changed], sources=[str(self.pack)])[1], {KEYS["shirt"]: {"price": 7}})
        report, data = self.apply_library(edit, [changed])
        self.assertEqual((data, [s["reason"] for s in report["skipped"]]), ({}, ["the piece is not in the packs"]))

    def linked(self):
        files = [f for f in (self.out / "testpack").rglob("*") if f.is_file()]
        return [f for f in files if f.stat().st_nlink > 1]

    def test_copies_by_default_and_links_only_when_asked(self):
        self.apply({KEYS["colours"]: {"hidden": True}})
        self.assertEqual(self.linked(), [])
        self.apply({KEYS["colours"]: {"hidden": True}}, link=True)
        self.assertGreater(len(self.linked()), 10)

    def test_no_later_step_changes_the_source_packs(self):
        source = tree(self.pack)
        self.apply(self.edits(), link=True)
        self.assertEqual(tree(self.pack), source)
        linked = [f.relative_to(self.out / "testpack") for f in self.linked()]
        self.assertTrue(linked)

        applied = self.out / "testpack"
        for combine in (True, False):
            out = self.root / "project" / f"optimised_{combine}"
            r = run_engine("optimise", write_json(self.root / "o.json", {"packs": [str(applied)], "out": str(out), "outName": "all", "combine": combine, "maxTexture": 8, "textureCompression": "small", "gta": None}))
            self.assertEqual(r.returncode, 0, r.stdout[-1500:] + r.stderr[-1500:])
            self.assertEqual(tree(self.pack), source)
        textures = sorted(applied.rglob("*.ytd"))
        models = [f for f in sorted(applied.rglob("*.ydd")) if "jbib_004" not in f.name]
        r = run_engine("fixfile", *textures, *models)
        self.assertEqual(r.returncode, 0, r.stdout[-1500:] + r.stderr[-1500:])
        self.assertEqual(tree(self.pack), source)
        for t in textures[:3]:
            self.assertIn("textures changed", run_engine("texfix", 8, "small", t).stdout)
        self.assertEqual(tree(self.pack), source)
        self.apply(self.edits(), link=True)
        self.assertEqual(tree(self.pack), source)

    def test_full_slot_and_order(self):
        full = self.src / "fullpack"
        report, _ = self.apply({KEYS["shorts"]: {"slot": 4}, KEYS["coat"]: {"slot": 9}}, [self.pack, full])
        self.assertEqual([(s["key"], s["reason"]) for s in report["skipped"]], [(KEYS["shorts"], "no collection has room for another piece in slot 4")])
        self.assertEqual([c["newKey"] for c in report["changes"]], ["m:full_m:9:3"])

    def test_combined_packs(self):
        maps = write_json(self.root / "combine_map.json", {"mp_m_freemode_01|original": {"collection": "testpack_m", "offsets": {"jbib": 1}, "collections": {}}})
        report, data = self.apply({"m:original:11:0": {"price": 5}}, maps=[maps])
        self.assertEqual(report["changes"][0]["newKey"], KEYS["colours"])
        self.assertEqual(data["pieces"], {KEYS["colours"]: {"price": 5}})

    def test_a_folder_with_other_files_is_left_alone(self):
        other = self.out / "testpack" / "mine.txt"
        other.parent.mkdir(parents=True)
        other.write_text("keep me")
        self.assertIn("error: ", self.apply({}, code=3))
        self.assertEqual(other.read_text(), "keep me")

    def test_chosen_arms_and_shirts_follow_the_renumbering(self):
        maps = write_json(self.root / "combine_map.json", {"mp_m_freemode_01|testpack_m": {"collection": "other_m", "offsets": {"jbib": 1, "accs": 1}, "collections": {}}})
        exported = second_pack(self.pack, self.src / "otherpack")
        fp = self.before["m:testpack_m:11:0"]["fingerprint"]
        edit = {"key": "m:testpack_m:11:0", "arm": "m:testpack_m:11:1", "shirt": "m:testpack_m:8:0"}
        report, data = self.apply_library({fp: edit}, [exported], sources=[str(self.pack)], maps=[maps])
        self.assertEqual(data, {"m:other_m:11:1": {"arm": "m:other_m:11:2", "shirt": "m:other_m:8:1"}})
        self.assertEqual(report["skipped"], [])
        for value, kept in (("m:base:3:15", "m:base:3:15"), ("none", "none"), ("t", "t")):
            data = self.apply_library({fp: {"key": "m:testpack_m:11:0", "arm": value}}, [exported], sources=[str(self.pack)], maps=[maps])[1]
            self.assertEqual(data, {"m:other_m:11:1": {"arm": kept}})
        report, data = self.apply_library({fp: {"key": "m:testpack_m:11:0", "arm": "m:gone:3:9", "price": 5}}, [exported], sources=[str(self.pack)], maps=[maps])
        self.assertEqual(data, {"m:other_m:11:1": {"price": 5}})
        self.assertEqual([s["reason"] for s in report["skipped"]], ["the chosen arm m:gone:3:9 is not in the exported packs"])

    def test_data_files_for_the_script(self):
        gear = lambda g="m": read_json(self.out / f"gear_{g}.json")
        piece = lambda n, pack="testpack": {"key": f"m:testpack_m:8:{n}", "slot": 8, "pack": pack, "finds": [{"kind": "job", "suggest": {"job": "police"}}]}
        analyse = self.root / "found"
        other = {"key": "m:testpack_m:11:0", "slot": 11, "pack": "testpack", "finds": [{"kind": "job", "suggest": {"job": "police"}}]}
        write_json(analyse / "classify_m.json", {"pieces": [piece(0), piece(1), piece(2), other, {"key": "m:base:8:3", "slot": 8, "pack": "game", "finds": [{"kind": "job"}]}]})
        gloves = write_json(self.root / "map.json", [{"c": "", "l": 20, "coll": "Shirts_m1", "i": 0, "tex": 2, "keepHands": False}, {"c": "x", "l": 3, "coll": "Shirts_m1", "i": 0, "tex": 2, "keepHands": False},
                                                     {"c": "", "l": 22, "coll": "Shirts_m2", "i": 4, "tex": 1, "keepHands": True}])
        handless = write_json(self.root / "list.json", [{"coll": "", "li": 0, "kcoll": "kithl_m1", "ki": 0}, {"coll": "Torsos_m1", "li": 2, "kcoll": "kithl_m1", "ki": 1}])
        merge = write_json(self.root / "merge_report.json", {"placed": {"mp_m_freemode_01|kithl_m1|uppr|0": {"coll": "torsos_m1", "index": 40}, "mp_m_freemode_01|kithl_m1|uppr|1": {"coll": "torsos_m1", "index": 41}}})
        maps = write_json(self.root / "combine_map.json", {"mp_m_freemode_01|torsos_m1": {"collection": "All_m2", "offsets": {"uppr": 100}, "collections": {}}})
        shorts = self.before["m:testpack_m:8:0"]["fingerprint"]
        more = {"classify": str(analyse), "gloves": gloves, "handless": handless, "merges": [merge], "maps": [maps], "sources": [str(self.pack)]}

        self.apply_library({}, [self.pack], **more)
        self.assertEqual(gear(), [{"c": "testpack_m", "l": 0}])
        self.assertFalse((self.out / "gear_f.json").exists())
        self.assertEqual(read_json(self.out / "gloves_m.json"), [{"c": "shirts_m1", "l": 0}, {"c": "shirts_m2", "l": 4, "k": 1}])
        self.assertEqual(read_json(self.out / "handless_m.json"), {":0": ["all_m2", 140], "all_m2:102": ["all_m2", 141]})

        for edits, expected in (({"job": "police"}, [{"c": "testpack_m", "l": 0, "job": True}]), ({"answers": {"job": "yes"}}, [{"c": "testpack_m", "l": 0, "job": True}]),
                                ({"answers": {"job": "no"}}, []), ({"removed": True, "job": "police"}, []), ({"slot": 9, "job": "police"}, [])):
            self.apply_library({shorts: {"key": "m:testpack_m:8:0", **edits}}, [self.pack], **more)
            self.assertEqual(gear(), expected, edits)

        self.apply_library({}, [self.pack])
        self.assertEqual([f.name for f in self.out.glob("*_m.json")], [])
        write_json(analyse / "classify_m.json", {"pieces": []})
        self.apply_library({shorts: {"key": "m:testpack_m:8:0", "job": "fire"}}, [self.pack], **more)
        self.assertEqual(gear(), [{"c": "testpack_m", "l": 0, "job": True}])

    def test_bad_folders(self):
        self.assertIn("error: ", self.apply({}, code=3, out=str(self.pack / "inside")))
        self.assertIn("error: ", self.apply({}, [self.root / "nothing"], code=3))


if __name__ == "__main__":
    main()

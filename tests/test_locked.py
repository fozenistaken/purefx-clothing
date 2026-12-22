import hashlib
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import fixtures, main, read_json, run_engine, write_json
from test_classify import classify, second_pack


class LockedLayout(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="purefx-locked-")
        self.root = Path(self.tmp.name)
        self.a = fixtures(self.root / "src") / "testpack"
        self.b = second_pack(self.a, self.root / "src" / "otherpack")
        self.c = second_pack(self.a, self.root / "src" / "thirdpack")
        for f in list(self.c.rglob("*")):
            if f.is_file() and f.suffix in (".meta", ".lua"):
                f.write_text(f.read_text(encoding="utf8").replace("other_", "third_"), encoding="utf8")
            if f.is_file() and "other_" in f.name:
                f.rename(f.with_name(f.name.replace("other_", "third_")))
        for f in self.c.rglob("*.ytd"):
            f.write_bytes(f.read_bytes() + b"\0")
        self.locked = self.root / "project" / "layout.json"

    def tearDown(self):
        self.tmp.cleanup()

    def optimise(self, packs, name, layout=None, **more):
        out = self.root / "project" / name
        job = {"packs": [str(p) for p in packs], "out": str(out), "outName": "all", "combine": True, "checkFiles": False, "fixParts": False, "fixMipmaps": False,
               "fixWeights": False, "gameBuild": 3570, "layout": str(layout or self.locked), **more}
        r = run_engine("optimise", write_json(self.root / "optimise.json", job))
        self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
        self.assertNotIn("missing after combining", (out / "flags.json").read_text(encoding="utf8"))
        return out, read_json(out / "layout.json")

    def first(self, packs=None):
        out, layout = self.optimise(packs or [self.a, self.b], "first")
        self.locked.write_bytes((out / "layout.json").read_bytes())
        return out, layout

    def diff(self, new, old=None, id="20261210-141500"):
        out = self.root / "project" / "diff"
        r = run_engine("layoutdiff", write_json(self.root / "diff.json", {"old": str(old or self.locked), "new": str(new), "out": str(out), "id": id}))
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        return read_json(out / "layout_diff.json")

    def pieces(self, out, name="again"):
        _, found = classify(self, self.root, [out / "all"], name=name)
        return {p["key"]: p for g in "mf" for p in found[g]["pieces"]}

    def assert_kept(self, out, layout, before_out, before):
        now, was = self.pieces(out, "now"), self.pieces(before_out, "was")
        for id, place in before["pieces"].items():
            self.assertEqual({k: place[k] for k in ("g", "slot", "collection", "index")}, {k: layout["pieces"][id][k] for k in ("g", "slot", "collection", "index")}, id)
        for key, p in was.items():
            if [f["kind"] for f in now[key]["finds"]] != ["empty"]:
                self.assertEqual(now[key]["fingerprint"], p["fingerprint"], key)

    def test_format(self):
        _, layout = self.first()
        self.assertEqual((layout["version"], layout["gameBuild"], layout["resources"]), (1, 3570, ["all"]))
        self.assertEqual(len(layout["pieces"]), 26)
        place = next(p for i, p in layout["pieces"].items() if i.endswith("#m:other_m:11:1"))
        files = place.pop("files")
        self.assertEqual(place, {"g": "m", "slot": 11, "collection": "all_m1", "index": 6, "resource": "all"})
        self.assertTrue(files and all(len(f) == 12 for f in files))
        hat = next(p for i, p in layout["pieces"].items() if i.endswith("#m:testpack_m:p0:0"))
        self.assertEqual(hat["slot"], "p0")

    def test_rerun_reorder_and_new_pack_move_nothing(self):
        first_out, first = self.first()
        for name, packs, added in (("rerun", [self.a, self.b], 0), ("reordered", [self.b, self.a], 0), ("new", [self.c, self.b, self.a], 13)):
            out, layout = self.optimise(packs, name)
            d = self.diff(out / "layout.json")
            self.assertEqual((d["moves"], d["missing"], d["added"], d["shifted"], d["migration"]), ([], [], added, 0, None), name)
            self.assert_kept(out, layout, first_out, first)
        new = [p for i, p in layout["pieces"].items() if "#m:third_m:11:" in i]
        self.assertEqual(sorted(p["index"] for p in new), [10, 11, 12, 13, 14])

    def test_a_removed_pack_leaves_empty_places_and_comes_back(self):
        first_out, first = self.first()
        out, layout = self.optimise([self.a], "removed")
        d = self.diff(out / "layout.json")
        self.assertEqual((d["moves"], d["missing"], d["added"]), ([], [], 0))
        self.assertEqual(sorted(d["emptied"]), sorted(i for i in first["pieces"] if ":other_" in i))
        self.assertEqual({i for i, p in layout["pieces"].items() if p.get("empty")}, set(d["emptied"]))
        now, was = self.pieces(out), self.pieces(first_out, "was")
        self.assertEqual(set(now), set(was))
        for id, place in first["pieces"].items():
            key = f"{place['g']}:{place['collection']}:{place['slot']}:{place['index']}"
            if ":other_" in id:
                self.assertEqual([f["kind"] for f in now[key]["finds"]], ["empty"], key)
            else:
                self.assertEqual(now[key]["fingerprint"], was[key]["fingerprint"], key)
        self.locked.write_bytes((out / "layout.json").read_bytes())
        back, layout = self.optimise([self.a, self.b], "back")
        self.assertEqual([i for i, p in layout["pieces"].items() if p.get("empty")], [])
        self.assert_kept(back, layout, first_out, first)
        self.assertEqual({k: p["fingerprint"] for k, p in self.pieces(back).items()}, {k: p["fingerprint"] for k, p in was.items()})

    def test_a_renamed_pack_keeps_its_places(self):
        _, first = self.first([self.a])
        out, layout = self.optimise([self.b], "renamed")
        d = self.diff(out / "layout.json")
        self.assertEqual((d["moves"], d["replaced"], d["missing"], d["added"]), ([], [], [], 0))

    def test_a_changed_piece_keeps_its_place(self):
        first_out, first = self.first()
        colour = next(f for f in sorted(self.a.rglob("*.ytd")) if "mp_m_freemode_01_" in f.name and "^jbib_diff_001_a" in f.name)
        colour.write_bytes(colour.read_bytes() + b"\0\0")
        out, layout = self.optimise([self.a, self.b], "changed")
        d = self.diff(out / "layout.json")
        self.assertEqual((d["moves"], d["emptied"], d["missing"], d["added"]), ([], [], [], 0))
        self.assertEqual(len(d["replaced"]), 1)
        place = next(p for i, p in layout["pieces"].items() if i.endswith("#m:testpack_m:11:1"))
        ids = [next(i for i in l["pieces"] if i.endswith("#m:testpack_m:11:1")).split("#")[0] for l in (first, layout)]
        self.assertEqual(d["replaced"][0], {"oldFingerprint": ids[0], "newFingerprint": ids[1], "g": "m", "slot": 11, "collection": place["collection"], "index": place["index"], "key": "m:testpack_m:11:1"})
        old = next(i for i in first["pieces"] if i.endswith("#m:testpack_m:11:1"))
        new = next(i for i in layout["pieces"] if i.endswith("#m:testpack_m:11:1"))
        self.assertNotEqual(old, new)
        self.assertNotIn(old, layout["pieces"])
        self.assertEqual(first["pieces"][old]["index"], layout["pieces"][new]["index"])

    def test_a_swapped_piece_never_takes_the_old_place(self):
        _, first = self.first()
        for f in self.a.rglob("*jbib_*001*"):
            if "mp_m_freemode_01_" in f.name:
                f.write_bytes(f.read_bytes() + b"\0\0\0")
        out, layout = self.optimise([self.a, self.b], "swapped")
        d = self.diff(out / "layout.json")
        self.assertEqual((d["moves"], d["replaced"], len(d["emptied"]), d["missing"], d["added"]), ([], [], 1, [], 1))

    def test_files_stay_in_their_part(self):
        part = 60000 / 1073741824

        def where(out):
            return {f.name: f.parent.parent.name for f in out.rglob("*") if f.suffix in (".ydd", ".ytd") and f.parent.name == "stream"}

        first_out, first = self.optimise([self.a, self.b], "first", partGB=part)
        was = where(first_out)
        self.assertGreater(len(set(was.values())), 2)
        self.assertEqual({n: f"all{'' if p == '1' else '_part' + p}" for p, names in first["parts"]["all"].items() for n in names}, was)
        self.locked.write_bytes((first_out / "layout.json").read_bytes())
        out, layout = self.optimise([self.c, self.b, self.a], "more", partGB=part)
        now = where(out)
        self.assertEqual({n: now[n] for n in was}, was)
        order = [r if r == "all" else int(r.split("part")[1]) for r in layout["resources"]]
        last = max(int(r.split("part")[1]) for r in set(was.values()) - {"all"})
        self.assertTrue(all(int(now[n].split("part")[1]) >= last for n in set(now) - set(was)))
        self.assertEqual(order, ["all", *sorted(order[1:])])
        self.assertEqual(where(self.optimise([self.a, self.b], "rerun", partGB=part)[0]), was)
        less = where(self.optimise([self.a], "less", partGB=part)[0])
        self.assertEqual(less, {n: was[n] for n in less})
        self.assertGreater(len(less), len(was) / 2)

    def test_a_full_slot_opens_a_new_collection(self):
        self.optimise([self.a, self.b], "first", maxPerCollection=10)
        self.locked.write_bytes((self.root / "project" / "first" / "layout.json").read_bytes())
        out, layout = self.optimise([self.c, self.a, self.b], "full", maxPerCollection=10)
        self.assertEqual(self.diff(out / "layout.json")["moves"], [])
        tops = {i.split("#")[1]: (p["collection"], p["index"]) for i, p in layout["pieces"].items() if "#m:third_m:11:" in i}
        self.assertEqual(tops["m:third_m:11:0"], ("all_m2", 0))

    def test_a_move_writes_a_migration(self):
        _, first = self.first()
        out, layout = self.optimise([self.b, self.a], "fresh", layout=self.root / "nothing.json")
        d = self.diff(out / "layout.json")
        self.assertGreater(len(d["moves"]), 10)
        file = self.root / "project" / "diff" / "migrations" / "20261210-141500.json"
        self.assertEqual(d["migration"], str(file))
        m = read_json(file)
        self.assertEqual(set(m), {"id", "from", "moves"})
        self.assertEqual((m["id"], m["from"]), ("20261210-141500", hashlib.sha1(self.locked.read_bytes()).hexdigest()))
        self.assertIn({"g": "m", "slot": 11, "from": ["all_m1", 1], "to": ["all_m1", 6]}, m["moves"])
        self.assertEqual(self.diff(out / "layout.json", old=self.root / "nothing.json")["first"], True)

    def test_the_index_lists_live_migrations_and_the_new_one(self):
        first_out, _ = self.first()
        moved, _ = self.optimise([self.b, self.a], "fresh", layout=self.root / "nothing.json")
        live, check = self.root / "project" / "migrations", self.root / "project" / "diff" / "migrations"
        index = check / "index.json"

        def diff(new, id, **more):
            job = {"old": str(self.locked), "new": str(new / "layout.json"), "out": str(check.parent), "id": id, **more}
            r = run_engine("layoutdiff", write_json(self.root / "diff.json", job))
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            return read_json(check.parent / "layout_diff.json")

        diff(first_out, "20261210-100000", migrations=str(live))
        self.assertFalse(index.exists())
        diff(moved, "20261210-110000", migrations=str(live))
        self.assertEqual(read_json(index), ["20261210-110000"])
        for name in ("20261201-090000.json", "20261105-080000.json", "index.json", "notes.txt", "20261105-080000 - Copy.json"):
            write_json(live / name, [])
        diff(moved, "20261210-120000", migrations=str(live))
        self.assertEqual(read_json(index), ["20261105-080000", "20261201-090000", "20261210-120000"])
        self.assertEqual(diff(first_out, "20261210-130000", migrations=str(live))["index"], str(index))
        self.assertEqual(read_json(index), ["20261105-080000", "20261201-090000"])
        for f in live.iterdir():
            f.unlink()
        diff(first_out, "20261210-140000", migrations=str(live))
        self.assertEqual(read_json(index), [])
        diff(moved, "20261210-150000")
        self.assertEqual(read_json(index), ["20261210-110000", "20261210-120000", "20261210-150000"])
        r = run_engine("layoutdiff", write_json(self.root / "diff.json", {"old": str(self.locked), "new": str(moved / "layout.json"), "out": str(check.parent), "id": "latest"}))
        self.assertEqual(r.returncode, 3, r.stdout + r.stderr)

    def test_script_files_use_the_exported_numbers(self):
        out, _ = self.optimise([self.a, self.b], "first")
        _, found = classify(self, self.root, [self.a, self.b], name="src")
        source = {p["key"]: p for p in found["m"]["pieces"]}
        there = read_json(out / "layout.json")["pieces"]
        at = {i.split("#")[1]: (p["collection"].lower(), p["index"]) for i, p in there.items()}
        coat, shorts = "m:other_m:11:3", "m:other_m:8:0"
        library = write_json(self.root / "project" / "library.json", {"version": 1, "pieces": {
            source[coat]["fingerprint"]: {"key": "m:testpack_m:11:3", "copies": {coat: {"slot": 9}}},
            source[shorts]["fingerprint"]: {"key": "m:testpack_m:8:0", "copies": {shorts: {"job": "police"}}}}})
        match = write_json(self.root / "project" / "fit" / "match_m.json", {"tops": {
            "other_m:1": {"a": ["", 8], "s": {"t": ["purefx_shirts_m1", 4], "b": ["purefx_shirts_m1", 9]}, "ta": ["purefx_arms_m3", 2]},
            "testpack_m:0": {"a": ["Other_m", 0], "o": 1, "s": {"t": ["other_m", 0]}},
            "testpack_m:2": {"a": ["other_m", 77]},
            "other_m:3": {"a": ["", 4]}, "gone_m:5": {"a": ["", 4]}, "other_m:50": {"a": ["", 4]}, ":3": {"a": ["purefx_arms_m3", 1]}},
            "hide": {"11": ["other_m:2", ":40", "other_m:50"]}})
        gloves = write_json(self.root / "map.json", [{"c": "", "l": 20, "coll": "purefx_shirts_m1", "i": 3, "tex": 1, "keepHands": False}])
        handless = write_json(self.root / "list.json", [{"coll": "other_m", "li": 0, "kcoll": "purefx_shirts_m1", "ki": 5}, {"coll": "", "li": 4, "kcoll": "purefx_shirts_m1", "ki": 6}])
        applied = self.root / "project" / "applied"

        def apply(packs, **more):
            job = {"library": library, "packs": [str(p) for p in packs], "sources": [str(self.a), str(self.b)], "out": str(applied), "match": [match], "gloves": gloves, "handless": handless,
                   "classify": str(self.root / "project" / "src"), **more}
            r = run_engine("apply", write_json(self.root / "apply.json", job))
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            return read_json(applied / "match_m.json")

        m = apply([out / "all"], maps=[str(out / "all" / "combine_map.json")])
        name = lambda k: "%s:%d" % at[k]
        arms = lambda k: list(at[k])
        self.assertEqual(set(m["tops"]), {name("m:other_m:11:1"), name("m:testpack_m:11:0"), ":3"})
        self.assertEqual(m["tops"][name("m:other_m:11:1")], {"a": ["", 8], "s": {"t": ["purefx_shirts_m1", 4], "b": ["purefx_shirts_m1", 9]}, "ta": ["purefx_arms_m3", 2]})
        top = m["tops"][name("m:testpack_m:11:0")]
        self.assertEqual([x.lower() if isinstance(x, str) else x for x in top["s"]["t"]], arms("m:other_m:8:0"))
        self.assertEqual(top["o"], 1)
        self.assertNotIn("a", top)
        self.assertNotEqual(at["m:other_m:11:1"], ("other_m", 1))
        self.assertEqual(m["hide"], {"11": [name("m:other_m:11:2"), ":40"]})
        self.assertEqual(m["tops"][":3"], {"a": ["purefx_arms_m3", 1]})
        self.assertEqual(read_json(applied / "gear_m.json"), [{"c": at["m:other_m:8:0"][0], "l": at["m:other_m:8:0"][1], "job": True}])
        self.assertEqual(read_json(applied / "gloves_m.json"), [{"c": "purefx_shirts_m1", "l": 3}])
        self.assertEqual(read_json(applied / "handless_m.json")[":4"], ["purefx_shirts_m1", 6])

        m = apply([self.a, self.b], sources=None)
        self.assertEqual(set(m["tops"]), {"other_m:1", "testpack_m:0", ":3"})
        self.assertEqual(m["hide"], {"11": ["other_m:2", ":40"]})
        apply([self.a, self.b], sources=None)
        job = {"library": library, "packs": [str(self.a)], "out": str(applied), "match": [write_json(self.root / "tops.json", {})]}
        r = run_engine("apply", write_json(self.root / "apply.json", job))
        self.assertEqual(r.returncode, 3, r.stdout + r.stderr)

    def test_items_follow_the_final_pieces(self):
        first_out, _ = self.optimise([self.a, self.b], "first")
        _, found = classify(self, self.root, [self.a, self.b], name="src")
        source = {p["key"]: p for p in found["m"]["pieces"]}
        places = {i.split("#")[1]: p for i, p in read_json(first_out / "layout.json")["pieces"].items()}
        exported = {k: f"{p['g']}:{p['collection']}:{p['slot']}:{p['index']}" for k, p in places.items()}
        shorts, removed, hidden = "m:testpack_m:8:0", "m:testpack_m:11:1", "m:other_m:11:2"
        print_of = lambda k: source[k]["fingerprint"]
        library = write_json(self.root / "project" / "library.json", {"version": 1, "pieces": {
            print_of(shorts): {"key": shorts, "slot": 4, "label": "Shorts", "colours": {"1": {"hidden": True}}},
            print_of(removed): {"key": removed, "removed": True}, print_of(hidden): {"key": "m:gone:11:0", "copies": {hidden: {"hidden": True, "colours": {"0": {"price": 5}}}}}}})
        prefix = {"0": "head", "3": "uppr", "4": "lowr", "6": "feet", "8": "accs", "11": "jbib", "p0": "p_head"}

        def pictures(name, keys):
            rows = [{"key": k, "gender": k[0], "collection": k.split(":")[1], "component": prefix[k.split(":")[2]], "drawable": int(k.split(":")[3]), "global": 400 + n, "texture": t,
                     "file": f"{k[0]}/{k.split(':')[1]}/{prefix[k.split(':')[2]]}_{int(k.split(':')[3]):03}_{'ab'[t]}.webp"} for n, k in enumerate(keys) for t in (0, 1)]
            return write_json(self.root / name, rows)

        def apply(optimised, packs, name, pics, **more):
            out = self.root / "project" / name
            job = {"library": library, "packs": [str(optimised / "all")], "sources": [str(p) for p in packs], "maps": [str(optimised / "all" / "combine_map.json")], "out": str(out), "layout": str(self.locked),
                   "base": str(optimised / "layout.json"), "gameBuild": 3570, "pictures": pics, "legs": {"ydd": str(self.root / "src" / "legs.ydd"), "ytd": str(self.root / "src" / "legs.ytd")}, **more}
            r = run_engine("apply", write_json(self.root / "apply.json", job))
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            return out, {p["key"]: p for p in read_json(out / "items_m.json")["pieces"]}, read_json(out / "apply_report.json")

        match = write_json(self.root / "match_m.json", {"tops": {}, "hide": {"11": ["testpack_m:3"]}})
        game = ["m:base:11:4", "m:mp_m_heist:4:2"]
        pics = pictures("pictures_m.json", [k for s, k in exported.items() if s[0] == "m"] + game)
        out, items, report = apply(first_out, [self.a, self.b], "applied1", [pics], match=[match])
        moved = next(c["newKey"] for c in report["changes"] if c["kind"] == "moved")
        mine = [p for p in items.values() if p.get("label") == "Shorts"]
        self.assertEqual([p["key"] for p in mine], [moved])
        self.assertNotIn(exported[shorts], items)
        self.assertEqual((mine[0]["slot"], mine[0]["component"], mine[0]["id"]), (4, "lowr", moved.replace(":", "_").lower()))
        was = exported[shorts].split(":")
        self.assertEqual(mine[0]["colours"], [{"texture": 0, "picture": f"m/{was[1]}/accs_{int(was[3]):03}_a.webp"}, {"texture": 1, "picture": f"m/{was[1]}/accs_{int(was[3]):03}_b.webp", "hidden": True}])
        self.assertNotIn("global", mine[0])
        self.assertNotIn(exported[removed], items)
        self.assertTrue(items[exported[hidden]]["hidden"])
        self.assertTrue(items[exported["m:testpack_m:11:3"]]["hidden"])
        self.assertNotIn("hidden", items[exported["m:testpack_m:11:0"]])
        self.assertIn("global", items[exported["m:testpack_m:11:0"]])
        self.assertTrue(set(game) <= set(items))
        self.assertEqual((items["m:base:11:4"]["collection"], items["m:base:11:4"]["id"]), ("", "m_base_11_4"))
        self.assertFalse([k for k in items if k.split(":")[2] in ("0", "3", "8")])
        self.assertEqual(len({p["id"] for p in items.values()}), len(items))
        want = {k for s, k in exported.items() if s[0] == "m" and s.split(":")[2] not in ("0", "3", "8")} - {exported[removed]} | {moved, *game}
        self.assertEqual(set(items), want)

        match_id = lambda k: "%s:%s" % (exported[k].split(":")[1].lower(), exported[k].split(":")[3])
        hidden_in = lambda its: {k for k, p in its.items() if p.get("hidden")}
        for name, more in (("waiting1", {"match": [match]}), ("waiting2", {})):
            out_w, items_w, _ = apply(first_out, [self.a, self.b], name, [pics], waiting=["m:testpack_m:11:0", "f:testpack_f:11:0", "m:nowhere:11:9"], **more)
            m = read_json(out_w / "match_m.json")
            self.assertEqual(m["waiting"], {"11": [match_id("m:testpack_m:11:0")]}, name)
            self.assertEqual(m["hide"], {"11": [match_id("m:testpack_m:11:3")]} if more else {}, name)
            before = hidden_in(items) - (set() if more else {exported["m:testpack_m:11:3"]})
            self.assertEqual(hidden_in(items_w), before | {exported["m:testpack_m:11:0"]}, name)
        self.assertNotIn("waiting", read_json(out / "match_m.json"))

        self.locked.write_bytes((out / "layout.json").read_bytes())
        less_out, _ = self.optimise([self.a], "second")
        out, items, _ = apply(less_out, [self.a], "applied2", [pics])
        self.assertEqual([p["key"] for p in items.values() if p.get("label") == "Shorts"], [moved])
        self.assertFalse([k for s, k in exported.items() if ":other_m:" in s and k in items])

        out, items, _ = apply(less_out, [self.a], "applied3", [pictures("by_source.json", [k for k in source if ":testpack_m:" in k])])
        self.assertEqual(items[moved]["colours"][0]["picture"], "m/testpack_m/accs_000_a.webp")
        self.assertIn(exported["m:testpack_m:11:0"], items)
        r = run_engine("apply", write_json(self.root / "apply.json", {**read_json(self.root / "apply.json"), "pictures": [str(self.root / "gone.json")]}))
        self.assertEqual(r.returncode, 3)

    def test_a_piece_moved_after_the_first_export(self):
        optimised, _ = self.optimise([self.a, self.b], "first")
        _, found = classify(self, self.root, [self.a, self.b], name="src")
        source = {p["key"]: p for p in found["m"]["pieces"]}
        places = {i.split("#")[1]: p for i, p in read_json(optimised / "layout.json")["pieces"].items()}
        at = lambda k: f"{places[k]['g']}:{places[k]['collection']}:{places[k]['slot']}:{places[k]['index']}"
        coat, legless = "m:testpack_m:11:3", "m:testpack_m:4:1"
        rows = [{"gender": "m", "collection": p["collection"], "component": {4: "lowr", 11: "jbib"}[p["slot"]], "drawable": p["index"], "global": 1, "texture": 0, "file": f"{k}.webp"}
                for k, p in places.items() if p["g"] == "m" and p["slot"] in (4, 11)]
        pics = write_json(self.root / "pictures_m.json", rows)

        def export(name, coat_edit=None, legs=False, optimised=optimised, packs=(self.a, self.b), live=True):
            pieces = {}
            if coat_edit:
                pieces[source[coat]["fingerprint"]] = {"key": coat, "copies": {}, **coat_edit}
            if legs:
                pieces[source[legless]["fingerprint"]] = {"key": legless, "copies": {}, "addLegs": True}
            library = write_json(self.root / "project" / "library.json", {"version": 1, "pieces": pieces})
            out = self.root / "project" / name
            job = {"library": library, "packs": [str(optimised / "all")], "sources": [str(p) for p in packs], "maps": [str(optimised / "all" / "combine_map.json")], "out": str(out), "layout": str(self.locked),
                   "base": str(optimised / "layout.json"), "gameBuild": 3570, "pictures": [pics], "legs": {"ydd": str(self.root / "src" / "legs.ydd"), "ytd": str(self.root / "src" / "legs.ytd")}}
            r = run_engine("apply", write_json(self.root / "apply.json", job))
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            self.report = read_json(out / "apply_report.json")
            items = {p["key"]: p for p in read_json(out / "items_m.json")["pieces"]}
            d = self.diff(out / "layout.json") if self.locked.exists() else None
            if live:
                self.locked.write_bytes((out / "layout.json").read_bytes())
            return out, items, d

        def again(name):
            return self.optimise([self.a, self.b], name)[0]

        split = lambda key: [key.split(":")[1], int(key.split(":")[3])]
        key_id = lambda key: key.replace(":", "_").lower()
        aliases = lambda items: {k: (p["aliasOf"], p["aliasKey"], p["hidden"]) for k, p in items.items() if "aliasOf" in p}

        _, items, _ = export("e1")
        self.assertEqual(aliases(items), {})
        self.assertIn(at(coat), items)
        _, items, d = export("e1b")
        self.assertEqual((d["moves"], d["slotMoves"], d["migration"], aliases(items)), ([], [], None, {}))

        _, items, d = export("e2", {"slot": 9}, optimised=again("o2"))
        new = next(c["newKey"] for c in self.report["changes"] if c["kind"] == "moved")
        self.assertEqual(d["slotMoves"], [{"g": "m", "slot": 11, "from": split(at(coat)), "toSlot": 9, "to": split(new)}])
        self.assertEqual((d["moves"], d["emptied"], d["missing"]), ([], [], []))
        m = read_json(d["migration"])
        self.assertEqual((set(m), m["moves"], m["slotMoves"]), ({"id", "from", "moves", "slotMoves"}, [], d["slotMoves"]))
        self.assertEqual(aliases(items), {at(coat): (key_id(new), new, True)})
        self.assertEqual([p["id"] for p in items.values() if not p.get("hidden") and p["key"] in (new, at(coat))], [key_id(new)])
        self.assertEqual(items[at(coat)]["colours"][0]["picture"], items[new]["colours"][0]["picture"])

        _, items, d = export("e3", {"slot": 9}, optimised=again("o3"))
        self.assertEqual((d["moves"], d["slotMoves"], aliases(items)), ([], [], {at(coat): (key_id(new), new, True)}))

        out, items, d = export("e4", {"slot": 5}, optimised=again("o4"))
        bag = next(c["newKey"] for c in self.report["changes"] if c["kind"] == "moved")
        self.assertEqual(d["slotMoves"], [{"g": "m", "slot": 9, "from": split(new), "toSlot": 5, "to": split(bag)}])
        self.assertEqual(d["emptied"], [])
        self.assertEqual(aliases(items), {at(coat): (key_id(bag), bag, True), new: (key_id(bag), bag, True)})
        models = lambda out, *keys: {k: next(p["fingerprint"] for p in self.pieces(out, "now").values() if p["key"] == k) for k in keys}
        self.assertEqual(models(out, at(coat), new, bag), {k: source[coat]["fingerprint"] for k in (at(coat), new, bag)})
        self.assertTrue(read_json(out / "script_data.json")["pieces"][new]["hidden"])
        listed = [k for k, p in items.items() if not p.get("hidden") and k in (at(coat), new, bag)]
        self.assertEqual(listed, [bag])
        out, items, d = export("e4b", {"slot": 5}, optimised=again("o4b"))
        self.assertEqual((d["moves"], d["slotMoves"], d["emptied"], set(aliases(items))), ([], [], [], {at(coat), new}))
        self.assertEqual(models(out, new, bag), {k: source[coat]["fingerprint"] for k in (new, bag)})

        out, items, d = export("e5", optimised=again("o5"))
        self.assertEqual(models(out, new, bag), {k: source[coat]["fingerprint"] for k in (new, bag)})
        self.assertEqual(d["slotMoves"], [{"g": "m", "slot": 5, "from": split(bag), "toSlot": 11, "to": split(at(coat))}])
        self.assertEqual(d["emptied"], [])
        self.assertNotIn("hidden", items[at(coat)])
        self.assertEqual(aliases(items), {new: (key_id(at(coat)), at(coat), True), bag: (key_id(at(coat)), at(coat), True)})

        _, items, d = export("e6", legs=True, optimised=again("o6"))
        legs = next(c["newKey"] for c in self.report["changes"] if c["kind"] == "legs")
        self.assertEqual((d["moves"], d["slotMoves"]), ([{"g": "m", "slot": 4, "from": split(at(legless)), "to": split(legs)}], []))
        self.assertEqual(aliases(items)[at(legless)], (key_id(legs), legs, True))

        out, _, d = export("e6b", {"removed": True}, optimised=again("o6b"), live=False)
        self.assertEqual({k: [f["kind"] for f in next(p["finds"] for p in self.pieces(out, "now").values() if p["key"] == k)] for k in (new, bag)}, {new: ["empty"], bag: ["empty"]})

        fresh, _ = self.optimise([self.b, self.a], "fresh", layout=self.root / "nothing.json")
        _, _, d = export("e7", {"slot": 9}, legs=True, optimised=fresh, live=False)
        sources = [(m["g"], m["slot"], *m["from"]) for m in d["moves"] + d["slotMoves"]]
        self.assertEqual(len(sources), len(set(sources)))
        self.assertEqual(len(d["slotMoves"]), 1)

    def test_a_given_place_is_never_given_again(self):
        optimised, _ = self.optimise([self.a, self.b], "first")
        _, found = classify(self, self.root, [self.a, self.b], name="src")
        source = {p["key"]: p for p in found["m"]["pieces"]}
        coat, shirt, vest = "m:testpack_m:11:3", "m:testpack_m:11:0", "m:testpack_m:8:2"

        def export(name, edits, live):
            library = write_json(self.root / "project" / "library.json", {"version": 1, "pieces": {source[k]["fingerprint"]: {"key": k, "copies": {}, **e} for k, e in edits.items()}})
            out = self.root / "project" / name
            r = run_engine("apply", write_json(self.root / "apply.json", {
                "library": library, "packs": [str(optimised / "all")], "sources": [str(self.a), str(self.b)], "maps": [str(optimised / "all" / "combine_map.json")], "out": str(out),
                "layout": str(live), "base": str(optimised / "layout.json"), "gameBuild": 3570}))
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            report = read_json(out / "apply_report.json")
            self.assertEqual(report["skipped"], [])
            pieces = self.pieces(out, name + "_pieces")
            self.assertEqual({k: p["fingerprint"] for k, p in pieces.items() if ":9:" not in k}.keys(), {k for k in self.pieces(optimised, "was")})
            moved = {c["oldKey"]: c["newKey"] for c in report["changes"] if c["kind"] == "moved"} if edits else {}
            return out / "layout.json", {k: p for k, p in pieces.items() if ":9:" in k}, report, moved

        fp = lambda key: source[key]["fingerprint"]
        kinds = lambda piece: [f["kind"] for f in piece["finds"]]
        live, slot9, _, _ = export("p1", {coat: {"slot": 9}}, self.locked)
        self.assertEqual({k: p["fingerprint"] for k, p in slot9.items()}, {"m:all_m1:9:0": fp(coat)})

        both, slot9, _, _ = export("p2", {coat: {"slot": 9}, shirt: {"slot": 9}}, live)
        self.assertEqual({k: p["fingerprint"] for k, p in slot9.items()}, {"m:all_m1:9:0": fp(coat), "m:all_m1:9:1": fp(shirt)})
        self.assertEqual(self.diff(both, live)["moves"], [])

        undone, slot9, _, _ = export("p3", {shirt: {"slot": 9}}, live)
        self.assertEqual({k: p["fingerprint"] for k, p in slot9.items()}, {"m:all_m1:9:0": fp(coat), "m:all_m1:9:1": fp(shirt)})

        removed, slot9, _, _ = export("p4", {coat: {"removed": True}, shirt: {"slot": 9}}, live)
        self.assertEqual((kinds(slot9["m:all_m1:9:0"]), slot9["m:all_m1:9:1"]["fingerprint"]), (["empty"], fp(shirt)))

        gone, slot9, _, _ = export("p5", {coat: {"removed": True}}, live)
        self.assertEqual(slot9, {})
        _, slot9, _, _ = export("p6", {coat: {"removed": True}, vest: {"slot": 9}}, gone)
        self.assertEqual(slot9["m:all_m1:9:1"]["fingerprint"], fp(vest))

        _, slot9, _, _ = export("p7", {vest: {"slot": 9}, shirt: {"slot": 9}}, both)
        self.assertEqual({k: p["fingerprint"] for k, p in slot9.items()}, {"m:all_m1:9:0": fp(coat), "m:all_m1:9:1": fp(shirt), "m:all_m1:9:2": fp(vest)})

    def test_a_place_the_pack_uses_itself_is_not_overwritten(self):
        pack = self.a
        _, found = classify(self, self.root, [pack], name="src")
        source = {p["key"]: p for p in found["m"]["pieces"]}
        coat = "m:testpack_m:11:3"
        library = write_json(self.root / "project" / "library.json", {"version": 1, "pieces": {source[coat]["fingerprint"]: {"key": coat, "copies": {}, "slot": 8}}})

        def export(name):
            out = self.root / "project" / name
            r = run_engine("apply", write_json(self.root / "apply.json", {"library": library, "packs": [str(pack)], "out": str(out), "layout": str(self.locked), "gameBuild": 3570}))
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            _, now = classify(self, self.root, [out / "testpack"], ("m",), name + "_now")
            return out, {p["key"]: p["fingerprint"] for p in now["m"]["pieces"]}

        out, pieces = export("one")
        self.assertEqual(pieces["m:testpack_m:8:3"], source[coat]["fingerprint"])
        layout = read_json(out / "layout.json")
        made = next(i for i in layout["pieces"] if ">" in i)
        layout["pieces"][made]["index"] = 1
        write_json(self.locked, layout)
        out, pieces = export("two")
        self.assertEqual({k: pieces[k] for k in source}, {k: p["fingerprint"] for k, p in source.items()})
        self.assertEqual(pieces["m:testpack_m:8:3"], source[coat]["fingerprint"])
        self.assertEqual(len(self.diff(out / "layout.json")["moves"]), 1)

    def test_moved_pieces_keep_their_place_too(self):
        first_out, _ = self.optimise([self.a, self.b], "first")
        sources = [self.a, self.b]
        _, found = classify(self, self.root, sources, name="src")
        shorts = next(p for p in found["m"]["pieces"] if p["key"] == "m:testpack_m:8:0")
        library = write_json(self.root / "project" / "library.json", {"version": 1, "pieces": {shorts["fingerprint"]: {"key": shorts["key"], "slot": 4}}})

        def apply(optimised, packs, name):
            out = self.root / "project" / name
            job = {"library": library, "packs": [str(optimised / "all")], "sources": [str(p) for p in packs], "maps": [str(optimised / "all" / "combine_map.json")], "out": str(out),
                   "layout": str(self.locked), "base": str(optimised / "layout.json"), "gameBuild": 3570, "legs": {"ydd": str(self.root / "src" / "legs.ydd"), "ytd": str(self.root / "src" / "legs.ytd")}}
            r = run_engine("apply", write_json(self.root / "apply.json", job))
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            return out, read_json(out / "apply_report.json")

        out, report = apply(first_out, sources, "applied1")
        place = report["changes"][0]["newKey"]
        self.assertEqual(place, "m:all_m1:4:6")
        self.locked.write_bytes((out / "layout.json").read_bytes())
        again, layout = self.optimise([self.c, self.a, self.b], "second")
        self.assertEqual(self.diff(again / "layout.json")["moves"], [])
        third = sorted(p["index"] for i, p in layout["pieces"].items() if "#m:third_m:4:" in i)
        self.assertEqual(third, [7, 8, 9])
        out2, report2 = apply(again, [self.c, self.a, self.b], "applied2")
        self.assertEqual(report2["changes"][0]["newKey"], place)
        d = self.diff(out2 / "layout.json")
        self.assertEqual((d["moves"], d["missing"]), ([], []))
        key = lambda o: {p["key"]: p for p in classify(self, self.root, [o / "all"], ("m",), "x")[1]["m"]["pieces"]}[place]
        self.assertEqual(key(out)["fingerprint"], key(out2)["fingerprint"])
        self.assertEqual(key(out2)["textures"], 2)

    def test_fit_layouts_travel_with_the_packs(self):
        def part(name, group, slot, coll, count, empty=()):
            pieces = {f"{group}/tee/fp{i}#tee/m:x:11:{i}": {"g": "m", "slot": slot, "collection": coll, "index": i, "resource": coll[:-3], "files": [f"f{i}"], **({"empty": True} if i in empty else {})} for i in range(count)}
            return write_json(self.root / name / "layout.json", {"version": 1, "fit": {"collections": [{"g": "m", "name": coll, "resource": coll[:-3], "sizes": {str(slot): count}}], "pieces": pieces}})

        library = write_json(self.root / "project" / "library.json", {"version": 1, "pieces": {}})

        def apply(optimised, name, layouts):
            out = self.root / "project" / name
            job = {"library": library, "packs": [str(optimised / "all")], "sources": [str(self.a)], "maps": [str(optimised / "all" / "combine_map.json")], "out": str(out),
                   "layout": str(self.locked), "base": str(optimised / "layout.json"), "layouts": layouts, "gameBuild": 3570}
            r = run_engine("apply", write_json(self.root / "apply.json", job))
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            return out, read_json(out / "layout.json")

        first_out, _ = self.optimise([self.a], "first")
        out, layout = apply(first_out, "applied1", [part("fit", "shirt", 8, "shirts_m1", 3), part("gloves", "glove", 10, "shirts_m1", 2)])
        self.assertEqual(len(layout["fit"]["pieces"]), 5)
        self.assertEqual(layout["fit"]["collections"], [{"g": "m", "name": "shirts_m1", "resource": "shirts", "sizes": {"10": 2, "8": 3}}])
        self.locked.write_bytes((out / "layout.json").read_bytes())

        again, base = self.optimise([self.a, self.b], "second")
        self.assertEqual(base["fit"], layout["fit"])
        self.assertEqual({c["name"] for c in base["collections"]}, {"all_m1", "all_f1"})
        self.assertFalse([f for f in again.rglob("*") if "shirts" in f.name])
        out2, kept = apply(again, "applied2", [])
        self.assertEqual(kept["fit"], layout["fit"])
        self.assertEqual(self.diff(out2 / "layout.json")["emptied"], [])
        out3, less = apply(again, "applied3", [part("fit", "shirt", 8, "shirts_m1", 3, empty=(1,))])
        self.assertEqual(sum(i.startswith("glove/") for i in less["fit"]["pieces"]), 2)
        d = self.diff(out3 / "layout.json")
        self.assertEqual((d["moves"], d["replaced"], d["emptied"], d["missing"]), ([], [], ["shirt/tee/fp1#tee/m:x:11:1"], []))


class Torsos(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="purefx-torsos-")
        self.root = Path(self.tmp.name)
        self.layout = self.root / "layout.json"
        self.shaped = self.root / "shaped"
        (self.shaped / "models").mkdir(parents=True)
        (self.root / "bare.ydd").write_bytes(b"bare")

    def tearDown(self):
        self.tmp.cleanup()

    def shape(self, id, at=None, model=b"shaped"):
        name = id.replace(":", "_").replace("#", "_")
        row = {"id": id, "top": id.split("#")[0], "ydd": f"models/{name}.ydd", "ytd": f"models/{name}.ytd", **({"coll": at[0], "index": at[1]} if at else {"pending": True})}
        if model:
            (self.shaped / row["ydd"]).write_bytes(model)
            (self.shaped / row["ytd"]).write_bytes(b"skin")
        file = self.shaped / "shapes_m.json"
        write_json(file, {"pieces": (read_json(file)["pieces"] if file.exists() else []) + [row]})

    def shapes(self):
        return {r["id"]: "pending" if r.get("pending") else f"{r['coll']}:{r['index']}" for r in read_json(self.shaped / "shapes_m.json")["pieces"]}

    def model_at(self, coll, index):
        place = read_json(self.layout)["fit"]["pieces"][f"torso/slot/{coll}:{index}#{coll}:{index}"]
        self.assertFalse(place.get("empty"))
        return place["files"][0]

    def place(self, kept=(), max=4, **uses):
        rows = []
        for id, (mesh, files) in uses.items():
            file = self.root / f"{mesh}.bin"
            file.write_text(mesh, encoding="utf8")
            rows.append({"id": id, "files": files.split(), "mesh": str(file)})
        out = self.root / "new.json"
        job = {"layout": str(self.layout), "out": str(out), "max": max, "uses": rows, "kept": [hashlib.md5(k.encode()).hexdigest().upper() for k in kept],
               "shaped": str(self.shaped), "bare": str(self.root / "bare.ydd")}
        r = run_engine("torsocheck", write_json(self.root / "job.json", job))
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.empty = sorted(f"{p['collection']}:{p['index']}" for p in read_json(out)["fit"]["pieces"].values() if p.get("empty"))
        old = read_json(self.layout)["fit"]["pieces"] if self.layout.exists() else {}
        new = read_json(out)["fit"]["pieces"]
        for id, p in old.items():
            self.assertEqual([p[k] for k in ("g", "slot", "collection", "index")], [new[id][k] for k in ("g", "slot", "collection", "index")])
        self.layout.write_bytes(out.read_bytes())
        return read_json(str(out) + ".spots.json")

    def test_order_and_new_tops_keep_every_torso(self):
        self.assertEqual(self.place(a=("A", "fa"), b=("B", "fb"), c=("A", "fc")), {"a": "arms_m1:0", "b": "arms_m1:1", "c": "arms_m1:0"})
        self.assertEqual(self.place(d=("D", "fd"), c=("A", "fc"), b=("B", "fb"), a=("A", "fa")), {"a": "arms_m1:0", "b": "arms_m1:1", "c": "arms_m1:0", "d": "arms_m1:2"})

    def test_a_refit_changes_only_its_own_torso(self):
        self.place(a=("A", "fa"), b=("B", "fb"), c=("A", "fc"))
        self.assertEqual(self.place(a=("A2", "fa"), b=("B2", "fb"), c=("A", "fc")), {"a": "arms_m1:2", "b": "arms_m1:1", "c": "arms_m1:0"})

    def test_a_torso_without_a_top_keeps_its_model(self):
        self.place(a=("A", "fa"), b=("B", "fb"))
        self.assertEqual(self.place(kept=["A"], b=("B", "fb"), e=("E", "fe")), {"b": "arms_m1:1", "e": "arms_m1:2"})
        self.assertEqual(self.empty, [])
        self.place(b=("B", "fb"), e=("E", "fe"))
        self.assertEqual(self.empty, ["arms_m1:0"])
        self.assertEqual(self.place(a=("A", "fa"), b=("B", "fb"), e=("E", "fe"))["a"], "arms_m1:0")

    def test_a_full_collection_continues_in_the_next(self):
        self.place(a=("A", "fa"), b=("B", "fb"), c=("C", "fc"), d=("D", "fd"))
        self.assertEqual(self.place(e=("E", "fe"), d=("D", "fd"), c=("C", "fc"), b=("B", "fb"), a=("A", "fa"))["e"], "arms_m2:0")

    SHAPED, BARE = (f"mesh:{hashlib.md5(m).hexdigest().upper()}" for m in (b"shaped", b"bare"))

    def test_a_shaped_torso_keeps_its_number(self):
        self.shape("m:x:11:1#1", ("arms_m1", 2))
        self.assertEqual(self.place(max=9, a=("A", "fa"), b=("B", "fb"), c=("C", "fc")), {"a": "arms_m1:0", "b": "arms_m1:1", "c": "arms_m1:3"})
        self.assertEqual(self.model_at("arms_m1", 2), self.SHAPED)
        self.assertEqual(self.place(max=9, d=("D", "fd"), a=("A2", "fa")), {"a": "arms_m1:0", "d": "arms_m1:4"})
        self.assertEqual(self.model_at("arms_m1", 2), self.SHAPED)
        self.assertEqual(self.shapes(), {"m:x:11:1#1": "arms_m1:2"})

    def test_a_number_another_torso_took_moves_the_shape(self):
        self.place(a=("A", "fa"), b=("B", "fb"))
        self.shape("m:x:11:1#1", ("arms_m1", 1))
        self.assertEqual(self.place(a=("A", "fa"), b=("B", "fb")), {"a": "arms_m1:0", "b": "arms_m1:1"})
        self.assertEqual(self.shapes(), {"m:x:11:1#1": "arms_m1:2"})

    def test_a_pending_shape_gets_its_number_in_the_next_fit(self):
        self.shape("m:x:11:1#1")
        self.shape("m:x:11:2#1", model=None)
        self.place(a=("A", "fa"), b=("B", "fb"))
        self.assertEqual(self.shapes(), {"m:x:11:1#1": "arms_m1:2", "m:x:11:2#1": "pending"})
        self.assertEqual(self.model_at("arms_m1", 2), self.SHAPED)

    def test_a_shape_without_its_model_never_turns_empty(self):
        self.shape("m:x:11:1#1")
        self.place(a=("A", "fa"))
        (self.shaped / "models" / "m_x_11_1_1.ydd").unlink()
        self.place(kept=["shaped"], a=("A", "fa"))
        self.assertEqual(self.model_at("arms_m1", 1), self.SHAPED)
        self.place(a=("A", "fa"))
        self.assertEqual(self.model_at("arms_m1", 1), self.BARE)
        (self.shaped / "shapes_m.json").unlink()
        self.place(a=("A", "fa"))
        self.assertEqual(self.model_at("arms_m1", 1), self.BARE)


if __name__ == "__main__":
    main()

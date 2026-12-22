import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import fixtures, fixtures_exe, json_lines, main, read_json, run_engine, write_json
from test_classify import classify, tree

LOOSE = {
    "Cool Shirt Male/jbib_018_u.ydd": "m:11", "Shorts for MP Male/lowr_005_r.ydd": "m:4", "Hat replace/mp_m_freemode_01_p^p_head_003.ydd": "m:p0",
    "Copy male/jbib_000_u (1).ydd": "m:11", "Dress female/jbib_002_u.ydd": "f:11", "Other number male/jbib_002_u.ydd": "m:11",
    "Two by name male/mp_m_freemode_01_packa^task_000_u.ydd": "m:9", "Two by name male/mp_m_freemode_01_packb^task_000_u.ydd": "m:9",
}
SKIPPED = {
    "Mystery/jbib_001_u.ydd": "male or female is not clear", "Bare male/feet_001_u.ydd": "no textures found for it",
    "Old male/Franklin/jbib_001_u.ydd": "singleplayer character version", "Alternate male/jbib_003_u_1.ydd": "alternate model (_1, _2): not carried over",
    "Lonely male/berd_diff_007_a_uni.ytd": "only a texture for a game piece: it does not bring its own model",
    "notes.txt": "not a clothing file", "shirts.zip": "the archive is damaged",
}


def short(text):
    return text.replace("\\", "/").removeprefix("loose/")


class ImportTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="purefx-import-")
        self.root = Path(self.tmp.name)
        fixtures(self.root / "src")
        self.into = self.root / "project" / "added"

    def tearDown(self):
        self.tmp.cleanup()

    def run_import(self, *sources, code=0, **more):
        r = run_engine("import", write_json(self.root / "job.json", {"sources": [str(s) for s in sources], "into": str(self.into), "gender": "auto", **more}))
        self.assertEqual(r.returncode, code, r.stdout + r.stderr)
        if code:
            return r
        self.assertRegex(r.stdout, r"progress: import \d+%")
        report = read_json(self.into / "import_report.json")
        self.assertEqual(set(report), {"added", "skipped", "changed", "problems", "fixable", "asNew", "merged", "waiting"})
        for a in report["added"]:
            self.assertEqual(set(a), {"key", "fingerprint", "slot", "from"})
        for s in report["skipped"]:
            self.assertEqual(set(s), {"from", "reason"})
        for c in report["changed"]:
            self.assertEqual(set(c), {"from", "done"})
        for p in report["problems"]:
            self.assertEqual(set(p), {"key", "reason"})
        self.assertEqual(list(self.into.parent.glob("_import-*")), [])
        return report

    def pieces(self, name):
        _, out = classify(self, self.root, [self.into], name=name)
        return {p["key"]: p for g in "mf" for p in out[g]["pieces"]}

    def test_loose_files(self):
        loose = self.root / "src" / "loose"
        before = tree(loose)
        report = self.run_import(loose)
        self.assertEqual(tree(loose), before)
        added = {short(a["from"]): a for a in report["added"]}
        rpf = [f for f in added if f.startswith("dlc.rpf/")]
        self.assertEqual(len(rpf), 1, added.keys())
        self.assertTrue(added[rpf[0]]["key"].startswith("m:added_m1:5:"))
        self.assertEqual({f: ":".join((a["key"].split(":")[0], a["key"].split(":")[2])) for f, a in added.items() if f not in rpf}, LOOSE)
        skipped = {short(s["from"]): s["reason"] for s in report["skipped"]}
        for f, reason in SKIPPED.items():
            self.assertEqual(skipped.get(f), reason, f)
        pieces = self.pieces("a")
        self.assertEqual({a["key"]: a["fingerprint"] for a in report["added"]}, {k: p["fingerprint"] for k, p in pieces.items()})
        self.assertEqual(pieces[added["Cool Shirt Male/jbib_018_u.ydd"]["key"]]["textures"], 2)
        self.assertEqual([c["name"] for c in pieces[added["Shorts for MP Male/lowr_005_r.ydd"]["key"]]["colours"]], ["green", "grey"])
        colour = lambda f: pieces[added[f]["key"]]["colours"][0]["name"]
        self.assertEqual(colour("Two by name male/mp_m_freemode_01_packa^task_000_u.ydd"), "red")
        self.assertEqual(colour("Two by name male/mp_m_freemode_01_packb^task_000_u.ydd"), "blue")
        self.assertEqual(colour("Other number male/jbib_002_u.ydd"), "purple")
        self.assertTrue((self.into / "fxmanifest.lua").exists())

    def test_whole_pack_then_more(self):
        src = self.root / "src"
        first = self.run_import(src / "testpack")
        self.assertEqual(len(first["added"]), 13, first)
        keys = {a["key"]: a["fingerprint"] for a in first["added"]}
        self.assertIn("m:added_m1:11:3", keys)
        self.assertIn("f:added_f1:11:0", keys)
        second = self.run_import(src / "loose" / "Cool Shirt Male")
        self.assertEqual([a["key"] for a in second["added"]], ["m:added_m1:11:5"])
        pieces = self.pieces("b")
        self.assertEqual({k: pieces[k]["fingerprint"] for k in keys}, keys)
        before = tree(self.into / "stream")
        third = self.run_import(src / "loose" / "Cool Shirt Male", src / "testpack")
        self.assertEqual(third["added"], [])
        reasons = sorted(s["reason"] for s in third["skipped"])
        self.assertEqual(reasons, ["already added as m:added_m1:11:5", "every piece of this collection is already added", "every piece of this collection is already added"])
        self.assertEqual(tree(self.into / "stream"), before)

    def test_a_pack_named_like_the_added_one_is_added_beside_it(self):
        other = self.into
        self.into = self.root / "other" / "added"
        theirs = self.run_import(self.root / "src" / "loose" / "Cool Shirt Male")["added"][0]
        dropped, self.into = self.into, other
        first = self.run_import(self.root / "src" / "testpack")
        report = self.run_import(dropped)
        self.assertEqual([a["fingerprint"] for a in report["added"]], [theirs["fingerprint"]])
        self.assertNotIn(report["added"][0]["key"], [a["key"] for a in first["added"]])
        pieces = self.pieces("both")
        self.assertEqual({k: p["fingerprint"] for k, p in pieces.items()}, {a["key"]: a["fingerprint"] for a in first["added"] + report["added"]})

    def test_names_in_an_rpf_stay_in_the_work_folder(self):
        evil = self.root / "drop" / "evil male"
        evil.mkdir(parents=True)
        packed = (self.root / "src" / "loose" / "dlc.rpf").read_bytes()
        folder, model = b"mp_m_freemode_01\0", b"hand_000_u.ydd\0"
        for name in (b"..\\..\\..\\a.lua\0", b"../../../a.lua\0"):
            changed = packed.replace(folder, b"xp_m_freemode_01\0").replace(model, name)
            self.assertEqual((len(changed), changed == packed), (len(packed), False))
            (evil / "mod.rpf").write_bytes(changed)
            job = write_json(self.root / "job.json", {"sources": [str(evil)], "into": str(self.into), "gender": "auto"})
            before = {f for f in self.root.rglob("*") if self.into not in (f, *f.parents)}
            r = run_engine("import", job)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            self.assertEqual({f for f in self.root.rglob("*") if self.into not in (f, *f.parents)} - before - {self.into.parent}, set(), name)

    def test_upper_case_names_on_turkish_windows(self):
        pack = shutil.copytree(self.root / "src" / "testpack", self.root / "src" / "UPPER")
        for f in list((pack / "stream").iterdir()):
            at = f.name.find("^") + 1
            if at:
                f.rename(f.with_name(f.name[:at] + f.name[at:].upper()))
        job = write_json(self.root / "job.json", {"sources": [str(pack)], "into": str(self.into), "gender": "auto"})
        r = subprocess.run([str(fixtures_exe()), "engine", "tr-TR", "import", job], capture_output=True, text=True, encoding="utf8", timeout=600)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        report = read_json(self.into / "import_report.json")
        self.assertEqual((len(report["added"]), report["skipped"]), (13, []))

    def test_gender_and_single_files(self):
        folder = self.root / "src" / "loose" / "Mystery"
        report = self.run_import(folder / "jbib_001_u.ydd", folder / "jbib_diff_001_a_uni.ytd", gender="f")
        self.assertEqual([a["key"] for a in report["added"]], ["f:added_f1:11:0"])

    def test_the_answer_for_unclear_pieces(self):
        loose = self.root / "src" / "loose"
        big = self.root / "src" / "formats" / "Big male"
        first = self.run_import(loose, big)
        self.assertEqual(first["fixable"], 1)
        again = self.run_import(loose, big, unclear="f")
        self.assertEqual((again["fixable"], again["problems"]), (1, first["problems"]))
        self.assertEqual([short(a["from"]) for a in again["added"]], ["Mystery/jbib_001_u.ydd"])
        self.assertEqual(again["added"][0]["key"].split(":")[0], "f")
        self.assertNotIn(again["added"][0]["key"], [a["key"] for a in first["added"]])

    def test_copies_and_missing_source(self):
        shirt = self.root / "src" / "loose" / "Cool Shirt Male"
        shutil.copytree(shirt, shirt.with_name("Cool Shirt Male copy"))
        report = self.run_import(shirt, shirt.with_name("Cool Shirt Male copy"))
        self.assertEqual(len(report["added"]), 1)
        self.assertIn("same model and colours as", [s["reason"] for s in report["skipped"] if s["from"].endswith(".ydd")][0])
        self.assertIn("error: not found", self.run_import(self.root / "nothing", code=3).stdout)

    def test_a_folder_with_other_files_is_left_alone(self):
        self.into.mkdir(parents=True)
        (self.into / "holiday.txt").write_text("keep me")
        out = self.run_import(self.root / "src" / "loose" / "Cool Shirt Male", code=3).stdout
        self.assertIn("error: ", out)
        self.assertEqual((self.into / "holiday.txt").read_text(), "keep me")

    def test_every_format(self):
        formats = self.root / "src" / "formats"
        before = tree(formats)
        report = self.run_import(formats)
        self.assertEqual(tree(formats), before)
        name = lambda f: f.replace("\\", "/").removeprefix("formats/")
        added = {name(a["from"]): a for a in report["added"]}
        self.assertEqual(sorted(added), sorted([
            "Zipped male.zip/Shirt/jbib_030_u.ydd", "Rar male.rar/Shirt/jbib_031_u.ydd", "Seven male.7z/Shirt/jbib_032_u.ydd",
            "Nested male.zip/inner/more.7z/deep.rar/jbib_033_u.ydd", "Escape male.zip/escape/jbib_035_u.ydd",
            "Package.oiv/update/x64/dlcpacks/test/dlc.rpf/x64/models/clothes.rpf/mp_m_freemode_01/mp_m_freemode_01^jbib_037_u.ydd",
            "Exported male/jbib_038_u.ydd.xml", "Enhanced male/jbib_040_u.ydd", "Big male/jbib_043_u.ydd"]))
        skipped = {name(s["from"]): s["reason"] for s in report["skipped"]}
        locked = "protected by a password: unpack it yourself and add the folder"
        for f, reason in {
            "Locked male.zip": locked, "Locked names male.rar": locked, "Damaged male.zip": "the archive is damaged",
            "Zipped male.zip/Shirt/readme.txt": "not a clothing file", "Broken male/jbib_042_u.ydd": "not a GTA model or texture file, or a damaged one",
            "Escrow male/jbib_041_u.ydd": "locked by FiveM escrow: only its seller can unlock it",
            "Exported male/jbib_diff_039_a_uni.ytd.xml": "could not be converted (its picture diff.dds is missing)",
        }.items():
            self.assertEqual(skipped.get(f), reason, f)
        self.assertEqual({name(c["from"]): c["done"] for c in report["changed"]}, {
            "Exported male/jbib_038_u.ydd.xml": "XML export converted", "Exported male/jbib_diff_038_a_uni.ytd.xml": "XML export converted",
            "Enhanced male/jbib_040_u.ydd": "GTA V Enhanced file converted", "Enhanced male/jbib_diff_040_a_uni.ytd": "GTA V Enhanced file converted"})
        big = added["Big male/jbib_043_u.ydd"]["key"]
        self.assertEqual(report["fixable"], 1, report["problems"])
        self.assertIn("no mipmaps", next(p["reason"] for p in report["problems"] if p["key"] == big))
        self.assertEqual([f for f in self.root.rglob("escape") if self.into not in f.parents], [])
        for f in sorted((self.into / "stream").glob("*.y[dt]d")):
            head = f.read_bytes()[:8]
            self.assertEqual((head[:4], int.from_bytes(head[4:], "little")), (b"RSC7", 165 if f.suffix == ".ydd" else 13), f.name)
        pieces = self.pieces("formats")
        colour = lambda f: pieces[added[f]["key"]]["colours"][0]["name"]
        for f, c in {"Rar male.rar/Shirt/jbib_031_u.ydd": "blue", "Seven male.7z/Shirt/jbib_032_u.ydd": "green",
                     "Exported male/jbib_038_u.ydd.xml": "purple", "Enhanced male/jbib_040_u.ydd": "pink"}.items():
            self.assertEqual(colour(f), c, f)

    def test_how_mods_are_shipped(self):
        report = self.run_import(self.root / "src" / "mods")
        name = lambda f: f.replace("\\", "/").removeprefix("mods/")
        added = {name(a["from"]): a["key"] for a in report["added"]}
        rpf = [f for f in added if f.startswith("Addon pack.zip/dlcpacks/rpfmod/dlc.rpf")]
        addon = [f for f in added if f.startswith("Jacket male replace and addon.zip/Addon/")]
        self.assertEqual((len(rpf), len(addon)), (1, 1), added)
        oiv = "Package and FiveM.zip/Install.oiv/x64v.rpf/models/cdimages/streamedpeds_mp.rpf/mp_m_freemode_01/mp_m_freemode_01^jbib_000_u.ydd"
        fivem = "Package and FiveM.zip/FiveM/mp_m_freemode_01^jbib_000_u.ydd"
        loose = {"Shirt for MP Male.zip/Shirt/FiveM/stream/mp_m_freemode_01_mp_m_assault^jbib_000_u.ydd", "Only story for MP Male.zip/SP/jbib_000_u.ydd",
                 "Colours for MP Male.zip/Black/jbib_000_u.ydd", "Apart for MP Male.zip/Model/jbib_000_u.ydd", "Everyone.zip/mp_m_freemode_01/jbib_000_u.ydd", fivem}
        self.assertEqual(set(added) - set(rpf) - set(addon), loose)
        self.assertEqual({name(f) for f in report["asNew"]}, loose)
        self.assertTrue(all(k.startswith("m:added_m") for k in added.values()), added)
        skipped = {name(s["from"]): s["reason"] for s in report["skipped"]}
        for f, reason in {
            "Shirt for MP Male.zip/Shirt/SP/jbib_000_u.ydd": "singleplayer version: the other version of it is used",
            "Everyone.zip/player_one/jbib_000_u.ydd": "singleplayer character version", "Everyone.zip/FiveM/player_zero^jbib_001_u.ydd": "singleplayer character version",
            "Everyone.zip/s_m_y_cop_01/uppr_000_r.ydd": "made for another character (s_m_y_cop_01)",
            "Retexture for MP Male.zip/berd_diff_000_a_uni.ytd": "only a texture for a game piece: it does not bring its own model",
        }.items():
            self.assertEqual(skipped.get(f), reason, f)
        same = lambda f: skipped.get(f, "").split(" as ")[0]
        for f in ("Jacket male replace and addon.zip/Replace/jbib_000_u.ydd", "Colours for MP Male.zip/Same red/jbib_000_u.ydd", oiv):
            self.assertEqual(same(f), "same model and colours", f)
        self.assertEqual([(name(c["from"]), c["done"].split(":")[-1]) for c in report["changed"]], [("Colours for MP Male.zip/Red/jbib_000_u.ydd", " its 1 colour went into that piece")])
        pieces = self.pieces("mods")
        colours = lambda f: sorted(c["name"] for c in pieces[added[f]]["colours"])
        self.assertEqual(colours("Colours for MP Male.zip/Black/jbib_000_u.ydd"), ["black", "red"])
        self.assertEqual(colours("Apart for MP Male.zip/Model/jbib_000_u.ydd"), ["white", "yellow"])
        again = self.run_import(self.root / "src" / "mods")
        self.assertEqual(again["added"], [])

    def waiting(self):
        return read_json(self.pending / "waiting.json")

    def ask(self, *sources, **more):
        self.pending = self.root / "project" / "added_waiting"
        return self.run_import(*sources, duplicates="ask", variants="ask", pending=str(self.pending), **more)

    def answer(self, what):
        rows = self.waiting()
        answers = {r["key"]: what[r["kind"]] for r in rows}
        report = self.run_import(pending=str(self.pending), answers=answers)
        self.assertFalse(self.pending.exists())
        return rows, report

    def test_colour_versions_wait_and_merge(self):
        mod = self.root / "src" / "mods" / "Colours for MP Male.zip"
        first = self.ask(mod)
        self.assertEqual((len(first["added"]), first["waiting"]), (1, 1))
        row, = self.waiting()
        key = first["added"][0]["key"]
        self.assertEqual((row["kind"], row["into"], row["textures"], row["intoTextures"]), ("variant", key, 1, 1))
        self.assertEqual(([c["name"] for c in row["colours"]], [c["name"] for c in row["intoColours"]]), (["red"], ["black"]))
        self.assertIn("error: pieces from the last time still wait", self.run_import(mod, code=3, duplicates="ask", variants="ask", pending=str(self.pending)).stdout)
        _, report = self.answer({"variant": "merge"})
        self.assertEqual(report["added"], [])
        self.assertEqual([m["key"] for m in report["merged"]], [key])
        self.assertEqual(report["merged"][0]["oldFingerprint"], first["added"][0]["fingerprint"])
        piece = self.pieces("merged")[key]
        self.assertEqual([c["name"] for c in piece["colours"]], ["black", "red"])
        self.assertEqual(piece["fingerprint"], report["merged"][0]["fingerprint"])

    def test_colour_versions_kept_separate(self):
        first = self.ask(self.root / "src" / "mods" / "Colours for MP Male.zip")
        _, report = self.answer({"variant": "separate"})
        pieces = self.pieces("separate")
        self.assertEqual(len(pieces), 2)
        self.assertEqual([c["name"] for c in pieces[first["added"][0]["key"]]["colours"]], ["black"])
        self.assertEqual([c["name"] for c in pieces[report["added"][0]["key"]]["colours"]], ["red"])

    def test_the_same_piece_again_asks(self):
        shirt = self.root / "src" / "loose" / "Cool Shirt Male"
        key = self.ask(shirt)["added"][0]["key"]
        again = self.ask(shirt)
        self.assertEqual((again["added"], again["waiting"]), ([], 1))
        rows, report = self.answer({"same": "skip"})
        self.assertEqual([(r["kind"], r["into"], r["textures"]) for r in rows], [("same", key, 2)])
        self.assertEqual((report["added"], len(self.pieces("skipped"))), ([], 1))
        self.ask(shirt)
        _, report = self.answer({"same": "add"})
        self.assertEqual(len(report["added"]), 1)
        self.assertEqual(len(self.pieces("twice")), 2)

    def test_a_later_mod_merges_into_an_older_piece(self):
        for prop, folder in ((False, "Cool Shirt Male"), (True, "Hat replace")):
            src, new = self.root / "src" / "loose" / folder, self.root / f"{folder} new male"
            shutil.copytree(src, new)
            for f in new.glob("*_a*.ytd"):
                shutil.copy(next((self.root / "src" / "loose" / "Dress female").glob("*.ytd")), f)
            for f in new.glob("*_b*.ytd"):
                f.unlink()
            key = self.run_import(src)["added"][0]["key"]
            others = {k: p["fingerprint"] for k, p in self.pieces("before").items() if k != key}
            first = self.ask(new)
            self.assertEqual((first["added"], first["waiting"]), ([], 1), folder)
            self.answer({"variant": "merge"})
            pieces = self.pieces("after")
            self.assertEqual(pieces[key]["textures"], 2 if prop else 3, folder)
            self.assertEqual({k: p["fingerprint"] for k, p in pieces.items() if k != key}, others)

    def test_the_switches_without_asking(self):
        mod = self.root / "src" / "mods" / "Colours for MP Male.zip"
        separate = self.run_import(mod, variants="separate")
        self.assertEqual(len(separate["added"]), 2)
        twice = self.run_import(mod, variants="separate", duplicates="add")
        self.assertEqual(len(twice["added"]), 2)
        self.assertEqual(len(self.pieces("four")), 4)
        pack = self.root / "src" / "testpack"
        self.assertEqual(len(self.run_import(pack)["added"]), 13)
        self.assertEqual(len(self.run_import(pack, duplicates="add")["added"]), 13)

    def test_a_piece_of_another_pack_is_known(self):
        shirt = self.root / "src" / "loose" / "Cool Shirt Male"
        mark = self.run_import(shirt)["added"][0]["fingerprint"]
        shutil.rmtree(self.into)
        report = self.ask(shirt, known={mark: "m:otherpack:11:4"})
        self.assertEqual((report["added"], [(r["kind"], r["into"]) for r in self.waiting()]), ([], [("same", "m:otherpack:11:4")]))

    def test_the_gender_answer_does_not_add_the_rest_again(self):
        loose = self.root / "src" / "loose"
        self.run_import(loose, duplicates="add")
        again = self.run_import(loose, unclear="f", duplicates="add")
        self.assertEqual([short(a["from"]) for a in again["added"]], ["Mystery/jbib_001_u.ydd"])

    def test_single_archive_and_enhanced_shape(self):
        formats = self.root / "src" / "formats"
        report = self.run_import(formats / "Rar male.rar")
        self.assertEqual(len(report["added"]), 1)
        self.assertEqual(report["skipped"], [])
        again = self.run_import(formats / "Rar male.rar", formats / "Enhanced male")
        self.assertEqual([s["reason"] for s in again["skipped"]], [f"already added as {report['added'][0]['key']}"])
        facts = lambda f: json_lines(run_engine("facts", f))[0]
        model = next((self.into / "stream").glob(f"*^jbib_{again['added'][0]['key'].split(':')[-1]:0>3}_u.ydd"))
        made, plain = facts(model), facts(next((self.into / "stream").glob("*^jbib_000_u.ydd")))
        self.assertEqual(made["triangles"], plain["triangles"])
        self.assertGreater(made["area"], plain["area"])

    def test_a_pack_with_an_enhanced_file_is_flagged(self):
        pack = self.root / "src" / "testpack"
        model = pack / "stream" / "mp_m_freemode_01_testpack_m^jbib_001_u.ydd"
        shutil.copy(self.root / "src" / "formats" / "Enhanced male" / "jbib_040_u.ydd", model)
        r = run_engine("optimise", write_json(self.root / "optimise.json", {"packs": [str(pack)], "out": str(self.root / "analysed"), "analyse": True}))
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        mine = [f["reason"] for f in read_json(self.root / "analysed" / "flags.json") if f["key"].endswith(model.name)]
        self.assertEqual(len(mine), 1, mine)
        self.assertIn("GTA V Enhanced", mine[0])

    def test_a_stopped_import_is_cleaned_up(self):
        left = self.into.parent / "_import-99999999"
        left.mkdir(parents=True)
        (left / "half.ydd").write_bytes(b"x")
        self.run_import(self.root / "src" / "loose" / "Cool Shirt Male")
        self.assertFalse(left.exists())

    def test_damaged_files(self):
        bad = self.root / "bad male"
        bad.mkdir()
        (bad / "dlc.rpf").write_bytes(b"not an archive at all")
        (bad / "mp_m_freemode_01_x.ymt").write_bytes(b"nonsense")
        report = self.run_import(bad)
        self.assertEqual(report["added"], [])
        self.assertEqual(len(report["skipped"]), 2, report)


if __name__ == "__main__":
    main()

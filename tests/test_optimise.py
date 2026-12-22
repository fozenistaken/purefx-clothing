import ctypes
import hashlib
import os
import re
import shutil
import stat
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import fixtures, main, read_json, run_engine, write_json
from test_classify import classify, second_pack, tree

PART = 60000 / 1073741824
COPIED = {"checkFiles": False, "fixParts": False, "fixMipmaps": False, "fixWeights": False}


def streamed(*folders):
    return {f.name: hashlib.sha1(f.read_bytes()).hexdigest() for d in folders for f in d.rglob("*") if f.is_file() and f.parent.name == "stream"}


def resources(folder):
    return sorted(d for d in folder.iterdir() if (d / "fxmanifest.lua").exists())


def junction(link, target):
    link.parent.mkdir(parents=True, exist_ok=True)
    subprocess.run(["cmd", "/c", "mklink", "/J", str(link), str(target)], check=True, capture_output=True)


class OptimiseTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="purefx-optimise-")
        self.root = Path(self.tmp.name)
        self.src = fixtures(self.root / "src")
        self.a = self.src / "testpack"
        self.b = second_pack(self.a, self.src / "otherpack")

    def tearDown(self):
        for f in self.root.rglob("*"):
            if f.is_file() and not f.stat().st_mode & stat.S_IWRITE:
                f.chmod(stat.S_IWRITE)
        self.tmp.cleanup()

    def optimise(self, packs, name="out", code=0, **more):
        out = self.root / name
        r = run_engine("optimise", write_json(self.root / "optimise.json", {"packs": [str(p) for p in packs], "out": str(out), "outName": "all", "gameBuild": 3570, **COPIED, **more}))
        self.assertEqual(r.returncode, code, r.stdout[-2000:] + r.stderr[-2000:])
        return r.stdout if code else out

    def reasons(self, out):
        return [f["reason"] for f in read_json(out / "flags.json")]

    def pieces(self, folders, name):
        _, found = classify(self, self.root, folders, name=name)
        return {p["key"]: p["fingerprint"] for g in "mf" for p in found[g]["pieces"]}

    def test_a_new_run_keeps_nothing_of_the_last_one(self):
        for combine in (True, False):
            with self.subTest(combine=combine):
                packs = [shutil.copytree(p, self.root / f"in{combine}" / p.name) for p in (self.a, self.b)]
                job = {"combine": combine, "partGB": PART}
                out = self.optimise(packs, f"again{combine}", **job)
                self.assertGreater(len(resources(out)), 2)
                for f in packs[0].rglob("*jbib_diff*.ytd"):
                    f.write_bytes(f.read_bytes() + b"\0\0")
                next(packs[0].rglob("*accs_002*.ydd")).unlink()
                self.optimise(packs[:1], f"again{combine}", **job)
                clean = self.optimise(packs[:1], f"clean{combine}", **job)
                listed = [Path(x) for x in (out / "resources.txt").read_text(encoding="utf8").splitlines()]
                self.assertEqual(streamed(*listed), streamed(clean))
                if combine:
                    self.assertEqual(streamed(out), streamed(clean))

    def test_a_split_pack_goes_back_in_whole(self):
        first = self.optimise([self.a], "first", partGB=PART)
        packs = resources(first)
        self.assertGreater(len(packs), 1)
        whole = {re.sub(r"_all_", "_", n): h for n, h in streamed(first).items()}
        for combine in (True, False):
            out = self.optimise(packs, f"second{combine}", combine=combine)
            self.assertEqual({re.sub(r"_all_", "_", n): h for n, h in streamed(out).items()}, whole)
            self.assertEqual([r for r in self.reasons(out) if "missing" in r or "no model" in r or "no texture" in r], [])
        out = self.optimise(packs, "third", combine=False, partGB=PART)
        self.assertEqual(streamed(out), streamed(first))
        self.assertEqual(sorted(p.name for p in resources(out)), sorted(p.name for p in packs))

    def test_merging_into_a_split_pack_keeps_its_parts(self):
        base = resources(self.optimise([self.a], "first", partGB=PART))
        job = write_json(self.root / "merge.json", {"base": [str(p) for p in base], "add": [str(self.src / "creaturepack")], "out": str(self.root / "merge")})
        for step in ("plan", "apply"):
            r = run_engine("merge", step, job)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        start = [Path(x) for x in (self.root / "merge" / "merged" / "packs.txt").read_text(encoding="utf8").splitlines()]
        self.assertEqual([p.name for p in start][:len(base)], [p.name for p in base])
        before = self.pieces(base, "before")
        after = self.pieces(start, "after")
        self.assertEqual({k: after.get(k) for k in before}, before)
        self.assertEqual(len(after), len(before) + 5)

    def test_the_result_never_goes_over_a_pack(self):
        inside = shutil.copytree(self.a, self.root / "out" / "all")
        part = shutil.copytree(self.b, self.root / "parts" / "all_part2")
        linked = self.root / "linked" / "all"
        junction(linked, self.a)
        named = shutil.copytree(self.a, self.root / "more" / "testpack")
        around = shutil.copytree(self.a, self.root / "around" / "all" / "deep" / "testpack")
        before = tree(self.root)
        for packs, name, more in (([inside], "out", {}), ([part], "parts", {}), ([self.a], "linked", {}), ([around], "around", {}), ([self.a], "src", {"combine": False}),
                                  ([self.a], "other", {"outName": ".."}), ([self.a], "other", {"outName": "../src"}), ([self.a, named], "other", {"combine": False})):
            with self.subTest(name=name, **more):
                self.assertRegex(self.optimise(packs, name, 3, **more), "error: ")
        after = tree(self.root)
        self.assertEqual({k: after.get(k) for k in before}, before)

    def test_links_in_an_old_result_are_not_followed(self):
        out = self.optimise([self.a], partGB=PART)
        keep = self.root / "keep"
        shutil.copytree(self.b, keep)
        before = tree(keep)
        junction(out / "all" / "stream" / "linked", keep)
        shutil.rmtree(out / "all_part2")
        junction(out / "all_part2", keep)
        self.optimise([self.b])
        self.assertEqual(tree(keep), before)
        self.assertEqual(resources(out), [out / "all"])

    def test_read_only_packs(self):
        def locked(folder):
            return [f for f in folder.rglob("*") if f.is_file() and not f.stat().st_mode & stat.S_IWRITE]

        files = [f for f in self.a.rglob("*") if f.is_file()]
        for f in files:
            f.chmod(stat.S_IREAD)
        before = tree(self.a)
        for name, more in (("one", {}), ("one", {"maxTexture": 8}), ("two", {"combine": False}), ("two", {"combine": False, "maxTexture": 8})):
            out = self.optimise([self.a], name, textureCompression="small", fixMipmaps=True, **more)
            self.assertEqual(locked(out), [])

        library = write_json(self.root / "library.json", {"version": 1, "pieces": {}})
        job = write_json(self.root / "apply.json", {"library": library, "packs": [str(self.a)], "out": str(self.root / "applied"), "link": True})
        for _ in range(2):
            r = run_engine("apply", job)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            self.assertEqual(locked(self.root / "applied"), [])
        self.assertEqual(len(locked(self.a)), len(files))

        for f in files:
            f.chmod(stat.S_IWRITE)
        kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
        shutil.rmtree(self.root / "applied" / "testpack")
        for f in files:
            to = self.root / "applied" / "testpack" / f.relative_to(self.a)
            to.parent.mkdir(parents=True, exist_ok=True)
            self.assertTrue(kernel32.CreateHardLinkW(str(to), str(f), None))
            f.chmod(stat.S_IREAD)
        r = run_engine("apply", job)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertEqual((len(locked(self.a)), locked(self.root / "applied"), tree(self.a)), (len(files), [], before))
        self.assertEqual({os.stat(f).st_nlink for f in files}, {1})

    def test_the_same_pack_twice_shifts_nothing(self):
        twice = shutil.copytree(self.a, self.src / "testpack_copy")
        for f in twice.glob("*.meta"):
            f.write_text(f.read_text(encoding="utf8").replace("<dlcName>testpack_m", "<dlcName>TESTPACK_m"), encoding="utf8")
        layout = str(self.root / "layout.json")
        out = self.optimise([self.a, twice, self.b], "twice", layout=layout)
        once = self.optimise([self.a, self.b], "once", layout=layout)
        self.assertEqual(streamed(out), streamed(once))
        self.assertEqual(sum("the second copy is left out" in r for r in self.reasons(out)), 2)
        self.assertEqual([r for r in self.reasons(out) if "combining check" in r], [])
        self.assertEqual(self.pieces([out / "all"], "twice_"), self.pieces([once / "all"], "once_"))
        places = lambda o: {i.split("#")[1]: (p["collection"], p["index"]) for i, p in read_json(o / "layout.json")["pieces"].items() if "other_" in i}
        self.assertEqual(places(out), places(once))

    def test_unreadable_data_files_cost_only_themselves(self):
        good = '<CAlternateVariations><peds><Item><name>mp_m_freemode_01</name><switches><Item><dlcNameHash>testpack_m</dlcNameHash><component value="11" /><index value="1" /></Item>{}</switches></Item></peds></CAlternateVariations>'
        files = {"alt_bad.meta": ("ALTERNATE_VARIATIONS_FILE", "<CAlternateVariations><peds><Item></CAlternateVariations>"), "alt_good.meta": ("ALTERNATE_VARIATIONS_FILE", good.format("")),
                 "alt_part.meta": ("ALTERNATE_VARIATIONS_FILE", good.format("<Item><dlcNameHash>testpack_m</dlcNameHash></Item>")), "fp_bad.meta": ("PED_FIRST_PERSON_ALTERNATE_DATA", "<a><b></a>")}
        manifest = self.a / "fxmanifest.lua"
        lines = []
        for name, (kind, text) in files.items():
            (self.a / name).write_text(text, encoding="utf8")
            lines.append(f"data_file '{kind}' '{name}'\n")
        manifest.write_text(manifest.read_text(encoding="utf8") + "\n" + "".join(lines), encoding="utf8")
        out = self.optimise([self.b, self.a])
        flags = [(f["key"], f["reason"]) for f in read_json(out / "flags.json")]
        for name in ("alt_bad.meta", "fp_bad.meta"):
            self.assertTrue(any(k == "testpack" and r.startswith(name + ": not readable") for k, r in flags), flags)
        self.assertTrue(any(k == "testpack" and "names no component" in r for k, r in flags), flags)
        kept = sorted((out / "all").glob("alternates_*.meta"))
        self.assertEqual(len(kept), 2)
        self.assertIn('<index value="6"', kept[0].read_text(encoding="utf8"))

        job = write_json(self.root / "merge.json", {"base": [str(self.src / "creaturepack")], "add": [str(self.a)], "out": str(self.root / "merge")})
        for step in ("plan", "apply"):
            r = run_engine("merge", step, job)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)


if __name__ == "__main__":
    main()

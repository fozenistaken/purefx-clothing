import ctypes
import json
import os
import re
import subprocess
import sys
import tempfile
import time
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import engine_exe, fixtures, main, run_engine, write_json
from test_classify import classify, second_pack


def tree(folder, skip=("progress.json",)):
    return {str(f.relative_to(folder)): f.read_bytes() for f in sorted(folder.rglob("*")) if f.is_file() and f.name not in skip}


def flags(raw):
    return sorted((x["key"], x["reason"]) for x in json.loads(raw))


def cpu_seconds(p):
    created, ended, kernel, user = (ctypes.c_ulonglong() for _ in range(4))
    ctypes.windll.kernel32.GetProcessTimes(int(p._handle), ctypes.byref(created), ctypes.byref(ended), ctypes.byref(kernel), ctypes.byref(user))
    return (kernel.value + user.value) / 1e7


def start(args, env):
    return subprocess.Popen([str(engine_exe()), *map(str, args)], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, encoding="utf8", env=env)


def until_paused(p):
    for line in p.stdout:
        if line.strip() == "paused":
            return True
    return False


class Resume(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="purefx-resume-")
        self.root = Path(self.tmp.name)
        self.a = fixtures(self.root / "src") / "testpack"
        self.b = second_pack(self.a, self.root / "src" / "otherpack")
        self.pause = self.root / "pause"
        self.env = {**os.environ, "ARMFIT_PAUSE": str(self.pause)}

    def tearDown(self):
        self.tmp.cleanup()

    def optimise_job(self, name):
        return write_json(self.root / f"{name}.json", {
            "packs": [str(self.a), str(self.b)], "out": str(self.root / name), "outName": "all", "combine": True, "checkFiles": True,
            "fixParts": True, "fixMipmaps": True, "fixWeights": False, "textureCompression": "small", "partGB": 0.0002, "gameBuild": 3570})

    def killed_at_every_pause(self, args, kills=400):
        self.pause.touch()
        runs = 0
        while True:
            if runs == kills:
                self.pause.unlink()
            p = start(args, self.env)
            if not until_paused(p):
                p.stdout.close()
                self.assertEqual(p.wait(), 0)
                return runs
            p.kill(); p.wait(); p.stdout.close()
            runs += 1
            self.assertLess(runs, 400)

    def same_output(self, whole, cut):
        a, b = tree(whole), tree(cut)
        self.assertEqual(sorted(a), sorted(b))
        for name in a:
            if name.endswith("flags.json") or name.endswith("flags_input.json"):
                self.assertEqual(flags(a[name]), flags(b[name]), name)
            else:
                self.assertEqual(a[name].replace(str(whole).encode(), b""), b[name].replace(str(cut).encode(), b""), name)

    def test_optimise_killed_after_each_item_ends_the_same(self):
        r = run_engine("optimise", self.optimise_job("whole"))
        self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
        self.assertIn("textures:", r.stdout)
        runs = self.killed_at_every_pause(["optimise", self.optimise_job("cut")])
        self.assertGreater(runs, 3)
        self.same_output(self.root / "whole", self.root / "cut")
        self.assertFalse((self.root / "cut" / "_resume").exists())

    def test_optimise_percent_only_goes_up(self):
        r = run_engine("optimise", self.optimise_job("whole"))
        self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
        shown = [int(re.search(r" (\d+)%", x).group(1)) for x in r.stdout.splitlines() if x.startswith("progress:")]
        self.assertGreater(len(shown), 3)
        self.assertEqual(shown, sorted(shown), shown)

    def test_a_changed_pack_starts_the_optimise_again(self):
        job = self.optimise_job("cut")
        self.pause.touch()
        p = start(["optimise", job], self.env)
        self.assertTrue(until_paused(p))
        p.kill(); p.wait(); p.stdout.close()
        self.pause.unlink()
        f = next(self.a.rglob("*.ytd"))
        f.write_bytes(f.read_bytes() + b"\0")
        r = run_engine("optimise", job)
        self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
        r = run_engine("optimise", self.optimise_job("whole"))
        self.assertEqual(r.returncode, 0)
        self.same_output(self.root / "whole", self.root / "cut")

    def stop_early(self, args):
        self.pause.touch()
        p = start(args, self.env)
        self.assertTrue(until_paused(p))
        p.kill(); p.wait(); p.stdout.close()
        self.pause.unlink()

    def finished(self, *args):
        r = run_engine(*args)
        self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])

    def test_an_optimise_stopped_early_keeps_nothing_of_the_last_result(self):
        self.finished("optimise", self.optimise_job("cut"))
        for f in self.a.rglob("*_diff_*.ytd"):
            f.write_bytes(f.read_bytes() + b"\0")
        next(self.a.rglob("*accs_002*.ydd")).unlink()
        self.stop_early(["optimise", self.optimise_job("cut")])
        self.finished("optimise", self.optimise_job("cut"))
        self.finished("optimise", self.optimise_job("whole"))
        self.same_output(self.root / "whole", self.root / "cut")

    def test_an_apply_stopped_early_keeps_nothing_of_the_last_result(self):
        _, found = classify(self, self.root, [self.a, self.b], name="cls")
        coat = next(p for p in found["m"]["pieces"] if ":11:" in p["key"])
        edits = {coat["fingerprint"]: {"key": coat["key"], "copies": {}, "slot": 8}}
        moved, none = (write_json(self.root / f"{name}.json", {"version": 1, "pieces": pieces}) for name, pieces in (("moved", edits), ("none", {})))
        job = lambda name, lib: write_json(self.root / f"apply_{name}.json", {"library": lib, "packs": [str(self.b), str(self.a)], "out": str(self.root / name)})
        self.finished("apply", job("cut", moved))
        self.stop_early(["apply", job("cut", none)])
        self.finished("apply", job("cut", none))
        self.finished("apply", job("whole", none))
        self.same_output(self.root / "whole", self.root / "cut")

    def test_a_first_apply_stopped_at_its_first_write_starts_again(self):
        library = write_json(self.root / "library.json", {"version": 1, "pieces": {}})
        out = self.root / "cut"
        out.mkdir()
        (out / "progress.json.tmp.1.1.tmp").write_text("{", encoding="utf8")
        self.finished("apply", write_json(self.root / "apply.json", {"library": library, "packs": [str(self.a)], "out": str(out)}))
        self.assertEqual(list(out.glob("*.tmp")), [])

    def test_classify_reuses_finished_pieces(self):
        _, first = classify(self, self.root, [self.a, self.b], name="cls")
        cache = self.root / "project" / "cls" / "_classify" / "pieces_m.jsonl"
        self.assertTrue(cache.exists())
        _, again = classify(self, self.root, [self.a, self.b], name="cls")
        self.assertEqual(again, first)
        f = next(self.a.rglob("*.ytd"))
        f.write_bytes(f.read_bytes() + b"\0")
        _, changed = classify(self, self.root, [self.a, self.b], name="cls")
        _, fresh = classify(self, self.root, [self.a, self.b], name="fresh")
        self.assertEqual(changed, fresh)
        lines = [json.loads(x) for x in cache.read_text(encoding="utf8").splitlines()]
        lines[0]["tags"] = ["from-the-cache"]
        cache.write_text("".join(json.dumps(x) + "\n" for x in lines), encoding="utf8")
        _, cached = classify(self, self.root, [self.a, self.b], name="cls")
        self.assertEqual(sum(p["tags"] == ["from-the-cache"] for p in cached["m"]["pieces"]), 1)

    def test_apply_continues_its_pack_copies(self):
        library = write_json(self.root / "library.json", {"version": 1, "pieces": {}})
        job = lambda name: write_json(self.root / f"apply_{name}.json", {"library": library, "packs": [str(self.a), str(self.b)], "out": str(self.root / name),
                                                                          "match": [write_json(self.root / "match_m.json", {})]})
        r = run_engine("apply", job("whole"))
        self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
        self.pause.touch()
        p = start(["apply", job("cut")], self.env)
        self.assertTrue(until_paused(p))
        p.kill(); p.wait(); p.stdout.close()
        self.pause.unlink()
        first = self.root / "cut" / "testpack"
        born = {f: f.stat().st_birthtime_ns for f in first.rglob("*") if f.is_file()}
        self.assertTrue(born)
        r = run_engine("apply", job("cut"))
        self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
        self.assertEqual({f: f.stat().st_birthtime_ns for f in born if not f.name.endswith(".ymt")}, {f: t for f, t in born.items() if not f.name.endswith(".ymt")})
        self.same_output(self.root / "whole", self.root / "cut")

    def test_pause_stops_the_work_and_continue_finishes_it(self):
        self.pause.touch()
        p = start(["optimise", self.optimise_job("paused")], self.env)
        self.assertTrue(until_paused(p))
        time.sleep(1)
        progress = (self.root / "paused" / "progress.json").read_bytes()
        used = cpu_seconds(p)
        time.sleep(3)
        self.assertLess(cpu_seconds(p) - used, 0.1)
        self.assertEqual((self.root / "paused" / "progress.json").read_bytes(), progress)
        self.pause.unlink()
        rest = p.stdout.read()
        p.stdout.close()
        self.assertEqual(p.wait(), 0)
        self.assertIn("resumed", rest.splitlines())
        r = run_engine("optimise", self.optimise_job("whole"))
        self.assertEqual(r.returncode, 0)
        self.same_output(self.root / "whole", self.root / "paused")


if __name__ == "__main__":
    main()

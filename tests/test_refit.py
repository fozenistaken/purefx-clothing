import ctypes
import hashlib
import math
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import time
import unittest
from ctypes import wintypes
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import engine_exe, local_config, main, read_json, run_engine, write_json

HELP = ("local test: needs tests/fit.local.json with gta, gameBuild, pack (with tops of the men's body), poses, posesCalm, posesF, "
        "forced, tops (men's top keys, at least one that needs a shirt and one that does not), topsF (optional)")
PED = {"m": "mp_m_freemode_01", "f": "mp_f_freemode_01"}


def digest(path):
    return hashlib.md5(path.read_bytes()).hexdigest()


def points(mesh):
    b = mesh.read_bytes()
    return list(struct.iter_unpack("<3f", b[8:8 + 12 * struct.unpack_from("<I", b)[0]]))


def files(folder, pattern="*"):
    return {str(f.relative_to(folder)): f for f in sorted(folder.rglob(pattern)) if f.is_file()}


def name(key):
    return key.replace(":", "_")


class Process32(ctypes.Structure):
    _fields_ = [("size", wintypes.DWORD), ("usage", wintypes.DWORD), ("id", wintypes.DWORD), ("heap", ctypes.c_size_t), ("module", wintypes.DWORD),
                ("threads", wintypes.DWORD), ("parent", wintypes.DWORD), ("priority", wintypes.LONG), ("flags", wintypes.DWORD), ("exe", ctypes.c_char * 260)]


def crash_child(parent, code):
    """Ends the engine process `parent` started, once it runs (more than a few threads), with the exit code of a crash.
    False when there is none now."""
    k = ctypes.WinDLL("kernel32")
    k.CreateToolhelp32Snapshot.restype = k.OpenProcess.restype = wintypes.HANDLE
    snap, p = wintypes.HANDLE(k.CreateToolhelp32Snapshot(2, 0)), Process32(size=ctypes.sizeof(Process32))
    found = k.Process32First(snap, ctypes.byref(p))
    while found and not (p.parent == parent and p.exe == b"purefx-engine.exe" and p.threads > 4):
        found = k.Process32Next(snap, ctypes.byref(p))
    k.CloseHandle(snap)
    if not found:
        return False
    child = wintypes.HANDLE(k.OpenProcess(1, False, p.id))
    done = bool(k.TerminateProcess(child, code))
    k.CloseHandle(child)
    return done


class Fitted:
    """A few tops fitted once; every test changes its own copy of that fit and runs the engine on it again."""
    g = "m"
    styles = "tb"
    pack_tops = 0

    @classmethod
    def setUpClass(cls):
        cls.cfg = local_config("fit.local.json", "PUREFX_FIT_CONFIG", HELP)
        cls.tmp = Path(tempfile.mkdtemp(prefix="purefx-refit-"))
        cls.addClassCleanup(shutil.rmtree, cls.tmp, ignore_errors=True)
        cls.data = cls.tmp / "gamedata"
        r = run_engine("extract", write_json(cls.tmp / "extract.json", {
            "gta": cls.cfg["gta"], "packs": [cls.cfg["pack"]], "gameBuild": cls.cfg["gameBuild"], "genders": cls.g, "out": str(cls.data), "forced": cls.cfg["forced"]}))
        if r.returncode != 0:
            raise AssertionError(r.stdout[-2000:] + r.stderr[-2000:])
        cls.pack = cls.tmp / "pack"
        cls.pack.mkdir()
        (cls.data / "bundle" / "packs.txt").write_text(f"{cls.pack}\n", encoding="utf8")
        cls.keys = cls.cfg["tops"] if cls.g == "m" else cls.cfg.get("topsF", ["f:base:7", "f:base:3", "f:base:1"])
        models = sorted((f.stat().st_size, f.name, f) for f in Path(cls.cfg["pack"]).rglob(f"{PED[cls.g]}_*^jbib_*.ydd") if f.stat().st_size > 300_000)
        for _, _, f in models[:cls.pack_tops]:
            shutil.copy(f, cls.pack)
            coll, n = f.stem[len(PED[cls.g]) + 1:].split("^jbib_")
            cls.keys = cls.keys + [f"{cls.g}:{coll}:{int(n[:3])}"]
        cls.first = cls.tmp / "first"
        cls.setup_first()

    @classmethod
    def setup_first(cls):
        cls.run_fit(cls.first)

    @classmethod
    def job(cls, at, **more):
        poses = cls.cfg["poses" if cls.g == "m" else "posesF"]
        return write_json(at / "fit.json", {
            "gender": cls.g, "data": str(cls.data), "poses": poses, "posesCalm": cls.cfg["posesCalm"] if cls.g == "m" else None, "work": str(at / "work"), "out": str(at / "out"),
            "textures": str(cls.data / f"tex_{cls.g}"), "ymtTemplate": str(cls.data / f"tex_{cls.g}" / "template.ymt"), "keys": write_json(at / "keys.json", more.pop("keys", cls.keys)),
            "armCheck": "all", "layout": str(at / "layout.json"), "shaped": str(at / "shaped"), **more})

    @classmethod
    def run_fit(cls, at, *args, **more):
        r = run_engine("run", cls.job(at, **more), *args)
        if r.returncode != 0:
            raise AssertionError(r.stdout[-3000:] + r.stderr[-3000:])
        return r.stdout

    def setUp(self):
        self.at = self.tmp / self.id().rsplit(".", 1)[1]
        shutil.copytree(self.first, self.at)
        self.work, self.out = self.at / "work", self.at / "out"

    def tearDown(self):
        shutil.rmtree(self.at, ignore_errors=True)

    def match(self):
        return read_json(self.at / f"match_{self.g}.json")

    def shirts(self, at=None):
        return {n: digest(f) for n, f in files((at or self.at) / "work" / "fit", "*.bin").items()}

    def with_shirt(self):
        return next(k for k in self.keys if (self.work / "fit" / "t" / "shirt" / f"{name(k)}.bin").exists())

    def age_shirts(self, top):
        for st in self.styles:
            for stage in ("w1", "trim", "shirt"):
                f = self.work / "fit" / st / stage / f"{name(top)}.bin"
                f.write_bytes((self.work / "tops" / f"top_{name(top)}.bin").read_bytes())
                f.with_name(f.name + ".v").unlink(missing_ok=True)

    def flags(self):
        return read_json(self.out / "flags.json")

    def test_shirts_of_an_older_engine_are_made_again(self):
        top = self.with_shirt()
        made = self.shirts()
        self.age_shirts(top)
        self.run_fit(self.at)
        self.assertEqual(self.shirts(), made)

    def test_a_fit_without_notes_keeps_what_comes_out_the_same(self):
        for f in files(self.work, "*.v").values():
            if f.parent.name != "arms" and not f.name.startswith(("thin", "vthin")):
                f.unlink()
        before = {n: f.stat().st_mtime_ns for n, f in files(self.work).items() if n.endswith((".bin", ".seen", ".ydd"))}
        match = self.match()
        out = self.run_fit(self.at)
        self.assertEqual({n: f.stat().st_mtime_ns for n, f in files(self.work).items() if n.endswith((".bin", ".seen", ".ydd"))}, before)
        self.assertEqual(self.match(), match)
        self.assertNotIn("its model changed", out)

    def test_a_shaped_torso_outlives_every_run(self):
        shaped = self.at / "shaped"
        base = {"gta": self.cfg["gta"], "gameBuild": self.cfg["gameBuild"], "packs": []}
        edit = shaped / "edit.json"
        r = run_engine("shape", "mesh", write_json(self.at / "mesh.json", {**base, "key": f"{self.g}:base:3:15", "out": str(edit)}))
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)

        def save(top):
            r = run_engine("shape", "save", write_json(self.at / "save.json", {**base, "edit": str(edit), "top": top, "fit": str(self.out), "layout": str(self.at / "layout.json"),
                                                                               "out": str(shaped), "template": str(self.data / f"tex_{self.g}" / "template.ymt")}))
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)

        def rows():
            return {r["id"]: (r.get("coll"), r.get("index")) for r in read_json(shaped / f"shapes_{self.g}.json")["pieces"]}

        def model(at):
            return digest(next(self.out.glob(f"*/stream/{PED[self.g]}_{at[0]}^uppr_{at[1]:03d}_r.ydd")))

        one, two = f"{self.g}:x:11:1", f"{self.g}:x:11:2"
        save(one)
        at = rows()[f"{one}#1"]
        made = digest(shaped / "models" / f"{name(one)}_1.ydd")
        self.assertEqual(model(at), made)
        for args in ((), ("--only", self.keys[0]), ("--force", "--only", self.keys[1])):
            self.run_fit(self.at, *args)
            self.assertEqual((rows()[f"{one}#1"], model(at)), (at, made))
        shutil.copy(self.out / "layout.json", self.at / "layout.json")
        tops = self.match()["tops"]
        shutil.move(self.out, self.at / "hidden")
        save(two)
        self.assertEqual(rows()[f"{two}#1"], (None, None))
        self.run_fit(self.at)
        self.assertEqual((rows()[f"{one}#1"], model(at)), (at, made))
        self.assertEqual(model(rows()[f"{two}#1"]), digest(shaped / "models" / f"{name(two)}_1.ydd"))
        self.assertEqual(self.match()["tops"], tops)


class Men(Fitted, unittest.TestCase):
    pack_tops = 2

    @classmethod
    def setup_first(cls):
        p = subprocess.Popen([str(engine_exe()), "run", cls.job(cls.first)], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        cls.planned = {}
        while p.poll() is None:
            try:
                now = read_json(cls.first / "work" / "progress.json")
                cls.planned.setdefault(now["stage"], {s["step"]: s["total"] for s in now["steps"]})
            except (OSError, ValueError):
                pass
            time.sleep(0.05)
        if p.returncode != 0:
            raise AssertionError((cls.first / "work" / "run.log").read_text(encoding="utf8")[-3000:])

    def armed(self):
        return {k: c for k, c in read_json(self.work / "state.json")["Arms"].items() if c.startswith("thin")}

    def test_the_plan_counts_only_the_tops_that_go_on(self):
        shirts = len(list((self.work / "fit" / "t" / "shirt").glob("*.bin")))
        self.assertGreater(len(self.keys), shirts)
        plan = self.planned["torso"]
        self.assertEqual(plan["score"], 9 * shirts)
        self.assertEqual(plan["thinarm"], 2 * shirts + 5 * len(self.keys))
        self.assertEqual(plan["arm"], 8 * len(self.keys))

    def test_without_a_shirt_a_top_wears_its_own_arm(self):
        top = self.with_shirt()
        row = self.match()["tops"][top.split(":", 1)[1].replace("base", "").lower()]
        self.assertIn("ta", row)
        self.assertNotEqual(row["a"], row["ta"])

    def test_a_button_up_keeps_the_games_collar(self):
        template = self.work / "assets" / "jbib_012_s2.bin"
        collar = [int(x) for x in template.with_suffix(".collar").read_text().split()]
        game, fitted = points(template), points(self.work / "fit" / "b" / "trim" / f"{name(self.with_shirt())}.bin")
        self.assertLess(max(math.dist(game[i], fitted[i]) for i in collar), 0.001)

    def test_tucking_a_shirt_in_makes_it_again(self):
        top = self.with_shirt()
        before = self.shirts()
        self.run_fit(self.at, tuck=[top])
        changed = {n for n, h in self.shirts().items() if before[n] != h}
        self.assertIn(os.path.join("t", "trim", f"{name(top)}.bin"), changed)
        self.assertTrue(all(name(top) in n for n in changed), changed)
        self.run_fit(self.at)
        self.assertEqual(self.shirts(), before)

    def test_a_replaced_pack_model_is_read_again(self):
        a, b = self.keys[-2:]
        model = {k: next(self.pack.glob(f"{PED['m']}_{k.split(':')[1]}^jbib_{int(k.split(':')[2]):03d}_*.ydd")) for k in (a, b)}
        top = {k: self.work / "tops" / f"top_{name(k)}.bin" for k in (a, b)}
        kept, times = model[a].read_bytes(), {k: f.stat().st_mtime_ns for k, f in top.items()}
        self.addCleanup(model[a].write_bytes, kept)
        os.utime(model[a])
        self.run_fit(self.at)
        self.assertEqual({k: f.stat().st_mtime_ns for k, f in top.items()}, times)
        model[a].write_bytes(model[b].read_bytes())
        os.utime(model[a], (1_600_000_000, 1_600_000_000))
        self.run_fit(self.at)
        self.assertEqual(digest(top[a]), digest(top[b]))
        self.assertEqual(top[b].stat().st_mtime_ns, times[b])

    def test_a_replaced_pack_torso_is_compared_again(self):
        arms = self.data / "rock" / "male" / "base"
        torso = self.pack / f"{PED['m']}_{self.keys[-1].split(':')[1]}^uppr_000_r.ydd"
        self.addCleanup(torso.unlink)
        mine = {"customArms": [f"{self.keys[-1].split(':')[1]}:0"]}
        shutil.copy(next(arms.glob("uppr_004_r.ydd")), torso)
        self.run_fit(self.at, **mine)
        model = next((self.work / "arms").glob("cust_*.bin"))
        old = digest(model)
        self.assertNotIn(" arm: ", self.run_fit(self.at, **mine))
        shutil.copy(next(arms.glob("uppr_006_r.ydd")), torso)
        out = self.run_fit(self.at, **mine)
        self.assertNotEqual(digest(model), old)
        for k in self.armed():
            self.assertIn(f"{k} arm: ", out)

    def test_an_arm_that_could_not_be_scored_is_tried_again(self):
        top, pick = next(iter(self.armed().items()))
        arms = self.work / "arms"
        model = arms / f"{pick}_{name(top)}.bin"
        good = model.read_bytes()
        (arms / "known.json").unlink()
        model.write_bytes(good[:len(good) // 2])
        self.run_fit(self.at)
        self.assertNotEqual(read_json(self.work / "state.json")["Arms"].get(top), pick)
        self.assertIn(top, [f["key"] for f in self.flags() if "picked again" in f["reason"]])
        model.write_bytes(good)
        self.run_fit(self.at)
        self.assertEqual(read_json(self.work / "state.json")["Arms"][top], pick)
        self.assertFalse([f for f in self.flags() if "picked again" in f["reason"]])

    def test_a_partial_run_drops_only_tops_that_left_the_packs(self):
        gone = next(iter(self.armed()))
        only, *stay = [k for k in self.keys if k != gone]
        write_json(self.out / "flags.json", [*self.flags(), {"key": "*", "stage": "arms", "reason": "an old failure", "result": "note"}])
        ids = {k: k.split(":", 1)[1].replace("base", "").lower() for k in self.keys}
        self.assertIn(ids[gone], self.match()["tops"])
        self.run_fit(self.at, "--only", only, keys=[only, *stay])
        self.assertEqual(set(self.match()["tops"]), {ids[k] for k in [only, *stay]})
        flagged = {f["key"] for f in self.flags()}
        self.assertFalse(flagged & {gone, "*"})

    def test_a_repaired_top_is_seen_as_it_is_worn(self):
        top = self.with_shirt()
        self.run_fit(self.at, repair=[top])
        seen = self.work / "fit" / "t" / "seen1_all" / f"teefit_{name(top)}.seen"
        jobs = write_json(self.at / "jobs.json", [{"topKey": top, "tee": str(self.work / "fit" / "t" / "w1" / f"{name(top)}.bin")}])
        env = {**os.environ, "ARMFIT_ROCK": str(self.data / "rock"), "ARMFIT_PARTS": str(self.data / "parts"), "ARMFIT_ANIMS": str(self.data / "anims"), "ARMFIT_BUNDLE": str(self.data / "bundle"),
               "ARMFIT_FORCED": str(self.data / "forced_game.txt"), "ARMFIT_VIEWS": "dense", "TEEFIT_SEENONLY": "1"}
        maps = {}
        for kind, more in (("worn", {"TEEFIT_TOPDIR": str(self.work / "tops")}), ("file", {})):
            r = run_engine("teefit", "m", self.cfg["poses"], jobs, self.at / kind, env={**env, **more})
            self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
            maps[kind] = digest(self.at / kind / seen.name)
        self.assertNotEqual(maps["worn"], maps["file"], "the repair changes nothing on this top: put another one in tops")
        self.assertEqual(digest(seen), maps["worn"])

    def test_a_step_that_crashes_once_loses_no_top(self):
        top, match = self.with_shirt(), self.match()
        (self.work / "export" / "t" / f"{name(top)}.ydd").unlink()
        p = subprocess.Popen([str(engine_exe()), "run", self.job(self.at)], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, encoding="utf8")
        while p.poll() is None and not crash_child(p.pid, 0x80131506):
            time.sleep(0.005)
        out = p.communicate()[0]
        self.assertEqual(p.returncode, 0, out[-3000:])
        self.assertIn(f"export_t_{name(top)} crashed", out)
        self.assertEqual(self.match(), match)

    def test_a_cut_off_score_line_is_scored_again(self):
        match = self.match()
        scores = self.work / "arms" / "score_w4.jsonl"
        scores.write_bytes(scores.read_bytes()[:-20])
        (self.work / "arms" / "known.json").unlink()
        self.run_fit(self.at)
        self.assertEqual(self.match(), match)

    def test_the_chest_limit_makes_the_hands_arm_again(self):
        arms = self.work / "arms"
        top = next(iter(self.armed()))
        hands, chest = arms / f"thinw_{name(top)}.bin", arms / f"thinwv_{name(top)}.bin"
        self.run_fit(self.at, armVChest=0)
        self.assertEqual(digest(hands), digest(chest))
        self.run_fit(self.at, armVChest=10 ** 9)
        self.assertNotEqual(digest(hands), digest(chest))

    def test_older_shirts_do_not_move_exported_numbers(self):
        shutil.copy(self.out / "layout.json", self.at / "layout.json")
        match, top = self.match(), self.with_shirt()
        self.age_shirts(top)
        self.run_fit(self.at)
        self.assertEqual(self.match(), match)
        d = self.at / "diff"
        r = run_engine("layoutdiff", write_json(self.at / "diff.json", {"old": str(self.at / "layout.json"), "new": str(self.out / "layout.json"), "out": str(d)}))
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        d = read_json(d / "layout_diff.json")
        self.assertEqual((d["moves"], d["missing"], d["replaced"], d["emptied"]), ([], [], [], []))


class Women(Fitted, unittest.TestCase):
    g = "f"
    styles = "tbc"

    def test_a_body_fitted_on_another_reference_is_made_again(self):
        arms = self.work / "arms"
        body = next(arms.glob("body_*.bin"))
        good = digest(body)
        body.write_bytes(next(arms.glob("game_*.bin")).read_bytes())
        body.with_name(body.name + ".v").write_text("other_f:1|1|1", encoding="utf8")
        texture = body.with_name(body.name + ".tex")
        texture.write_text("other.ytd", encoding="utf8")
        (arms / "known.json").unlink()
        self.run_fit(self.at)
        self.assertEqual(digest(body), good)
        self.assertFalse(texture.exists())


if __name__ == "__main__":
    main()

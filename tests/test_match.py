import hashlib
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import engine_exe, local_config, main, read_json, run_engine, write_json

HELP = ("local test: needs tests/fit.local.json with gta, gameBuild, pack, poses, posesCalm, forced, tops (three top keys, "
        "the second one is refitted)")


def stream_files(out):
    return {f.name: hashlib.sha1(f.read_bytes()).hexdigest() for f in sorted(out.rglob("*.ydd"))}


class MatchFile(unittest.TestCase):
    def test_format(self):
        with tempfile.TemporaryDirectory(prefix="purefx-match-") as tmp:
            tmp = Path(tmp)
            write_json(tmp / "shirt_map.json", {"m:Coll_A:7": {"tee": ["shirts_m1", 0], "bu": ["shirts_m1", 12]}, "m:base:3": {"tee": ["shirts_m1", 1], "optional": True}, "f:base:7": {"tee": ["shirts_f1", 0], "bu": ["shirts_f1", 1], "crop": ["shirts_f1", 2]}})
            write_json(tmp / "shirt_torso.json", {"m:Coll_A:7": {"tee": ["", 8, "Rockstar 8"], "bu": ["arms_m3", 4, "x"]}, "m:base:3": {"tee": ["arms_m3", 5, "x"]}, "f:base:7": {"tee": ["arms_f1", 0, "x"], "bu": ["arms_f1", 1, "x"], "crop": ["arms_f1", 2, "x"]}})
            write_json(tmp / "arm_map.json", {"m:base:3": ["arms_m3", 9, "thin"], "m:base:20": ["", 8, "Rockstar 8"]})
            out = tmp / "match_m.json"
            r = run_engine("matchfile", tmp, out)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            self.assertEqual(read_json(out), {
                "tops": {
                    "coll_a:7": {"a": ["", 8], "s": {"t": ["shirts_m1", 0], "b": ["shirts_m1", 12]}, "ta": ["", 8], "ba": ["arms_m3", 4]},
                    ":3": {"a": ["arms_m3", 9], "s": {"t": ["shirts_m1", 1]}, "ta": ["arms_m3", 5], "o": 1},
                    ":20": {"a": ["", 8]},
                    ":7": {"a": ["arms_f1", 0], "s": {"t": ["shirts_f1", 0], "b": ["shirts_f1", 1], "c": ["shirts_f1", 2]}, "ta": ["arms_f1", 0], "ba": ["arms_f1", 1], "ca": ["arms_f1", 2]},
                },
                "hide": {"11": [":40"]},
            })


class Refit(unittest.TestCase):
    def test_female(self):
        cfg = local_config("fit.local.json", "PUREFX_FIT_CONFIG", HELP)
        if not cfg.get("posesF"):
            self.skipTest("needs posesF in tests/fit.local.json")
        first = self.refit("f", {**cfg, "tops": cfg.get("topsF", ["f:base:7", "f:base:3", "f:base:1"]), "poses": cfg["posesF"], "posesCalm": None})
        for top in first["tops"].values():
            for field in ("a", "ta", "ba", "ca"):
                self.assertNotEqual(top.get(field, ["", 15])[:2], ["", 8])
        for top in first["tops"].values():
            for pair in (top.get("s") or {}).values():
                self.assertTrue(pair[0].startswith("purefx_shirts_f"), pair)
            if top.get("s"):
                self.assertNotEqual(top["a"], top.get("ta"), "worn without a shirt it needs an arm of its own")

    def test_refit_keeps_the_other_tops(self):
        self.refit("m", local_config("fit.local.json", "PUREFX_FIT_CONFIG", HELP))

    def refit(self, g, cfg):
        tmp = Path(tempfile.mkdtemp(prefix="purefx-fit-"))
        try:
            data = tmp / "gamedata"
            r = run_engine("extract", write_json(tmp / "extract.json", {"gta": cfg["gta"], "packs": [cfg["pack"]], "gameBuild": cfg["gameBuild"], "genders": g, "out": str(data), "forced": cfg["forced"]}))
            self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
            out = tmp / "fit" / f"out_{g}"
            shirts = "purefx_shirts" if g == "m" else "purefx_shirts_f"
            job = write_json(tmp / "fit.json", {
                "gender": g, "data": str(data), "poses": cfg["poses"], "posesCalm": cfg["posesCalm"], "work": str(tmp / "fit" / f"work_{g}"), "out": str(out),
                "textures": str(data / f"tex_{g}"), "ymtTemplate": str(data / f"tex_{g}" / "template.ymt"), "keys": write_json(tmp / "keys.json", cfg["tops"]), "armCheck": "all",
            })
            r = run_engine("run", job)
            self.assertEqual(r.returncode, 0, r.stdout[-3000:] + r.stderr[-3000:])
            match = tmp / "fit" / f"match_{g}.json"
            first, files, flags = read_json(match), stream_files(out), read_json(out / "flags.json")
            ids = [f"{'' if k.split(':')[1] == 'base' else k.split(':')[1].lower()}:{k.split(':')[2]}" for k in cfg["tops"]]
            self.assertTrue(set(ids) <= set(first["tops"]), (ids, first))
            for entry in first["tops"].values():
                self.assertIn("a", entry)

            _, coll, n = cfg["tops"][1].split(":")
            r = run_engine("run", job, "--force", "--only", f"{g}:{coll}:11:{n}")
            self.assertEqual(r.returncode, 0, r.stdout[-3000:] + r.stderr[-3000:])
            second = read_json(match)
            for i in (0, 2):
                self.assertEqual(second["tops"][ids[i]], first["tops"][ids[i]])
            self.assertEqual(set(second["tops"]), set(first["tops"]))
            self.assertEqual(second["hide"], first["hide"])
            again = stream_files(out)
            self.assertEqual(set(again), set(files))
            self.assertEqual(again, files)
            self.assertEqual({f["key"] for f in read_json(out / "flags.json")}, {f["key"] for f in flags})

            r = run_engine("run", job)
            self.assertEqual(r.returncode, 0, r.stdout[-3000:] + r.stderr[-3000:])
            self.assertEqual(read_json(match), first)
            self.assertEqual(stream_files(out), files)

            locked = tmp / "layout.json"

            def again(keys):
                setup = {**read_json(job), "layout": str(locked), "keys": write_json(tmp / "keys.json", keys)}
                r = run_engine("run", write_json(tmp / "fit2.json", setup))
                self.assertEqual(r.returncode, 0, r.stdout[-3000:] + r.stderr[-3000:])
                return read_json(match)

            self.assertEqual(again(cfg["tops"]), first)
            self.assertEqual(stream_files(out), files)
            locked.write_bytes((out / "layout.json").read_bytes())
            self.assertEqual(again(cfg["tops"][::-1]), first)
            self.assertEqual(stream_files(out), files)

            def diff():
                d = tmp / "diff"
                r = run_engine("layoutdiff", write_json(tmp / "diff.json", {"old": str(locked), "new": str(out / "layout.json"), "out": str(d)}))
                self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
                return read_json(d / "layout_diff.json")

            less = again(cfg["tops"][1:])
            for i in (1, 2):
                self.assertEqual(less["tops"][ids[i]], first["tops"][ids[i]])
            d = diff()
            gone = [p for n in ("t", "b", "c") for p in [first["tops"][ids[0]].get("s", {}).get(n)] if p]
            self.assertEqual((d["moves"], d["missing"], d["replaced"], d["added"], len(d["emptied"])), ([], [], [], 0, len(gone)))
            for coll, i in gone:
                f = out / shirts / "stream" / f"mp_{g}_freemode_01_{coll}^accs_{i:03}_u.ydd"
                self.assertLess(f.stat().st_size, 2000)
            now = stream_files(out)
            self.assertEqual({n for n in now if "^uppr_" in n}, {n for n in files if "^uppr_" in n})
            arms = {f"mp_{g}_freemode_01_{p[0]}^uppr_{p[1]:03}_r.ydd" for top in less["tops"].values() for f in ("a", "ta", "ba", "ca") if (p := top.get(f))} & set(files)
            self.assertTrue(arms)
            self.assertEqual({n: now[n] for n in arms}, {n: files[n] for n in arms})
            self.assertEqual(again(cfg["tops"]), first)
            self.assertEqual(stream_files(out), files)
            if g == "m":
                self.gloves(cfg, tmp, data, out / "purefx_shirts")
            else:
                self.gloves_female(cfg, tmp, data, out / shirts)
            return first
        finally:
            shutil.rmtree(tmp, ignore_errors=True)

    def gloves(self, cfg, tmp, data, shirts):
        env = {**os.environ, "ARMFIT_ROCK": str(data / "rock"), "ARMFIT_PARTS": str(data / "parts"), "ARMFIT_POSES_CALM": cfg["posesCalm"]}
        locked = tmp / "gloves.json"
        all_items = [{"glove": True, "coll": c, "li": i, "base": 0} for c, i in (("male_heist", 38), ("mp_m_2023_02", 0), ("mp_m_gunrunning_01", 1), ("mp_m_january2016", 2))]

        def make(name, items):
            job = write_json(tmp / name / "list.json", {"items": items})
            r = run_engine("glovelayer", cfg["gta"], job, data / "tex_m" / "template.ymt", shirts, tmp / name / "purefx_shirts", tmp / name / "map.json", "--layout", locked, env=env)
            self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
            models = {n: h for n, h in stream_files(tmp / name / "purefx_shirts").items() if "^decl_" in n}
            return {(g["c"], g["l"]): (g["coll"], g["i"]) for g in read_json(tmp / name / "map.json")}, models, read_json(tmp / name / "layout.json")["fit"]["pieces"]

        first, models, _ = make("gloves1", all_items[:3])
        self.assertEqual(len(first), 3)
        self.killed_gloves_continue(cfg, tmp, data, shirts, all_items[:3], locked, env)
        locked.write_bytes((tmp / "gloves1" / "layout.json").read_bytes())
        more, more_models, _ = make("gloves2", all_items[::-1])
        self.assertEqual({k: more[k] for k in first}, first)
        self.assertEqual({n: more_models[n] for n in models}, models)
        self.assertEqual(more[("mp_m_january2016", 2)][1], 3)
        less, less_models, pieces = make("gloves3", all_items[2:3])
        self.assertEqual(less, {k: first[k] for k in less})
        self.assertEqual(set(less_models), set(models))
        self.assertEqual(sum(p.get("empty", False) for p in pieces.values()), 2)

        self.handless(cfg, tmp, data, tmp / "gloves2" / "purefx_shirts")
        self.own_list(cfg, tmp, data, tmp / "gloves2")

    def killed_gloves_continue(self, cfg, tmp, data, shirts, items, locked, env):
        cut, pause = tmp / "cut", tmp / "pause"
        args = ["glovelayer", cfg["gta"], write_json(cut / "list.json", {"items": items}), data / "tex_m" / "template.ymt", shirts, cut / "purefx_shirts", cut / "map.json", "--layout", locked]
        p = subprocess.Popen([str(engine_exe()), *map(str, args)], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, encoding="utf8", env={**env, "ARMFIT_PAUSE": str(pause)})
        for line in p.stdout:
            if line.startswith("design 1:"):
                pause.touch()
            if line.strip() == "paused":
                break
        p.kill(); p.wait(); p.stdout.close(); pause.unlink()
        built = {f: f.stat().st_birthtime_ns for f in (tmp / "cut" / "purefx_shirts.work").rglob("*^decl_*")}
        self.assertTrue(built)
        r = run_engine(*args, env=env)
        self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
        self.assertEqual(stream_files(cut / "purefx_shirts"), stream_files(tmp / "gloves1" / "purefx_shirts"))
        self.assertEqual(read_json(cut / "map.json"), read_json(tmp / "gloves1" / "map.json"))
        moved = {cut / "purefx_shirts" / f.relative_to(cut / "purefx_shirts.work"): t for f, t in built.items()}
        self.assertEqual({f: f.stat().st_birthtime_ns for f in moved}, moved)
        r = run_engine(*args, env=env)
        self.assertIn("is up to date", r.stdout)

    def gloves_female(self, cfg, tmp, data, shirts):
        env = {**os.environ, "ARMFIT_ROCK": str(data / "rock"), "ARMFIT_PARTS": str(data / "parts"), "ARMFIT_POSES_CALM": cfg["poses"], "GLOVE_ARMS": ""}
        template, locked = data / "tex_f" / "template.ymt", tmp / "gloves.json"
        all_items = [{"glove": True, "coll": c, "li": i, "base": 0} for c, i in (("female_heist", 55), ("mp_f_security", 0), ("mp_f_gunrunning_01", 5), ("mp_f_stunt_01", 0), ("female_freemode_pilot", 0))]

        def make(name, items):
            r = run_engine("glovelayer", cfg["gta"], write_json(tmp / name / "list.json", {"items": items}), template, shirts, tmp / name / "purefx_shirts_f", tmp / name / "map.json", "--layout", locked, "--gender", "f", env=env)
            self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
            models = {n: h for n, h in stream_files(tmp / name / "purefx_shirts_f").items() if "^decl_" in n}
            return {(g["c"], g["l"]): (g["coll"], g["i"]) for g in read_json(tmp / name / "map.json")}, models, r.stdout

        first, models, said = make("gloves1", all_items[:4])
        self.assertEqual(set(first), {("female_heist", 55), ("mp_f_gunrunning_01", 5), ("mp_f_stunt_01", 0)})
        self.assertIn("design skipped: mp_f_security:0", said)
        self.assertTrue(all(n.startswith("mp_f_freemode_01_purefx_shirts_f1^decl_") for n in models), models)
        locked.write_bytes((tmp / "gloves1" / "layout.json").read_bytes())
        more, more_models, _ = make("gloves2", all_items[::-1])
        self.assertEqual({k: more[k] for k in first}, first)
        self.assertEqual({n: more_models[n] for n in models}, models)

        bare = write_json(tmp / "match_f.json", {"tops": {"x:1": {"a": ["", 3]}, "x:2": {"a": ["", 0], "ca": ["", 4]}}})
        out = tmp / "own" / "purefx_shirts_f"
        r = run_engine("handlesspack", cfg["gta"], "-", template, out, "--match", bare, "--gloves", tmp / "gloves2" / "map.json", "--into", tmp / "gloves2" / "purefx_shirts_f", "--layout", tmp / "none.json", "--gender", "f", env=env)
        self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
        copies = read_json(tmp / "own" / "list.json")
        wanted = {("", n) for n in (0, 3, 4, 15)} | {("", g["b"]) for g in read_json(tmp / "gloves2" / "map.json")}
        self.assertEqual({(a["coll"], a["li"]) for a in copies}, wanted)
        for a in copies:
            self.assertGreater(a["dropped"], 1000)
            self.assertTrue((out / "stream" / f"mp_f_freemode_01_{a['kcoll']}^uppr_{a['ki']:03}_r.ydd").exists(), a)

    def handless(self, cfg, tmp, data, shirts):
        env = {**os.environ, "ARMFIT_ROCK": str(data / "rock"), "ARMFIT_PARTS": str(data / "parts"), "ARMFIT_POSES_CALM": cfg["posesCalm"]}
        locked = tmp / "handless.json"
        arms = [{"coll": "", "li": i} for i in (0, 1, 4, 8)]

        def make(name, items, layout=locked):
            r = run_engine("handlesspack", cfg["gta"], write_json(tmp / name / "arms.json", items), data / "tex_m" / "template.ymt", tmp / name / "purefx_shirts", "--into", shirts, "--layout", layout, env=env)
            self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
            models = stream_files(tmp / name / "purefx_shirts")
            return {a["li"]: (a["kcoll"], a["ki"]) for a in read_json(tmp / name / "list.json")}, models, read_json(tmp / name / "layout.json")

        first, models, layout = make("handless1", arms[:3])
        self.assertEqual(first, {0: ("purefx_shirts_m1", 0), 1: ("purefx_shirts_m1", 1), 4: ("purefx_shirts_m1", 2)})
        self.assertEqual({n: h for n, h in models.items() if "^uppr_" not in n}, stream_files(shirts))
        self.assertEqual(layout["fit"]["collections"], [{"g": "m", "name": "purefx_shirts_m1", "resource": "purefx_shirts", "sizes": {"3": 3}}])
        locked.write_bytes((tmp / "handless1" / "layout.json").read_bytes())
        more, more_models, _ = make("handless2", arms[::-1])
        self.assertEqual(more, {**first, 8: ("purefx_shirts_m1", 3)})
        self.assertEqual({n: more_models[n] for n in models}, models)
        less, less_models, layout = make("handless3", arms[1:2])
        self.assertEqual(less, {1: first[1]})
        self.assertEqual(sorted(n[:-6] for n in less_models), sorted(n[:-6] for n in models))
        self.assertEqual(sorted(p["index"] for p in layout["fit"]["pieces"].values() if p.get("empty")), [0, 2])
        r = run_engine("optimise", write_json(tmp / "check.json", {"packs": [str(tmp / "handless2" / "purefx_shirts")], "out": str(tmp / "check"), "combine": True, "outName": "x", "checkFiles": False,
                                                                  "fixParts": False, "fixMipmaps": False, "fixWeights": False, "gameBuild": 3570, "layout": str(tmp / "no.json")}))
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        sizes = read_json(tmp / "check" / "layout.json")["collections"][0]["sizes"]
        self.assertEqual((sizes["3"], sizes["10"]), (4, 4))
        r = run_engine("handlesspack", cfg["gta"], tmp / "handless1" / "arms.json", data / "tex_m" / "template.ymt", tmp / "x", "--layout", locked)
        self.assertEqual(r.returncode, 3, r.stdout + r.stderr)
        r = run_engine("handlesspack", cfg["gta"], tmp / "handless1" / "arms.json", data / "tex_m" / "template.ymt", tmp / "plain", env=env)
        self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
        self.assertEqual([a["ki"] for a in read_json(tmp / "plain" / "list.json")], [0, 1, 2])

    def own_list(self, cfg, tmp, data, gloves):
        env = {**os.environ, "ARMFIT_ROCK": str(data / "rock"), "ARMFIT_PARTS": str(data / "parts"), "ARMFIT_POSES_CALM": cfg["posesCalm"]}
        torsos = tmp / "fit" / "out_m" / "purefx_torsos"
        tops = read_json(tmp / "fit" / "match_m.json")["tops"]
        used = {(p[0], p[1]) for t in tops.values() for f in ("a", "ta", "ba") if (p := t.get(f))}
        self.assertTrue(any(c == "purefx_arms_m3" for c, _ in used))
        used |= {("", 15)} | {("", g["b"]) for g in read_json(gloves / "map.json")}
        bare = write_json(tmp / "match_m.json", {"tops": {**tops, "x:1": {"a": ["", 3]}, "x:2": {"a": ["mp_m_nowhere", 5]}}})
        library = write_json(tmp / "lib.json", {"pieces": {"f1": {"key": "m:x:11:0", "arm": "m:base:3:2", "copies": {"m:y:11:0": {"arm": "m:base:3:6"}}}}})
        out = tmp / "own" / "purefx_shirts"
        r = run_engine("handlesspack", cfg["gta"], "-", data / "tex_m" / "template.ymt", out, "--match", bare, "--gloves", gloves / "map.json", "--library", library,
                       "--arms", torsos, "--into", gloves / "purefx_shirts", "--layout", tmp / "none.json", env=env)
        self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
        arms = {(a["coll"], a["li"]) for a in read_json(tmp / "own" / "arms.json")}
        self.assertEqual(arms, used | {("", 2), ("", 6)})
        self.assertEqual({(a["coll"], a["li"]) for a in read_json(tmp / "own" / "list.json")}, arms)
        self.assertIn("mp_m_nowhere:5", r.stdout)
        r = run_engine("handlesspack", cfg["gta"], "-", data / "tex_m" / "template.ymt", out, "--into", gloves / "purefx_shirts", "--layout", tmp / "none.json", env=env)
        self.assertEqual(r.returncode, 3, r.stdout + r.stderr)


if __name__ == "__main__":
    main()

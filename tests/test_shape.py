import sys
import tempfile
import unittest
from collections import Counter
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import local_config, main, read_json, run_engine, write_json


def mesh(cfg, tmp, key, **more):
    out = tmp / "shaped" / f"mesh_{key.replace(':', '_')}.json"
    job = {"gta": cfg["gta"], "gameBuild": cfg["gameBuild"], "packs": [], "key": key, "out": str(out), **more}
    r = run_engine("shape", "mesh", write_json(tmp / "shaped" / "job.json", job))
    return r, (read_json(out) if out.exists() else None)


def open_edges(m):
    edges = Counter()
    t, weld = m["t"], m["weld"]
    for k in range(0, len(t), 3):
        for s in range(3):
            a, b = weld[t[k + s]], weld[t[k + (s + 1) % 3]]
            if a != b:
                edges[(min(a, b), max(a, b))] += 1
    return {e for e, c in edges.items() if c == 1}


class MeshTest(unittest.TestCase):
    def check_mesh(self, key):
        cfg = local_config()
        with tempfile.TemporaryDirectory(prefix="purefx-shape-") as tmp:
            r, m = mesh(cfg, Path(tmp), key)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            self.assertIn("SKEL_Spine3", m["bones"])
            vc = len(m["p"]) // 3
            self.assertEqual(len(m["n"]), vc * 3)
            self.assertEqual(len(m["uv"]), vc * 2)
            self.assertEqual(len(m["src"]), vc)
            for v in range(vc):
                self.assertEqual(sum(m["w"][v * 4:v * 4 + 4]), 255, f"vertex {v}")
            self.assertTrue(all(s >= 0 for s in m["src"]))
            self.assertGreater(len(m["seam"]), 0)
            on_open = {p for e in open_edges(m) for p in e}
            self.assertEqual(set(m["seam"]), on_open)
            self.assertEqual(sum(g[1] for g in m["groups"]) * 3, len(m["t"]))

    def test_mesh_of_game_arm_15(self):
        self.check_mesh("m:base:3:15")

    def test_mesh_of_female_arm(self):
        self.check_mesh("f:base:3:15")

    def test_bad_key(self):
        cfg = local_config()
        with tempfile.TemporaryDirectory(prefix="purefx-shape-") as tmp:
            r, m = mesh(cfg, Path(tmp), "m:base:11:0")
            self.assertNotEqual(r.returncode, 0)
            self.assertIn("not a torso", r.stdout)


PED = {"m": "mp_m_freemode_01", "f": "mp_f_freemode_01"}


def fake_fit(tmp, g, size, coll="purefx_arms_m3"):
    fit = tmp / f"fit_{g}"
    stream = fit / "purefx_torsos" / "stream"
    stream.mkdir(parents=True)
    pieces = {}
    for i in range(size):
        (stream / f"{PED[g]}_{coll}^uppr_{i:03d}_r.ydd").write_bytes(b"fit torso %d" % i)
        pieces[f"torso/slot/{coll}:{i}#{coll}:{i}"] = {"g": g, "slot": 3, "collection": coll, "index": i,
                                                       "resource": "purefx_torsos", "files": [f"mesh:F{i}", f"use:torso/fixed/k{i}#fixed/k{i}"]}
    layout = {"version": 1, "fit": {"collections": [{"g": g, "name": coll, "resource": "purefx_torsos", "sizes": {"3": size}}],
                                    "pieces": pieces}}
    write_json(fit / "layout.json", layout)
    return fit


def save(cfg, tmp, edit, top, fit, project=None):
    job = {"gta": cfg["gta"], "gameBuild": cfg["gameBuild"], "packs": [], "edit": str(edit), "top": top, "fit": str(fit),
           "layout": str(project or tmp / "project_layout.json"), "out": str(tmp / "shaped"), "template": cfg["template"]}
    return run_engine("shape", "save", write_json(tmp / "save_job.json", job))


def moved(m, mm=5.0, count=30):
    seam = set(m["seam"])
    picked, done = [], set()
    for v, q in enumerate(m["weld"]):
        if q in seam or q in done:
            continue
        done.add(q)
        picked.append(q)
        if len(picked) == count:
            break
    want = set(picked)
    for v, q in enumerate(m["weld"]):
        if q in want:
            m["p"][v * 3 + 2] += mm / 1000
    return m


def by_place(m):
    found = {}
    for v in range(len(m["p"]) // 3):
        key = tuple(round(x * 10000) for x in m["p"][v * 3:v * 3 + 3])
        found.setdefault(key, []).append(v)
    return found


def near(found, p, tol_mm):
    c = [round(x * 10000) for x in p]
    r = max(1, round(tol_mm * 10))
    for dx in range(-r, r + 1):
        for dy in range(-r, r + 1):
            for dz in range(-r, r + 1):
                if (c[0] + dx, c[1] + dy, c[2] + dz) in found:
                    return found[(c[0] + dx, c[1] + dy, c[2] + dz)]
    return None


def weights(m, v):
    return sorted((m["bones"][m["j"][v * 4 + k]], m["w"][v * 4 + k]) for k in range(4) if m["w"][v * 4 + k])


class SaveTest(unittest.TestCase):
    def setUp(self):
        self.cfg = local_config()
        if "template" not in self.cfg:
            raise unittest.SkipTest("parity.local.json needs \"template\" (the app's template.ymt)")
        self.dir = tempfile.TemporaryDirectory(prefix="purefx-shapesave-")
        self.tmp = Path(self.dir.name)

    def tearDown(self):
        self.dir.cleanup()

    def edit(self, key="m:base:3:15", change=moved, name="edit.json"):
        r, m = mesh(self.cfg, self.tmp, key)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        source = dict(m)
        m = change(m)
        return source, m, Path(write_json(self.tmp / name, m))

    def saved_mesh(self, fit, g, coll, index):
        ydd = fit / "purefx_torsos" / "stream" / f"{PED[g]}_{coll}^uppr_{index:03d}_r.ydd"
        r, m = mesh(self.cfg, self.tmp, f"{g}:{coll}:3:{index}", ydd=str(ydd))
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        return m

    def rows(self, g="m"):
        return read_json(self.tmp / "shaped" / f"shapes_{g}.json")["pieces"]

    def test_save_reloads_identically(self):
        source, m, edit = self.edit()
        fit = fake_fit(self.tmp, "m", 3)
        r = save(self.cfg, self.tmp, edit, "m:pack:11:42", fit)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertIn("shape: m:purefx_arms_m3:3:3", r.stdout)
        back = self.saved_mesh(fit, "m", "purefx_arms_m3", 3)
        self.assertEqual(len(back["t"]), len(m["t"]))
        self.assertEqual(back["weightsFixed"], 0)
        found = by_place(back)
        for v in range(len(m["p"]) // 3):
            hit = near(found, m["p"][v * 3:v * 3 + 3], 0.1)
            self.assertIsNotNone(hit, f"edit vertex {v} is not in the saved model")
            self.assertIn(weights(m, v), [weights(back, h) for h in hit])

    def test_seams_did_not_move(self):
        source, m, edit = self.edit()
        fit = fake_fit(self.tmp, "m", 3)
        self.assertEqual(save(self.cfg, self.tmp, edit, "m:pack:11:42", fit).returncode, 0)
        back = by_place(self.saved_mesh(fit, "m", "purefx_arms_m3", 3))
        seam = set(source["seam"])
        for v, q in enumerate(source["weld"]):
            if q in seam:
                self.assertIsNotNone(near(back, source["p"][v * 3:v * 3 + 3], 0.01), f"seam vertex {v} moved")

    def test_index_limit(self):
        def many(m):
            m["t"] = m["t"] * 4
            m["groups"] = [[0, len(m["t"]) // 3, m["groups"][0][2]]]
            return m
        source, m, edit = self.edit(change=many)
        self.assertGreater(len(m["t"]), 60000)
        fit = fake_fit(self.tmp, "m", 3)
        r = save(self.cfg, self.tmp, edit, "m:pack:11:42", fit)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        back = self.saved_mesh(fit, "m", "purefx_arms_m3", 3)
        self.assertEqual(len(back["t"]), len(m["t"]))
        self.assertGreater(len(back["groups"]), len(source["groups"]))
        for first, count, part in back["groups"]:
            self.assertLessEqual(count * 3, 60000)

    def test_overwrite_before_export(self):
        _, _, edit = self.edit()
        fit = fake_fit(self.tmp, "m", 3)
        first = save(self.cfg, self.tmp, edit, "m:pack:11:42", fit)
        _, _, edit2 = self.edit(change=lambda m: moved(m, mm=9), name="edit2.json")
        second = save(self.cfg, self.tmp, edit2, "m:pack:11:42", fit)
        self.assertIn("shape: m:purefx_arms_m3:3:3", first.stdout)
        self.assertIn("shape: m:purefx_arms_m3:3:3", second.stdout)
        self.assertEqual(len(self.rows()), 1)
        self.assertEqual(read_json(fit / "layout.json")["fit"]["collections"][0]["sizes"]["3"], 4)

    def test_append_after_export(self):
        _, _, edit = self.edit()
        fit = fake_fit(self.tmp, "m", 3)
        self.assertIn("shape: m:purefx_arms_m3:3:3", save(self.cfg, self.tmp, edit, "m:pack:11:42", fit).stdout)
        stream = fit / "purefx_torsos" / "stream"
        before = (stream / f"{PED['m']}_purefx_arms_m3^uppr_003_r.ydd").read_bytes()
        project = self.tmp / "project_layout.json"
        project.write_bytes((fit / "layout.json").read_bytes())
        _, _, edit2 = self.edit(change=lambda m: moved(m, mm=9), name="edit2.json")
        r = save(self.cfg, self.tmp, edit2, "m:pack:11:42", fit, project)
        self.assertIn("shape: m:purefx_arms_m3:3:4", r.stdout)
        self.assertEqual((stream / f"{PED['m']}_purefx_arms_m3^uppr_003_r.ydd").read_bytes(), before)
        self.assertEqual([x["id"] for x in self.rows()], ["m:pack:11:42#1", "m:pack:11:42#2"])

    def test_existing_numbers_and_no_new_collection(self):
        _, _, edit = self.edit()
        fit = fake_fit(self.tmp, "m", 3)
        old = read_json(fit / "layout.json")
        self.assertEqual(save(self.cfg, self.tmp, edit, "m:pack:11:42", fit).returncode, 0)
        new = read_json(fit / "layout.json")
        self.assertEqual([c["name"] for c in new["fit"]["collections"]], ["purefx_arms_m3"])
        for pid, place in old["fit"]["pieces"].items():
            self.assertEqual(new["fit"]["pieces"][pid], place)
        for i in range(3):
            self.assertEqual((fit / "purefx_torsos" / "stream" / f"{PED['m']}_purefx_arms_m3^uppr_{i:03d}_r.ydd").read_bytes(), b"fit torso %d" % i)

    def test_full_collection_is_pending(self):
        _, _, edit = self.edit()
        fit = fake_fit(self.tmp, "m", 255)
        before = sorted(p.name for p in (fit / "purefx_torsos" / "stream").iterdir())
        r = save(self.cfg, self.tmp, edit, "m:pack:11:42", fit)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertIn("shape pending: m:pack:11:42#1", r.stdout)
        self.assertEqual(sorted(p.name for p in (fit / "purefx_torsos" / "stream").iterdir()), before)
        self.assertTrue(self.rows()[0]["pending"])

    def test_cut_round_trip(self):
        def cut(m):
            m["t"] = m["t"][300:]
            m["groups"][0][1] -= 100
            for g in m["groups"][1:]:
                g[0] -= 100
            return m
        _, m, edit = self.edit(change=cut)
        fit = fake_fit(self.tmp, "m", 3)
        self.assertEqual(save(self.cfg, self.tmp, edit, "m:pack:11:42", fit).returncode, 0)
        self.assertEqual(len(self.saved_mesh(fit, "m", "purefx_arms_m3", 3)["t"]), len(m["t"]))
        ydd = fit / "purefx_torsos" / "stream" / f"{PED['m']}_purefx_arms_m3^uppr_003_r.ydd"
        line = next(x for x in run_engine("lodinfo", ydd).stdout.splitlines() if "triangles" in x)
        high, med, low, vlow = map(int, line.rsplit("triangles ", 1)[1].split("/"))
        self.assertEqual(high, len(m["t"]) // 3)
        self.assertTrue(0 < med < 504 and 0 < low <= 115, line)

    def test_female(self):
        _, _, edit = self.edit(key="f:base:3:15")
        fit = fake_fit(self.tmp, "f", 2, coll="purefx_arms_f1")
        r = save(self.cfg, self.tmp, edit, "f:pack:11:7", fit)
        self.assertIn("shape: f:purefx_arms_f1:3:2", r.stdout, r.stdout + r.stderr)
        self.assertTrue((fit / "purefx_torsos" / "stream" / "mp_f_freemode_01_purefx_arms_f1^uppr_002_r.ydd").exists())

    def test_no_fit_is_pending(self):
        _, _, edit = self.edit(key="f:base:3:15")
        r = save(self.cfg, self.tmp, edit, "f:pack:11:7", self.tmp / "no_fit")
        self.assertIn("shape pending", r.stdout, r.stdout + r.stderr)


if __name__ == "__main__":
    main()

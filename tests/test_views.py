import shutil
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import local_config, main, run_engine, write_json


def top_pack(cfg, into):
    coll = cfg["only"].split(":")[1]
    for pack in map(Path, cfg["packs"]):
        models = sorted(pack.rglob(f"mp_m_freemode_01_{coll}^jbib_*_u.ydd"))
        if models:
            number = models[0].name.split("^jbib_")[1][:3]
            into.mkdir(parents=True, exist_ok=True)
            for f in pack.rglob(f"mp_m_freemode_01_{coll}^jbib_*{number}_*"):
                shutil.copy(f, into)
            return f"m:{coll}:11:{int(number)}"
    raise unittest.SkipTest("no top in the parity packs")


class ViewsTest(unittest.TestCase):
    def test_views(self):
        cfg = local_config()
        with tempfile.TemporaryDirectory(prefix="purefx-views-") as tmp:
            tmp = Path(tmp)
            pack = tmp / "[test] vêtements" / "stream"
            key = top_pack(cfg, pack)
            out = tmp / "project" / "_views"

            def run(**change):
                job = {"gender": "m", "gta": cfg["gta"], "gameBuild": cfg["gameBuild"], "packs": [str(pack.parent)],
                       "poses": cfg["poses"], "key": key, "texture": 0, "yaws": [0, 180], "size": 256, "out": str(out)}
                job.update(change)
                return run_engine("views", write_json(tmp / "job.json", job))

            r = run()
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            folder = out / key.replace(":", "_")
            front, back = folder / "t0_y0.webp", folder / "t0_y180.webp"
            lines = [l for l in r.stdout.splitlines() if l.startswith(("view:", "done"))]
            self.assertEqual(lines, [f"view: 0 {front}", f"view: 180 {back}", "done"])
            self.assertEqual(front.read_bytes()[:4], b"RIFF")
            self.assertNotEqual(front.read_bytes(), back.read_bytes())
            self.assertTrue((tmp / "project" / "_cache").is_dir())

            before = [f.stat().st_mtime_ns for f in (front, back)]
            self.assertEqual(run().returncode, 0)
            self.assertEqual(before, [f.stat().st_mtime_ns for f in (front, back)])

            for change in ({"key": "m:nothing_here:11:1"}, {"texture": 25}, {"key": "rubbish"}):
                r = run(**change)
                self.assertEqual(r.returncode, 3, r.stdout + r.stderr)
                self.assertIn("error: ", r.stdout)

            for game_key in ("m:base:11:1", "m::p0:2"):
                r = run(key=game_key, yaws=[45])
                self.assertEqual(r.returncode, 0, r.stdout + r.stderr)

            for yaw_key in ("m:base:3:20",):
                r = run(key=yaw_key, yaws=[0, 90])
                self.assertIn(r.returncode, (0, 3), r.stdout + r.stderr)


if __name__ == "__main__":
    main()

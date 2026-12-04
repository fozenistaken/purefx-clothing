import hashlib
import importlib.util
import json
import os
import subprocess
import sys
import tempfile
import unittest
from collections import Counter
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import engine_exe, local_config, main, read_json, write_json

CONFIG_HELP = (
    "parity needs a game folder: put a JSON file at tests/parity.local.json (or point PUREFX_PARITY_CONFIG at one) "
    "with oldEngine, gta, packs, rock, parts, forced, poses, gameBuild, only, expectPictures"
)


def checked(engine, args, env):
    r = subprocess.run([str(engine), *args], capture_output=True, text=True, env=env, timeout=3600)
    if r.returncode != 0:
        raise AssertionError(f"{engine.name} {args} exited {r.returncode}\n{r.stdout[-2000:]}\n{r.stderr[-2000:]}")


def pixels(path):
    from PIL import Image
    with Image.open(path) as im:
        return im.size, hashlib.sha1(im.convert("RGBA").tobytes()).hexdigest()


def both_steps(engine, cfg, work):
    env = dict(os.environ, ARMFIT_ROCK=cfg["rock"], ARMFIT_PARTS=cfg["parts"], ARMFIT_FORCED=cfg["forced"])
    analyse_out = work / "analyse"
    checked(engine, ["optimise", write_json(work / "analyse_cfg.json", {
        "packs": cfg["packs"], "out": str(analyse_out), "analyse": True, "checkFiles": True, "combine": True,
        "maxCollections": 10, "partGB": 5, "load": 0.7,
    })], env)
    pictures_out = work / "pictures"
    checked(engine, ["pictures", write_json(work / "pictures_cfg.json", {
        "gender": "m", "gta": cfg["gta"], "packs": cfg["packs"], "vanilla": False, "gameBuild": cfg["gameBuild"],
        "poses": cfg["poses"], "out": str(pictures_out), "size": 512, "ssaa": 2, "quality": 82, "colours": "first",
        "kinds": None, "only": cfg["only"], "load": 0.7,
    })], env)
    return analyse_out, pictures_out


class Parity(unittest.TestCase):
    def test_same_results_as_the_old_engine(self):
        cfg = local_config(help=CONFIG_HELP)
        old = Path(cfg["oldEngine"])
        if not old.exists():
            self.skipTest(f"old engine not found: {old}")
        if importlib.util.find_spec("PIL") is None:
            self.skipTest("parity compares pictures by their pixels: needs Pillow (pip install pillow)")
        new = engine_exe()
        with tempfile.TemporaryDirectory(prefix="purefx-parity-") as tmp:
            tmp = Path(tmp)
            old_analyse, old_pictures = both_steps(old, cfg, tmp / "old")
            new_analyse, new_pictures = both_steps(new, cfg, tmp / "new")

            a, b = read_json(old_analyse / "analyse.json"), read_json(new_analyse / "analyse.json")
            self.assertEqual(a["items"], b["items"])
            self.assertEqual(a["flags"], b["flags"])
            key = lambda f: json.dumps(f, sort_keys=True)
            self.assertEqual(
                Counter(map(key, read_json(old_analyse / "flags.json"))),
                Counter(map(key, read_json(new_analyse / "flags.json"))),
            )

            old_files = sorted(p.relative_to(old_pictures) for p in old_pictures.rglob("*.webp"))
            new_files = sorted(p.relative_to(new_pictures) for p in new_pictures.rglob("*.webp"))
            self.assertEqual(old_files, new_files)
            self.assertEqual(len(new_files), cfg["expectPictures"])
            for rel in new_files:
                self.assertEqual(pixels(old_pictures / rel), pixels(new_pictures / rel), str(rel))


if __name__ == "__main__":
    main()

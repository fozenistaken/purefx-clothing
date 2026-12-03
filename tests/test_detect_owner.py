import re
import sys
import tempfile
import unittest
from collections import Counter
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import local_config, main, read_json, run_engine, write_json

HELP = ("local test: needs tests/owner.local.json with gta, gameBuild, packs, jobs (slot fix list), jobClothing (lua), notBottoms "
        "(listed as bottoms, but tops by their mesh); optional classified (folder of a finished classify run)")
COMP = {"berd": 1, "uppr": 3, "lowr": 4, "hand": 5, "feet": 6, "teef": 7, "accs": 8, "task": 9, "decl": 10, "jbib": 11}


def key(gender, text):
    coll, prefix, index = text.split(":")
    return f"{gender}:{coll}:{COMP[prefix]}:{index}"


def slot_answers(jobs, not_bottoms):
    bottoms, vests, legless = set(), set(), set()
    for g, j in jobs.items():
        for s in j["merge"]:
            (bottoms if ":accs:" in s else legless).add(key(g, s))
        vests |= {key(g, s) for s in j["move"].get("task", [])}
    return bottoms - set(not_bottoms), vests, legless


def job_answers(lua):
    lua = lua[lua.index("Config.JobClothing.items = {"):lua.index("if IsDuplicityVersion")]
    out = set()
    for gender, coll, body in re.findall(r'gender = "(\w+)", collection = "(\w+)",(.*?)\n\t\},', lua, re.S):
        for kind, mark in (("components", ""), ("props", "p")):
            for section in re.findall(kind + r" = \{(.*?) \},\s*(?:\n|$)", body, re.S):
                for slot, values in re.findall(r"\[(\d+)\] = (span\([^)]*\)|\{[^}]*\})", section):
                    n = [int(x) for x in re.findall(r"\d+", values)]
                    for i in (range(n[0], n[1] + 1) if values.startswith("span") else n):
                        out.add(f"{gender[0]}:{coll}:{mark}{slot}:{i}")
    return out


class OwnerAnswers(unittest.TestCase):
    def score(self, name, found, known, allowed, recall, precision):
        hit = found & known
        wrong = {k for k in found - known if allowed(k)}
        r, p = len(hit) / len(known), len(hit) / max(1, len(hit) + len(wrong))
        print(f"{name}: {len(hit)} of {len(known)} found ({r:.0%}), {len(wrong)} wrong ({p:.0%} right); "
              f"missed {sorted(known - hit)[:8]}; wrong {sorted(wrong)[:8]}")
        self.assertGreaterEqual(r, recall, name)
        self.assertGreaterEqual(p, precision, name)

    def test_against_the_known_answers(self):
        cfg = local_config("owner.local.json", "PUREFX_OWNER_CONFIG", HELP)
        with tempfile.TemporaryDirectory(prefix="purefx-owner-") as tmp:
            out = Path(cfg.get("classified") or Path(tmp) / "analyse")
            if "classified" not in cfg:
                r = run_engine("classify", write_json(Path(tmp) / "job.json", {"genders": ["m", "f"], "gta": cfg["gta"], "gameBuild": cfg["gameBuild"], "packs": cfg["packs"], "out": str(out)}))
                self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            pieces = [p for g in "mf" for p in read_json(out / f"classify_{g}.json")["pieces"]]
        bottoms, vests, legless = slot_answers(read_json(cfg["jobs"]), cfg["notBottoms"])
        jobs = job_answers(Path(cfg["jobClothing"]).read_text(encoding="utf8"))
        mine = [p for p in pieces if p["pack"] != "game"]
        found = lambda kind, suggest=None: {p["key"] for p in mine for f in p["finds"] if f["kind"] == kind and (suggest is None or f["suggest"] == suggest)}
        in_undershirts = lambda k: k.split(":")[2] == "8"
        everywhere = lambda k: True

        self.assertEqual(len({p["key"] for p in pieces}), len(pieces))
        to_pants = found("wrongSlot", {"slot": 4})
        self.score("bottoms in the undershirt slot", to_pants, bottoms, in_undershirts, 0.97, 0.98)
        print("bottoms in other slots:", len(to_pants - bottoms))
        self.score("vests in the undershirt slot", found("wrongSlot", {"slot": 9}), vests, everywhere, 0.85, 0.9)
        self.score("legless bottoms", found("legless"), legless, everywhere, 1.0, 1.0)
        self.score("job pieces", found("job"), jobs, everywhere, 0.55, 0.95)
        game = [p for p in pieces if p["pack"] == "game"]
        print("finds on the game's own clothing:", Counter(f["kind"] for p in game for f in p["finds"]), "of", len(game))
        self.assertEqual({f["kind"] for p in game for f in p["finds"]} - {"empty"}, set())
        print("all finds:", Counter(f["kind"] for p in mine for f in p["finds"]), "of", len(mine))


if __name__ == "__main__":
    main()

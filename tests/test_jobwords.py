import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import json_lines, main, run_engine, write_json


class JobWordsTest(unittest.TestCase):
    def found(self, pieces):
        with tempfile.TemporaryDirectory(prefix="purefx-words-") as tmp:
            r = run_engine("jobwords", write_json(Path(tmp) / "names.json", pieces))
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            return {l["key"]: l["hit"] for l in json_lines(r)}

    def test_words(self):
        job = lambda texture: next((h["job"] for h in self.found([{"key": "m:a:11:0", "pack": "x", "textures": [texture]}]).values()), None)
        for texture, expected in {
            "sheriff_badge_02": "police", "pds_polo_map": "police", "LSPDUniform": "police", "lspd2_spec": "police", "bureau-chief_map": "police",
            "FDNY_coat": "fire", "FireHelmetSpec": "fire", "Paramedic_jacket": "ems", "prison_suit": "other",
            "nevagiveup_DefaultMaterial": None, "SweatShirtLaceUpSpec": None, "Air_Jordan_5_Low_Fire_Red": None, "TimbsaSpecularMap": None,
            "melon_hair_template": None, "fire red": None, "lk9a": None, "Medical Blue": None, "jbib_diff_002_a_uni": None,
        }.items():
            with self.subTest(texture):
                self.assertEqual(job(texture), expected)

    def test_pack_and_collection(self):
        hit = self.found([{"key": "m:fire_rescue:11:0", "pack": "x"}, {"key": "m:a:11:1", "pack": "lspd_uniforms", "textures": ["sheriff_badge_02"]}])
        self.assertEqual(hit["m:fire_rescue:11:0"], {"job": "fire", "reason": "collection fire_rescue", "confidence": 0.9})
        self.assertEqual(hit["m:a:11:1"], {"job": "police", "reason": "pack lspd_uniforms, texture sheriff_badge_02", "confidence": 0.9})

    def test_neighbours(self):
        pieces = [{"key": f"m:a:11:{i}", "pack": "x", "textures": ["police_shirt"] if i in (10, 14) else [f"jbib_diff_{i}"]} for i in range(25)]
        hit = self.found(pieces)
        self.assertEqual(sorted(int(k.split(":")[3]) for k in hit), [10, 11, 12, 13, 14])
        self.assertEqual(hit["m:a:11:12"], {"job": "police", "reason": "between two police pieces", "confidence": 0.5})

    def test_same_author(self):
        pieces = [{"key": f"m:a:{slot}:0", "pack": "x", "textures": ["Maker#1_spec"] + (["police_shirt"] if slot < 6 else [])} for slot in (4, 5, 6, 7, 8)]
        hit = self.found(pieces)
        self.assertEqual(len(hit), 5)
        self.assertEqual(hit["m:a:8:0"], {"job": "police", "reason": "same textures as 2 police pieces", "confidence": 0.6})
        alone = [{"key": f"m:a:{slot}:0", "pack": "x", "textures": ["Maker#1_spec"] + (["police_shirt"] if slot == 4 else [])} for slot in (4, 5, 6)]
        self.assertEqual(list(self.found(alone)), ["m:a:4:0"])


if __name__ == "__main__":
    main()

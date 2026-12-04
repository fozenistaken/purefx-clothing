import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import local_config, main, read_json, run_engine, write_json

ITEM = """<Item><uvPos x="0.5" y="0.5" /><scale x="0.1" y="0.1" /><rotation value="0" /><nameHash>{name}</nameHash><txdHash>t</txdHash><txtHash>t</txtHash>
<zone>{zone}</zone><type>{type}</type><faction>FM</faction><garment>All</garment><gender>{gender}</gender><award /><awardLevel /></Item>"""


def collection(*items):
    return '<?xml version="1.0" encoding="UTF-8"?>\n<PedDecorationCollection><bRequiredForSync value="true" /><presets>' + "".join(ITEM.format(**i) for i in items) + "</presets></PedDecorationCollection>"


def shop(*items):
    rows = "".join(f'<Item><lockHash /><cost value="{c}" /><textLabel>{label}</textLabel><id value="1" /><collection>{coll}</collection><preset>{preset}</preset>'
                   f'<updateGroup>X</updateGroup><eFacing>TATTOO_FRONT</eFacing><eFaction>TATTOO_MP_FM</eFaction></Item>' for coll, preset, label, c in items)
    return f'<?xml version="1.0" encoding="UTF-8"?>\n<TattooShopItemArray><TattooShopItems>{rows}</TattooShopItems></TattooShopItemArray>'


class TattoosTest(unittest.TestCase):
    def run_job(self, folders, tmp, gta=""):
        out = Path(tmp) / "out" / "tattoos.json"
        r = run_engine("tattoos", write_json(Path(tmp) / "job.json", {"gta": gta, "gameBuild": 0, "folders": [str(f) for f in folders], "out": str(out)}))
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        return read_json(out), r.stdout

    def test_addon_folders(self):
        with tempfile.TemporaryDirectory(prefix="purefx-tattoos-") as tmp:
            a, b = Path(tmp) / "a" / "stream", Path(tmp) / "b"
            a.mkdir(parents=True)
            b.mkdir()
            (a / "My_Ink_overlays.xml").write_text(collection(
                {"name": "Ink_M_Arm_000", "zone": "ZONE_LEFT_ARM", "type": "TYPE_TATTOO", "gender": "GENDER_MALE"},
                {"name": "Ink_F_Back_000", "zone": "ZONE_TORSO", "type": "TYPE_TATTOO", "gender": "GENDER_FEMALE"},
                {"name": "Ink_Crew_Badge", "zone": "ZONE_TORSO", "type": "TYPE_BADGE", "gender": "GENDER_DONTCARE"}), encoding="utf8")
            (a / "shop_tattoo.meta").write_text(shop(("My_Ink_overlays", "Ink_M_Arm_000", "INK_ARM", 1200), ("other_overlays", "Nope", "X", 5)), encoding="utf8")
            (b / "my_ink_overlays.xml").write_text(collection({"name": "INK_M_ARM_000", "zone": "ZONE_RIGHT_ARM", "type": "TYPE_TATTOO", "gender": "GENDER_MALE"}), encoding="utf8")
            (b / "singleplayer_overlays.xml").write_text(collection({"name": "SP_Only", "zone": "ZONE_HEAD", "type": "TYPE_TATTOO", "gender": "GENDER_MALE"}), encoding="utf8")
            (b / "broken_overlays.xml").write_text("<PedDecorationCollection>", encoding="utf8")
            d, out = self.run_job([Path(tmp) / "a", b], tmp)
            self.assertEqual(d["version"], 1)
            t = {x["name"].lower(): x for x in d["tattoos"]}
            self.assertEqual(sorted(t), ["ink_crew_badge", "ink_f_back_000", "ink_m_arm_000"])
            arm = t["ink_m_arm_000"]
            self.assertEqual((arm["collection"], arm["name"], arm["zone"], arm["type"], arm["gender"], arm["label"], arm["cost"]),
                             ("my_ink_overlays", "INK_M_ARM_000", "ZONE_RIGHT_ARM", "tattoo", "m", "INK_ARM", 1200))
            self.assertEqual(arm["hash"], 0xFFFFFFFF & self.joaat("ink_m_arm_000"))
            self.assertEqual((t["ink_crew_badge"]["type"], t["ink_crew_badge"]["gender"], t["ink_crew_badge"]["label"]), ("badge", "", None))
            self.assertIn("broken_overlays.xml cannot be read", out)

    @staticmethod
    def joaat(s):
        h = 0
        for c in s.encode():
            h = (h + c) & 0xFFFFFFFF
            h = (h + (h << 10)) & 0xFFFFFFFF
            h ^= h >> 6
        h = (h + (h << 3)) & 0xFFFFFFFF
        h ^= h >> 11
        return (h + (h << 15)) & 0xFFFFFFFF

    def test_game(self):
        gta = local_config(help="local test: needs tests/parity.local.json with gta").get("gta")
        with tempfile.TemporaryDirectory(prefix="purefx-tattoos-") as tmp:
            d, _ = self.run_job([], tmp, gta)
            t = d["tattoos"]
            ink = [x for x in t if x["type"] == "tattoo"]
            self.assertGreater(len(ink), 1000)
            self.assertEqual({x["zone"] for x in ink}, {"ZONE_TORSO", "ZONE_HEAD", "ZONE_LEFT_ARM", "ZONE_RIGHT_ARM", "ZONE_LEFT_LEG", "ZONE_RIGHT_LEG"})
            self.assertEqual({x["gender"] for x in ink} - {""}, {"m", "f"})
            self.assertGreater(sum(1 for x in ink if x["label"]), 1000)
            self.assertIn("multiplayer_overlays", {x["collection"] for x in t})
            self.assertNotIn("singleplayer_overlays", {x["collection"] for x in t})


if __name__ == "__main__":
    main()

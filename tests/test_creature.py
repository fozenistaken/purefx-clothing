import re
import shutil
import sys
import tempfile
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import fixtures, main, read_json, run_engine, write_json

HAT, HEEL, ANY = ("prop", 0, 0), ("comp", 6, 4), ("prop", 0, -1)


def number(e, name):
    v = e.find(name).get("value")
    n = int(v, 16) if v.lower().startswith("0x") else int(float(v))
    return n - (1 << 32) if n >= 1 << 31 else n


def xml(test, root, ymt):
    out = root / "xml" / (ymt.name + ".xml")
    out.parent.mkdir(exist_ok=True)
    r = run_engine("ymtxml", ymt, out)
    test.assertEqual(r.returncode, 0, r.stdout + r.stderr)
    return ET.parse(out).getroot()


def entries(test, root, ymt):
    found = set()
    for kind, items, id in (("prop", "pedPropExpressions", "pedProp"), ("comp", "pedCompExpressions", "pedComp")):
        for e in xml(test, root, ymt).findall(f"{items}/Item"):
            found.add((kind, number(e, id + "ID"), number(e, id + "ExpressionIndex"), number(e, id + "VarIndex")))
    return found


def mods(test, root, ymt):
    doc = xml(test, root, ymt)
    props = {int(i.find("propId").get("value")): i.findtext("expressionMods").split() for i in doc.findall("propInfo/aPropMetaData/Item") if i.find("anchorId").get("value") == "0"}
    feet = {int(i.find("pedXml_drawblIdx").get("value")): i.findtext("pedXml_expressionMods").split() for i in doc.findall("compInfos/Item") if i.find("pedXml_compIdx").get("value") == "6"}
    return props, feet


def renamed(first, into, name):
    shutil.copytree(first, into)
    word = re.compile(r"(?<=[>_])creature(?=[<.^_]|$)")
    for f in sorted(into.rglob("*")):
        if f.is_file():
            if f.suffix in (".meta", ".lua"):
                f.write_text(word.sub(name, f.read_text(encoding="utf8")), encoding="utf8")
            if f.suffix == ".ytd":
                f.write_bytes(f.read_bytes() + b"\0")
            f.rename(f.with_name(word.sub(name, f.name)))
    return into


class CreatureMetadata(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="purefx-creature-")
        self.root = Path(self.tmp.name)
        src = fixtures(self.root / "src")
        self.test, self.a = src / "testpack", src / "creaturepack"
        self.b = renamed(self.a, src / "creature2pack", "creature2")

    def tearDown(self):
        self.tmp.cleanup()

    def optimise(self, packs, name, layout=None):
        out = self.root / "project" / name
        job = {"packs": [str(p) for p in packs], "out": str(out), "outName": "all", "combine": True, "checkFiles": False, "fixParts": False, "fixMipmaps": False,
               "fixWeights": False, "gameBuild": 3570, "layout": str(layout or self.root / "project" / "none.json")}
        r = run_engine("optimise", write_json(self.root / f"{name}.json", job))
        self.assertEqual(r.returncode, 0, r.stdout[-2000:] + r.stderr[-2000:])
        return out / "all"

    def creature_of(self, pack, meta):
        return ET.parse(pack / meta).getroot().findtext("creatureMetaData").strip()

    def check(self, pack, hats, heels, female_heels, name="all"):
        stream = pack / "stream"
        self.assertEqual(sorted(f.name for f in stream.glob("mp_creaturemetadata_*")), [f"mp_creaturemetadata_f_{name}.ymt", f"mp_creaturemetadata_m_{name}.ymt"])
        self.assertEqual(self.creature_of(pack, f"mp_m_freemode_01_{name}_m1.meta"), f"mp_creaturemetadata_m_{name}")
        self.assertEqual(self.creature_of(pack, f"mp_f_freemode_01_{name}_f1.meta"), f"mp_creaturemetadata_f_{name}")
        male = entries(self, self.root, stream / f"mp_creaturemetadata_m_{name}.ymt")
        self.assertEqual(male, {ANY + (-1,)} | {HAT + (i,) for i in hats} | {HEEL + (i,) for i in heels})
        self.assertEqual(entries(self, self.root, stream / f"mp_creaturemetadata_f_{name}.ymt"), {HEEL + (i,) for i in female_heels})
        props, feet = mods(self, self.root, stream / f"mp_m_freemode_01_{name}_m1.ymt")
        for i in hats:
            self.assertEqual(props[i][0], "-0.6", i)
        for i in heels:
            self.assertEqual(feet[i][4], "0.08", i)
        self.assertEqual([props[i][0] for i in props if i not in hats], ["0"] * (len(props) - len(hats)))
        self.assertEqual([feet[i][4] for i in feet if i not in heels], ["0"] * (len(feet) - len(heels)))

    def test_combine_keeps_hair_cut_and_heel_at_their_new_numbers(self):
        pack = self.optimise([self.test, self.a, self.b], "plain")
        self.check(pack, hats=[2, 4], heels=[1, 3], female_heels=[0, 1])
        flags = (pack.parent / "flags.json").read_text(encoding="utf8")
        self.assertIn("mp_creaturemetadata_m_unused.ymt is creature metadata that no collection names: left out", flags)
        self.assertIn("plus one creature metadata file", flags)

    def test_locked_layout_keeps_them_when_packs_are_reordered(self):
        first = self.optimise([self.test, self.a, self.b], "first")
        layout = self.root / "project" / "layout.json"
        layout.write_bytes((first.parent / "layout.json").read_bytes())
        again = self.optimise([self.b, self.test, self.a], "again", layout)
        self.check(again, hats=[2, 4], heels=[1, 3], female_heels=[0, 1])

    def test_pack_without_creature_metadata_names_none(self):
        pack = self.optimise([self.test], "none")
        self.assertEqual(list((pack / "stream").glob("mp_creaturemetadata_*")), [])
        self.assertFalse(self.creature_of(pack, "mp_m_freemode_01_all_m1.meta"))

    def test_import_carries_them_and_adds_more_later(self):
        into = self.root / "project" / "added"

        def run(source):
            r = run_engine("import", write_json(self.root / "job.json", {"sources": [str(source)], "into": str(into), "gender": "auto"}))
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            return read_json(into / "import_report.json")

        report = run(self.a)
        self.check(into, hats=[1], heels=[1], female_heels=[0], name="added")
        self.assertIn("creature metadata (hair cuts, heels) that no added collection names: not carried over",
                      [s["reason"] for s in report["skipped"] if s["from"].endswith("mp_creaturemetadata_m_unused.ymt")])
        run(self.b)
        self.check(into, hats=[1, 3], heels=[1, 3], female_heels=[0, 1], name="added")


if __name__ == "__main__":
    main()

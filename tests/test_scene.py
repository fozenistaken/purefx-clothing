import json
import struct
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import local_config, main, run_engine, write_json
from test_views import top_pack

SIZES = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}
BYTES = {5121: ("B", 1), 5125: ("I", 4), 5126: ("f", 4)}


def read_glb(path):
    data = path.read_bytes()
    magic, version, length = struct.unpack_from("<4sII", data, 0)
    json_len, json_kind = struct.unpack_from("<I4s", data, 12)
    doc = json.loads(data[20:20 + json_len])
    bin_len, bin_kind = struct.unpack_from("<I4s", data, 20 + json_len)
    body = data[28 + json_len:]
    assert (magic, version, length) == (b"glTF", 2, len(data))
    assert (json_kind, bin_kind, bin_len) == (b"JSON", b"BIN\0", len(body))
    return doc, body


def values(doc, body, index):
    a = doc["accessors"][index]
    letter, size = BYTES[a["componentType"]]
    n = SIZES[a["type"]]
    flat = struct.unpack_from(f"<{a['count'] * n}{letter}", body, doc["bufferViews"][a["bufferView"]]["byteOffset"])
    return [flat[i:i + n] for i in range(0, len(flat), n)]


def matrix(t, q):
    x, y, z, w = q
    return [[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w), t[0]],
            [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w), t[1]],
            [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y), t[2]], [0, 0, 0, 1]]


def times(a, b):
    return [[sum(a[r][k] * b[k][c] for k in range(4)) for c in range(4)] for r in range(4)]


def joint_matrices(doc, body, anim=None, at=0.0):
    nodes = [dict(n) for n in doc["nodes"]]
    if anim:
        clip = next(a for a in doc["animations"] if a["name"] == anim)
        for c in clip["channels"]:
            keys = values(doc, body, clip["samplers"][c["sampler"]]["output"])
            nodes[c["target"]["node"]][c["target"]["path"]] = keys[round(at * (len(keys) - 1))]
    world = {}

    def walk(i, parent):
        world[i] = times(parent, matrix(nodes[i].get("translation", (0, 0, 0)), nodes[i].get("rotation", (0, 0, 0, 1))))
        for c in nodes[i].get("children", []):
            walk(c, world[i])

    skin = doc["skins"][0]
    walk(skin["skeleton"], matrix((0, 0, 0), (0, 0, 0, 1)))
    inverse = values(doc, body, skin["inverseBindMatrices"])
    return [times(world[j], [[inverse[k][c * 4 + r] for c in range(4)] for r in range(4)]) for k, j in enumerate(skin["joints"])]


def skinned(doc, body, node, joints, step):
    at = doc["meshes"][node["mesh"]]["primitives"][0]["attributes"]
    p, j, w = (values(doc, body, at[k])[::step] for k in ("POSITION", "JOINTS_0", "WEIGHTS_0"))
    for pos, joint, weight in zip(p, j, w):
        assert sum(weight) == 255
        v = (*pos, 1)
        yield [sum(weight[k] / 255 * sum(joints[joint[k]][r][c] * v[c] for c in range(4)) for k in range(4)) for r in range(3)]


class SceneTest(unittest.TestCase):
    def test_animated(self):
        cfg = local_config()
        with tempfile.TemporaryDirectory(prefix="purefx-anim-") as tmp:
            tmp = Path(tmp)
            key = top_pack(cfg, tmp / "pack" / "stream")
            out = tmp / "project" / "_scene" / "a.glb"
            names = ["walk", "run", "crouch", "sit", "handsup", "aim", "jump"]

            def run(**change):
                job = {"gender": "m", "gta": cfg["gta"], "gameBuild": cfg["gameBuild"], "packs": [str(tmp / "pack")], "poses": cfg["poses"], "out": str(out),
                       "wear": [{"key": key, "texture": 0}, {"key": "m:base:p0:2", "texture": 0}]}
                job.update(change)
                return run_engine("scene", write_json(tmp / "job.json", job))

            r = run()
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            still, still_body = read_glb(out)
            r = run(animated=True, anims=names)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            doc, body = read_glb(out)
            self.assertEqual([a["name"] for a in doc["animations"]], names)
            self.assertEqual(set(doc["extras"]["anims"]), set(names))
            self.assertEqual(doc["extras"]["anims"]["walk"], "move_m@generic/walk")
            parts = [n for n in doc["nodes"] if "mesh" in n]
            self.assertEqual([n["name"] for n in parts], [n["name"] for n in still["nodes"]])
            self.assertTrue(any(n["name"].startswith("p0|") for n in parts))

            rest = joint_matrices(doc, body)
            for n, flat in zip(parts, still["nodes"]):
                at = still["meshes"][flat["mesh"]]["primitives"][0]["attributes"]["POSITION"]
                for a, b in zip(skinned(doc, body, n, rest, 23), values(still, still_body, at)[::23]):
                    self.assertLess(max(abs(x - y) for x, y in zip(a, b)), 0.0015, n["name"])

            for anim in names:
                for phase in (0.0, 0.35, 0.8, 1.0):
                    joints = joint_matrices(doc, body, anim, phase)
                    moved = 0
                    for n in parts:
                        at = doc["meshes"][n["mesh"]]["primitives"][0]["attributes"]
                        before = values(doc, body, at["POSITION"])[::97]
                        after = list(skinned(doc, body, n, joints, 97))
                        for a in after:
                            self.assertLess(max(abs(x) for x in a), 1.6, (anim, phase, n["name"]))
                        for (p, q), (u, v) in zip(zip(before, before[1:]), zip(after, after[1:])):
                            was, now = (sum((x - y) ** 2 for x, y in zip(*pair)) ** 0.5 for pair in ((p, q), (u, v)))
                            if was < 0.03:
                                self.assertLess(now, was + 0.12, (anim, phase, n["name"]))
                        moved += sum(max(abs(x - y) for x, y in zip(a, b)) > 0.02 for a, b in zip(after, skinned(doc, body, n, rest, 97)))
                    self.assertGreater(moved, 10, (anim, phase))
            hand = next(i for i, n in enumerate(doc["nodes"]) if n["name"] == "RB_L_ForeArmRoll")
            walk = next(a for a in doc["animations"] if a["name"] == "walk")
            self.assertIn(hand, [c["target"]["node"] for c in walk["channels"]])

            r = run(animated=True, anims=["dance"])
            self.assertEqual(r.returncode, 3, r.stdout + r.stderr)
            self.assertIn("not an animation: dance", r.stdout)

    def test_scene(self):
        cfg = local_config()
        with tempfile.TemporaryDirectory(prefix="purefx-scene-") as tmp:
            tmp = Path(tmp)
            key = top_pack(cfg, tmp / "pack" / "stream")
            out = tmp / "project" / "_scene" / "a.glb"

            def run(**change):
                job = {"gender": "m", "gta": cfg["gta"], "gameBuild": cfg["gameBuild"], "packs": [str(tmp / "pack")],
                       "poses": cfg["poses"], "pose": "idle", "fill": "default", "out": str(out),
                       "wear": [{"key": key, "texture": 0}, {"key": "m::3:15", "texture": 0}, {"key": "m::8:15", "texture": 0}]}
                job.update(change)
                return run_engine("scene", write_json(tmp / "job.json", job))

            r = run()
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            self.assertEqual([l for l in r.stdout.splitlines() if l.startswith(("scene", "done"))], [f"scene: {out}", "done"])
            doc, body = read_glb(out)
            names = {n["name"] for n in doc["nodes"]}
            self.assertIn(f"11|{key}", names)
            self.assertIn("3|m:base:3:15", names)
            slots = {n.split("|")[0] for n in names}
            self.assertTrue({"0", "3", "4", "6", "11"} <= slots, slots)
            for a in doc["accessors"]:
                view = doc["bufferViews"][a["bufferView"]]
                self.assertLessEqual(a["count"] * SIZES[a["type"]] * 4, view["byteLength"])
                self.assertLessEqual(view["byteOffset"] + view["byteLength"], len(body))
            tall = [a for a in doc["accessors"] if "min" in a]
            height = max(a["max"][1] for a in tall) - min(a["min"][1] for a in tall)
            self.assertTrue(1.6 < height < 2.1, height)
            for m in doc["meshes"]:
                p = m["primitives"][0]
                indices = doc["accessors"][p["indices"]]
                view = doc["bufferViews"][indices["bufferView"]]
                top = max(struct.unpack_from(f"<{indices['count']}I", body, view["byteOffset"]))
                self.assertLess(top, doc["accessors"][p["attributes"]["POSITION"]]["count"])
            self.assertTrue(doc["images"])
            for image in doc["images"]:
                view = doc["bufferViews"][image["bufferView"]]
                self.assertEqual(body[view["byteOffset"]:view["byteOffset"] + 4], b"RIFF")

            r = run(fill="none", wear=[{"key": key, "texture": 0}])
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            doc, _ = read_glb(out)
            self.assertEqual({n["name"].split("|")[0] for n in doc["nodes"]}, {"0", "11"})

            match = tmp / "project" / "fit" / "match_m.json"
            coll, index = key.split(":")[1], key.split(":")[3]
            write_json(match, {"tops": {f"{coll.lower()}:{index}": {"a": ["", 4], "s": {"t": ["", 0]}, "ta": ["", 8]}}, "hide": {}})
            self.assertEqual(run(wear=[{"key": key, "texture": 0}]).returncode, 0)
            names = {n["name"] for n in read_glb(out)[0]["nodes"]}
            self.assertIn("3|m:base:3:8", names)
            self.assertIn("8|m:base:8:0", names)

            for wear in ([{"key": "m:nothing:11:0", "texture": 0}], [{"key": key, "texture": 25}], [{"key": "f:base:11:0", "texture": 0}]):
                r = run(wear=wear)
                self.assertEqual(r.returncode, 3, r.stdout + r.stderr)
                self.assertIn("error: ", r.stdout)


if __name__ == "__main__":
    main()

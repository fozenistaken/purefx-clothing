import base64
import hashlib
import json
import re
import shutil
import sys
from pathlib import Path

SITE = Path(__file__).resolve().parent
ROOT = SITE.parent
RESOURCE = ROOT / "resource" / "purefx_wardrobe"
INLINE = re.compile(r"<script(?![^>]*\ssrc=)[^>]*>(.*?)</script>", re.S)
PART = {"under": "8", "tops": "11", "legs": "4", "shoes": "6", "vests": "9", "bags": "5", "chains": "7", "masks": "1", "hats": "p0",
        "glasses": "p1", "ears": "p2", "watches": "p6", "bracelets": "p7"}
PREFIX = {"under": "accs", "tops": "jbib", "legs": "lowr", "shoes": "feet", "vests": "task", "bags": "hand", "chains": "teef", "masks": "berd",
          "hats": "p_head", "glasses": "p_eyes", "ears": "p_ears", "watches": "p_lwrist", "bracelets": "p_rwrist"}


def policy(html):
    hashes = " ".join(f"'sha256-{base64.b64encode(hashlib.sha256(s.encode()).digest()).decode()}'" for s in INLINE.findall(html))
    return ("default-src 'none'; script-src 'self' " + hashes + "; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; "
            "font-src 'self'; connect-src 'self' blob:; frame-src 'self'; base-uri 'none'; form-action 'none'")


def page(path, before=None, scripts=""):
    html = path.read_bytes().decode("utf8").replace("\r\n", "\n")
    if before:
        if html.count(before) != 1:
            raise SystemExit(f"{path.name}: {before} is not there once")
        html = html.replace(before, scripts + before)
    head = f'<head>\n<meta http-equiv="Content-Security-Policy" content="{policy(html)}">\n<meta name="referrer" content="no-referrer">'
    path.write_bytes(html.replace("<head>", head, 1).encode("utf8"))


def copy(src, dst):
    shutil.copytree(src, dst, dirs_exist_ok=True)


def pieces(clothes):
    out, files = {}, []
    for g, cats in clothes.items():
        for cat, rows in cats.items():
            for coll, li, name, colours in rows:
                folder = coll or "base"
                out[f"{g}:{folder}:{PART[cat]}:{li}"] = {"label": name, "colours": {str(t): {"main": c} for t, c in enumerate(colours)}}
                for t in range(len(colours)):
                    file = f"{g}/{folder}/{PREFIX[cat]}_{li:03d}_{chr(97 + t)}.webp"
                    if not (SITE / "pics" / file).is_file():
                        raise SystemExit(f"no picture: {file}")
                    files.append(file)
    return out, files


def build(out):
    shutil.rmtree(out, ignore_errors=True)
    copy(SITE / "src", out)
    copy(SITE / "thumbs", out / "thumbs")
    clothes = json.loads((SITE / "clothes.json").read_text(encoding="utf8"))
    ped = json.loads((SITE / "ped.json").read_text(encoding="utf8"))
    copy(SITE / "ped", out / "ped")
    data = [("CLOTHES", clothes), ("PED", ped)]
    (out / "data.js").write_text("".join(f"window.{k} = {json.dumps(v, separators=(',', ':'))};\n" for k, v in data), encoding="utf8")
    shutil.copy(ROOT / "docs" / "images" / "brand" / "purefx-on-dark.svg", out / "logo.svg")

    game = out / "game"
    copy(RESOURCE / "html", game / "html")
    copy(RESOURCE / "locales", game / "locales")
    copy(SITE / "pics", game / "html" / "pics")
    extra, files = pieces(clothes)
    (game / "data").mkdir()
    (game / "data" / "script_data.json").write_text(json.dumps({"version": 1, "pieces": extra}), encoding="utf8")
    files += sorted(p.relative_to(SITE / "pics").as_posix() for p in (SITE / "pics").rglob("hair_*.webp"))
    (game / "html" / "pics" / "index.json").write_text(json.dumps(files), encoding="utf8")
    for sub, first in (("index.html", "app.js"), ("store/index.html", "store.js"), ("admin/index.html", "core.js"), ("inventory/index.html", "inventory.js"),
                       ("creator/index.html", "nui-instant.js")):
        up = "../" * sub.count("/") + "../../"
        page(game / "html" / sub, f'<script src="{first}">', f'<script src="{up}shim.js"></script>\n')
    for name in ("relay.html", "relay.js", "connect-qb.js"):
        (game / "html" / "inventory" / name).unlink()

    app = out / "app"
    copy(ROOT / "app" / "ui", app)
    copy(SITE / "thumbs", app / "picks")
    page(app / "index.html", '<script src="app.js">', '<script src="../data.js"></script>\n<script src="../app-shim.js"></script>\n')
    for name in ("index.html", "play.html", "ox.html"):
        page(out / name)


if __name__ == "__main__":
    build(Path(sys.argv[1]).resolve())

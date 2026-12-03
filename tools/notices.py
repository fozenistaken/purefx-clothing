import json
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
LICENSE_FILE = re.compile(r"^(licen[cs]e|copying|notice|third-party-notices|unlicense)", re.IGNORECASE)
TARGET = "x86_64-pc-windows-msvc"
MIT = """Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE."""
SHARPDX = "Copyright (c) 2010-2014 SharpDX - Alexandre Mutel"
OTHERS = [
    ("CodeWalker.Core", "dexyfex", "no license published; included with the author's permission; see LICENSE-EXCEPTION.md", "https://github.com/dexyfex/CodeWalker", ["third_party/src/Notice.txt"]),
    ("DirectXTex (texconv.exe)", "Copyright (c) Microsoft Corporation.", "MIT", "https://github.com/microsoft/DirectXTex", []),
    ("Velopack (installer and Update.exe)", "Copyright (c) Velopack Ltd.", "MIT", "https://github.com/velopack/velopack", []),
    ("three.js", "Copyright (c) three.js authors", "MIT", "https://threejs.org", ["app/ui/vendor/three/LICENSE"]),
    ("Poppins", "The Poppins Project Authors", "OFL-1.1", "https://github.com/itfoundry/Poppins", ["app/ui/fonts/OFL.txt"]),
    ("Geist", "The Geist Project Authors", "OFL-1.1", "https://github.com/vercel/geist-font", ["resource/purefx_wardrobe/html/fonts/OFL.txt"]),
    ("Archivo", "The Archivo Project Authors", "OFL-1.1", "https://github.com/Omnibus-Type/Archivo", ["resource/purefx_wardrobe/html/admin/OFL.txt"]),
    ("Icons", "see the list", "MIT", "https://iconify.design", ["resource/purefx_wardrobe/html/ICONS.txt", "resource/purefx_wardrobe/html/admin/ICONS.txt"]),
]


def clean(path):
    return path.read_text(encoding="utf-8-sig", errors="replace").replace("\r\n", "\n").strip()


def texts(folder):
    return [clean(f) for f in sorted(folder.iterdir()) if f.is_file() and LICENSE_FILE.match(f.name)]


def rust():
    out = subprocess.run(["cargo", "metadata", "--format-version", "1", "--locked", "--filter-platform", TARGET],
                         cwd=ROOT / "app", capture_output=True, check=True).stdout
    meta = json.loads(out)
    packages = {p["id"]: p for p in meta["packages"]}
    nodes = {n["id"]: n for n in meta["resolve"]["nodes"]}
    todo, seen = [meta["resolve"]["root"]], set()
    while todo:
        node = todo.pop()
        if node in seen:
            continue
        seen.add(node)
        todo += [d["pkg"] for d in nodes[node]["deps"] if any(k["kind"] is None for k in d["dep_kinds"])]
    for p in sorted((packages[i] for i in seen if i != meta["resolve"]["root"]), key=lambda p: p["name"]):
        folder = Path(p["manifest_path"]).parent
        yield f"{p['name']} {p['version']}", ", ".join(re.sub(r"\s*<.*?>", "", a) for a in p["authors"]), p["license"] or "see below", p["repository"] or "", texts(folder)


def nuget():
    assets = json.loads((ROOT / "engine" / "obj" / "project.assets.json").read_text(encoding="utf8"))
    stores = [Path(f) for f in assets["packageFolders"]]
    wanted = {name: lib["path"] for name, lib in assets["libraries"].items() if lib["type"] == "package"}
    for framework in assets["project"]["frameworks"].values():
        for d in framework.get("downloadDependencies", []):
            if d["name"].startswith("Microsoft.NETCore.App.Runtime.win-x64"):
                version = d["version"].strip("[]").split(",")[0]
                wanted[f"{d['name']}/{version}"] = f"{d['name'].lower()}/{version}"
    for name, rel in sorted(wanted.items()):
        folder = next((s / rel for s in stores if (s / rel).is_dir()), None)
        if folder is None:
            raise SystemExit(f"package not found: {rel}")
        meta = ET.parse(next(folder.glob("*.nuspec"))).getroot()[0]
        get = lambda tag: next((e.text or "" for e in meta if e.tag.endswith("}" + tag)), "")
        sharpdx = name.startswith("SharpDX")
        license = "MIT" if sharpdx else get("license") or get("licenseUrl")
        yield name.replace("/", " "), SHARPDX if sharpdx else get("copyright") or get("authors"), license, get("projectUrl"), texts(folder)


def main(out):
    parts = ["# Parts PureFX uses\n\nPureFX itself is under GPL-3.0 (`LICENSE`). These parts belong to others.\n"]
    for title, rows in (("Bundled", OTHERS), ("Engine (NuGet)", nuget()), ("App (Rust crates)", rust())):
        parts.append(f"\n## {title}\n")
        for name, who, license, url, found in rows:
            found = [f if title != "Bundled" else clean(ROOT / f) for f in found]
            parts.append(f"\n### {name}\n\n{who}\n\nLicense: {license}. {url}\n")
            if not found and license == "MIT":
                found = [MIT]
            parts += [f"\n```text\n{t}\n```\n" for t in found]
    Path(out).write_bytes("".join(parts).encode("utf8"))


if __name__ == "__main__":
    main(sys.argv[1])

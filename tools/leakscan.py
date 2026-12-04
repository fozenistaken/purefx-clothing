import os
import re
import sys
from pathlib import Path

SKIP_DIRS = {"target", "bin", "obj", "third_party", ".git", "node_modules", "dist", "__pycache__"}
BINARY_SUFFIXES = {
    ".ttf", ".woff", ".woff2", ".webp", ".png", ".jpg", ".jpeg", ".gif", ".ico", ".dll", ".exe", ".pdb",
    ".zip", ".gz", ".ydd", ".ytd", ".ymt", ".dylib", ".bin",
}

IGNORE_MARK = "leakscan:ignore"
DRIVE_PATH = re.compile(r"(?<![A-Za-z0-9_])[A-Za-z]:[\\/]")
USERS_PATH = re.compile(r"[A-Za-z]:(?:\\{1,2}|/)Users(?:\\{1,2}|/)", re.IGNORECASE)
EMAIL = re.compile(r"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+\.[A-Za-z]{2,}")
BUILD_MACHINES = r"(?:D:\\a\\_work|C:\\__w|C:\\Projects\\BCnEncoder(?:\.NET)?)\\"  # leakscan:ignore
BUILT_PATH = re.compile(rf"(?<![A-Za-z0-9])(?!{BUILD_MACHINES})[A-Za-z]:\\(?:[\w. -]+\\)+[\w. -]+")
WORDS_FILE = Path(os.environ.get("PUREFX_LEAK_WORDS", Path(__file__).with_name("leakwords.local.txt")))


def own_words():
    if not WORDS_FILE.exists():
        return []
    lines = [line.strip() for line in WORDS_FILE.read_text(encoding="utf8").splitlines()]
    return [(f"own word {n}", re.compile(line, re.IGNORECASE)) for n, line in enumerate(lines, 1) if line]


RULES = [("users folder", USERS_PATH), ("email address", EMAIL), *own_words()]


def is_example_in_docs(rel, line):
    return "docs" in rel.parts and "example" in line.lower()


def scan_text(shown, rel, data):
    findings = []
    for number, line in enumerate(data.decode("utf-8", errors="replace").splitlines(), 1):
        if IGNORE_MARK in line:
            continue
        for what, pattern in RULES:
            if pattern.search(line):
                findings.append(f"{shown}:{number}: {what}")
        if DRIVE_PATH.search(line) and not is_example_in_docs(rel, line):
            findings.append(f"{shown}:{number}: drive path")
    return findings


def scan_built(shown, data):
    rules = [("users folder", USERS_PATH), ("built path", BUILT_PATH), *own_words()]
    findings = set()
    for text in (data.decode("latin-1"), data.decode("utf-16-le", "replace"), data[1:].decode("utf-16-le", "replace")):
        for what, pattern in rules:
            findings |= {f"{shown}: {what}: {m.group()[:120]}" for m in pattern.finditer(text) if m.group().isascii()}
    return sorted(findings)


def scan_folder(folder, built=False):
    findings = []
    for path in sorted(folder.rglob("*")):
        rel = path.relative_to(folder)
        if not path.is_file():
            continue
        shown = (Path(folder.name) / rel).as_posix()
        if built:
            findings += scan_built(shown, path.read_bytes())
            continue
        if SKIP_DIRS & set(rel.parts) or path.suffix.lower() in BINARY_SUFFIXES or path.resolve() == WORDS_FILE.resolve():
            continue
        if path.name.endswith(".local.json"):
            continue
        data = path.read_bytes()
        if b"\0" not in data:
            findings += scan_text(shown, rel, data)
    return findings


def main(argv):
    built = "--built" in argv
    folders = [Path(a).resolve() for a in argv if a != "--built"]
    if not folders:
        print("usage: leakscan.py [--built] <folder> [<folder> ...]", file=sys.stderr)
        return 2
    findings = []
    for folder in folders:
        if not folder.is_dir():
            print(f"not a folder: {folder}", file=sys.stderr)
            return 2
        findings += scan_folder(folder, built)
    for line in findings:
        print(line)
    return 1 if findings else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

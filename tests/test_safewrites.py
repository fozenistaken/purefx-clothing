import re
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from enginetest import ROOT, main

UNSAFE = re.compile(r"(?<!Safe)\bFile\.(WriteAllBytes|WriteAllText|WriteAllLines|Copy|OpenWrite)\(|\b(doc|meta|d|od)\.Save\(Path|FileMode\.(Create|Truncate|OpenOrCreate)\b")


class SafeWrites(unittest.TestCase):
    def test_every_write_replaces_the_file(self):
        found = []
        for f in sorted((ROOT / "engine").rglob("*.cs")):
            if "obj" in f.parts or "bin" in f.parts or f.name == "SafeFile.cs":
                continue
            for n, line in enumerate(f.read_text(encoding="utf8").splitlines(), 1):
                if UNSAFE.search(line):
                    found.append(f"{f.name}:{n}: {line.strip()[:120]}")
        self.assertEqual(found, [])


if __name__ == "__main__":
    main()

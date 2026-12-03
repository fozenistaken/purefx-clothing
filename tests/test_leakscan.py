import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SCAN = ROOT / "tools" / "leakscan.py"


def scan(*args, words=None):
    env = {**os.environ, **({"PUREFX_LEAK_WORDS": str(words)} if words else {})}
    return subprocess.run([sys.executable, "-I", str(SCAN), *map(str, args)], capture_output=True, text=True, env=env)


class Leakscan(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.dir = Path(self.tmp.name) / "src"
        self.dir.mkdir()
        self.words = Path(self.tmp.name) / "words.txt"
        self.words.write_text("zebrafish\nMyFolder|my-tools\n")

    def test_flags_each_kind_of_leak(self):
        cases = {
            "drive.cs": 'var p = @"D:\\Stuff\\x";\n',  # leakscan:ignore
            "home.js": "const h = 'C:\\\\Users\\\\bob\\\\x';\n",  # leakscan:ignore
            "home2.js": "const h = 'C:/Users/bob/x';\n",  # leakscan:ignore
            "mail.txt": "write to someone@example.org\n",  # leakscan:ignore
            "slash.js": "const root = 'D:/stuff';\n",  # leakscan:ignore
            "name.txt": "made by Zebrafish\n",
            "msys.sh": "cd /d/MyFolder/my-tools\n",
        }
        for name, text in cases.items():
            (self.dir / name).write_text(text)
        r = scan(self.dir, words=self.words)
        self.assertEqual(r.returncode, 1, r.stdout + r.stderr)
        for name in cases:
            self.assertIn(f"{name}:1:", r.stdout, name)

    def test_works_without_own_words(self):
        (self.dir / "a.txt").write_text("made by Zebrafish\n")
        self.assertEqual(scan(self.dir, words=self.dir / "none.txt").returncode, 0)

    def test_clean_folder_passes(self):
        (self.dir / "a.cs").write_text('var p = Path.Combine(AppContext.BaseDirectory, "data");\nvar r = @"progress:\\d+";\n')
        r = scan(self.dir, words=self.words)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertEqual(r.stdout.strip(), "")

    def test_docs_example_drive_path_allowed(self):
        docs = self.dir / "docs"
        docs.mkdir()
        (docs / "usage.md").write_text("Pick your GTA folder, for example D:\\Games\\GTA V\n")  # leakscan:ignore
        self.assertEqual(scan(self.dir).returncode, 0)

    def test_marked_line_is_ignored(self):
        (self.dir / "t.rs").write_text('let p = r"C:\\Users\\bob\\x.txt"; // leakscan:ignore\nlet q = r"D:\\x";\n')
        r = scan(self.dir)
        self.assertEqual(r.returncode, 1)
        self.assertNotIn("t.rs:1:", r.stdout)
        self.assertIn("t.rs:2:", r.stdout)

    def test_skips_build_output(self):
        out = self.dir / "bin"
        out.mkdir()
        (out / "x.txt").write_text("D:\\Stuff\\x\n")  # leakscan:ignore
        self.assertEqual(scan(self.dir).returncode, 0)

    def test_built_files_are_read_as_bytes(self):
        path = "D:\\Stuff\\target\\main.rs"  # leakscan:ignore
        (self.dir / "a.exe").write_bytes(b"\0\1" + path.encode() + b"\0")
        (self.dir / "b.dll").write_bytes(b"\0" + path.encode("utf-16-le") + b"\0\0")
        (self.dir / "c.dll").write_bytes(b"\0zebrafish\0")
        (self.dir / "d.dll").write_bytes(b"\0/_/engine/Program.cs\0")
        (self.dir / "e.dll").write_bytes(b"\0D:\\a\\_work\\1\\s\\gc.pdb\0")  # leakscan:ignore
        r = scan("--built", self.dir, words=self.words)
        self.assertEqual(r.returncode, 1)
        for name in ("a.exe", "b.dll", "c.dll"):
            self.assertIn(f"src/{name}:", r.stdout)
        self.assertNotIn("d.dll", r.stdout)
        self.assertNotIn("e.dll", r.stdout)

    def test_repo_is_clean(self):
        r = scan(ROOT)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)


if __name__ == "__main__":
    sys.exit(0 if unittest.main(exit=False).result.wasSuccessful() else 1)

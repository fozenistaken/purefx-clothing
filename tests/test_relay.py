import json
import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
BROWSERS = [os.environ.get("PUREFX_BROWSER", ""),
            str(Path(os.environ.get("ProgramFiles(x86)", "")) / "Microsoft" / "Edge" / "Application" / "msedge.exe"),
            str(Path(os.environ.get("ProgramFiles", "")) / "Google" / "Chrome" / "Application" / "chrome.exe")]
REAL = {"1": {"name": "REAL", "slot": 1, "amount": 1}}


def names(shown):
    return {slot: cell["n"] for slot, cell in json.loads(shown).items()}


def check(resource):
    node = os.environ.get("PUREFX_NODE") or shutil.which("node")
    browser = next((b for b in BROWSERS if b and Path(b).exists()), None)
    if not node or not browser:
        raise unittest.SkipTest("needs Node and Edge or Chrome")
    with tempfile.TemporaryDirectory(prefix="purefx-relay-", ignore_cleanup_errors=True) as profile:
        r = subprocess.run([node, str(ROOT / "tests" / "page" / "relay_check.mjs"), str(resource), browser, profile],
                           capture_output=True, text=True, timeout=180)
    line = next((x for x in r.stdout.splitlines() if x.startswith("{")), None)
    if not line:
        raise AssertionError(r.stdout + r.stderr)
    return json.loads(line)


class RelayTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.out = check(ROOT / "resource" / "purefx_wardrobe")

    def test_qb_inventory_gets_the_items(self):
        valid = self.out["valid"]
        self.assertTrue(valid["hello"])
        self.assertEqual(valid["answers"], [{"pfx": 1, "t": "items", "id": 1, "items": REAL}])
        self.assertEqual(valid["calls"], 1)

    def test_unknown_messages_get_nothing(self):
        self.assertEqual((self.out["wrong"]["answers"], self.out["wrong"]["calls"]), ([], 0))

    def test_another_page_gets_nothing(self):
        framed = self.out["framed"]
        self.assertFalse(framed["hello"])
        self.assertEqual((framed["answers"], framed["calls"]), ([], 0))

    def test_a_page_around_qb_inventory_gets_nothing(self):
        self.assertEqual((self.out["around"]["answers"], self.out["around"]["calls"]), ([], 0))

    def test_a_qb_inventory_page_that_is_not_the_parent_gets_nothing(self):
        self.assertEqual((self.out["notParent"]["answers"], self.out["notParent"]["calls"]), ([], 0))

    def test_the_connector_shows_the_items(self):
        self.assertEqual(names(self.out["connector"]["items"]), {"1": "REAL"})
        self.assertEqual(self.out["connector"]["calls"], 1)

    def test_fake_answers_are_not_shown(self):
        self.assertEqual(names(self.out["fakeAnswers"]["items"]), {"1": "REAL"})

    def test_a_swapped_relay_learns_nothing_and_shows_nothing(self):
        swapped = self.out["swapped"]
        self.assertEqual(swapped["leaks"], [])
        self.assertNotIn("EVIL", swapped["result"] or "")


if __name__ == "__main__":
    raise SystemExit(0 if unittest.main(exit=False).result.wasSuccessful() else 1)

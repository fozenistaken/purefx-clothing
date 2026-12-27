import re
import unittest
from pathlib import Path

ENGINE = Path(__file__).resolve().parent.parent / "engine"


class Indices(unittest.TestCase):
    """A model file keeps a part's triangle count apart from the list, and the game draws by the count."""

    def test_a_list_is_never_written_without_its_count(self):
        plain = []
        for file in ENGINE.rglob("*.cs"):
            if {"bin", "obj"} & set(file.relative_to(ENGINE).parts):
                continue
            for number, line in enumerate(file.read_text(encoding="utf-8-sig").splitlines(), 1):
                if re.search(r"\.Indices\s*=[^=]", line) and "void SetIndices(" not in line:
                    plain.append(f"{file.name}:{number}")
        self.assertEqual(plain, [], "use SetIndices")


if __name__ == "__main__":
    unittest.main()

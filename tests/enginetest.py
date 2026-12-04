import json
import os
import subprocess
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
BIN = ROOT / "engine" / "bin" / "Release" / "net10.0"


def engine_exe():
    env = os.environ.get("PUREFX_ENGINE")
    if env:
        return Path(env)
    for exe in sorted(BIN.glob("*purefx-engine.exe")):
        return exe
    raise unittest.SkipTest("engine not built: run dotnet build -c Release in engine")


def run_engine(*args, env=None, timeout=3600):
    return subprocess.run([str(engine_exe()), *map(str, args)], capture_output=True, text=True, encoding="utf8",
                          env=env, timeout=timeout)


def json_lines(result):
    return [json.loads(line) for line in result.stdout.splitlines() if line.startswith("{")]


def read_json(path):
    return json.loads(Path(path).read_text(encoding="utf8"))


def write_json(path, data):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data), encoding="utf8")
    return str(path)


def local_config(name="parity.local.json", env="PUREFX_PARITY_CONFIG", help=""):
    path = Path(os.environ.get(env, ROOT / "tests" / name))
    if not path.exists():
        raise unittest.SkipTest(help or f"local test: needs tests/{name}")
    return read_json(path)


def fixtures_exe():
    built = sorted((ROOT / "tests" / "fixtures" / "bin" / "Release" / "net10.0").glob("*purefx-fixtures.exe"))
    exe = Path(os.environ.get("PUREFX_FIXTURES") or (built[0] if built else "none"))
    if not exe.exists():
        raise unittest.SkipTest("fixtures not built: run dotnet build -c Release in tests/fixtures")
    return exe


def fixtures(into):
    r = subprocess.run([str(fixtures_exe()), str(into)], capture_output=True, text=True, timeout=300)
    if r.returncode != 0:
        raise AssertionError(r.stdout + r.stderr)
    return Path(into)


def main():
    raise SystemExit(0 if unittest.main(module="__main__", exit=False).result.wasSuccessful() else 1)

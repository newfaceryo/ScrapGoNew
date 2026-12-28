"""Create a portable Windows archive from a tested build. No private tables or logs."""
from pathlib import Path
import argparse
import hashlib
import zipfile

ROOT = Path(__file__).resolve().parents[1]
BUILD = ROOT / "Artifacts/Windows"
DEFAULT = ROOT / "Artifacts/ScrapGo-Windows-x64-Laplace.zip"
FILES = ("ScrapGo.exe", "TuanjiePlayer.dll", "TuanjieCrashHandler64.exe")
DIRS = ("MonoBleedingEdge", "ScrapGo_Data")
HELP = (ROOT / "Docs/Playtest.md").read_text(encoding="utf-8-sig")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, default=DEFAULT)
    args = parser.parse_args()
    files = [BUILD / name for name in FILES]
    for folder in DIRS:
        path = BUILD / folder
        if not path.is_dir():
            parser.error(f"Missing runtime directory {folder}")
        files.extend(f for f in sorted(path.rglob("*")) if f.is_file())
    if not (BUILD / "ScrapGo_Data/level0").is_file():
        parser.error("Missing player scene")
    for f in files:
        if not f.is_file() or not f.resolve().is_relative_to(BUILD.resolve()):
            parser.error(f"Missing or external file: {f}")
        if f.suffix.lower() in {".log", ".pdb", ".pfx", ".key", ".sgr"}:
            parser.error(f"Unexpected file: {f}")
    if args.out.exists():
        parser.error("Output already exists. Specify a new --out name to keep the previous build.")
    with zipfile.ZipFile(args.out, "x", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
        for f in files:
            archive.write(f, f.relative_to(BUILD).as_posix())
        archive.writestr("StartHere.txt", HELP.encode("utf-8-sig"))
    with zipfile.ZipFile(args.out) as archive:
        bad = archive.testzip()
        if bad:
            raise ValueError("Archive verification failed: " + bad)
        if len(archive.namelist()) != len(files) + 1:
            raise ValueError("Unexpected file count")
    print(f"PASS {len(files)} runtime files + StartHere.txt")
    print("SHA-256", hashlib.sha256(args.out.read_bytes()).hexdigest())


if __name__ == "__main__":
    main()

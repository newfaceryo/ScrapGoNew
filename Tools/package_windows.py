"""Create a portable Windows archive from a tested build. No private tables or logs."""
from pathlib import Path
import argparse
import hashlib
import zipfile

ROOT = Path(__file__).resolve().parents[1]
BUILD = ROOT / "Artifacts/Windows"
DEFAULT = ROOT / "Artifacts/ScrapGo-Windows-x64.zip"
FILES = ("ScrapGo.exe", "TuanjiePlayer.dll", "TuanjieCrashHandler64.exe")
DIRS = ("MonoBleedingEdge", "ScrapGo_Data")
HELP = """ScrapGo Windows 试玩版

请完整解压到一个文件夹，再打开 ScrapGo.exe。请保留旁边的 DLL 和两个数据目录。

人机练习
先点“推荐排法”，再点“锁定出牌”。也可以先选技能和目标，再自己排满六格。
红胜绿，绿胜蓝，蓝胜红。普通牌可用两次，第二次基础攻击力为 70%。
宝具需要 100% NP，占准备和释放两格。输掉比色后若仍有资格，也能释放。
在战报页看每格出手顺序和详细事件，点击“下一回合”继续。

本机双人
启动两份程序，一份点击“同机开房”，另一份点击“加入对局”。
分别选择并锁定计划。当前版本只使用同一台电脑的回环连接，无需外部服务器。
不支持跨设备邀请、断线重连、账号或排位。

项目仓库 https://github.com/newfaceryo/ScrapGoNew
"""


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

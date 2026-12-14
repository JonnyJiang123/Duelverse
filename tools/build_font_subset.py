#!/usr/bin/env python3
"""Builds the Android CJK subset from project text, card DB and UI sources."""

from __future__ import annotations

import argparse
import os
import sqlite3
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_SOURCE = ROOT / "client/UnityProject/Assets/Game/UI/Resources/Fonts/NotoSansSC-Regular.otf"
DEFAULT_OUTPUT = ROOT / "client/UnityProject/Assets/Game/UI/Resources/Fonts/NotoSansSC-Subset.otf"
TEXT_SUFFIXES = {".cs", ".json", ".md", ".txt", ".lua", ".ydk", ".asset"}
SKIP_DIRS = {"Library", ".git", "Builds", "obj", "bin", "Temp", "Logs"}


def collect_characters() -> set[str]:
    characters: set[str] = set()
    for root, dirs, files in os.walk(ROOT):
        dirs[:] = [name for name in dirs if name not in SKIP_DIRS]
        for name in files:
            path = Path(root) / name
            if path.suffix not in TEXT_SUFFIXES:
                continue
            if path == DEFAULT_OUTPUT:
                continue
            try:
                text = path.read_text(encoding="utf-8", errors="ignore")
            except OSError:
                continue
            characters.update(ch for ch in text if "\u4e00" <= ch <= "\u9fff")
    for database in ROOT.glob("content/**/*.db"):
        try:
            connection = sqlite3.connect(database)
            tables = {row[0] for row in connection.execute(
                "select name from sqlite_master where type='table'")}
            for table in tables:
                for row in connection.execute(f'select * from "{table}"'):
                    for value in row:
                        if isinstance(value, str):
                            characters.update(ch for ch in value if "\u4e00" <= ch <= "\u9fff")
            connection.close()
        except sqlite3.Error as error:
            print(f"warning: skipped {database}: {error}", file=sys.stderr)
    return characters


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--source", type=Path, default=DEFAULT_SOURCE)
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--require-pyftsubset", action="store_true")
    args = parser.parse_args()
    if not args.source.exists():
        raise SystemExit(f"missing source font: {args.source}")
    characters = collect_characters()
    with tempfile.NamedTemporaryFile("w", encoding="utf-8", suffix=".txt", delete=False) as handle:
        handle.write("".join(sorted(characters)))
        text_path = Path(handle.name)
    command = [
        sys.executable, "-m", "fontTools.subset", str(args.source),
        f"--output-file={args.output}",
        f"--text-file={text_path}",
        "--unicodes=U+0020-007E,U+00A0-00FF,U+2000-206F,U+3000-303F,U+FF00-FFEF",
        "--layout-features=*", "--glyph-names", "--symbol-cmap", "--legacy-cmap",
        "--notdef-glyph", "--notdef-outline", "--recommended-glyphs",
        "--name-IDs=*", "--name-legacy", "--name-languages=*",
    ]
    try:
        subprocess.run(command, check=True)
    except (subprocess.CalledProcessError, ModuleNotFoundError) as error:
        if args.require_pyftsubset:
            raise
        print(f"font subset build failed: {error}", file=sys.stderr)
        return 1
    finally:
        text_path.unlink(missing_ok=True)
    print(f"FONT_SUBSET chars={len(characters)} output={args.output} bytes={args.output.stat().st_size}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

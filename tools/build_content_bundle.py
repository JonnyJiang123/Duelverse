#!/usr/bin/env python3
"""Builds StreamingAssets/Duelverse/content-bundle.zip and content-manifest.json."""

from __future__ import annotations

import argparse
import hashlib
import json
import shutil
import subprocess
import tempfile
import zipfile
from datetime import datetime, timezone
from pathlib import Path

SCHEMA_VERSION = 1


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def git_value(repository: Path, *args: str) -> str:
    try:
        return subprocess.check_output(["git", *args], cwd=repository, text=True).strip()
    except (OSError, subprocess.CalledProcessError):
        return ""


def collect(content: Path, repository: Path) -> list[tuple[Path, str]]:
    entries: list[tuple[Path, str]] = []
    pack = content / "packs" / "astral_genesis"
    shared = content / "shared" / "ignis"
    if not pack.is_dir():
        raise SystemExit(f"Missing built-in pack: {pack}")
    if not shared.is_dir():
        raise SystemExit(f"Missing shared scripts: {shared}")
    for source in sorted(pack.rglob("*")):
        if source.is_file() and not source.name.startswith("."):
            entries.append((source, source.relative_to(content).as_posix()))
    for source in sorted(shared.rglob("*")):
        if source.is_file() and not source.name.startswith("."):
            entries.append((source, source.relative_to(content).as_posix()))
    notice = repository / "THIRD_PARTY_NOTICES.md"
    if notice.is_file():
        entries.append((notice, "notices/THIRD_PARTY_NOTICES.md"))
    notice_files = [
        (repository / "LICENSE", "notices/Duelverse-LICENSE-AGPL-3.0-or-later.txt"),
        (repository / "engine/windbot-ignite/LICENSE", "notices/WindBot-Ignite-LICENSE.txt"),
        (repository / "engine/windbot-ignite/COPYING", "notices/WindBot-Ignite-COPYING.txt"),
        (repository / "engine/ocgcore/COPYING", "notices/AGPL-3.0.txt"),
        (repository / "engine/ocgcore/LICENSE", "notices/ocgcore-LICENSE.txt"),
        (repository / "client/UnityProject/Assets/Game/UI/Resources/Fonts/NotoSansSC-OFL.txt",
         "notices/NotoSansSC-OFL.txt"),
    ]
    for source, archive_path in notice_files:
        if source.is_file():
            entries.append((source, archive_path))
    third_party = repository / "third_party"
    if third_party.is_dir():
        for source in sorted(third_party.rglob("*")):
            if source.is_file() and not source.name.startswith("."):
                entries.append((source, "notices/third_party/" + source.relative_to(third_party).as_posix()))
    return entries


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--repository", type=Path, default=Path(__file__).resolve().parents[1])
    parser.add_argument("--content", type=Path)
    parser.add_argument("--output", type=Path)
    parser.add_argument("--version", default="")
    args = parser.parse_args()

    repository = args.repository.resolve()
    content = (args.content or repository / "content").resolve()
    output = (args.output or repository / "client/UnityProject/Assets/StreamingAssets/Duelverse").resolve()
    entries = collect(content, repository)
    if not entries:
        raise SystemExit("No content files found.")

    output.mkdir(parents=True, exist_ok=True)
    bundle_path = output / "content-bundle.zip"
    manifest_path = output / "content-manifest.json"
    temporary = Path(tempfile.mkdtemp(prefix="duelverse-content-"))
    try:
        staged_bundle = temporary / "content-bundle.zip"
        records = []
        with zipfile.ZipFile(staged_bundle, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for source, archive_path in entries:
                archive.write(source, archive_path)
                records.append({
                    "path": archive_path,
                    "bytes": source.stat().st_size,
                    "sha256": sha256(source),
                })
        bundle_digest = sha256(staged_bundle)
        bundle_size = staged_bundle.stat().st_size
        git_sha = git_value(repository, "rev-parse", "--short", "HEAD") or "unknown"
        git_status = git_value(repository, "status", "--porcelain")
        version = args.version or f"{git_sha}{'-dirty' if git_status else ''}-{bundle_digest[:12]}"
        manifest = {
            "schemaVersion": SCHEMA_VERSION,
            "bundleVersion": version,
            "bundleSha256": bundle_digest,
            "bundleSize": bundle_size,
            "generatedUtc": datetime.now(timezone.utc).replace(microsecond=0).isoformat().replace("+00:00", "Z"),
            "files": records,
        }
        staged_manifest = temporary / "content-manifest.json"
        with staged_manifest.open("w", encoding="utf-8", newline="\n") as stream:
            stream.write(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n")
        shutil.move(str(staged_bundle), bundle_path)
        shutil.move(str(staged_manifest), manifest_path)
    finally:
        shutil.rmtree(temporary, ignore_errors=True)

    print(f"content bundle: {bundle_path} ({bundle_size} bytes)")
    print(f"manifest: {manifest_path}")
    print(f"sha256: {bundle_digest}")
    print(f"files: {len(records)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

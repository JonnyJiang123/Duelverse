#!/usr/bin/env python3
"""Create the original pack's databases without replacing existing data."""
import argparse
import json
import os
from pathlib import Path
import sqlite3
import tempfile

ROOT = Path(__file__).resolve().parent.parent
PACK = ROOT / "content/packs/astral_genesis"


def generate(output_dir: Path) -> None:
    source = json.loads((PACK / "cards.json").read_text(encoding="utf-8"))
    cards = source["cards"]
    if source["schemaVersion"] != 1 or sorted(c["id"] for c in cards) != list(range(90000001, 90000025)):
        raise ValueError("Card source must contain exactly the 24 expected unique IDs")
    output_dir.mkdir(parents=True, exist_ok=True)
    targets = [output_dir / "cards.cdb", output_dir / "duelverse.db"]
    if any(p.exists() for p in targets):
        raise FileExistsError("Output exists; choose an empty directory to avoid replacing data")
    with tempfile.TemporaryDirectory(dir=output_dir) as tmp:
        paths = [Path(tmp) / p.name for p in targets]
        with sqlite3.connect(paths[0]) as db:
            db.executescript((ROOT / "tools/sql/cards_schema.sql").read_text(encoding="utf-8"))
            db.executemany("INSERT INTO datas VALUES (?,3,0,?,?,?,?,?,?,?,?)", [
                (c["id"], c["setcode"], c["type"], c["atk"], c["defense"], c["level"], c["race"], c["attribute"], c["category"]) for c in cards
            ])
            sql = "INSERT INTO texts VALUES (" + ",".join("?" for _ in range(19)) + ")"
            db.executemany(sql, [(c["id"], c["name"], c["description"], *("" for _ in range(16))) for c in cards])
        with sqlite3.connect(paths[1]) as db:
            db.executescript((ROOT / "tools/sql/duelverse_schema.sql").read_text(encoding="utf-8"))
            tiers = {
                90000001: 1, 90000002: 1,
                90000003: 2, 90000004: 2, 90000005: 2, 90000009: 2,
            }
            db.executemany(
                "INSERT INTO card_asset(card_id,tier,addressable_key,presentation_id) VALUES (?,?,?,?)",
                [(card_id, tier, f"monster/{card_id}", f"default_{card_id}")
                 for card_id, tier in tiers.items()],
            )
            db.executemany(
                "INSERT INTO card_asset(card_id,tier,addressable_key,presentation_id) VALUES (?,3,?,?)",
                [(card["id"], f"hologram/{card['id']}", "hologram_default")
                 for card in cards if card["id"] not in tiers],
            )
        created = []
        try:
            for src, dst in zip(paths, targets):
                os.link(src, dst)  # Exclusive: never overwrite a file created concurrently.
                created.append(dst)
        except OSError:
            for dst in created:
                dst.unlink()
            raise
    print(f"Generated {len(cards)} cards in {targets[0]} and business schema in {targets[1]}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output-dir", type=Path, default=PACK)
    generate(parser.parse_args().output_dir)

PRAGMA foreign_keys = ON;
CREATE TABLE monster_template (template_id TEXT PRIMARY KEY, skeleton_path TEXT NOT NULL, max_tris INTEGER NOT NULL DEFAULT 25000, sockets_json TEXT NOT NULL);
CREATE TABLE card_asset (card_id INTEGER NOT NULL, skin_id TEXT NOT NULL DEFAULT 'default', tier INTEGER NOT NULL, rig_template TEXT REFERENCES monster_template(template_id), addressable_key TEXT NOT NULL, presentation_id TEXT NOT NULL, PRIMARY KEY(card_id,skin_id));
CREATE TABLE presentation_template (template_id TEXT PRIMARY KEY, json_path TEXT NOT NULL, duration_s REAL NOT NULL);
CREATE TABLE presentation_config (presentation_id TEXT PRIMARY KEY, card_id INTEGER NOT NULL, template_id TEXT REFERENCES presentation_template(template_id), override_json TEXT NOT NULL);
CREATE TABLE deck (deck_id TEXT PRIMARY KEY, name TEXT NOT NULL, format TEXT NOT NULL DEFAULT 'MR5', updated_at TEXT NOT NULL);
CREATE TABLE deck_card (deck_id TEXT NOT NULL REFERENCES deck(deck_id) ON DELETE CASCADE, section TEXT NOT NULL, card_id INTEGER NOT NULL, quantity INTEGER NOT NULL CHECK(quantity BETWEEN 1 AND 3), PRIMARY KEY(deck_id,section,card_id));
CREATE TABLE duel_record (duel_id TEXT PRIMARY KEY, created_at TEXT NOT NULL, seed_hex TEXT NOT NULL, winner_team INTEGER NOT NULL, total_turns INTEGER NOT NULL, replay_path TEXT NOT NULL);
CREATE TABLE duel_event (duel_id TEXT NOT NULL REFERENCES duel_record(duel_id) ON DELETE CASCADE, seq INTEGER NOT NULL, msg_type INTEGER NOT NULL, payload_b64 TEXT NOT NULL, PRIMARY KEY(duel_id,seq));

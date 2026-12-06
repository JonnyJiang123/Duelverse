# Astral Genesis card data

`cards.json` is the versioned source for the 24 original card definitions in the design document. `cards.cdb` contains the compatible `datas` and `texts` tables; all 16 auxiliary strings are currently empty. The `0x0a01` set code is reserved here for the original 星辉 cards. The descriptions are design summaries; executable card effects are implemented separately.

`duelverse.db` starts with the business schema and no player data. To generate fresh databases, run `python3 tools/generate_astral_databases.py --output-dir <empty-directory>`. The generator refuses to replace either existing database, so it cannot overwrite a player's decks or records.

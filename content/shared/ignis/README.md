# Shared OCGCore Lua helpers

These unmodified Project Ignis helpers are pinned to CardScripts revision `e2ca3cf01f464eb3b076b932ac18a606f56ceef2` and licensed AGPL-3.0-or-later; see `THIRD_PARTY_NOTICES.md`. They are not card definitions. A script reader must search this directory for shared scripts as well as the active pack's `scripts/` directory. `constant.lua` and `utility.lua` are loaded before cards; `utility.lua` loads `proc_synchro.lua` for the synchro monster. Other optional procedures named by `utility.lua` are outside this task's supported scope.

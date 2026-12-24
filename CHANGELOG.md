# Changelog

## 0.2.3 — 2026-12-24

- Multiplayer rollback verified in live co-op (game v0.5.4): with the mod
  only on the host, a second player without the mod joined the lobby, the
  team wiped on Museum (levelsCompleted=3), rolled back to the truck
  (checkpoint restored from the 4-file backup, clients synced via
  `UpdateLevelRPC`) and started the next level (Manor) together with a new
  checkpoint captured. All 21 startup API checks OK.
- Documentation update only: README no longer says multiplayer client sync
  is untested. No code changes besides the version number.

## 0.2.2 — 2026-12-24

Second live test: two wipes in a row, both rolled back to the truck, the
checkpoint was captured (4 files) and the second rollback restored from the
TruckRetry backup, the rerun generated a different map (Arctic → Manor), and
the session log was 935 lines instead of 40 thousand.

- The startup API diagnostic crashed on the overloaded `SemiFunc.RunIsLevel`
  (`AmbiguousMatchException` from `GetMethod(name)`) and checked only 14 of
  21 members. Method lookup now matches by name across all overloads, so the
  check runs to completion. The rollback itself was not affected.

## 0.2.1 — 2026-12-24

From the first live log (game v0.5.4, CrossOver): a wipe on a level rolled
back to the truck without the arena, the save was kept, all 21 API checks OK.

- No more log spam: the game calls `AllPlayersDeadSet` every frame and
  v0.2.0 logged every call — 40 thousand lines in one session. Only state
  transitions are logged now.
- The startup API diagnostic no longer floods the log with HarmonyX warnings
  for every missed field/property lookup.

## 0.2.0 — 2026-12-24

Checked against the current game v0.5.4 (Sunstone, Unity 6) and open-source
mods on GitHub.

- Added a hook on `DataDirector.SaveDeleteCheck(bool)` — the game's actual
  gate for deleting the save after a wipe / on leaving a run, the same one
  other save mods hook (LobbyImprovements, repo-werewolf). v0.1.0 did not
  have it and only blocked `SaveFileDelete`. The hook is resolved by type
  name via reflection, so a rename in a future game version disables only
  this hook. Manual deletion from the saves menu does not go through this
  gate and still works.
- Buffered `UpdateLevelRPC` entries are cleared before syncing clients
  (`PhotonNetwork.RemoveBufferedRPCs`, the LateJoin-mod pattern), so a late
  joiner does not replay the level-change history ending in the arena.
- On startup the plugin logs the game and Unity versions and verifies every
  game field/method the rollback touches (`API check OK/MISSING` in
  `LogOutput.log`).
- References: no `R.E.P.O.GameLibs.Steam` package newer than 0.4.4 exists
  (latest 2026-05-25, game already 0.5.4), so the build still targets 0.4.4;
  signatures were verified against mods updated for 0.5.x.
- README: explicit note about `HideManagerGameObject = true` (the pack may
  not set it, and current game builds destroy visible plugin components on
  startup).

## 0.1.0 — 2026-12-23

First version: team wipe on a level → arena skipped, save neither deleted
nor overwritten, team rolls back to the truck in the state it left it, rerun
on a new random map. Host only. Built against GameLibs 0.4.4, not yet
live-tested at that point.

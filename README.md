# TruckRetry

![TruckRetry icon](https://raw.githubusercontent.com/0n26/TruckRetry/main/icon.png)

**Team wipe? Skip the arena, keep your save, and roll back to the truck.**

TruckRetry is a host-only BepInEx mod for **R.E.P.O.** When the whole team dies
on a run level, instead of the death arena and a deleted save, the team is
rolled back to the truck in the state it left it: money, upgrades, items,
health and level number. Starting again generates a new random map — a clean
retry of the level, not a lost run.

> Get it on Thunderstore: [0n26/TruckRetry](https://thunderstore.io/c/repo/p/0n26/TruckRetry/)
>
> Русская версия: [README.ru.md](https://github.com/0n26/TruckRetry/blob/main/README.ru.md)

## Features

- **No arena on team wipe** — you go straight back to the truck.
- **Save is kept** — automatic save deletion and the after-death save
  overwrite are blocked. Deleting a save by hand from the saves menu still
  works.
- **Checkpoint rollback** — after every normal save the mod copies the save
  folder into a backup (`TruckRetryBackup/` next to the game saves). On a
  wipe it restores those files and reloads money, upgrades, items and health
  from them, so only the failed attempt is rolled back. Everything bought in
  the shop before the level is part of the checkpoint and is kept.
- **New random map on retry** — the next level start generates a fresh map,
  same level number.
- **Host-only** — only the host needs the mod; clients join as usual. Works
  in singleplayer too.
- **Verbose diagnostics** — every step is logged to `BepInEx/LogOutput.log`
  with a `[TruckRetry]` prefix, including a startup check of every game
  method/field the rollback depends on (`API check OK/MISSING`).

## Installation

### With a mod manager (recommended)

Install **TruckRetry** from Thunderstore with r2modman, Gale or the
Thunderstore Mod Manager. BepInExPack is pulled in automatically as a
dependency. Only the host needs it enabled.

### Manual

1. Install **BepInExPack** for R.E.P.O.:
   https://thunderstore.io/c/repo/p/BepInEx/BepInExPack/
2. Launch the game once so BepInEx creates its folders, then close it.
3. Put `TruckRetry.dll` into `BepInEx/plugins/`.
4. Launch the game and check `BepInEx/LogOutput.log` for
   `[TruckRetry] TruckRetry v0.2.3 loaded` and `API check OK` lines with no
   `MISSING`.

> **Important:** make sure `HideManagerGameObject = true` is set under
> `[Chainloader]` in `BepInEx/config/BepInEx.cfg`. Current game builds destroy
> visible plugin components on startup; without this the plugin loads without
> errors but does nothing. The BepInExPack may not set it for you — check by
> hand if the mod seems inactive.

Back up your saves folder before the first test, just in case:
`%USERPROFILE%\AppData\LocalLow\semiwork\Repo\saves\` on Windows.

## Configuration

`BepInEx/config/0n26.TruckRetry.cfg`:

| Option | Default | What it does |
|---|---|---|
| `Enabled` | `true` | Roll back to the truck instead of the arena on a team wipe. |
| `BlockSaveDeletion` | `true` | Block automatic save deletion/overwrite after a wipe. Manual deletion from the saves menu still works. |
| `VerboseLog` | `true` | Log every checkpoint capture and state transition. |

## Compatibility

- Tested live on **R.E.P.O. v0.5.4** (Unity 6) with **BepInExPack 5.4.2305**,
  including two wipes in a row, checkpoint capture/restore and a rerun on a
  newly generated map.
- **Do not combine** with other mods that change the death/save-deletion
  flow — No Save Delete, SaveKeeper, SaveGuardian, JustRetry and similar.
  They hook the same places and will fight each other.
- The save being protected belongs to the host of a **private lobby**. In a
  public lobby there is no save to roll back to.

## Known limitations

- **Multiplayer rollback is verified in live co-op**: with the mod only on
  the host, a second player without the mod joined the lobby, the team wiped
  on a run level, rolled back to the truck together and started the next
  level together (game v0.5.4). Client-side health/item state after the
  rollback is not visible in the host log, so if something looks off on a
  client, a report with the host's `LogOutput.log` is very welcome.
- Death in the shop or the truck follows the vanilla flow (no rollback), but
  save deletion is still blocked.
- On the very first level of a brand-new run there may be no checkpoint yet;
  the rollback then uses the save as-is and logs a warning.
- Built against `R.E.P.O.GameLibs.Steam` 0.4.4 reference assemblies (the
  newest published package; the game is already 0.5.4). Signatures are
  verified against mods updated for 0.5.x and checked again at startup — if
  you see `Patch target NOT FOUND` or `API check MISSING` in the log, please
  report it.

## How it works

BepInEx 5 + Harmony, C# (netstandard2.1). Each hook is installed
independently: if a game update renames a method, that hook logs an error
instead of taking the whole plugin down.

- `RunManager.ChangeLevel` — on a failed run level, intercepts the arena
  transition: restores the save, points the game at the truck
  (`levelLobby`), syncs clients via `UpdateLevelRPC`, calls `RestartScene`.
- `RunManager.AllPlayersDeadSet` — turns save protection on at wipe.
- `StatsManager.SaveFileSave` / `SemiFunc.SaveFileSave` — blocks the
  after-death overwrite; captures the checkpoint after normal saves.
- `StatsManager.SaveFileDelete` / `SemiFunc.SaveFileDelete` and
  `DataDirector.SaveDeleteCheck` — block automatic save deletion; manual
  deletion from the menu is untouched.

## Building from source

Requires the .NET SDK 9:

```sh
dotnet build -c Release
# -> bin/Release/netstandard2.1/TruckRetry.dll
```

No game files are included in this repository; game references come from the
`R.E.P.O.GameLibs.Steam` NuGet package.

## Bug reports

Use the [issue forms](https://github.com/0n26/TruckRetry/issues/new/choose) —
the bug report form asks for the mod/game versions, your role, what
happened on the wipe, other save/death mods, and the host's
`BepInEx/LogOutput.log` from the session where it broke. The `[TruckRetry]`
lines show exactly which step failed. Feature ideas go through the feature
request form.

## License

MIT — see [LICENSE](LICENSE).

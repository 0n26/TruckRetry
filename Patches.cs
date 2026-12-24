using System;
using System.Collections.Generic;
using Photon.Pun;

namespace TruckRetry;

/// <summary>
/// Hook logic. Compiled against R.E.P.O. GameLibs 0.4.4 signatures:
///   RunManager.ChangeLevel(bool completed, bool levelFailed, ChangeLevelType type)
///   RunManager.levelLobby = the truck scene, levelArena = death minigame
///   RunManagerPUN.UpdateLevelRPC(levelName, levelsCompleted, gameOver) syncs clients
///   StatsManager.SaveFileSave / SaveFileDelete / LoadGame(file, backups)
///   SemiFunc.RunIsLevel / RunIsLobby / RunIsShop / IsMasterClientOrSingleplayer
/// </summary>
internal static class Patches
{
    /// <summary>True while we are performing the rollback transition ourselves.</summary>
    private static bool RollingBack;

    /// <summary>
    /// Set when a wipe is detected, cleared at the next checkpoint capture.
    /// While set, automatic save deletion is blocked.
    /// </summary>
    private static bool WipeProtection;

    private static bool IsHost()
    {
        try { return SemiFunc.IsMasterClientOrSingleplayer(); }
        catch (Exception e)
        {
            TruckRetry.Logger.LogError($"[TruckRetry] IsMasterClientOrSingleplayer threw: {e}");
            return false;
        }
    }

    private static string LevelName(Level? level) => level == null ? "<null>" : level.name;

    // ------------------------------------------------------------------
    // RunManager.ChangeLevel
    // ------------------------------------------------------------------

    internal static bool ChangeLevel_Prefix(RunManager __instance, bool _completedLevel,
        bool _levelFailed, RunManager.ChangeLevelType _changeLevelType)
    {
        try
        {
            TruckRetry.Log($"ChangeLevel called: completed={_completedLevel}, failed={_levelFailed}, " +
                           $"type={_changeLevelType}, current='{LevelName(__instance.levelCurrent)}', " +
                           $"levelsCompleted={__instance.levelsCompleted}, gameOver={__instance.gameOver}, " +
                           $"allPlayersDead={__instance.allPlayersDead}, host={IsHost()}");

            if (!TruckRetry.Enabled.Value || RollingBack || !_levelFailed || !IsHost())
                return true;

            if (!SemiFunc.RunIsLevel())
            {
                // Death in the shop / truck / arena: vanilla flow, but the
                // delete/overwrite hooks below still protect the save.
                TruckRetry.Log("Level failed outside a run level (shop/truck/arena): " +
                               "leaving vanilla transition, save protection stays on.");
                WipeProtection = true;
                return true;
            }

            return !RollbackToTruck(__instance);
        }
        catch (Exception e)
        {
            TruckRetry.Logger.LogError($"[TruckRetry] ChangeLevel_Prefix threw, falling back to vanilla: {e}");
            RollingBack = false;
            return true;
        }
    }

    internal static void ChangeLevel_Postfix(RunManager __instance, bool _levelFailed)
    {
        try
        {
            TruckRetry.Log($"ChangeLevel done: current='{LevelName(__instance.levelCurrent)}', " +
                           $"levelsCompleted={__instance.levelsCompleted}, gameOver={__instance.gameOver}");

            if (!_levelFailed && SemiFunc.RunIsLevel() && WipeProtection)
            {
                WipeProtection = false;
                TruckRetry.Log("New run level started: wipe protection cleared.");
            }
        }
        catch (Exception e)
        {
            TruckRetry.Logger.LogError($"[TruckRetry] ChangeLevel_Postfix threw: {e}");
        }
    }

    /// <summary>
    /// The rollback itself. Returns true when the transition was taken over
    /// (original ChangeLevel must be skipped), false to fall back to vanilla.
    /// </summary>
    private static bool RollbackToTruck(RunManager rm)
    {
        RollingBack = true;
        WipeProtection = true;
        bool transitionStarted = false;

        try
        {
            TruckRetry.Log("=== TEAM WIPE on run level: skipping arena, rolling back to truck ===");

            StatsManager? stats = StatsManager.instance;
            string? saveName = stats != null && !string.IsNullOrEmpty(stats.saveFileCurrent)
                ? stats.saveFileCurrent
                : SaveBackup.LastCapturedSave;

            if (stats != null && !string.IsNullOrEmpty(saveName))
            {
                // 1) Undo a possible after-death overwrite of the save files.
                SaveBackup.Restore(saveName!);

                // 2) Reload money/upgrades/items/health/level from the save.
                LoadStats(stats, saveName!);
            }
            else
            {
                TruckRetry.Logger.LogWarning("[TruckRetry] No current save file known " +
                    "(first level of a brand-new run?). Rolling back with in-memory stats; " +
                    "health/items may not be restored exactly.");
            }

            // 3) Restore run progress captured at the checkpoint.
            if (SaveBackup.LastCapturedLevelsCompleted >= 0)
            {
                TruckRetry.Log($"levelsCompleted {rm.levelsCompleted} -> {SaveBackup.LastCapturedLevelsCompleted} (checkpoint)");
                rm.levelsCompleted = SaveBackup.LastCapturedLevelsCompleted;
            }

            // 4) Point the game at the truck and clear death state.
            rm.levelPrevious = rm.levelCurrent;
            rm.levelCurrent = rm.levelLobby;
            rm.levelFailed = false;
            rm.gameOver = false;
            rm.allPlayersDead = false;
            try { rm.AllPlayersDeadSet(false); }
            catch (Exception e) { TruckRetry.Logger.LogError($"[TruckRetry] AllPlayersDeadSet(false) threw: {e}"); }

            if (stats != null)
            {
                TruckRetry.Log($"After reload: currency={Safe(() => stats.GetRunStatCurrency())}, " +
                               $"runLevel={Safe(() => stats.GetRunStatLevel())}, " +
                               $"saveLevel={Safe(() => stats.GetRunStatSaveLevel())}, " +
                               $"lives={Safe(() => stats.GetRunStatLives())}");
            }

            // 5) Sync clients the same way the game does, then switch scene.
            //    The next level start generates a fresh random map as usual.
            if (SemiFunc.IsMultiplayer())
            {
                PhotonView? view = rm.runManagerPUN != null ? rm.runManagerPUN.photonView : null;
                if (view != null)
                {
                    // Drop buffered level changes first (the LateJoin /
                    // IncreaseDifficultyMod pattern): a late joiner must
                    // replay only this rollback, not the whole history
                    // ending in the arena.
                    try { PhotonNetwork.RemoveBufferedRPCs(view.ViewID, "UpdateLevelRPC"); }
                    catch (Exception e)
                    {
                        TruckRetry.Logger.LogError($"[TruckRetry] RemoveBufferedRPCs threw: {e}");
                    }
                    view.RPC("UpdateLevelRPC", RpcTarget.Others,
                        rm.levelLobby.name, rm.levelsCompleted, false);
                    TruckRetry.Log($"Sent UpdateLevelRPC('{rm.levelLobby.name}', {rm.levelsCompleted}, false) to clients.");
                }
                else
                {
                    TruckRetry.Logger.LogError("[TruckRetry] Multiplayer but RunManagerPUN PhotonView is null; " +
                                               "clients will not be synced to the truck!");
                }
            }

            transitionStarted = true;
            rm.RestartScene();
            TruckRetry.Log("RestartScene called: team should now load into the truck. " +
                           "Save kept; next start generates a new random map.");
            return true;
        }
        catch (Exception e)
        {
            TruckRetry.Logger.LogError($"[TruckRetry] Rollback failed: {e}");
            // If the scene switch already started, do not also run vanilla.
            return transitionStarted;
        }
        finally
        {
            RollingBack = false;
        }
    }

    private static void LoadStats(StatsManager stats, string saveName)
    {
        List<string> backups;
        try
        {
            backups = stats.SaveFileGetBackups(saveName, stats.folderPath) ?? new List<string>();
        }
        catch (Exception e)
        {
            TruckRetry.Log($"SaveFileGetBackups threw ({e.GetType().Name}), loading without backup list.");
            backups = new List<string>();
        }

        try
        {
            stats.LoadGame(saveName, backups);
            TruckRetry.Log($"StatsManager.LoadGame('{saveName}', backups={backups.Count}) done.");
        }
        catch (Exception e)
        {
            TruckRetry.Logger.LogError($"[TruckRetry] LoadGame threw: {e}. Trying SemiFunc.SaveFileLoad.");
            SemiFunc.SaveFileLoad(saveName, backups);
            TruckRetry.Log("SemiFunc.SaveFileLoad done.");
        }
    }

    private static string Safe(Func<int> getter)
    {
        try { return getter().ToString(); }
        catch { return "?"; }
    }

    // ------------------------------------------------------------------
    // RunManager.AllPlayersDeadSet
    // ------------------------------------------------------------------

    private static bool? LastAllPlayersDead;

    internal static void AllPlayersDeadSet_Postfix(bool _set)
    {
        try
        {
            // The game calls this every frame; log only transitions, or a
            // single session floods LogOutput.log with tens of thousands
            // of identical lines (seen live: 40k lines in one run).
            if (LastAllPlayersDead != _set)
            {
                LastAllPlayersDead = _set;
                TruckRetry.Log($"AllPlayersDeadSet({_set}), RunIsLevel={SemiFunc.RunIsLevel()}");
            }

            if (_set && TruckRetry.Enabled.Value && IsHost() && SemiFunc.RunIsLevel() && !WipeProtection)
            {
                WipeProtection = true;
                TruckRetry.Log("Wipe detected: save overwrite/deletion protection ON.");
            }
        }
        catch (Exception e)
        {
            TruckRetry.Logger.LogError($"[TruckRetry] AllPlayersDeadSet_Postfix threw: {e}");
        }
    }

    // ------------------------------------------------------------------
    // Save overwrite protection + checkpoint capture
    // ------------------------------------------------------------------

    private static bool ShouldBlockSaveWrite(string source)
    {
        if (!TruckRetry.Enabled.Value || !TruckRetry.BlockSaveDeletion.Value || !IsHost())
            return false;

        RunManager? rm = RunManager.instance;
        bool deathState = RollingBack ||
                          (rm != null && (rm.gameOver || rm.allPlayersDead) && SemiFunc.RunIsLevel());
        if (deathState)
            TruckRetry.Log($"Blocked save overwrite via {source} (after-death state).");
        return deathState;
    }

    internal static bool SaveFileSave_Prefix() => !ShouldBlockSaveWrite("StatsManager.SaveFileSave");

    internal static bool SemiFuncSaveFileSave_Prefix() => !ShouldBlockSaveWrite("SemiFunc.SaveFileSave");

    internal static void SaveFileSave_Postfix(StatsManager __instance)
    {
        // Harmony postfixes run even when a prefix skipped the original,
        // so re-check the death state before treating this as a checkpoint.
        try
        {
            if (!TruckRetry.Enabled.Value || RollingBack || !IsHost())
                return;

            RunManager? rm = RunManager.instance;
            if (rm != null && (rm.gameOver || rm.allPlayersDead))
            {
                TruckRetry.Log("SaveFileSave after death: not capturing as checkpoint.");
                return;
            }

            if (string.IsNullOrEmpty(__instance.saveFileCurrent))
            {
                TruckRetry.Log("SaveFileSave with no current save file: nothing to capture.");
                return;
            }

            SaveBackup.Capture(__instance.saveFileCurrent,
                rm != null ? rm.levelsCompleted : -1,
                rm != null ? LevelName(rm.levelCurrent) : null);
            WipeProtection = false;
        }
        catch (Exception e)
        {
            TruckRetry.Logger.LogError($"[TruckRetry] SaveFileSave_Postfix threw: {e}");
        }
    }

    // ------------------------------------------------------------------
    // Save deletion protection (manual deletion from the menu still works)
    // ------------------------------------------------------------------

    private static bool ShouldBlockDelete(string source, string saveFileName)
    {
        if (!TruckRetry.Enabled.Value || !TruckRetry.BlockSaveDeletion.Value)
            return false;

        bool inMenu = false;
        try { inMenu = SemiFunc.RunIsLobbyMenu() || SemiFunc.MenuLevel(); }
        catch { /* treat as in-run */ }

        if (inMenu && !RollingBack)
        {
            TruckRetry.Log($"Save deletion via {source} allowed (menu / manual): '{saveFileName}'");
            return false;
        }

        RunManager? rm = RunManager.instance;
        bool protect = RollingBack || WipeProtection ||
                       (rm != null && (rm.gameOver || rm.allPlayersDead)) ||
                       SemiFunc.RunIsLevel() || SemiFunc.RunIsShop() || SemiFunc.RunIsLobby();
        if (protect)
            TruckRetry.Log($"Blocked automatic save deletion via {source}: '{saveFileName}'");
        return protect;
    }

    internal static bool SaveFileDelete_Prefix(string saveFileName) =>
        !ShouldBlockDelete("StatsManager.SaveFileDelete", saveFileName);

    internal static bool SemiFuncSaveFileDelete_Prefix(string saveFileName) =>
        !ShouldBlockDelete("SemiFunc.SaveFileDelete", saveFileName);

    // ------------------------------------------------------------------
    // DataDirector.SaveDeleteCheck — the game's own deletion gate.
    // Called after a wipe/arena and when leaving a run; this is where the
    // vanilla game decides the save dies. Manual deletion from the saves
    // menu does not go through here, so it keeps working.
    // ------------------------------------------------------------------

    internal static bool SaveDeleteCheck_Prefix(bool _leaveGame)
    {
        try
        {
            TruckRetry.Log($"SaveDeleteCheck called: leaveGame={_leaveGame}, " +
                           $"wipeProtection={WipeProtection}, rollingBack={RollingBack}, host={IsHost()}");

            if (!TruckRetry.Enabled.Value || !TruckRetry.BlockSaveDeletion.Value || !IsHost())
                return true;

            RunManager? rm = RunManager.instance;
            bool protect = RollingBack || WipeProtection ||
                           (rm != null && (rm.gameOver || rm.allPlayersDead)) ||
                           SemiFunc.RunIsLevel() || SemiFunc.RunIsShop() || SemiFunc.RunIsLobby();
            if (protect)
            {
                TruckRetry.Log("Blocked DataDirector.SaveDeleteCheck: save kept.");
                return false;
            }

            return true;
        }
        catch (Exception e)
        {
            TruckRetry.Logger.LogError($"[TruckRetry] SaveDeleteCheck_Prefix threw, falling back to vanilla: {e}");
            return true;
        }
    }
}

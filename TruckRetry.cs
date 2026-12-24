using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace TruckRetry;

/// <summary>
/// TruckRetry: on a full team wipe on a run level, skip the arena,
/// keep the save and roll the whole team back to the truck (levelLobby)
/// in the state captured when the game last saved before the level.
///
/// Host-only: only the host (or singleplayer) needs the plugin.
/// Every step is logged with the [TruckRetry] prefix so a single
/// BepInEx/LogOutput.log is enough to diagnose a failed rollback.
/// </summary>
[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public class TruckRetry : BaseUnityPlugin
{
    public const string PluginGuid = "0n26.TruckRetry";
    public const string PluginName = "TruckRetry";
    public const string PluginVersion = "0.2.2";

    internal static TruckRetry Instance { get; private set; } = null!;
    internal new static ManualLogSource Logger => Instance._logger;
    private ManualLogSource _logger => base.Logger;

    internal static ConfigEntry<bool> Enabled = null!;
    internal static ConfigEntry<bool> BlockSaveDeletion = null!;
    internal static ConfigEntry<bool> VerboseLog = null!;

    private Harmony? _harmony;

    private void Awake()
    {
        Instance = this;

        // Prevent the plugin from being deleted on scene switches.
        gameObject.transform.parent = null;
        gameObject.hideFlags = HideFlags.HideAndDontSave;

        Enabled = Config.Bind("General", "Enabled", true,
            "Roll back to the truck instead of the arena on a full team wipe.");
        BlockSaveDeletion = Config.Bind("General", "BlockSaveDeletion", true,
            "Block automatic save deletion/overwrite after a wipe. " +
            "Deleting a save by hand from the saves menu still works.");
        VerboseLog = Config.Bind("General", "VerboseLog", true,
            "Log every checkpoint capture and state transition.");

        _harmony = new Harmony(PluginGuid);
        PatchAll(_harmony);

        Logger.LogInfo($"[TruckRetry] {PluginName} v{PluginVersion} loaded. " +
                       $"Enabled={Enabled.Value}, BlockSaveDeletion={BlockSaveDeletion.Value}");
        // Built against GameLibs 0.4.4 (the newest published reference
        // package) while the game is 0.5.4 / Unity 6, so log exactly what
        // we are running on: one LogOutput.log must be enough to diagnose.
        Logger.LogInfo($"[TruckRetry] Game version={Application.version}, " +
                       $"Unity={Application.unityVersion}, platform={Application.platform}");
        LogApiSurface();
    }

    /// <summary>
    /// Patch each target independently: the plugin is compiled against
    /// R.E.P.O. GameLibs 0.4.4 while the live game may be newer, so one
    /// renamed method must not take the whole plugin down. Missing
    /// targets are logged loudly instead.
    /// </summary>
    private static void PatchAll(Harmony harmony)
    {
        Patch(harmony, typeof(RunManager), "ChangeLevel",
            prefix: nameof(Patches.ChangeLevel_Prefix),
            postfix: nameof(Patches.ChangeLevel_Postfix));
        Patch(harmony, typeof(RunManager), "AllPlayersDeadSet",
            postfix: nameof(Patches.AllPlayersDeadSet_Postfix));
        Patch(harmony, typeof(StatsManager), "SaveFileSave",
            prefix: nameof(Patches.SaveFileSave_Prefix),
            postfix: nameof(Patches.SaveFileSave_Postfix));
        Patch(harmony, typeof(StatsManager), "SaveFileDelete",
            prefix: nameof(Patches.SaveFileDelete_Prefix));
        Patch(harmony, typeof(SemiFunc), "SaveFileDelete",
            prefix: nameof(Patches.SemiFuncSaveFileDelete_Prefix));
        Patch(harmony, typeof(SemiFunc), "SaveFileSave",
            prefix: nameof(Patches.SemiFuncSaveFileSave_Prefix));
        PatchSaveDeleteCheck(harmony);
    }

    /// <summary>
    /// DataDirector.SaveDeleteCheck(bool) is the game's actual gate for
    /// deleting the run save after a wipe / on leaving (other save mods
    /// hook exactly this). Resolved by name via reflection so a rename in
    /// a newer game version disables only this hook, not the plugin.
    /// </summary>
    private static void PatchSaveDeleteCheck(Harmony harmony)
    {
        try
        {
            Type? dataDirector = AccessTools.TypeByName("DataDirector");
            MethodInfo? target = dataDirector == null
                ? null
                : AccessTools.Method(dataDirector, "SaveDeleteCheck", new[] { typeof(bool) });
            if (target == null)
            {
                Logger.LogError("[TruckRetry] Patch target NOT FOUND: DataDirector.SaveDeleteCheck(bool). " +
                                "Save-deletion gate hook is disabled.");
                return;
            }

            harmony.Patch(target,
                prefix: new HarmonyMethod(typeof(Patches), nameof(Patches.SaveDeleteCheck_Prefix)));
            Logger.LogInfo("[TruckRetry] Patched DataDirector.SaveDeleteCheck");
        }
        catch (Exception e)
        {
            Logger.LogError($"[TruckRetry] Failed to patch DataDirector.SaveDeleteCheck: {e}");
        }
    }

    /// <summary>
    /// Verify every game member the rollback touches still exists with the
    /// expected shape, and log the result. Direct field/method access in
    /// Patches would otherwise fail later, mid-wipe, with a bare
    /// MissingField/MissingMethod exception.
    /// </summary>
    private static void LogApiSurface()
    {
        (Type type, string member)[] members =
        {
            (typeof(RunManager), "levelCurrent"), (typeof(RunManager), "levelPrevious"),
            (typeof(RunManager), "levelLobby"), (typeof(RunManager), "levelsCompleted"),
            (typeof(RunManager), "levelFailed"), (typeof(RunManager), "gameOver"),
            (typeof(RunManager), "allPlayersDead"), (typeof(RunManager), "runManagerPUN"),
            (typeof(RunManager), "RestartScene"), (typeof(RunManager), "AllPlayersDeadSet"),
            (typeof(StatsManager), "saveFileCurrent"), (typeof(StatsManager), "folderPath"),
            (typeof(StatsManager), "LoadGame"), (typeof(StatsManager), "SaveFileGetBackups"),
            (typeof(SemiFunc), "RunIsLevel"), (typeof(SemiFunc), "RunIsLobby"),
            (typeof(SemiFunc), "RunIsShop"), (typeof(SemiFunc), "RunIsLobbyMenu"),
            (typeof(SemiFunc), "MenuLevel"), (typeof(SemiFunc), "IsMultiplayer"),
            (typeof(SemiFunc), "IsMasterClientOrSingleplayer"),
        };

        foreach ((Type type, string member) in members)
        {
            // Plain reflection, not AccessTools: AccessTools logs a warning
            // for every lookup kind that misses, which buried the useful
            // lines under HarmonyX noise in the first live log.
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
                                       BindingFlags.Instance | BindingFlags.Static;
            // GetMethods + name match, not GetMethod: overloaded game
            // methods (SemiFunc.RunIsLevel) throw AmbiguousMatchException
            // on GetMethod(name) — seen live in v0.2.2, it cut the check
            // short at 14 of 21 members.
            bool found = type.GetField(member, flags) != null ||
                         type.GetProperty(member, flags) != null ||
                         Array.Exists(type.GetMethods(flags), m => m.Name == member);
            if (found)
                Log($"API check OK: {type.Name}.{member}");
            else
                Logger.LogError($"[TruckRetry] API check MISSING: {type.Name}.{member} " +
                                "(game version differs from GameLibs 0.4.4)");
        }
    }

    private static void Patch(Harmony harmony, Type type, string methodName,
        string? prefix = null, string? postfix = null)
    {
        try
        {
            MethodInfo? target = AccessTools.Method(type, methodName);
            if (target == null)
            {
                Logger.LogError($"[TruckRetry] Patch target NOT FOUND: {type.Name}.{methodName} " +
                                "(game version may differ from GameLibs 0.4.4). This hook is disabled.");
                return;
            }

            harmony.Patch(target,
                prefix: prefix == null ? null : new HarmonyMethod(typeof(Patches), prefix),
                postfix: postfix == null ? null : new HarmonyMethod(typeof(Patches), postfix));
            Logger.LogInfo($"[TruckRetry] Patched {type.Name}.{methodName}");
        }
        catch (Exception e)
        {
            Logger.LogError($"[TruckRetry] Failed to patch {type.Name}.{methodName}: {e}");
        }
    }

    internal static void Log(string message)
    {
        if (VerboseLog.Value)
            Logger.LogInfo($"[TruckRetry] {message}");
    }
}

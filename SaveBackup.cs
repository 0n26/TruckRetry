using System;
using System.IO;
using UnityEngine;

namespace TruckRetry;

/// <summary>
/// Safety-net copy of the current save folder, refreshed every time the
/// game saves outside a wipe. If the game manages to overwrite the save
/// with the after-death state before our hooks run, the rollback restores
/// the files from here first and only then reloads the stats.
///
/// Save layout (host): &lt;persistentDataPath&gt;/saves/REPO_SAVE_&lt;date&gt;/*.es3 (+ BACKUP files)
/// Our copy:            &lt;persistentDataPath&gt;/TruckRetryBackup/REPO_SAVE_&lt;date&gt;/*
/// </summary>
internal static class SaveBackup
{
    internal static string? LastCapturedSave { get; private set; }
    internal static int LastCapturedLevelsCompleted { get; private set; } = -1;
    internal static string? LastCapturedLevelName { get; private set; }

    private static string SavesRoot => Path.Combine(Application.persistentDataPath, "saves");
    private static string BackupRoot => Path.Combine(Application.persistentDataPath, "TruckRetryBackup");

    internal static void Capture(string saveFileName, int levelsCompleted, string? levelName)
    {
        try
        {
            string source = Path.Combine(SavesRoot, saveFileName);
            if (!Directory.Exists(source))
            {
                TruckRetry.Log($"Checkpoint capture skipped: save folder not found: {source}");
                return;
            }

            string dest = Path.Combine(BackupRoot, saveFileName);
            Directory.CreateDirectory(dest);

            int copied = 0;
            foreach (string file in Directory.GetFiles(source))
            {
                File.Copy(file, Path.Combine(dest, Path.GetFileName(file)), overwrite: true);
                copied++;
            }

            LastCapturedSave = saveFileName;
            LastCapturedLevelsCompleted = levelsCompleted;
            LastCapturedLevelName = levelName;
            TruckRetry.Log($"Checkpoint captured: save='{saveFileName}', files={copied}, " +
                           $"levelsCompleted={levelsCompleted}, level='{levelName}'");
        }
        catch (Exception e)
        {
            TruckRetry.Logger.LogError($"[TruckRetry] Checkpoint capture failed: {e}");
        }
    }

    /// <summary>Copy the backup back over the live save folder. Returns true if a backup existed.</summary>
    internal static bool Restore(string saveFileName)
    {
        try
        {
            string source = Path.Combine(BackupRoot, saveFileName);
            if (!Directory.Exists(source))
            {
                TruckRetry.Log($"No TruckRetry backup for save '{saveFileName}' " +
                               "(first level of a run, or mod installed mid-level). " +
                               "Rolling back with the save file as-is.");
                return false;
            }

            string dest = Path.Combine(SavesRoot, saveFileName);
            Directory.CreateDirectory(dest);

            int copied = 0;
            foreach (string file in Directory.GetFiles(source))
            {
                File.Copy(file, Path.Combine(dest, Path.GetFileName(file)), overwrite: true);
                copied++;
            }

            TruckRetry.Log($"Save files restored from TruckRetry backup: save='{saveFileName}', files={copied}");
            return true;
        }
        catch (Exception e)
        {
            TruckRetry.Logger.LogError($"[TruckRetry] Save restore failed: {e}");
            return false;
        }
    }
}

using UnityEngine;
using System.IO;
using System;

public static class DataMigration
{
    public static void MigrateSaveData()
    {
        if (!Directory.Exists(Helpers.AppSaveFolder))
        {
            Directory.CreateDirectory(Helpers.AppSaveFolder);
        }

        MigrateFileSafe(Path.Combine(Helpers.DocumentsFolder, "Settings.json"), Path.Combine(Helpers.AppSaveFolder, "Settings.json"));
        MigrateFileSafe(Path.Combine(Helpers.DocumentsFolder, "Controls.json"), Path.Combine(Helpers.AppSaveFolder, "Controls.json"));
        MigrateFileSafe(Path.Combine(Helpers.DocumentsFolder, "TeamScores.bin"), Path.Combine(Helpers.AppSaveFolder, "TeamScores.bin"));
        MigrateFolderSafe(Path.Combine(Helpers.DocumentsFolder, "Profiles"), Path.Combine(Helpers.AppSaveFolder, "Profiles"));

    }

    public static void MigrateSettings(SettingsManager settings)
    {
        bool hasChanges = false;
        for (var i = 0; i < settings.SongFolders.Length; i++)
        {
            var folder = settings.SongFolders[i];
            var resolvedPath = Helpers.ResolvePath(folder.Replace("%AppSaveFolder%", "%DocumentsFolder%"));
            if (folder.Contains("%AppSaveFolder%") && Directory.Exists(resolvedPath))
            {
                settings.SongFolders[i] = folder.Replace("%AppSaveFolder%", "%DocumentsFolder%");
                hasChanges = true;
            }
        }

        if (hasChanges)
        {
            Debug.Log("Migrated song folders to use %DocumentsFolder% instead of %AppSaveFolder%");
            settings.Save();
        }
    }

    private static void MigrateFolderSafe(string sourcePath, string destinationPath)
    {
        if (!Directory.Exists(sourcePath))
        {
            return;
        }

        if (Directory.Exists(destinationPath))
        {
            // Already migrated.
            return;
        }

        Directory.Move(sourcePath, destinationPath);
        Debug.Log($"Migrated {sourcePath} to {destinationPath}");
    }

    private static void MigrateFileSafe(string sourcePath, string destinationPath)
    {
        if (!File.Exists(sourcePath))
        {
            return;
        }
        if (File.Exists(destinationPath))
        {
            // Already migrated.
            return;
        }
        
        File.Move(sourcePath, destinationPath);
        var fileName = Path.GetFileName(sourcePath);
        Debug.Log($"Migrated {fileName} to {destinationPath}");
    }
}
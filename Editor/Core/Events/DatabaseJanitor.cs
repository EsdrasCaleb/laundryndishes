using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LaundryNDishes.Core
{
    public static class DatabaseJanitor
    {
        public static bool SyncDeletedAssets(TestDatabase db)
        {
            if (db == null) return false;

            bool changed = false;
            var missingSutGroups = (db.Classes ?? new List<ClassTestGroup>())
                .Where(classGroup => classGroup == null ||
                                     classGroup.TargetScript == null ||
                                     !AssetFileExists(AssetDatabase.GetAssetPath(classGroup.TargetScript)))
                .ToList();

            if (db.RemoveClassGroups(missingSutGroups, saveChanges: false) > 0)
                changed = true;

            var deletedTests = db.GetAllGeneratedTestEntries()
                .Where(entry => !db.TryGetTestAssetPath(entry.Test, out string testPath) || !AssetFileExists(testPath))
                .ToList();

            if (deletedTests.Count > 0)
            {
                NotifyTestsDeleted(deletedTests);
                if (db.RemoveGeneratedTests(deletedTests.Select(entry => entry.Test), saveChanges: false) > 0)
                    changed = true;
            }

            if (db.PruneEmptyGroups(saveChanges: false) > 0)
                changed = true;

            return changed;
        }

        public static void NotifyTestsDeleted(
            IEnumerable<(ClassTestGroup ClassGroup, MethodTestGroup MethodGroup, GeneratedTestData Test)> entries)
        {
            if (entries == null) return;

            foreach (var entry in entries)
            {
                var test = entry.Test;
                if (test == null) continue;

                string sutName = test.TargetScript != null
                    ? test.TargetScript.name
                    : entry.ClassGroup?.ClassName;
                string methodName = entry.MethodGroup?.MethodName ?? test.SutMethod;

                TelemetryQueue.Enqueue(new TelemetryEvent
                {
                    action = "TestDeleted",
                    status = "SUCCESS",
                    testId = test.GeneratedTestFilePath,
                    sutMethodId = string.IsNullOrEmpty(sutName) ? methodName : $"{sutName}.{methodName}",
                    sceneRelation = test.relatedScene != null ? AssetDatabase.GetAssetPath(test.relatedScene) : string.Empty,
                    prefabRelation = test.relatedPrefab != null ? AssetDatabase.GetAssetPath(test.relatedPrefab) : string.Empty,
                    objectIdRelation = test.relatedObject is { ObjectName: var objectName }
                        ? objectName ?? string.Empty
                        : string.Empty,
                    isPureCSharp = test.IsEditMode
                });
            }
        }

        private static bool AssetFileExists(string assetPath)
        {
            return TryGetAbsoluteFilePath(assetPath, out string absolutePath) && File.Exists(absolutePath);
        }

        private static bool TryGetAbsoluteFilePath(string assetPath, out string absolutePath)
        {
            absolutePath = string.Empty;
            if (string.IsNullOrWhiteSpace(assetPath)) return false;

            try
            {
                string projectRoot = Directory.GetParent(Application.dataPath)?.FullName;
                if (string.IsNullOrWhiteSpace(projectRoot)) return false;

                string normalizedPath = assetPath.Replace('\\', '/');
                string fullPath = Path.GetFullPath(Path.IsPathRooted(normalizedPath)
                    ? normalizedPath
                    : Path.Combine(projectRoot, normalizedPath.Replace('/', Path.DirectorySeparatorChar)));
                string projectPrefix = Path.GetFullPath(projectRoot)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!fullPath.StartsWith(projectPrefix, StringComparison.OrdinalIgnoreCase)) return false;

                absolutePath = fullPath;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
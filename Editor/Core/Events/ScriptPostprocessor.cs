using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace LaundryNDishes.Core
{
    public static class ScriptPostprocessor
    {
        public static bool SyncModifiedScripts(TestDatabase db)
        {
            if (db == null) return false;

            bool changed = false;
            bool telemetryEnabled = LnDConfig.instance != null && LnDConfig.instance.HasTelemetryConsent;

            foreach (var classGroup in db.Classes ?? new System.Collections.Generic.List<ClassTestGroup>())
            {
                if (classGroup?.TargetScript == null) continue;

                string sutAssetPath = AssetDatabase.GetAssetPath(classGroup.TargetScript);
                if (!TryGetLastWriteUtcMs(sutAssetPath, out long sutMtimeUtcMs)) continue;

                bool classSutChanged = false;
                foreach (var methodGroup in classGroup.Methods ?? new System.Collections.Generic.List<MethodTestGroup>())
                {
                    if (methodGroup == null ||
                        sutMtimeUtcMs <= Math.Max(methodGroup.GeneratedAtUtcMs, methodGroup.LastSutModifiedUtcMs))
                        continue;

                    methodGroup.MarkPossiblyOutdated(sutMtimeUtcMs);
                    classSutChanged = true;
                    changed = true;
                }

                if (classSutChanged && telemetryEnabled)
                {
                    TelemetryQueue.Enqueue(new TelemetryEvent
                    {
                        action = "SutEdited",
                        status = "SUCCESS",
                        testId = Path.GetFileNameWithoutExtension(sutAssetPath),
                        sutMethodId = classGroup.ClassName
                    });
                }
            }

            foreach (var entry in db.GetAllGeneratedTestEntries())
            {
                var test = entry.Test;
                if (test == null || !db.TryGetTestAssetPath(test, out string testAssetPath) ||
                    !TryGetLastWriteUtcMs(testAssetPath, out long testMtimeUtcMs))
                    continue;

                if (test.LastTestModifiedUtcMs == 0)
                {
                    test.LastTestModifiedUtcMs = testMtimeUtcMs;
                    changed = true;
                    continue;
                }

                if (testMtimeUtcMs <= test.LastTestModifiedUtcMs) continue;

                test.LastTestModifiedUtcMs = testMtimeUtcMs;
                changed = true;
                if (!telemetryEnabled) continue;

                string sutName = test.TargetScript != null ? test.TargetScript.name : string.Empty;
                TelemetryQueue.Enqueue(new TelemetryEvent
                {
                    action = "TestEdited",
                    status = "SUCCESS",
                    testId = Path.GetFileNameWithoutExtension(testAssetPath),
                    sutMethodId = string.IsNullOrEmpty(sutName) ? test.SutMethod : $"{sutName}.{test.SutMethod}",
                    sceneRelation = test.relatedScene != null ? AssetDatabase.GetAssetPath(test.relatedScene) : string.Empty,
                    prefabRelation = test.relatedPrefab != null ? AssetDatabase.GetAssetPath(test.relatedPrefab) : string.Empty,
                    objectIdRelation = test.relatedObject is { ObjectName: var objectName }
                        ? objectName ?? string.Empty
                        : string.Empty,
                    isPureCSharp = test.IsEditMode
                });
            }

            return changed;
        }

        private static bool TryGetLastWriteUtcMs(string assetPath, out long lastWriteUtcMs)
        {
            lastWriteUtcMs = 0;
            if (!TryGetAbsoluteFilePath(assetPath, out string absolutePath)) return false;

            try
            {
                if (!File.Exists(absolutePath)) return false;
                lastWriteUtcMs = new DateTimeOffset(File.GetLastWriteTimeUtc(absolutePath)).ToUnixTimeMilliseconds();
                return true;
            }
            catch
            {
                return false;
            }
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
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;

namespace LaundryNDishes.Core
{
    public class ScriptPostprocessor : AssetPostprocessor
    {
        private static readonly Dictionary<string, DateTime> LastLogged = new Dictionary<string, DateTime>();

        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            var db = TestDatabase.Instance;
            if (db == null || !LnDConfig.instance.TelemetryEnabled) return;

            var allTests = db.GetAllGeneratedTestData();

            foreach (string path in importedAssets)
            {
                if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) continue;
                if (LastLogged.TryGetValue(path, out var prev) && (DateTime.UtcNow - prev).TotalSeconds < 2) continue;

                var testMatch = allTests.FirstOrDefault(t =>
                    string.Equals(t.GeneratedTestFilePath, path, StringComparison.OrdinalIgnoreCase) ||
                    (t.GeneratedTestScript != null && string.Equals(AssetDatabase.GetAssetPath(t.GeneratedTestScript), path, StringComparison.OrdinalIgnoreCase)));

                if (testMatch != null)
                {
                    LastLogged[path] = DateTime.UtcNow;
                    string sutName = testMatch.TargetScript != null ? testMatch.TargetScript.name : string.Empty;
                    TelemetryQueue.Enqueue(new TelemetryEvent
                    {
                        action = "TestEdited",
                        status = "SUCCESS",
                        testId = Path.GetFileNameWithoutExtension(path),
                        sutMethodId = string.IsNullOrEmpty(sutName) ? testMatch.SutMethod : $"{sutName}.{testMatch.SutMethod}",
                        sceneRelation = testMatch.relatedScene ? AssetDatabase.GetAssetPath(testMatch.relatedScene) : string.Empty,
                        prefabRelation = testMatch.relatedPrefab ? AssetDatabase.GetAssetPath(testMatch.relatedPrefab) : string.Empty,
                        objectIdRelation = testMatch.relatedObject is { ObjectName: var objName } ? (objName ?? string.Empty) : string.Empty,
                        isPureCSharp = testMatch.IsEditMode
                    });
                    continue;
                }

                bool isSut = db.Classes.Any(c =>
                    c.TargetScript != null && string.Equals(AssetDatabase.GetAssetPath(c.TargetScript), path, StringComparison.OrdinalIgnoreCase));

                if (isSut)
                {
                    LastLogged[path] = DateTime.UtcNow;
                    TelemetryQueue.Enqueue(new TelemetryEvent
                    {
                        action = "SutEdited",
                        status = "SUCCESS",
                        testId = Path.GetFileNameWithoutExtension(path),
                        sutMethodId = Path.GetFileNameWithoutExtension(path)
                    });
                }
            }
        }
    }
}
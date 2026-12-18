using System;
using System.Linq;
using LaundryNDishes.Core;
using UnityEditor;
using UnityEngine;

namespace com.esdrascaleb.laundryndishes.Core
{
    /// <summary>
    /// Esta classe atua como um "zelador", monitorando a exclusão de assets
    /// para manter o TestDatabase limpo e sem referências quebradas.
    /// Works with the three-level hierarchy: ClassTestGroup → MethodTestGroup → GeneratedTestData.
    /// </summary>
    public class DatabaseJanitor : AssetModificationProcessor
    {
        /// <summary>
        /// Este método é chamado pela Unity automaticamente ANTES de um asset ser deletado.
        /// </summary>
        private static AssetDeleteResult OnWillDeleteAsset(string assetPath, RemoveAssetOptions options)
        {
            // 1. Ignora se o arquivo sendo deletado não for um script C#.
            if (!assetPath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                return AssetDeleteResult.DidNotDelete;
            }

            // 2. Carrega a instância do nosso banco de dados.
            var db = LaundryNDishes.Core.TestDatabase.Instance;
            if (db == null || db.Classes == null || db.Classes.Count == 0)
            {
                return AssetDeleteResult.DidNotDelete;
            }

            int generatedTestsRemoved = 0;
            int methodGroupsRemoved = 0;
            int classGroupsRemoved = 0;

            // 3. Percorre de trás para frente: ClassTestGroup → MethodTestGroup → GeneratedTestData.
            for (int ci = db.Classes.Count - 1; ci >= 0; ci--)
            {
                var classGroup = db.Classes[ci];
                string classTargetPath = classGroup.TargetScript != null
                    ? AssetDatabase.GetAssetPath(classGroup.TargetScript)
                    : null;
                bool classTargetDeleted = string.Equals(classTargetPath, assetPath, StringComparison.OrdinalIgnoreCase);

                if (classTargetDeleted)
                {
                    if (classGroup.Methods != null)
                    {
                        foreach (var methodGroup in classGroup.Methods)
                        {
                            generatedTestsRemoved += methodGroup.GeneratedTests?.Count ?? 0;
                        }
                        methodGroupsRemoved += classGroup.Methods.Count;
                    }

                    db.Classes.RemoveAt(ci);
                    classGroupsRemoved++;
                    continue;
                }

                if (classGroup.Methods == null)
                {
                    db.Classes.RemoveAt(ci);
                    classGroupsRemoved++;
                    continue;
                }

                for (int mi = classGroup.Methods.Count - 1; mi >= 0; mi--)
                {
                    var methodGroup = classGroup.Methods[mi];
                    if (methodGroup.GeneratedTests != null)
                    {
                        var deletedTests = methodGroup.GeneratedTests.Where(testData =>
                        {
                            string generatedPath = testData.GeneratedTestScript != null
                                ? AssetDatabase.GetAssetPath(testData.GeneratedTestScript)
                                : null;

                            if (string.Equals(generatedPath, assetPath, StringComparison.OrdinalIgnoreCase))
                                return true;

                            if (!string.IsNullOrEmpty(testData.GeneratedTestFilePath) &&
                                string.Equals(testData.GeneratedTestFilePath, assetPath, StringComparison.OrdinalIgnoreCase))
                                return true;

                            string sutPath = testData.TargetScript != null
                                ? AssetDatabase.GetAssetPath(testData.TargetScript)
                                : null;

                            return string.Equals(sutPath, assetPath, StringComparison.OrdinalIgnoreCase);
                        }).ToList();

                        foreach (var testData in deletedTests)
                        {
                            string testId = !string.IsNullOrEmpty(testData.GeneratedTestFilePath)
                                ? testData.GeneratedTestFilePath
                                : assetPath;

                            string sutName = testData.TargetScript != null ? testData.TargetScript.name : classGroup.ClassName;
                            string sutMethodId = string.IsNullOrEmpty(sutName)
                                ? methodGroup.MethodName
                                : $"{sutName}.{methodGroup.MethodName}";

                            TelemetryQueue.Enqueue(new LaundryNDishes.Core.TelemetryEvent
                            {
                                action = "TestDeleted",
                                status = "SUCCESS",
                                testId = testId,
                                sutMethodId = sutMethodId,
                                sceneRelation = testData.relatedScene != null ? AssetDatabase.GetAssetPath(testData.relatedScene) : string.Empty,
                                prefabRelation = testData.relatedPrefab != null ? AssetDatabase.GetAssetPath(testData.relatedPrefab) : string.Empty,
                                objectIdRelation = testData.relatedObject.ObjectName,
                                isPureCSharp = testData.IsEditMode
                            });
                        }

                        int removed = methodGroup.GeneratedTests.RemoveAll(t => deletedTests.Contains(t));
                        generatedTestsRemoved += removed;
                    }

                    // Remove MethodTestGroup que ficou sem testes.
                    if (methodGroup.GeneratedTests == null || methodGroup.GeneratedTests.Count == 0)
                    {
                        classGroup.Methods.RemoveAt(mi);
                        methodGroupsRemoved++;
                    }
                }

                // Remove ClassTestGroup que ficou sem métodos.
                if (classGroup.Methods.Count == 0)
                {
                    db.Classes.RemoveAt(ci);
                    classGroupsRemoved++;
                }
            }

            int totalRemoved = generatedTestsRemoved + methodGroupsRemoved + classGroupsRemoved;

            // 4. Se removemos algo, marca o banco de dados como "sujo" para persistir no disco.
            if (totalRemoved > 0)
            {
                EditorUtility.SetDirty(db);
                AssetDatabase.SaveAssets();
                Debug.Log(
                    $"[DatabaseJanitor] Removidos {generatedTestsRemoved} teste(s), {methodGroupsRemoved} método(s) e {classGroupsRemoved} classe(s) órfãos do TestDatabase devido à exclusão de '{assetPath}'."
                );
            }

            // 5. Permite que a Unity continue com a exclusão do arquivo.
            return AssetDeleteResult.DidNotDelete;
        }
    }
}
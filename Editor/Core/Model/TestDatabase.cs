using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LaundryNDishes.Core
{
    [CreateAssetMenu(fileName = "TestDatabase", menuName = "LnD Test Generation/Test Database")]
    public class TestDatabase : ScriptableObject
    {
        public List<ClassTestGroup> Classes = new List<ClassTestGroup>();

        [HideInInspector] public string CurrentTargetClassName = "";

        private static TestDatabase _instance;

        public static TestDatabase Instance
        {
            get
            {
                var activeDatabase = LnDConfig.instance.ActiveDatabase;
                if (activeDatabase != null)
                {
                    _instance = activeDatabase;
                    return _instance;
                }

                if (_instance != null) return _instance;

                string[] guids = AssetDatabase.FindAssets("t:TestDatabase");
                if (guids.Length > 0)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[0]);
                    _instance = AssetDatabase.LoadAssetAtPath<TestDatabase>(path);
                }
                else
                {
                    _instance = CreateInstance<TestDatabase>();
                    string path = "Assets/Editor/Data";
                    if (!Directory.Exists(path))
                    {
                        Directory.CreateDirectory(path);
                    }
                    AssetDatabase.CreateAsset(_instance, $"{path}/TestDatabase.asset");
                    AssetDatabase.SaveAssets();
                }

                return _instance;
            }
        }

        [UnityEditor.Callbacks.DidReloadScripts]
        private static void OnScriptsReloaded()
        {
            var db = Instance;
            db?.SyncOnDomainReload();
        }

        private void SyncOnDomainReload()
        {
            bool dirty = ResolvePendingScripts();
            dirty |= DatabaseJanitor.SyncDeletedAssets(this);
            dirty |= ScriptPostprocessor.SyncModifiedScripts(this);

            if (dirty)
            {
                EditorUtility.SetDirty(this);
                AssetDatabase.SaveAssets();
            }
            TelemetrySender.FlushOnDomainReload();
            TriggerPendingAutoRuns();
        }

        #region Hierarchy Lookup & Creation

        public ClassTestGroup FindClassGroup(MonoScript targetScript)
        {
            if (targetScript == null) return null;
            return Classes.FirstOrDefault(c => c.TargetScript == targetScript);
        }

        public ClassTestGroup GetOrCreateClassGroup(MonoScript targetScript)
        {
            if (targetScript == null) return null;

            var classGroup = FindClassGroup(targetScript);
            if (classGroup == null)
            {
                classGroup = new ClassTestGroup(targetScript);
                Classes.Add(classGroup);
            }

            return classGroup;
        }

        public MethodTestGroup FindMethodGroup(MonoScript targetScript, string sutMethod)
        {
            if (targetScript == null || string.IsNullOrEmpty(sutMethod)) return null;

            var classGroup = FindClassGroup(targetScript);
            return classGroup?.Methods.FirstOrDefault(m => m.MethodName == sutMethod);
        }

        public MethodTestGroup GetOrCreateMethodGroup(MonoScript targetScript, string sutMethod, string intention = null)
        {
            var classGroup = GetOrCreateClassGroup(targetScript);
            if (classGroup == null || string.IsNullOrEmpty(sutMethod)) return null;

            var methodGroup = classGroup.Methods.FirstOrDefault(m => m.MethodName == sutMethod);
            if (methodGroup == null)
            {
                methodGroup = new MethodTestGroup(sutMethod, intention ?? string.Empty);
                classGroup.Methods.Add(methodGroup);
            }
            else if (!string.IsNullOrEmpty(intention) && string.IsNullOrEmpty(methodGroup.Intention))
            {
                methodGroup.Intention = intention;
            }

            return methodGroup;
        }

        #endregion

        #region Add & Query GeneratedTestData

        public GeneratedTestData AddGeneratedTestData(
            MonoScript targetScript,
            PromptContextData context,
            MonoScript generatedTestScript = null)
        {
            if (targetScript == null || context == null || string.IsNullOrEmpty(context.TargetMethod))
                return null;

            return AddGeneratedTestData(
                targetScript,
                context.TargetMethod,
                context.Intention,
                context.CurrentTestCase,
                context.RelatedPrefab,
                context.RelatedScene,
                context.RelatedObject,
                context.IsPureCSharp,
                generatedTestScript
            );
        }

        public GeneratedTestData AddGeneratedTestData(
            MonoScript targetScript,
            string sutMethod,
            string intention = null,
            TestCaseData testCase = null,
            GameObject relatedPrefab = null,
            SceneAsset relatedScene = null,
            GameObject relatedObject = null,
            bool isEditMode = false,
            MonoScript generatedTestScript = null)
        {
            var methodGroup = GetOrCreateMethodGroup(targetScript, sutMethod, intention);
            if (methodGroup == null) return null;

            var testEntry = new GeneratedTestData(
                targetScript,
                sutMethod,
                generatedTestScript,
                isEditMode,
                testCase,
                relatedPrefab,
                relatedScene,
                relatedObject
            );
            methodGroup.GeneratedTests.Add(testEntry);

            return testEntry;
        }

        public GeneratedTestData FindGeneratedTestData(
            MonoScript targetScript,
            PromptContextData context,
            bool matchAnyTestCaseWhenNull = false)
        {
            if (targetScript == null || context == null || string.IsNullOrEmpty(context.TargetMethod))
                return null;

            return FindGeneratedTestData(
                targetScript,
                context.TargetMethod,
                context.CurrentTestCase,
                context.RelatedPrefab,
                context.RelatedScene,
                context.RelatedObject,
                matchAnyTestCaseWhenNull
            );
        }

        public GeneratedTestData FindGeneratedTestData(
            MonoScript targetScript,
            string sutMethod,
            TestCaseData testCase = null,
            GameObject relatedPrefab = null,
            SceneAsset relatedScene = null,
            GameObject relatedObject = null,
            bool matchAnyTestCaseWhenNull = false)
        {
            var methodGroup = FindMethodGroup(targetScript, sutMethod);
            if (methodGroup == null) return null;

            return methodGroup.GeneratedTests.FirstOrDefault(t =>
                t.SutMethod == sutMethod &&
                t.MatchesContext(testCase, relatedPrefab, relatedScene, relatedObject, matchAnyTestCaseWhenNull));
        }

        public List<GeneratedTestData> FindGeneratedTestsForContext(
            MonoScript targetScript,
            PromptContextData context,
            bool onlyValid = true,
            bool matchAnyTestCaseWhenNull = true)
        {
            var results = new List<GeneratedTestData>();
            if (targetScript == null || context == null || string.IsNullOrEmpty(context.TargetMethod))
                return results;

            var methodGroup = FindMethodGroup(targetScript, context.TargetMethod);
            if (methodGroup == null) return results;

            foreach (var test in methodGroup.GeneratedTests)
            {
                if (test.SutMethod != context.TargetMethod) continue;
                if (onlyValid && !test.HasValidTest) continue;

                if (test.MatchesContext(
                    context.CurrentTestCase,
                    context.RelatedPrefab,
                    context.RelatedScene,
                    context.RelatedObject,
                    matchAnyTestCaseWhenNull))
                {
                    results.Add(test);
                }
            }

            return results;
        }

        public bool HasTest(
            MonoScript targetScript,
            PromptContextData context,
            bool matchAnyTestCaseWhenNull = true)
        {
            return FindGeneratedTestsForContext(
                targetScript,
                context,
                onlyValid: true,
                matchAnyTestCaseWhenNull: matchAnyTestCaseWhenNull).Count > 0;
        }

        public bool HasTest(
            MonoScript targetScript,
            string sutMethod,
            TestCaseData testCase = null,
            GameObject relatedPrefab = null,
            SceneAsset relatedScene = null,
            GameObject relatedObject = null,
            bool matchAnyTestCaseWhenNull = true)
        {
            var methodGroup = FindMethodGroup(targetScript, sutMethod);
            if (methodGroup == null) return false;

            return methodGroup.GeneratedTests.Exists(t =>
                t.SutMethod == sutMethod &&
                t.HasValidTest &&
                t.MatchesContext(testCase, relatedPrefab, relatedScene, relatedObject, matchAnyTestCaseWhenNull));
        }

        public List<GeneratedTestData> GetAllGeneratedTestData()
        {
            var all = new List<GeneratedTestData>();
            if (Classes == null) return all;

            foreach (var classGroup in Classes)
            {
                if (classGroup?.Methods == null) continue;
                foreach (var methodGroup in classGroup.Methods)
                {
                    if (methodGroup?.GeneratedTests != null)
                    {
                        all.AddRange(methodGroup.GeneratedTests);
                    }
                }
            }
            return all;
        }

        public List<(ClassTestGroup ClassGroup, MethodTestGroup MethodGroup, GeneratedTestData Test)> GetAllGeneratedTestEntries()
        {
            var entries = new List<(ClassTestGroup, MethodTestGroup, GeneratedTestData)>();
            if (Classes == null) return entries;

            foreach (var classGroup in Classes)
            {
                if (classGroup?.Methods == null) continue;
                foreach (var methodGroup in classGroup.Methods)
                {
                    if (methodGroup?.GeneratedTests == null) continue;
                    entries.AddRange(methodGroup.GeneratedTests
                        .Where(test => test != null)
                        .Select(test => (classGroup, methodGroup, test)));
                }
            }

            return entries;
        }

        public bool TryGetMethodGroupAt(int classIndex, int methodIndex, out ClassTestGroup classGroup, out MethodTestGroup methodGroup)
        {
            classGroup = null;
            methodGroup = null;
            if (Classes == null || classIndex < 0 || classIndex >= Classes.Count) return false;

            classGroup = Classes[classIndex];
            if (classGroup?.Methods == null || methodIndex < 0 || methodIndex >= classGroup.Methods.Count)
            {
                classGroup = null;
                return false;
            }

            methodGroup = classGroup.Methods[methodIndex];
            return methodGroup != null;
        }

        public bool TryGetTestAssetPath(GeneratedTestData test, out string assetPath)
        {
            assetPath = string.Empty;
            if (test == null) return false;

            string path = test.GeneratedTestScript != null
                ? AssetDatabase.GetAssetPath(test.GeneratedTestScript)
                : string.Empty;
            if (string.IsNullOrWhiteSpace(path))
                path = test.GeneratedTestFilePath;
            if (string.IsNullOrWhiteSpace(path)) return false;

            if (!TryGetAbsoluteAssetPath(path, out string absolutePath)) return false;
            if (!absolutePath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) return false;

            string projectRoot = GetProjectRoot();
            string projectPrefix = projectRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            assetPath = absolutePath.Substring(projectPrefix.Length).Replace('\\', '/');
            return assetPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase);
        }

        public int RemoveGeneratedTests(IEnumerable<GeneratedTestData> generatedTests, bool saveChanges = true)
        {
            var targets = new HashSet<GeneratedTestData>(
                generatedTests?.Where(test => test != null) ?? Enumerable.Empty<GeneratedTestData>());
            if (targets.Count == 0 || Classes == null) return 0;

            int removed = 0;
            foreach (var classGroup in Classes)
            {
                if (classGroup?.Methods == null) continue;
                foreach (var methodGroup in classGroup.Methods)
                {
                    if (methodGroup?.GeneratedTests == null) continue;
                    removed += methodGroup.GeneratedTests.RemoveAll(test => targets.Contains(test));
                }
            }

            bool pruned = PruneEmptyGroupsInternal();
            if (saveChanges && (removed > 0 || pruned))
                SaveDatabase();
            return removed;
        }

        public int PruneEmptyGroups(bool saveChanges = true)
        {
            bool changed = PruneEmptyGroupsInternal();
            if (changed && saveChanges) SaveDatabase();
            return changed ? 1 : 0;
        }

        public List<GeneratedTestData> DeleteGeneratedTestAssets(IEnumerable<GeneratedTestData> generatedTests)
        {
            var snapshots = generatedTests?.Where(test => test != null)
                .Distinct()
                .Select(test =>
                {
                    bool hasPath = TryGetTestAssetPath(test, out string path);
                    return (Test: test, HasPath: hasPath, Path: path);
                })
                .ToList() ?? new List<(GeneratedTestData Test, bool HasPath, string Path)>();
            var deleted = new List<GeneratedTestData>();

            foreach (var snapshot in snapshots)
            {
                if (!snapshot.HasPath)
                {
                    if (snapshot.Test.GeneratedTestScript == null && string.IsNullOrWhiteSpace(snapshot.Test.GeneratedTestFilePath))
                        deleted.Add(snapshot.Test);
                    else
                        LaundryNDishes.Core.LnDLog.LogWarning("[TestDatabase] Refusing to delete a generated test with an unsafe or unresolved asset path.");
                    continue;
                }

                if (AssetDatabase.DeleteAsset(snapshot.Path) || !AssetFileExists(snapshot.Path))
                    deleted.Add(snapshot.Test);
                else
                    LaundryNDishes.Core.LnDLog.LogWarning($"[TestDatabase] Could not delete generated test asset '{snapshot.Path}'. Its database entry was preserved.");
            }

            if (deleted.Count > 0)
            {
                var deletedTests = new HashSet<GeneratedTestData>(deleted);
                var deletedEntries = GetAllGeneratedTestEntries()
                    .Where(entry => deletedTests.Contains(entry.Test))
                    .ToList();
                DatabaseJanitor.NotifyTestsDeleted(deletedEntries);
                RemoveGeneratedTests(deleted);
            }

            return deleted;
        }

        public int RemoveClassGroups(IEnumerable<ClassTestGroup> classGroups, bool saveChanges = true)
        {
            if (Classes == null) return 0;
            var targets = new HashSet<ClassTestGroup>(
                classGroups?.Where(group => group != null) ?? Enumerable.Empty<ClassTestGroup>());
            if (targets.Count == 0) return 0;

            int removed = Classes.RemoveAll(group => targets.Contains(group));
            bool pruned = PruneEmptyGroupsInternal();
            if (saveChanges && (removed > 0 || pruned)) SaveDatabase();
            return removed;
        }

        public int RemoveClassGroupsForTargetPath(string assetPath)
        {
            if (string.IsNullOrWhiteSpace(assetPath) || Classes == null) return 0;
            var targets = Classes.Where(group => group?.TargetScript != null &&
                string.Equals(AssetDatabase.GetAssetPath(group.TargetScript), assetPath, StringComparison.OrdinalIgnoreCase))
                .ToList();
            return RemoveClassGroups(targets);
        }

        private bool PruneEmptyGroupsInternal()
        {
            if (Classes == null) return false;
            bool changed = false;

            for (int ci = Classes.Count - 1; ci >= 0; ci--)
            {
                var classGroup = Classes[ci];
                if (classGroup?.Methods == null)
                {
                    Classes.RemoveAt(ci);
                    changed = true;
                    continue;
                }

                for (int mi = classGroup.Methods.Count - 1; mi >= 0; mi--)
                {
                    var methodGroup = classGroup.Methods[mi];
                    if (methodGroup?.GeneratedTests == null)
                    {
                        classGroup.Methods.RemoveAt(mi);
                        changed = true;
                        continue;
                    }

                    if (methodGroup.GeneratedTests.RemoveAll(test => test == null) > 0)
                        changed = true;
                    if (methodGroup.GeneratedTests.Count == 0)
                    {
                        classGroup.Methods.RemoveAt(mi);
                        changed = true;
                    }
                }

                if (classGroup.Methods.Count == 0)
                {
                    Classes.RemoveAt(ci);
                    changed = true;
                }
            }

            return changed;
        }

        private void SaveDatabase()
        {
            EditorUtility.SetDirty(this);
            AssetDatabase.SaveAssets();
        }

        #endregion

        #region Synchronization

        private void TriggerPendingAutoRuns()
        {
            var config = LnDConfig.instance;
            if (config == null || !config.TestAfterGeneration) return;
            if (Application.isBatchMode) return;

            var pending = GetAllGeneratedTestData()
                .Where(t => t != null && t.PendingAutoRun && t.GeneratedTestScript != null && t.IndividualTests != null && t.IndividualTests.Count > 0)
                .ToList();

            if (pending.Count == 0) return;

            foreach (var test in pending)
                test.PendingAutoRun = false;

            EditorUtility.SetDirty(this);
            AssetDatabase.SaveAssets();

            EditorApplication.delayCall += async () =>
            {
                var executor = new TestExecutor();
                await executor.RunGeneratedTestsAsync(pending);
            };
        }

        public bool ResolvePendingScripts()
        {
            bool changed = false;
            if (Classes == null) return false;

            for (int ci = Classes.Count - 1; ci >= 0; ci--)
            {
                var classGroup = Classes[ci];
                if (classGroup == null)
                {
                    Classes.RemoveAt(ci);
                    changed = true;
                    continue;
                }

                if (classGroup.Methods == null)
                {
                    classGroup.Methods = new List<MethodTestGroup>();
                    changed = true;
                    continue;
                }

                for (int mi = classGroup.Methods.Count - 1; mi >= 0; mi--)
                {
                    var methodGroup = classGroup.Methods[mi];
                    if (methodGroup == null)
                    {
                        classGroup.Methods.RemoveAt(mi);
                        changed = true;
                        continue;
                    }

                    if (methodGroup.GeneratedTests == null)
                    {
                        methodGroup.GeneratedTests = new List<GeneratedTestData>();
                        changed = true;
                        continue;
                    }

                    for (int i = methodGroup.GeneratedTests.Count - 1; i >= 0; i--)
                    {
                        var test = methodGroup.GeneratedTests[i];
                        if (test == null)
                        {
                            methodGroup.GeneratedTests.RemoveAt(i);
                            changed = true;
                            continue;
                        }

                        bool connectedScript = false;
                        if (test.GeneratedTestScript == null && !string.IsNullOrEmpty(test.GeneratedTestFilePath))
                        {
                            if (TryGetTestAssetPath(test, out string testAssetPath))
                            {
                                var scriptAsset = AssetDatabase.LoadAssetAtPath<MonoScript>(testAssetPath);
                                if (scriptAsset != null)
                                {
                                    test.GeneratedTestScript = scriptAsset;
                                    connectedScript = true;
                                    changed = true;
                                }
                            }
                        }

                        if (test.GeneratedTestScript != null)
                        {
                            if ((connectedScript || test.LastTestModifiedUtcMs == 0) &&
                                TryGetTestAssetPath(test, out string resolvedAssetPath) &&
                                TryGetAbsoluteAssetPath(resolvedAssetPath, out string absoluteTestPath) &&
                                File.Exists(absoluteTestPath))
                            {
                                try
                                {
                                    long testMtimeUtcMs = new DateTimeOffset(File.GetLastWriteTimeUtc(absoluteTestPath))
                                        .ToUnixTimeMilliseconds();
                                    if (testMtimeUtcMs > 0 && test.LastTestModifiedUtcMs != testMtimeUtcMs)
                                    {
                                        test.LastTestModifiedUtcMs = testMtimeUtcMs;
                                        changed = true;
                                    }
                                }
                                catch (Exception ex)
                                {
                                    LaundryNDishes.Core.LnDLog.LogWarning($"[TestDatabase] Could not read test timestamp for '{resolvedAssetPath}': {ex.Message}");
                                }
                            }

                            Type scriptType = test.GeneratedTestScript.GetClass();
                            if (scriptType != null)
                            {
                                if (test.IndividualTests == null)
                                {
                                    test.IndividualTests = new List<IndividualTestResult>();
                                    changed = true;
                                }

                                string className = scriptType.FullName ?? scriptType.Name;
                                var updatedList = new List<IndividualTestResult>();

                                foreach (var method in ScriptMethodAnalyzer.GetTestMethods(scriptType))
                                {
                                    string testName = method.Name;
                                    string fullName = $"{className}.{testName}";

                                    var existingTest = test.IndividualTests.Find(it => it.MethodName == testName);
                                    if (existingTest != null)
                                    {
                                        if (existingTest.FullName != fullName)
                                            changed = true;
                                        existingTest.FullName = fullName;
                                        updatedList.Add(existingTest);
                                    }
                                    else
                                    {
                                        updatedList.Add(new IndividualTestResult
                                        {
                                            MethodName = testName,
                                            FullName = fullName,
                                            Status = SingleTestStatus.Unknown
                                        });
                                        changed = true;
                                    }
                                }

                                if (test.IndividualTests.Count != updatedList.Count)
                                    changed = true;

                                test.IndividualTests = updatedList;
                            }
                        }
                    }

                    if (methodGroup.GeneratedTests.Count == 0)
                    {
                        classGroup.Methods.RemoveAt(mi);
                        changed = true;
                    }
                }

                if (classGroup.Methods.Count == 0)
                {
                    Classes.RemoveAt(ci);
                    changed = true;
                }
            }

            if (changed)
            {
                LaundryNDishes.Core.LnDLog.Log("[TestDatabase] Referências e timestamps dos scripts de teste foram sincronizados.");
            }

            return changed;
        }

        private static bool AssetFileExists(string assetPath)
        {
            return TryGetAbsoluteAssetPath(assetPath, out string absolutePath) && File.Exists(absolutePath);
        }

        private static bool TryGetAbsoluteAssetPath(string assetPath, out string absolutePath)
        {
            absolutePath = string.Empty;
            if (string.IsNullOrWhiteSpace(assetPath)) return false;

            try
            {
                string projectRoot = GetProjectRoot();
                string normalizedPath = assetPath.Replace('\\', '/');
                string fullPath = Path.GetFullPath(Path.IsPathRooted(normalizedPath)
                    ? normalizedPath
                    : Path.Combine(projectRoot, normalizedPath.Replace('/', Path.DirectorySeparatorChar)));
                string assetsRoot = Path.GetFullPath(Application.dataPath)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!fullPath.StartsWith(assetsRoot, StringComparison.OrdinalIgnoreCase)) return false;

                absolutePath = fullPath;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string GetProjectRoot()
        {
            return Path.GetFullPath(Directory.GetParent(Application.dataPath)?.FullName ?? Application.dataPath);
        }

        #endregion
    }
}

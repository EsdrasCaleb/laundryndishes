using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace LaundryNDishes.Core
{
    [CreateAssetMenu(fileName = "TestDatabase", menuName = "Laundry & Dishes/Test Database")]
    public class TestDatabase : ScriptableObject
    {
        public List<ClassTestGroup> Classes = new List<ClassTestGroup>();

        [HideInInspector] public string CurrentTargetClassName = "";

        private static TestDatabase _instance;

        public static TestDatabase Instance
        {
            get
            {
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
            if (db != null)
            {
                db.ResolvePendingScripts();
                db.TriggerPendingAutoRuns();
            }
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
            foreach (var classGroup in Classes)
            {
                if (classGroup.Methods == null) continue;
                foreach (var methodGroup in classGroup.Methods)
                {
                    if (methodGroup.GeneratedTests != null)
                    {
                        all.AddRange(methodGroup.GeneratedTests);
                    }
                }
            }
            return all;
        }

        #endregion

        #region Synchronization
        
        private void TriggerPendingAutoRuns()
        {
            var config = LnDConfig.instance;
            if (config == null || !config.TestAfterGeneration) return;
            if (Application.isBatchMode) return;

            var pending = GetAllGeneratedTestData()
                .Where(t => t.PendingAutoRun && t.GeneratedTestScript != null && t.IndividualTests != null && t.IndividualTests.Count > 0)
                .ToList();

            if (pending.Count == 0) return;

            // Separa EditMode e PlayMode (cada TestRunnerApi.Execute roda um TestMode por vez)
            var editBatch = pending.Where(t => t.IsEditMode).ToList();
            var playBatch = pending.Where(t => !t.IsEditMode).ToList();

            // Se houver os dois, roda EditMode primeiro e deixa PlayMode pendente para logo depois
            var currentBatch = editBatch.Count > 0 ? editBatch : playBatch;
            bool isEditMode = editBatch.Count > 0;

            var asmAsset = isEditMode ? config.EditorTestAssembly : config.PlayModeTestAssembly;
            if (asmAsset == null)
            {
                foreach (var t in currentBatch) t.PendingAutoRun = false;
                EditorUtility.SetDirty(this);
                AssetDatabase.SaveAssets();
                return;
            }

            foreach (var t in currentBatch)
                t.PendingAutoRun = false;

            EditorUtility.SetDirty(this);
            AssetDatabase.SaveAssets();

            string assemblyName = asmAsset.name;
            TestMode mode = isEditMode ? TestMode.EditMode : TestMode.PlayMode;
            bool hasMorePlayMode = isEditMode && playBatch.Count > 0;

            EditorApplication.delayCall += async () =>
            {
                var executor = new TestExecutor();
                await executor.RunBatch(assemblyName, currentBatch, mode);

                if (hasMorePlayMode && Instance != null)
                {
                    Instance.TriggerPendingAutoRuns();
                }
            };
        }

        public void ResolvePendingScripts()
        {
            bool needsSave = false;

            for (int ci = Classes.Count - 1; ci >= 0; ci--)
            {
                var classGroup = Classes[ci];
                if (classGroup.Methods == null)
                {
                    classGroup.Methods = new List<MethodTestGroup>();
                    continue;
                }

                for (int mi = classGroup.Methods.Count - 1; mi >= 0; mi--)
                {
                    var methodGroup = classGroup.Methods[mi];
                    if (methodGroup.GeneratedTests == null)
                    {
                        methodGroup.GeneratedTests = new List<GeneratedTestData>();
                        continue;
                    }

                    for (int i = methodGroup.GeneratedTests.Count - 1; i >= 0; i--)
                    {
                        var test = methodGroup.GeneratedTests[i];

                        if (test.GeneratedTestScript == null && !string.IsNullOrEmpty(test.GeneratedTestFilePath))
                        {
                            if (!File.Exists(test.GeneratedTestFilePath))
                            {
                                Debug.LogWarning($"[TestDatabase] O arquivo de teste '{test.GeneratedTestFilePath}' não foi encontrado. Removendo entrada órfã.");
                                methodGroup.GeneratedTests.RemoveAt(i);
                                needsSave = true;
                                continue;
                            }

                            var scriptAsset = AssetDatabase.LoadAssetAtPath<MonoScript>(test.GeneratedTestFilePath);
                            if (scriptAsset != null)
                            {
                                test.GeneratedTestScript = scriptAsset;
                                needsSave = true;
                            }
                        }

                        if (test.GeneratedTestScript != null)
                        {
                            Type scriptType = test.GeneratedTestScript.GetClass();
                            if (scriptType != null)
                            {
                                if (test.IndividualTests == null)
                                    test.IndividualTests = new List<IndividualTestResult>();

                                string className = scriptType.FullName ?? scriptType.Name;
                                var updatedList = new List<IndividualTestResult>();

                                foreach (var method in ScriptMethodAnalyzer.GetTestMethods(scriptType))
                                {
                                    string testName = method.Name;
                                    string fullName = $"{className}.{testName}";

                                    var existingTest = test.IndividualTests.Find(it => it.MethodName == testName);
                                    if (existingTest != null)
                                    {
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
                                        needsSave = true;
                                    }
                                }

                                if (test.IndividualTests.Count != updatedList.Count)
                                    needsSave = true;

                                test.IndividualTests = updatedList;
                            }
                        }
                    }

                    if (methodGroup.GeneratedTests.Count == 0)
                    {
                        classGroup.Methods.RemoveAt(mi);
                        needsSave = true;
                    }
                }

                if (classGroup.Methods.Count == 0)
                {
                    Classes.RemoveAt(ci);
                    needsSave = true;
                }
            }

            if (needsSave)
            {
                EditorUtility.SetDirty(this);
                AssetDatabase.SaveAssets();
                Debug.Log("[TestDatabase] Referências de scripts recém-gerados foram conectadas com sucesso!");
            }
        }

        #endregion
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace LaundryNDishes.Core
{
    public class TestExecutor
    {
        public enum State { Idle, Running, Finished }
        public State CurrentState { get; private set; } = State.Idle;

        public bool IsDone => CurrentState == State.Finished;
        public (bool Passed, int PassCount, int FailCount)? TestResult { get; private set; }

        public async Task Run(string assemblyName, string className, TestMode mode, string[] specificTestNames = null)
        {
            if (CurrentState != State.Idle)
            {
                LnDLog.LogWarning("[TestExecutor] Já está em execução.");
                return;
            }

            CurrentState = State.Running;
            try
            {
                string[] namesToRun = specificTestNames != null && specificTestNames.Length > 0
                    ? specificTestNames
                    : new[] { className };

                var filter = new Filter
                {
                    testMode = mode,
                    assemblyNames = new[] { assemblyName },
                    testNames = namesToRun
                };

                // Passamos o className para o callback saber qual registro atualizar no banco
                var testCallbacks = new TestResultCallback(className);
                var api = ScriptableObject.CreateInstance<TestRunnerApi>();
                api.RegisterCallbacks(testCallbacks);
                api.Execute(new ExecutionSettings(filter));

                TestResult = await testCallbacks.CompletionSource.Task;
            }
            catch (Exception ex)
            {
                LnDLog.LogException(ex);
                TestResult = (false, 0, 0);
            }
            finally
            {
                CurrentState = State.Finished;
            }
        }
        
        public async Task RunGeneratedTestsAsync(IEnumerable<GeneratedTestData> generatedTests)
        {
            if (CurrentState != State.Idle)
            {
                LnDLog.LogWarning("[TestExecutor] Já está em execução.");
                return;
            }

            var tests = generatedTests?.Where(test => test != null && test.GeneratedTestScript != null)
                .Distinct()
                .ToList() ?? new List<GeneratedTestData>();
            if (tests.Count == 0) return;

            var config = LnDConfig.instance;
            CurrentState = State.Running;
            try
            {
                await RunConfiguredBatchAsync(
                    tests.Where(test => test.IsEditMode).ToList(),
                    config?.EditorTestAssembly != null ? config.EditorTestAssembly.name : null,
                    TestMode.EditMode);
                await RunConfiguredBatchAsync(
                    tests.Where(test => !test.IsEditMode).ToList(),
                    config?.PlayModeTestAssembly != null ? config.PlayModeTestAssembly.name : null,
                    TestMode.PlayMode);
            }
            finally
            {
                CurrentState = State.Finished;
            }
        }

        private async Task RunConfiguredBatchAsync(List<GeneratedTestData> tests, string assemblyName, TestMode mode)
        {
            if (tests.Count == 0) return;
            if (string.IsNullOrEmpty(assemblyName))
            {
                LnDLog.LogWarning($"[TestExecutor] No {mode} test assembly is configured; that batch was not run.");
                return;
            }

            await RunBatchCoreAsync(assemblyName, tests, mode);
        }

        private async Task RunBatchCoreAsync(string assemblyName, List<GeneratedTestData> testDataList, TestMode mode)
        {
            var targetClassNames = new HashSet<string>();
            var testMethodFullNames = new List<string>();

            foreach (var td in testDataList)
            {
                if (td?.GeneratedTestScript == null) continue;
                string cls = td.GeneratedTestScript.GetClass()?.FullName ?? td.GeneratedTestScript.name;
                targetClassNames.Add(cls);

                if (td.IndividualTests != null && td.IndividualTests.Count > 0)
                    testMethodFullNames.AddRange(td.IndividualTests.Where(test => test != null).Select(test => test.FullName));
                else
                    testMethodFullNames.Add(cls);
            }

            if (testMethodFullNames.Count == 0) return;

            try
            {
                var filter = new Filter
                {
                    testMode = mode,
                    assemblyNames = new[] { assemblyName },
                    testNames = testMethodFullNames.Distinct().ToArray()
                };

                var testCallbacks = new TestResultCallback(targetClassNames);
                var api = ScriptableObject.CreateInstance<TestRunnerApi>();
                api.RegisterCallbacks(testCallbacks);
                api.Execute(new ExecutionSettings(filter));

                TestResult = await testCallbacks.CompletionSource.Task;
            }
            catch (Exception ex)
            {
                LnDLog.LogException(ex);
                TestResult = (false, 0, 0);
            }
        }

        private class TestResultCallback : ICallbacks
        {
            public readonly TaskCompletionSource<(bool, int, int)> CompletionSource = new TaskCompletionSource<(bool, int, int)>();
            private readonly HashSet<string> _targetClassNames;

            public TestResultCallback(HashSet<string> targetClassNames)
            {
                _targetClassNames = targetClassNames;
            }
            
            public TestResultCallback(string targetClassName) : this(new HashSet<string> { targetClassName }) {}

            public void RunFinished(ITestResultAdaptor result)
            {
                var filesToDelete = new List<string>();

                try
                {
                    var db = TestDatabase.Instance;
                    if (db != null)
                    {
                        var matchedEntries = db.GetAllGeneratedTestData()
                            .Where(t => t.GeneratedTestScript != null &&
                                        _targetClassNames.Contains(t.GeneratedTestScript.GetClass()?.FullName ?? t.GeneratedTestScript.name))
                            .ToList();

                        // Mapa rápido: FullName da classe de teste -> (entry, isFirstExecution, previouslyPassed)
                        var entryMap = new Dictionary<string, (GeneratedTestData Data, bool IsFirstExec, HashSet<string> PrevPassed)>();

                        foreach (var td in matchedEntries)
                        {
                            string cls = td.GeneratedTestScript.GetClass()?.FullName ?? td.GeneratedTestScript.name;
                            var prevPassed = new HashSet<string>(
                                (td.IndividualTests ?? new List<IndividualTestResult>())
                                    .Where(it => it.hasPassedBefore)
                                    .Select(it => it.FullName)
                            );

                            entryMap[cls] = (td, !td.WasExecuted, prevPassed);
                            td.IndividualTests.Clear();
                        }

                        ExtractIndividualTests(result, entryMap);

                        bool deleteOnFirstFail = LnDConfig.instance != null && LnDConfig.instance.DeleteTestsThatFailInFirstExecution;

                        foreach (var kvp in entryMap.Values)
                        {
                            var td = kvp.Data;
                            if (td.IndividualTests.Count == 0) continue;

                            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                            td.WasExecuted = true;
                            td.LastExecutionUtcMs = nowMs;

                            bool allFailedOnFirstExec =
                                deleteOnFirstFail &&
                                kvp.IsFirstExec &&
                                td.IndividualTests.All(it => it.Status == SingleTestStatus.Failed && !it.hasPassedBefore);

                            if (allFailedOnFirstExec)
                            {
                                string path = td.GeneratedTestScript != null
                                    ? AssetDatabase.GetAssetPath(td.GeneratedTestScript)
                                    : td.GeneratedTestFilePath;

                                if (!string.IsNullOrEmpty(path))
                                    filesToDelete.Add(path);
                            }
                        }
                        foreach (var cg in db.Classes)
                        {
                            if (cg.Methods == null) continue;
                            foreach (var mg in cg.Methods)
                            {
                                if (mg.IsPossiblyOutdated &&
                                    mg.HasExecutedAllSinceSutUpdate &&
                                    mg.GeneratedTests != null &&
                                    mg.GeneratedTests.Count > 0 &&
                                    mg.GeneratedTests.All(td => td != null &&
                                        td.IndividualTests != null &&
                                        td.IndividualTests.Count > 0 &&
                                        td.IndividualTests.All(test => test.Status == SingleTestStatus.Passed)))
                                {
                                    mg.IsPossiblyOutdated = false;
                                }
                            }
                        }

                        EditorUtility.SetDirty(db);
                        AssetDatabase.SaveAssets();
                    }
                }
                catch (Exception ex)
                {
                    LnDLog.LogError($"[TestExecutor] Erro ao salvar telemetria no banco: {ex.Message}");
                }

                bool passed = result.PassCount > 0 && result.FailCount == 0 && result.InconclusiveCount == 0;
                CompletionSource.TrySetResult((passed, result.PassCount, result.FailCount));

                if (filesToDelete.Count > 0)
                {
                    ScheduleSafeAssetDeletion(filesToDelete);
                }
            }

            private void ExtractIndividualTests(
                ITestResultAdaptor node,
                Dictionary<string, (GeneratedTestData Data, bool IsFirstExec, HashSet<string> PrevPassed)> entryMap)
            {
                if (!node.HasChildren)
                {
                    if (string.IsNullOrEmpty(node.Test.Name)) return;

                    // Descobre a qual classe do lote esse método pertence
                    string fullName = node.Test.FullName ?? string.Empty;
                    int lastDot = fullName.LastIndexOf('.');
                    string className = lastDot > 0 ? fullName.Substring(0, lastDot) : string.Empty;

                    if (!entryMap.TryGetValue(className, out var entry))
                    {
                        // Fallback para o caso de 1 classe apenas (comportamento original)
                        if (entryMap.Count != 1) return;
                        entry = entryMap.Values.First();
                    }

                    var testData = entry.Data;
                    var mappedStatus = MapStatus(node.TestStatus);
                    bool passedBefore = mappedStatus == SingleTestStatus.Passed || entry.PrevPassed.Contains(fullName);

                    testData.IndividualTests.Add(new IndividualTestResult
                    {
                        MethodName = node.Test.Name,
                        FullName = fullName,
                        Status = mappedStatus,
                        hasPassedBefore = passedBefore
                    });

                    string sutName = testData.TargetScript != null ? testData.TargetScript.name : string.Empty;
                    string sutMethodId = string.IsNullOrEmpty(sutName)
                        ? testData.SutMethod
                        : $"{sutName}.{testData.SutMethod}";

                    TelemetryQueue.Enqueue(new TelemetryEvent
                    {
                        action = "TestExecuted",
                        status = mappedStatus.ToString().ToUpperInvariant(),
                        testId = testData.GeneratedTestScript != null ? testData.GeneratedTestScript.name : className,
                        sutMethodId = sutMethodId,
                        sceneRelation = testData.relatedScene ? AssetDatabase.GetAssetPath(testData.relatedScene) : string.Empty,
                        prefabRelation = testData.relatedPrefab ? AssetDatabase.GetAssetPath(testData.relatedPrefab) : string.Empty,
                        objectIdRelation = testData.relatedObject is { ObjectName: var objName } ? (objName ?? string.Empty) : string.Empty,
                        isPureCSharp = testData.IsEditMode,
                        details = fullName
                    });
                }
                else
                {
                    foreach (var child in node.Children)
                    {
                        ExtractIndividualTests(child, entryMap);
                    }
                }
            }

            private static void ScheduleSafeAssetDeletion(List<string> assetPaths)
            {
                void TryDelete()
                {
                    if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                        return;

                    EditorApplication.update -= TryDelete;

                    foreach (string path in assetPaths.Distinct())
                    {
                        if (!string.IsNullOrEmpty(path) && AssetDatabase.LoadMainAssetAtPath(path) != null)
                        {
                            LnDLog.LogWarning($"[TestExecutor] Removendo teste que falhou na primeira execução: '{path}'");
                            AssetDatabase.DeleteAsset(path); // DatabaseJanitor limpa o TestDatabase e enfileira TestDeleted
                        }
                    }
                }

                EditorApplication.update += TryDelete;
            }

            private SingleTestStatus MapStatus(TestStatus unityStatus)
            {
                return unityStatus switch
                {
                    TestStatus.Passed => SingleTestStatus.Passed,
                    TestStatus.Failed => SingleTestStatus.Failed,
                    TestStatus.Inconclusive => SingleTestStatus.Inconclusive,
                    TestStatus.Skipped => SingleTestStatus.Skipped,
                    _ => SingleTestStatus.Unknown
                };
            }

            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }
        }
    }
}

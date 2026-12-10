using UnityEditor;
using UnityEngine;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using LaundryNDishes.Core;

namespace LaundryNDishes.UI
{
    public class TestGeneratorHubWindow : EditorWindow
    {
        private class SelectableMethod
        {
            public string Name;
            public bool IsSelected;
            public PromptContextData Data;
            public int ExistingTestCount;

            public bool HasExistingTest => ExistingTestCount > 0;

            public SelectableMethod(string name, PromptContextData data, int existingTestCount)
            {
                Name = name;
                Data = data;
                ExistingTestCount = existingTestCount;
                IsSelected = false;
            }
        }

        private class ScriptTabData
        {
            public MonoScript TargetScript;
            public GameObject RelatedObject;
            public SceneAsset RelatedScene;
            public GameObject RelatedPrefab;
            public List<SelectableMethod> Methods = new List<SelectableMethod>();
            public Vector2 ScrollPosition;

            public string GetContextSummary()
            {
                var parts = new List<string>();
                if (RelatedPrefab != null) parts.Add($"Prefab: {RelatedPrefab.name}");
                if (RelatedScene != null) parts.Add($"Scene: {RelatedScene.name}");
                if (RelatedObject != null) parts.Add($"Object: {RelatedObject.name}");
                return parts.Count > 0 ? string.Join(" | ", parts) : "Script isolado (sem Prefab/Cena/Objeto)";
            }
        }

        private List<ScriptTabData> _tabs = new List<ScriptTabData>();
        private int _currentTabIdx = 0;

        private string _statusMessage;
        private MessageType _statusMessageType = MessageType.Info;
        private bool _isGenerating = false;
        private UnitTestGenerator _activeGenerator;
        private CancellationTokenSource _cts;
        private readonly List<string> _generationLogs = new List<string>();
        private Vector2 _logScrollPosition;

        public static void OpenWindow(List<(MonoScript script, GameObject sourceGo)> targetData)
        {
            var window = GetWindow<TestGeneratorHubWindow>("Test Generator Hub");
            window.InitializeWithContext(targetData);
            window.Show();
        }

        public void InitializeWithContext(List<(MonoScript script, GameObject sourceGo)> targetData)
        {
            _tabs.Clear();
            _currentTabIdx = 0;

            if (targetData != null)
            {
                foreach (var data in targetData)
                {
                    if (data.script != null && !_tabs.Any(t => t.TargetScript == data.script))
                    {
                        AddTabForScript(data.script, data.sourceGo);
                    }
                }
            }
            UpdateTitle();
        }

        public void InitializeWithScripts(List<MonoScript> targetScripts)
        {
            _tabs.Clear();
            _currentTabIdx = 0;

            if (targetScripts != null)
            {
                foreach (var script in targetScripts)
                {
                    if (script != null && !_tabs.Any(t => t.TargetScript == script))
                    {
                        AddTabForScript(script);
                    }
                }
            }

            UpdateTitle();
        }

        public void SetTargetScript(MonoScript script)
        {
            _tabs.Clear();
            _currentTabIdx = 0;
            if (script != null)
            {
                AddTabForScript(script);
            }
            UpdateTitle();
        }

        public void SetTargetGameObject(GameObject go)
        {
            _tabs.Clear();
            _currentTabIdx = 0;
            if (go != null)
            {
                var components = go.GetComponentsInChildren<MonoBehaviour>(true);
                foreach (var comp in components)
                {
                    if (comp == null) continue;
                    var script = MonoScript.FromMonoBehaviour(comp);
                    if (script != null && !_tabs.Any(t => t.TargetScript == script))
                    {
                        AddTabForScript(script, comp.gameObject);
                    }
                }
            }
            UpdateTitle();
        }

        private void AddTabForScript(MonoScript script, GameObject sourceGo = null)
        {
            GameObject relatedObject = null;
            SceneAsset relatedScene = null;
            GameObject relatedPrefab = null;

            if (sourceGo != null)
            {
                if (sourceGo.scene.IsValid())
                {
                    // Objeto instanciado na cena (Hierarchy)
                    relatedObject = sourceGo;

                    if (!string.IsNullOrEmpty(sourceGo.scene.path))
                    {
                        relatedScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(sourceGo.scene.path);
                    }
                    else if (PrefabUtility.IsPartOfAnyPrefab(sourceGo))
                    {
                        string prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(sourceGo);
                        if (!string.IsNullOrEmpty(prefabPath))
                        {
                            relatedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                        }
                    }
                }
                else
                {
                    // Prefab asset no Project (Assets)
                    string prefabPath = AssetDatabase.GetAssetPath(sourceGo);
                    relatedPrefab = !string.IsNullOrEmpty(prefabPath)
                        ? AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath)
                        : sourceGo;
                }
            }

            var tab = new ScriptTabData
            {
                TargetScript = script,
                RelatedObject = relatedObject,
                RelatedScene = relatedScene,
                RelatedPrefab = relatedPrefab
            };

            PopulateMethodListForTab(tab);
            _tabs.Add(tab);
        }

        private void UpdateTitle()
        {
            if (_tabs.Count == 1)
                titleContent = new GUIContent($"Tests for {_tabs[0].TargetScript.name}");
            else if (_tabs.Count > 1)
                titleContent = new GUIContent("Multi-Script Test Hub");
            else
                titleContent = new GUIContent("Test Generator Hub");
        }

        private void OnEnable()
        {
            foreach (var tab in _tabs)
            {
                if (tab.TargetScript != null) PopulateMethodListForTab(tab);
            }
        }

        private void Update()
        {
            if (_isGenerating)
            {
                Repaint();
            }
        }

        private void OnGUI()
        {
            if (_tabs.Count == 0)
            {
                EditorGUILayout.HelpBox("Nenhum script ou objeto válido selecionado...", MessageType.Warning);
                return;
            }

            DrawIntegratedProgressArea();

            if (!string.IsNullOrEmpty(_statusMessage))
            {
                EditorGUILayout.HelpBox(_statusMessage, _statusMessageType);
                EditorGUILayout.Space(5);
            }

            if (_tabs.Count > 1)
            {
                string[] tabNames = _tabs.Select(t => t.TargetScript.name).ToArray();
                _currentTabIdx = GUILayout.Toolbar(_currentTabIdx, tabNames);
                EditorGUILayout.Space(5);
            }

            if (_currentTabIdx >= _tabs.Count) _currentTabIdx = 0;
            var currentTab = _tabs[_currentTabIdx];

            EditorGUI.BeginDisabledGroup(_isGenerating);
            {
                EditorGUILayout.LabelField("Target Script:", currentTab.TargetScript.name, EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Context:", currentTab.GetContextSummary(), EditorStyles.miniLabel);
                EditorGUILayout.Space(5);

                DrawMethodsTab(currentTab);
            }
            EditorGUI.EndDisabledGroup();
        }

        private void DrawIntegratedProgressArea()
        {
            if (!_isGenerating) return;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.Space(5);
            EditorGUILayout.LabelField("AI TEST GENERATION IN PROGRESS", EditorStyles.boldLabel);

            float stepProgress = 0f;
            string stepName = "Initializing...";

            if (_activeGenerator != null)
            {
                stepProgress = (float)_activeGenerator.CurrentStep / (float)UnitTestGenerator.GeneratingStep.Finished;
                stepName = _activeGenerator.CurrentStep.ToString();
            }

            EditorGUILayout.LabelField($"Current Step: {stepName}");
            EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(), stepProgress, $"Progress: {Mathf.RoundToInt(stepProgress * 100)}%");

            EditorGUILayout.Space(5);

            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            Color originalBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.85f, 0.3f, 0.3f);

            if (GUILayout.Button("ABORT GENERATION", GUILayout.Width(220), GUILayout.Height(26)))
            {
                AbortGenerationProcess();
            }

            GUI.backgroundColor = originalBg;
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            if (_generationLogs.Count > 0)
            {
                EditorGUILayout.Space(5);
                _logScrollPosition = EditorGUILayout.BeginScrollView(_logScrollPosition, GUILayout.Height(60), GUILayout.ExpandWidth(true));
                foreach (var log in _generationLogs)
                {
                    EditorGUILayout.LabelField($"<color=grey>{log}</color>", new GUIStyle(EditorStyles.miniLabel) { richText = true });
                }
                EditorGUILayout.EndScrollView();
            }

            EditorGUILayout.Space(5);
            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(10);
        }

        private void DrawMethodsTab(ScriptTabData tab)
        {
            EditorGUILayout.LabelField("Select methods to generate tests:", EditorStyles.boldLabel);

            tab.ScrollPosition = EditorGUILayout.BeginScrollView(tab.ScrollPosition, GUILayout.ExpandHeight(true));

            if (tab.Methods.Count == 0)
            {
                EditorGUILayout.LabelField("No supported methods found in this script.");
            }
            else
            {
                foreach (var method in tab.Methods)
                {
                    EditorGUI.BeginDisabledGroup(method.HasExistingTest);

                    string displayName = method.HasExistingTest
                        ? $"{method.Name} ({method.ExistingTestCount} test(s) for this context)"
                        : method.Name;

                    method.IsSelected = EditorGUILayout.ToggleLeft(displayName, method.IsSelected);

                    EditorGUI.EndDisabledGroup();
                }
            }

            EditorGUILayout.EndScrollView();
            EditorGUILayout.Space(5);

            if (GUILayout.Button("Generate Tests for Selected Methods", GUILayout.Height(30)))
            {
                var methodsToGenerate = tab.Methods.Where(m => m.IsSelected && !m.HasExistingTest).ToList();
                RunSequentialGeneration(methodsToGenerate, tab);
            }
        }

        private async void RunSequentialGeneration(List<SelectableMethod> methodsToGenerate, ScriptTabData currentTab)
        {
            if (!methodsToGenerate.Any())
            {
                _statusMessage = "Nenhum método válido selecionado.";
                _statusMessageType = MessageType.Warning;
                Repaint();
                return;
            }

            _isGenerating = true;
            _generationLogs.Clear();
            _statusMessage = $"Iniciando geração em lote de {methodsToGenerate.Count} teste(s)...";
            _statusMessageType = MessageType.Info;

            _cts = new CancellationTokenSource();
            Repaint();

            try
            {
                var config = LnDConfig.instance;
                var llmService = config.GetCurrentService();
                var generator = new UnitTestGenerator(llmService, config);

                _activeGenerator = generator;
                _activeGenerator.OnProgressLog += HandleIncomingLog;

                for (int i = 0; i < methodsToGenerate.Count; i++)
                {
                    if (_cts.Token.IsCancellationRequested) break;

                    var methodInfo = methodsToGenerate[i];
                    _statusMessage = $"({i + 1}/{methodsToGenerate.Count}) Gerando teste para: {methodInfo.Name} [{methodInfo.Data.TargetMethod}]...";

                    Repaint();

                    await generator.Generate(currentTab.TargetScript, methodInfo.Data, _cts.Token);
                }

                if (!_cts.Token.IsCancellationRequested)
                {
                    _statusMessage = $"Processo finalizado! {methodsToGenerate.Count} teste(s) processados.";
                    _statusMessageType = MessageType.Info;
                }
            }
            catch (Exception ex)
            {
                _statusMessage = $"ERRO: {ex.Message}";
                _statusMessageType = MessageType.Error;
                Debug.LogError(ex);
            }
            finally
            {
                CleanUpGenerationState();

                PopulateMethodListForTab(currentTab);

                EditorApplication.delayCall += () =>
                {
                    Debug.Log("[LnD] Forçando atualização do AssetDatabase para compilar novos testes...");
                    AssetDatabase.Refresh();
                };
            }
        }

        private void HandleIncomingLog(string message)
        {
            _generationLogs.Add(message);
            if (_generationLogs.Count > 25) _generationLogs.RemoveAt(0);
            _logScrollPosition.y = float.MaxValue;
        }

        private void AbortGenerationProcess()
        {
            if (_cts != null)
            {
                _cts.Cancel();
            }
            _statusMessage = "Geração de testes cancelada pelo usuário.";
            _statusMessageType = MessageType.Warning;
            CleanUpGenerationState();
        }

        private void CleanUpGenerationState()
        {
            if (_activeGenerator != null)
            {
                _activeGenerator.OnProgressLog -= HandleIncomingLog;
                _activeGenerator = null;
            }
            _isGenerating = false;
            if (_cts != null)
            {
                _cts.Dispose();
                _cts = null;
            }
            Repaint();
        }

        private void PopulateMethodListForTab(ScriptTabData tab)
        {
            tab.Methods.Clear();
            if (tab.TargetScript == null) return;

            var scriptClass = tab.TargetScript.GetClass();
            if (scriptClass == null) return;

            var config = LnDConfig.instance;
            var activeDb = config.ActiveDatabase ?? TestDatabase.Instance;

            var (unitMethods, behaviorMethods) = ScriptMethodAnalyzer.CategorizeMethods(scriptClass);
            bool isMonoBehaviour = scriptClass.IsSubclassOf(typeof(MonoBehaviour));

            if (!isMonoBehaviour)
            {
                var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
                var allEligibleMethods = unitMethods.Concat(behaviorMethods)
                    .Where(methodName =>
                    {
                        var methodInfo = scriptClass.GetMethod(methodName, flags);
                        return methodInfo != null && !methodInfo.IsAbstract;
                    })
                    .Distinct()
                    .ToList();

                foreach (var method in allEligibleMethods)
                {
                    var contextData = CreateContextData(tab, scriptClass.Name, method, isPureCSharp: true, isUnityLifecycle: false);
                    int existingCount = activeDb != null
                        ? activeDb.FindGeneratedTestsForContext(tab.TargetScript, contextData, onlyValid: true).Count
                        : 0;
                    tab.Methods.Add(new SelectableMethod(method, contextData, existingCount));
                }
            }
            else
            {
                foreach (var method in unitMethods)
                {
                    var contextData = CreateContextData(tab, scriptClass.Name, method, isPureCSharp: false, isUnityLifecycle: false);
                    int existingCount = activeDb != null
                        ? activeDb.FindGeneratedTestsForContext(tab.TargetScript, contextData, onlyValid: true).Count
                        : 0;
                    tab.Methods.Add(new SelectableMethod(method, contextData, existingCount));
                }

                foreach (var method in behaviorMethods)
                {
                    var contextData = CreateContextData(tab, scriptClass.Name, method, isPureCSharp: false, isUnityLifecycle: true);
                    int existingCount = activeDb != null
                        ? activeDb.FindGeneratedTestsForContext(tab.TargetScript, contextData, onlyValid: true).Count
                        : 0;
                    tab.Methods.Add(new SelectableMethod(method, contextData, existingCount));
                }
            }

            tab.Methods = tab.Methods.OrderBy(m => m.Name).ToList();
        }

        private PromptContextData CreateContextData(
            ScriptTabData tab,
            string className,
            string methodName,
            bool isPureCSharp,
            bool isUnityLifecycle)
        {
            return new PromptContextData
            {
                SutClass = className,
                TargetMethod = methodName,
                IsPureCSharp = isPureCSharp,
                IsUnityLifecycle = isUnityLifecycle,
                RelatedObject = tab.RelatedObject,
                RelatedScene = tab.RelatedScene,
                RelatedPrefab = tab.RelatedPrefab
            };
        }

        private void OnDestroy()
        {
            CleanUpGenerationState();
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using LaundryNDishes.Core;
using UnityEditorInternal;

namespace LaundryNDishes.UI
{
    public class LnDSetupWizard : EditorWindow
    {
        private enum SetupStep
        {
            FoldersAssemblies,
            DatabaseConfig,
            ModelConfig,
            GenerationConfig,
            Complete
        }

        private SetupStep currentStep = SetupStep.FoldersAssemblies;
        private Vector2 _scrollPosition;

        private const string NvidiaApiKeyUrl = "https://build.nvidia.com/settings/api-keys";
        private const string DefaultServerUrl = "https://integrate.api.nvidia.com/v1/chat/completions";
        private const string DefaultModel = "nvidia/nemotron-3.5-super-vl-120b-a12b";

        public static void ShowWindow()
        {
            var window = GetWindow<LnDSetupWizard>(true, "LnD Test Generation - Setup Wizard", true);
            window.minSize = new Vector2(560, 520);
            window.maxSize = new Vector2(720, 780);
            window.Show();
        }

        private void OnEnable()
        {
            currentStep = SetupStep.FoldersAssemblies;
        }

        private void OnGUI()
        {
            var config = LnDConfig.instance;

            DrawHeaderTabs();
            EditorGUILayout.Space(12);

            EditorGUI.BeginChangeCheck();
            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);

            switch (currentStep)
            {
                case SetupStep.FoldersAssemblies: DrawFoldersAssembliesStep(); break;
                case SetupStep.DatabaseConfig: DrawDatabaseStep(); break;
                case SetupStep.ModelConfig: DrawModelConfigStep(); break;
                case SetupStep.GenerationConfig: DrawGenerationConfigStep(); break;
                case SetupStep.Complete: DrawCompleteStep(); break;
            }

            EditorGUILayout.EndScrollView();

            if (EditorGUI.EndChangeCheck())
            {
                config.Save();
            }

            EditorGUILayout.Space(10);
            DrawFooter();
        }

        #region Step Rendering

        private void DrawHeaderTabs()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Label("LnD Test Generation — Setup Configuration", EditorStyles.boldLabel);
            EditorGUILayout.Space(5);

            string[] tabNames =
            {
                "1. Architecture",
                "2. Database",
                "3. Model Config",
                "4. Generation",
                "5. Complete"
            };

            EditorGUILayout.BeginHorizontal();
            for (int i = 0; i < tabNames.Length; i++)
            {
                bool isCurrent = ((int)currentStep == i);

                Color originalColor = GUI.backgroundColor;
                if (isCurrent)
                {
                    GUI.backgroundColor = new Color(0.35f, 0.55f, 0.8f);
                }

                if (GUILayout.Button(tabNames[i], GUILayout.Height(28)))
                {
                    currentStep = (SetupStep)i;
                }

                GUI.backgroundColor = originalColor;
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private void DrawFoldersAssembliesStep()
        {
            var config = LnDConfig.instance;

            EditorGUILayout.LabelField("Test Architecture Setup", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Advanced Mode: Link your project's specific tracking assemblies.", MessageType.Info);

            config.MainProjectAssembly = EditorGUILayout.ObjectField("Project Assembly (Runtime)", config.MainProjectAssembly, typeof(AssemblyDefinitionAsset), false) as AssemblyDefinitionAsset;
            config.PlayModeTestAssembly = EditorGUILayout.ObjectField("Play Mode Tests Assembly", config.PlayModeTestAssembly, typeof(AssemblyDefinitionAsset), false) as AssemblyDefinitionAsset;
            config.EditorTestAssembly = EditorGUILayout.ObjectField("Editor Tests Assembly", config.EditorTestAssembly, typeof(AssemblyDefinitionAsset), false) as AssemblyDefinitionAsset;

            EditorGUILayout.Space(10);

            bool assembliesFilled = (config.PlayModeTestAssembly != null && config.EditorTestAssembly != null && config.MainProjectAssembly != null);

            EditorGUI.BeginDisabledGroup(assembliesFilled);
            if (GUILayout.Button("Auto-Detect or Create Test Assemblies", GUILayout.Height(25)))
            {
                AutoCreateMissingAssemblies(config);
            }
            EditorGUI.EndDisabledGroup();
        }

        private void DrawDatabaseStep()
        {
            var config = LnDConfig.instance;
            EditorGUILayout.LabelField("Test Database Configuration", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("The plugin requires an active runtime database asset to track metadata.");
            EditorGUILayout.Space(10);

            var currentDb = config.ActiveDatabase;
            var selectedDb = EditorGUILayout.ObjectField("Active Database Target", currentDb, typeof(TestDatabase), false) as TestDatabase;

            if (selectedDb != currentDb)
            {
                config.SetActiveDatabase(selectedDb);
                config.Save();
            }

            EditorGUILayout.Space(15);

            if (config.ActiveDatabase == null)
            {
                EditorGUILayout.HelpBox("No active Test Database linked. Create a new asset or associate an existing one.", MessageType.Warning);
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("✨ Create & Activate New Test Database", GUILayout.Height(35)))
                {
                    CreateAndAssignNewDatabase(config);
                }
                if (GUILayout.Button("Associate Existing Database", GUILayout.Height(35), GUILayout.Width(190)))
                {
                    AssociateAvailableDatabase(config);
                }
                EditorGUILayout.EndHorizontal();
            }
        }

        private void AssociateAvailableDatabase(LnDConfig config)
        {
            string guid = AssetDatabase.FindAssets("t:TestDatabase", new[] { "Assets" }).FirstOrDefault();

            if (!string.IsNullOrEmpty(guid))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var testDb = AssetDatabase.LoadAssetAtPath<TestDatabase>(path);
                config.SetActiveDatabase(testDb);
                config.Save();
            }
        }

        private void DrawModelConfigStep()
        {
            var config = LnDConfig.instance;
            EditorGUILayout.LabelField("AI Model / LLM Provider Configuration", EditorStyles.boldLabel);
            EditorGUILayout.Space(5);

            EditorGUILayout.HelpBox(
                "Recommended: NVIDIA NIM (OpenAI-compatible endpoint). Existing settings are preserved unless you click \"Use NVIDIA NIM Defaults\".",
                MessageType.Info);

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("🔑 Authentication Setup Steps:", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "1. Open NVIDIA NIM API Keys.\n" +
                "2. Generate an API key.\n" +
                "3. Paste it below (stored locally in your Editor, not in ProjectSettings).",
                EditorStyles.wordWrappedLabel);
            EditorGUILayout.Space(5);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("🔑 Get NVIDIA NIM Key", GUILayout.Width(190)))
            {
                Help.BrowseURL(NvidiaApiKeyUrl);
            }
            if (GUILayout.Button("Use NVIDIA NIM Defaults", GUILayout.Width(180)))
            {
                ApplyNvidiaNimDefaults(config);
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);
            config.ProviderType = (LLMProviderType)EditorGUILayout.EnumPopup("Provider Type", config.ProviderType);
            config.LlmApiKey = EditorGUILayout.PasswordField("API Token (NVIDIA NIM)", config.LlmApiKey);
            config.LlmServerUrl = EditorGUILayout.TextField("Endpoint URL", config.LlmServerUrl);
            config.LlmModel = EditorGUILayout.TextField("Model Identifier", config.LlmModel);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Hyperparameters", EditorStyles.boldLabel);
            config.Temperature = EditorGUILayout.Slider("Temperature", config.Temperature, 0f, 1.5f);
            config.MaxTokens = EditorGUILayout.IntField("Max Generation Tokens", config.MaxTokens);
        }

        private void ApplyNvidiaNimDefaults(LnDConfig config)
        {
            config.ProviderType = LLMProviderType.OpenAIRestServer;
            config.LlmServerUrl = DefaultServerUrl;
            config.LlmModel = DefaultModel;
            config.Save();
            GUI.FocusControl(null);
        }

        private void DrawGenerationConfigStep()
        {
            var config = LnDConfig.instance;

            EditorGUILayout.LabelField("Test Generation Strategy", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Choose a quick preset only if you want to overwrite your current strategy, or edit fields below.", MessageType.Info);

            bool isQualityActive =
                config.EnableIntentionPrompt &&
                config.EnableTestCase &&
                config.MaxLoopOfTestEnhancement == 3 &&
                config.MaxDepthOfEnhancedContext == 3 &&
                config.MaxCorrections == 5 &&
                config.MaxAttempts == 5;

            bool isSpeedActive =
                !config.EnableIntentionPrompt &&
                !config.EnableTestCase &&
                config.MaxLoopOfTestEnhancement == 0 &&
                config.MaxDepthOfEnhancedContext == 0 &&
                config.MaxCorrections == 3 &&
                config.MaxAttempts == 1;

            // --- QUICK PRESETS MENU ---
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Quick Presets (Explicit Overwrite)", EditorStyles.boldLabel);
            EditorGUILayout.Space(4);

            EditorGUILayout.BeginHorizontal();
            Color originalColor = GUI.backgroundColor;

            GUI.backgroundColor = isQualityActive
                ? new Color(0.22f, 0.78f, 0.38f)
                : new Color(0.35f, 0.58f, 0.42f);
            if (GUILayout.Button(
                new GUIContent(
                    isQualityActive ? "✓ 🎯 Prioritize Quality" : "🎯 Prioritize Quality",
                    "Enhancements: 3 | Corrections: 5 | Full Attempts: 5 | Enhanced Context: 3 | Intention & Test Cases: ON"),
                GUILayout.Height(34)))
            {
                ApplyQualityPreset(config);
            }

            GUI.backgroundColor = isSpeedActive
                ? new Color(1f, 0.72f, 0.15f)
                : new Color(0.75f, 0.58f, 0.28f);
            if (GUILayout.Button(
                new GUIContent(
                    isSpeedActive ? "✓ ⚡ Prioritize Speed" : "⚡ Prioritize Speed",
                    "Enhancements: 0 | Corrections: 3 | Full Retries: 0 (1 attempt) | Enhanced Context: 0 | Intention & Test Cases: OFF"),
                GUILayout.Height(34)))
            {
                ApplySpeedPreset(config);
            }

            GUI.backgroundColor = originalColor;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField(
                "• Quality: 3 enhancements, 5 corrections, 5 attempts, context depth 3, intention and test cases ON.\n" +
                "• Speed: intention, test cases, enhancements and context OFF; 3 corrections, 0 full retries (1 attempt).",
                EditorStyles.miniLabel);
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);

            // --- PIPELINE & GENERATION LIMITS ---
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Pipeline Stages", EditorStyles.boldLabel);
            config.EnableIntentionPrompt = EditorGUILayout.Toggle("Enable Intention Prompt", config.EnableIntentionPrompt);
            config.EnableTestCase = EditorGUILayout.Toggle("Enable Test Case Generation", config.EnableTestCase);

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Quality, Context & Correction Limits", EditorStyles.boldLabel);
            config.MaxLoopOfTestEnhancement = Mathf.Max(0, EditorGUILayout.IntField("Test Enhancement Loops (0 = off)", config.MaxLoopOfTestEnhancement));
            config.MaxDepthOfEnhancedContext = Mathf.Max(0, EditorGUILayout.IntField("Enhanced Context Depth (0 = off)", config.MaxDepthOfEnhancedContext));
            config.MaxCorrections = Mathf.Max(0, EditorGUILayout.IntField("Corrections (Per Attempt)", config.MaxCorrections));
            config.MaxAttempts = Mathf.Max(1, EditorGUILayout.IntField(
                new GUIContent("Full Attempts (1 = no full retries)", "Total generation attempts per test. Must be at least 1."),
                config.MaxAttempts));
            config.DefaultTearDown = EditorGUILayout.Toggle("Force Default TearDown", config.DefaultTearDown);
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);

            // --- POST-GENERATION EXECUTION (SEPARATE BLOCK, OFF BY DEFAULT) ---
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Post-Generation Execution (Optional)", EditorStyles.boldLabel);

            config.TestAfterGeneration = EditorGUILayout.Toggle(
                new GUIContent(
                    "Run tests after generation",
                    "Disabled by default. Compiles and automatically runs newly generated tests via Unity Test Runner."),
                config.TestAfterGeneration);

            if (!config.TestAfterGeneration)
            {
                config.DeleteTestsThatFailInFirstExecution = false;
            }

            EditorGUI.BeginDisabledGroup(!config.TestAfterGeneration);
            config.DeleteTestsThatFailInFirstExecution = EditorGUILayout.Toggle(
                new GUIContent(
                    "Keep only tests that pass on creation",
                    "Automatically deletes a generated test file if all tests in it fail on their first execution."),
                config.DeleteTestsThatFailInFirstExecution);
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.EndVertical();
        }

        private void ApplyQualityPreset(LnDConfig config)
        {
            config.EnableIntentionPrompt = true;
            config.EnableTestCase = true;
            config.MaxLoopOfTestEnhancement = 3;
            config.MaxDepthOfEnhancedContext = 3;
            config.MaxCorrections = 5;
            config.MaxAttempts = 5;
            config.DefaultTearDown = true;
            config.TestAfterGeneration = false;
            config.DeleteTestsThatFailInFirstExecution = false;
            config.Save();
            GUI.FocusControl(null);
        }

        private void ApplySpeedPreset(LnDConfig config)
        {
            config.EnableIntentionPrompt = false;
            config.EnableTestCase = false;
            config.MaxLoopOfTestEnhancement = 0;
            config.MaxDepthOfEnhancedContext = 0;
            config.MaxCorrections = 3;
            config.MaxAttempts = 1;
            config.DefaultTearDown = true;
            config.TestAfterGeneration = false;
            config.DeleteTestsThatFailInFirstExecution = false;
            config.Save();
            GUI.FocusControl(null);
        }

        private void DrawCompleteStep()
        {
            var config = LnDConfig.instance;
            EditorGUILayout.LabelField("🎉 Complete Checkout & Summary", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Everything is ready! Review your environment configurations below.", MessageType.Info);

            EditorGUILayout.Space(15);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Environment Summary Overview:", EditorStyles.boldLabel);
            EditorGUILayout.Space(5);
            EditorGUILayout.LabelField($"• Provider Engine: {config.ProviderType}");
            EditorGUILayout.LabelField($"• Endpoint URL: {config.LlmServerUrl}");
            EditorGUILayout.LabelField($"• Model Target: {config.LlmModel}");
            EditorGUILayout.LabelField($"• Tracking Database: {(config.ActiveDatabase != null ? config.ActiveDatabase.name : "Unassigned")}");
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Generation Strategy:", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"• Intention Prompt: {(config.EnableIntentionPrompt ? "Enabled" : "Disabled")} | Test Cases: {(config.EnableTestCase ? "Enabled" : "Disabled")}");
            EditorGUILayout.LabelField($"• Enhancements: {config.MaxLoopOfTestEnhancement} | Enhanced Context Depth: {config.MaxDepthOfEnhancedContext}");
            EditorGUILayout.LabelField($"• Corrections: {config.MaxCorrections} | Full Attempts: {config.MaxAttempts}");
            EditorGUILayout.EndVertical();
        }

        #endregion

        #region Navigation Footer

        private void DrawFooter()
        {
            LnDConfig config = LnDConfig.instance;
            EditorGUILayout.BeginHorizontal();

            if (currentStep != SetupStep.FoldersAssemblies)
            {
                if (GUILayout.Button("Back", GUILayout.Width(100), GUILayout.Height(30)))
                {
                    currentStep--;
                }
            }

            GUILayout.FlexibleSpace();

            if (currentStep == SetupStep.Complete)
            {
                if (GUILayout.Button("Finish Setup", GUILayout.Width(130), GUILayout.Height(30)))
                {
                    config.BoostrapWizardShown = true;
                    config.Save();
                    Close();
                }
            }
            else
            {
                if (GUILayout.Button("⚡ Quick Setup (Fill Missing Only)", GUILayout.Height(30)))
                {
                    ExecuteQuickSetup();
                }

                if (GUILayout.Button("Next", GUILayout.Width(130), GUILayout.Height(30)))
                {
                    currentStep++;
                }
            }

            EditorGUILayout.EndHorizontal();
        }

        #endregion

        #region Quick Setup & Automation Utilities

        private void ExecuteQuickSetup()
        {
            var config = LnDConfig.instance;

            AutoCreateMissingAssemblies(config);

            if (config.ActiveDatabase == null)
            {
                string guid = AssetDatabase.FindAssets("t:TestDatabase", new[] { "Assets" }).FirstOrDefault();
                if (string.IsNullOrEmpty(guid))
                    CreateAndAssignNewDatabase(config);
                else
                    AssociateAvailableDatabase(config);
            }

            if (string.IsNullOrWhiteSpace(config.LlmServerUrl))
                config.LlmServerUrl = DefaultServerUrl;
            if (string.IsNullOrWhiteSpace(config.LlmModel))
                config.LlmModel = DefaultModel;

            config.Save();

            if (string.IsNullOrWhiteSpace(config.LlmApiKey))
                Help.BrowseURL(NvidiaApiKeyUrl);

            currentStep = SetupStep.ModelConfig;
        }

        private void CreateAndAssignNewDatabase(LnDConfig config)
        {
            string path = EditorUtility.SaveFilePanelInProject("Create New Test DataBase", "TestDatabase", "asset", "Select a path", "Assets/");
            if (string.IsNullOrEmpty(path)) return;

            var newDb = ScriptableObject.CreateInstance<TestDatabase>();
            AssetDatabase.CreateAsset(newDb, path);
            AssetDatabase.SaveAssets();

            config.SetActiveDatabase(newDb);
            config.Save();
            Repaint();
        }

        private void AutoCreateMissingAssemblies(LnDConfig config)
        {
            FindAndAssignExistingAssemblies(config);

            if (config.MainProjectAssembly == null)
            {
                config.MainProjectAssembly = FindMainProjectAssembly(config);
            }

            bool hasTestAssemblies = (config.PlayModeTestAssembly != null || config.EditorTestAssembly != null);
            if (hasTestAssemblies)
            {
                bool recreateAll = EditorUtility.DisplayDialog(
                    "Test Assemblies Detected",
                    "Existing test Assembly Definitions were found in your Assets folder.\n\n" +
                    "Do you want to create new ones (overwrite) or keep the detected assemblies and create only missing ones?",
                    "Recreate All",
                    "Keep & Fill Missing"
                );

                if (recreateAll)
                {
                    config.PlayModeTestAssembly = null;
                    config.EditorTestAssembly = null;
                }
            }

            if (config.MainProjectAssembly == null)
            {
                string mainAsmName = CreateUniqueGameAssembly(config);
                AssetDatabase.Refresh();

                string[] guids = AssetDatabase.FindAssets($"{mainAsmName} t:AssemblyDefinitionAsset", new[] { "Assets" });
                if (guids.Length > 0)
                {
                    string asmPath = AssetDatabase.GUIDToAssetPath(guids[0]);
                    config.MainProjectAssembly = AssetDatabase.LoadAssetAtPath<AssemblyDefinitionAsset>(asmPath);
                }
            }

            string mainAsmNameResolved = config.MainProjectAssembly != null ? config.MainProjectAssembly.name : "";

            string playPath = string.IsNullOrEmpty(config.PlayTestDestinationFolder) ? "Assets/LnDTests" : config.PlayTestDestinationFolder;
            string editPath = string.IsNullOrEmpty(config.EditorTestScriptsFolder) ? playPath + "/Editor" : config.EditorTestScriptsFolder;

            if (config.PlayModeTestAssembly == null)
            {
                if (!Directory.Exists(playPath)) Directory.CreateDirectory(playPath);
                CreateNewTestAsmdef(playPath, false, mainAsmNameResolved);
            }
            else
            {
                EnsureReferenceInAsmdef(config.PlayModeTestAssembly, mainAsmNameResolved);
            }

            if (config.EditorTestAssembly == null)
            {
                if (!Directory.Exists(editPath)) Directory.CreateDirectory(editPath);
                CreateNewTestAsmdef(editPath, true, mainAsmNameResolved);
            }
            else
            {
                EnsureReferenceInAsmdef(config.EditorTestAssembly, mainAsmNameResolved);
            }

            AssetDatabase.Refresh();

            FindAndAssignExistingAssemblies(config);
            config.Save();
        }

        private string CreateUniqueGameAssembly(LnDConfig config, string baseAsmName = "GameMain")
        {
            string[] allAsmGuids = AssetDatabase.FindAssets("t:AssemblyDefinitionAsset");
            HashSet<string> existingAsmNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> addedReferences = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> referencesList = new List<string>();

            foreach (var guid in allAsmGuids)
            {
                string asmPath = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(asmPath)) continue;

                string fullPath = Path.GetFullPath(asmPath);
                if (!File.Exists(fullPath)) continue;

                string content = File.ReadAllText(fullPath);

                string actualAsmName = null;
                try
                {
                    var asmData = JsonUtility.FromJson<AsmdefData>(content);
                    if (asmData != null && !string.IsNullOrEmpty(asmData.name))
                    {
                        actualAsmName = asmData.name;
                    }
                }
                catch { }

                if (string.IsNullOrEmpty(actualAsmName))
                {
                    actualAsmName = Path.GetFileNameWithoutExtension(asmPath);
                }

                if (string.IsNullOrEmpty(actualAsmName)) continue;

                existingAsmNames.Add(actualAsmName);

                bool isTestAssembly = content.Contains("TestAssemblies")
                                      || asmPath.IndexOf("Tests", StringComparison.OrdinalIgnoreCase) >= 0
                                      || actualAsmName.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase)
                                      || (config.PlayModeTestAssembly != null && actualAsmName.Equals(config.PlayModeTestAssembly.name, StringComparison.OrdinalIgnoreCase))
                                      || (config.EditorTestAssembly != null && actualAsmName.Equals(config.EditorTestAssembly.name, StringComparison.OrdinalIgnoreCase));

                bool isPluginAssembly = asmPath.IndexOf("LaundryNDishes", StringComparison.OrdinalIgnoreCase) >= 0;

                if (!isTestAssembly && !isPluginAssembly)
                {
                    if (addedReferences.Add(actualAsmName))
                    {
                        referencesList.Add($"\"{actualAsmName}\"");
                    }
                }
            }

            string uniqueName = baseAsmName;
            string rootAsmPath = $"Assets/{uniqueName}.asmdef";
            int counter = 1;

            while (File.Exists(rootAsmPath) || existingAsmNames.Contains(uniqueName))
            {
                uniqueName = $"{baseAsmName}{counter}";
                rootAsmPath = $"Assets/{uniqueName}.asmdef";
                counter++;
            }

            referencesList.Remove($"\"{uniqueName}\"");

            string gameReferencesJson = referencesList.Count > 0 ? string.Join(",\n        ", referencesList) : "";

            string rootAsmContent = $@"{{
            ""name"": ""{uniqueName}"",
            ""references"": [
                {gameReferencesJson}
            ],
            ""includePlatforms"": [],
            ""excludePlatforms"": []
        }}";

            File.WriteAllText(rootAsmPath, rootAsmContent);
            return uniqueName;
        }

        private void EnsureReferenceInAsmdef(AssemblyDefinitionAsset asmAsset, string targetAsmName)
        {
            if (asmAsset == null || string.IsNullOrEmpty(targetAsmName)) return;

            string asmPath = AssetDatabase.GetAssetPath(asmAsset);
            string fullPath = Path.GetFullPath(asmPath);
            if (!File.Exists(fullPath)) return;

            string content = File.ReadAllText(fullPath);
            if (content.Contains($"\"{targetAsmName}\"")) return;

            if (content.Contains("\"references\": ["))
            {
                content = content.Replace("\"references\": [", $"\"references\": [\n        \"{targetAsmName}\",");
            }
            else
            {
                int lastBrace = content.LastIndexOf('}');
                if (lastBrace >= 0)
                {
                    string referencesString = $",\n    \"references\": [\n        \"{targetAsmName}\"\n    ]\n";
                    content = content.Insert(lastBrace, referencesString);
                }
            }

            File.WriteAllText(fullPath, content);
        }

        private void FindAndAssignExistingAssemblies(LnDConfig config)
        {
            string[] guids = AssetDatabase.FindAssets("t:AssemblyDefinitionAsset", new[] { "Assets" });

            foreach (var guid in guids)
            {
                string asmPath = AssetDatabase.GUIDToAssetPath(guid);
                if (!asmPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) || !File.Exists(asmPath)) continue;

                var asmAsset = AssetDatabase.LoadAssetAtPath<AssemblyDefinitionAsset>(asmPath);
                if (asmAsset == null) continue;

                string content = File.ReadAllText(asmPath);
                bool isTestAsm = content.Contains("TestAssemblies")
                              || asmPath.IndexOf("Tests", StringComparison.OrdinalIgnoreCase) >= 0;

                if (isTestAsm)
                {
                    bool isEditor = content.Contains("\"Editor\"")
                                 || asmPath.IndexOf("Editor", StringComparison.OrdinalIgnoreCase) >= 0;

                    if (isEditor && config.EditorTestAssembly == null)
                    {
                        config.EditorTestAssembly = asmAsset;
                    }
                    else if (!isEditor && config.PlayModeTestAssembly == null)
                    {
                        config.PlayModeTestAssembly = asmAsset;
                    }
                }
            }
        }

        private AssemblyDefinitionAsset FindMainProjectAssembly(LnDConfig config)
        {
            string[] guids = AssetDatabase.FindAssets("t:AssemblyDefinitionAsset", new[] { "Assets" });

            foreach (var guid in guids)
            {
                string asmPath = AssetDatabase.GUIDToAssetPath(guid);
                if (!asmPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) || !File.Exists(asmPath)) continue;

                var asmAsset = AssetDatabase.LoadAssetAtPath<AssemblyDefinitionAsset>(asmPath);
                if (asmAsset == null) continue;

                string content = File.ReadAllText(asmPath);

                bool isTestAsm = content.Contains("TestAssemblies")
                              || asmPath.IndexOf("Tests", StringComparison.OrdinalIgnoreCase) >= 0;

                bool isPluginAsm = asmPath.IndexOf("LaundryNDishes", StringComparison.OrdinalIgnoreCase) >= 0;

                if (!isTestAsm && !isPluginAsm)
                {
                    return asmAsset;
                }
            }

            return null;
        }

        private void CreateNewTestAsmdef(string folderPath, bool isEditor, string mainAsmName)
        {
            string baseName = Path.GetFileName(folderPath);
            string finalName = baseName.Equals("Tests", StringComparison.OrdinalIgnoreCase) ? "LnD.Tests" : $"{baseName}.Tests";
            if (isEditor) finalName += ".Editor";

            var jsonEntries = new List<string>
            {
                $"  \"name\": \"{finalName}\"",
                "  \"optionalUnityReferences\": [\n    \"TestAssemblies\"\n  ]"
            };

            if (isEditor)
            {
                jsonEntries.Add("  \"includePlatforms\": [\n    \"Editor\"\n  ]");
            }

            if (!string.IsNullOrEmpty(mainAsmName))
            {
                jsonEntries.Add($"  \"references\": [\n    \"{mainAsmName}\"\n  ]");
            }

            string asmdefContent = "{\n" + string.Join(",\n", jsonEntries) + "\n}";

            File.WriteAllText(Path.Combine(folderPath, $"{finalName}.asmdef"), asmdefContent);
        }

        #endregion
    }
}

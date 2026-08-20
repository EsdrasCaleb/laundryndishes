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
        private enum SetupStep { FoldersAssemblies, DatabaseConfig, ModelConfig, Complete }
        private SetupStep currentStep = SetupStep.FoldersAssemblies;

        private LnDDownloader lndDownloader;

        private const string MistralApiKeyUrl = "https://console.mistral.ai/?profile_dialog=api-keys";

        //[MenuItem("Window/Laundry & Dishes/Setup Wizard", true)]
        public static void ShowWindow()
        {
            var window = GetWindow<LnDSetupWizard>(true, "Laundry & Dishes - Setup Wizard", true);
            window.minSize = new Vector2(500, 480);
            window.maxSize = new Vector2(700, 750);
            window.Show();
        }
        

        private void OnEnable()
        {
            currentStep = SetupStep.FoldersAssemblies;

            lndDownloader = new LnDDownloader();
            lndDownloader.OnProgressUpdated += Repaint;
        }

        private void OnDisable()
        {
            if (lndDownloader != null)
            {
                lndDownloader.OnProgressUpdated -= Repaint;
            }
        }

        private void OnGUI()
        {
            DrawHeaderTabs();
            EditorGUILayout.Space(15);

            switch (currentStep)
            {
                case SetupStep.FoldersAssemblies: DrawFoldersAssembliesStep(); break;
                case SetupStep.DatabaseConfig: DrawDatabaseStep(); break;
                case SetupStep.ModelConfig: DrawModelConfigStep(); break;
                case SetupStep.Complete: DrawCompleteStep(); break;
            }

            EditorGUILayout.Space(20);
            DrawFooter();
        }

        #region Step Rendering

        private void DrawHeaderTabs()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Label("Laundry & Dishes — Setup Configuration", EditorStyles.boldLabel);
            EditorGUILayout.Space(5);

            string[] tabNames = { "1. Architecture", "2. Database", "3. Model Config", "4. Complete" };
            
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
                EditorGUILayout.HelpBox("No active Test Database linked. Create a new asset to resolve tracking initialization.", MessageType.Warning);
                if (GUILayout.Button("✨ Create & Activate New Test Database", GUILayout.Height(35)))
                {
                    CreateAndAssignNewDatabase(config);
                }
            }
            else
            {
                string guid = AssetDatabase.FindAssets("t:TestDatabase", new[] { "Assets" }).FirstOrDefault();
                if (!string.IsNullOrEmpty(guid))
                {
                    AssociateAvailableDatabase(config);
                }
            }
        }
        
        private void AssociateAvailableDatabase(LnDConfig config)
        {
            string guid = AssetDatabase.FindAssets("t:TestDatabase", new[] { "Assets" }).FirstOrDefault();
                            
            if (!string.IsNullOrEmpty(guid))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var testDb = AssetDatabase.LoadAssetAtPath<LaundryNDishes.Core.TestDatabase>(path);
                config.SetActiveDatabase(testDb);
            }
        }

        private void DrawModelConfigStep()
        {
            var config = LnDConfig.instance;
            EditorGUILayout.LabelField("AI Model / LLM Provider Configuration", EditorStyles.boldLabel);
            EditorGUILayout.Space(5);
            
            config.ProviderType = LLMProviderType.OpenAIRestServer;

            EditorGUILayout.HelpBox("Powered by Codestral: Mistral AI's flagship model tailored explicitly for code tasks. Local model execution is disabled in standard setup to prevent hardware strain.", MessageType.Info);
            
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("🔑 Authentication Setup Steps:", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("1. Access your Mistral AI Console.\n" +
                                       "2. Create a new API Key in the API Keys dialog.\n" +
                                       "3. Copy the key and paste it into the field below.", EditorStyles.wordWrappedLabel);
            EditorGUILayout.Space(5);
            if (GUILayout.Button("🔑 Get Mistral API Key", GUILayout.Width(200))) 
            {
                Help.BrowseURL(MistralApiKeyUrl);
            }
            EditorGUILayout.EndVertical();
            
            EditorGUILayout.Space(10);
            config.LlmApiKey = EditorGUILayout.TextField("API Key (Mistral Key)", config.LlmApiKey);
            config.LlmServerUrl = EditorGUILayout.TextField("Endpoint URL", "https://api.mistral.ai/v1/chat/completions");
            config.LlmModel = EditorGUILayout.TextField("Model Identifier", "codestral-latest");

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Hyperparameters", EditorStyles.boldLabel);
            config.Temperature = EditorGUILayout.Slider("Temperature", config.Temperature, 0f, 1.5f);
            config.MaxTokens = EditorGUILayout.IntField("Max Generation Tokens", config.MaxTokens);
        }

        private void DrawCompleteStep()
        {
            EditorGUILayout.LabelField("🎉 Complete Checkout & Summary", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Everything is ready! Review your environment configurations below.", MessageType.Info);
            
            EditorGUILayout.Space(15);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Environment Summary Overview:", EditorStyles.boldLabel);
            EditorGUILayout.Space(5);
            EditorGUILayout.LabelField($"• Provider Engine: {LnDConfig.instance.ProviderType} (Mistral AI)");
            EditorGUILayout.LabelField($"• Model Target: {LnDConfig.instance.LlmModel}");
            EditorGUILayout.LabelField($"• Tracking Database: {(LnDConfig.instance.ActiveDatabase != null ? LnDConfig.instance.ActiveDatabase.name : "Unassigned")}");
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
                if (GUILayout.Button("⚡ Quick Setup (Mistral AI)", GUILayout.Height(35)))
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
            
            string guid = AssetDatabase.FindAssets("t:TestDatabase", new[] { "Assets" }).FirstOrDefault();
            if (string.IsNullOrEmpty(guid))
            {
                CreateAndAssignNewDatabase(config);
            }
            else
            {
                AssociateAvailableDatabase(config);
            }

            config.ProviderType = LLMProviderType.OpenAIRestServer;
            config.LlmServerUrl = "https://api.mistral.ai/v1/chat/completions";
            config.LlmModel = "codestral-latest";
            config.Save();

            Help.BrowseURL(MistralApiKeyUrl);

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
            AssociateAvailableDatabase(config);
        }
        
        private void AutoCreateMissingAssemblies(LnDConfig config)
        {
            // 1. Procura e atribui assemblies existentes dentro da pasta Assets
            FindAndAssignExistingAssemblies(config);

            // 2. Procura assembly runtime de projeto dentro da pasta Assets
            if (config.MainProjectAssembly == null)
            {
                config.MainProjectAssembly = FindMainProjectAssembly(config);
            }

            // 3. Se foram detectados assemblies de teste em Assets/, pergunta se deseja recriar ou manter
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

                // Se escolher recriar, limpamos a seleção para forçar a geração de novos
                if (recreateAll)
                {
                    config.PlayModeTestAssembly = null;
                    config.EditorTestAssembly = null;
                }
            }

            // 4. Se não há assembly do projeto, cria um (agora referenciando TUDO, incluindo Packages)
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

            // 5. Cria apenas os assemblies de teste que AINDA faltarem
            if (config.PlayModeTestAssembly == null)
            {
                if (!Directory.Exists(playPath)) Directory.CreateDirectory(playPath);
                CreateNewTestAsmdef(playPath, false, mainAsmNameResolved);
            }
            else
            {
                // Se já existia, garante que ele passe a referenciar o GameAssembly criado/definido
                EnsureReferenceInAsmdef(config.PlayModeTestAssembly, mainAsmNameResolved);
            }

            if (config.EditorTestAssembly == null)
            {
                if (!Directory.Exists(editPath)) Directory.CreateDirectory(editPath);
                CreateNewTestAsmdef(editPath, true, mainAsmNameResolved);
            }
            else
            {
                // Se já existia, garante que ele passe a referenciar o GameAssembly criado/definido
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

                // Lê a propriedade "name" real de dentro do JSON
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

                // Fallback caso falhe o parse do JSON
                if (string.IsNullOrEmpty(actualAsmName))
                {
                    actualAsmName = Path.GetFileNameWithoutExtension(asmPath);
                }

                if (string.IsNullOrEmpty(actualAsmName)) continue;

                existingAsmNames.Add(actualAsmName);

                // Filtros de exclusão (Testes e o próprio Plugin)
                bool isTestAssembly = content.Contains("TestAssemblies") 
                                      || asmPath.IndexOf("Tests", StringComparison.OrdinalIgnoreCase) >= 0
                                      || actualAsmName.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase)
                                      || (config.PlayModeTestAssembly != null && actualAsmName.Equals(config.PlayModeTestAssembly.name, StringComparison.OrdinalIgnoreCase))
                                      || (config.EditorTestAssembly != null && actualAsmName.Equals(config.EditorTestAssembly.name, StringComparison.OrdinalIgnoreCase));

                bool isPluginAssembly = asmPath.IndexOf("LaundryNDishes", StringComparison.OrdinalIgnoreCase) >= 0;

                // Adiciona apenas referências únicas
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

            // Impede auto-referência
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
            if (content.Contains($"\"{targetAsmName}\"")) return; // Já tem a referência

            // Injeta a referência no arquivo .asmdef existente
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
            // Busca estritamente dentro do diretório 'Assets'
            string[] guids = AssetDatabase.FindAssets("t:AssemblyDefinitionAsset", new[] { "Assets" });

            foreach (var guid in guids)
            {
                string asmPath = AssetDatabase.GUIDToAssetPath(guid);
                
                // Ignora explicitamente Packages ou arquivos que não existem fisicamente em Assets/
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

            // Adiciona restrição de plataforma exclusivamente para assemblies de Editor
            if (isEditor)
            {
                jsonEntries.Add("  \"includePlatforms\": [\n    \"Editor\"\n  ]");
            }

            // Adiciona a referência do assembly principal do jogo, caso informada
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
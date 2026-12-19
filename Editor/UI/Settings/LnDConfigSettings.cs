using System;
using System.IO;
using System.Threading;
using UnityEditor;
using UnityEngine;
using LaundryNDishes.Core;

namespace LaundryNDishes.UI
{
    class LnDConfigSettings : SettingsProvider
    {
        private static string _connectionTestResult = "Waiting for test...";
        private static bool _isTestingConnection = false;

        // Controls the open/closed state of the shareable settings box
        private static bool _globalSettingsFoldout = true;
        private static bool _isFlushingTelemetry = false;
        private static string _telemetryFlushStatus = string.Empty;
        // Ajuste para o método estático real que dispara a geração em lote no modo CLI
        private const string CliExecuteMethod = "LaundryNDishes.Core.LnDCliRunner.RunProjectTests";
        private static string _cliCopyFeedback = string.Empty;

        private static async void FlushTelemetryNow()
        {
            _isFlushingTelemetry = true;
            _telemetryFlushStatus = "Sending pending events...";
            try
            {
                bool ok = await TelemetrySender.FlushPendingAsync();
                _telemetryFlushStatus = ok ? "Flush completed." : "Flush failed or nothing pending.";
            }
            catch (Exception ex)
            {
                _telemetryFlushStatus = $"Flush error: {ex.Message}";
            }
            finally
            {
                _isFlushingTelemetry = false;
                // Repaint da janela de Project Settings se aberta
            }
        }

        // Instância estática do nosso downloader de backend
        private LlamaCppBackendDownloader _backendDownloader;

        public LnDConfigSettings(string path, SettingsScope scopes) : base(path, scopes) { }

        [SettingsProvider]
        public static SettingsProvider CreateSettingsProvider()
        {
            var provider = new LnDConfigSettings("Project/Laundry & Dishes", SettingsScope.Project);
            provider.keywords = new System.Collections.Generic.HashSet<string>(new[] { "LLM", "AI", "Test", "Wizard", "GGUF", "Llama" });
            return provider;
        }

        public override void OnGUI(string searchContext)
        {
            var config = LnDConfig.instance;


            // --------------------------------------------------------------------------
            // Start change detection and Undo tracking
            EditorGUI.BeginChangeCheck();
            Undo.RecordObject(config, "Modify Laundry & Dishes Settings");

            // Inicializa o downloader sob demanda e escuta o progresso para repintar a UI
            if (_backendDownloader == null)
            {
                _backendDownloader = new LlamaCppBackendDownloader();
                _backendDownloader.OnProgressUpdated += () => {
                    EditorUtility.SetDirty(config);
                    // Força a UI de Project Settings a redesenhar em tempo real
                    var window = EditorWindow.focusedWindow;
                    if (window != null) window.Repaint();
                };
            }

            EditorGUILayout.Space(5);

            // --- SETUP WIZARD BUTTON ---
            GUI.backgroundColor = new Color(0.2f, 0.6f, 1f); // Azul sutil
            if (GUILayout.Button("Open Setup Wizard", GUILayout.Height(30)))
            {
                LnDSetupWizard.ShowWindow();
            }
            GUI.backgroundColor = Color.white; // Reseta a cor

            EditorGUILayout.Space(15);
            if (config.TermsShown)
            {
                // --- TELEMETRY & SYSTEM INFO ---
                EditorGUILayout.LabelField("Telemetry & System Info", EditorStyles.boldLabel);
                bool previous = config.TelemetryEnabled;

                EditorGUILayout.BeginHorizontal();

                bool current = EditorGUILayout.Toggle(
                    "Share anonymised telemetry for research",
                    previous
                );

                // Exibe o botão SE E SOMENTE SE a telemetria estiver ativada
                if (current)
                {
                    GUI.backgroundColor = new Color(0.35f, 0.35f, 0.75f);
                    if (GUILayout.Button(new GUIContent("📄 RCLE Terms", "View the complete the Research Consent Form"),
                            GUILayout.Width(150)))
                    {
                        Application.OpenURL("https://esdrascaleb.github.io/surveyLnD/#/editor-rcle");
                    }

                    GUI.backgroundColor = Color.white; // Reseta a cor
                }

                EditorGUILayout.EndHorizontal();

                if (previous != current)
                {
                    config.TelemetryEnabled = current;
                    OnTelemetryChanged(previous, current);
                }

                GUI.enabled = false;
                EditorGUILayout.TextField("Installation ID", LnDConfig.instance.InstallationId);
                GUI.enabled = true;
                EditorGUILayout.HelpBox(
                    "Telemetry data is stored locally in this file. You may inspect or delete it manually at any time.",
                    MessageType.Info
                );

                EditorGUILayout.BeginHorizontal();
                GUI.enabled = config.TelemetryEnabled && !TelemetrySender.IsSending;
                string flushLabel = _isFlushingTelemetry ? "Flushing..." : "Flush Telemetry Now";
                if (GUILayout.Button(flushLabel, GUILayout.Width(150)))
                {
                    FlushTelemetryNow();
                }
                GUI.enabled = true;

                if (!string.IsNullOrEmpty(_telemetryFlushStatus))
                {
                    EditorGUILayout.LabelField(_telemetryFlushStatus, EditorStyles.miniLabel);
                }
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.Space(10);
            }

            // --- STORAGE SCOPE CONFIGURATION ---
            EditorGUILayout.LabelField("Storage Scope Configuration", EditorStyles.boldLabel);

            config.UseProjectSettingsOnly = EditorGUILayout.ToggleLeft(
                new GUIContent("Isolate Settings to this Project Only",
                "If checked, ignores the global machine EditorPrefs and saves everything (including API keys) strictly to the local ProjectSettings.asset file."),
                config.UseProjectSettingsOnly
            );

            if (config.UseProjectSettingsOnly)
            {
                EditorGUILayout.HelpBox("Isolated Mode Active: The settings contained in the box below belong solely and exclusively to this project.", MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox("Global Mode Active: The settings contained in the box below are saved in EditorPrefs and will be shared with any other project opened on this machine.", MessageType.Warning);
            }

            EditorGUILayout.Space(10);

            // --- FOLDABLE GROUP FOR CORE CONFIG (AFFECTED BY SCOPE) ---
            string foldoutTitle = $"Core Configuration Data (Current Scope: {(config.UseProjectSettingsOnly ? "Project Isolated" : "Machine Global")})";
            _globalSettingsFoldout = EditorGUILayout.Foldout(_globalSettingsFoldout, foldoutTitle, true);

            if (_globalSettingsFoldout)
            {
                EditorGUILayout.BeginVertical("box");
                EditorGUILayout.Space(5);

                // --- ACTIVE DATABASE SELECTION ---
                EditorGUILayout.LabelField("Database Settings", EditorStyles.boldLabel);
                var newDatabase = EditorGUILayout.ObjectField("Active Test Database", config.ActiveDatabase, typeof(TestDatabase), false) as TestDatabase;
                if (newDatabase != config.ActiveDatabase)
                {
                    config.SetActiveDatabase(newDatabase);
                }

                if (config.ActiveDatabase == null)
                {
                    EditorGUILayout.HelpBox("No test database selected. Please assign one above or generate a new one via the Setup Wizard.", MessageType.Warning);
                }

                // --- LLM SETTINGS ---
                EditorGUILayout.Space(15);
                EditorGUILayout.LabelField("LLM Settings", EditorStyles.boldLabel);
                config.ProviderType = (LLMProviderType)EditorGUILayout.EnumPopup("Connection Type", config.ProviderType);

                switch (config.ProviderType)
                {
                    case LLMProviderType.OpenAIRestServer:
                        config.LlmServerUrl = EditorGUILayout.TextField("Server URL", config.LlmServerUrl);
                        config.LlmModel = EditorGUILayout.TextField("Model Name", config.LlmModel);
                        config.LlmApiKey = EditorGUILayout.PasswordField("API Key", config.LlmApiKey);
                        config.MinRequestIntervalMs = Mathf.Max(0, EditorGUILayout.IntField(
                            new GUIContent("Min Request Interval (ms)", "Minimum time in milliseconds between the start of one request and the next (0 = disabled)."),
                            config.MinRequestIntervalMs
                        ));
                        break;

                    case LLMProviderType.LlamaCppDirect:
                        EditorGUILayout.HelpBox("Direct Llama.cpp execution runs locally on your machine.", MessageType.Info);

                        // 1. SELEÇÃO DE HARDWARE AUTOMÁTICA
                        EditorGUILayout.Space(5);
                        EditorGUILayout.LabelField("Hardware Backend Setup", EditorStyles.boldLabel);


                        // Verifica se o instalado é diferente do presente ou se nunca foi bootstrappado
                        bool isDifferentBackend = (config.DetectedHardware != config.ActiveHardwareBackend);

                        EditorGUILayout.Space(3);

                        if (_backendDownloader.IsDownloading)
                        {
                            // Mostra a barra de progresso em tempo real se estiver baixando
                            Rect progressRect = EditorGUILayout.GetControlRect(false, 20);
                            EditorGUI.ProgressBar(progressRect, _backendDownloader.Progress, _backendDownloader.StatusMessage);

                            GUI.backgroundColor = Color.red;
                            if (GUILayout.Button("Cancel Download"))
                            {
                                _backendDownloader.Cancel();
                            }
                            GUI.backgroundColor = Color.white;
                        }
                        else
                        {
                            EditorGUILayout.BeginHorizontal();

                            // A) BOTÃO PRINCIPAL (ocupa o espaço restante)
                            GUI.enabled = isDifferentBackend;
                            string buttonText = isDifferentBackend ? $"Switch to {config.DetectedHardware} Backend" : "Updated";

                            if (GUILayout.Button(buttonText, GUILayout.Height(25)))
                            {
                                _backendDownloader.StartSession();
                                _ = _backendDownloader.InstallBackendAsync(config.DetectedHardware);
                            }
                            GUI.enabled = true; // Libera a GUI imediatamente para o próximo botão não herdar a trava!

                            // B) NOVO BOTÃO: DETECT NEW HARDWARE (Menor e com largura fixa)
                            if (GUILayout.Button("Detect New Hardware", GUILayout.Height(25), GUILayout.Width(150)))
                            {
                                config.UpdateBestBackend();
                            }

                            EditorGUILayout.EndHorizontal();
                        }

                        EditorGUILayout.Space(10);

                        // 2. BUSCA DO ARQUIVO GGUF DO MODELO VIA SELETOR DO SISTEMA
                        EditorGUILayout.LabelField("Model Path Configuration", EditorStyles.boldLabel);
                        EditorGUILayout.BeginHorizontal();

                        config.GgufModelFile = EditorGUILayout.TextField("GGUF Model File Path", config.GgufModelFile);

                        if (GUILayout.Button("Browse...", GUILayout.Width(75)))
                        {
                            string initialDir = !string.IsNullOrEmpty(config.GgufModelFile) ? Path.GetDirectoryName(config.GgufModelFile) : "";
                            string selectedPath = EditorUtility.OpenFilePanel("Select GGUF Model File", initialDir, "gguf");

                            if (!string.IsNullOrEmpty(selectedPath))
                            {
                                config.GgufModelFile = selectedPath;
                                GUI.FocusControl(null);
                            }
                        }

                        if (!string.IsNullOrEmpty(config.GgufModelFile))
                        {
                            GUI.backgroundColor = new Color(1f, 0.4f, 0.4f);
                            if (GUILayout.Button(new GUIContent("X", "Clear model path"), GUILayout.Width(25)))
                            {
                                config.GgufModelFile = "";
                                GUI.FocusControl(null);
                            }
                            GUI.backgroundColor = Color.white;
                        }

                        EditorGUILayout.EndHorizontal();
                        break;
                }

                if (config.ProviderType == LLMProviderType.OpenAIRestServer)
                {
                    GUI.enabled = !_isTestingConnection;
                    if (GUILayout.Button("Test Connection")) { TestConnection(); }
                    GUI.enabled = true;
                    EditorGUILayout.HelpBox(_connectionTestResult, MessageType.None);
                }
                // --- TOKEN USAGE ---
                EditorGUILayout.Space(10);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("Token Usage", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Reset", GUILayout.Width(60)))
                {
                    if (EditorUtility.DisplayDialog(
                            "Reset Token Usage",
                            "Are you sure you want to reset the accumulated token counters?",
                            "Reset",
                            "Cancel"))
                    {
                        config.ResetTokenCounters();
                        GUI.FocusControl(null);
                    }
                }
                EditorGUILayout.EndHorizontal();

                GUI.enabled = false;
                EditorGUILayout.LongField("Prompt Tokens (Sent)", config.TotalPromptTokens);
                EditorGUILayout.LongField("Completion Tokens (Generated)", config.TotalCompletionTokens);
                EditorGUILayout.LongField("Total Tokens", config.TotalTokens);
                GUI.enabled = true;
                // --- GENERATION SETTINGS ---
                EditorGUILayout.Space(15);
                EditorGUILayout.LabelField("Generation Settings", EditorStyles.boldLabel);
                config.Temperature = EditorGUILayout.Slider("Temperature", config.Temperature, 0f, 2f);
                config.MaxTokens = EditorGUILayout.IntField("Max Tokens", config.MaxTokens);
                config.MaxAttempts = Mathf.Max(1, EditorGUILayout.IntField("Max Attempts (Per Test)", config.MaxAttempts));
                config.MaxCorrections = Mathf.Max(0, EditorGUILayout.IntField("Max Corrections (Per Attempt)", config.MaxCorrections));
                config.MaxDepthOfEnhancedContext = EditorGUILayout.IntField("Max Depth of Enhanced Context (0 to disable)", config.MaxDepthOfEnhancedContext);
                config.MaxLoopOfTestEnhancement = EditorGUILayout.IntField("Max Loop of Test Enhancement (0 to disable)", config.MaxLoopOfTestEnhancement);

                EditorGUILayout.Space(5);
                EditorGUILayout.LabelField("Pipeline Stages", EditorStyles.miniBoldLabel);
                config.EnableIntentionPrompt = EditorGUILayout.Toggle("Enable Intention Prompt", config.EnableIntentionPrompt);
                config.EnableTestCase = EditorGUILayout.Toggle("Enable Test Case", config.EnableTestCase);
                EditorGUILayout.Space(5);
                EditorGUILayout.LabelField("Execution & Cleanup", EditorStyles.miniBoldLabel);
                config.TestAfterGeneration = EditorGUILayout.Toggle(
                    new GUIContent("Test after generation", "Automatically runs generated tests via TestExecutor after creation."),
                    config.TestAfterGeneration
                );

                GUI.enabled = config.TestAfterGeneration;
                config.DeleteTestsThatFailInFirstExecution = EditorGUILayout.Toggle(
                    new GUIContent("Delete tests that fail in the first execution", "Removes generated test assets if their initial execution fails."),
                    config.DeleteTestsThatFailInFirstExecution
                );
                GUI.enabled = true;

                EditorGUILayout.Space(5);
                config.ShowAllLLmComm = EditorGUILayout.Toggle("Show LLM Communications", config.ShowAllLLmComm);
                config.DefaultTearDown = EditorGUILayout.Toggle("Force Default TearDown", config.DefaultTearDown);

                EditorGUILayout.Space(5);
                EditorGUILayout.EndVertical();
            }

            // ==========================================================================
            // STRICTLY LOCAL CONFIGURATIONS
            // ==========================================================================
            EditorGUILayout.Space(25);
            EditorGUILayout.LabelField("Test & Assembly Configuration", EditorStyles.boldLabel);

            EditorGUILayout.HelpBox("Drag or Select the Assembly Definition (.asmdef) files from your project here.\n", MessageType.Info);

            config.MainProjectAssembly = EditorGUILayout.ObjectField("Project Assembly (Runtime)", config.MainProjectAssembly, typeof(UnityEditorInternal.AssemblyDefinitionAsset), false) as UnityEditorInternal.AssemblyDefinitionAsset;
            config.PlayModeTestAssembly = EditorGUILayout.ObjectField("Play Mode Tests Assembly", config.PlayModeTestAssembly, typeof(UnityEditorInternal.AssemblyDefinitionAsset), false) as UnityEditorInternal.AssemblyDefinitionAsset;
            config.EditorTestAssembly = EditorGUILayout.ObjectField("Editor Tests Assembly", config.EditorTestAssembly, typeof(UnityEditorInternal.AssemblyDefinitionAsset), false) as UnityEditorInternal.AssemblyDefinitionAsset;


            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField(new GUIContent("Custom Templates Folder (Optional)", "Leave blank to use the plugin's default templates."));

            config.CustomTemplatesFolder = EditorGUILayout.ObjectField(
                "Template Folder",
                config.CustomTemplatesFolder,
                typeof(DefaultAsset),
                false
            ) as DefaultAsset;
            
            EditorGUILayout.Space(20);
            EditorGUILayout.LabelField("CLI / Batch Automation", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Generates a ready-to-run command for your OS to run test generation across the project in headless batchmode.\n" +
                "Note: Close the Unity Editor before running this command on the same project.",
                MessageType.Info
            );

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Copy CLI Command for This OS", GUILayout.Height(26), GUILayout.Width(220)))
            {
                string command = BuildCliCommandForCurrentOS();
                EditorGUIUtility.systemCopyBuffer = command;
                _cliCopyFeedback = "Copied to clipboard!";
            }

            if (!string.IsNullOrEmpty(_cliCopyFeedback))
            {
                EditorGUILayout.LabelField(_cliCopyFeedback, EditorStyles.miniLabel);
            }
            EditorGUILayout.EndHorizontal();

            if (EditorGUI.EndChangeCheck())
            {
                config.Save();
            }
        }
        
        private static string BuildCliCommandForCurrentOS()
        {
            string projectPath = Path.GetFullPath(Path.Combine(Application.dataPath, ".."))
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string logPath = Path.Combine(projectPath, "Logs", "lnd_cli.log");

            string unityExe = EditorApplication.applicationPath;

#if UNITY_EDITOR_OSX
            if (unityExe.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
            {
                unityExe = Path.Combine(unityExe, "Contents", "MacOS", "Unity");
            }
#elif UNITY_EDITOR_WIN
            unityExe = unityExe.Replace("/", "\\");
            projectPath = projectPath.Replace("/", "\\");
            logPath = logPath.Replace("/", "\\");
#endif

            return $"\"{unityExe}\" -batchmode -nographics -quit -projectPath \"{projectPath}\" -executeMethod {CliExecuteMethod} -logFile \"{logPath}\"";
        }

        private static void OnTelemetryChanged(bool previous, bool current)
        {
            if (current && !previous)
            {
                TelemetryEnableFlow();
            }
            else if (!current && previous)
            {
                TelemetryDisableFlow();
            }
        }

        private static async void TelemetryEnableFlow()
        {
            var old = TelemetryQueue.GetReenableData();
            if (old.Count == 0) return;

            bool includeOld = EditorUtility.DisplayDialog(
                "Telemetry Enabled",
                "Do you want to send previously stored anonymous telemetry data?",
                "Send old data",
                "Only future data"
            );

            if (!includeOld) return;

            // SendBatchAsync já bloqueia concorrência e só chama MarkAsSent após sucesso confirmado
            await TelemetrySender.SendBatchAsync(old);
        }

        private static async void TelemetryDisableFlow()
        {
            bool confirmDelete = EditorUtility.DisplayDialog(
                "Telemetry Disabled",
                "Do you want to request deletion of your telemetry data on the server?",
                "Delete the data that was sent",
                "You can keep it"
            );

            if (!confirmDelete) return;

            string installationId = LnDConfig.instance.InstallationId;
            bool success = await TelemetrySender.RequestDeleteAsync(installationId);

            if (success)
            {
                // Volta na main thread após o await: seguro para atualizar fila e salvar no disco
                TelemetryQueue.MarkAllAsDoNotSend();
            }
        }

        private async void TestConnection()
        {
            _isTestingConnection = true;
            _connectionTestResult = "Testing...";
            try
            {
                var config = LnDConfig.instance;
                var llmService = config.GetCurrentService();

                var prompt = new Prompt();
                prompt.Messages.Add(new ChatMessage { role = "user", content = "This is a test. Do you hear me?" });

                var requestData = new LLMRequestData(prompt, config);

                LLMResponse response = await llmService.GetResponseAsync(requestData);
                _connectionTestResult = response.Success ? $"OK - Success! Response: '{response.Content}'" : $"Failed. Error: {response.ErrorMessage}";
            }
            catch (System.Exception ex) { _connectionTestResult = $"Failed. Exception: {ex.Message}"; }
            finally { _isTestingConnection = false; }
        }


    }
}

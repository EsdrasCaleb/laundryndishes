using System;
using System.IO;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Serialization;

namespace LaundryNDishes.Core
{
    public enum LLMProviderType { OpenAIRestServer, LlamaCppDirect }
    
    // --- NOVO ENUM DE HARDWARE ---
    public enum LlamaCppHardwareBackend 
    { 
        CPU, 
        CPU_AVX, 
        CPU_AVX2, 
        CPU_AVX512, 
        Vulkan, 
        CUDA11, 
        CUDA12,
        MACOS,
        ARM
    }

    [FilePath("ProjectSettings/LaundryNDishesSettings.asset", FilePathAttribute.Location.ProjectFolder)]
    public class LnDConfig : ScriptableSingleton<LnDConfig>
    {
        // Prefixo GLOBAL (as configurações serão compartilhadas por todos os projetos do seu computador)
        private const string GlobalPrefPrefix = "LnD_Global_";
        
        [SerializeField] private bool isInitialized = false;

        // --- PROPRIEDADE DE ISOLAÇÃO ---
        [SerializeField] private bool useProjectSettingsOnly = false;

        [NonSerialized] private string llmApiKey = string.Empty;

        [NonSerialized] private LLMProviderType providerType = LLMProviderType.OpenAIRestServer;
        [NonSerialized] private string llmServerUrl = "";
        [NonSerialized] private string llmModel = "";
        [SerializeField] private int minRequestIntervalMs = 0;
        [SerializeField] private string ggufModelFile = "";
        [SerializeField] private string onnxModelPath = "";
        [SerializeField] private string tokenizerPath = "";
        [SerializeField] private float temperature = 0.7f;
        [SerializeField] private int maxTokens = 2048;
        [SerializeField] private long _totalPromptTokens;
        [SerializeField] private long _totalCompletionTokens;
        [SerializeField] private AssemblyDefinitionAsset mainProjectAssembly;
        [SerializeField] private AssemblyDefinitionAsset playModeTestAssembly;
        [SerializeField] private AssemblyDefinitionAsset editorTestAssembly;
        [SerializeField] private DefaultAsset customTemplatesFolder;
        [SerializeField] private bool testAfterGeneration = false;
        [SerializeField] private bool deleteTestsThatFailInFirstExecution = false;
        [SerializeField] private TestDatabase activeDatabase;
        [SerializeField] private int maxCorrections = 5;
        [SerializeField] private int maxAttempts = 5;
        [SerializeField] private int maxDepthOfEnhancedContext = 2;
        [SerializeField] private int maxLoopOfTestEnhancement = 3;
        [SerializeField] private bool enableIntentionPrompt = true;
        [SerializeField] private bool enableTestCase = true;
        [SerializeField, FormerlySerializedAs("showAllLLmComm")] private bool logActions = true;
        [SerializeField] private bool defaultTearDown = true;
        [SerializeField] private LlamaCppHardwareBackend activeHardwareBackend = LlamaCppHardwareBackend.CPU_AVX2;
        [SerializeField] private LlamaCppHardwareBackend detectedHardware;

        // --- Propriedades Públicas ---
        public bool UseProjectSettingsOnly { get => useProjectSettingsOnly; set => useProjectSettingsOnly = value; }
        public LLMProviderType ProviderType { get => providerType; set => providerType = value; }
        public string LlmServerUrl { get => llmServerUrl; set => llmServerUrl = value; }
        public string LlmModel { get => llmModel; set => llmModel = value; }
        public int MinRequestIntervalMs
        {
            get => minRequestIntervalMs;
            set => minRequestIntervalMs = Mathf.Max(0, value);
        }
        public string GgufModelFile { get => ggufModelFile; set => ggufModelFile = value; }
        public string OnnxModelPath { get => onnxModelPath; set => onnxModelPath = value; }
        public string TokenizerPath { get => tokenizerPath; set => tokenizerPath = value; }
        public float Temperature { get => temperature; set => temperature = value; }
        public int MaxTokens { get => maxTokens; set => maxTokens = value; }
        public int MaxAttempts
        {
            get => Mathf.Max(1, maxAttempts);
            set => maxAttempts = Mathf.Max(1, value);
        }

        public int MaxCorrections
        {
            get => Mathf.Max(0, maxCorrections);
            set => maxCorrections = Mathf.Max(0, value);
        }
        public int MaxDepthOfEnhancedContext { get => maxDepthOfEnhancedContext; set => maxDepthOfEnhancedContext = value; }
        public int MaxLoopOfTestEnhancement { get => maxLoopOfTestEnhancement; set => maxLoopOfTestEnhancement = value; }
        public bool EnableIntentionPrompt { get => enableIntentionPrompt; set => enableIntentionPrompt = value; }
        public bool EnableTestCase { get => enableTestCase; set => enableTestCase = value; }
        public bool LogActions { get => logActions; set => logActions = value; }
        public bool DefaultTearDown { get => defaultTearDown; set => defaultTearDown = value; }
        public DefaultAsset CustomTemplatesFolder { get => customTemplatesFolder; set => customTemplatesFolder = value; }
        public TestDatabase ActiveDatabase { get => activeDatabase; private set => activeDatabase = value; }
        public long TotalPromptTokens => _totalPromptTokens;
        public long TotalCompletionTokens => _totalCompletionTokens;
        public long TotalTokens => _totalPromptTokens + _totalCompletionTokens;
        public float CorrectionTemperature { get; set; } = 0.0f;
        public bool TestAfterGeneration { get => testAfterGeneration; set => testAfterGeneration = value; }
        public bool DeleteTestsThatFailInFirstExecution { get => deleteTestsThatFailInFirstExecution; set => deleteTestsThatFailInFirstExecution = value; }
        /// <summary>
        /// Define qual backend nativo do Llama.cpp está carregado na máquina atual. O padrão é CPU_AVX2.
        /// </summary>
        /// <summary>
        /// Define qual backend nativo do Llama.cpp está instalado neste projeto específico.
        /// </summary>
        public LlamaCppHardwareBackend ActiveHardwareBackend
        {
            get => activeHardwareBackend;
            set
            {
                if (activeHardwareBackend != value)
                {
                    activeHardwareBackend = value;
                    Save(); // Salva no arquivo .asset imediatamente ao mudar
                }
            }
        }
        
        public void AddTokenUsage(int promptTokens, int completionTokens)
        {
            if (promptTokens <= 0 && completionTokens <= 0) return;

            _totalPromptTokens += Math.Max(0, promptTokens);
            _totalCompletionTokens += Math.Max(0, completionTokens);
            EditorUtility.SetDirty(this);
        }

        public void ResetTokenCounters()
        {
            _totalPromptTokens = 0;
            _totalCompletionTokens = 0;
            EditorUtility.SetDirty(this);
            Save();
        }
        
        public LlamaCppHardwareBackend DetectedHardware => detectedHardware;

        public string InstallationId
        {
            get
            {
                string id = EditorPrefs.GetString(GlobalPrefPrefix + "InstallationId", "");

                if (string.IsNullOrEmpty(id))
                {
                    id = Guid.NewGuid().ToString("N");
                    EditorPrefs.SetString(GlobalPrefPrefix + "InstallationId", id);
                }

                return id;
            }
        }
        public bool TelemetryEnabled
        {
            get => EditorPrefs.GetBool(GlobalPrefPrefix + "TelemetryEnabled", false);
            set => EditorPrefs.SetBool(GlobalPrefPrefix + "TelemetryEnabled", value);
        }
        public bool BoostrapWizardShown
        {
            get => EditorPrefs.GetBool(GlobalPrefPrefix + "BoostrapWizardShown", false);
            set => EditorPrefs.SetBool(GlobalPrefPrefix + "BoostrapWizardShown", value);
        }
        
        public bool TermsShown
        {
            get => EditorPrefs.GetBool(GlobalPrefPrefix + "TermsShown", false);
            set => EditorPrefs.SetBool(GlobalPrefPrefix + "TermsShown", value);
        }

        public bool HasTelemetryConsent => TermsShown && TelemetryEnabled;
       
        public AssemblyDefinitionAsset MainProjectAssembly { get => mainProjectAssembly; set => mainProjectAssembly = value; }
        public AssemblyDefinitionAsset PlayModeTestAssembly { get => playModeTestAssembly; set => playModeTestAssembly = value; }
        public AssemblyDefinitionAsset EditorTestAssembly { get => editorTestAssembly; set => editorTestAssembly = value; }
        
        public string LlmApiKey { get => llmApiKey; set => llmApiKey = value; }

        public string PlayTestDestinationFolder
        {
            get
            {
                return PlayModeTestAssembly != null ? Path.GetDirectoryName(AssetDatabase.GetAssetPath(PlayModeTestAssembly)).Replace("\\", "/") : string.Empty;
            }
        }

        public string EditorTestScriptsFolder
        {
            get
            {
                return EditorTestAssembly != null ? Path.GetDirectoryName(AssetDatabase.GetAssetPath(EditorTestAssembly)).Replace("\\", "/") : string.Empty;
            }
        }

        // --- Ciclo de Vida Condicional ---
        private void OnEnable()
        {
            LoadLlmConnectionFromEditorPrefs();

            if (!isInitialized)
            {
                UpdateBestBackend();
                if (!useProjectSettingsOnly)
                {
                    LoadFromEditorPrefs();
                }
                isInitialized = true;
                Save(); 
            }
        }

        /// <summary>
        /// Carrega os dados globais do EditorPrefs para este projeto.
        /// </summary>
        private void LoadFromEditorPrefs()
        {
            minRequestIntervalMs = EditorPrefs.GetInt(GlobalPrefPrefix + "MinRequestIntervalMs", minRequestIntervalMs);
            ggufModelFile = EditorPrefs.GetString(GlobalPrefPrefix + "GgufModelFile", ggufModelFile);
            onnxModelPath = EditorPrefs.GetString(GlobalPrefPrefix + "OnnxModelPath", onnxModelPath);
            tokenizerPath = EditorPrefs.GetString(GlobalPrefPrefix + "TokenizerPath", tokenizerPath);
            temperature = EditorPrefs.GetFloat(GlobalPrefPrefix + "Temperature", temperature);
            maxTokens = EditorPrefs.GetInt(GlobalPrefPrefix + "MaxTokens", maxTokens);
            maxCorrections = EditorPrefs.GetInt(GlobalPrefPrefix + "MaxCorrections", maxCorrections);
            maxAttempts = EditorPrefs.GetInt(GlobalPrefPrefix + "MaxAttempts", maxAttempts);
            maxDepthOfEnhancedContext = EditorPrefs.GetInt(GlobalPrefPrefix + "MaxDepthOfEnhancedContext", maxDepthOfEnhancedContext);
            maxLoopOfTestEnhancement = EditorPrefs.GetInt(GlobalPrefPrefix + "MaxLoopOfTestEnhancement", maxLoopOfTestEnhancement);
            enableIntentionPrompt = EditorPrefs.GetBool(GlobalPrefPrefix + "EnableIntentionPrompt", enableIntentionPrompt);
            enableTestCase = EditorPrefs.GetBool(GlobalPrefPrefix + "EnableTestCase", enableTestCase);
            logActions = EditorPrefs.GetBool(
                GlobalPrefPrefix + "LogActions",
                EditorPrefs.GetBool(GlobalPrefPrefix + "ShowAllLLmComm", logActions)
            );
            defaultTearDown = EditorPrefs.GetBool(GlobalPrefPrefix + "DefaultTearDown", defaultTearDown);
            testAfterGeneration = EditorPrefs.GetBool(GlobalPrefPrefix + "TestAfterGeneration", testAfterGeneration);
            deleteTestsThatFailInFirstExecution = EditorPrefs.GetBool(GlobalPrefPrefix + "DeleteTestsThatFailInFirstExecution", deleteTestsThatFailInFirstExecution);
        }

        private void LoadLlmConnectionFromEditorPrefs()
        {
            llmApiKey = EditorPrefs.GetString(GlobalPrefPrefix + "LlmApiKey", llmApiKey ?? string.Empty);
            providerType = (LLMProviderType)EditorPrefs.GetInt(GlobalPrefPrefix + "ProviderType", (int)providerType);
            llmServerUrl = EditorPrefs.GetString(GlobalPrefPrefix + "LlmServerUrl", llmServerUrl ?? string.Empty);
            llmModel = EditorPrefs.GetString(GlobalPrefPrefix + "LlmModel", llmModel ?? string.Empty);
        }
   

        /// <summary>
        /// Salva as alterações. Sincroniza com o EditorPrefs apenas se a isolação estiver desativada.
        /// </summary>
        public void Save()
        {
            EditorPrefs.SetString(GlobalPrefPrefix + "LlmApiKey", llmApiKey ?? string.Empty);
            EditorPrefs.SetInt(GlobalPrefPrefix + "ProviderType", (int)providerType);
            EditorPrefs.SetString(GlobalPrefPrefix + "LlmServerUrl", llmServerUrl ?? string.Empty);
            EditorPrefs.SetString(GlobalPrefPrefix + "LlmModel", llmModel ?? string.Empty);

            if (!useProjectSettingsOnly)
            {
                EditorPrefs.SetInt(GlobalPrefPrefix + "MinRequestIntervalMs", minRequestIntervalMs);
                EditorPrefs.SetString(GlobalPrefPrefix + "GgufModelFile", ggufModelFile);
                EditorPrefs.SetString(GlobalPrefPrefix + "OnnxModelPath", onnxModelPath);
                EditorPrefs.SetString(GlobalPrefPrefix + "TokenizerPath", tokenizerPath);
                EditorPrefs.SetFloat(GlobalPrefPrefix + "Temperature", temperature);
                EditorPrefs.SetInt(GlobalPrefPrefix + "MaxTokens", maxTokens);
                EditorPrefs.SetInt(GlobalPrefPrefix + "MaxCorrections", maxCorrections);
                EditorPrefs.SetInt(GlobalPrefPrefix + "MaxAttempts", maxAttempts);
                EditorPrefs.SetInt(GlobalPrefPrefix + "MaxDepthOfEnhancedContext", maxDepthOfEnhancedContext);
                EditorPrefs.SetInt(GlobalPrefPrefix + "MaxLoopOfTestEnhancement", maxLoopOfTestEnhancement);
                EditorPrefs.SetBool(GlobalPrefPrefix + "EnableIntentionPrompt", enableIntentionPrompt);
                EditorPrefs.SetBool(GlobalPrefPrefix + "EnableTestCase", enableTestCase);
                EditorPrefs.SetBool(GlobalPrefPrefix + "LogActions", logActions);
                EditorPrefs.SetBool(GlobalPrefPrefix + "DefaultTearDown", defaultTearDown);
                EditorPrefs.SetBool(GlobalPrefPrefix + "TestAfterGeneration", testAfterGeneration);
                EditorPrefs.SetBool(GlobalPrefPrefix + "DeleteTestsThatFailInFirstExecution", deleteTestsThatFailInFirstExecution);
            }

            EditorUtility.SetDirty(this);
            Save(true); 
        }

        public ILLMService GetCurrentService()
        {
            switch (instance.ProviderType)
            {
                case LLMProviderType.OpenAIRestServer: return new OpenAIRestService();
                case LLMProviderType.LlamaCppDirect: return new LlamaCppDirectService();
                default: throw new ArgumentOutOfRangeException(nameof(instance.ProviderType));
            }
        }

        public void SetActiveDatabase(TestDatabase database)
        {
            activeDatabase = database;
        }
        
        [Serializable]
        private class LnDJsonConfig
        {
            public string llmApiKey;
            public string providerType;
            public string llmServerUrl;
            public string llmModel;
            public int minRequestIntervalMs;
            public string ggufModelFile;
            public string onnxModelPath;
            public string tokenizerPath;
            public float temperature;
            public int maxTokens;
            public int maxCorrections;
            public int maxAttempts;
            public int maxDepthOfEnhancedContext;
            public int maxLoopOfTestEnhancement;
            public bool enableIntentionPrompt;
            public bool enableTestCase;
            public bool logActions;
            public bool LogActions;
            public bool showCommunications;
            public bool ShowCommunications;
            public bool showAllLLmComm;
            public bool defaultTearDown;
            public string csvReportPath;
            public string promptRecordPath;
            public bool testAfterGeneration;
            public bool deleteTestsThatFailInFirstExecution;
        }

        /// <summary>
        /// Carrega e sobrescreve configurações a partir de um arquivo JSON.
        /// Campos omitidos no JSON mantêm seus valores atuais.
        /// </summary>
        public bool LoadFromJson(string jsonFilePath)
        {
            if (string.IsNullOrEmpty(jsonFilePath) || !File.Exists(jsonFilePath))
            {
                LaundryNDishes.Core.LnDLog.LogWarning($"[LnD Config] Arquivo JSON não encontrado: {jsonFilePath}");
                return false;
            }

            try
            {
                string jsonContent = File.ReadAllText(jsonFilePath);

                // Inicializa o DTO com os valores atuais para preservar campos omitidos no JSON
                var dto = new LnDJsonConfig
                {
                    llmApiKey = llmApiKey,
                    providerType = providerType.ToString(),
                    llmServerUrl = llmServerUrl,
                    llmModel = llmModel,
                    ggufModelFile = ggufModelFile,
                    onnxModelPath = onnxModelPath,
                    tokenizerPath = tokenizerPath,
                    temperature = temperature,
                    maxTokens = maxTokens,
                    maxCorrections = maxCorrections,
                    maxAttempts = maxAttempts,
                    maxDepthOfEnhancedContext = maxDepthOfEnhancedContext,
                    maxLoopOfTestEnhancement = maxLoopOfTestEnhancement,
                    enableIntentionPrompt = enableIntentionPrompt,
                    enableTestCase = enableTestCase,
                    logActions = logActions,
                    LogActions = logActions,
                    showCommunications = logActions,
                    ShowCommunications = logActions,
                    showAllLLmComm = logActions,
                    defaultTearDown = defaultTearDown,
                    testAfterGeneration = testAfterGeneration,
                    deleteTestsThatFailInFirstExecution = deleteTestsThatFailInFirstExecution,
                };

                JsonUtility.FromJsonOverwrite(jsonContent, dto);

                llmApiKey = dto.llmApiKey;
                if (!string.IsNullOrEmpty(dto.providerType) && Enum.TryParse(dto.providerType, true, out LLMProviderType parsedProvider))
                {
                    providerType = parsedProvider;
                }

                llmServerUrl = dto.llmServerUrl;
                llmModel = dto.llmModel;
                ggufModelFile = dto.ggufModelFile;
                onnxModelPath = dto.onnxModelPath;
                tokenizerPath = dto.tokenizerPath;
                temperature = dto.temperature;
                maxTokens = dto.maxTokens;
                maxCorrections = dto.maxCorrections;
                maxAttempts = dto.maxAttempts;
                maxDepthOfEnhancedContext = dto.maxDepthOfEnhancedContext;
                maxLoopOfTestEnhancement = dto.maxLoopOfTestEnhancement;
                enableIntentionPrompt = dto.enableIntentionPrompt;
                enableTestCase = dto.enableTestCase;
                if (jsonContent.Contains("\"LogActions\""))
                {
                    logActions = dto.LogActions;
                }
                else if (jsonContent.Contains("\"logActions\""))
                {
                    logActions = dto.logActions;
                }
                else if (jsonContent.Contains("\"ShowCommunications\""))
                {
                    logActions = dto.ShowCommunications;
                }
                else if (jsonContent.Contains("\"showCommunications\""))
                {
                    logActions = dto.showCommunications;
                }
                else if (jsonContent.Contains("\"showAllLLmComm\""))
                {
                    logActions = dto.showAllLLmComm;
                }
                defaultTearDown = dto.defaultTearDown;
                testAfterGeneration = dto.testAfterGeneration;
                deleteTestsThatFailInFirstExecution = dto.deleteTestsThatFailInFirstExecution;

                LaundryNDishes.Core.LnDLog.Log($"[LnD Config] Configurações carregadas com sucesso de: {jsonFilePath}");
                return true;
            }
            catch (Exception ex)
            {
                LaundryNDishes.Core.LnDLog.LogError($"[LnD Config] Erro ao carregar JSON '{jsonFilePath}': {ex.Message}");
                return false;
            }
        }
        
        
        
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        private const uint PF_AVX_INSTRUCTIONS_AVAILABLE = 19;
        private const uint PF_AVX2_INSTRUCTIONS_AVAILABLE = 26;
        private const uint PF_AVX512F_INSTRUCTIONS_AVAILABLE = 41;

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool IsProcessorFeaturePresent(uint ProcessorFeature);
#endif
        public void UpdateBestBackend()
        {
            LlamaCppHardwareBackend previousDetected = detectedHardware;
            DetectBestBackend();
            if (previousDetected != detectedHardware)
            {
                Save();
            }
        }
        
        private void DetectBestBackend()
        {
#if UNITY_EDITOR_OSX
            LaundryNDishes.Core.LnDLog.Log("<color=green>[LnD Hardware] Plataforma macOS detectada. Ignorando checagens x86/Windows/Linux -> Selecionando Metal</color>");
            // NOTA: Se o seu Enum usar outro nome para o Mac (ex: 'Metal' ou 'Mac'), altere aqui.
            DetectedHardware = LlamaCppHardwareBackend.MACOS; 
            return;
#endif
            string gpuVendor = SystemInfo.graphicsDeviceVendor.ToLower();
            string gpuName = SystemInfo.graphicsDeviceName.ToLower();
            int vramMB = SystemInfo.graphicsMemorySize;

            LaundryNDishes.Core.LnDLog.Log($"<color=cyan>[LnD Hardware] Analisando sistema: GPU '{SystemInfo.graphicsDeviceName}' ({SystemInfo.graphicsDeviceVendor}) com {vramMB}MB VRAM. CPU: '{SystemInfo.processorType}'</color>");
            
            const int MinVramThresholdMB = 2000;

            // 1. PRIORIDADE MÁXIMA: Placas NVIDIA
            if (gpuVendor.Contains("nvidia") || gpuName.Contains("geforce") || gpuName.Contains("rtx") || gpuName.Contains("gtx") || gpuName.Contains("quadro"))
            {
                if (vramMB >= MinVramThresholdMB || vramMB == 0)
                {
                    bool isOlderNvidia = gpuName.Contains("gtx 6") ||
                                         gpuName.Contains("gtx 7") ||
                                         gpuName.Contains("gtx 8") ||
                                         gpuName.Contains("quadro k") ||
                                         gpuName.Contains("tesla k") ||
                                         gpuName.Contains("titan z") ||
                                         gpuName.Contains("titan black");

                    if (isOlderNvidia)
                    {
                        LaundryNDishes.Core.LnDLog.Log("<color=green>[LnD Hardware] GPU NVIDIA antiga detectada -> Selecionando CUDA11</color>");
                        detectedHardware = LlamaCppHardwareBackend.CUDA11;
                    }
                    else
                    {
                        LaundryNDishes.Core.LnDLog.Log("<color=green>[LnD Hardware] GPU NVIDIA detectada com VRAM suficiente -> Selecionando CUDA12</color>");
                        detectedHardware = LlamaCppHardwareBackend.CUDA12;
                    }
                    return; 
                }
            }

            // 2. SEGUNDA PRIORIDADE: AMD Radeon / Intel Arc (Vulkan)
            // Checa se a GPU é AMD/Intel E se a Unity está ativamente rodando com suporte a Vulkan
            if (gpuVendor.Contains("amd") || gpuVendor.Contains("ati") || gpuName.Contains("radeon") || gpuName.Contains("rx ") || gpuName.Contains("arc "))
            {
                if (vramMB >= MinVramThresholdMB || vramMB == 0)
                {
                    LaundryNDishes.Core.LnDLog.Log("<color=green>[LnD Hardware] GPU AMD/Intel dedicada detectada -> Selecionando Vulkan de forma independente</color>");
                    detectedHardware = LlamaCppHardwareBackend.Vulkan;
                    return; 
                }
            }
            
            var arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture;
            bool isArmArchitecture = arch == System.Runtime.InteropServices.Architecture.Arm || 
                                     arch == System.Runtime.InteropServices.Architecture.Arm64;

            if (isArmArchitecture)
            {
                LaundryNDishes.Core.LnDLog.Log("<color=yellow>[LnD Hardware] Arquitetura ARM detectada (Sem suporte a AVX). Pulando checagens x86 e selecionando CPU básico.</color>");
                detectedHardware = LlamaCppHardwareBackend.CPU;
                return;
            }

#if UNITY_EDITOR_WIN
            try
            {
                if (IsProcessorFeaturePresent(PF_AVX512F_INSTRUCTIONS_AVAILABLE))
                {
                    LaundryNDishes.Core.LnDLog.Log("<color=green>[LnD Hardware] Windows confirmou via Hardware: AVX-512 Suportado</color>");
                    detectedHardware = LlamaCppHardwareBackend.CPU_AVX512;
                    return;
                }
                if (IsProcessorFeaturePresent(PF_AVX2_INSTRUCTIONS_AVAILABLE))
                {
                    LaundryNDishes.Core.LnDLog.Log("<color=green>[LnD Hardware] Windows confirmou via Hardware: AVX2 Suportado</color>");
                    detectedHardware = LlamaCppHardwareBackend.CPU_AVX2;
                    return;
                }
                if (IsProcessorFeaturePresent(PF_AVX_INSTRUCTIONS_AVAILABLE))
                {
                    LaundryNDishes.Core.LnDLog.Log("<color=green>[LnD Hardware] Windows confirmou via Hardware: AVX Antigo Suportado</color>");
                    detectedHardware = LlamaCppHardwareBackend.CPU_AVX;
                    return;
                }
            }
            catch (Exception ex)
            {
                LaundryNDishes.Core.LnDLog.LogWarning($"[LnD Hardware] Erro na API do Windows, usando string de segurança: {ex.Message}");
            }
#endif


            // --- BLOCO EXCLUSIVO DO LINUX ---
#if UNITY_EDITOR_LINUX
            if (System.IO.File.Exists("/proc/cpuinfo"))
            {
                try
                {
                    string cpuInfo = System.IO.File.ReadAllText("/proc/cpuinfo").ToLower();
                    
                    if (cpuInfo.Contains("avx512"))
                    {
                        LaundryNDishes.Core.LnDLog.Log("<color=green>[LnD Hardware] Kernel Linux confirmou via cpuinfo: AVX-512 Suportado</color>");
                        detectedHardware = LlamaCppHardwareBackend.CPU_AVX512;
                        return;
                    }
                    if (cpuInfo.Contains("avx2"))
                    {
                        LaundryNDishes.Core.LnDLog.Log("<color=green>[LnD Hardware] Kernel Linux confirmou via cpuinfo: AVX2 Suportado</color>");
                        detectedHardware = LlamaCppHardwareBackend.CPU_AVX2;
                        return;
                    }
                    if (cpuInfo.Contains("avx"))
                    {
                        LaundryNDishes.Core.LnDLog.Log("<color=green>[LnD Hardware] Kernel Linux confirmou via cpuinfo: AVX Antigo Suportado</color>");
                        detectedHardware = LlamaCppHardwareBackend.CPU_AVX;
                        return;
                    }
                }
                catch (Exception ex)
                {
                    LaundryNDishes.Core.LnDLog.LogWarning($"[LnD Hardware] Erro ao ler /proc/cpuinfo no Linux: {ex.Message}");
                }
            }
#endif


            // --- FALLBACK GENÉRICO SEGURO (Se rodar em outra plataforma ou se as APIs falharem) ---
            // Removi a heurística perigosa baseada em string que causava o falso positivo no seu Ryzen 3700X.
            // Se o código cair aqui, ele assume o perfil mais seguro compatível com a marca.
            string cpuName = SystemInfo.processorType.ToLower();
            
            if (cpuName.Contains("ryzen") || cpuName.Contains("threadripper") || (cpuName.Contains("intel") && cpuName.Contains("core")))
            {
                // Praticamente todo Ryzen e todo Intel Core moderno (Haswell+) suportam AVX2.
                LaundryNDishes.Core.LnDLog.Log("<color=yellow>[LnD Hardware] Fallback de segurança de String acionado -> Selecionando AVX2 por compatibilidade padrão</color>");
                detectedHardware = LlamaCppHardwareBackend.CPU_AVX2;
                return;
            }

            // Segurança máxima absoluta para hardware muito antigo
            LaundryNDishes.Core.LnDLog.Log("<color=red>[LnD Hardware] CPU não identificada -> Selecionando CPU_AVX básico</color>");
            detectedHardware = LlamaCppHardwareBackend.CPU_AVX;
        }

    }
}
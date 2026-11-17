using UnityEditor;
using UnityEngine;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.IO;
using System.Text;
using System.Threading;
using UnityEditor.Compilation;
using System.Linq;


namespace LaundryNDishes.Core
{
    public static class LndCommandLineInterface
    {

        public static void GenerateTest()
        {
            try
            {
                Debug.Log("[LnD CLI] Iniciando processo via linha de comando...");

                string targetScriptPath = GetArgValue("-script");
                string targetMethodName = GetArgValue("-method");
                string promptTypeStr = GetArgValue("-type");

                if (string.IsNullOrEmpty(targetScriptPath) || string.IsNullOrEmpty(targetMethodName))
                {
                    Debug.LogError("[LnD CLI] ERRO: Faltam argumentos! Certifique-se de usar: -script <caminho> -method <nome_do_metodo>");
                    EditorApplication.Exit(1);
                    return;
                }

                MonoScript targetScript = AssetDatabase.LoadAssetAtPath<MonoScript>(targetScriptPath);
                if (targetScript == null)
                {
                    Debug.LogError($"[LnD CLI] ERRO: Não foi possível encontrar o script em: '{targetScriptPath}'");
                    EditorApplication.Exit(1);
                    return;
                }

                var config = LnDConfig.instance;
                var llmService = config.GetCurrentService();
                var generator = new UnitTestGenerator(llmService, config);

                string scriptGuid = AssetDatabase.AssetPathToGUID(targetScriptPath);
                
                // Simulação da busca das dependências exatas no YAML (Adapte seu BuildYamlUsageMap para retornar a classe acima)
                var usageMap = BuildYamlUsageMap(new[] { scriptGuid });
                usageMap.TryGetValue(scriptGuid, out ScriptUsageData usages);

                Debug.Log($"[LnD CLI] Gerando bateria de testes granulares para: {targetScript.name} | Método: {targetMethodName}");

                // INICIA a tarefa assíncrona que vai gerar todos os contextos sequencialmente
                var genTask = GenerateGranularTestsAsync(generator, targetScript, targetMethodName, usages);

                // Inscreve um "checador" no loop do Unity Editor
                EditorApplication.update += () =>
                {
                    if (genTask.IsCompleted)
                    {
                        if (genTask.IsFaulted)
                        {
                            Debug.LogError($"[LnD CLI] ERRO FATAL: {genTask.Exception?.GetBaseException().Message}");
                            EditorApplication.Exit(1);
                        }
                        else
                        {
                            Debug.Log("[LnD CLI] Processo completo finalizado com sucesso!");
                            EditorApplication.Exit(0);
                        }
                    }
                };
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LnD CLI] ERRO FATAL NA EXECUÇÃO: {ex.Message}\n{ex.StackTrace}");
                EditorApplication.Exit(1);
            }
        }
        
        private static async Task GenerateGranularTestsAsync(
            UnitTestGenerator generator, 
            MonoScript script, 
            string targetMethod, 
            ScriptUsageData usages,
            string csvPath = null,
            CancellationToken cancellationToken = default)
        {
            Type scriptType = script.GetClass();
            bool isMonoBehaviour = typeof(MonoBehaviour).IsAssignableFrom(scriptType);
            
            // Descobre se é ciclo de vida (Awake, Start, etc)
            bool isLifecycle = isMonoBehaviour && (targetMethod == "Awake" || targetMethod == "Start" || targetMethod == "Update"); 

            // ---------------------------------------------------------
            // TESTE 1: BASE / PURO / MOCKADO
            // ---------------------------------------------------------
            Debug.Log($"[LnD CLI] -> Gerando Teste Base (Sem contexto de cena) para: {targetMethod} (Lifecycle: {isLifecycle})");
            var baseContext = new PromptContextData
            {
                SutClass = script.text,
                TargetMethod = targetMethod,
                IsPureCSharp = !isMonoBehaviour, // Se for puro, a IA não vai usar GameObjects
                IsUnityLifecycle = isLifecycle,
                AssociatedPrefab = "",
                AssociatedScene = "",
                AssociatedObject = ""
            };
            
            await generator.Generate(script, baseContext, csvPath, cancellationToken);

            // Se for C# puro (ex: não herda de MonoBehaviour), não existe Prefab ou Cena associada, então paramos aqui.
            if (!isMonoBehaviour) return;

            // ---------------------------------------------------------
            // TESTE 2: GRANULARIDADE DE PREFAB (Um para cada!)
            // ---------------------------------------------------------
            if (usages != null)
            {
                foreach (var prefabUsage in usages.Prefabs)
                {
                    Debug.Log($"[LnD CLI] -> Gerando Teste de Integração (Prefab: {prefabUsage.AssetName}) para: {targetMethod}");
                    var prefabContext = new PromptContextData
                    {
                        SutClass = script.text,
                        TargetMethod = targetMethod,
                        IsPureCSharp = false,
                        IsUnityLifecycle = isLifecycle,
                        AssociatedPrefab = prefabUsage.AssetName,
                        AssociatedScene = "", // Vazio, pois estamos testando o Prefab isolado
                        AssociatedObject = prefabUsage.ObjectName
                    };
                    await generator.Generate(script, prefabContext, csvPath, cancellationToken);
                }

                // ---------------------------------------------------------
                // TESTE 3: GRANULARIDADE DE CENA (Um para cada!)
                // ---------------------------------------------------------
                foreach (var sceneUsage in usages.Scenes)
                {
                    Debug.Log($"[LnD CLI] -> Gerando Teste de Integração (Cena: {sceneUsage.AssetName}) para: {targetMethod}");
                    var sceneContext = new PromptContextData
                    {
                        SutClass = script.text,
                        TargetMethod = targetMethod,
                        IsPureCSharp = false,
                        IsUnityLifecycle = isLifecycle,
                        AssociatedPrefab = "", // Vazio, pois estamos testando a Cena real
                        AssociatedScene = sceneUsage.AssetName,
                        AssociatedObject = sceneUsage.ObjectName
                    };
                    await generator.Generate(script, sceneContext, csvPath, cancellationToken);
                }
            }
        }

        /// <summary>
        /// Entry point da CLI para gerar testes para uma pasta inteira.
        /// Comando: -executeMethod LaundryNDishes.CLI.LndCommandLineInterface.GenerateTestsFolder -folder "Assets/Scripts/MinhaPasta"
        /// </summary>
        public static void GenerateTestsFolder()
        {
            try
            {
                Debug.Log("[LnD CLI] Iniciando geração em lote por pasta...");

                string folderPath = GetArgValue("-folder");
                string csvPath = GetArgValue("-csv");


                if (string.IsNullOrEmpty(folderPath) || !AssetDatabase.IsValidFolder(folderPath))
                {
                    Debug.LogError("[LnD CLI] ERRO: Pasta inválida ou não fornecida. Use: -folder <caminho_da_pasta>");
                    EditorApplication.Exit(1);
                    return;
                }
                
                AssetDatabase.DisallowAutoRefresh();
                EditorApplication.LockReloadAssemblies();

                // Iniciamos o processo principal em background
                var batchTask = RunBatchGenerationAsync(folderPath, csvPath);

                // O mesmo truque do update para manter a Unity ativa
                EditorApplication.update += () =>
                {
                    if (batchTask.IsCompleted)
                    {
                        if (batchTask.IsFaulted)
                        {
                            Debug.LogError($"[LnD CLI] ERRO FATAL NO LOTE: {batchTask.Exception?.GetBaseException().Message}");
                            EditorApplication.Exit(1);
                        }
                        else
                        {
                            Debug.Log("[LnD CLI] Geração em lote finalizada com sucesso!");
                            EditorApplication.Exit(0);
                        }
                    }
                };
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LnD CLI] ERRO FATAL: {ex.Message}");
                EditorApplication.Exit(1);
            }
        }
        
        public class ScriptUsageData
        {
            // Guarda a relação exata: (Nome do Asset, Nome do GameObject)
            public List<(string AssetName, string ObjectName)> Prefabs = new List<(string, string)>();
            public List<(string AssetName, string ObjectName)> Scenes = new List<(string, string)>();
        }

        public static async Task RunBatchGenerationAsync(string folderPath, string csvPath = null, CancellationToken cancellationToken = default)
        {
            var config = LnDConfig.instance;
            var llmService = config.GetCurrentService();
            var generator = new UnitTestGenerator(llmService, config);

            if (!string.IsNullOrEmpty(csvPath) && !File.Exists(csvPath))
            {
                File.WriteAllText(csvPath, "SUTClass,SUTMethod,IsPureCSharp,IsUnityLifecycle,TestFile,NumberOfCorrections,Attempts,TimeToGenerate(ms),Status\n");
            }
            
            // BLOQUEIA A RECOMPILAÇÃO: Impede a Unity de travar durante o loop
            EditorApplication.LockReloadAssemblies();

            try
            {
                string[] scriptGuids = AssetDatabase.FindAssets("t:MonoScript", new[] { folderPath });
                int totalScripts = scriptGuids.Length;
                
                Debug.Log("[LnD CLI] Escaneando Cenas e Prefabs para encontrar os Objetos... (Isso é rápido!)");
                var usageMap = BuildYamlUsageMap(scriptGuids);
                Debug.Log("[LnD CLI] Escaneamento concluído!");

                int currentScriptIndex = 0;

                foreach (string guid in scriptGuids)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    currentScriptIndex++;
                    
                    string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                    MonoScript script = AssetDatabase.LoadAssetAtPath<MonoScript>(assetPath);
                    if (script == null) continue;

                    Type scriptType = script.GetClass();
                    if (scriptType == null) continue;

                    bool isTestScript = false;

                    // MODO PRO: Filtragem por nome de Assembly (.asmdef)
                    string scriptAssemblyFile = CompilationPipeline.GetAssemblyNameFromScriptPath(assetPath);
                    bool isPlayModeTest = config.PlayModeTestAssembly != null && scriptAssemblyFile == config.PlayModeTestAssembly.name + ".dll";
                    bool isEditModeTest = config.EditorTestAssembly != null && scriptAssemblyFile == config.EditorTestAssembly.name + ".dll";

                    if (isPlayModeTest || isEditModeTest)
                    {
                        isTestScript = true;
                        Debug.Log($"[LnD CLI] Pulando {script.name} - É um script de teste (Asmdef).");
                    }

                    // Bônus de Segurança (Pastas)
                    if (!isTestScript)
                    {
                        if (config.PlayModeTestAssembly != null)
                        {
                            string playModePath = AssetDatabase.GetAssetPath(config.PlayModeTestAssembly);
                            if (!string.IsNullOrEmpty(playModePath) && assetPath.StartsWith(Path.GetDirectoryName(playModePath).Replace("\\", "/")))
                                isTestScript = true;
                        }

                        if (config.EditorTestAssembly != null && !isTestScript)
                        {
                            string editorPath = AssetDatabase.GetAssetPath(config.EditorTestAssembly);
                            if (!string.IsNullOrEmpty(editorPath) && assetPath.StartsWith(Path.GetDirectoryName(editorPath).Replace("\\", "/")))
                                isTestScript = true;
                        }
                    }

                    if (isTestScript) continue;

                    float progressPercentage = ((float)currentScriptIndex / totalScripts) * 100f;
                    int filledBars = (int)(progressPercentage / 5f);
                    string progressBar = new string('#', filledBars).PadRight(20, '-');

                    Debug.Log($"\n[LnD CLI] PROGRESSO: [{progressBar}] {progressPercentage:F1}% ({currentScriptIndex}/{totalScripts})");

                    var (unitMethods, behaviorMethods) = ScriptMethodAnalyzer.CategorizeMethods(scriptType);
                    usageMap.TryGetValue(guid, out var usages);

                    // Agrupa todos os métodos encontrados para iterar e gerar com a arquitetura unificada
                    var allMethods = new List<string>();
                    allMethods.AddRange(behaviorMethods);
                    allMethods.AddRange(unitMethods);

                    foreach (var method in allMethods)
                    {
                        await GenerateGranularTestsAsync(generator, script, method, usages, csvPath, cancellationToken);
                    }
                }
            }
            finally
            {
                EditorApplication.UnlockReloadAssemblies();
                AssetDatabase.Refresh();
                Debug.Log("[LnD CLI] Todos os testes gerados. Recompilando banco de assets...");
            }
        }

        /// <summary>
        /// Lê Cenas e Prefabs como texto (YAML) para mapear quais GameObjects possuem quais Scripts.
        /// Alta performance (não carrega os assets na memória da Unity).
        /// </summary>
        private static Dictionary<string, ScriptUsageData> BuildYamlUsageMap(string[] targetScriptGuids)
        {
            var map = new Dictionary<string, ScriptUsageData>();
            var targetGuidSet = new HashSet<string>(targetScriptGuids);

            // Busca Prefabs e Cenas
            string[] assetGuids = AssetDatabase.FindAssets("t:Prefab t:Scene");

            foreach (var assetGuid in assetGuids)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(assetGuid);
                string assetName = Path.GetFileNameWithoutExtension(assetPath);
                bool isScene = assetPath.EndsWith(".unity");

                try
                {
                    // Dicionários locais para mapear os dados ANTES de resolvê-los
                    var gameObjectNames = new Dictionary<string, string>(); // FileID -> Nome do GameObject
                    var scriptUsagesInFile = new List<(string goRefId, string scriptGuid)>(); // Ligações encontradas

                    string currentFileId = null;
                    string currentBlockType = null;
                    string currentGoRefId = null; 

                    foreach (var line in File.ReadLines(assetPath))
                    {
                        // Detecta o início de um novo bloco (ex: --- !u!1 &12345)
                        if (line.StartsWith("--- !u!"))
                        {
                            int idIndex = line.IndexOf('&');
                            if (idIndex != -1) currentFileId = line.Substring(idIndex + 1).Trim();
                            
                            currentBlockType = null;
                            currentGoRefId = null;
                            continue;
                        }

                        // Identifica o tipo do bloco (GameObject:, MonoBehaviour:, etc)
                        if (currentBlockType == null && line.EndsWith(":") && !line.StartsWith(" "))
                        {
                            currentBlockType = line.TrimEnd(':');
                            continue;
                        }

                        // Coleta o nome do GameObject
                        if (currentBlockType == "GameObject")
                        {
                            if (line.StartsWith("  m_Name:"))
                            {
                                string goName = line.Substring(9).Trim();
                                if (currentFileId != null) gameObjectNames[currentFileId] = goName;
                            }
                        }
                        // Coleta as referências do MonoBehaviour
                        else if (currentBlockType == "MonoBehaviour")
                        {
                            if (line.StartsWith("  m_GameObject:"))
                            {
                                int start = line.IndexOf("fileID: ") + 8;
                                int end = line.IndexOf('}', start);
                                if (start > 7 && end > start) currentGoRefId = line.Substring(start, end - start);
                            }
                            else if (line.StartsWith("  m_Script:"))
                            {
                                int guidStart = line.IndexOf("guid: ");
                                if (guidStart != -1)
                                {
                                    guidStart += 6;
                                    int guidEnd = line.IndexOf(',', guidStart);
                                    if (guidEnd == -1) guidEnd = line.IndexOf('}', guidStart);
                                    
                                    if (guidEnd > guidStart)
                                    {
                                        string scriptGuid = line.Substring(guidStart, guidEnd - guidStart).Trim();

                                        // Se for um script de interesse, salvamos a intenção de uso para resolver no final
                                        if (targetGuidSet.Contains(scriptGuid) && currentGoRefId != null)
                                        {
                                            scriptUsagesInFile.Add((currentGoRefId, scriptGuid));
                                        }
                                    }
                                }
                            }
                        }
                    }

                    // --- FIM DA LEITURA DO ARQUIVO ---
                    // Agora resolvemos as dependências com o mapeamento completo do arquivo
                    foreach (var usage in scriptUsagesInFile)
                    {
                        string scriptGuid = usage.scriptGuid;
                        string goRefId = usage.goRefId;

                        if (!map.ContainsKey(scriptGuid)) 
                            map[scriptGuid] = new ScriptUsageData();
    
                        // Pega o nome do objeto, ou usa o ID como fallback
                        string objName = gameObjectNames.TryGetValue(goRefId, out string foundName) ? foundName : $"ID_{goRefId}";

                        // Adiciona a Tupla completa (AssetName, ObjectName) na lista correspondente
                        if (isScene) 
                            map[scriptGuid].Scenes.Add((assetName, objName));
                        else 
                            map[scriptGuid].Prefabs.Add((assetName, objName));
                    }
                }
                catch (Exception)
                {
                    // Ignora arquivos corrompidos silenciosamente
                }
            }

            return map;
        }

        // Helper para ler argumentos do terminal
        private static string GetArgValue(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == name && i + 1 < args.Length)
                {
                    return args[i + 1];
                }
            }
            return null;
        }


        //Call to get generated Test List
        public static void ExportTestReport()
        {
            try
            {
                string csvPath = GetArgValue("-csv");
                if (string.IsNullOrEmpty(csvPath))
                {
                    Debug.LogError("[LnD CLI] ERRO: Caminho do CSV não fornecido.");
                    EditorApplication.Exit(1);
                    return;
                }

                var db = TestDatabase.Instance;

                var sb = new StringBuilder();

                // MODIFICAÇÃO: Adicionada a coluna "Status" no cabeçalho do CSV
                sb.AppendLine("File,Path,Type,ClassName,TestName,Status");

                foreach (var t in db.AllTests)
                {
                    if (t.GeneratedTestScript == null) continue;

                    string fileName = t.GeneratedTestScript.name;
                    string assetPath = AssetDatabase.GetAssetPath(t.GeneratedTestScript);

                    // MODIFICAÇÃO: Deixa o nome do tipo legível igual ao Drawer
                    string testType = t.type.ToString() switch
                    {
                        "Uniti" => "Unitary (PlayMode)",
                        "Unitieditor" => "Unitary (EditMode)",
                        "Behavior" => "Unitary In LifeCicle (PlayMode)",
                        "Integration" => "Integration (PlayMode)",
                        "Scriptable" => "Unitary In Scriptable (PlayMode)",
                        "Prefab" => "Unitary In Prefab (PlayMode)",
                        "Scene" => "Unitary In Scene (PlayMode)",
                        _ => t.type.ToString()
                    };

                    Type scriptType = t.GeneratedTestScript.GetClass();
                    if (scriptType == null) continue;

                    string className = scriptType.FullName ?? scriptType.Name;

                    var methods = scriptType.GetMethods(System.Reflection.BindingFlags.Public |
                                                        System.Reflection.BindingFlags.Instance |
                                                        System.Reflection.BindingFlags.Static);

                    foreach (var method in methods)
                    {
                        if (method.DeclaringType != scriptType) continue;
                        if (method.IsSpecialName) continue;

                        // MODIFICAÇÃO: Filtra para exportar APENAS métodos que são testes reais
                        bool isTest = System.Attribute.IsDefined(method, typeof(NUnit.Framework.TestAttribute)) ||
                                    System.Attribute.IsDefined(method, typeof(UnityEngine.TestTools.UnityTestAttribute));
                        if (!isTest) continue;

                        string testName = method.Name;

                        // =================================================================================
                        // ADIÇÃO: BUSCA E MAPEA O STATUS DO TESTE INDIVIDUAL
                        // =================================================================================
                        var existingTest = t.IndividualTests.Find(it => it.MethodName == testName);
                        string statusText = "PENDING"; // Fallback se o teste nunca foi executado

                        if (existingTest != null)
                        {
                            statusText = existingTest.Status switch
                            {
                                SingleTestStatus.Passed => "PASSED",
                                SingleTestStatus.Failed => "FAILED",
                                SingleTestStatus.Inconclusive => "INCONCLUSIVE",
                                SingleTestStatus.Skipped => "SKIPPED",
                                _ => "PENDING"
                            };
                        }
                        // =================================================================================

                        // MODIFICAÇÃO: Inclui o statusText no final da linha do CSV
                        sb.AppendLine($"{fileName},{assetPath},{testType},{className},{testName},{statusText}");
                    }
                }

                string directory = Path.GetDirectoryName(csvPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(csvPath, sb.ToString(), Encoding.UTF8);
                Debug.Log($"[LnD CLI] Manifesto de testes com telemetria de Status gerado em: {csvPath}");

                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LnD CLI] ERRO FATAL AO GERAR MANIFESTO: {ex.Message}");
                EditorApplication.Exit(1);
            }
        }

        // <summary>
        /// Instala o backend Llama.cpp especificado via argumento no terminal.
        /// 
        /// COMO USAR NO TERMINAL:
        /// Passo 1: Passe a flag '-backend' seguida por um dos valores abaixo (case-insensitive):
        /// 
        /// Backends Possíveis:
        ///   CPU        -> Para CPUs muito antigas (pré-2011) sem instruções avançadas.
        ///   CPU_AVX    -> Para CPUs antigas (2011-2013, ex: Intel Sandy Bridge).
        ///   CPU_AVX2   -> Padrão recomendado para 99% das CPUs modernas (AMD Ryzen / Intel moderno).
        ///   CPU_AVX512 -> Apenas para AMD Zen 4+ (Ryzen 7000+) ou Intel Xeon/Ice Lake.
        ///   Vulkan     -> Para GPUs AMD Radeon (Dedicas/APUs fortes) ou Intel Arc.
        ///   CUDA11     -> Para placas NVIDIA mais antigas (Série GTX 600 a GTX 800).
        ///   CUDA12     -> Para placas NVIDIA modernas (GTX 900, Série 10, RTX 20/30/40).
        /// 
        /// EXEMPLO DE COMANDO (Linux/macOS):
        /// ./Unity -batchmode -nographics -projectPath "/caminho/do/projeto" -executeMethod LaundryNDishes.Core.LndCommandLineInterface.InstallBackendCLI -backend Vulkan -quit
        /// 
        /// EXEMPLO DE COMANDO (Windows):
        /// Unity.exe -batchmode -nographics -projectPath "C:/Projeto" -executeMethod LaundryNDishes.Core.LndCommandLineInterface.InstallBackendCLI -backend CUDA12 -quit
        /// </summary>
        public static void InstallBackendCLI()
        {
            Debug.Log("[LnD CLI] Iniciando rotina de instalação de backend via linha de comando...");
            LlamaCppHardwareBackend targetBackend;
            try
            {
                // 1. Lê o argumento '-backend' passado pelo usuário na linha de comando
                string backendArg = GetArgValue("-backend");

                if (string.IsNullOrEmpty(backendArg))
                {
                    LnDConfig.instance.UpdateBestBackend();
                    targetBackend = LnDConfig.instance.DetectedHardware;
                }
                else
                {

                    // 2. Converte a string do terminal para o Enum LlamaCppHardwareBackend ignorando maiúsculas/minúsculas
                    if (!Enum.TryParse(backendArg, true, out targetBackend))
                    {
                        Debug.LogError(
                            $"[LnD CLI] ERRO: O valor '{backendArg}' não é um backend válido! Valores aceitos: CPU, CPU_AVX, CPU_AVX2, CPU_AVX512, Vulkan, CUDA11, CUDA12.");
                        if (Application.isBatchMode) EditorApplication.Exit(1);
                        return;
                    }
                }

                Debug.Log($"[LnD CLI] Backend selecionado via argumento: {targetBackend}");

                // 3. Acessa o Config do projeto
                LnDConfig config = LnDConfig.instance;

                // 4. Verifica se já está instalado para economizar tempo/banda no CI/CD
                if (config.ActiveHardwareBackend == targetBackend)
                {
                    Debug.Log($"[LnD CLI] O backend '{targetBackend}' já está configurado e atualizado neste projeto. Nenhuma ação necessária.");
                    if (Application.isBatchMode) EditorApplication.Exit(0);
                    return;
                }

                Debug.Log($"[LnD CLI] Iniciando o download e bootstrap do backend '{targetBackend}'...");

                // 5. Executa o download de forma assíncrona com bloqueio síncrono da thread para o modo -batchmode não fechar
                LlamaCppBackendDownloader downloader = new LlamaCppBackendDownloader();
                downloader.StartSession();

                Task downloadTask = Task.Run(async () => 
                {
                    await downloader.InstallBackendAsync(targetBackend);
                });

                // Trava a execução do terminal até o download ser finalizado
                downloadTask.Wait();

                if (downloader.Progress >= 1.0f)
                {
                    // 6. Atualiza o projeto com o novo backend e salva o .asset
                    config.ActiveHardwareBackend = targetBackend;
                    config.Save();
                    
                    Debug.Log($"[LnD CLI] SUCESSO: Backend '{targetBackend}' foi baixado, instalado e configurado como ativo no projeto!");
                    if (Application.isBatchMode) EditorApplication.Exit(0);
                }
                else
                {
                    Debug.LogError($"[LnD CLI] ERRO: Falha ao instalar o backend. Status final: {downloader.StatusMessage}");
                    if (Application.isBatchMode) EditorApplication.Exit(1);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LnD CLI] Exceção crítica na execução do comando CLI: {ex.Message}\n{ex.StackTrace}");
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

    }
}

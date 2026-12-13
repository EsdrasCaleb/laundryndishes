using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LaundryNDishes.Telemetry;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace LaundryNDishes.Core
{
    public static class LndCommandLineInterface
    {
        private static void ApplyCliConfigOverrides()
        {
            string jsonConfigPath = GetArgValue("-config");
            if (!string.IsNullOrEmpty(jsonConfigPath))
                LnDConfig.instance.LoadFromJson(jsonConfigPath);
        }
        
        private static BenchmarkReporter CreateReporterFromCli(LnDConfig config)
        {
            string reportFolder = GetArgValue("-reportFolder");
            string runId = GetArgValue("-runId");
            return new BenchmarkReporter(config, reportFolder, runId);
        }

        public static void GenerateTest()
        {
            try
            {
                Debug.Log("[LnD CLI] Iniciando processo via linha de comando...");

                ApplyCliConfigOverrides();

                string targetScriptPath = GetArgValue("-script");
                string targetMethodName = GetArgValue("-method");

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
                var reporter = new BenchmarkReporter(config, GetArgValue("-runId"));
                var generator = new UnitTestGenerator(config.GetCurrentService(), config, reporter);

                string scriptGuid = AssetDatabase.AssetPathToGUID(targetScriptPath);
                var usageMap = BuildYamlUsageMap(new[] { scriptGuid });
                usageMap.TryGetValue(scriptGuid, out ScriptUsageData usages);

                Debug.Log($"[LnD CLI] RunId: {reporter.RunId} | Gerando testes granulares para: {targetScript.name} | Método: {targetMethodName}");

                var genTask = GenerateGranularTestsAsync(generator, targetScript, targetMethodName, usages);

                EditorApplication.update += () =>
                {
                    if (!genTask.IsCompleted) return;

                    if (genTask.IsFaulted)
                    {
                        Debug.LogError($"[LnD CLI] ERRO FATAL: {genTask.Exception?.GetBaseException().Message}");
                        EditorApplication.Exit(1);
                    }
                    else
                    {
                        Debug.Log($"[LnD CLI] Processo finalizado com sucesso! RunId: {reporter.RunId} ({reporter.RunElapsedMs}ms)");
                        EditorApplication.Exit(0);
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
            CancellationToken cancellationToken = default)
        {
            Type scriptType = script.GetClass();
            bool isMonoBehaviour = typeof(MonoBehaviour).IsAssignableFrom(scriptType);
            bool isLifecycle = isMonoBehaviour && (targetMethod == "Awake" || targetMethod == "Start" || targetMethod == "Update");

            // TESTE 1: BASE / PURO / MOCKADO
            Debug.Log($"[LnD CLI] -> Gerando Teste Base (Sem contexto de cena) para: {targetMethod} (Lifecycle: {isLifecycle})");
            var baseContext = new PromptContextData
            {
                SutClassName = script.name,
                SutClass = script.text,
                TargetMethod = targetMethod,
                IsPureCSharp = !isMonoBehaviour,
                IsUnityLifecycle = isLifecycle,
                AssociatedPrefab = "",
                AssociatedScene = "",
                AssociatedObject = ""
            };

            await generator.Generate(script, baseContext, cancellationToken);

            if (!isMonoBehaviour || usages == null) return;

            // TESTE 2: GRANULARIDADE DE PREFAB
            foreach (var prefabUsage in usages.Prefabs)
            {
                Debug.Log($"[LnD CLI] -> Gerando Teste de Integração (Prefab: {prefabUsage.AssetName}) para: {targetMethod}");
                var prefabContext = new PromptContextData
                {
                    SutClassName = script.name,
                    SutClass = script.text,
                    TargetMethod = targetMethod,
                    IsPureCSharp = false,
                    IsUnityLifecycle = isLifecycle,
                    AssociatedPrefab = prefabUsage.AssetName,
                    AssociatedScene = "",
                    AssociatedObject = prefabUsage.ObjectName
                };
                await generator.Generate(script, prefabContext, cancellationToken);
            }

            // TESTE 3: GRANULARIDADE DE CENA
            foreach (var sceneUsage in usages.Scenes)
            {
                Debug.Log($"[LnD CLI] -> Gerando Teste de Integração (Cena: {sceneUsage.AssetName}) para: {targetMethod}");
                var sceneContext = new PromptContextData
                {
                    SutClassName = script.name,
                    SutClass = script.text,
                    TargetMethod = targetMethod,
                    IsPureCSharp = false,
                    IsUnityLifecycle = isLifecycle,
                    AssociatedPrefab = "",
                    AssociatedScene = sceneUsage.AssetName,
                    AssociatedObject = sceneUsage.ObjectName
                };
                await generator.Generate(script, sceneContext, cancellationToken);
            }
        }

        /// <summary>
        /// Entry point da CLI para gerar testes para uma pasta inteira.
        /// Comando: -executeMethod LaundryNDishes.Core.LndCommandLineInterface.GenerateTestsFolder -folder "Assets/Scripts/MinhaPasta" -config "C:/config.json" -csv "C:/report.csv" -prompts "C:/prompts.jsonl" -runId "exp_01"
        /// </summary>
        public static void GenerateTestsFolder()
        {
            try
            {
                Debug.Log("[LnD CLI] Iniciando geração em lote por pasta...");

                ApplyCliConfigOverrides();

                string folderPath = GetArgValue("-folder");
                if (string.IsNullOrEmpty(folderPath) || !AssetDatabase.IsValidFolder(folderPath))
                {
                    Debug.LogError("[LnD CLI] ERRO: Pasta inválida ou não fornecida. Use: -folder <caminho_da_pasta>");
                    EditorApplication.Exit(1);
                    return;
                }

                var reporter = new BenchmarkReporter(LnDConfig.instance, GetArgValue("-runId"));
                var batchTask = RunBatchGenerationAsync(folderPath, default, reporter);

                EditorApplication.update += () =>
                {
                    if (!batchTask.IsCompleted) return;

                    if (batchTask.IsFaulted)
                    {
                        Debug.LogError($"[LnD CLI] ERRO FATAL NO LOTE: {batchTask.Exception?.GetBaseException().Message}");
                        EditorApplication.Exit(1);
                    }
                    else
                    {
                        Debug.Log($"[LnD CLI] Geração em lote finalizada com sucesso! RunId: {reporter.RunId} ({reporter.RunElapsedMs}ms)");
                        EditorApplication.Exit(0);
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

        public static async Task RunBatchGenerationAsync(
            string folderPath,
            CancellationToken cancellationToken = default,
            BenchmarkReporter reporter = null)
        {
            var config = LnDConfig.instance;
            var activeReporter = reporter ?? new BenchmarkReporter(config, GetArgValue("-runId"));
            var generator = new UnitTestGenerator(config.GetCurrentService(), config, activeReporter);

            AssetDatabase.DisallowAutoRefresh();
            EditorApplication.LockReloadAssemblies();

            try
            {
                Debug.Log($"[LnD CLI] Iniciando benchmark lote | RunId: {activeReporter.RunId}");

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

                    if (IsTestScript(assetPath, script.name, config))
                        continue;

                    float progressPercentage = ((float)currentScriptIndex / totalScripts) * 100f;
                    int filledBars = (int)(progressPercentage / 5f);
                    string progressBar = new string('#', filledBars).PadRight(20, '-');

                    Debug.Log($"\n[LnD CLI] PROGRESSO: [{progressBar}] {progressPercentage:F1}% ({currentScriptIndex}/{totalScripts})");

                    var (unitMethods, behaviorMethods) = ScriptMethodAnalyzer.CategorizeMethods(scriptType);
                    usageMap.TryGetValue(guid, out var usages);

                    var allMethods = new List<string>();
                    allMethods.AddRange(behaviorMethods);
                    allMethods.AddRange(unitMethods);

                    foreach (var method in allMethods)
                    {
                        await GenerateGranularTestsAsync(generator, script, method, usages, cancellationToken);
                    }
                }
            }
            finally
            {
                EditorApplication.UnlockReloadAssemblies();
                AssetDatabase.AllowAutoRefresh();
                AssetDatabase.Refresh();
                Debug.Log($"[LnD CLI] Todos os testes gerados (RunId: {activeReporter.RunId}). Recompilando banco de assets...");
            }
        }

        private static bool IsTestScript(string assetPath, string scriptName, LnDConfig config)
        {
            string scriptAssemblyFile = CompilationPipeline.GetAssemblyNameFromScriptPath(assetPath);
            bool isPlayModeTest = config.PlayModeTestAssembly != null && scriptAssemblyFile == config.PlayModeTestAssembly.name + ".dll";
            bool isEditModeTest = config.EditorTestAssembly != null && scriptAssemblyFile == config.EditorTestAssembly.name + ".dll";

            if (isPlayModeTest || isEditModeTest)
            {
                Debug.Log($"[LnD CLI] Pulando {scriptName} - É um script de teste (Asmdef).");
                return true;
            }

            if (config.PlayModeTestAssembly != null)
            {
                string playModePath = AssetDatabase.GetAssetPath(config.PlayModeTestAssembly);
                if (!string.IsNullOrEmpty(playModePath) && assetPath.StartsWith(Path.GetDirectoryName(playModePath).Replace("\\", "/")))
                    return true;
            }

            if (config.EditorTestAssembly != null)
            {
                string editorPath = AssetDatabase.GetAssetPath(config.EditorTestAssembly);
                if (!string.IsNullOrEmpty(editorPath) && assetPath.StartsWith(Path.GetDirectoryName(editorPath).Replace("\\", "/")))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Lê Cenas e Prefabs como texto (YAML) para mapear quais GameObjects possuem quais Scripts.
        /// Alta performance (não carrega os assets na memória da Unity).
        /// </summary>
        private static Dictionary<string, ScriptUsageData> BuildYamlUsageMap(string[] targetScriptGuids)
        {
            var map = new Dictionary<string, ScriptUsageData>();
            var targetGuidSet = new HashSet<string>(targetScriptGuids);
            string[] assetGuids = AssetDatabase.FindAssets("t:Prefab t:Scene");

            foreach (var assetGuid in assetGuids)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(assetGuid);
                string assetName = Path.GetFileNameWithoutExtension(assetPath);
                bool isScene = assetPath.EndsWith(".unity");

                try
                {
                    var gameObjectNames = new Dictionary<string, string>();
                    var scriptUsagesInFile = new List<(string goRefId, string scriptGuid)>();

                    string currentFileId = null;
                    string currentBlockType = null;
                    string currentGoRefId = null;

                    foreach (var line in File.ReadLines(assetPath))
                    {
                        if (line.StartsWith("--- !u!"))
                        {
                            int idIndex = line.IndexOf('&');
                            if (idIndex != -1) currentFileId = line.Substring(idIndex + 1).Trim();

                            currentBlockType = null;
                            currentGoRefId = null;
                            continue;
                        }

                        if (currentBlockType == null && line.EndsWith(":") && !line.StartsWith(" "))
                        {
                            currentBlockType = line.TrimEnd(':');
                            continue;
                        }

                        if (currentBlockType == "GameObject")
                        {
                            if (line.StartsWith("  m_Name:"))
                            {
                                string goName = line.Substring(9).Trim();
                                if (currentFileId != null) gameObjectNames[currentFileId] = goName;
                            }
                        }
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
                                        if (targetGuidSet.Contains(scriptGuid) && currentGoRefId != null)
                                            scriptUsagesInFile.Add((currentGoRefId, scriptGuid));
                                    }
                                }
                            }
                        }
                    }

                    foreach (var usage in scriptUsagesInFile)
                    {
                        string scriptGuid = usage.scriptGuid;
                        string goRefId = usage.goRefId;

                        if (!map.ContainsKey(scriptGuid))
                            map[scriptGuid] = new ScriptUsageData();

                        string objName = gameObjectNames.TryGetValue(goRefId, out string foundName) ? foundName : $"ID_{goRefId}";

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

        private static string GetArgValue(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == name && i + 1 < args.Length)
                    return args[i + 1];
            }
            return null;
        }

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

                sb.AppendLine("File,Path,Type,ClassName,TestName,Status");

                foreach (var t in db.GetAllGeneratedTestData())
                {
                    if (t.GeneratedTestScript == null) continue;

                    string fileName = t.GeneratedTestScript.name;
                    string assetPath = AssetDatabase.GetAssetPath(t.GeneratedTestScript);
                    string testType = GetTestTypeLabel(t);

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

                        bool isTest = System.Attribute.IsDefined(method, typeof(NUnit.Framework.TestAttribute)) ||
                                      System.Attribute.IsDefined(method, typeof(UnityEngine.TestTools.UnityTestAttribute));
                        if (!isTest) continue;

                        string testName = method.Name;
                        var existingTest = t.IndividualTests?.Find(it => it.MethodName == testName);
                        string statusText = "PENDING";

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

                        sb.AppendLine($"{fileName},{assetPath},{testType},{className},{testName},{statusText}");
                    }
                }

                string directory = Path.GetDirectoryName(csvPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    Directory.CreateDirectory(directory);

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

        private static string GetTestTypeLabel(GeneratedTestData t)
        {
            if (t.IsEditMode)
                return "Unitary (EditMode)";

            if (t.relatedScene != null)
                return "Scene (PlayMode)";

            if (t.relatedPrefab != null)
                return "Prefab (PlayMode)";

            return "Unitary (PlayMode)";
        }

        public static void InstallBackendCLI()
        {
            Debug.Log("[LnD CLI] Iniciando rotina de instalação de backend via linha de comando...");
            LlamaCppHardwareBackend targetBackend;
            try
            {
                string backendArg = GetArgValue("-backend");

                if (string.IsNullOrEmpty(backendArg))
                {
                    LnDConfig.instance.UpdateBestBackend();
                    targetBackend = LnDConfig.instance.DetectedHardware;
                }
                else if (!Enum.TryParse(backendArg, true, out targetBackend))
                {
                    Debug.LogError(
                        $"[LnD CLI] ERRO: O valor '{backendArg}' não é um backend válido! Valores aceitos: CPU, CPU_AVX, CPU_AVX2, CPU_AVX512, Vulkan, CUDA11, CUDA12.");
                    if (Application.isBatchMode) EditorApplication.Exit(1);
                    return;
                }

                Debug.Log($"[LnD CLI] Backend selecionado via argumento: {targetBackend}");

                LnDConfig config = LnDConfig.instance;

                if (config.ActiveHardwareBackend == targetBackend)
                {
                    Debug.Log($"[LnD CLI] O backend '{targetBackend}' já está configurado e atualizado neste projeto. Nenhuma ação necessária.");
                    if (Application.isBatchMode) EditorApplication.Exit(0);
                    return;
                }

                Debug.Log($"[LnD CLI] Iniciando o download e bootstrap do backend '{targetBackend}'...");

                LlamaCppBackendDownloader downloader = new LlamaCppBackendDownloader();
                downloader.StartSession();

                Task downloadTask = Task.Run(async () =>
                {
                    await downloader.InstallBackendAsync(targetBackend);
                });

                downloadTask.Wait();

                if (downloader.Progress >= 1.0f)
                {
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
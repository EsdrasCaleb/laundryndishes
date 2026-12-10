using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LaundryNDishes.Core
{
    public class CodeCorrectionResult
    {
        public bool Success { get; set; }
        public string Code { get; set; }
        public int CorrectionsMade { get; set; }
        public string LastErrors { get; set; }
    }

    public class TestGenerationResult
    {
        public bool Success { get; set; }
        public string GeneratedCode { get; set; }
        public string FilePath { get; set; }
        public int Attempts { get; set; }
        public int Corrections { get; set; }
        public long ElapsedMs { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class UnitTestGenerator
    {
        public enum GeneratingStep
        {
            Idle,
            GettingIntention,
            GeneratingTestCases,
            GeneratingCode,
            EnhancingCode,
            CorrectingCode,
            SavingFile,
            UpdatingDatabase,
            Finished
        }

        public event Action<string> OnProgressLog;

        public GeneratingStep CurrentStep { get; private set; } = GeneratingStep.Idle;
        public string GeneratedTestCode { get; private set; }

        public TestEnhancer Enhancer { get; }

        private readonly ILLMService _llmService;
        private readonly LnDConfig _config;
        private readonly PromptBuilder _promptBuilder;
        private readonly SutContextAnalyzer _contextAnalyzer;
        private readonly TestCodePostProcessor _postProcessor;
        private readonly SceneContextExtractor _sceneContextExtractor;

        public UnitTestGenerator(ILLMService llmService, LnDConfig config)
        {
            _llmService = llmService;
            _config = config;
            _promptBuilder = new PromptBuilder();
            _contextAnalyzer = new SutContextAnalyzer();
            _postProcessor = new TestCodePostProcessor(_config, Log);
            _sceneContextExtractor = new SceneContextExtractor();
            Enhancer = new TestEnhancer(_llmService, _config, _promptBuilder, Log);
        }

        public UnitTestGenerator() { }

        private void Log(string message)
        {
            Debug.Log(message);
            OnProgressLog?.Invoke(message);
        }

        #region High-Level Pipelines

        /// <summary>
        /// Pipeline completo: Contexto Reduzido/Estendido -> Intenção -> Test Cases -> (Gerar -> Melhorar -> Validar/Corrigir -> Salvar).
        /// </summary>
        public async Task Generate(MonoScript targetScript, PromptContextData context, CancellationToken cancellationToken = default)
        {
            if (DoesTestExist(targetScript, context))
            {
                Log("Teste ja existe exclua ele para gerar um novo");
                return;
            }

            // 1. Prepara contexto reduzido + estendido logo no início (usado desde a intenção)
            PromptContextData workingContext = PrepareContext(targetScript, context);

            // 2. Intenção (se habilitado e ainda não preenchido)
            if (_config.EnableIntentionPrompt && string.IsNullOrEmpty(workingContext.Intention))
            {
                workingContext.Intention = await GetIntentionAsync(targetScript, workingContext, cancellationToken);
                context.Intention = workingContext.Intention;
            }

            // 3. Test cases (ou [null] se desabilitado / fallback)
            List<TestCaseData> testCases = await ResolveTestCasesAsync(targetScript, workingContext, cancellationToken);

            // 4. Para cada test case: Gerar -> Melhorar -> Validar/Corrigir -> Salvar
            foreach (TestCaseData testCase in testCases)
            {
                cancellationToken.ThrowIfCancellationRequested();

                PromptContextData caseContext = workingContext.Clone();
                caseContext.CurrentTestCase = testCase?.Clone();

                await RunTestPipelineAsync(targetScript, caseContext, saveAndRegister: true, cancellationToken);
            }

            CurrentStep = GeneratingStep.Finished;
        }

        /// <summary>
        /// Regenera um único teste a partir de intenção e/ou TestCase recebidos por parâmetro.
        /// </summary>
        public async Task<TestGenerationResult> RegenerateTestAsync(
            MonoScript targetScript,
            PromptContextData baseContext,
            string intention = null,
            TestCaseData testCase = null,
            bool saveAndRegister = true,
            CancellationToken cancellationToken = default)
        {
            PromptContextData workingContext = PrepareContext(targetScript, baseContext);

            if (intention != null) workingContext.Intention = intention;
            if (testCase != null) workingContext.CurrentTestCase = testCase.Clone();

            TestGenerationResult result = await RunTestPipelineAsync(targetScript, workingContext, saveAndRegister, cancellationToken);
            CurrentStep = GeneratingStep.Finished;
            return result;
        }

        #endregion

        #region Standalone Stages

        /// <summary>
        /// Retorna uma cópia do contexto com SUT reduzido e EnhancedContext resolvido (com cache interno).
        /// </summary>
        public PromptContextData PrepareContext(MonoScript targetScript, PromptContextData baseContext)
        {
            PromptContextData prepared = baseContext != null ? baseContext.Clone() : new PromptContextData();
            string fullClassSource = ReadFullClassSource(targetScript, prepared.SutClass);

            var (reducedSutClass, enhancedContext) = _contextAnalyzer.BuildContext(
                targetScript,
                fullClassSource,
                prepared.TargetMethod,
                _config.MaxDepthOfEnhancedContext
            );

            prepared.SutClass = reducedSutClass;
            prepared.EnhancedContext = enhancedContext;
            if (!prepared.IsPureCSharp)
            {
                if (string.IsNullOrEmpty(prepared.SceneSnapshot) && !string.IsNullOrEmpty(prepared.AssociatedScene))
                {
                    prepared.SceneSnapshot = _sceneContextExtractor.ExtractSceneSnapshot(
                        prepared.AssociatedScene,
                        prepared.AssociatedObject,
                        targetScript != null ? targetScript.name : null
                    );
                }

                if (string.IsNullOrEmpty(prepared.PrefabSnapshot) &&
                    (prepared.RelatedPrefab != null || !string.IsNullOrEmpty(prepared.AssociatedPrefab)))
                {
                    prepared.PrefabSnapshot = _sceneContextExtractor.ExtractPrefabSnapshot(
                        prepared.RelatedPrefab,
                        prepared.AssociatedPrefab,
                        prepared.AssociatedObject,
                        targetScript != null ? targetScript.name : null
                    );
                }
            }
            return prepared;
        }

        /// <summary>
        /// Etapa 1: gera ou atualiza a intenção do método já usando o contexto reduzido + estendido.
        /// </summary>
        public async Task<string> GetIntentionAsync(
            MonoScript targetScript,
            PromptContextData context,
            CancellationToken cancellationToken = default)
        {
            CurrentStep = GeneratingStep.GettingIntention;
            Log("1. Gerando intenção do método...");

            PromptContextData prepared = PrepareContext(targetScript, context);
            Prompt intentionPrompt = _promptBuilder.BuildIntentionPrompt(prepared);
            var request = new LLMRequestData(intentionPrompt, _config, _config.CorrectionTemperature);

            cancellationToken.ThrowIfCancellationRequested();
            var response = await _llmService.GetResponseAsync(request, _config.ShowAllLLmComm, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            if (!response.Success)
                throw new Exception("Falha ao obter a intenção: " + response.ErrorMessage);

            if (string.IsNullOrWhiteSpace(response.Content))
                throw new Exception("A LLM retornou 'content' vazio/null ao gerar a intenção (verifique max_tokens/reasoning).");

            Log($"Intenção recebida: {response.Content}");
            return response.Content;
        }

        /// <summary>
        /// Etapa 2: gera os test cases a partir do contexto reduzido + estendido (e intenção opcional).
        /// </summary>
        public async Task<List<TestCaseData>> GetTestCasesAsync(
            MonoScript targetScript,
            PromptContextData context,
            string intention = null,
            CancellationToken cancellationToken = default)
        {
            CurrentStep = GeneratingStep.GeneratingTestCases;
            Log("1.5. Gerando lista de test cases...");

            PromptContextData prepared = PrepareContext(targetScript, context);
            if (intention != null) prepared.Intention = intention;

            Prompt testCasesPrompt = _promptBuilder.BuildTestCasesPrompt(prepared);
            var request = new LLMRequestData(testCasesPrompt, _config);

            cancellationToken.ThrowIfCancellationRequested();
            var response = await _llmService.GetResponseAsync(request, _config.ShowAllLLmComm, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            if (!response.Success)
                throw new Exception("Falha ao obter test cases: " + response.ErrorMessage);

            if (string.IsNullOrWhiteSpace(response.Content))
                throw new Exception("A LLM retornou 'content' vazio/null (verifique se max_tokens foi totalmente consumido pelo reasoning).");

            string cleanJson = CodeParser.ExtractJson(response.Content);
            var parsed = JsonUtility.FromJson<TestCaseResponse>(cleanJson);
            if (parsed == null || parsed.testCases == null)
                throw new Exception($"Não foi possível parsear os test cases do JSON retornado:\n{cleanJson}");

            Log($"{parsed.testCases.Count} test cases gerados.");
            return parsed.testCases;
        }

        /// <summary>
        /// Etapa 3: gera apenas o código bruto do teste (sem compilar e sem corrigir).
        /// </summary>
        public async Task<string> GenerateRawCodeAsync(
            PromptContextData context,
            CancellationToken cancellationToken = default)
        {
            CurrentStep = GeneratingStep.GeneratingCode;
            Log("2. Gerando código inicial de teste...");

            Prompt testPrompt = _promptBuilder.BuildGeneratorPrompt(context);
            var request = new LLMRequestData(testPrompt, _config);

            cancellationToken.ThrowIfCancellationRequested();
            var response = await _llmService.GetResponseAsync(request, _config.ShowAllLLmComm, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            if (!response.Success)
                throw new Exception("Falha ao gerar o código: " + response.ErrorMessage);

            if (string.IsNullOrWhiteSpace(response.Content))
                throw new Exception("A LLM retornou 'content' vazio/null na geração de código (verifique max_tokens/reasoning).");

            string extractedCode = CodeParser.ExtractTestCode(response.Content);
            if (string.IsNullOrWhiteSpace(extractedCode))
                throw new Exception("Nenhum bloco de código C# foi extraído da resposta da LLM.");

            return extractedCode;
        }

        /// <summary>
        /// Etapa 5 (único ponto de validação e correção): valida uma vez por iteração e corrige até MaxCorrections.
        /// Só retorna Success = true se o código final compilar.
        /// </summary>
        public async Task<CodeCorrectionResult> ValidateAndCorrectCodeAsync(
            MonoScript targetScript,
            PromptContextData context,
            string initialCode,
            CancellationToken cancellationToken = default)
        {
            string folder = GetDestinationFolder(context.IsPureCSharp);
            PromptContextData workingContext = context.Clone();
            string currentCode = initialCode;
            string lastErrors = null;
            int correctionsMade = 0;
            bool needsValidation = true;

            for (int attempt = 0; attempt <= _config.MaxCorrections; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (needsValidation)
                {
                    var (isValid, validationErrors) = await _postProcessor.ValidateCodeAsync(
                        currentCode, targetScript, workingContext, folder, cancellationToken);

                    if (isValid)
                    {
                        Log(correctionsMade == 0
                            ? "Código validado com sucesso (sem necessidade de correção)!"
                            : $"Código corrigido e validado com sucesso após {correctionsMade} correção(ões)!");

                        return new CodeCorrectionResult
                        {
                            Success = true,
                            Code = currentCode,
                            CorrectionsMade = correctionsMade
                        };
                    }

                    lastErrors = validationErrors;
                    needsValidation = false;
                }

                if (attempt == _config.MaxCorrections) // more tham max not corrected break
                    break;

                CurrentStep = GeneratingStep.CorrectingCode;
                correctionsMade++;
                Log($"4.{correctionsMade}. Corrigindo código de teste ({correctionsMade}/{_config.MaxCorrections})...");

                workingContext.Code = currentCode;
                workingContext.Errors = lastErrors;

                Prompt correctionPrompt = _promptBuilder.BuildCorrectionPrompt(workingContext);
                var request = new LLMRequestData(correctionPrompt, _config, _config.CorrectionTemperature);

                var response = await _llmService.GetResponseAsync(request, _config.ShowAllLLmComm, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                if (!response.Success)
                {
                    Log($"AVISO: Falha na requisição de correção: {response.ErrorMessage}");
                    continue;
                }

                string extractedCode = CodeParser.ExtractTestCode(response.Content);
                if (string.IsNullOrWhiteSpace(extractedCode))
                {
                    Log("AVISO: Nenhum bloco C# extraído na correção (verifique max_tokens/reasoning). Mantendo código anterior...");
                    continue;
                }

                currentCode = extractedCode;
                needsValidation = true;
            }

            return new CodeCorrectionResult
            {
                Success = false,
                Code = currentCode,
                CorrectionsMade = correctionsMade,
                LastErrors = lastErrors
            };
        }

        #endregion

        #region Internal Loop & Persistence

        private async Task<TestGenerationResult> RunTestPipelineAsync(
            MonoScript targetScript,
            PromptContextData targetContext,
            bool saveAndRegister,
            CancellationToken cancellationToken)
        {
            TestCaseData testCase = targetContext.CurrentTestCase;
            string label = testCase != null && testCase.HasContent ? testCase.GetDisplayTitle() : targetContext.TargetMethod;
            string reportMethodName = testCase != null && !string.IsNullOrWhiteSpace(testCase.id)
                ? $"{targetContext.TargetMethod}_{testCase.id}"
                : targetContext.TargetMethod;
            string testTypeName = targetContext.IsPureCSharp ? "Editor" : "PlayMode";
            string destinationFolder = GetDestinationFolder(targetContext.IsPureCSharp);

            Log($"--- Gerando teste para {label} ---");

            var stopwatch = Stopwatch.StartNew();
            int attempts = 0;
            int totalCorrections = 0;
            string lastErrorMessage = null;

            for (int i = 0; i < _config.MaxAttempts; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                attempts = i;

                try
                {
                    // 1. Geração pura
                    string candidateCode = await GenerateRawCodeAsync(targetContext, cancellationToken);

                    // 2. Melhoria (direto no TestEnhancer, sem corrigir lá dentro)
                    if (_config.MaxLoopOfTestEnhancement > 0)
                    {
                        CurrentStep = GeneratingStep.EnhancingCode;
                        candidateCode = await Enhancer.EnhanceAsync(targetContext, candidateCode, cancellationToken);
                    }

                    // 3. Validação e Correção (único ponto de compilação e correção)
                    CodeCorrectionResult correction = await ValidateAndCorrectCodeAsync(
                        targetScript, targetContext, candidateCode, cancellationToken);

                    totalCorrections += correction.CorrectionsMade;

                    if (!correction.Success)
                    {
                        lastErrorMessage = $"Código não compilou após {correction.CorrectionsMade} correção(ões).";
                        Log($"Tentativa {i + 1}/{_config.MaxAttempts} falhou para {label}: {lastErrorMessage}");
                        continue;
                    }

                    string finalCode = correction.Code;
                    string finalPath = null;

                    if (saveAndRegister)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        CurrentStep = GeneratingStep.SavingFile;

                        finalPath = SaveFinalTestFile(correction.Code, targetScript, targetContext, destinationFolder, out finalCode);
                        GeneratedTestCode = finalCode;

                        cancellationToken.ThrowIfCancellationRequested();
                        UpdateTestDatabase(targetScript, targetContext, GeneratedTestCode, finalPath);
                    }
                    else
                    {
                        GeneratedTestCode = finalCode;
                    }

                    stopwatch.Stop();

                    if (saveAndRegister)
                    {
                        AppendCsvReport(targetScript.name, reportMethodName, testTypeName, finalPath, totalCorrections, attempts, stopwatch.ElapsedMilliseconds, "SUCESS");
                    }

                    return new TestGenerationResult
                    {
                        Success = true,
                        GeneratedCode = finalCode,
                        FilePath = finalPath,
                        Attempts = attempts,
                        Corrections = totalCorrections,
                        ElapsedMs = stopwatch.ElapsedMilliseconds
                    };
                }
                catch (Exception ex)
                {
                    if (ex is OperationCanceledException || cancellationToken.IsCancellationRequested)
                        throw;

                    lastErrorMessage = ex.Message;
                    Log($"Erro na geração de {label} (tentativa {i + 1}/{_config.MaxAttempts}): {ex.Message}");
                }
            }

            stopwatch.Stop();
            Log($"Nao gerou {label} com todas as {_config.MaxAttempts} tentativas");

            if (saveAndRegister)
            {
                UpdateTestDatabase(targetScript, targetContext, null, null);
                AppendCsvReport(targetScript.name, reportMethodName, testTypeName, "-", totalCorrections, attempts, stopwatch.ElapsedMilliseconds, "FAILURE");
            }

            return new TestGenerationResult
            {
                Success = false,
                Attempts = attempts,
                Corrections = totalCorrections,
                ElapsedMs = stopwatch.ElapsedMilliseconds,
                ErrorMessage = lastErrorMessage
            };
        }

        private async Task<List<TestCaseData>> ResolveTestCasesAsync(
            MonoScript targetScript,
            PromptContextData context,
            CancellationToken cancellationToken)
        {
            if (!_config.EnableTestCase)
                return new List<TestCaseData> { null };

            try
            {
                List<TestCaseData> cases = await GetTestCasesAsync(targetScript, context, null, cancellationToken);
                if (cases == null || cases.Count == 0)
                {
                    Log("Nenhum test case retornado; seguindo com geração padrão (sem test case específico).");
                    return new List<TestCaseData> { null };
                }

                return cases;
            }
            catch (Exception ex)
            {
                if (ex is OperationCanceledException || cancellationToken.IsCancellationRequested)
                    throw;

                Log($"Falha ao gerar test cases ({ex.Message}). Fazendo fallback para geração padrão.");
                return new List<TestCaseData> { null };
            }
        }

        private string ReadFullClassSource(MonoScript targetScript, string fallbackSource)
        {
            string scriptPath = targetScript != null ? AssetDatabase.GetAssetPath(targetScript) : null;
            if (!string.IsNullOrEmpty(scriptPath) && File.Exists(scriptPath))
                return File.ReadAllText(scriptPath, Encoding.UTF8);

            if (targetScript != null && !string.IsNullOrEmpty(targetScript.text))
                return targetScript.text;

            return fallbackSource;
        }

        private string GetDestinationFolder(bool isPureCSharp)
        {
            return isPureCSharp
                ? _config.EditorTestScriptsFolder
                : _config.PlayTestDestinationFolder;
        }

        private void AppendCsvReport(string className, string methodName, string testType, string filePath, int corrections, int attempts, long elapsedMs, string status)
        {
            if (string.IsNullOrEmpty(_config.CsvReportPath)) return;

            string csvLine = $"{className},{methodName},{testType},{filePath},{corrections},{attempts},{elapsedMs},{status}\n";
            File.AppendAllText(_config.CsvReportPath, csvLine);
        }

        private bool DoesTestExist(MonoScript targetScript, PromptContextData context)
        {
            var db = TestDatabase.Instance;
            if (db == null) return false;

            return db.HasTest(targetScript, context, matchAnyTestCaseWhenNull: true);
        }

        private void UpdateTestDatabase(MonoScript targetScript, PromptContextData context, string generatedCode, string finalPath)
        {
            CurrentStep = GeneratingStep.UpdatingDatabase;
            Log("5. Atualizando o banco de dados...");

            var db = TestDatabase.Instance;
            if (db == null) return;

            if (string.IsNullOrEmpty(generatedCode) || string.IsNullOrEmpty(finalPath))
            {
                Log("AVISO: Geração falhou. Banco não será atualizado com o script.");
                return;
            }

            var testEntry = db.AddGeneratedTestData(targetScript, context, null);
            if (testEntry == null) return;

            testEntry.IsEditMode = context.IsPureCSharp;
            testEntry.GeneratedTestFilePath = finalPath;

            Log($"Atualizando entrada no banco para o arquivo '{finalPath}'.");
            EditorApplication.delayCall += () =>
            {
                if (db != null)
                {
                    EditorUtility.SetDirty(db);
                    AssetDatabase.SaveAssets();
                }
            };
        }

        private string SaveFinalTestFile(
            string rawCode,
            MonoScript targetScript,
            PromptContextData context,
            string destinationFolder,
            out string updatedCode)
        {
            if (string.IsNullOrEmpty(destinationFolder))
                throw new Exception("ERRO: A pasta de destino não foi configurada nos Project Settings!");

            if (!Directory.Exists(destinationFolder))
                Directory.CreateDirectory(destinationFolder);

            string sanitizedScriptName = SanitizeFileName(targetScript.name);
            string sanitizedMethod = SanitizeFileName(context.TargetMethod.Split('(')[0].Trim());
            string tcSuffix = context.CurrentTestCase != null && !string.IsNullOrWhiteSpace(context.CurrentTestCase.id)
                ? $"_{SanitizeFileName(context.CurrentTestCase.id)}"
                : "";
            string baseFileName = $"{sanitizedScriptName}_{sanitizedMethod}{tcSuffix}_Test".Replace(" ", "");
            string desiredPath = Path.Combine(destinationFolder, $"{baseFileName}.cs").Replace("\\", "/");

            string uniquePath = AssetDatabase.GenerateUniqueAssetPath(desiredPath);
            string finalClassName = Path.GetFileNameWithoutExtension(uniquePath).Replace(" ", "");
            uniquePath = Path.Combine(destinationFolder, $"{finalClassName}.cs").Replace("\\", "/");

            int counter = 1;
            string baseClassName = finalClassName;
            while (File.Exists(uniquePath))
            {
                finalClassName = $"{baseClassName}_{counter++}";
                uniquePath = Path.Combine(destinationFolder, $"{finalClassName}.cs").Replace("\\", "/");
            }

            updatedCode = _postProcessor.PrepareFinalCode(rawCode, finalClassName, context.IsPureCSharp);
            File.WriteAllText(uniquePath, updatedCode, Encoding.UTF8);

            //AssetDatabase.ImportAsset(uniquePath, ImportAssetOptions.ForceUpdate);

            Log($"Arquivo de teste final isolado e salvo em: {uniquePath}");
            return uniquePath;
        }

        private static string SanitizeFileName(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;

            string result = value.Replace(" ", "");
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                result = result.Replace(c, '_');
            }
            return result;
        }

        #endregion
    }
}

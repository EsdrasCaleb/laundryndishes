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
            Idle, GettingIntention, GeneratingTestCases, GeneratingCode,
            EnhancingCode, CorrectingCode, SavingFile, UpdatingDatabase, Finished
        }

        public event Action<string> OnProgressLog;

        public GeneratingStep CurrentStep { get; private set; } = GeneratingStep.Idle;
        public string GeneratedTestCode { get; private set; }
        public TestEnhancer Enhancer { get; }
        public BenchmarkReporter Reporter { get; }

        private readonly ILLMService _llmService;
        private readonly LnDConfig _config;
        private readonly PromptBuilder _promptBuilder;
        private readonly SutContextAnalyzer _contextAnalyzer;
        private readonly TestCodePostProcessor _postProcessor;
        private readonly SceneContextExtractor _sceneContextExtractor;

        public UnitTestGenerator(ILLMService llmService, LnDConfig config, BenchmarkReporter reporter = null)
        {
            _llmService = llmService;
            _config = config;
            Reporter = reporter;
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
        
        public async Task Generate(MonoScript targetScript, PromptContextData context, CancellationToken cancellationToken = default)
        {
            if (DoesTestExist(targetScript, context))
            {
                Log("Teste ja existe exclua ele para gerar um novo");
                return;
            }

            PromptContextData workingContext = PrepareContext(targetScript, context);

            if (_config.EnableIntentionPrompt && string.IsNullOrEmpty(workingContext.Intention))
            {
                workingContext.Intention = await GetIntentionAsync(targetScript, workingContext, cancellationToken);
                context.Intention = workingContext.Intention;
            }

            List<TestCaseData> testCases = await ResolveTestCasesAsync(targetScript, workingContext, cancellationToken);

            foreach (TestCaseData testCase in testCases)
            {
                cancellationToken.ThrowIfCancellationRequested();
                PromptContextData caseContext = workingContext.Clone();
                caseContext.CurrentTestCase = testCase?.Clone();
                await RunTestPipelineAsync(targetScript, caseContext, cancellationToken);
            }

            CurrentStep = GeneratingStep.Finished;
        }

        public async Task<TestGenerationResult> RegenerateTestAsync(
            MonoScript targetScript,
            PromptContextData baseContext,
            string intention = null,
            TestCaseData testCase = null,
            CancellationToken cancellationToken = default)
        {
            PromptContextData workingContext = PrepareContext(targetScript, baseContext);
            if (intention != null) workingContext.Intention = intention;
            if (testCase != null) workingContext.CurrentTestCase = testCase.Clone();

            TestGenerationResult result = await RunTestPipelineAsync(targetScript, workingContext, cancellationToken);
            CurrentStep = GeneratingStep.Finished;
            return result;
        }

        #endregion

        #region Standalone Stages

        public PromptContextData PrepareContext(MonoScript targetScript, PromptContextData baseContext)
        {
            PromptContextData prepared = baseContext?.Clone() ?? new PromptContextData();
            string fullClassSource = ReadFullClassSource(targetScript, prepared.SutClass);
            string sutName = targetScript != null ? targetScript.name : prepared.SutClassName;

            if (string.IsNullOrEmpty(prepared.SutClassName))
                prepared.SutClassName = sutName;

            (prepared.SutClass, prepared.EnhancedContext) = _contextAnalyzer.BuildContext(
                targetScript, fullClassSource, prepared.TargetMethod, _config.MaxDepthOfEnhancedContext);

            if (!prepared.IsPureCSharp)
            {
                if (string.IsNullOrEmpty(prepared.SceneSnapshot) && !string.IsNullOrEmpty(prepared.AssociatedScene))
                    prepared.SceneSnapshot = _sceneContextExtractor.ExtractSceneSnapshot(prepared.AssociatedScene, prepared.AssociatedObject, sutName);

                if (string.IsNullOrEmpty(prepared.PrefabSnapshot) && (prepared.RelatedPrefab != null || !string.IsNullOrEmpty(prepared.AssociatedPrefab)))
                    prepared.PrefabSnapshot = _sceneContextExtractor.ExtractPrefabSnapshot(prepared.RelatedPrefab, prepared.AssociatedPrefab, prepared.AssociatedObject, sutName);
            }

            return prepared;
        }

        public async Task<string> GetIntentionAsync(MonoScript targetScript, PromptContextData context, CancellationToken cancellationToken = default)
        {
            CurrentStep = GeneratingStep.GettingIntention;
            Log("1. Gerando intenção do método...");

            PromptContextData prepared = PrepareContext(targetScript, context);
            string content = await SendPromptAsync("Intention", _promptBuilder.BuildIntentionPrompt(prepared), prepared, cancellationToken, _config.CorrectionTemperature);

            Log($"Intenção recebida: {content}");
            return content;
        }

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

            string content = await SendPromptAsync("TestScenarios", _promptBuilder.BuildTestCasesPrompt(prepared), prepared, cancellationToken);
            string cleanJson = CodeParser.ExtractJson(content);
            var parsed = JsonUtility.FromJson<TestCaseResponse>(cleanJson);

            if (parsed?.testCases == null)
                throw new Exception($"Não foi possível parsear os test cases do JSON retornado:\n{cleanJson}");

            Log($"{parsed.testCases.Count} test cases gerados.");
            return parsed.testCases;
        }

        public async Task<string> GenerateRawCodeAsync(PromptContextData context, CancellationToken cancellationToken = default)
        {
            CurrentStep = GeneratingStep.GeneratingCode;
            Log("2. Gerando código inicial de teste...");

            string content = await SendPromptAsync("Generation", _promptBuilder.BuildGeneratorPrompt(context), context, cancellationToken);
            string extractedCode = CodeParser.ExtractTestCode(content);

            if (string.IsNullOrWhiteSpace(extractedCode))
                throw new Exception("Nenhum bloco de código C# foi extraído da resposta da LLM.");

            return extractedCode;
        }

        public async Task<CodeCorrectionResult> ValidateAndCorrectCodeAsync(
            MonoScript targetScript,
            PromptContextData context,
            string initialCode,
            CancellationToken cancellationToken = default)
        {
            string folder = GetDestinationFolder(context.IsPureCSharp);
            PromptContextData workingContext = context.Clone();
            if (string.IsNullOrEmpty(workingContext.SutClassName) && targetScript != null)
                workingContext.SutClassName = targetScript.name;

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

                        return new CodeCorrectionResult { Success = true, Code = currentCode, CorrectionsMade = correctionsMade };
                    }

                    lastErrors = validationErrors;
                    needsValidation = false;
                }

                if (attempt == _config.MaxCorrections) break;

                CurrentStep = GeneratingStep.CorrectingCode;
                correctionsMade++;
                Log($"4.{correctionsMade}. Corrigindo código de teste ({correctionsMade}/{_config.MaxCorrections})...");

                workingContext.Code = currentCode;
                workingContext.Errors = lastErrors;

                var response = await ExecuteLLMCallAsync(
                    "Correction",
                    _promptBuilder.BuildCorrectionPrompt(workingContext),
                    workingContext,
                    cancellationToken,
                    _config.CorrectionTemperature);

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

            return new CodeCorrectionResult { Success = false, Code = currentCode, CorrectionsMade = correctionsMade, LastErrors = lastErrors };
        }

        #endregion

        #region Internal Loop & Persistence

        private async Task<LLMResponse> ExecuteLLMCallAsync(
            string step,
            Prompt prompt,
            PromptContextData context,
            CancellationToken cancellationToken,
            float? temperatureOverride = null)
        {
            var request = new LLMRequestData(prompt, _config, temperatureOverride);
            var callWatch = Stopwatch.StartNew();

            cancellationToken.ThrowIfCancellationRequested();
            var response = await _llmService.GetResponseAsync(request, _config.ShowAllLLmComm, cancellationToken);
            callWatch.Stop();

            if (response != null)
            {
                _config?.AddTokenUsage(response.PromptTokens, response.CompletionTokens);
                _config?.Save();
            }

            Reporter?.RecordPrompt(step, context, request, response, callWatch.ElapsedMilliseconds);
            cancellationToken.ThrowIfCancellationRequested();

            return response;
        }

        private async Task<string> SendPromptAsync(
            string step,
            Prompt prompt,
            PromptContextData context,
            CancellationToken cancellationToken,
            float? temperatureOverride = null)
        {
            var response = await ExecuteLLMCallAsync(step, prompt, context, cancellationToken, temperatureOverride);

            if (!response.Success)
                throw new Exception($"Falha na etapa '{step}': {response.ErrorMessage}");

            if (string.IsNullOrWhiteSpace(response.Content))
                throw new Exception($"A LLM retornou 'content' vazio/null na etapa '{step}' (verifique max_tokens/reasoning).");

            return response.Content;
        }
        
        private async Task<TestGenerationResult> RunTestPipelineAsync(
            MonoScript targetScript,
            PromptContextData targetContext,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(targetContext.SutClassName) && targetScript != null)
                targetContext.SutClassName = targetScript.name;

            TestCaseData testCase = targetContext.CurrentTestCase;
            string label = testCase != null && testCase.HasContent ? testCase.GetDisplayTitle() : targetContext.TargetMethod;
            string destinationFolder = GetDestinationFolder(targetContext.IsPureCSharp);

            Log($"--- Gerando teste para {label} ---");

            Reporter?.BeginTestScope();
            var stopwatch = Stopwatch.StartNew();
            int attempts = 0, totalCorrections = 0;
            string lastErrorMessage = null;

            int maxAttempts = Math.Max(1, _config.MaxAttempts);

            for (int i = 0; i < maxAttempts; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                attempts = i;
                Reporter?.BeginAttempt();

                try
                {
                    string candidateCode = await GenerateRawCodeAsync(targetContext, cancellationToken);

                    if (_config.MaxLoopOfTestEnhancement > 0)
                    {
                        CurrentStep = GeneratingStep.EnhancingCode;
                        candidateCode = await Enhancer.EnhanceAsync(targetContext, candidateCode, cancellationToken);
                    }

                    CodeCorrectionResult correction = await ValidateAndCorrectCodeAsync(targetScript, targetContext, candidateCode, cancellationToken);
                    totalCorrections += correction.CorrectionsMade;

                    if (!correction.Success)
                    {
                        Reporter?.FlushAttempt(succeeded: false);
                        lastErrorMessage = $"Código não compilou após {correction.CorrectionsMade} correção(ões).";
                        Log($"Tentativa {i + 1}/{_config.MaxAttempts} falhou para {label}: {lastErrorMessage}");
                        continue;
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    CurrentStep = GeneratingStep.SavingFile;
                    string finalPath = SaveFinalTestFile(correction.Code, targetScript, targetContext, destinationFolder, out string finalCode);
                    cancellationToken.ThrowIfCancellationRequested();
                    UpdateTestDatabase(targetScript, targetContext, finalCode, finalPath);

                    GeneratedTestCode = finalCode;
                    stopwatch.Stop();

                    var successResult = new TestGenerationResult
                    {
                        Success = true,
                        GeneratedCode = finalCode,
                        FilePath = finalPath,
                        Attempts = attempts,
                        Corrections = totalCorrections,
                        ElapsedMs = stopwatch.ElapsedMilliseconds
                    };

                    Reporter?.FlushAttempt(succeeded: true);
                    Reporter?.RecordCsvRow(targetContext, successResult);
                    TelemetryQueue.EnqueueGeneration(
                        targetContext,
                        status: "SUCCESS",
                        correctionsCount: totalCorrections,
                        improvementsCount: Enhancer?.LastEnhancementsApplied ?? 0,
                        testId: finalPath
                    );

                    return successResult;
                }
                catch (Exception ex) when (!(ex is OperationCanceledException) && !cancellationToken.IsCancellationRequested)
                {
                    Reporter?.FlushAttempt(succeeded: false);
                    lastErrorMessage = ex.Message;
                    Log($"Erro na geração de {label} (tentativa {i + 1}/{_config.MaxAttempts}): {ex.Message}");
                }
            }

            stopwatch.Stop();
            Log($"Nao gerou {label} com todas as {_config.MaxAttempts} tentativas");

            var failureResult = new TestGenerationResult
            {
                Success = false,
                Attempts = attempts,
                Corrections = totalCorrections,
                ElapsedMs = stopwatch.ElapsedMilliseconds,
                ErrorMessage = lastErrorMessage
            };

            UpdateTestDatabase(targetScript, targetContext, null, null);
            Reporter?.RecordCsvRow(targetContext, failureResult);
            TelemetryQueue.EnqueueGeneration(
                targetContext,
                status: "FAILURE",
                correctionsCount: totalCorrections,
                improvementsCount: Enhancer?.LastEnhancementsApplied ?? 0,
                testId: string.Empty,
                details: lastErrorMessage
            );
            Reporter?.RecordCsvRow(targetContext, failureResult);

            return failureResult;
        }

        private async Task<List<TestCaseData>> ResolveTestCasesAsync(MonoScript targetScript, PromptContextData context, CancellationToken cancellationToken)
        {
            if (!_config.EnableTestCase) return new List<TestCaseData> { null };

            try
            {
                List<TestCaseData> cases = await GetTestCasesAsync(targetScript, context, null, cancellationToken);
                if (cases != null && cases.Count > 0) return cases;

                Log("Nenhum test case retornado; seguindo com geração padrão (sem test case específico).");
            }
            catch (Exception ex) when (!(ex is OperationCanceledException) && !cancellationToken.IsCancellationRequested)
            {
                Log($"Falha ao gerar test cases ({ex.Message}). Fazendo fallback para geração padrão.");
            }

            return new List<TestCaseData> { null };
        }

        private string ReadFullClassSource(MonoScript targetScript, string fallbackSource)
        {
            string scriptPath = targetScript != null ? AssetDatabase.GetAssetPath(targetScript) : null;
            if (!string.IsNullOrEmpty(scriptPath) && File.Exists(scriptPath))
                return File.ReadAllText(scriptPath, Encoding.UTF8);

            return !string.IsNullOrEmpty(targetScript?.text) ? targetScript.text : fallbackSource;
        }

        private string GetDestinationFolder(bool isPureCSharp) =>
            isPureCSharp ? _config.EditorTestScriptsFolder : _config.PlayTestDestinationFolder;

        private bool DoesTestExist(MonoScript targetScript, PromptContextData context) =>
            TestDatabase.Instance != null && TestDatabase.Instance.HasTest(targetScript, context, matchAnyTestCaseWhenNull: true);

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
            testEntry.PendingAutoRun = _config.TestAfterGeneration && Reporter == null;

            Log($"Atualizando entrada no banco para o arquivo '{finalPath}'.");
            EditorApplication.delayCall += () =>
            {
                if (db == null) return;
                EditorUtility.SetDirty(db);
                AssetDatabase.SaveAssets();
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

            Directory.CreateDirectory(destinationFolder);

            string tcSuffix = !string.IsNullOrWhiteSpace(context.CurrentTestCase?.id)
                ? $"_{SanitizeFileName(context.CurrentTestCase.id)}"
                : string.Empty;
            string baseFileName = $"{SanitizeFileName(targetScript.name)}_{SanitizeFileName(context.TargetMethod.Split('(')[0])}{tcSuffix}_Test";
            string finalClassName = baseFileName;
            string uniquePath = Path.Combine(destinationFolder, $"{finalClassName}.cs").Replace("\\", "/");

            for (int counter = 1; File.Exists(uniquePath); counter++)
            {
                finalClassName = $"{baseFileName}_{counter}";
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
                result = result.Replace(c, '_');
            return result;
        }

        #endregion
    }
}
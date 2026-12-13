using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using LaundryNDishes.Core;
using UnityEngine;

namespace LaundryNDishes.Telemetry
{
    public class BenchmarkReporter
    {
        private const string CsvHeader =
            "RunId,TimestampUtc,ClassName,MethodName,TestCaseId,TestType,Model,FilePath,Corrections,Attempts,ElapsedMs,Status,Tokens,TotalTime";

        private readonly LnDConfig _config;
        private readonly string _reportFolder;
        private readonly string _csvFilePath;
        private readonly string _successfulPromptsFolder;
        private readonly string _failedPromptsFolder;
        private readonly Stopwatch _runStopwatch;
        private readonly object _fileLock = new object();

        private readonly List<PromptDatasetRecord> _attemptBuffer = new List<PromptDatasetRecord>();
        private bool _inAttemptScope;

        public string RunId { get; }
        public int CurrentTestPromptTokens { get; private set; }
        public int CurrentTestCompletionTokens { get; private set; }
        public int CurrentTestTokens => CurrentTestPromptTokens + CurrentTestCompletionTokens;
        public long RunElapsedMs => _runStopwatch.ElapsedMilliseconds;
        public bool IsFileReportingEnabled => !string.IsNullOrWhiteSpace(_reportFolder);

        public BenchmarkReporter(LnDConfig config, string reportFolder = null, string runId = null)
        {
            _config = config;
            _reportFolder = reportFolder;
            RunId = string.IsNullOrWhiteSpace(runId)
                ? DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 6)
                : runId;
            _runStopwatch = Stopwatch.StartNew();

            if (IsFileReportingEnabled)
            {
                Directory.CreateDirectory(_reportFolder);
                _csvFilePath = Path.Combine(_reportFolder, "report.csv");
                _successfulPromptsFolder = Path.Combine(_reportFolder, "SuccessfulPrompts");
                _failedPromptsFolder = Path.Combine(_reportFolder, "FailedPrompts");
                Directory.CreateDirectory(_successfulPromptsFolder);
                Directory.CreateDirectory(_failedPromptsFolder);
            }
        }

        public void BeginTestScope()
        {
            CurrentTestPromptTokens = 0;
            CurrentTestCompletionTokens = 0;
            _attemptBuffer.Clear();
            _inAttemptScope = false;
        }

        public void BeginAttempt()
        {
            if (_attemptBuffer.Count > 0)
                FlushAttempt(succeeded: false);

            _inAttemptScope = true;
        }

        public void FlushAttempt(bool succeeded)
        {
            _inAttemptScope = false;
            if (!IsFileReportingEnabled || _attemptBuffer.Count == 0)
            {
                _attemptBuffer.Clear();
                return;
            }

            string targetFolder = succeeded ? _successfulPromptsFolder : _failedPromptsFolder;
            string targetFile = Path.Combine(targetFolder, $"prompts_{RunId}.jsonl");
            string outcomeLabel = succeeded ? "SUCCESS" : "FAILURE";

            foreach (var record in _attemptBuffer)
            {
                record.finalOutcome = outcomeLabel;
                AppendLineSafe(targetFile, JsonUtility.ToJson(record, prettyPrint: false), headerIfNew: null);
            }

            _attemptBuffer.Clear();
            _config?.Save();
        }

        public string ResolveTestType(PromptContextData context)
        {
            if (context == null || context.IsPureCSharp) return "editor";
            if (!string.IsNullOrEmpty(context.AssociatedPrefab)) return "player(prefab)";
            if (!string.IsNullOrEmpty(context.AssociatedScene)) return "player(scene)";
            return "player";
        }

        public void RecordPrompt(
            string step,
            PromptContextData context,
            LLMRequestData request,
            LLMResponse response,
            long durationMs)
        {
            int promptTokens = response != null ? response.PromptTokens : 0;
            int completionTokens = response != null ? response.CompletionTokens : 0;
            int totalTokens = response != null && response.TotalTokens > 0
                ? response.TotalTokens
                : promptTokens + completionTokens;

            CurrentTestPromptTokens += promptTokens;
            CurrentTestCompletionTokens += completionTokens;

            if (!IsFileReportingEnabled)
                return;

            var messages = new List<PromptMessageRecord>();
            if (request?.GeneratedPrompt?.Messages != null)
            {
                foreach (var msg in request.GeneratedPrompt.Messages)
                    messages.Add(new PromptMessageRecord { role = msg.role, content = msg.content });
            }

            if (response != null && !string.IsNullOrEmpty(response.Content))
                messages.Add(new PromptMessageRecord { role = "assistant", content = response.Content });

            var entry = new PromptDatasetRecord
            {
                runId = RunId,
                timestampUtc = DateTime.UtcNow.ToString("o"),
                step = step,
                className = context?.SutClassName ?? string.Empty,
                methodName = context?.TargetMethod ?? string.Empty,
                testCaseId = context?.CurrentTestCase?.id ?? string.Empty,
                testCaseTitle = context?.CurrentTestCase?.title ?? string.Empty,
                testType = ResolveTestType(context),
                model = request?.LlmModel ?? _config?.LlmModel ?? string.Empty,
                temperature = request != null ? request.Temperature : 0f,
                success = response != null && response.Success,
                errorMessage = response?.ErrorMessage ?? string.Empty,
                promptTokens = promptTokens,
                completionTokens = completionTokens,
                totalTokens = totalTokens,
                durationMs = durationMs,
                contextRef = new PromptContextReferenceRecord
                {
                    targetMethod = context?.TargetMethod ?? string.Empty,
                    intention = context?.Intention ?? string.Empty,
                    isPureCSharp = context != null && context.IsPureCSharp,
                    isUnityLifecycle = context != null && context.IsUnityLifecycle,
                    useInputManager = context != null && context.UseInputManager,
                    associatedScene = context?.AssociatedScene ?? string.Empty,
                    associatedPrefab = context?.AssociatedPrefab ?? string.Empty,
                    associatedObject = context?.AssociatedObject ?? string.Empty,
                    hasEnhancedContext = context?.EnhancedContext != null && context.EnhancedContext.Length > 0,
                    hasSceneSnapshot = !string.IsNullOrEmpty(context?.SceneSnapshot),
                    hasPrefabSnapshot = !string.IsNullOrEmpty(context?.PrefabSnapshot)
                },
                reasoning = response?.ReasoningContent ?? string.Empty,
                messages = messages
            };

            if (_inAttemptScope)
            {
                _attemptBuffer.Add(entry);
            }
            else
            {
                // Etapas fora do loop de tentativa (ex.: Intention, TestScenarios)
                bool stepSucceeded = response != null && response.Success && !string.IsNullOrWhiteSpace(response.Content);
                entry.finalOutcome = stepSucceeded ? "SUCCESS" : "FAILURE";
                string targetFolder = stepSucceeded ? _successfulPromptsFolder : _failedPromptsFolder;
                string targetFile = Path.Combine(targetFolder, $"prompts_{RunId}.jsonl");
                AppendLineSafe(targetFile, JsonUtility.ToJson(entry, prettyPrint: false), headerIfNew: null);
                _config?.Save();
            }
        }

        public void RecordCsvRow(
            PromptContextData context,
            TestGenerationResult result,
            long? totalTimeMsOverride = null,
            int? tokensOverride = null)
        {
            if (!IsFileReportingEnabled)
                return;

            string status = (result != null && result.Success) ? "SUCCESS" : "FAILURE";
            string filePath = string.IsNullOrEmpty(result?.FilePath) ? "-" : result.FilePath;

            string[] columns =
            {
                RunId,
                DateTime.UtcNow.ToString("o"),
                context?.SutClassName ?? string.Empty,
                context?.TargetMethod ?? string.Empty,
                context?.CurrentTestCase?.id ?? string.Empty,
                ResolveTestType(context),
                _config?.LlmModel ?? string.Empty,
                filePath,
                (result?.Corrections ?? 0).ToString(),
                (result?.Attempts ?? 0).ToString(),
                (result?.ElapsedMs ?? 0).ToString(),
                status,
                (tokensOverride ?? CurrentTestTokens).ToString(),
                (totalTimeMsOverride ?? _runStopwatch.ElapsedMilliseconds).ToString()
            };

            var sb = new StringBuilder();
            for (int i = 0; i < columns.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(EscapeCsv(columns[i]));
            }

            AppendLineSafe(_csvFilePath, sb.ToString(), headerIfNew: CsvHeader);
        }

        private void AppendLineSafe(string filePath, string line, string headerIfNew)
        {
            lock (_fileLock)
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                bool needsHeader = !string.IsNullOrEmpty(headerIfNew) &&
                                   (!File.Exists(filePath) || new FileInfo(filePath).Length == 0);

                using (var writer = new StreamWriter(filePath, append: true, Encoding.UTF8))
                {
                    if (needsHeader)
                        writer.WriteLine(headerIfNew);

                    writer.WriteLine(line);
                }
            }
        }

        private string EscapeCsv(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            if (value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return value;
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }

        #region Serializable JSONL Records

        [Serializable]
        private class PromptDatasetRecord
        {
            public string runId;
            public string timestampUtc;
            public string step;
            public string finalOutcome;
            public string className;
            public string methodName;
            public string testCaseId;
            public string testCaseTitle;
            public string testType;
            public string model;
            public float temperature;
            public bool success;
            public string errorMessage;
            public int promptTokens;
            public int completionTokens;
            public int totalTokens;
            public long durationMs;
            public PromptContextReferenceRecord contextRef;
            public string reasoning;
            public List<PromptMessageRecord> messages;
        }

        [Serializable]
        private class PromptContextReferenceRecord
        {
            public string targetMethod;
            public string intention;
            public bool isPureCSharp;
            public bool isUnityLifecycle;
            public bool useInputManager;
            public string associatedScene;
            public string associatedPrefab;
            public string associatedObject;
            public bool hasEnhancedContext;
            public bool hasSceneSnapshot;
            public bool hasPrefabSnapshot;
        }

        [Serializable]
        private class PromptMessageRecord
        {
            public string role;
            public string content;
        }

        #endregion
    }
}
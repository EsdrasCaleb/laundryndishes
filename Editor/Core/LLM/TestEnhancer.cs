using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace LaundryNDishes.Core
{
    public class TestEnhancer
    {
        private const string NoImprovementToken = "NO_IMPROVEMENT_NEEDED";

        private readonly ILLMService _llmService;
        private readonly LnDConfig _config;
        private readonly PromptBuilder _promptBuilder;
        private readonly Action<string> _log;
        public int LastEnhancementsApplied = -1;

        public TestEnhancer(
            ILLMService llmService,
            LnDConfig config,
            PromptBuilder promptBuilder = null,
            Action<string> log = null)
        {
            _llmService = llmService;
            _config = config;
            _promptBuilder = promptBuilder ?? new PromptBuilder();
            _log = log;
        }

        public async Task<string> EnhanceAsync(
            PromptContextData context,
            string initialCode,
            CancellationToken cancellationToken = default)
        {
            int maxLoops = _config.MaxLoopOfTestEnhancement;
            LastEnhancementsApplied = 0;
            if (maxLoops <= 0 || string.IsNullOrWhiteSpace(initialCode))
            {
                return initialCode;
            }

            string currentCode = initialCode;
            PromptContextData workingContext = context.Clone();

            for (int loop = 0; loop < maxLoops; loop++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _log?.Invoke($"[Melhoria {loop + 1}/{maxLoops}] Avaliando suíte de testes...");

                workingContext.Code = currentCode;
                LastEnhancementsApplied++;
                // Evaluation = revisão (retorna JSON com status + refinements)
                Prompt evaluationPrompt = _promptBuilder.BuildEvaluationPrompt(workingContext);
                var evaluationRequest = new LLMRequestData(evaluationPrompt, _config, _config.CorrectionTemperature);

                var evaluationResponse = await _llmService.GetResponseAsync(evaluationRequest, _config.ShowAllLLmComm, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                if (!evaluationResponse.Success || string.IsNullOrWhiteSpace(evaluationResponse.Content))
                {
                    _log?.Invoke($"[Melhoria {loop + 1}/{maxLoops}] Falha ou resposta vazia na avaliação: {evaluationResponse.ErrorMessage}. Mantendo versão atual.");
                    break;
                }

                TestReviewResponse review;
                try
                {
                    string cleanJson = CodeParser.ExtractJson(evaluationResponse.Content);
                    review = JsonUtility.FromJson<TestReviewResponse>(cleanJson);
                }
                catch (Exception ex)
                {
                    _log?.Invoke($"[Melhoria {loop + 1}/{maxLoops}] Erro ao parsear JSON da avaliação ({ex.Message}). Mantendo versão atual.");
                    break;
                }

                if (review == null)
                {
                    _log?.Invoke($"[Melhoria {loop + 1}/{maxLoops}] JSON de avaliação inválido. Mantendo versão atual.");
                    break;
                }

                var validRefinements = review.refinements?
                    .Where(r => !string.IsNullOrWhiteSpace(r))
                    .Select(r => r.Trim())
                    .ToList();

                bool noImprovement =
                    string.Equals(review.status?.Trim(), NoImprovementToken, StringComparison.OrdinalIgnoreCase) ||
                    validRefinements == null ||
                    validRefinements.Count == 0;

                if (noImprovement)
                {
                    _log?.Invoke($"[Melhoria {loop + 1}/{maxLoops}] Nenhuma melhoria necessária ({NoImprovementToken}).");
                    break;
                }

                _log?.Invoke($"[Melhoria {loop + 1}/{maxLoops}] Aplicando {validRefinements.Count} melhoria(s) sugerida(s)...");
                workingContext.Code = currentCode;
                workingContext.Improvements = string.Join("\n", validRefinements.Select(r => $"- {r}"));

                // Refinement = aplica as melhorias e retorna código C#
                Prompt refinementPrompt = _promptBuilder.BuildRefinementPrompt(workingContext);
                var refinementRequest = new LLMRequestData(refinementPrompt, _config);

                var refinementResponse = await _llmService.GetResponseAsync(refinementRequest, _config.ShowAllLLmComm, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                if (!refinementResponse.Success)
                {
                    _log?.Invoke($"[Melhoria {loop + 1}/{maxLoops}] Falha ao refatorar: {refinementResponse.ErrorMessage}. Mantendo versão anterior.");
                    break;
                }

                string candidateCode = CodeParser.ExtractTestCode(refinementResponse.Content);
                if (string.IsNullOrWhiteSpace(candidateCode))
                {
                    _log?.Invoke($"[Melhoria {loop + 1}/{maxLoops}] Nenhum bloco de código extraído. Mantendo versão anterior.");
                    break;
                }

                currentCode = candidateCode;
                _log?.Invoke($"[Melhoria {loop + 1}/{maxLoops}] Melhoria aplicada (aguardando validação/correção final).");
            }

            return currentCode;
        }
    }
}
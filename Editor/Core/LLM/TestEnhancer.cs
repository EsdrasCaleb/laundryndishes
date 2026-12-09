using System;
using System.Threading;
using System.Threading.Tasks;

namespace LaundryNDishes.Core
{
    public class TestEnhancer
    {
        private const string NoImprovementToken = "NO_IMPROVEMENT_NEEDED";

        private readonly ILLMService _llmService;
        private readonly LnDConfig _config;
        private readonly PromptBuilder _promptBuilder;
        private readonly Action<string> _log;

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
            if (maxLoops <= 0 || string.IsNullOrWhiteSpace(initialCode))
            {
                return initialCode;
            }

            string currentCode = initialCode;
            PromptContextData workingContext = context.Clone();

            for (int loop = 0; loop < maxLoops; loop++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _log?.Invoke($"[Melhoria {loop + 1}/{maxLoops}] Analisando suíte de testes...");

                workingContext.Code = currentCode;
                Prompt reviewPrompt = _promptBuilder.BuildRefinementPrompt(workingContext);
                var reviewRequest = new LLMRequestData { GeneratedPrompt = reviewPrompt, Config = _config };

                var reviewResponse = await _llmService.GetResponseAsync(reviewRequest, _config.ShowAllLLmComm, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                if (!reviewResponse.Success)
                {
                    _log?.Invoke($"[Melhoria {loop + 1}/{maxLoops}] Falha na revisão: {reviewResponse.ErrorMessage}. Mantendo versão atual.");
                    break;
                }

                string reviewText = reviewResponse.Content?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(reviewText) ||
                    reviewText.IndexOf(NoImprovementToken, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _log?.Invoke($"[Melhoria {loop + 1}/{maxLoops}] Nenhuma melhoria necessária ({NoImprovementToken}).");
                    break;
                }

                _log?.Invoke($"[Melhoria {loop + 1}/{maxLoops}] Aplicando melhorias sugeridas...");
                workingContext.Code = currentCode;
                workingContext.Improvements = reviewText;

                Prompt refactorPrompt = _promptBuilder.BuildEvaluationPrompt(workingContext);
                var refactorRequest = new LLMRequestData { GeneratedPrompt = refactorPrompt, Config = _config };

                var refactorResponse = await _llmService.GetResponseAsync(refactorRequest, _config.ShowAllLLmComm, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                if (!refactorResponse.Success)
                {
                    _log?.Invoke($"[Melhoria {loop + 1}/{maxLoops}] Falha ao refatorar: {refactorResponse.ErrorMessage}. Mantendo versão anterior.");
                    break;
                }

                string candidateCode = CodeParser.ExtractTestCode(refactorResponse.Content);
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
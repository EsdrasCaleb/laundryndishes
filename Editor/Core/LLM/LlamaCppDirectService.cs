using LLama;
using LLama.Common;
using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using LLama.Native;
using LLama.Sampling;

namespace LaundryNDishes.Core
{
    public class LlamaCppDirectService : ILLMService
    {
        private static bool _nativeLogConfigured = false;

        public async Task<LLMResponse> GetResponseAsync(LLMRequestData requestData, bool debug = false, CancellationToken cancellationToken = default)
        {
            if (!_nativeLogConfigured && debug)
            {
                try
                {
                    NativeLibraryConfig.All.WithLogCallback((level, message) =>
                    {
                        if (level == LLamaLogLevel.Error)
                            LnDLog.LogError($"[LLama C++ Native] {message}");
                        else if (message.Contains("load") || message.Contains("eval"))
                            LnDLog.Log($"<color=cyan>[LLama C++ Native] {message.Trim()}</color>");
                    });
                    _nativeLogConfigured = true;
                }
                catch { /* Ignora se a versão não suportar callback */ }
            }

            try
            {
                if (debug) LnDLog.Log("<color=yellow>[LnD] Iniciando carregamento do modelo na memória RAM...</color>");

                return await Task.Run<LLMResponse>(async () =>
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var parameters = new ModelParams(requestData.GgufModelFile)
                    {
                        ContextSize = (uint)requestData.MaxTokens,
                        GpuLayerCount = 0 // CPU Pura
                    };

                    using var weights = LLamaWeights.LoadFromFile(parameters);
                    using var context = weights.CreateContext(parameters);
                    var executor = new InteractiveExecutor(context);

                    var chatHistory = new ChatHistory();
                    var mensagens = requestData.GeneratedPrompt.Messages;

                    if (mensagens == null || mensagens.Count == 0)
                        throw new Exception("[LnD] O prompt gerado não possui mensagens.");

                    AuthorRole ConverterRole(string role) => (role?.ToLower().Trim()) switch
                    {
                        "system" => AuthorRole.System,
                        "assistant" => AuthorRole.Assistant,
                        _ => AuthorRole.User
                    };

                    var promptTextBuilder = new StringBuilder();
                    for (int i = 0; i < mensagens.Count - 1; i++)
                    {
                        chatHistory.AddMessage(ConverterRole(mensagens[i].role), mensagens[i].content);
                        promptTextBuilder.AppendLine($"{mensagens[i].role}: {mensagens[i].content}");
                    }

                    var ultimaMsg = mensagens[mensagens.Count - 1];
                    promptTextBuilder.AppendLine($"{ultimaMsg.role}: {ultimaMsg.content}");
                    var mensagemGatilho = new ChatHistory.Message(ConverterRole(ultimaMsg.role), ultimaMsg.content);

                    int promptTokens = SafeCountTokens(context, promptTextBuilder.ToString(), addBos: true);

                    var session = new ChatSession(executor, chatHistory);

                    var samplingParams = new DefaultSamplingPipeline { Temperature = requestData.Temperature };
                    var inferenceParams = new InferenceParams { MaxTokens = requestData.MaxTokens, SamplingPipeline = samplingParams };

                    if (debug) LnDLog.Log("<color=yellow>[LnD] Lendo prompt de Sistema e Usuário na CPU...</color>");

                    var sb = new StringBuilder();
                    var responseStream = session.ChatAsync(mensagemGatilho, inferenceParams, cancellationToken);

                    bool firstTokenReceived = false;
                    int streamedChunks = 0;
                    var lineBuffer = new StringBuilder();

                    await foreach (var token in responseStream.WithCancellation(cancellationToken))
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        if (!firstTokenReceived)
                        {
                            firstTokenReceived = true;
                        }

                        streamedChunks++;
                        sb.Append(token);

                        if (debug)
                        {
                            lineBuffer.Append(token);
                            if (token.Contains("\n"))
                            {
                                lineBuffer.Clear();
                            }
                        }
                    }

                    if (debug && lineBuffer.Length > 0)
                    {
                        LnDLog.Log($"<color=white>[LnD AI]: {lineBuffer.ToString()}</color>");
                    }

                    string outputText = sb.ToString();
                    int completionTokens = SafeCountTokens(context, outputText, addBos: false);
                    if (completionTokens <= 0 && streamedChunks > 0)
                        completionTokens = streamedChunks;

                    return new LLMResponse
                    {
                        Success = true,
                        Content = outputText,
                        PromptTokens = promptTokens,
                        CompletionTokens = completionTokens,
                        TotalTokens = promptTokens + completionTokens
                    };
                }, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                LnDLog.LogWarning("[LnD] A geração de testes foi cancelada pelo usuário. Memória liberada.");
                return new LLMResponse { Success = false, ErrorMessage = "Geração cancelada pelo usuário." };
            }
            catch (Exception ex)
            {
                if (ex.InnerException != null)
                {
                    LnDLog.LogError($"[LnD] Erro Nativo Detalhado: {ex.InnerException.Message}\n{ex.InnerException.StackTrace}");
                }
                LnDLog.LogError($"Erro na inferência local: {ex.Message}");
                return new LLMResponse { Success = false, ErrorMessage = ex.Message };
            }
        }

        private static int SafeCountTokens(LLamaContext context, string text, bool addBos)
        {
            if (context == null || string.IsNullOrEmpty(text))
                return 0;

            try
            {
                return context.Tokenize(text, addBos, false).Length;
            }
            catch
            {
                return 0;
            }
        }
    }
}
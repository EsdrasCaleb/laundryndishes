using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LaundryNDishes.Core
{
    [Serializable]
    internal class ChatRequest
    {
        public string model;
        public List<ChatMessage> messages;
        public float temperature;
        public int max_tokens;
    }

    [Serializable]
    internal class ChatResponse
    {
        public List<Choice> choices;
        public Usage usage;
    }

    [Serializable]
    internal class Choice
    {
        public ResponseMessage message;
    }

    [Serializable]
    internal class ResponseMessage
    {
        public string role;
        public string content;
        public string reasoning_content;
        public string reasoning;
    }

    [Serializable]
    internal class Usage
    {
        public int prompt_tokens;
        public int completion_tokens;
        public int total_tokens;
    }

    public class OpenAIRestService : ILLMService
    {
        private readonly HttpClient HttpClient = new HttpClient();
        private readonly SemaphoreSlim RateLimitLock = new SemaphoreSlim(1, 1);
        private long _lastRequestStartTimestamp = 0;

        public async Task<LLMResponse> GetResponseAsync(LLMRequestData requestData, bool debug = false, CancellationToken cancellationToken = default)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                await EnforceRateLimitAsync(requestData.MinRequestIntervalMs, debug, cancellationToken);

                var requestBody = new ChatRequest
                {
                    model = requestData.LlmModel,
                    messages = requestData.GeneratedPrompt.Messages,
                    temperature = requestData.Temperature,
                    max_tokens = requestData.MaxTokens
                };

                string jsonRequestBody = JsonUtility.ToJson(requestBody);
                var content = new StringContent(jsonRequestBody, Encoding.UTF8, "application/json");

                if (debug)
                {
                    LnDLog.Log($"[LnD] Sending LLM request for model '{requestBody.model}'.");
                }

                using (var requestMessage = new HttpRequestMessage(HttpMethod.Post, requestData.LlmServerUrl))
                {
                    requestMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", requestData.LlmApiKey);
                    requestMessage.Content = content;

                    HttpResponseMessage response = await HttpClient.SendAsync(requestMessage, cancellationToken);

                    cancellationToken.ThrowIfCancellationRequested();

                    string responseData = await response.Content.ReadAsStringAsync();

                    if (response.IsSuccessStatusCode)
                    {
                        if (debug)
                        {
                            LnDLog.Log($"[LnD] LLM response received with status {response.StatusCode}.");
                        }

                        var chatResponse = JsonUtility.FromJson<ChatResponse>(responseData);
                        var message = (chatResponse?.choices != null && chatResponse.choices.Count > 0)
                            ? chatResponse.choices[0]?.message
                            : null;

                        int promptTokens = chatResponse?.usage?.prompt_tokens ?? 0;
                        int completionTokens = chatResponse?.usage?.completion_tokens ?? 0;
                        int totalTokens = chatResponse?.usage?.total_tokens ?? 0;
                        if (totalTokens <= 0)
                            totalTokens = promptTokens + completionTokens;

                        string reasoning = !string.IsNullOrEmpty(message?.reasoning_content)
                            ? message.reasoning_content.Trim()
                            : (!string.IsNullOrEmpty(message?.reasoning) ? message.reasoning.Trim() : null);

                        return new LLMResponse
                        {
                            Success = true,
                            Content = message?.content?.Trim(),
                            ReasoningContent = reasoning,
                            PromptTokens = promptTokens,
                            CompletionTokens = completionTokens,
                            TotalTokens = totalTokens
                        };
                    }
                    else
                    {
                        string errorBody = string.IsNullOrWhiteSpace(responseData) ? "(empty body)" : responseData.Trim();
                        if (errorBody.Length > 1000)
                            errorBody = errorBody.Substring(0, 1000) + "...";

                        LnDLog.LogError($"LLM request failed with status {(int)response.StatusCode} ({response.ReasonPhrase}). Body: {errorBody}");
                        return new LLMResponse { Success = false, ErrorMessage = $"API Error {(int)response.StatusCode}: {response.ReasonPhrase}" };
                    }
                }
            }
            catch (OperationCanceledException)
            {
                LnDLog.LogWarning("[LnD] A requisição REST para o LLM foi cancelada pelo usuário. Conexão interrompida.");
                return new LLMResponse { Success = false, ErrorMessage = "Geração cancelada pelo usuário." };
            }
            catch (Exception ex)
            {
                LnDLog.LogError($"Error in OpenAIRestService ({ex.GetType().Name}).");
                return new LLMResponse { Success = false, ErrorMessage = "The LLM request failed due to a connection or response error." };
            }
        }

        private async Task EnforceRateLimitAsync(int minIntervalMs, bool debug, CancellationToken cancellationToken)
        {
            if (minIntervalMs <= 0) return;

            await RateLimitLock.WaitAsync(cancellationToken);
            try
            {
                long now = Stopwatch.GetTimestamp();
                if (_lastRequestStartTimestamp > 0)
                {
                    double elapsedMs = (now - _lastRequestStartTimestamp) * 1000.0 / Stopwatch.Frequency;
                    int remainingMs = (int)Math.Ceiling(minIntervalMs - elapsedMs);

                    if (remainingMs > 0)
                    {
                        if (debug)
                        {
                            LnDLog.Log($"[LnD] Rate limit ativo: aguardando {remainingMs}ms antes da próxima requisição...");
                        }

                        await Task.Delay(remainingMs, cancellationToken);
                    }
                }

                _lastRequestStartTimestamp = Stopwatch.GetTimestamp();
            }
            finally
            {
                RateLimitLock.Release();
            }
        }
    }
}

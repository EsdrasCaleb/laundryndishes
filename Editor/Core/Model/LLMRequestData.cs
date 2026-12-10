using System;

namespace LaundryNDishes.Core
{
    public class LLMRequestData
    {
        public Prompt GeneratedPrompt;
        public string LlmModel { get; set; }
        public int MinRequestIntervalMs { get; set; }
        public float Temperature { get; set; }
        public int MaxTokens { get; set; }
        public string LlmServerUrl { get; set; }
        public string LlmApiKey { get; set; }
        public string GgufModelFile { get; set; }

        public LLMRequestData() { }

        public LLMRequestData(Prompt prompt, LnDConfig config, float? temperatureOverride = null)
        {
            if (config == null)
                config = LnDConfig.instance;

            GeneratedPrompt = prompt;
            LlmModel = config.LlmModel;
            MinRequestIntervalMs = config.MinRequestIntervalMs;
            Temperature = temperatureOverride ?? config.Temperature;
            MaxTokens = config.MaxTokens;
            LlmServerUrl = config.LlmServerUrl;
            LlmApiKey = config.LlmApiKey;
            GgufModelFile = config.GgufModelFile;
        }
    }
}
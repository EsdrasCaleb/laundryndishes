namespace LaundryNDishes.Core
{
    public class LLMResponse
    {
        public bool Success;
        public string Content;
        public string ErrorMessage;
        public int PromptTokens { get; set; }
        public int CompletionTokens { get; set; }
        public int TotalTokens { get; set; }
        public string ReasoningContent { get; set; }
    }
}

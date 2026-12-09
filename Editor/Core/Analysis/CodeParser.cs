using System;
using System.Text.RegularExpressions;

namespace LaundryNDishes.Core
{
    public static class CodeParser
    {
        public static string ExtractClassName(string code)
        {
            if (string.IsNullOrEmpty(code)) return null;

            // Regex para encontrar "class MyClassName" que pode ser seguida por espaço, :, ou {
            var match = Regex.Match(code, @"class\s+([A-Za-z0-9_]+)");
            if (match.Success)
            {
                return match.Groups[1].Value;
            }
            return null;
        }

        public static string ExtractTestCode(string rawResponse)
        {
            if (string.IsNullOrWhiteSpace(rawResponse)) return string.Empty;

            // Regex para encontrar blocos de código ```csharp ou ```
            var match = Regex.Match(rawResponse, @"```(?:csharp)?\s*([\s\S]+?)\s*```");

            if (match.Success)
            {
                return match.Groups[1].Value.Trim();
            }

            // Se nenhum bloco de código for encontrado, assume que a resposta inteira é o código.
            return rawResponse.Trim();
        }

        public static string ExtractJson(string rawResponse)
        {
            if (string.IsNullOrWhiteSpace(rawResponse)) return string.Empty;

            // Remove blocos <think>...</think> caso algum modelo devolva reasoning inline no content
            string cleaned = Regex.Replace(
                rawResponse,
                @"<think>[\s\S]*?</think>",
                string.Empty,
                RegexOptions.IgnoreCase
            ).Trim();

            // 1. Tenta pegar o JSON direto (se a resposta já for um objeto ou array JSON puro)
            if ((cleaned.StartsWith("{") && cleaned.EndsWith("}")) ||
                (cleaned.StartsWith("[") && cleaned.EndsWith("]")))
            {
                return cleaned;
            }

            // 2. Se não for JSON puro, procura bloco ```json ... ``` (ou ``` ... ```)
            // Usa o último bloco caso o modelo tenha citado exemplos/schema antes da resposta final
            var matches = Regex.Matches(cleaned, @"```(?:json)?\s*([\s\S]+?)\s*```", RegexOptions.IgnoreCase);
            if (matches.Count > 0)
            {
                return matches[matches.Count - 1].Groups[1].Value.Trim();
            }

            // 3. Fallback: recorta do primeiro '{' até o último '}' (caso tenha texto solto antes/depois sem fence)
            int firstBrace = cleaned.IndexOf('{');
            int lastBrace = cleaned.LastIndexOf('}');
            if (firstBrace >= 0 && lastBrace > firstBrace)
            {
                return cleaned.Substring(firstBrace, lastBrace - firstBrace + 1).Trim();
            }

            return cleaned;
        }
    }
}

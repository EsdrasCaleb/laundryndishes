using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using LaundryNDishes.Core;
using Scriban;
using Scriban.Runtime;
using UnityEditor;
using UnityEngine;

namespace LaundryNDishes.Core
{
    public class PromptBuilder
    {
        private readonly Dictionary<string, Template> _templateCache = new Dictionary<string, Template>();
        private readonly string _customTemplatesPath;
        private readonly string _defaultTemplatesPath;

        public PromptBuilder()
        {
            if (LnDConfig.instance.CustomTemplatesFolder != null)
            {
                _customTemplatesPath = AssetDatabase.GetAssetPath(LnDConfig.instance.CustomTemplatesFolder);
            }

            string scriptPath = GetCurrentFilePath();
            string coreModelPath = Path.GetDirectoryName(scriptPath);
            string editorPath = Path.GetDirectoryName(Path.GetDirectoryName(coreModelPath));
            _defaultTemplatesPath = Path.Combine(editorPath, "Templates");
        }

        // --- Métodos de Alto Nível ---

        public Prompt BuildIntentionPrompt(PromptContextData contextData)
        {
            return BuildPromptFromTemplateNames("_Intention_User.scriban", contextData);
        }

        public Prompt BuildGeneratorPrompt(PromptContextData contextData)
        {
            return BuildPromptFromTemplateNames("_Generator_User.scriban", contextData);
        }

        public Prompt BuildCorrectionPrompt(PromptContextData contextData)
        {
            return BuildPromptFromTemplateNames("_Correction_User.scriban", contextData);
        }
        
        public Prompt BuildTestCasesPrompt(PromptContextData contextData)
        {
            return BuildPromptFromTemplateNames("_TestScenario_User.scriban", contextData);
        }
        
        public Prompt BuildRefinementPrompt(PromptContextData contextData)
        {
            return BuildPromptFromTemplateNames("_Refinement_User.scriban", contextData);
        }
        
        public Prompt BuildEvaluationPrompt(PromptContextData contextData)
        {
            return BuildPromptFromTemplateNames("_Evaluation_User.scriban", contextData);
        }

        // --- Métodos Genéricos de Construção ---

        public Prompt BuildPromptFromTemplateNames(string userTemplateName, PromptContextData contextData, string systemTemplateName = "_System.scriban")
        {
            string userPromptString = RenderTemplate(userTemplateName, contextData);
            string systemPromptString = null;

            if (!string.IsNullOrEmpty(systemTemplateName))
            {
                systemPromptString = RenderTemplate(systemTemplateName, contextData);
            }

            return BuildPrompt(userPromptString, systemPromptString);
        }

        public Prompt BuildPrompt(string userPrompt, string systemPrompt)
        {
            var prompt = new Prompt();

            if (!string.IsNullOrEmpty(systemPrompt))
            {
                prompt.Messages.Add(new ChatMessage
                {
                    role = "system",
                    content = systemPrompt
                });
            }

            if (!string.IsNullOrEmpty(userPrompt))
            {
                prompt.Messages.Add(new ChatMessage
                {
                    role = "user",
                    content = userPrompt
                });
            }

            return prompt;
        }

        // --- Engine de Renderização Scriban ---

        private string RenderTemplate(string templateFileName, PromptContextData contextData)
        {
            string templatePath = "";
            bool useCustomPath = !string.IsNullOrEmpty(_customTemplatesPath) && Directory.Exists(_customTemplatesPath);

            if (useCustomPath)
            {
                string customFilePath = Path.Combine(_customTemplatesPath, templateFileName);
                if (File.Exists(customFilePath))
                {
                    templatePath = customFilePath;
                }
            }

            if (string.IsNullOrEmpty(templatePath))
            {
                templatePath = Path.Combine(_defaultTemplatesPath, templateFileName);
            }

            if (!_templateCache.TryGetValue(templatePath, out var template))
            {
                if (!File.Exists(templatePath))
                {
                    Debug.LogError($"[LnD] Template não encontrado: {templateFileName} no caminho '{templatePath}'");
                    return $"ERRO: Template '{templateFileName}' não encontrado.";
                }

                string templateContent = File.ReadAllText(templatePath);
                template = Template.Parse(templateContent);
                _templateCache[templatePath] = template;
            }

            // Mapeia todas as propriedades C# diretamente para o Scriban (Acessível via snake_case ou nome exato)
            var scriptObject = ScriptObject.From(contextData);
            var context = new TemplateContext { MemberRenamer = member => member.Name };
            context.PushGlobal(scriptObject);

            return template.Render(context);
        }

        private static string GetCurrentFilePath([CallerFilePath] string path = "") => path;
    }
}
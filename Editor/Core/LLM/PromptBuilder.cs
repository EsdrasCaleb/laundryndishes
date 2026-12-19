using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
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
            => BuildPromptFromTemplateNames("Intention_User.scriban", contextData, step: "Intention");

        public Prompt BuildTestCasesPrompt(PromptContextData contextData)
            => BuildPromptFromTemplateNames("TestScenario_User.scriban", contextData, step: "TestScenarios");

        public Prompt BuildGeneratorPrompt(PromptContextData contextData)
            => BuildPromptFromTemplateNames("Generator_User.scriban", contextData, step: "Generation");

        public Prompt BuildEvaluationPrompt(PromptContextData contextData)
            => BuildPromptFromTemplateNames("Evaluation_User.scriban", contextData, step: "Evaluation");

        public Prompt BuildRefinementPrompt(PromptContextData contextData)
            => BuildPromptFromTemplateNames("Refinement_User.scriban", contextData, step: "Refinement");

        public Prompt BuildCorrectionPrompt(PromptContextData contextData)
            => BuildPromptFromTemplateNames("Correction_User.scriban", contextData, step: "Correction");

        // --- Métodos Genéricos de Construção ---

        public Prompt BuildPromptFromTemplateNames(
            string userTemplateName,
            PromptContextData contextData,
            string step = null,
            string systemTemplateName = "System.scriban")
        {
            string userPromptString = RenderTemplate(userTemplateName, contextData, step);
            string systemPromptString = null;

            if (!string.IsNullOrEmpty(systemTemplateName))
            {
                systemPromptString = RenderTemplate(systemTemplateName, contextData, step);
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

        private string RenderTemplate(string templateFileName, PromptContextData contextData, string step)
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
                    LnDLog.LogError($"[LnD] Template não encontrado: {templateFileName} no caminho '{templatePath}'");
                    return $"ERRO: Template '{templateFileName}' não encontrado.";
                }

                string templateContent = File.ReadAllText(templatePath);
                template = Template.Parse(templateContent);
                _templateCache[templatePath] = template;
            }

            var scriptObject = ScriptObject.From(contextData);
            if (step == "TestScenarios")
                scriptObject["existing_test_cases_json"] = contextData?.ExistingTestCasesJson ?? string.Empty;

            if (!string.IsNullOrEmpty(step))
            {
                scriptObject["step"] = step;
            }

            var context = new TemplateContext { MemberRenamer = member => member.Name };
            context.PushGlobal(scriptObject);

            return template.Render(context);
        }

        private static string GetCurrentFilePath([CallerFilePath] string path = "") => path;
    }
}
using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using UnityEditor;

namespace LaundryNDishes.Core
{
    public class TestCodePostProcessor
    {
        private readonly LnDConfig _config;
        private readonly Action<string> _log;

        public TestCodePostProcessor(LnDConfig config, Action<string> log)
        {
            _config = config;
            _log = log;
        }

        public async Task<(bool IsValid, string StructuredErrors)> ValidateCodeAsync(
            string code,
            MonoScript targetScript,
            PromptContextData context,
            string destinationFolder,
            CancellationToken cancellationToken)
        {
            var checker = new CompilationChecker();
            string tempFileNameBase = $"{targetScript.name}_{context.TargetMethod}";

            cancellationToken.ThrowIfCancellationRequested();
            await checker.Run(code, tempFileNameBase, destinationFolder, _config, context.IsPureCSharp);
            cancellationToken.ThrowIfCancellationRequested();

            bool hasReimplementedSUT = ScriptMethodAnalyzer.HasReimplementedType(code, targetScript.name);
            bool hasReimplementedMethod = ScriptMethodAnalyzer.HasMethodImplementation(code, context.TargetMethod);

            if (hasReimplementedSUT || hasReimplementedMethod)
            {
                _log?.Invoke($"[Validação] A IA tentou reimplementar a classe SUT '{targetScript.name}'. Rejeitando...");
                string error = $"ERRO LÓGICO: Você declarou a classe '{targetScript.name}' dentro do arquivo de teste. Não reimplemente ou moke a classe original. Apenas crie a classe de testes.";
                return (false, error);
            }

            if (!checker.HasErrors)
            {
                return (true, string.Empty);
            }

            string errors = string.Join("\n", checker.CompilationErrors.Select(e => e.ToString()));
            return (false, errors);
        }

        public string PrepareFinalCode(string rawCode, string finalValidClassName, bool isPureCSharp)
        {
            string isolatedCode = IsolateGeneratedCode(rawCode, finalValidClassName);

            if (!isPureCSharp && _config.DefaultTearDown)
            {
                isolatedCode = InjectDefaultTearDownWithRoslyn(isolatedCode);
            }

            return isolatedCode;
        }

        private string IsolateGeneratedCode(string rawCode, string finalValidClassName)
        {
            string isolationNamespace = $"LnDTests.{finalValidClassName}";
            var namespaceRegex = new Regex(@"\bnamespace\s+([\w\.]+)");
            var match = namespaceRegex.Match(rawCode);

            if (match.Success)
            {
                string existingNamespace = match.Groups[1].Value;
                int indexAfterNamespaceName = match.Index + match.Length;

                char terminator = ' ';
                int terminatorIndex = -1;
                for (int i = indexAfterNamespaceName; i < rawCode.Length; i++)
                {
                    if (rawCode[i] == ';' || rawCode[i] == '{')
                    {
                        terminator = rawCode[i];
                        terminatorIndex = i;
                        break;
                    }
                }

                if (terminator == ';')
                {
                    return rawCode.Replace($"namespace {existingNamespace}", $"namespace {existingNamespace}.{isolationNamespace}");
                }

                if (terminator == '{')
                {
                    string beforeBrace = rawCode.Substring(0, terminatorIndex + 1);
                    string afterBrace = rawCode.Substring(terminatorIndex + 1);
                    return $"{beforeBrace}\nnamespace {isolationNamespace}\n{{\n{afterBrace}\n}}";
                }
            }

            return $"namespace {isolationNamespace}\n{{\n{rawCode}\n}}";
        }

        private string InjectDefaultTearDownWithRoslyn(string sourceCode)
        {
            SyntaxTree tree = CSharpSyntaxTree.ParseText(sourceCode);
            CompilationUnitSyntax root = (CompilationUnitSyntax)tree.GetRoot();

            var allClasses = root.DescendantNodes().OfType<ClassDeclarationSyntax>().ToList();
            var testClasses = allClasses.Where(ScriptMethodAnalyzer.IsTargetTestClass).ToList();

            if (testClasses.Count == 0) return sourceCode;

            string methodsToInjectText = @"
                [UnityEngine.TestTools.UnitySetUp]
                public System.Collections.IEnumerator LnDDefaultReloadScene()
                {
                    var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                    yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(scene.name, UnityEngine.SceneManagement.LoadSceneMode.Single);
                }

                [UnityEngine.TestTools.UnityTearDown]
                public System.Collections.IEnumerator LnDDefaultClearScene()
                {
                    var roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
                    foreach (var go in roots)
                    {
                        if (go != null)
                        {
                            UnityEngine.Object.DestroyImmediate(go);
                        }
                    }
                    yield return null; 
                }
            ";

            var elementsToInject = CSharpSyntaxTree.ParseText(methodsToInjectText)
                .GetCompilationUnitRoot()
                .Members;

            root = root.TrackNodes(testClasses);

            foreach (var originalClass in testClasses)
            {
                var currentClass = root.GetCurrentNode(originalClass);
                if (currentClass != null)
                {
                    var updatedClass = currentClass.WithMembers(currentClass.Members.InsertRange(0, elementsToInject));
                    root = root.ReplaceNode(currentClass, updatedClass);
                }
            }

            return root.ToFullString();
        }
    }
}
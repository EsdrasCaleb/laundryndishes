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

            const string setUpBodyCode = @"
                    var __lndScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                    yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(__lndScene.name, UnityEngine.SceneManagement.LoadSceneMode.Single);
            ";

            const string tearDownBodyCode = @"
                    var __lndRoots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
                    foreach (var __lndGo in __lndRoots)
                    {
                        if (__lndGo != null)
                        {
                            UnityEngine.Object.DestroyImmediate(__lndGo);
                        }
                    }
                    yield return null;
            ";

            var setUpStatements = ((BlockSyntax)SyntaxFactory.ParseStatement($"{{{setUpBodyCode}}}")).Statements;
            var tearDownStatements = ((BlockSyntax)SyntaxFactory.ParseStatement($"{{{tearDownBodyCode}}}")).Statements;

            MemberDeclarationSyntax defaultSetUpMethod = SyntaxFactory.ParseMemberDeclaration($@"
                [UnityEngine.TestTools.UnitySetUp]
                public System.Collections.IEnumerator LnDDefaultReloadScene()
                {{{setUpBodyCode}        }}
            ");

            MemberDeclarationSyntax defaultTearDownMethod = SyntaxFactory.ParseMemberDeclaration($@"
                [UnityEngine.TestTools.UnityTearDown]
                public System.Collections.IEnumerator LnDDefaultClearScene()
                {{{tearDownBodyCode}        }}
            ");

            Func<MethodDeclarationSyntax, string, bool> hasAttribute = (method, shortName) =>
                method.AttributeLists
                    .SelectMany(list => list.Attributes)
                    .Any(attr =>
                    {
                        string name = attr.Name.ToString();
                        int lastSep = Math.Max(name.LastIndexOf('.'), name.LastIndexOf(':'));
                        if (lastSep >= 0) name = name.Substring(lastSep + 1);
                        return name == shortName || name == shortName + "Attribute";
                    });

            root = root.TrackNodes(testClasses);

            foreach (var originalClass in testClasses)
            {
                var currentClass = root.GetCurrentNode(originalClass);
                if (currentClass == null) continue;

                var updatedClass = currentClass;

                // 1. UnitySetUp: injeta no início do existente ou adiciona o método completo
                var existingSetUp = updatedClass.Members
                    .OfType<MethodDeclarationSyntax>()
                    .FirstOrDefault(m => hasAttribute(m, "UnitySetUp"));

                if (existingSetUp != null)
                {
                    if (existingSetUp.Body != null)
                    {
                        var updatedBody = existingSetUp.Body.WithStatements(
                            existingSetUp.Body.Statements.InsertRange(0, setUpStatements));
                        updatedClass = updatedClass.ReplaceNode(existingSetUp, existingSetUp.WithBody(updatedBody));
                    }
                    else if (existingSetUp.ExpressionBody != null)
                    {
                        var originalRun = ((BlockSyntax)SyntaxFactory.ParseStatement($@"
                        {{
                            var __lndOriginalSetUp = {existingSetUp.ExpressionBody.Expression};
                            while (__lndOriginalSetUp != null && __lndOriginalSetUp.MoveNext())
                            {{
                                yield return __lndOriginalSetUp.Current;
                            }}
                        }}")).Statements;

                        var updatedMethod = existingSetUp
                            .WithExpressionBody(null)
                            .WithSemicolonToken(default)
                            .WithBody(SyntaxFactory.Block(setUpStatements.AddRange(originalRun)));

                        updatedClass = updatedClass.ReplaceNode(existingSetUp, updatedMethod);
                    }
                }
                else
                {
                    updatedClass = updatedClass.WithMembers(updatedClass.Members.Insert(0, defaultSetUpMethod));
                }

                // 2. UnityTearDown: injeta no final do existente ou adiciona o método completo
                var existingTearDown = updatedClass.Members
                    .OfType<MethodDeclarationSyntax>()
                    .FirstOrDefault(m => hasAttribute(m, "UnityTearDown"));

                if (existingTearDown != null)
                {
                    if (existingTearDown.Body != null)
                    {
                        var updatedBody = existingTearDown.Body.WithStatements(
                            existingTearDown.Body.Statements.AddRange(tearDownStatements));
                        updatedClass = updatedClass.ReplaceNode(existingTearDown, existingTearDown.WithBody(updatedBody));
                    }
                    else if (existingTearDown.ExpressionBody != null)
                    {
                        var originalRun = ((BlockSyntax)SyntaxFactory.ParseStatement($@"
                        {{
                            var __lndOriginalTearDown = {existingTearDown.ExpressionBody.Expression};
                            while (__lndOriginalTearDown != null && __lndOriginalTearDown.MoveNext())
                            {{
                                yield return __lndOriginalTearDown.Current;
                            }}
                        }}")).Statements;

                        var updatedMethod = existingTearDown
                            .WithExpressionBody(null)
                            .WithSemicolonToken(default)
                            .WithBody(SyntaxFactory.Block(originalRun.AddRange(tearDownStatements)));

                        updatedClass = updatedClass.ReplaceNode(existingTearDown, updatedMethod);
                    }
                }
                else
                {
                    updatedClass = updatedClass.WithMembers(updatedClass.Members.Add(defaultTearDownMethod));
                }

                root = root.ReplaceNode(currentClass, updatedClass);
            }

            return root.ToFullString();
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor.Compilation;
using UnityEngine;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace LaundryNDishes.Core
{
    public struct CompilationError
    {
        public int Line;
        public string Message;
        public override string ToString() => $"Line {Line}: {Message}";
    }

    public class CompilationChecker
    {
        [Serializable]
        private class AsmDefData { public string name; }

        public enum State { Idle, Compiling, Finished }
        public State CurrentState { get; private set; } = State.Idle;

        public bool IsDone => CurrentState == State.Finished;
        public bool HasErrors => CompilationErrors.Count > 0;

        public List<CompilationError> CompilationErrors { get; private set; }

        public string AssemblyName { get; private set; }

        public async Task Run(string testCode, string filename, string folder, LnDConfig config, bool isEditorTest)
        {
            if (CurrentState != State.Idle)
            {
                LnDLog.LogWarning("CompilationChecker já está em execução.");
                return;
            }

            CurrentState = State.Compiling;
            CompilationErrors = new List<CompilationError>();

            try
            {
                // 1. Coleta os caminhos das DLLs de referência via CompilationPipeline (Main Thread)
                var referencesByFileName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var visitedAssemblies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var allAssemblies = CompilationPipeline.GetAssemblies();

                void AddReferencePath(string path)
                {
                    if (string.IsNullOrWhiteSpace(path)) return;

                    string fullPath = Path.GetFullPath(path);
                    if (!File.Exists(fullPath)) return;

                    string fileName = Path.GetFileName(fullPath);
                    if (!referencesByFileName.ContainsKey(fileName))
                    {
                        referencesByFileName[fileName] = fullPath;
                    }
                }

                void AddAssemblyRecursive(UnityEditor.Compilation.Assembly asm)
                {
                    if (asm == null || !visitedAssemblies.Add(asm.name)) return;

                    AddReferencePath(asm.outputPath);

                    if (asm.allReferences != null)
                    {
                        foreach (string refPath in asm.allReferences)
                            AddReferencePath(refPath);
                    }

                    if (asm.assemblyReferences != null)
                    {
                        foreach (var childAsm in asm.assemblyReferences)
                            AddAssemblyRecursive(childAsm);
                    }
                }

                void AddAssemblyByName(string assemblyName)
                {
                    if (string.IsNullOrWhiteSpace(assemblyName)) return;
                    var found = allAssemblies.FirstOrDefault(a =>
                        string.Equals(a.name, assemblyName, StringComparison.OrdinalIgnoreCase));
                    AddAssemblyRecursive(found);
                }

                void AddAssemblyAsset(UnityEditorInternal.AssemblyDefinitionAsset asmDefAsset)
                {
                    if (asmDefAsset == null || string.IsNullOrWhiteSpace(asmDefAsset.text)) return;

                    var data = JsonUtility.FromJson<AsmDefData>(asmDefAsset.text);
                    if (data != null && !string.IsNullOrWhiteSpace(data.name))
                    {
                        AddAssemblyByName(data.name);
                    }
                }

                if (config?.MainProjectAssembly != null)
                {
                    AddAssemblyAsset(config.MainProjectAssembly);
                }
                else
                {
                    AddAssemblyByName("Assembly-CSharp");
                    if (isEditorTest)
                        AddAssemblyByName("Assembly-CSharp-Editor");
                }

                var testAssemblyTarget = isEditorTest ? config?.EditorTestAssembly : config?.PlayModeTestAssembly;
                AddAssemblyAsset(testAssemblyTarget);

                // Garante referências de teste mesmo se a pasta de testes ainda estiver vazia (1ª geração)
                AddAssemblyByName("UnityEngine.TestRunner");
                if (isEditorTest)
                {
                    AddAssemblyByName("UnityEditor.TestRunner");
                }

                // Fallback pontual para nunit.framework.dll caso não tenha vindo nas referências acima
                if (!referencesByFileName.ContainsKey("nunit.framework.dll"))
                {
                    string nunitPath = CompilationPipeline
                        .GetPrecompiledAssemblyPaths(CompilationPipeline.PrecompiledAssemblySources.All)
                        .FirstOrDefault(p => string.Equals(Path.GetFileName(p), "nunit.framework.dll", StringComparison.OrdinalIgnoreCase));
                    AddReferencePath(nunitPath);
                }

                var referencesPaths = referencesByFileName.Values.ToList();

                // 2. Compilação assíncrona no Roslyn em memória
                await Task.Run(() =>
                {
                    var metadataReferences = referencesPaths
                        .Select(path => MetadataReference.CreateFromFile(path))
                        .ToList();

                    var syntaxTree = CSharpSyntaxTree.ParseText(testCode);

                    var compilation = CSharpCompilation.Create(
                        $"{filename}_Validation",
                        new[] { syntaxTree },
                        metadataReferences,
                        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                    );

                    using var memoryStream = new MemoryStream();
                    var emitResult = compilation.Emit(memoryStream);

                    if (!emitResult.Success)
                    {
                        CompilationErrors = emitResult.Diagnostics
                            .Where(diag => diag.Severity == DiagnosticSeverity.Error)
                            .Select(diag => new CompilationError
                            {
                                Line = diag.Location.GetLineSpan().StartLinePosition.Line + 1,
                                Message = diag.GetMessage()
                            })
                            .ToList();
                    }
                });

                if (HasErrors)
                {
                    LnDLog.Log($"[Checker] {CompilationErrors.Count} erro(s) encontrados na validação de {filename}.\n" +
                              $"{string.Join('\n', CompilationErrors)}");
                }
                else
                {
                    AssemblyName = filename;
                }
            }
            catch (Exception ex)
            {
                LnDLog.LogException(ex);
                CompilationErrors.Add(new CompilationError { Line = 0, Message = "Exceção Interna: " + ex.Message });
            }
            finally
            {
                CurrentState = State.Finished;
            }
        }
    }
}
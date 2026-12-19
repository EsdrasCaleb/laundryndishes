using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using UnityEditor;
using UnityEngine;

namespace LaundryNDishes.Core
{
    public class SutContextAnalyzer
    {
        private sealed class IndexedTypeInfo
        {
            public string FilePath;
            public SyntaxNode Root;
            public TypeDeclarationSyntax TypeNode;
        }

        private readonly Dictionary<string, (string ReducedSut, string[] EnhancedContext)> _contextCache =
            new Dictionary<string, (string ReducedSut, string[] EnhancedContext)>();

        private List<(string Path, string Content)> _projectScripts;
        private readonly Dictionary<string, SyntaxNode> _parsedTreesByPath = new Dictionary<string, SyntaxNode>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<IndexedTypeInfo>> _typeIndex = new Dictionary<string, List<IndexedTypeInfo>>(StringComparer.Ordinal);
        private readonly HashSet<string> _searchedTypeNames = new HashSet<string>(StringComparer.Ordinal);

        public (string ReducedSut, string[] EnhancedContext) BuildContext(
            MonoScript targetScript,
            string fullClassSource,
            string targetMethod,
            int maxDepth)
        {
            string scriptPath = targetScript != null ? AssetDatabase.GetAssetPath(targetScript) : string.Empty;
            string scriptName = targetScript != null ? targetScript.name : string.Empty;
            string cacheKey = $"{scriptPath}::{targetMethod}::{maxDepth}";

            if (_contextCache.TryGetValue(cacheKey, out var cached))
            {
                return cached;
            }

            SyntaxTree sutTree = CSharpSyntaxTree.ParseText(fullClassSource);
            var (relatedMethods, extraInternalMethods) = FindRelatedMethodsContext(
                sutTree,
                scriptPath,
                scriptName,
                targetMethod,
                maxDepth
            );

            string reducedClassSource = GetReducedClassSource(sutTree, targetMethod, extraInternalMethods);
            string[] normalizedEnhancedContext = (relatedMethods == null || relatedMethods.All(string.IsNullOrWhiteSpace))
                ? null
                : relatedMethods;

            var result = (reducedClassSource, normalizedEnhancedContext);
            _contextCache[cacheKey] = result;
            return result;
        }

        public static string GetReducedClassSource(SyntaxTree tree, string methodName, IEnumerable<string> additionalInternalMethods = null)
        {
            try
            {
                var root = tree.GetRoot();
                string cleanMethodName = methodName.Split('(')[0].Trim();

                var targetMethod = root.DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .FirstOrDefault(m => m.Identifier.Text == cleanMethodName);

                if (targetMethod == null)
                    return tree.GetText().ToString();

                var walker = new MethodInvocationWalker();
                walker.Visit(targetMethod);

                var methodsToKeep = new HashSet<string>(walker.CalledMethods);
                if (additionalInternalMethods != null)
                {
                    foreach (var extra in additionalInternalMethods)
                        methodsToKeep.Add(extra);
                }

                var reducer = new SUTContextReducer(cleanMethodName, methodsToKeep);
                var reducedRoot = reducer.Visit(root);

                return reducedRoot.ToFullString();
            }
            catch (Exception ex)
            {
                LnDLog.LogWarning($"[Roslyn] Falha ao reduzir código. Usando original. Erro: {ex.Message}");
                return tree.GetText().ToString();
            }
        }

        private (string[] ExternalContexts, HashSet<string> ExtraSutMethods) FindRelatedMethodsContext(
            SyntaxTree sutTree,
            string sutFilePath,
            string sutClassName,
            string methodName,
            int maxDepth)
        {
            var extraSutMethods = new HashSet<string>();
            if (maxDepth <= 0) return (Array.Empty<string>(), extraSutMethods);

            string cleanMethodName = methodName.Split('(')[0].Trim();
            string normalizedSutPath = string.IsNullOrEmpty(sutFilePath) ? "__SUT__" : sutFilePath;
            var sutRoot = sutTree.GetRoot();

            var sutTypeNode = sutRoot.DescendantNodes()
                .OfType<TypeDeclarationSyntax>()
                .FirstOrDefault(t => t.Identifier.Text == sutClassName)
                ?? sutRoot.DescendantNodes().OfType<TypeDeclarationSyntax>().FirstOrDefault();

            if (sutTypeNode == null) return (Array.Empty<string>(), extraSutMethods);

            var targetMethodNode = sutTypeNode.Members
                .OfType<MethodDeclarationSyntax>()
                .FirstOrDefault(m => m.Identifier.Text == cleanMethodName);

            if (targetMethodNode == null) return (Array.Empty<string>(), extraSutMethods);

            RegisterTree(normalizedSutPath, sutRoot);

            var queue = new Queue<(string TypeName, string MethodName, int Depth)>();
            var visited = new HashSet<(string TypeName, string MethodName)>
            {
                (sutTypeNode.Identifier.Text, cleanMethodName)
            };

            foreach (var call in ResolveCallsInMethod(targetMethodNode, sutTypeNode))
            {
                if (visited.Add(call))
                {
                    queue.Enqueue((call.TargetType, call.MethodName, 1));
                }
            }

            var methodsToKeepByFile = new Dictionary<string, (SyntaxNode Root, HashSet<string> Methods)>();

            while (queue.Count > 0)
            {
                var (typeName, calledMethodName, depth) = queue.Dequeue();

                if (!TryFindMethodDeclaration(typeName, calledMethodName, out var resolvedTypeInfo, out var resolvedMethodNode))
                    continue;

                string resolvedTypeName = resolvedTypeInfo.TypeNode.Identifier.Text;
                bool isSameFileOrType = resolvedTypeName == sutTypeNode.Identifier.Text ||
                                        string.Equals(resolvedTypeInfo.FilePath, normalizedSutPath, StringComparison.Ordinal);

                if (isSameFileOrType)
                {
                    if (calledMethodName != cleanMethodName)
                    {
                        extraSutMethods.Add(calledMethodName);
                    }
                }
                else
                {
                    if (!methodsToKeepByFile.TryGetValue(resolvedTypeInfo.FilePath, out var entry))
                    {
                        entry = (resolvedTypeInfo.Root, new HashSet<string>());
                        methodsToKeepByFile[resolvedTypeInfo.FilePath] = entry;
                    }
                    entry.Methods.Add(calledMethodName);
                }

                if (depth < maxDepth)
                {
                    foreach (var nestedCall in ResolveCallsInMethod(resolvedMethodNode, resolvedTypeInfo.TypeNode))
                    {
                        if (visited.Add(nestedCall))
                        {
                            queue.Enqueue((nestedCall.TargetType, nestedCall.MethodName, depth + 1));
                        }
                    }
                }
            }

            var relatedContexts = new List<string>();
            foreach (var kvp in methodsToKeepByFile)
            {
                string callerClass = Path.GetFileNameWithoutExtension(kvp.Key);
                var reducer = new SUTContextReducer(string.Empty, kvp.Value.Methods);
                var reducedExtRoot = reducer.Visit(kvp.Value.Root);

                relatedContexts.Add($"// External Dependency: {callerClass}\n{reducedExtRoot.ToFullString()}");
            }

            return (relatedContexts.ToArray(), extraSutMethods);
        }

        private void RegisterTree(string filePath, SyntaxNode root)
        {
            string normalizedPath = string.IsNullOrEmpty(filePath) ? "__SUT__" : filePath;

            if (_parsedTreesByPath.ContainsKey(normalizedPath))
            {
                foreach (var list in _typeIndex.Values)
                {
                    list.RemoveAll(i => string.Equals(i.FilePath, normalizedPath, StringComparison.Ordinal));
                }
            }

            _parsedTreesByPath[normalizedPath] = root;

            foreach (var typeDecl in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                string declaredName = typeDecl.Identifier.Text;
                if (!_typeIndex.TryGetValue(declaredName, out var list))
                {
                    list = new List<IndexedTypeInfo>();
                    _typeIndex[declaredName] = list;
                }
                list.Add(new IndexedTypeInfo { FilePath = normalizedPath, Root = root, TypeNode = typeDecl });
            }
        }

        private bool IsTypeDeclaredInProject(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return false;

            EnsureTypeIndexed(typeName);
            return _typeIndex.ContainsKey(typeName);
        }

        private void EnsureTypeIndexed(string typeName)
        {
            if (!_searchedTypeNames.Add(typeName))
                return;

            if (_projectScripts == null)
            {
                _projectScripts = AssetDatabase.FindAssets("t:MonoScript")
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .Where(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                    .Select(path => (Path: path, Content: File.ReadAllText(path, Encoding.UTF8)))
                    .ToList();
            }

            foreach (var (path, content) in _projectScripts)
            {
                if (!content.Contains(typeName))
                    continue;

                if (!_parsedTreesByPath.ContainsKey(path))
                {
                    SyntaxNode root = CSharpSyntaxTree.ParseText(content).GetRoot();
                    RegisterTree(path, root);
                }
            }
        }

        private List<(string TargetType, string MethodName)> ResolveCallsInMethod(
            MethodDeclarationSyntax methodNode,
            TypeDeclarationSyntax enclosingType)
        {
            var results = new List<(string TargetType, string MethodName)>();
            if (methodNode.Body == null && methodNode.ExpressionBody == null)
                return results;

            var symbolTypes = BuildSymbolTypeMap(methodNode, enclosingType);
            string enclosingTypeName = enclosingType.Identifier.Text;

            foreach (var invocation in methodNode.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (invocation.Expression is IdentifierNameSyntax directId)
                {
                    results.Add((enclosingTypeName, directId.Identifier.Text));
                    continue;
                }

                if (invocation.Expression is MemberAccessExpressionSyntax memberAccess)
                {
                    string calledMethod = memberAccess.Name.Identifier.Text;
                    string receiverType = ResolveExpressionType(memberAccess.Expression, symbolTypes, enclosingType);

                    if (!string.IsNullOrEmpty(receiverType))
                    {
                        results.Add((receiverType, calledMethod));
                    }
                }
            }

            return results;
        }

        private Dictionary<string, string> BuildSymbolTypeMap(
            MethodDeclarationSyntax methodNode,
            TypeDeclarationSyntax enclosingType)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var field in enclosingType.Members.OfType<FieldDeclarationSyntax>())
            {
                string typeName = ExtractSimpleTypeName(field.Declaration.Type);
                if (string.IsNullOrEmpty(typeName)) continue;

                foreach (var variable in field.Declaration.Variables)
                {
                    map[variable.Identifier.Text] = typeName;
                }
            }

            foreach (var prop in enclosingType.Members.OfType<PropertyDeclarationSyntax>())
            {
                string typeName = ExtractSimpleTypeName(prop.Type);
                if (!string.IsNullOrEmpty(typeName))
                {
                    map[prop.Identifier.Text] = typeName;
                }
            }

            foreach (var param in methodNode.ParameterList.Parameters)
            {
                string typeName = ExtractSimpleTypeName(param.Type);
                if (!string.IsNullOrEmpty(typeName))
                {
                    map[param.Identifier.Text] = typeName;
                }
            }

            foreach (var localDecl in methodNode.DescendantNodes().OfType<VariableDeclarationSyntax>())
            {
                string declaredType = ExtractSimpleTypeName(localDecl.Type);

                foreach (var variable in localDecl.Variables)
                {
                    string resolvedType = declaredType;
                    if ((string.IsNullOrEmpty(resolvedType) || resolvedType == "var") && variable.Initializer != null)
                    {
                        resolvedType = ResolveExpressionType(variable.Initializer.Value, map, enclosingType);
                    }

                    if (!string.IsNullOrEmpty(resolvedType) && resolvedType != "var")
                    {
                        map[variable.Identifier.Text] = resolvedType;
                    }
                }
            }

            return map;
        }

        private string ResolveExpressionType(
            ExpressionSyntax expr,
            Dictionary<string, string> symbolTypes,
            TypeDeclarationSyntax enclosingType)
        {
            if (expr == null) return null;

            switch (expr)
            {
                case ThisExpressionSyntax _:
                    return enclosingType.Identifier.Text;

                case BaseExpressionSyntax _:
                    return GetBaseTypeName(enclosingType);

                case IdentifierNameSyntax id:
                    string name = id.Identifier.Text;
                    if (symbolTypes.TryGetValue(name, out string varType))
                        return varType;
                    if (IsTypeDeclaredInProject(name))
                        return name;
                    return null;

                case ObjectCreationExpressionSyntax creation:
                    return ExtractSimpleTypeName(creation.Type);

                case CastExpressionSyntax cast:
                    return ExtractSimpleTypeName(cast.Type);

                case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AsExpression):
                    return ExtractSimpleTypeName(binary.Right as TypeSyntax);

                case ParenthesizedExpressionSyntax paren:
                    return ResolveExpressionType(paren.Expression, symbolTypes, enclosingType);

                case InvocationExpressionSyntax inv:
                    GenericNameSyntax genericName = inv.Expression as GenericNameSyntax
                        ?? (inv.Expression as MemberAccessExpressionSyntax)?.Name as GenericNameSyntax;

                    if (genericName != null && genericName.TypeArgumentList.Arguments.Count == 1)
                    {
                        string genericArgType = ExtractSimpleTypeName(genericName.TypeArgumentList.Arguments[0]);
                        if (IsTypeDeclaredInProject(genericArgType))
                            return genericArgType;
                    }

                    string innerMethodName = null;
                    string innerOwnerType = null;

                    if (inv.Expression is IdentifierNameSyntax innerDirect)
                    {
                        innerMethodName = innerDirect.Identifier.Text;
                        innerOwnerType = enclosingType.Identifier.Text;
                    }
                    else if (inv.Expression is MemberAccessExpressionSyntax innerMember)
                    {
                        innerMethodName = innerMember.Name.Identifier.Text;
                        innerOwnerType = ResolveExpressionType(innerMember.Expression, symbolTypes, enclosingType);
                    }

                    if (!string.IsNullOrEmpty(innerOwnerType) && !string.IsNullOrEmpty(innerMethodName) &&
                        TryFindMethodDeclaration(innerOwnerType, innerMethodName, out _, out var innerMethodDecl))
                    {
                        return ExtractSimpleTypeName(innerMethodDecl.ReturnType);
                    }

                    return null;

                case MemberAccessExpressionSyntax nestedMember:
                    string parentType = ResolveExpressionType(nestedMember.Expression, symbolTypes, enclosingType);
                    string memberName = nestedMember.Name.Identifier.Text;

                    if (!string.IsNullOrEmpty(parentType) && IsTypeDeclaredInProject(parentType) &&
                        _typeIndex.TryGetValue(parentType, out var parentTypes))
                    {
                        foreach (var info in parentTypes)
                        {
                            var field = info.TypeNode.Members.OfType<FieldDeclarationSyntax>()
                                .FirstOrDefault(f => f.Declaration.Variables.Any(v => v.Identifier.Text == memberName));
                            if (field != null) return ExtractSimpleTypeName(field.Declaration.Type);

                            var prop = info.TypeNode.Members.OfType<PropertyDeclarationSyntax>()
                                .FirstOrDefault(p => p.Identifier.Text == memberName);
                            if (prop != null) return ExtractSimpleTypeName(prop.Type);
                        }
                    }
                    return null;

                default:
                    return null;
            }
        }

        private bool TryFindMethodDeclaration(
            string typeName,
            string methodName,
            out IndexedTypeInfo foundTypeInfo,
            out MethodDeclarationSyntax foundMethod)
        {
            foundTypeInfo = null;
            foundMethod = null;

            var visitedTypes = new HashSet<string>(StringComparer.Ordinal);
            string currentType = typeName;

            while (!string.IsNullOrEmpty(currentType) && visitedTypes.Add(currentType))
            {
                EnsureTypeIndexed(currentType);
                if (!_typeIndex.TryGetValue(currentType, out var candidates))
                    break;

                string nextBaseType = null;
                foreach (var info in candidates)
                {
                    var match = info.TypeNode.Members
                        .OfType<MethodDeclarationSyntax>()
                        .FirstOrDefault(m => m.Identifier.Text == methodName && (m.Body != null || m.ExpressionBody != null));

                    if (match != null)
                    {
                        foundTypeInfo = info;
                        foundMethod = match;
                        return true;
                    }

                    nextBaseType ??= GetBaseTypeName(info.TypeNode);
                }

                currentType = nextBaseType;
            }

            return false;
        }

        private static string GetBaseTypeName(TypeDeclarationSyntax typeDecl)
        {
            if (typeDecl?.BaseList == null || typeDecl.BaseList.Types.Count == 0)
                return null;

            return ExtractSimpleTypeName(typeDecl.BaseList.Types[0].Type);
        }

        private static string ExtractSimpleTypeName(TypeSyntax typeSyntax)
        {
            if (typeSyntax == null) return null;

            switch (typeSyntax)
            {
                case IdentifierNameSyntax id:
                    return id.Identifier.Text;
                case GenericNameSyntax gen:
                    return gen.Identifier.Text;
                case QualifiedNameSyntax qual:
                    return ExtractSimpleTypeName(qual.Right);
                case NullableTypeSyntax nullable:
                    return ExtractSimpleTypeName(nullable.ElementType);
                case ArrayTypeSyntax array:
                    return ExtractSimpleTypeName(array.ElementType);
                default:
                    return null;
            }
        }
    }
}

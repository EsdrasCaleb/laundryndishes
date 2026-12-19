using System.Collections.Generic;
using LaundryNDishes.Core;
using UnityEditor;
using UnityEngine;

namespace LaundryNDishes.UI
{
    public static class ContextMenuActions
    {
        private const string ASSETS_MENU_PATH = "Assets/LnD Test Generation";
        private const string GAMEOBJECT_MENU_PATH = "GameObject/LnD Test Generation";

        [MenuItem(ASSETS_MENU_PATH, false, 1000)]
        [MenuItem(GAMEOBJECT_MENU_PATH, false, 10)]
        private static void OpenTestGeneratorHub()
        {
            // Agora extraímos tanto o script quanto o GameObject associado (se houver)
            List<(MonoScript script, GameObject sourceGo)> extractedData = ExtractScriptsWithContext();
            
            if (extractedData.Count > 0)
            {
                TestGeneratorHubWindow.OpenWindow(extractedData);
            }
            else
            {
                LnDLog.LogWarning("[LnD] Nenhum script C# válido foi encontrado na seleção atual.");
            }
        }

        [MenuItem(ASSETS_MENU_PATH, true)]
        [MenuItem(GAMEOBJECT_MENU_PATH, true)]
        private static bool OpenTestGeneratorHubValidation()
        {
            return HasValidScriptInSelection();
        }

        // Retorna uma lista de tuplas contendo o Script e o GameObject (contexto)
        private static List<(MonoScript script, GameObject sourceGo)> ExtractScriptsWithContext()
        {
            var result = new List<(MonoScript script, GameObject sourceGo)>();
            var seenScripts = new HashSet<MonoScript>(); // Para evitar abas duplicadas do mesmo script

            if (Selection.objects == null) return result;

            foreach (var obj in Selection.objects)
            {
                if (obj == null) continue;

                // 1. Arquivo de código C# (.cs) puro selecionado na aba Project
                if (obj is MonoScript script)
                {
                    if (seenScripts.Add(script)) result.Add((script, null));
                }
                // 2. Asset de ScriptableObject
                else if (obj is ScriptableObject so)
                {
                    var monoScript = MonoScript.FromScriptableObject(so);
                    if (monoScript != null && seenScripts.Add(monoScript))
                    {
                        result.Add((monoScript, null));
                    }
                }
                // 3. Prefab da janela Project ou GameObject da Hierarchy
                else if (obj is GameObject go)
                {
                    var monoBehaviours = go.GetComponentsInChildren<MonoBehaviour>(true);
                    foreach (var mb in monoBehaviours)
                    {
                        if (mb == null) continue;
                        
                        var monoScript = MonoScript.FromMonoBehaviour(mb);
                        if (monoScript != null && seenScripts.Add(monoScript))
                        {
                            // AQUI ESTÁ O SEGREDO: Passamos o mb.gameObject para saber exatamente a qual objeto o script pertence!
                            result.Add((monoScript, mb.gameObject));
                        }
                    }
                }
            }

            return result;
        }

        private static bool HasValidScriptInSelection()
        {
            // ... Mantenha o seu código original de validação aqui (já está correto) ...
            if (Selection.objects == null || Selection.objects.Length == 0) return false;
            foreach (var obj in Selection.objects)
            {
                if (obj == null) continue;
                if (obj is MonoScript) return true;
                if (obj is ScriptableObject so && MonoScript.FromScriptableObject(so) != null) return true;
                if (obj is GameObject go)
                {
                    string path = AssetDatabase.GetAssetPath(go);
                    if (!string.IsNullOrEmpty(path) && path.EndsWith(".prefab", System.StringComparison.OrdinalIgnoreCase)) return true;
                    var mb = go.GetComponentInChildren<MonoBehaviour>(true);
                    if (mb != null && MonoScript.FromMonoBehaviour(mb) != null) return true;
                }
            }
            return false;
        }
    }
}

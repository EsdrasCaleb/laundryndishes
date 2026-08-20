using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LaundryNDishes.UI
{
    public static class ContextMenuActions
    {
        private const string ASSETS_MENU_PATH = "Assets/LnD/Generate Automated Tests";
        private const string GAMEOBJECT_MENU_PATH = "GameObject/LnD/Generate Automated Tests";

        [MenuItem(ASSETS_MENU_PATH, false, 1000)]
        [MenuItem(GAMEOBJECT_MENU_PATH, false, 10)]
        private static void OpenTestGeneratorHub()
        {
            HashSet<MonoScript> extractedScripts = ExtractScriptsFromSelection();
            
            if (extractedScripts.Count > 0)
            {
                TestGeneratorHubWindow.OpenWindow(extractedScripts.ToList());
            }
            else
            {
                Debug.LogWarning("[LnD] Nenhum script C# válido foi encontrado na seleção atual.");
            }
        }

        [MenuItem(ASSETS_MENU_PATH, true)]
        [MenuItem(GAMEOBJECT_MENU_PATH, true)]
        private static bool OpenTestGeneratorHubValidation()
        {
            return HasValidScriptInSelection();
        }

        private static HashSet<MonoScript> ExtractScriptsFromSelection()
        {
            var scripts = new HashSet<MonoScript>();
            if (Selection.objects == null) return scripts;

            foreach (var obj in Selection.objects)
            {
                if (obj == null) continue;

                // 1. Arquivo de código C# (.cs)
                if (obj is MonoScript script)
                {
                    scripts.Add(script);
                }
                // 2. Asset de ScriptableObject
                else if (obj is ScriptableObject so)
                {
                    var monoScript = MonoScript.FromScriptableObject(so);
                    if (monoScript != null)
                    {
                        scripts.Add(monoScript);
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
                        if (monoScript != null)
                        {
                            scripts.Add(monoScript);
                        }
                    }
                }
            }

            return scripts;
        }

        private static bool HasValidScriptInSelection()
        {
            if (Selection.objects == null || Selection.objects.Length == 0) return false;

            foreach (var obj in Selection.objects)
            {
                if (obj == null) continue;

                // Valida se é um arquivo C# (.cs)
                if (obj is MonoScript) return true;
                
                // Valida se é um ScriptableObject com script de origem válido
                if (obj is ScriptableObject so && MonoScript.FromScriptableObject(so) != null) return true;

                // Valida se é um Prefab (.prefab) ou GameObject da Cena
                if (obj is GameObject go)
                {
                    string path = AssetDatabase.GetAssetPath(go);
                    
                    // Se for um arquivo .prefab no Project
                    if (!string.IsNullOrEmpty(path) && path.EndsWith(".prefab", System.StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    // Se for um GameObject na Hierarchy/Cena com MonoBehaviours
                    var mb = go.GetComponentInChildren<MonoBehaviour>(true);
                    if (mb != null && MonoScript.FromMonoBehaviour(mb) != null)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
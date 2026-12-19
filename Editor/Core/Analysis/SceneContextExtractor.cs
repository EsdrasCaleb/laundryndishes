using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LaundryNDishes.Core
{
    public class SceneContextExtractor
    {
        private const int MaxPrintedNodes = 80;
        private const int MaxFieldsPerComponent = 20;
        private const int MaxArrayPreviewItems = 4;

        private readonly Dictionary<string, string> _sceneCache = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _prefabCache = new Dictionary<string, string>();

        private readonly HashSet<string> _ignoredSummaryComponents = new HashSet<string>
        {
            "Transform",
            "RectTransform",
            "CanvasRenderer",
            "MeshFilter",
            "MeshRenderer",
            "SpriteRenderer",
            "AudioListener"
        };

        private readonly Regex _trailingNumberRegex = new Regex(@"\s*(\(\d+\)|\d+)$", RegexOptions.Compiled);

        public void ClearCache()
        {
            _sceneCache.Clear();
            _prefabCache.Clear();
        }

        public string ExtractSceneSnapshot(string scenePath, string focusObjectName = null, string sutTypeName = null)
        {
            if (string.IsNullOrWhiteSpace(scenePath))
                return null;

            string normalizedPath = scenePath.Replace("\\", "/");
            string cacheKey = $"{normalizedPath}|{focusObjectName}|{sutTypeName}";

            if (_sceneCache.TryGetValue(cacheKey, out string cached))
                return cached;

            if (!File.Exists(normalizedPath))
                return null;

            Scene existingScene = SceneManager.GetSceneByPath(normalizedPath);
            bool alreadyLoaded = existingScene.IsValid() && existingScene.isLoaded;
            Scene targetScene = existingScene;
            bool openedTemporarily = false;

            try
            {
                if (!alreadyLoaded)
                {
                    if (EditorApplication.isPlaying)
                    {
                        LnDLog.LogWarning($"[LnD] Não foi possível abrir '{normalizedPath}' para snapshot durante Play Mode.");
                        return null;
                    }

                    targetScene = EditorSceneManager.OpenScene(normalizedPath, OpenSceneMode.Additive);
                    openedTemporarily = targetScene.IsValid() && targetScene.isLoaded;
                }

                if (!targetScene.IsValid() || !targetScene.isLoaded)
                    return null;

                GameObject[] roots = targetScene.GetRootGameObjects();
                string header = $"SCENE SNAPSHOT: {Path.GetFileName(normalizedPath)}";
                string snapshot = BuildHierarchySnapshot(header, roots, focusObjectName, sutTypeName, isPrefabAsset: false);

                _sceneCache[cacheKey] = snapshot;
                return snapshot;
            }
            catch (Exception ex)
            {
                LnDLog.LogWarning($"[LnD] Falha ao extrair snapshot da cena '{normalizedPath}': {ex.Message}");
                return null;
            }
            finally
            {
                if (openedTemporarily && targetScene.IsValid() && targetScene.isLoaded)
                {
                    EditorSceneManager.CloseScene(targetScene, removeScene: true);
                }
            }
        }

        public string ExtractPrefabSnapshot(GameObject prefabAsset, string prefabPath, string focusObjectName = null, string sutTypeName = null)
        {
            string normalizedPath = !string.IsNullOrWhiteSpace(prefabPath)
                ? prefabPath.Replace("\\", "/")
                : (prefabAsset != null ? AssetDatabase.GetAssetPath(prefabAsset) : null);
            #if UNITY_6000_3_OR_NEWER
            string cacheKey = $"{normalizedPath}|{prefabAsset?.GetEntityId()}|{focusObjectName}|{sutTypeName}";
            #else
            string cacheKey = $"{normalizedPath}|{prefabAsset?.GetInstanceID()}|{focusObjectName}|{sutTypeName}";
            #endif
            if (_prefabCache.TryGetValue(cacheKey, out string cached))
                return cached;

            GameObject targetPrefab = prefabAsset;
            if (targetPrefab == null && !string.IsNullOrWhiteSpace(normalizedPath))
            {
                targetPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(normalizedPath);
            }

            if (targetPrefab == null)
                return null;

            string title = !string.IsNullOrWhiteSpace(normalizedPath)
                ? Path.GetFileName(normalizedPath)
                : targetPrefab.name;

            string snapshot = BuildHierarchySnapshot(
                $"PREFAB SNAPSHOT: {title}",
                new[] { targetPrefab },
                focusObjectName,
                sutTypeName,
                isPrefabAsset: true
            );

            _prefabCache[cacheKey] = snapshot;
            return snapshot;
        }

        private string BuildHierarchySnapshot(
            string header,
            GameObject[] roots,
            string focusObjectName,
            string sutTypeName,
            bool isPrefabAsset)
        {
            var primaryFocus = new HashSet<GameObject>();
            var allObjects = new List<GameObject>();

            foreach (var root in roots)
            {
                CollectObjects(root, allObjects);
            }

            foreach (var go in allObjects)
            {
                bool matchesName = !string.IsNullOrWhiteSpace(focusObjectName) &&
                                   string.Equals(go.name, focusObjectName, StringComparison.Ordinal);

                bool hasSutComponent = !string.IsNullOrWhiteSpace(sutTypeName) &&
                                       go.GetComponents<MonoBehaviour>()
                                         .Any(c => c != null && string.Equals(c.GetType().Name, sutTypeName, StringComparison.Ordinal));

                if (matchesName || hasSutComponent)
                {
                    primaryFocus.Add(go);
                }
            }

            // Expande também objetos referenciados diretamente pelos objetos em foco (profundidade 1)
            var detailedObjects = new HashSet<GameObject>(primaryFocus);
            foreach (var focusGo in primaryFocus)
            {
                CollectReferencedSceneObjects(focusGo, detailedObjects, isPrefabAsset);
            }

            // Garante que ancestrais de objetos em foco nunca sejam cortados pelo limite de nós
            var mustInclude = new HashSet<GameObject>(detailedObjects);
            foreach (var go in detailedObjects)
            {
                Transform parent = go.transform.parent;
                while (parent != null)
                {
                    mustInclude.Add(parent.gameObject);
                    parent = parent.parent;
                }
            }

            var sb = new StringBuilder();
            sb.AppendLine(header);

            int printedCount = 0;
            bool truncated = false;

            AppendSiblingGroup(sb, roots, 0, detailedObjects, mustInclude, isPrefabAsset, ref printedCount, ref truncated);

            if (truncated)
            {
                sb.AppendLine($"... (truncated after {MaxPrintedNodes} entries; focused objects and references are fully included above)");
            }

            return sb.ToString().TrimEnd();
        }

        private void CollectObjects(GameObject current, List<GameObject> accumulator)
        {
            if (current == null) return;
            accumulator.Add(current);

            Transform t = current.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                CollectObjects(t.GetChild(i).gameObject, accumulator);
            }
        }

        private void CollectReferencedSceneObjects(GameObject sourceGo, HashSet<GameObject> targetSet, bool isPrefabAsset)
        {
            var behaviours = sourceGo.GetComponents<MonoBehaviour>();
            foreach (var mb in behaviours)
            {
                if (mb == null || IsUnityBuiltInType(mb.GetType()))
                    continue;

                using (var so = new SerializedObject(mb))
                {
                    SerializedProperty prop = so.GetIterator();
                    bool enterChildren = true;
                    while (prop.NextVisible(enterChildren))
                    {
                        enterChildren = false;
                        if (prop.name == "m_Script") continue;

                        if (prop.propertyType == SerializedPropertyType.ObjectReference && prop.objectReferenceValue != null)
                        {
                            GameObject refGo = ExtractGameObjectFromReference(prop.objectReferenceValue);
                            if (refGo != null && (isPrefabAsset || refGo.scene.IsValid()))
                            {
                                targetSet.Add(refGo);
                            }
                        }
                    }
                }
            }
        }

        private void AppendSiblingGroup(
            StringBuilder sb,
            IList<GameObject> siblings,
            int depth,
            HashSet<GameObject> detailedObjects,
            HashSet<GameObject> mustInclude,
            bool isPrefabAsset,
            ref int printedCount,
            ref bool truncated)
        {
            string indent = new string(' ', depth * 2);

            // Agrupa folhas repetidas (ex.: Brick (1), Brick (2)...) que não estão em foco
            var groupedLeaves = new Dictionary<string, List<GameObject>>();
            var orderedEntries = new List<(GameObject single, string groupKey)>();

            foreach (var go in siblings)
            {
                if (go == null) continue;

                bool isLeaf = go.transform.childCount == 0;
                bool canGroup = isLeaf && !detailedObjects.Contains(go) && !mustInclude.Contains(go);

                if (canGroup)
                {
                    string key = BuildGroupingKey(go, isPrefabAsset);
                    if (!groupedLeaves.TryGetValue(key, out var list))
                    {
                        list = new List<GameObject>();
                        groupedLeaves[key] = list;
                        orderedEntries.Add((null, key));
                    }
                    list.Add(go);
                }
                else
                {
                    orderedEntries.Add((go, null));
                }
            }

            foreach (var entry in orderedEntries)
            {
                if (entry.groupKey != null)
                {
                    var group = groupedLeaves[entry.groupKey];
                    if (printedCount >= MaxPrintedNodes)
                    {
                        truncated = true;
                        continue;
                    }

                    printedCount++;
                    GameObject sample = group[0];
                    string displayName = group.Count > 1
                        ? $"{NormalizeGroupName(sample.name)} (x{group.Count})"
                        : sample.name;

                    sb.AppendLine($"{indent}- {FormatSummaryLine(sample, displayName, detailed: false, isPrefabAsset)}");
                    continue;
                }

                GameObject go = entry.single;
                bool isDetailed = detailedObjects.Contains(go);
                bool isRequired = mustInclude.Contains(go);

                if (printedCount >= MaxPrintedNodes && !isRequired)
                {
                    truncated = true;
                    continue;
                }

                printedCount++;
                sb.AppendLine($"{indent}- {FormatSummaryLine(go, go.name, isDetailed, isPrefabAsset)}");

                if (isDetailed)
                {
                    AppendDetailedComponents(sb, go, indent + "  ");
                }

                int childCount = go.transform.childCount;
                if (childCount > 0)
                {
                    var children = new List<GameObject>(childCount);
                    for (int i = 0; i < childCount; i++)
                    {
                        children.Add(go.transform.GetChild(i).gameObject);
                    }

                    AppendSiblingGroup(sb, children, depth + 1, detailedObjects, mustInclude, isPrefabAsset, ref printedCount, ref truncated);
                }
            }
        }

        private string FormatSummaryLine(GameObject go, string displayName, bool detailed, bool isPrefabAsset)
        {
            var meta = new List<string>
            {
                IsActiveForSnapshot(go, isPrefabAsset) ? "Active" : "Inactive"
            };

            if (detailed || !string.Equals(go.tag, "Untagged", StringComparison.Ordinal))
            {
                meta.Add($"Tag: {go.tag}");
            }

            string layerName = LayerMask.LayerToName(go.layer);
            if (detailed || (!string.IsNullOrEmpty(layerName) && layerName != "Default"))
            {
                meta.Add($"Layer: {(string.IsNullOrEmpty(layerName) ? go.layer.ToString() : layerName)}");
            }

            if (detailed)
            {
                Vector3 pos = go.transform.position;
                meta.Add($"Pos: ({Fmt(pos.x)}, {Fmt(pos.y)}, {Fmt(pos.z)})");
            }

            string line = $"{displayName} [{string.Join(", ", meta)}]";

            if (!detailed)
            {
                var compNames = GetSummaryComponentNames(go);
                if (compNames.Count > 0)
                {
                    line += $" ({string.Join(", ", compNames)})";
                }
            }

            return line;
        }

        private void AppendDetailedComponents(StringBuilder sb, GameObject go, string indent)
        {
            Component[] components = go.GetComponents<Component>();
            foreach (var comp in components)
            {
                if (comp == null)
                {
                    sb.AppendLine($"{indent}* <Missing Script>");
                    continue;
                }

                Type type = comp.GetType();
                if (_ignoredSummaryComponents.Contains(type.Name))
                    continue;

                if (comp is Rigidbody2D rb2d)
                {
                    sb.AppendLine($"{indent}* Rigidbody2D (bodyType: {rb2d.bodyType}, gravityScale: {Fmt(rb2d.gravityScale)}, simulated: {rb2d.simulated})");
                }
                else if (comp is Rigidbody rb3d)
                {
                    sb.AppendLine($"{indent}* Rigidbody (isKinematic: {rb3d.isKinematic}, useGravity: {rb3d.useGravity})");
                }
                else if (comp is Collider2D col2d)
                {
                    sb.AppendLine($"{indent}* {type.Name} (enabled: {col2d.enabled}, isTrigger: {col2d.isTrigger})");
                }
                else if (comp is Collider col3d)
                {
                    sb.AppendLine($"{indent}* {type.Name} (enabled: {col3d.enabled}, isTrigger: {col3d.isTrigger})");
                }
                else if (comp is MonoBehaviour mb && !IsUnityBuiltInType(type))
                {
                    string fields = ExtractSerializedFields(mb);
                    string state = mb.enabled ? "" : " [Disabled]";
                    sb.AppendLine(string.IsNullOrEmpty(fields)
                        ? $"{indent}* {type.Name}{state}"
                        : $"{indent}* {type.Name}{state} ({fields})");
                }
                else
                {
                    sb.AppendLine($"{indent}* {type.Name}");
                }
            }
        }

        private string ExtractSerializedFields(MonoBehaviour mb)
        {
            var entries = new List<string>();

            using (var so = new SerializedObject(mb))
            {
                SerializedProperty prop = so.GetIterator();
                bool enterChildren = true;

                while (prop.NextVisible(enterChildren) && entries.Count < MaxFieldsPerComponent)
                {
                    enterChildren = false;
                    if (prop.name == "m_Script") continue;

                    string formatted = FormatPropertyValue(prop);
                    if (formatted != null)
                    {
                        entries.Add($"{prop.name}: {formatted}");
                    }
                }
            }

            return string.Join(", ", entries);
        }

        private string FormatPropertyValue(SerializedProperty prop)
        {
            if (prop.isArray && prop.propertyType != SerializedPropertyType.String)
            {
                int size = prop.arraySize;
                if (size == 0) return "[]";

                int previewCount = Math.Min(size, MaxArrayPreviewItems);
                var items = new List<string>(previewCount);
                for (int i = 0; i < previewCount; i++)
                {
                    items.Add(FormatPropertyValue(prop.GetArrayElementAtIndex(i)) ?? "?");
                }

                string suffix = size > previewCount ? $", ... +{size - previewCount}" : "";
                return $"[{string.Join(", ", items)}{suffix}]";
            }

            switch (prop.propertyType)
            {
                case SerializedPropertyType.Integer:
                    return prop.intValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Boolean:
                    return prop.boolValue ? "true" : "false";
                case SerializedPropertyType.Float:
                    return Fmt(prop.floatValue);
                case SerializedPropertyType.String:
                    return $"\"{prop.stringValue}\"";
                case SerializedPropertyType.Enum:
                    return (prop.enumValueIndex >= 0 && prop.enumValueIndex < prop.enumDisplayNames.Length)
                        ? prop.enumDisplayNames[prop.enumValueIndex]
                        : prop.intValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Vector2:
                    Vector2 v2 = prop.vector2Value;
                    return $"({Fmt(v2.x)}, {Fmt(v2.y)})";
                case SerializedPropertyType.Vector3:
                    Vector3 v3 = prop.vector3Value;
                    return $"({Fmt(v3.x)}, {Fmt(v3.y)}, {Fmt(v3.z)})";
                case SerializedPropertyType.ObjectReference:
                    return FormatObjectReference(prop.objectReferenceValue);
                default:
                    return null;
            }
        }

        private string FormatObjectReference(UnityEngine.Object obj)
        {
            if (obj == null) return "<null>";
            if (obj is Component comp) return $"{comp.gameObject.name}/{comp.GetType().Name}";
            if (obj is GameObject go) return $"{go.name} (GameObject)";
            return $"{obj.name} ({obj.GetType().Name})";
        }

        private GameObject ExtractGameObjectFromReference(UnityEngine.Object obj)
        {
            if (obj is GameObject go) return go;
            if (obj is Component comp) return comp.gameObject;
            return null;
        }

        private List<string> GetSummaryComponentNames(GameObject go)
        {
            var names = new List<string>();
            foreach (var comp in go.GetComponents<Component>())
            {
                if (comp == null) continue;
                string typeName = comp.GetType().Name;
                if (_ignoredSummaryComponents.Contains(typeName)) continue;

                if (comp is Collider2D col2d && col2d.isTrigger)
                    names.Add($"{typeName}[Trigger]");
                else if (comp is Collider col3d && col3d.isTrigger)
                    names.Add($"{typeName}[Trigger]");
                else
                    names.Add(typeName);
            }
            return names;
        }

        private string BuildGroupingKey(GameObject go, bool isPrefabAsset)
        {
            string baseName = NormalizeGroupName(go.name);
            string comps = string.Join(",", GetSummaryComponentNames(go));
            return $"{baseName}|{IsActiveForSnapshot(go, isPrefabAsset)}|{go.tag}|{go.layer}|{comps}";
        }

        private string NormalizeGroupName(string name)
        {
            string stripped = _trailingNumberRegex.Replace(name, "").Trim();
            return string.IsNullOrEmpty(stripped) ? name : stripped;
        }

        private bool IsActiveForSnapshot(GameObject go, bool isPrefabAsset)
        {
            if (!isPrefabAsset)
                return go.activeInHierarchy;

            Transform current = go.transform;
            while (current != null)
            {
                if (!current.gameObject.activeSelf)
                    return false;
                current = current.parent;
            }
            return true;
        }

        private bool IsUnityBuiltInType(Type type)
        {
            string ns = type.Namespace;
            if (string.IsNullOrEmpty(ns)) return false;

            return ns.StartsWith("UnityEngine", StringComparison.Ordinal) ||
                   ns.StartsWith("TMPro", StringComparison.Ordinal) ||
                   ns.StartsWith("Unity.", StringComparison.Ordinal);
        }

        private string Fmt(float value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}

using System;
using UnityEditor;
using UnityEngine;

namespace LaundryNDishes.Core
{
    /// <summary>
    /// Referência serializável para um GameObject de cena que pode ser salva dentro de um ScriptableObject
    /// sem virar null quando a cena fecha ou recarrega.
    /// </summary>
    [Serializable]
    public struct SceneObjectReference : IEquatable<SceneObjectReference>
    {
        public string GlobalObjectIdString;
        public string ObjectName;
        public string HierarchyPath;

        public bool HasValue =>
            !string.IsNullOrEmpty(GlobalObjectIdString) ||
            !string.IsNullOrEmpty(HierarchyPath) ||
            !string.IsNullOrEmpty(ObjectName);

        public static SceneObjectReference Empty => default;

        public static SceneObjectReference FromGameObject(GameObject go)
        {
            if (go == null) return Empty;

            string globalId = string.Empty;
            var id = GlobalObjectId.GetGlobalObjectIdSlow(go);
            if (id.identifierType != 0)
            {
                globalId = id.ToString();
            }

            return new SceneObjectReference
            {
                GlobalObjectIdString = globalId,
                ObjectName = go.name,
                HierarchyPath = GetHierarchyPath(go.transform)
            };
        }

        public GameObject TryResolve()
        {
            if (!string.IsNullOrEmpty(GlobalObjectIdString) &&
                GlobalObjectId.TryParse(GlobalObjectIdString, out GlobalObjectId parsedId))
            {
                return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsedId) as GameObject;
            }

            return null;
        }

        public bool Matches(GameObject go)
        {
            if (go == null) return !HasValue;
            if (!HasValue) return false;

            return Equals(FromGameObject(go));
        }

        public bool Equals(SceneObjectReference other)
        {
            if (!HasValue && !other.HasValue) return true;
            if (HasValue != other.HasValue) return false;

            if (!string.IsNullOrEmpty(GlobalObjectIdString) &&
                !string.IsNullOrEmpty(other.GlobalObjectIdString))
            {
                return string.Equals(GlobalObjectIdString, other.GlobalObjectIdString, StringComparison.Ordinal);
            }

            if (!string.IsNullOrEmpty(HierarchyPath) && !string.IsNullOrEmpty(other.HierarchyPath))
            {
                return string.Equals(HierarchyPath, other.HierarchyPath, StringComparison.Ordinal);
            }

            return string.Equals(ObjectName, other.ObjectName, StringComparison.Ordinal);
        }

        public override bool Equals(object obj) => obj is SceneObjectReference other && Equals(other);

        public override int GetHashCode()
        {
            if (!string.IsNullOrEmpty(GlobalObjectIdString)) return GlobalObjectIdString.GetHashCode();
            if (!string.IsNullOrEmpty(HierarchyPath)) return HierarchyPath.GetHashCode();
            return ObjectName != null ? ObjectName.GetHashCode() : 0;
        }

        public override string ToString()
        {
            if (!string.IsNullOrEmpty(HierarchyPath)) return HierarchyPath;
            return ObjectName ?? string.Empty;
        }

        private static string GetHierarchyPath(Transform transform)
        {
            if (transform == null) return string.Empty;

            string path = transform.name;
            Transform current = transform.parent;
            while (current != null)
            {
                path = current.name + "/" + path;
                current = current.parent;
            }
            return path;
        }
    }
}

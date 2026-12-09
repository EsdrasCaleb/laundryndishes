using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace LaundryNDishes.Core
{
    [Serializable]
    public class ClassTestGroup
    {
        [Tooltip("O script (classe) alvo dos testes.")]
        public MonoScript TargetScript;

        [Tooltip("Grupos de testes separados por método desta classe.")]
        public List<MethodTestGroup> Methods = new List<MethodTestGroup>();

        public string ClassName => TargetScript != null ? TargetScript.name : "(Missing Script)";

        public ClassTestGroup() { }

        public ClassTestGroup(MonoScript targetScript)
        {
            TargetScript = targetScript;
            Methods = new List<MethodTestGroup>();
        }
    }
}
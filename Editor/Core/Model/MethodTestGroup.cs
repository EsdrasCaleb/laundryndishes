using System;
using System.Collections.Generic;
using UnityEngine;

namespace LaundryNDishes.Core
{
    [Serializable]
    public class MethodTestGroup
    {
        [SerializeField]
        [Tooltip("Nome do método alvo sendo testado (somente leitura).")]
        private string _methodName;

        public string MethodName => _methodName;

        [TextArea(2, 4)]
        [Tooltip("Descrição da intenção do método. Editável pelo usuário.")]
        public string Intention;

        [Tooltip("Testes gerados para este método, diferenciados por test case / prefab / cena / objeto.")]
        public List<GeneratedTestData> GeneratedTests = new List<GeneratedTestData>();

        public MethodTestGroup() { }

        public MethodTestGroup(string methodName, string intention = "")
        {
            _methodName = methodName;
            Intention = intention;
            GeneratedTests = new List<GeneratedTestData>();
        }
    }
}
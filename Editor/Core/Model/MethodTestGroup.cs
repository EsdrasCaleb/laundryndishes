using System;
using System.Collections.Generic;
using System.Linq;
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

        [Tooltip("Momento (UTC ms) em que a geração completa/intenção deste método foi concluída.")]
        public long GeneratedAtUtcMs;

        [Tooltip("Indica que o SUT foi modificado após a geração e os testes podem estar desatualizados.")]
        public bool IsPossiblyOutdated;

        [Tooltip("Momento (UTC ms) da última modificação detectada no SUT.")]
        public long LastSutModifiedUtcMs;

        [Tooltip("Testes gerados para este método, diferenciados por test case / prefab / cena / objeto.")]
        public List<GeneratedTestData> GeneratedTests = new List<GeneratedTestData>();

        public bool HasExecutedAllSinceSutUpdate =>
            GeneratedTests != null &&
            GeneratedTests.Count > 0 &&
            GeneratedTests.All(t => t.LastExecutionUtcMs > 0 && t.LastExecutionUtcMs >= LastSutModifiedUtcMs);

        public bool HasFailedTests =>
            GeneratedTests != null &&
            GeneratedTests.Any(t => t.IndividualTests != null &&
                                    t.IndividualTests.Any(it => it.Status == SingleTestStatus.Failed));

        public MethodTestGroup() { }

        public MethodTestGroup(string methodName, string intention = "")
        {
            _methodName = methodName;
            Intention = intention;
            GeneratedAtUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            GeneratedTests = new List<GeneratedTestData>();
        }

        public void MarkPossiblyOutdated(long sutMtimeUtcMs = 0)
        {
            IsPossiblyOutdated = true;
            long modifiedUtcMs = sutMtimeUtcMs > 0
                ? sutMtimeUtcMs
                : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            LastSutModifiedUtcMs = Math.Max(LastSutModifiedUtcMs, modifiedUtcMs);
        }

        public void MarkFreshlyGenerated(long sutMtimeUtcMs = 0, bool preservePossiblyOutdated = false)
        {
            GeneratedAtUtcMs = Math.Max(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), sutMtimeUtcMs);
            LastSutModifiedUtcMs = Math.Max(LastSutModifiedUtcMs, sutMtimeUtcMs);
            if (!preservePossiblyOutdated)
                IsPossiblyOutdated = false;
        }
    }
}
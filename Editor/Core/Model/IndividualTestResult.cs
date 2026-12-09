using System;
using UnityEngine;

namespace LaundryNDishes.Core
{
    public enum SingleTestStatus
    {
        Unknown,
        Passed,
        Failed,
        Inconclusive,
        Skipped
    }

    [Serializable]
    public class IndividualTestResult
    {
        public string TestCase;
        public string MethodName; // Nome curto do método de teste
        public string FullName; // Caminho completo pro Runner achar (ex: "Namespace.Classe.Testa_Lavar_Prato_N")
        public SingleTestStatus Status;

        [Tooltip("Tracks whether this test has ever passed. Used to detect regressions when a previously passing test now fails.")]
        public bool hasPassedBefore;

        private DateTime _generatedTime;
    }
}
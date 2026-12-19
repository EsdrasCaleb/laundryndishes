using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JetBrains.Annotations;
using UnityEditor;
using UnityEngine;

namespace LaundryNDishes.Core
{
    [Serializable]
    public class GeneratedTestData
    {
        [HideInInspector]
        public string GeneratedTestFilePath;

        [Tooltip("O script alvo (SUT) que este teste verifica.")]
        public MonoScript TargetScript;

        [Tooltip("O nome do método alvo (SUT) sendo testado.")]
        public string SutMethod;

        [Tooltip("O arquivo de script de teste que foi gerado.")]
        public MonoScript GeneratedTestScript;

        [Tooltip("Define se o teste roda em EditMode (C# puro) ou PlayMode.")]
        public bool IsEditMode;

        [Tooltip("Definição estruturada do Test Case (pode ser gerada pela IA ou criada manualmente).")]
        public TestCaseData testCase = new TestCaseData();

        [Tooltip("Prefab asset relacionado a este teste.")] [CanBeNull]
        public GameObject relatedPrefab;

        [Tooltip("SceneAsset relacionado a este teste.")] [CanBeNull]
        public SceneAsset relatedScene;

        [Tooltip("Referência persistível ao GameObject de cena relacionado a este teste.")]
        public SceneObjectReference relatedObject;
        [Tooltip("Momento (UTC ms) da última execução deste teste.")]
        public long LastExecutionUtcMs;

        [Tooltip("Momento (UTC ms) da última modificação detectada no arquivo de teste.")]
        public long LastTestModifiedUtcMs;

        public bool HasAnyFailure =>
            IndividualTests != null && IndividualTests.Any(it => it != null && it.Status == SingleTestStatus.Failed);

        public bool PendingAutoRun;
        public int numberOfTests => IndividualTests != null ? IndividualTests.Count : 0;
        public int passedTestCount => IndividualTests != null
            ? IndividualTests.Count(test => test.Status == SingleTestStatus.Passed)
            : 0;

        public bool HasValidTest =>
            GeneratedTestScript != null ||
            (!string.IsNullOrEmpty(GeneratedTestFilePath) && File.Exists(GeneratedTestFilePath));

        [Tooltip("Indica se este teste já foi executado na rodada atual.")]
        public bool WasExecuted;

        public List<IndividualTestResult> IndividualTests = new List<IndividualTestResult>();

        public GeneratedTestData() { }

        public GeneratedTestData(
            MonoScript script,
            string sutMethod,
            MonoScript generatedTestScript = null,
            bool isEditMode = false,
            TestCaseData testCase = null,
            GameObject relatedPrefab = null,
            SceneAsset relatedScene = null,
            GameObject relatedObject = null)
        {
            TargetScript = script;
            SutMethod = sutMethod;
            GeneratedTestScript = generatedTestScript;
            IsEditMode = isEditMode;
            this.testCase = testCase != null ? testCase.Clone() : new TestCaseData();
            this.relatedPrefab = relatedPrefab;
            this.relatedScene = relatedScene;
            this.relatedObject = SceneObjectReference.FromGameObject(relatedObject);
        }

        public bool MatchesContext(
            TestCaseData targetTestCase,
            GameObject prefab,
            SceneAsset scene,
            GameObject sceneObject,
            bool matchAnyTestCaseWhenNull = false)
        {
            bool targetHasContent = targetTestCase != null && targetTestCase.HasContent;
            bool currentHasContent = testCase != null && testCase.HasContent;

            bool testCaseMatches;
            if (!targetHasContent)
            {
                testCaseMatches = matchAnyTestCaseWhenNull || !currentHasContent;
            }
            else
            {
                testCaseMatches = currentHasContent && testCase.Matches(targetTestCase);
            }

            if (!testCaseMatches) return false;
            if (relatedPrefab != prefab) return false;
            if (relatedScene != scene) return false;
            if (!relatedObject.Matches(sceneObject)) return false;

            return true;
        }
    }
}

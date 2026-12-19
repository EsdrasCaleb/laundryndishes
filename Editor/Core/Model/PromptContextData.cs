using System;
using UnityEditor;
using UnityEngine;

namespace LaundryNDishes.Core
{
    [Serializable]
    public class PromptContextData
    {
        // --- Informações do Código em Teste (SUT) ---
        public string SutClass { get; set; }
        public string SutClassName { get; set; }
        public string TargetMethod { get; set; }

        // --- Flags de Arquitetura ---
        public bool IsPureCSharp { get; set; }
        public bool IsUnityLifecycle { get; set; }
        public bool UseInputManager { get; set; }

        // --- Referências Diretas (ponteiros usados na execução e no TestDatabase) ---
        public SceneAsset RelatedScene { get; set; }
        public GameObject RelatedPrefab { get; set; }
        public GameObject RelatedObject { get; set; }

        // --- Strings derivadas sob demanda para o PromptBuilder ---
        private string _associatedScene;
        private string _associatedObject;
        private string _associatedPrefab;

        public string AssociatedScene
        {
            get => !string.IsNullOrEmpty(_associatedScene)
                ? _associatedScene
                : (RelatedScene != null ? AssetDatabase.GetAssetPath(RelatedScene) : null);
            set => _associatedScene = value;
        }

        public string AssociatedObject
        {
            get => !string.IsNullOrEmpty(_associatedObject)
                ? _associatedObject
                : (RelatedObject != null ? RelatedObject.name : null);
            set => _associatedObject = value;
        }

        public string AssociatedPrefab
        {
            get => !string.IsNullOrEmpty(_associatedPrefab)
                ? _associatedPrefab
                : (RelatedPrefab != null ? AssetDatabase.GetAssetPath(RelatedPrefab) : null);
            set => _associatedPrefab = value;
        }

        public string[] ScriptablesParams { get; set; }

        // --- Contexto Expandido ---
        public string[] EnhancedContext { get; set; }
        public string SceneSnapshot { get; set; }
        public string PrefabSnapshot { get; set; }

        // --- Dados Dinâmicos da Pipeline de LLM ---
        public string Intention { get; set; }
        public string Code { get; set; }
        public string Errors { get; set; }
        public string Extra { get; set; }
        public TestCaseData CurrentTestCase { get; set; }
        public string ExistingTestCasesJson { get; set; }
        public string Improvements { get; set; }

        public string GetTestCaseKey()
        {
            if (CurrentTestCase == null) return null;

            if (!string.IsNullOrWhiteSpace(CurrentTestCase.id) && !string.IsNullOrWhiteSpace(CurrentTestCase.title))
                return $"[{CurrentTestCase.id}] {CurrentTestCase.title}";

            return !string.IsNullOrWhiteSpace(CurrentTestCase.id)
                ? CurrentTestCase.id
                : CurrentTestCase.title;
        }

        public PromptContextData Clone()
        {
            return new PromptContextData
            {
                SutClass = SutClass,
                SutClassName = SutClassName,
                TargetMethod = TargetMethod,
                IsPureCSharp = IsPureCSharp,
                IsUnityLifecycle = IsUnityLifecycle,
                UseInputManager = UseInputManager,
                RelatedScene = RelatedScene,
                RelatedPrefab = RelatedPrefab,
                RelatedObject = RelatedObject,
                _associatedScene = _associatedScene,
                _associatedObject = _associatedObject,
                _associatedPrefab = _associatedPrefab,
                ScriptablesParams = ScriptablesParams != null ? (string[])ScriptablesParams.Clone() : null,
                Intention = Intention,
                EnhancedContext = EnhancedContext != null ? (string[])EnhancedContext.Clone() : null,
                SceneSnapshot = SceneSnapshot,
                PrefabSnapshot = PrefabSnapshot,                Code = Code,
                Errors = Errors,
                Extra = Extra,
                CurrentTestCase = CurrentTestCase != null ? CurrentTestCase.Clone() : null,
                ExistingTestCasesJson = ExistingTestCasesJson,
                Improvements = Improvements
            };
        }
    }
}

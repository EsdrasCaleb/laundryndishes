using System;

namespace LaundryNDishes.Core
{
    [Serializable]
    public class PromptContextData
    {
        // --- Informações do Código em Teste (SUT) ---
        public string SutClass { get; set; }
        public string TargetMethod { get; set; }
        
        // --- Flags de Arquitetura ---
        public bool IsPureCSharp { get; set; }
        public bool IsUnityLifecycle { get; set; } // Anterioremente behavior
        public bool UseInputManager { get; set; }
        
        // --- Contexto da Cena e Prefabs ---
        public string AssociatedScene { get; set; }
        public string AssociatedObject{ get; set; }
        public string AssociatedPrefab { get; set; }
        public string[] ScriptablesParams { get; set; }
        
        // --- Contexto Expandido ---
        public string[] EnhancedContext { get; set; } // Métodos e classes externas com até N profundidades

        // --- Dados Dinâmicos da Pipeline de LLM ---
        public string Intention { get; set; }
        public string Code { get; set; }
        public string Errors { get; set; }
        public string Extra { get; set; }
        public string CurrentTestCase { get; set; } 
    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine; // Necessário para MonoScript

//TODO refatorar em duas estruras uma para guardar o metodo e sua itenção e outra para a  teste suite com test cases e associated objects
namespace LaundryNDishes.Core
{

    [Serializable] // Essencial para que a Unity possa salvar essa classe dentro de um ScriptableObject
    public class GeneratedTestData
    {
        [Tooltip("O script que foi alvo da geração de testes.")]
        public MonoScript TargetScript;

        [Tooltip("O método (System Under Test) para o qual o teste foi gerado.")]
        public string SutMethod;

        [HideInInspector]
        public string GeneratedTestFilePath;

        [Tooltip("O arquivo de script de teste que foi gerado. A referência não quebra se o arquivo for renomeado.")]
        public MonoScript GeneratedTestScript;
        
        [Tooltip("Test Type.")]
        public TestType type;

        public int numberOfTests => IndividualTests.Count;
        public int passedTestCount => IndividualTests.Count(test => test.Status == SingleTestStatus.Passed);

        [Tooltip("Indica se este teste já foi executado na rodada atual.")]
        public bool WasExecuted;

        public List<IndividualTestResult> IndividualTests = new List<IndividualTestResult>();

        public GeneratedTestData(MonoScript script, string sutMethod, TestType type)
            : this(script, sutMethod, type, null, false)
        {
        }

        public GeneratedTestData(MonoScript script, string sutMethod, TestType testType, MonoScript generatedTestScript, bool passedInLastExecution)
        {
            TargetScript = script;
            SutMethod = sutMethod;
            type = testType;
            GeneratedTestScript = generatedTestScript;
        }
    }
}

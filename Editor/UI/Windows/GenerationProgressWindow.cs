using System.Collections.Generic;
using LaundryNDishes.Core;
using UnityEditor;
using UnityEngine;

namespace LaundryNDishes.UI
{
    public class GenerationProgressWindow : EditorWindow
    {
        private UnitTestGenerator _generator;
        private UnitTestGenerator.GeneratingStep _lastDisplayedStep = UnitTestGenerator.GeneratingStep.Idle;
        private bool _hasHandledCompletion;

        // Serializados para não sumirem caso ocorra um Domain Reload enquanto um erro está na tela
        [SerializeField] private List<string> _logMessages = new List<string>();
        [SerializeField] private string _finalMessage = null;
        [SerializeField] private bool _hasFinishedWithError = false;

        private Vector2 _scrollPosition;

        public void StartMonitoring(UnitTestGenerator generator)
        {
            UnsubscribeGenerator();

            _generator = generator;
            _logMessages.Clear();
            _lastDisplayedStep = UnitTestGenerator.GeneratingStep.Idle;
            _finalMessage = null;
            _hasFinishedWithError = false;
            _hasHandledCompletion = false;

            if (_generator != null)
            {
                _generator.OnProgressLog += HandleProgressLog;
            }
        }

        private void HandleProgressLog(string message)
        {
            _logMessages.Add(message);
            _scrollPosition.y = float.MaxValue;
            Repaint();
        }

        void OnGUI()
        {
            if (_generator == null && !_hasFinishedWithError)
            {
                EditorGUILayout.LabelField("Aguardando o início da geração de um teste...");
                return;
            }

            if (_generator != null)
            {
                EditorGUILayout.LabelField("Geração de Teste em Progresso", EditorStyles.boldLabel);
                EditorGUILayout.Space();

                EditorGUILayout.LabelField("Estado Atual:", _generator.CurrentStep.ToString());

                float progress = _generator.MethodProgress;
                if (_generator.CurrentStep != UnitTestGenerator.GeneratingStep.Finished)
                    progress = Mathf.Min(progress, 0.99f);
                EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(), progress, $"{Mathf.RoundToInt(progress * 100)}%");
                if (_generator.TotalTestCases > 0 && _generator.CurrentTestCaseIndex > 0)
                    EditorGUILayout.LabelField($"Test Case {_generator.CurrentTestCaseIndex}/{_generator.TotalTestCases}: {_generator.CurrentTestCaseLabel}");
                EditorGUILayout.Space();
            }
            else if (_hasFinishedWithError)
            {
                EditorGUILayout.LabelField("Falha na Geração de Teste", EditorStyles.boldLabel);
                EditorGUILayout.Space();
            }

            EditorGUILayout.LabelField("Log de Atividades:", EditorStyles.boldLabel);
            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition, GUILayout.ExpandHeight(true));
            {
                foreach (var message in _logMessages)
                {
                    EditorGUILayout.LabelField(message, EditorStyles.wordWrappedLabel);
                }
            }
            EditorGUILayout.EndScrollView();

            if (_hasFinishedWithError && !string.IsNullOrEmpty(_finalMessage))
            {
                EditorGUILayout.Space();
                EditorGUILayout.HelpBox(_finalMessage, MessageType.Error);

                if (GUILayout.Button("Fechar"))
                {
                    Close();
                }
            }
        }

        void Update()
        {
            if (_generator == null) return;

            if (_generator.CurrentStep != _lastDisplayedStep)
            {
                _lastDisplayedStep = _generator.CurrentStep;
                Repaint();
            }

            if (_generator.CurrentStep == UnitTestGenerator.GeneratingStep.Finished && !_hasHandledCompletion)
            {
                bool succeeded = !string.IsNullOrEmpty(_generator.GeneratedTestCode);
                string defaultMessage = succeeded
                    ? "Teste gerado e salvo com sucesso!"
                    : "A geração finalizou com falha. Verifique o log acima e o Console.";

                Complete(succeeded, defaultMessage);
            }
        }

        /// <summary>
        /// Finaliza explicitamente o monitoramento informando se houve sucesso ou erro.
        /// </summary>
        public void ShowFinishedMessage(string message, bool success)
        {
            Complete(success, message);
        }

        /// <summary>
        /// Sobrecarga compatível com chamadas existentes (infere sucesso pelo código gerado).
        /// </summary>
        public void ShowFinishedMessage(string message)
        {
            bool succeeded = _generator != null && !string.IsNullOrEmpty(_generator.GeneratedTestCode);
            Complete(succeeded, message);
        }

        private void Complete(bool success, string message)
        {
            if (_hasHandledCompletion) return;
            _hasHandledCompletion = true;

            UnsubscribeGenerator();

            if (success)
            {
                LnDLog.Log($"[LnD] {message}");
                OpenTestDatabase();

                // delayCall evita conflito caso Complete seja disparado durante Update/OnGUI
                EditorApplication.delayCall += () =>
                {
                    if (this != null) Close();
                };
            }
            else
            {
                LnDLog.LogWarning($"[LnD] {message}");
                _hasFinishedWithError = true;
                _finalMessage = message;
                _logMessages.Add("--------------------");
                _logMessages.Add(message);
                _scrollPosition.y = float.MaxValue;
                Repaint();
            }
        }

        private void OpenTestDatabase()
        {
            var db = TestDatabase.Instance;
            if (db == null) return;

            // Seleciona o ScriptableObject no Inspector e destaca no Project (persiste após Domain Reload)
            Selection.activeObject = db;
            EditorGUIUtility.PingObject(db);
            
        }

        private void UnsubscribeGenerator()
        {
            if (_generator != null)
            {
                _generator.OnProgressLog -= HandleProgressLog;
                _generator = null;
            }
        }

        void OnDestroy()
        {
            UnsubscribeGenerator();
        }
    }
}
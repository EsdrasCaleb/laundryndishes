using UnityEditor;
using UnityEngine;
using LaundryNDishes.Core;

namespace LaundryNDishes.UI
{
    public class LnDTermsWindow : EditorWindow
    {
        //[MenuItem("Window/Laundry & Dishes/Research Terms & Consent")]
        public static void ShowWindow()
        {
            var window = GetWindow<LnDTermsWindow>(true, "Research Consent Form (RCLE)", true);
            window.minSize = new Vector2(500, 620);
            window.maxSize = new Vector2(650, 750);
            window.Show();
        }

        private void OnGUI()
        {
            var config = LnDConfig.instance;

            // Configuração de estilos
            GUIStyle titleStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 14,
                margin = new RectOffset(0, 0, 10, 10)
            };

            GUIStyle sectionHeaderStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 12,
                margin = new RectOffset(0, 0, 12, 4)
            };

            GUIStyle textStyle = new GUIStyle(EditorStyles.wordWrappedLabel)
            {
                fontSize = 11,
                richText = true
            };

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.Space(10);

            // Container Centralizado
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            EditorGUILayout.BeginVertical(GUILayout.Width(480));

            // Cabeçalho
            EditorGUILayout.LabelField("LAUNDRY & DISHES – Academic Research", titleStyle);
            EditorGUILayout.Space(5);

            // Introdução
            string introText =
                "This plugin is part of an academic research project conducted by the " +
                "Federal University of Rio Grande do Norte (UFRN), Brazil.\n\n" +
                "If you choose to participate, the plugin will begin recording anonymous telemetry related to its usage. " +
                "These data may be shared with the research team only with your explicit consent.";
            EditorGUILayout.LabelField(introText, textStyle);

            // Informações Coletadas
            EditorGUILayout.LabelField("Collected information", sectionHeaderStyle);
            string collectedText = "• Unity and plugin version\n" +
                                  "• Plugin feature usage\n" +
                                  "• Test generation/execution results\n" +
                                  "• Anonymous installation identifier (UUID)";
            EditorGUILayout.LabelField(collectedText, textStyle);

            // Informações Nunca Coletadas
            EditorGUILayout.LabelField("Never collected", sectionHeaderStyle);
            string neverCollectedText = "• Source code\n" +
                                       "• LLM prompts\n" +
                                       "• Project names\n" +
                                       "• File paths\n" +
                                       "• Personal information";
            EditorGUILayout.LabelField(neverCollectedText, textStyle);
            EditorGUILayout.Space(10);
            
            EditorGUILayout.LabelField("Potential risks", sectionHeaderStyle);

            string risksText =
                "• Local language models may temporarily increase CPU, GPU and memory usage.\n" +
                "• On computers with insufficient resources or incompatible configurations, local inference may reduce performance or cause application instability.\n" +
                "• These risks only apply when using locally executed language models.";

            EditorGUILayout.LabelField(risksText, textStyle);
            EditorGUILayout.Space(10);

            // Texto explicativo do rodapé
            string footerText = "Telemetry sharing is disabled by default and participation is entirely voluntary. " +
                                "If you agree to participate, telemetry recording will begin and anonymous telemetry may be shared with the research team.\n\n" +
                                "If you later withdraw your consent, telemetry recording and sharing will stop immediately. You may also request the deletion of previously shared data.\n\n" +
                                "Please read the full Research Consent Form (RCLE) before making your decision.";
            EditorGUILayout.LabelField(footerText, textStyle);
            EditorGUILayout.Space(15);

            Color originalBgColor = GUI.backgroundColor;

            // Botão para o RCLE online
            GUI.backgroundColor = new Color(0.35f, 0.35f, 0.75f);
            if (GUILayout.Button(new GUIContent("📄 RCLE Terms", "View the complete the Research Consent Form"), GUILayout.Width(150)))
            {
                Application.OpenURL("https://esdrascaleb.github.io/surveyLnD/#/editor-rcle");
            }
            GUI.backgroundColor = originalBgColor;

            EditorGUILayout.Space(8);

            GUIStyle consentStyle = new GUIStyle(EditorStyles.wordWrappedMiniLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };

            EditorGUILayout.LabelField(
                "By selecting \"Participate in Research\", you confirm that you have read and understood the Research Consent Form (RCLE) and voluntarily consent to participate in this study.",
                consentStyle,
                GUILayout.Width(460)
            );

            EditorGUILayout.Space(6);

            GUIStyle noteStyle = new GUIStyle(EditorStyles.centeredGreyMiniLabel)
            {
                wordWrap = true
            };

            EditorGUILayout.LabelField(
                "Your decision will not affect your ability to use the plugin.",
                noteStyle,
                GUILayout.Width(460)
            );

            EditorGUILayout.Space(20);



            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();

            // Botão: Aceitar
            if (config.TelemetryEnabled)
            {
                GUI.backgroundColor = new Color(0.35f, 0.75f, 0.35f);
            }

            if (GUILayout.Button("Participate in Research", GUILayout.Width(180), GUILayout.Height(30)))
            {
                config.TelemetryEnabled = true;
                config.TermsShown = true;
                config.Save();
                Close();
            }

            EditorGUILayout.Space(20);

            // Botão: Recusar
            if (!config.TelemetryEnabled)
            {
                GUI.backgroundColor = new Color(0.8f, 0.35f, 0.35f);
            }

            if (GUILayout.Button("Do Not Participate", GUILayout.Width(180), GUILayout.Height(30)))
            {
                config.TelemetryEnabled = false;
                config.TermsShown = true;
                config.Save();
                Debug.Log("[LnD Telemetry] User declined research participation.");
                Close();
            }

            GUI.backgroundColor = originalBgColor;

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(15);
            EditorGUILayout.EndVertical();
        }
    }
}
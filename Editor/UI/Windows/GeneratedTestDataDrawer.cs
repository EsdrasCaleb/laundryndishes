using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using LaundryNDishes.Core;

namespace LaundryNDishes.UI
{
    [CustomPropertyDrawer(typeof(GeneratedTestData))]
    public class GeneratedTestDataDrawer : PropertyDrawer
    {
        private const float BUTTON_WIDTH = 60f;
        private const float INDENT_SPACE = 15f;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);

            var targetScriptProp = property.FindPropertyRelative("TargetScript");
            var sutMethodProp = property.FindPropertyRelative("SutMethod");
            var generatedTestScriptProp = property.FindPropertyRelative("GeneratedTestScript");
            var isEditModeProp = property.FindPropertyRelative("IsEditMode");
            var testCaseProp = property.FindPropertyRelative("testCase");
            var relatedPrefabProp = property.FindPropertyRelative("relatedPrefab");
            var relatedSceneProp = property.FindPropertyRelative("relatedScene");
            var relatedObjectProp = property.FindPropertyRelative("relatedObject");
            var testsListProp = property.FindPropertyRelative("IndividualTests");

            float lineH = EditorGUIUtility.singleLineHeight;
            float yPos = position.y;

            string foldoutTitle = BuildFoldoutTitle(
                testCaseProp,
                generatedTestScriptProp,
                isEditModeProp,
                relatedPrefabProp,
                relatedSceneProp,
                relatedObjectProp,
                testsListProp,
                label.text
            );

            Rect foldoutRect = new Rect(position.x, yPos, position.width, lineH);
            property.isExpanded = EditorGUI.Foldout(foldoutRect, property.isExpanded, foldoutTitle, true);
            yPos += lineH + 2;

            if (property.isExpanded)
            {
                EditorGUI.indentLevel++;

                Rect propRect = new Rect(position.x, yPos, position.width, lineH);
                EditorGUI.PropertyField(propRect, targetScriptProp); yPos += lineH + 2;

                propRect.y = yPos; EditorGUI.PropertyField(propRect, sutMethodProp); yPos += lineH + 2;
                propRect.y = yPos; EditorGUI.PropertyField(propRect, generatedTestScriptProp); yPos += lineH + 2;

                EditorGUI.BeginDisabledGroup(true);
                propRect.y = yPos;
                EditorGUI.TextField(propRect, "Test Mode", isEditModeProp.boolValue ? "EditMode (Pure C#)" : "PlayMode");
                yPos += lineH + 2;
                EditorGUI.EndDisabledGroup();

                float testCaseH = EditorGUI.GetPropertyHeight(testCaseProp, true);
                EditorGUI.PropertyField(new Rect(position.x, yPos, position.width, testCaseH), testCaseProp, new GUIContent("Test Case"), true);
                yPos += testCaseH + 2;
                propRect.y = yPos; EditorGUI.PropertyField(propRect, relatedPrefabProp); yPos += lineH + 2;
                propRect.y = yPos; EditorGUI.PropertyField(propRect, relatedSceneProp); yPos += lineH + 2;

                propRect.y = yPos;
                DrawSceneObjectField(propRect, relatedObjectProp);
                yPos += lineH + 2;

                if (IsSutNewer(targetScriptProp, generatedTestScriptProp))
                {
                    Rect helpRect = new Rect(position.x + INDENT_SPACE, yPos, position.width - INDENT_SPACE, 38);
                    EditorGUI.HelpBox(helpRect, "SUT foi modificado. O teste pode estar desatualizado!", MessageType.Warning);
                    yPos += 40;
                }

                Rect buttonsRect = new Rect(position.x + INDENT_SPACE, yPos, position.width - INDENT_SPACE, lineH);
                DrawMainButtons(buttonsRect, generatedTestScriptProp, isEditModeProp);
                yPos += lineH + 5;

                if (testsListProp.arraySize > 0)
                {
                    Rect headerRect = new Rect(position.x + INDENT_SPACE, yPos, position.width - INDENT_SPACE, lineH);
                    EditorGUI.LabelField(headerRect, "Individual Test Results", EditorStyles.boldLabel);
                    yPos += lineH + 2;

                    for (int i = 0; i < testsListProp.arraySize; i++)
                    {
                        var testItem = testsListProp.GetArrayElementAtIndex(i);
                        var methodName = testItem.FindPropertyRelative("MethodName").stringValue;
                        var fullName = testItem.FindPropertyRelative("FullName").stringValue;
                        var status = (SingleTestStatus)testItem.FindPropertyRelative("Status").enumValueIndex;
                        var hasPassedBefore = testItem.FindPropertyRelative("hasPassedBefore").boolValue;

                        Rect itemRect = new Rect(position.x + INDENT_SPACE * 2, yPos, position.width - INDENT_SPACE * 2, lineH);
                        DrawIndividualTestRow(itemRect, methodName, fullName, status, hasPassedBefore, generatedTestScriptProp, isEditModeProp);
                        yPos += lineH + 2;
                    }
                }
                else
                {
                    Rect emptyRect = new Rect(position.x + INDENT_SPACE, yPos, position.width - INDENT_SPACE, lineH);
                    EditorGUI.LabelField(emptyRect, "Execute a classe toda para descobrir os testes internos.", EditorStyles.miniLabel);
                    yPos += lineH + 2;
                }

                EditorGUI.indentLevel--;
            }

            EditorGUI.EndProperty();
        }

        private string BuildFoldoutTitle(
            SerializedProperty testCaseProp,
            SerializedProperty testScriptProp,
            SerializedProperty isEditModeProp,
            SerializedProperty prefabProp,
            SerializedProperty sceneProp,
            SerializedProperty objectProp,
            SerializedProperty testsListProp,
            string fallbackLabel)
        {
            string tcId = testCaseProp.FindPropertyRelative("id")?.stringValue?.Trim();
            string tcTitle = testCaseProp.FindPropertyRelative("title")?.stringValue?.Trim();
            string tcDisplay = !string.IsNullOrEmpty(tcId) && !string.IsNullOrEmpty(tcTitle)
                ? $"[{tcId}] {tcTitle}"
                : (!string.IsNullOrEmpty(tcTitle) ? tcTitle : tcId);

            string title = !string.IsNullOrWhiteSpace(tcDisplay)
                ? tcDisplay
                : (testScriptProp.objectReferenceValue != null ? testScriptProp.objectReferenceValue.name : fallbackLabel);

            var tags = new List<string> { isEditModeProp.boolValue ? "EditMode" : "PlayMode" };

            if (prefabProp.objectReferenceValue != null)
                tags.Add($"Prefab:{prefabProp.objectReferenceValue.name}");

            if (sceneProp.objectReferenceValue != null)
                tags.Add($"Scene:{sceneProp.objectReferenceValue.name}");

            string objName = objectProp.FindPropertyRelative("ObjectName").stringValue;
            if (!string.IsNullOrEmpty(objName))
                tags.Add($"Obj:{objName}");

            if (testsListProp.arraySize > 0)
            {
                int passed = 0;
                for (int i = 0; i < testsListProp.arraySize; i++)
                {
                    var status = (SingleTestStatus)testsListProp.GetArrayElementAtIndex(i).FindPropertyRelative("Status").enumValueIndex;
                    if (status == SingleTestStatus.Passed) passed++;
                }
                tags.Add($"{passed}/{testsListProp.arraySize}");
            }

            return $"{title}  [{string.Join(" | ", tags)}]";
        }

        private void DrawSceneObjectField(Rect rect, SerializedProperty sceneObjectProp)
        {
            var idProp = sceneObjectProp.FindPropertyRelative("GlobalObjectIdString");
            var nameProp = sceneObjectProp.FindPropertyRelative("ObjectName");
            var pathProp = sceneObjectProp.FindPropertyRelative("HierarchyPath");

            GameObject resolved = null;
            if (!string.IsNullOrEmpty(idProp.stringValue) &&
                GlobalObjectId.TryParse(idProp.stringValue, out GlobalObjectId parsedId))
            {
                resolved = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsedId) as GameObject;
            }

            bool hasSavedInfo = !string.IsNullOrEmpty(pathProp.stringValue) || !string.IsNullOrEmpty(nameProp.stringValue);

            if (resolved != null || !hasSavedInfo)
            {
                EditorGUI.BeginChangeCheck();
                var newObj = (GameObject)EditorGUI.ObjectField(rect, "Related Object", resolved, typeof(GameObject), true);
                if (EditorGUI.EndChangeCheck())
                {
                    var updated = SceneObjectReference.FromGameObject(newObj);
                    idProp.stringValue = updated.GlobalObjectIdString;
                    nameProp.stringValue = updated.ObjectName;
                    pathProp.stringValue = updated.HierarchyPath;
                }
            }
            else
            {
                // Cena fechada: exibe o caminho salvo + botão limpar
                const float clearBtnWidth = 48f;
                Rect textRect = new Rect(rect.x, rect.y, rect.width - clearBtnWidth - 4f, rect.height);
                Rect clearRect = new Rect(rect.x + rect.width - clearBtnWidth, rect.y, clearBtnWidth, rect.height);

                string savedDisplay = !string.IsNullOrEmpty(pathProp.stringValue)
                    ? $"{pathProp.stringValue} (scene unloaded)"
                    : $"{nameProp.stringValue} (scene unloaded)";

                EditorGUI.BeginDisabledGroup(true);
                EditorGUI.TextField(textRect, "Related Object", savedDisplay);
                EditorGUI.EndDisabledGroup();

                if (GUI.Button(clearRect, "Clear"))
                {
                    idProp.stringValue = string.Empty;
                    nameProp.stringValue = string.Empty;
                    pathProp.stringValue = string.Empty;
                }
            }
        }

        private void DrawMainButtons(Rect rect, SerializedProperty testScriptProp, SerializedProperty isEditModeProp)
        {
            float halfWidth = rect.width / 2f;
            Rect btn1 = new Rect(rect.x, rect.y, halfWidth - 2, rect.height);

            if (GUI.Button(btn1, "Run All in Class"))
            {
                RunTest(testScriptProp, isEditModeProp, null);
            }
        }

        private void DrawIndividualTestRow(
            Rect rect,
            string methodName,
            string fullName,
            SingleTestStatus status,
            bool hasPassedBefore,
            SerializedProperty scriptProp,
            SerializedProperty isEditModeProp)
        {
            string statusText = status switch
            {
                SingleTestStatus.Passed => "PASSED",
                SingleTestStatus.Failed => "FAILED",
                SingleTestStatus.Inconclusive => "INCONCLUSIVE",
                SingleTestStatus.Skipped => "SKIPPED",
                _ => "PENDING"
            };

            bool isRegression = hasPassedBefore && status == SingleTestStatus.Failed;
            if (isRegression) statusText = "REGRESSION";

            float statusWidth = 80f;

            Rect labelRect = new Rect(rect.x, rect.y, rect.width - statusWidth - BUTTON_WIDTH - 10, rect.height);
            EditorGUI.LabelField(labelRect, methodName);

            Rect statusRect = new Rect(rect.x + rect.width - BUTTON_WIDTH - statusWidth - 5, rect.y, statusWidth, rect.height);

            Color oldColor = GUI.contentColor;
            GUI.contentColor = isRegression
                ? Color.red
                : status switch
                {
                    SingleTestStatus.Passed => Color.green,
                    SingleTestStatus.Failed => new Color(1f, 0.4f, 0.4f),
                    SingleTestStatus.Inconclusive => Color.yellow,
                    _ => Color.gray
                };

            EditorGUI.LabelField(statusRect, statusText, EditorStyles.miniLabel);
            GUI.contentColor = oldColor;

            Rect runRect = new Rect(rect.x + rect.width - BUTTON_WIDTH, rect.y, BUTTON_WIDTH, rect.height);
            if (GUI.Button(runRect, "Run"))
            {
                RunTest(scriptProp, isEditModeProp, new[] { fullName });
            }
        }

        private void RunTest(SerializedProperty scriptProp, SerializedProperty isEditModeProp, string[] specificTests)
        {
            var script = scriptProp.objectReferenceValue as MonoScript;
            if (script == null) return;

            string path = AssetDatabase.GetAssetPath(script);
            string assemblyFile = UnityEditor.Compilation.CompilationPipeline.GetAssemblyNameFromScriptPath(path);
            string assemblyName = assemblyFile.Replace(".dll", "");
            string className = script.GetClass()?.FullName ?? script.name;

            var mode = isEditModeProp.boolValue
                ? UnityEditor.TestTools.TestRunner.Api.TestMode.EditMode
                : UnityEditor.TestTools.TestRunner.Api.TestMode.PlayMode;

            RunTestFireAndForget(assemblyName, className, mode, specificTests);
        }

        private async void RunTestFireAndForget(
            string assemblyName,
            string className,
            UnityEditor.TestTools.TestRunner.Api.TestMode mode,
            string[] specificTests)
        {
            var executor = new TestExecutor();
            await executor.Run(assemblyName, className, mode, specificTests);
        }

        private bool IsSutNewer(SerializedProperty targetProp, SerializedProperty testProp)
        {
            var targetScript = targetProp.objectReferenceValue as MonoScript;
            var testScript = testProp.objectReferenceValue as MonoScript;
            if (targetScript == null || testScript == null) return false;

            string targetPath = AssetDatabase.GetAssetPath(targetScript);
            string testPath = AssetDatabase.GetAssetPath(testScript);
            if (!File.Exists(targetPath) || !File.Exists(testPath)) return false;

            return File.GetLastWriteTimeUtc(targetPath) > File.GetLastWriteTimeUtc(testPath);
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            if (!property.isExpanded) return EditorGUIUtility.singleLineHeight;

            
            
            float lineH = EditorGUIUtility.singleLineHeight;
            float h = lineH + 2;          // Foldout

            var testCaseProp = property.FindPropertyRelative("testCase");
            h += (lineH + 2) * 7;         // 7 campos de linha única
            h += EditorGUI.GetPropertyHeight(testCaseProp, true) + 2; // TestCaseData (altura dinâmica)/ TestCaseData (altura dinâmica)

            var targetScriptProp = property.FindPropertyRelative("TargetScript");
            var generatedTestScriptProp = property.FindPropertyRelative("GeneratedTestScript");
            if (IsSutNewer(targetScriptProp, generatedTestScriptProp)) h += 40;

            h += lineH + 5;               // Botão principal

            var testsListProp = property.FindPropertyRelative("IndividualTests");
            if (testsListProp.arraySize > 0)
            {
                h += lineH + 2;
                h += (lineH + 2) * testsListProp.arraySize;
            }
            else
            {
                h += lineH + 2;
            }

            return h + 5;
        }
    }
}
using System;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using LaundryNDishes.Core;

namespace LaundryNDishes.UI
{
    [CustomPropertyDrawer(typeof(MethodTestGroup))]
    public class MethodTestGroupDrawer : PropertyDrawer
    {
        private const float BannerHeight = 22f;
        private const float ButtonHeight = 24f;
        private const float Spacing = 4f;

        private static readonly Regex PathRegex =
            new Regex(@"Classes\.Array\.data\[(\d+)\]\.Methods\.Array\.data\[(\d+)\]", RegexOptions.Compiled);

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);

            var methodNameProp = property.FindPropertyRelative("_methodName");
            var intentionProp = property.FindPropertyRelative("Intention");
            var testsProp = property.FindPropertyRelative("GeneratedTests");
            var outdatedProp = property.FindPropertyRelative("IsPossiblyOutdated");
            var generatedAtProp = property.FindPropertyRelative("GeneratedAtUtcMs");

            TryResolveRuntimeTargets(property, out var db, out var classGroup, out var methodGroup);
            bool isOutdated = outdatedProp != null && outdatedProp.boolValue;

            float lineH = EditorGUIUtility.singleLineHeight;
            float y = position.y;

            string baseName = string.IsNullOrEmpty(methodNameProp.stringValue)
                ? label.text
                : $"{methodNameProp.stringValue} ({testsProp.arraySize} test(s))";

            string methodLabel = isOutdated ? $"⚠ {baseName} [Possibly Outdated]" : baseName;

            Rect foldoutRect = new Rect(position.x, y, position.width, lineH);
            Color prevColor = GUI.contentColor;
            if (isOutdated) GUI.contentColor = new Color(1f, 0.78f, 0.25f);
            property.isExpanded = EditorGUI.Foldout(foldoutRect, property.isExpanded, methodLabel, true);
            GUI.contentColor = prevColor;
            y += lineH + 2;

            if (property.isExpanded)
            {
                EditorGUI.indentLevel++;

                if (isOutdated && methodGroup != null && classGroup != null)
                {
                    DrawOutdatedActionBar(position.x, ref y, position.width, property, db, classGroup, methodGroup);
                }

                EditorGUI.BeginDisabledGroup(true);
                EditorGUI.PropertyField(new Rect(position.x, y, position.width, lineH), methodNameProp, new GUIContent("Method Name"));
                y += lineH + 2;

                string genDateText = generatedAtProp != null && generatedAtProp.longValue > 0
                    ? DateTimeOffset.FromUnixTimeMilliseconds(generatedAtProp.longValue).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
                    : "Unknown";
                EditorGUI.TextField(new Rect(position.x, y, position.width, lineH), "Last Generated", genDateText);
                EditorGUI.EndDisabledGroup();
                y += lineH + 2;

                float intentionH = EditorGUI.GetPropertyHeight(intentionProp, true);
                EditorGUI.PropertyField(new Rect(position.x, y, position.width, intentionH), intentionProp, true);
                y += intentionH + 2;

                float testsH = EditorGUI.GetPropertyHeight(testsProp, true);
                EditorGUI.PropertyField(new Rect(position.x, y, position.width, testsH), testsProp, true);

                EditorGUI.indentLevel--;
            }

            EditorGUI.EndProperty();
        }

        private void DrawOutdatedActionBar(
            float x,
            ref float y,
            float width,
            SerializedProperty property,
            TestDatabase db,
            ClassTestGroup classGroup,
            MethodTestGroup methodGroup)
        {
            Rect indented = EditorGUI.IndentedRect(new Rect(x, y, width, BannerHeight));
            bool allRanAfterEdit = methodGroup.HasExecutedAllSinceSutUpdate;
            bool hasFailedTests = methodGroup.HasFailedTests;

            string msg = !allRanAfterEdit
                ? "SUT changed. Run tests to check if they are still valid."
                : hasFailedTests
                    ? "Tests failed after SUT change. Delete failed tests."
                    : "Tests ran after SUT change. Run them again to verify their status.";

            EditorGUI.HelpBox(indented, msg, MessageType.Warning);
            y += BannerHeight + Spacing;

            Rect btnRect = EditorGUI.IndentedRect(new Rect(x, y, width, ButtonHeight));
            Color prevBg = GUI.backgroundColor;

            EditorGUI.BeginDisabledGroup(!MethodTestGroupActions.CanRunActions);
            if (!allRanAfterEdit || !hasFailedTests)
            {
                GUI.backgroundColor = new Color(0.35f, 0.65f, 0.95f);
                if (GUI.Button(btnRect, "▶ Run All Tests for This Method"))
                {
                    property.serializedObject.ApplyModifiedProperties();
                    _ = MethodTestGroupActions.RunTestsAsync(db, methodGroup.GeneratedTests, RepaintFocusedWindow);
                    GUIUtility.ExitGUI();
                }
            }
            else
            {
                GUI.backgroundColor = new Color(0.95f, 0.55f, 0.25f);
                if (GUI.Button(btnRect, "Delete Failed Tests"))
                {
                    property.serializedObject.ApplyModifiedProperties();
                    PromptAndDeleteFailedTests(db, classGroup, methodGroup);
                    GUIUtility.ExitGUI();
                }
            }
            EditorGUI.EndDisabledGroup();

            GUI.backgroundColor = prevBg;
            y += ButtonHeight + Spacing;
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float lineH = EditorGUIUtility.singleLineHeight;
            if (!property.isExpanded) return lineH;

            var intentionProp = property.FindPropertyRelative("Intention");
            var testsProp = property.FindPropertyRelative("GeneratedTests");
            var outdatedProp = property.FindPropertyRelative("IsPossiblyOutdated");

            float h = lineH + 2; // Foldout

            if (outdatedProp != null && outdatedProp.boolValue)
            {
                h += BannerHeight + Spacing;
                h += ButtonHeight + Spacing;
            }

            h += lineH + 2; // Method Name
            h += lineH + 2; // Last Generated
            h += EditorGUI.GetPropertyHeight(intentionProp, true) + 2;
            h += EditorGUI.GetPropertyHeight(testsProp, true) + 2;
            return h;
        }

        private static bool TryResolveRuntimeTargets(
            SerializedProperty property,
            out TestDatabase db,
            out ClassTestGroup classGroup,
            out MethodTestGroup methodGroup)
        {
            db = property.serializedObject.targetObject as TestDatabase;
            classGroup = null;
            methodGroup = null;
            if (db == null) return false;

            var match = PathRegex.Match(property.propertyPath);
            if (!match.Success) return false;

            int ci = int.Parse(match.Groups[1].Value);
            int mi = int.Parse(match.Groups[2].Value);

            return db.TryGetMethodGroupAt(ci, mi, out classGroup, out methodGroup);
        }

        private static void PromptAndDeleteFailedTests(
            TestDatabase db,
            ClassTestGroup classGroup,
            MethodTestGroup methodGroup)
        {
            if (!EditorUtility.DisplayDialog(
                    "Delete Failed Tests",
                    $"Delete failed tests for '{methodGroup.MethodName}'?",
                    "Delete",
                    "Cancel"))
                return;

            var failedTests = methodGroup.GeneratedTests
                .Where(test => test != null && test.HasAnyFailure)
                .ToList();
            MethodTestGroupActions.DeleteTests(
                db,
                classGroup,
                methodGroup,
                failedTests,
                completed: RepaintFocusedWindow);
        }

        private static void RepaintFocusedWindow()
        {
            EditorWindow.focusedWindow?.Repaint();
        }
    }

}
using UnityEditor;
using UnityEngine;
using LaundryNDishes.Core;

namespace LaundryNDishes.UI
{
    [CustomPropertyDrawer(typeof(TestCaseData))]
    public class TestCaseDataDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);

            var idProp = property.FindPropertyRelative("id");
            var titleProp = property.FindPropertyRelative("title");
            var categoryProp = property.FindPropertyRelative("category");
            var preconditionsProp = property.FindPropertyRelative("preconditions");
            var actionsProp = property.FindPropertyRelative("actions");
            var expectedProp = property.FindPropertyRelative("expected_outcome");

            float lineH = EditorGUIUtility.singleLineHeight;
            float y = position.y;

            string header = BuildHeader(label.text, idProp, titleProp, categoryProp, preconditionsProp, actionsProp, expectedProp);
            Rect foldoutRect = new Rect(position.x, y, position.width, lineH);
            property.isExpanded = EditorGUI.Foldout(foldoutRect, property.isExpanded, header, true);
            y += lineH + 2;

            if (property.isExpanded)
            {
                EditorGUI.indentLevel++;

                EditorGUI.PropertyField(new Rect(position.x, y, position.width, lineH), idProp, new GUIContent("ID"));
                y += lineH + 2;

                EditorGUI.PropertyField(new Rect(position.x, y, position.width, lineH), titleProp, new GUIContent("Title"));
                y += lineH + 2;

                EditorGUI.PropertyField(new Rect(position.x, y, position.width, lineH), categoryProp, new GUIContent("Category"));
                y += lineH + 2;

                float preH = EditorGUI.GetPropertyHeight(preconditionsProp, true);
                EditorGUI.PropertyField(new Rect(position.x, y, position.width, preH), preconditionsProp, new GUIContent("Preconditions"), true);
                y += preH + 2;

                float actH = EditorGUI.GetPropertyHeight(actionsProp, true);
                EditorGUI.PropertyField(new Rect(position.x, y, position.width, actH), actionsProp, new GUIContent("Actions"), true);
                y += actH + 2;

                float expH = EditorGUI.GetPropertyHeight(expectedProp, true);
                EditorGUI.PropertyField(new Rect(position.x, y, position.width, expH), expectedProp, new GUIContent("Expected Outcome"), true);

                EditorGUI.indentLevel--;
            }

            EditorGUI.EndProperty();
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float lineH = EditorGUIUtility.singleLineHeight;
            if (!property.isExpanded) return lineH;

            var preconditionsProp = property.FindPropertyRelative("preconditions");
            var actionsProp = property.FindPropertyRelative("actions");
            var expectedProp = property.FindPropertyRelative("expected_outcome");

            float h = lineH + 2;      // Foldout
            h += (lineH + 2) * 3;     // id, title, category
            h += EditorGUI.GetPropertyHeight(preconditionsProp, true) + 2;
            h += EditorGUI.GetPropertyHeight(actionsProp, true) + 2;
            h += EditorGUI.GetPropertyHeight(expectedProp, true) + 2;
            return h;
        }

        private static string BuildHeader(
            string labelText,
            SerializedProperty idProp,
            SerializedProperty titleProp,
            SerializedProperty categoryProp,
            SerializedProperty preconditionsProp,
            SerializedProperty actionsProp,
            SerializedProperty expectedProp)
        {
            string id = idProp.stringValue?.Trim();
            string title = titleProp.stringValue?.Trim();
            string category = categoryProp.stringValue?.Trim();

            bool hasAnyContent =
                !string.IsNullOrEmpty(id) ||
                !string.IsNullOrEmpty(title) ||
                !string.IsNullOrEmpty(category) ||
                preconditionsProp.arraySize > 0 ||
                actionsProp.arraySize > 0 ||
                expectedProp.arraySize > 0;

            if (!hasAnyContent)
                return $"{labelText} (Empty - expand to define)";

            string idPart = string.IsNullOrEmpty(id) ? string.Empty : $"[{id}] ";
            string titlePart = string.IsNullOrEmpty(title) ? "(Custom)" : title;
            string catPart = string.IsNullOrEmpty(category) ? string.Empty : $" ({category})";

            return $"{labelText}: {idPart}{titlePart}{catPart}";
        }
    }
}
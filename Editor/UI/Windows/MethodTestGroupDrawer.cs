using UnityEditor;
using UnityEngine;
using LaundryNDishes.Core;

namespace LaundryNDishes.UI
{
    [CustomPropertyDrawer(typeof(MethodTestGroup))]
    public class MethodTestGroupDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);

            var methodNameProp = property.FindPropertyRelative("_methodName");
            var intentionProp = property.FindPropertyRelative("Intention");
            var testsProp = property.FindPropertyRelative("GeneratedTests");

            float lineH = EditorGUIUtility.singleLineHeight;
            float y = position.y;

            string methodLabel = string.IsNullOrEmpty(methodNameProp.stringValue)
                ? label.text
                : $"{methodNameProp.stringValue} ({testsProp.arraySize} test(s))";

            Rect foldoutRect = new Rect(position.x, y, position.width, lineH);
            property.isExpanded = EditorGUI.Foldout(foldoutRect, property.isExpanded, methodLabel, true);
            y += lineH + 2;

            if (property.isExpanded)
            {
                EditorGUI.indentLevel++;

                EditorGUI.BeginDisabledGroup(true);
                EditorGUI.PropertyField(new Rect(position.x, y, position.width, lineH), methodNameProp, new GUIContent("Method Name"));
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

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float lineH = EditorGUIUtility.singleLineHeight;
            if (!property.isExpanded) return lineH;

            var intentionProp = property.FindPropertyRelative("Intention");
            var testsProp = property.FindPropertyRelative("GeneratedTests");

            float h = lineH + 2; // Foldout
            h += lineH + 2;      // Method Name
            h += EditorGUI.GetPropertyHeight(intentionProp, true) + 2;
            h += EditorGUI.GetPropertyHeight(testsProp, true) + 2;
            return h;
        }
    }
}
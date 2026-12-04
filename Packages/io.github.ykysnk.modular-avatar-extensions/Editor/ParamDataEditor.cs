#if MAEX_VRCSDK3_BASE
using System;
using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.utils.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [CustomPropertyDrawer(typeof(ParamData))]
    internal class ParamDataEditor : PropertyDrawer
    {
        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var uxml =
                AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                    AssetDatabase.GUIDToAssetPath("980f6f042e1ace545bdddb4d9f7238e8"));

            if (uxml == null) return BasicEditor.CreateUxmlImportErrorUI();

            var tree = uxml.CloneTree();
            MaexStyles.Apply(tree);
            tree.UILocalize(false);
            tree.Bind(property.serializedObject);

            var paramField = new FloatField
            {
                style =
                {
                    display = DisplayStyle.None
                }
            };

            tree.Add(paramField);
            paramField.BindProperty(property.FindPropertyRelative("paramValue"));

            var floatField = tree.Q<FloatField>("paramFloatValue");
            floatField.RegisterValueChangedCallback(evt => paramField.value = evt.newValue);

            var intField = tree.Q<IntegerField>("paramIntValue");
            intField.RegisterValueChangedCallback(evt => paramField.value = evt.newValue);

            var boolField = tree.Q<Toggle>("paramBoolValue");
            boolField.RegisterValueChangedCallback(evt => paramField.value = evt.newValue ? 1f : 0f);

            var enumField = tree.Q<EnumField>("paramType");
            enumField.schedule.Execute(() => OnTypeChanged(true, enumField.value, enumField.value));
            enumField.RegisterValueChangedCallback(evt => OnTypeChanged(false, evt.previousValue, evt.newValue));
            return tree;

            void OnTypeChanged(bool isInit, Enum previousEnum, Enum newEnum)
            {
                floatField.style.display = DisplayStyle.None;
                intField.style.display = DisplayStyle.None;
                boolField.style.display = DisplayStyle.None;

                var newValue = previousEnum switch
                {
                    ParamData.Type.Float => floatField.value,
                    ParamData.Type.Int => intField.value,
                    ParamData.Type.Bool => boolField.value ? 1f : 0f,
                    _ => 0
                };

                if (isInit)
                {
                    floatField.value = paramField.value;
                    intField.value = (int)paramField.value;
                    boolField.value = paramField.value > 0;
                }

                switch (newEnum)
                {
                    case ParamData.Type.Float:
                        floatField.style.display = DisplayStyle.Flex;

                        if (!isInit)
                        {
                            floatField.value = newValue;
                            intField.value = 0;
                            boolField.value = false;
                        }

                        break;
                    case ParamData.Type.Int:
                        intField.style.display = DisplayStyle.Flex;

                        if (!isInit)
                        {
                            floatField.value = 0;
                            intField.value = (int)newValue;
                            boolField.value = false;
                        }

                        break;
                    case ParamData.Type.Bool:
                        boolField.style.display = DisplayStyle.Flex;

                        if (!isInit)
                        {
                            floatField.value = 0;
                            intField.value = 0;
                            boolField.value = newValue > 0;
                        }

                        break;
                }
            }
        }

        /// <summary>
        ///     The prefab override comparison is IMGUI only, so the entry needs a plain form there too: the name, the
        ///     type, and the value drawn as the type says. The UI Toolkit form above stays the one the inspector uses.
        /// </summary>
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var line = EditorGUIUtility.singleLineHeight;
            var gap = EditorGUIUtility.standardVerticalSpacing;

            EditorGUI.BeginProperty(position, label, property);

            var name = property.FindPropertyRelative("paramName");
            var type = property.FindPropertyRelative("paramType");
            var value = property.FindPropertyRelative("paramValue");

            var rect = new Rect(position.x, position.y, position.width, line);
            var typeWidth = Mathf.Min(90f, rect.width * 0.3f);
            EditorGUI.PropertyField(new Rect(rect.x, rect.y, rect.width - typeWidth - 4f, line), name,
                GUIContent.none);
            EditorGUI.PropertyField(new Rect(rect.xMax - typeWidth, rect.y, typeWidth, line), type, GUIContent.none);

            rect.y += line + gap;
            var valueLabel = new GUIContent("label.param_data.param_value".S());

            switch ((ParamData.Type)type.intValue)
            {
                case ParamData.Type.Int:
                    var current = Mathf.RoundToInt(value.floatValue);
                    var next = EditorGUI.IntField(rect, valueLabel, current);
                    if (next != current) value.floatValue = next;
                    break;
                case ParamData.Type.Bool:
                    var wasOn = value.floatValue > 0f;
                    var isOn = EditorGUI.Toggle(rect, valueLabel, wasOn);
                    if (isOn != wasOn) value.floatValue = isOn ? 1f : 0f;
                    break;
                default:
                    EditorGUI.PropertyField(rect, value, valueLabel);
                    break;
            }

            EditorGUI.EndProperty();
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            2f * EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
    }
}
#endif

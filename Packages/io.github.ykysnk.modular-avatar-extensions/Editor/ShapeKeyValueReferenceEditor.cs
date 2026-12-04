using System.Collections.Generic;
using System.Linq;
using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using io.github.ykysnk.utils.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [CustomPropertyDrawer(typeof(ShapeKeyValueReference))]
    internal class ShapeKeyValueReferenceEditor : PropertyDrawer
    {
        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var uxml =
                AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                    AssetDatabase.GUIDToAssetPath("74fa0341f40fc5c47b4977a7a13f08dd"));

            if (uxml == null) return BasicEditor.CreateUxmlImportErrorUI();

            var tree = uxml.CloneTree();
            MaexStyles.Apply(tree);
            tree.UILocalize(false);
            tree.Bind(property.serializedObject);

            var shapeKeyName = new TextField
            {
                style =
                {
                    display = DisplayStyle.None
                }
            };

            tree.Add(shapeKeyName);
            shapeKeyName.BindProperty(property.FindPropertyRelative("shapeKeyName"));

            var shapeKeyNameField = tree.Q<DropdownField>("shapeKeyName");
            shapeKeyNameField.RegisterValueChangedCallback(evt => shapeKeyName.value = evt.newValue);

            var reference = tree.Q<PropertyField>("reference");
            var referenceField = reference == null
                ? null
                : MaexReferenceFields.Replace(reference, property.FindPropertyRelative("reference"));
            referenceField?.schedule.Execute(UpdateShapeDropdown);
            if (referenceField != null) referenceField.changed += UpdateShapeDropdown;

            return tree;

            void UpdateShapeDropdown()
            {
                var targetObject = AvatarObjectReferenceField.Resolve(property.FindPropertyRelative("reference"));
                var shapeNames = new List<string>();

                if (targetObject != null &&
                    targetObject.TryGetComponent<SkinnedMeshRenderer>(out var skinnedMeshRenderer))
                {
                    var mesh = skinnedMeshRenderer.sharedMesh;
                    shapeNames = Enumerable.Range(0, mesh.blendShapeCount)
                        .Select(mesh.GetBlendShapeName)
                        .ToList();
                }

                shapeKeyNameField.SetEnabled(shapeNames.Count > 0);
                shapeKeyNameField.choices = shapeNames;
                shapeKeyNameField.value = shapeKeyName.value;

                shapeKeyNameField.formatSelectedValueCallback =
                    s =>
                    {
                        if (shapeNames.Count < 1)
                            return "<color=\"red\">Empty</color>";
                        return !shapeNames.Contains(s)
                            ? $"<color=\"red\">{s}</color>"
                            : s;
                    };
            }
        }

        /// <summary>
        ///     The prefab override comparison is IMGUI only, so the entry needs a plain form there too. The shape key
        ///     name is a text field rather than the dropdown of the inspector: the list of names belongs to a renderer
        ///     the comparison does not resolve, and the stored name is what the comparison is about.
        /// </summary>
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var line = EditorGUIUtility.singleLineHeight;
            var gap = EditorGUIUtility.standardVerticalSpacing;

            EditorGUI.BeginProperty(position, label, property);

            var rect = new Rect(position.x, position.y, position.width, line);
            EditorGUI.PropertyField(rect, property.FindPropertyRelative(nameof(ShapeKeyValueReference.reference)),
                GUIContent.none);

            rect.y += line + gap;
            const float valueWidth = 70f;
            EditorGUI.PropertyField(new Rect(rect.x, rect.y, rect.width - valueWidth - 4f, line),
                property.FindPropertyRelative(nameof(ShapeKeyValueReference.shapeKeyName)), GUIContent.none);
            EditorGUI.PropertyField(new Rect(rect.xMax - valueWidth, rect.y, valueWidth, line),
                property.FindPropertyRelative(nameof(ShapeKeyValueReference.value)), GUIContent.none);

            EditorGUI.EndProperty();
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            2f * EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
    }
}

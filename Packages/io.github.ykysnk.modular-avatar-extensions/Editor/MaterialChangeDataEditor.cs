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
    [CustomPropertyDrawer(typeof(MaterialChangeData))]
    internal class MaterialChangeDataEditor : PropertyDrawer
    {
        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var uxml =
                AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                    AssetDatabase.GUIDToAssetPath("8efbcfb8012e58f4e9ef98c00c086ca5"));

            if (uxml == null) return BasicEditor.CreateUxmlImportErrorUI();

            var tree = uxml.CloneTree();
            MaexStyles.Apply(tree);
            tree.UILocalize(false);
            tree.Bind(property.serializedObject);

            var previewMaterial = tree.Q<ObjectField>("previewMaterial");
            previewMaterial.SetEnabled(false);

            if (property.serializedObject.targetObject is not ModularAvatarExtensionsChangeMaterialInBuild
                targetComponent)
                return MaexStyles.StyleStandalone(BasicEditor.CreateErrorUI(
                    "The target object is not ModularAvatarExtensionsChangeMaterialInBuild."));

            var renderer = targetComponent.Renderer;
            if (renderer == null)
                return MaexStyles.StyleStandalone(
                    BasicEditor.CreateWarningUI("Renderer is not assigned or found in the target component."));

            var materialIndexField = new IntegerField
            {
                style =
                {
                    display = DisplayStyle.None
                }
            };

            tree.Add(materialIndexField);
            materialIndexField.BindProperty(property.FindPropertyRelative("materialIndex"));

            var previewMaterialField = tree.Q<ObjectField>("previewMaterial");

            var materialIndex = tree.Q<MaterialField>("materialIndex");
            var materials = renderer.sharedMaterials;
            materialIndex.choices = materials
                .Select((material, i) => new KeyValuePair<int, string>(i,
                    material == null ? "label.material_change_data.empty_slot".S() : material.name))
                .ToList();
            materialIndex.index = 0;
            materialIndex.formatListItemCallback = pair =>
                "label.material_change_data.material_index_item".Sf(pair.Key, pair.Value);
            materialIndex.formatSelectedValueCallback =
                pair => "label.material_change_data.material_selected_value".Sf(pair.Key);

            // Binding applies the current text and keeps it in sync; the registration goes away with the row element.
            UpdateHelper.Bind("label.material_change_data.material_index_item", (label, tooltip) =>
            {
                materialIndex.formatListItemCallback = pair =>
                    "label.material_change_data.material_index_item".Sf(pair.Key, pair.Value);
                materialIndex.formatSelectedValueCallback =
                    pair => "label.material_change_data.material_selected_value".Sf(pair.Key);
            }, tree);

            materialIndex.RegisterValueChangedCallback(x =>
            {
                materialIndexField.value = x.newValue.Key;
                var current = renderer.sharedMaterials;
                previewMaterialField.value = x.newValue.Key >= 0 && x.newValue.Key < current.Length
                    ? current[x.newValue.Key]
                    : null;
            });

            tree.schedule.Execute(OnDelayCall);
            return tree;

            void OnDelayCall()
            {
                // A renderer with no material slots has nothing to pick from; the field stays empty instead of asking
                // for an index below zero.
                if (materialIndex.choices.Count == 0) return;

                var index = Mathf.Clamp(materialIndexField.value, 0, materialIndex.choices.Count - 1);
                materialIndex.index = materialIndexField.value = index;

                var current = renderer.sharedMaterials;
                if (index >= current.Length) return;

                var material = current[index];
                if (material == null) return;
                previewMaterialField.value = material;
            }
        }

        /// <summary>
        ///     The prefab override comparison is IMGUI only, so the entry needs a plain form there as well: the slot
        ///     index and the material it replaces, which is everything the entry stores.
        /// </summary>
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var index = property.FindPropertyRelative("materialIndex");
            var material = property.FindPropertyRelative("material");

            EditorGUI.BeginProperty(position, label, property);

            position.height = EditorGUIUtility.singleLineHeight;
            position = EditorGUI.PrefixLabel(position, label);

            const float gap = 4f;
            var width = (position.width - gap) * 0.5f;
            EditorGUI.PropertyField(new Rect(position.x, position.y, width, position.height), index, GUIContent.none);
            EditorGUI.PropertyField(new Rect(position.x + width + gap, position.y, width, position.height), material,
                GUIContent.none);

            EditorGUI.EndProperty();
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            EditorGUIUtility.singleLineHeight;
    }
}
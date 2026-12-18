#if MAEX_VRCSDK3_BASE
using System.Linq;
using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using io.github.ykysnk.utils.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.HeadChop
{
    /// <summary>
    ///     Draws one target bone of a head chop: the object it names, its scale factor and when it applies.
    ///     <para>
    ///         The reference field and the condition popup are built here rather than left to the default drawers, so
    ///         an entry of the list looks like the fields around it and the condition is shown in the package language.
    ///         </para>
    /// </summary>
    [CustomPropertyDrawer(typeof(ModularAvatarExtensionsHeadChop.HeadChopBone))]
    internal class HeadChopBoneDrawer : PropertyDrawer
    {
        private const string UxmlGuid = "9dfdd6b53f134cf1bcbd48bd7638b94d";

        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(AssetDatabase.GUIDToAssetPath(UxmlGuid));
            if (uxml == null) return BasicEditor.CreateUxmlImportErrorUI();

            var tree = uxml.CloneTree();
            MaexStyles.Apply(tree);

            var transformField = tree.Q<PropertyField>("transform");
            var transformProperty = property.FindPropertyRelative("transform");
            if (transformField != null && transformProperty != null)
                MaexReferenceFields.Replace(transformField, transformProperty);

            BindCondition(tree, property);
            tree.UILocalize(false);

            tree.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                // One tick later: the inspector and the list bind the tree when it is attached, and binding before
                // them would be overwritten by that pass.
                tree.schedule.Execute(BindAll).ExecuteLater(0);
            });

            return tree;

            void BindAll() => Bind(tree.Q<Slider>("scaleFactor"), property, "scaleFactor");
        }

        private static void Bind(VisualElement? element, SerializedProperty property, string name)
        {
            if (element is not IBindable bindable) return;
            var relative = property.FindPropertyRelative(name);
            if (relative != null) bindable.BindProperty(relative);
        }

        /// <summary>
        ///     Swaps the enum property field for a popup with the labels of the package, so the three conditions read
        ///     the same way they do in the rest of the inspector.
        /// </summary>
        private static void BindCondition(VisualElement tree, SerializedProperty property)
        {
            var field = tree.Q<PropertyField>("applyCondition");
            var condition = property.FindPropertyRelative("applyCondition");
            if (field?.parent == null || condition == null || condition.propertyType != SerializedPropertyType.Enum)
                return;

            var choices = condition.enumNames.Select(member => $"enum.ApplyCondition.{member}".S()).ToList();
            if (choices.Count == 0) return;

            var popup = new PopupField<string>(field.label, choices,
                Mathf.Clamp(condition.enumValueIndex, 0, choices.Count - 1))
            {
                name = field.name
            };

            var parent = field.parent;
            var index = parent.IndexOf(field);
            parent.Insert(index, popup);
            parent.Remove(field);

            popup.RegisterValueChangedCallback(evt =>
            {
                var picked = choices.IndexOf(evt.newValue);
                if (picked < 0) return;

                condition.enumValueIndex = picked;
                condition.serializedObject.ApplyModifiedProperties();
            });

            popup.TrackPropertyValue(condition, changed =>
                popup.SetValueWithoutNotify(choices[Mathf.Clamp(changed.enumValueIndex, 0, choices.Count - 1)]));
        }

        /// <summary>
        ///     The prefab override comparison is IMGUI only, so the bone needs a plain form there too. The UI Toolkit
        ///     row above stays the one the inspector uses; this only draws when Unity asks for the old technology.
        /// </summary>
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var line = EditorGUIUtility.singleLineHeight;
            var gap = EditorGUIUtility.standardVerticalSpacing;

            EditorGUI.BeginProperty(position, label, property);

            var rect = new Rect(position.x, position.y, position.width, line);
            EditorGUI.PropertyField(rect, property.FindPropertyRelative("transform"),
                new GUIContent("label.head_chop.bone.transform".S()));

            rect.y += line + gap;
            EditorGUI.PropertyField(rect, property.FindPropertyRelative("scaleFactor"),
                new GUIContent("label.head_chop.bone.scale_factor".S()));

            rect.y += line + gap;
            EditorGUI.PropertyField(rect, property.FindPropertyRelative("applyCondition"),
                new GUIContent("label.head_chop.bone.apply_condition".S()));

            EditorGUI.EndProperty();
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            3f * EditorGUIUtility.singleLineHeight + 2f * EditorGUIUtility.standardVerticalSpacing;
    }
}
#endif

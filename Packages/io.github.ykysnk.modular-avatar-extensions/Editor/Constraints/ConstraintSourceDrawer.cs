using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using io.github.ykysnk.utils.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Constraints
{
    /// <summary>
    ///     Draws one source of a constraint: the object, its weight, and the offsets a parent constraint reads from it.
    ///     <para>
    ///         Every field is bound to the property of this array element by hand, and only once the row is in a panel:
    ///         binding it while the tree is built is undone by the bindings the inspector and the list run afterwards, and
    ///         paths left in the uxml would resolve against the component, where a name such as weight or freeEdit also
    ///         exists, so every row would edit the component's value.
    ///     </para>
    /// </summary>
    [CustomPropertyDrawer(typeof(ConstraintSource))]
    internal class ConstraintSourceDrawer : PropertyDrawer
    {
        private const string UxmlGuid = "6f1e2d3c4b5a69788796a5b4c3d2e1f0";

        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(AssetDatabase.GUIDToAssetPath(UxmlGuid));
            if (uxml == null) return BasicEditor.CreateUxmlImportErrorUI();

            var tree = uxml.CloneTree();
            MaexStyles.Apply(tree);

            // The object of a source is an avatar object reference: swap the property field for the one this package
            // styles, so the row is not an IMGUI container in the middle of the panel.
            var sourceField = tree.Q<PropertyField>("source");
            if (sourceField != null)
                MaexReferenceFields.Replace(sourceField, property.FindPropertyRelative(nameof(ConstraintSource.source)));

            tree.UILocalize(false);

            // Only a parent constraint reads an offset from its sources: VRChat keeps the two fields on every source
            // (VRCConstraintSource is shared by all constraint types) but only its parent constraint uses them, and
            // Unity's ConstraintSource has no offset at all outside ParentConstraint.
            SetOffsetRows(tree, property);

            tree.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                // One tick later: the inspector and the list bind the tree when it is attached, and binding before them
                // would be overwritten by that pass.
                tree.schedule.Execute(BindAll).ExecuteLater(0);
            });

            // Each weight has its own Free Edit, so this row only follows the flag of its own source.
            var freeEdit = tree.Q<VisualElement>("freeEdit");
            freeEdit?.RegisterCallback<ChangeEvent<bool>>(_ => SetWeightRow(tree, property));

            SetWeightRow(tree, property);
            return tree;

            void BindAll()
            {
                // The object field binds itself while the row is built, see CreatePropertyGUI.
                Bind(tree.Q<VisualElement>("weight"), property, "weight");
                Bind(tree.Q<VisualElement>("weightFree"), property, "weight");
                Bind(tree.Q<VisualElement>("freeEdit"), property, "freeEdit");
                Bind(tree.Q<VisualElement>("positionOffset"), property, "positionOffset");
                Bind(tree.Q<VisualElement>("rotationOffset"), property, "rotationOffset");
                SetWeightRow(tree, property);
            }
        }

        private static void Bind(VisualElement element, SerializedProperty property, string name)
        {
            if (element is not IBindable bindable) return;
            var relative = property.FindPropertyRelative(name);
            if (relative == null) return;
            bindable.BindProperty(relative);
        }

        private static void SetWeightRow(VisualElement tree, SerializedProperty property)
        {
            var relative = property.FindPropertyRelative(nameof(ConstraintSource.freeEdit));
            var free = relative is { boolValue: true };

            var slider = tree.Q<VisualElement>("weight");
            var field = tree.Q<VisualElement>("weightFree");
            if (slider != null) slider.style.display = free ? DisplayStyle.None : DisplayStyle.Flex;
            if (field != null) field.style.display = free ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>Shows the per source offsets for parent constraints only; every other type ignores them.</summary>
        private static void SetOffsetRows(VisualElement tree, SerializedProperty property)
        {
            var parent = property.serializedObject != null &&
                         property.serializedObject.targetObject is ModularAvatarExtensionsParentConstraint;
            var display = parent ? DisplayStyle.Flex : DisplayStyle.None;

            foreach (var name in new[]
                     {
                         "positionOffset", "rotationOffset"
                     })
            {
                var element = tree.Q<VisualElement>(name);
                if (element != null) element.style.display = display;
            }
        }

        /// <summary>
        ///     The prefab override comparison is IMGUI only, so the source needs a plain form there too. The UI Toolkit
        ///     row above stays the one the inspector uses; this only draws when Unity asks for the old technology.
        /// </summary>
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var line = EditorGUIUtility.singleLineHeight;
            var gap = EditorGUIUtility.standardVerticalSpacing;

            EditorGUI.BeginProperty(position, label, property);

            var rect = new Rect(position.x, position.y, position.width, line);
            EditorGUI.PropertyField(rect, property.FindPropertyRelative(nameof(ConstraintSource.source)),
                new GUIContent("label.constraint.source".S()));

            rect.y += line + gap;
            const float freeEditWidth = 82f;
            EditorGUI.PropertyField(new Rect(rect.x, rect.y, rect.width - freeEditWidth - 4f, line),
                property.FindPropertyRelative(nameof(ConstraintSource.weight)),
                new GUIContent("label.constraint.source_weight".S()));
            EditorGUI.PropertyField(new Rect(rect.xMax - freeEditWidth, rect.y, freeEditWidth, line),
                property.FindPropertyRelative(nameof(ConstraintSource.freeEdit)),
                new GUIContent("label.constraint.free_edit".S()));

            if (property.serializedObject.targetObject is ModularAvatarExtensionsParentConstraint)
            {
                rect.y += line + gap;
                EditorGUI.PropertyField(rect, property.FindPropertyRelative(nameof(ConstraintSource.positionOffset)),
                    new GUIContent("label.constraint.source_position_offset".S()));

                rect.y += line + gap;
                EditorGUI.PropertyField(rect, property.FindPropertyRelative(nameof(ConstraintSource.rotationOffset)),
                    new GUIContent("label.constraint.source_rotation_offset".S()));
            }

            EditorGUI.EndProperty();
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            var lines = property.serializedObject.targetObject is ModularAvatarExtensionsParentConstraint ? 4 : 2;
            return lines * EditorGUIUtility.singleLineHeight +
                   (lines - 1) * EditorGUIUtility.standardVerticalSpacing;
        }
    }
}

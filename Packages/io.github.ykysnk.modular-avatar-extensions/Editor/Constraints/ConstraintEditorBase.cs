using System;
using System.Linq;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Constraints
{
    /// <summary>
    ///     Editor of the constraint wrappers. They all share the same layout of sections and differ only in the tree they
    ///     clone, which the build conversion follows field for field.
    ///     <para>
    ///         The tree is loaded from a guid rather than from a serialized field with a default reference: a default
    ///         reference is only applied to the fields of the script itself at import time, which left the field empty
    ///         for these editors.
    ///     </para>
    /// </summary>
    internal abstract class ConstraintEditorBase : MaexEditor
    {
        protected abstract string UxmlGuid { get; }

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(AssetDatabase.GUIDToAssetPath(UxmlGuid));
            if (uxml == null) return CreateUxmlImportErrorUI();

            var tree = uxml.CloneTree();

            tree.Q<Button>("activate").clicked +=
                () => Run("Activate Constraint", wrapper => wrapper.ActivateConstraint(), tree);
            tree.Q<Button>("zero").clicked += () => Run("Zero Constraint", wrapper => wrapper.ZeroConstraint(), tree);

            // Free Edit can also be toggled from another inspector of the same component (or by undo), so the weight
            // row is kept in sync on a timer instead of only when the toggle is clicked.
            SetWeightRow(tree);
            SetLockedRows(tree);
            SetEditorOnlyInfo(tree);
            tree.schedule.Execute(() =>
            {
                SetWeightRow(tree);
                SetLockedRows(tree);
                SetEditorOnlyInfo(tree);
            }).Every(100);

            MaexSectionState.Bind(tree, targets.OfType<AvatarMaexComponent>());

            return tree;
        }

        /// <summary>
        ///     Free Edit unlocks the weight, so the slider (which only covers 0 to 1) gives way to a plain number field
        ///     that takes any value, the way the VRChat constraint inspector does it.
        /// </summary>
        private void SetWeightRow(VisualElement tree)
        {
            var free = serializedObject != null && serializedObject.FindProperty("freeEdit") is { boolValue: true };

            var slider = tree.Q<VisualElement>("weight");
            var field = tree.Q<VisualElement>("weightFree");
            if (slider != null) slider.style.display = free ? DisplayStyle.None : DisplayStyle.Flex;
            if (field != null) field.style.display = free ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>
        ///     Greys out the values a locked constraint keeps as they are: while it is locked the constraint evaluates
        ///     with the offsets it already has, so editing them would do nothing. The affected axes and the decimals stay
        ///     editable, they are not offsets.
        /// </summary>
        private void SetLockedRows(VisualElement tree)
        {
            var locked = serializedObject != null && serializedObject.FindProperty("locked") is { boolValue: true };

            foreach (var element in tree.Query<VisualElement>(className: "maex-lockable").ToList())
                element.SetEnabled(!locked);
        }

        /// <summary>
        ///     Shows the warning that says the component is thrown away by the build, which is only true while the
        ///     editor-only flag is on.
        /// </summary>
        private void SetEditorOnlyInfo(VisualElement tree)
        {
            var info = tree.Q<HelpBox>("editorOnlyInfo");
            if (info == null) return;

            var editorOnly = targets.OfType<ModularAvatarExtensionsConstraintBase>().Any(c => c.editorOnly);
            info.style.display = editorOnly ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void Run(string undoName, Action<ModularAvatarExtensionsConstraintBase> action, VisualElement tree)
        {
            foreach (var wrapper in targets.OfType<ModularAvatarExtensionsConstraintBase>())
            {
                Undo.RecordObject(wrapper, undoName);
                action(wrapper);
                EditorUtility.SetDirty(wrapper);
            }

            // The buttons write the fields on the component, so the serialized copy behind the bound fields is stale.
            serializedObject.Update();
            tree.Bind(serializedObject);
        }
    }
}

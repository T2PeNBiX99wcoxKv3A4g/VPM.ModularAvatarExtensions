using System;
using System.Linq;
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

            return tree;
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

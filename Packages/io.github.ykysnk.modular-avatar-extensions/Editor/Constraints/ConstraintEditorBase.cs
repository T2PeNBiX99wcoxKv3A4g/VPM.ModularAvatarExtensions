using UnityEditor;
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
            return uxml == null ? CreateUxmlImportErrorUI() : uxml.CloneTree();
        }
    }
}

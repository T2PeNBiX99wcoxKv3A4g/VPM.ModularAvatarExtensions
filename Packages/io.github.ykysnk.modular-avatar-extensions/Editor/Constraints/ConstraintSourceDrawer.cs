using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.utils.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Constraints
{
    /// <summary>
    ///     Draws one source of a constraint: the object, its weight, and the offsets a parent constraint reads from it.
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
            tree.UILocalize(false);
            tree.Bind(property.serializedObject);
            return tree;
        }
    }
}

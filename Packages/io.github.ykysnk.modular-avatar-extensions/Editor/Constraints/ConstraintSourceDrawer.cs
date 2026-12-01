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

            // The constraint's Free Edit unlocks every weight, the source weights included, so this row follows the
            // flag of the component the source belongs to.
            SetWeightRow(tree, property);
            tree.schedule.Execute(() => SetWeightRow(tree, property)).Every(100);

            return tree;
        }

        private static void SetWeightRow(VisualElement tree, SerializedProperty property)
        {
            var serializedObject = property.serializedObject;
            var free = serializedObject != null && serializedObject.FindProperty("freeEdit") is { boolValue: true };

            var slider = tree.Q<VisualElement>("weight");
            var field = tree.Q<VisualElement>("weightFree");
            if (slider != null) slider.style.display = free ? DisplayStyle.None : DisplayStyle.Flex;
            if (field != null) field.style.display = free ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}

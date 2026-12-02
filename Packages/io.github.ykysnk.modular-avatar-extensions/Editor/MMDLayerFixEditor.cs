using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [CustomEditor(typeof(ModularAvatarExtensionsMmdLayerFix))]
    [CanEditMultipleObjects]
    internal class MMDLayerFixEditor : MaexEditor
    {
        private const string ParametersPath = "parameters";

        [SerializeField] private VisualTreeAsset? uxml;

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var tree = uxml!.CloneTree();

            var list = tree.Q<ListView>("parameters");
            if (list != null)
            {
                list.makeItem = () => new MaexStringField();
                list.bindItem = (element, index) =>
                {
                    if (element is not MaexStringField field) return;

                    // The property is looked up again: a row is reused after the list is rebuilt, and the copy held by
                    // a previous binding can be stale.
                    var array = serializedObject.FindProperty(ParametersPath);
                    if (array == null || index < 0 || index >= array.arraySize) return;
                    field.BindProperty(array.GetArrayElementAtIndex(index));
                };
            }

            return tree;
        }
    }
}

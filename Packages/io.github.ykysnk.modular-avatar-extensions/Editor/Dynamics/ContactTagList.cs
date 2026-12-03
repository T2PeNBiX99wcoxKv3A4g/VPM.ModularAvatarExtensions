#if MAEX_VRCSDK3_BASE
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using UnityEditor;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    /// <summary>
    ///     The collision tags of a contact, drawn as rows of this package: each tag and the button that offers the tags
    ///     VRChat suggests. The list itself stays the one the uxml asks for, so adding, reordering and removing keep
    ///     working the way they do for every other list.
    /// </summary>
    internal static class ContactTagList
    {
        internal static void Bind(VisualElement tree, SerializedObject serializedObject)
        {
            var list = tree.Q<ListView>("collisionTags");
            if (list == null) return;

            list.makeItem = () => new CollisionTagField();
            list.bindItem = (element, index) =>
            {
                if (element is not CollisionTagField field) return;

                // The property is looked up again: a row is reused after the list is rebuilt, and the copy held by a
                // previous binding can be stale.
                var array = serializedObject.FindProperty("collisionTags");
                if (array == null || index < 0 || index >= array.arraySize) return;
                field.BindProperty(array.GetArrayElementAtIndex(index));
            };

            list.itemsAdded += _ => RefreshHint(tree, serializedObject);
            list.itemsRemoved += _ => RefreshHint(tree, serializedObject);
            list.itemsSourceChanged += () => RefreshHint(tree, serializedObject);
            RefreshHint(tree, serializedObject);
        }

        /// <summary>A contact with no tag never matches anything, which the warning under the list says.</summary>
        private static void RefreshHint(VisualElement tree, SerializedObject serializedObject)
        {
            var hint = tree.Q<HelpBox>("tagHint");
            var tags = serializedObject.FindProperty("collisionTags");
            if (hint == null || tags == null) return;

            hint.style.display = tags.arraySize > 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}
#endif

using System;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements
{
    /// <summary>
    ///     Replaces the property fields of <see cref="AvatarObjectReference" /> with
    ///     <see cref="AvatarObjectReferenceField" />.
    ///     <para>
    ///         A property drawer of the reference would have to be registered for the type, and Modular Avatar already
    ///         has one; Unity keeps only one drawer per type and warns about the duplicate. Swapping the fields the
    ///         uxml asks for keeps Modular Avatar's drawer untouched for every other package, and still gives this
    ///         package a control that follows its own style sheet.
    ///     </para>
    /// </summary>
    internal static class MaexReferenceFields
    {
        /// <summary>Replaces every property field of the tree that is bound to an avatar object reference.</summary>
        internal static void Apply(VisualElement root, SerializedObject serializedObject)
        {
            foreach (var field in root.Query<PropertyField>().ToList())
            {
                var property = Resolve(field, serializedObject);
                if (property == null) continue;
                Replace(field, property);
            }

            ApplyLists(root, serializedObject);
        }

        /// <summary>
        ///     Gives the lists of plain avatar object references the same field as rows. Their entries are drawn by the
        ///     drawer of the type, which is Modular Avatar's IMGUI one, so the rows would be IMGUI containers. Lists
        ///     whose entries are richer than a reference, such as the sources of a constraint, keep their own drawer.
        /// </summary>
        private static void ApplyLists(VisualElement root, SerializedObject serializedObject)
        {
            foreach (var list in root.Query<ListView>().ToList())
            {
                var property = ListProperty(list, serializedObject);
                if (property == null) continue;

                var path = property.propertyPath;
                list.makeItem = () => new AvatarObjectReferenceField();
                list.bindItem = (element, index) =>
                {
                    if (element is not AvatarObjectReferenceField field) return;

                    // The property is looked up again: a row is reused after the list is rebuilt, and the copy held
                    // by a previous binding can be stale.
                    var array = serializedObject.FindProperty(path);
                    if (array == null || index < 0 || index >= array.arraySize) return;
                    field.BindProperty(array.GetArrayElementAtIndex(index));
                };

                // The height the class asks for keeps the selection box around a two-line drawer. These rows are the
                // one-line field, so it would only leave an empty band under every entry.
                list.RemoveFromClassList("maex-list--rows");
            }
        }

        /// <summary>The array property of a list when it holds plain avatar object references, otherwise null.</summary>
        private static SerializedProperty? ListProperty(ListView list, SerializedObject serializedObject)
        {
            var bindingPath = list.bindingPath;
            if (string.IsNullOrEmpty(bindingPath)) return null;

            var property = serializedObject.FindProperty(bindingPath);
            if (property is not { isArray: true }) return null;
            if (!property.arrayElementType.EndsWith(nameof(AvatarObjectReference), StringComparison.Ordinal)) return null;

            return property;
        }

        /// <summary>
        ///     Replaces one property field with the reference field. Returns null when the field has no parent to take
        ///     its place in.
        /// </summary>
        internal static AvatarObjectReferenceField? Replace(PropertyField field, SerializedProperty property)
        {
            var parent = field.parent;
            if (parent == null) return null;

            var control = new AvatarObjectReferenceField
            {
                label = field.label,
                name = field.name
            };

            foreach (var className in field.GetClasses().Where(c => c.StartsWith("maex-")))
                control.AddToClassList(className);
            control.SetEnabled(field.enabledSelf);

            var index = parent.IndexOf(field);
            parent.Insert(index, control);
            parent.Remove(field);

            control.BindProperty(property);
            return control;
        }

        /// <summary>The property of the field when it holds an avatar object reference, otherwise null.</summary>
        private static SerializedProperty? Resolve(PropertyField field, SerializedObject serializedObject)
        {
            var bindingPath = field.bindingPath;
            if (string.IsNullOrEmpty(bindingPath)) return null;

            var property = serializedObject.FindProperty(bindingPath);
            if (property == null) return null;
            if (property.propertyType != SerializedPropertyType.Generic) return null;

            return property.type == nameof(AvatarObjectReference) ? property : null;
        }
    }
}
using UnityEditor;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements
{
    /// <summary>
    ///     One string of a list, drawn as a row: a text field with no label that writes the entry it was given.
    ///     <para>
    ///         The rows a bound list builds for itself show the name of the entry they stand for ("Element 0"), which is
    ///         noise when the entry is the name. They also bind through Unity's own row, which is a property field with
    ///         a label box; this is the field itself.
    ///     </para>
    /// </summary>
    internal class MaexStringField : TextField
    {
        private SerializedProperty? _property;

        /// <summary>The property path the row was bound to, so a list menu can tell which entry it shows.</summary>
        internal string? boundPropertyPath => _property?.propertyPath;

        internal MaexStringField()
        {
            label = "";
            AddToClassList("maex-grow");
            RegisterCallback<ChangeEvent<string>>(OnChanged);
        }

        /// <summary>Binds the field to a string property of the list, taking the value it already has.</summary>
        internal void BindProperty(SerializedProperty property)
        {
            _property = property;
            SetValueWithoutNotify(property.stringValue);
        }

        private void OnChanged(ChangeEvent<string> evt)
        {
            var property = _property;
            if (property == null) return;
            if (property.stringValue == evt.newValue) return;

            var serializedObject = property.serializedObject;
            Undo.RecordObjects(serializedObject.targetObjects, "Edit List Entry");
            property.stringValue = evt.newValue;
            serializedObject.ApplyModifiedProperties();
        }
    }
}

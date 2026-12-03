using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements
{
    /// <summary>
    ///     Edits a quaternion property as the three angles the VRChat inspectors show. A quaternion drawn by a property
    ///     field takes four rows, which runs out of the panel; the angles take one, the same as a position.
    /// </summary>
    internal static class MaexRotationField
    {
        /// <summary>Replaces the property field called <paramref name="name" /> with an angle field.</summary>
        internal static void Bind(VisualElement tree, SerializedObject serializedObject, string name = "rotation")
        {
            var field = tree.Q<PropertyField>(name);
            var property = serializedObject.FindProperty(name);
            if (field?.parent == null || property == null) return;

            var parent = field.parent;
            var euler = new Vector3Field(field.label)
            {
                name = field.name
            };

            parent.Insert(parent.IndexOf(field), euler);
            parent.Remove(field);

            euler.SetValueWithoutNotify(property.quaternionValue.eulerAngles);

            euler.RegisterValueChangedCallback(evt =>
            {
                property.quaternionValue = Quaternion.Euler(evt.newValue);
                serializedObject.ApplyModifiedProperties();
            });

            // The same rotation reads back as different angles (90 and 270 are one rotation), so the field is only
            // refilled when it is not the one being edited.
            var editing = false;
            euler.RegisterCallback<FocusInEvent>(_ => editing = true);
            euler.RegisterCallback<FocusOutEvent>(_ => editing = false);

            euler.TrackPropertyValue(property, changed =>
            {
                if (editing) return;
                euler.SetValueWithoutNotify(changed.quaternionValue.eulerAngles);
            });
        }
    }
}

using System;
using UnityEditor;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements
{
    /// <summary>
    ///     One parameter of the MMD layer fix as a row: its name and the type it stands for, laid out the way the
    ///     param-only object lists its parameters.
    /// </summary>
    internal class MmdParameterField : VisualElement
    {
        private const string NamePath = "paramName";
        private const string TypePath = "paramType";

        private readonly MaexStringField _name;
        private readonly EnumField _type;
        private SerializedProperty? _property;

        internal MmdParameterField()
        {
            AddToClassList("maex-row");
            AddToClassList("maex-grow");

            _name = new();
            _name.AddToClassList("maex-grow");

            _type = new(ParamData.Type.Float)
            {
                label = ""
            };
            _type.style.width = Length.Percent(22);
            _type.style.marginLeft = 4;
            _type.RegisterCallback<ChangeEvent<Enum>>(OnTypeChanged);

            Add(_name);
            Add(_type);
        }

        /// <summary>The property path of the entry the row shows, so a list menu can tell which one it is.</summary>
        internal string? boundPropertyPath => _property?.propertyPath;

        /// <summary>Binds the row to one entry of the parameter list.</summary>
        internal void BindProperty(SerializedProperty property)
        {
            _property = property;

            var name = property.FindPropertyRelative(NamePath);
            if (name != null) _name.BindProperty(name);

            var type = property.FindPropertyRelative(TypePath);
            if (type != null) _type.SetValueWithoutNotify((ParamData.Type)type.intValue);
        }

        private void OnTypeChanged(ChangeEvent<Enum> evt)
        {
            var property = _property;
            if (property == null || evt.newValue is not ParamData.Type type) return;

            var propertyType = property.FindPropertyRelative(TypePath);
            if (propertyType == null || propertyType.intValue == (int)type) return;

            var serializedObject = property.serializedObject;
            Undo.RecordObjects(serializedObject.targetObjects, "Change Parameter Type");
            propertyType.intValue = (int)type;
            serializedObject.ApplyModifiedProperties();
        }
    }
}
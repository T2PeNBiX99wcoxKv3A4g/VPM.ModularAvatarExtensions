using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
using RuntimeUtil = nadena.dev.ndmf.runtime.RuntimeUtil;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements
{
    /// <summary>
    ///     Field for an <see cref="AvatarObjectReference" />.
    ///     <para>
    ///         The reference is a path from the avatar root, so the field cannot bind an object field to it directly: it
    ///         resolves the path to show the object it currently points at, and writes both the path and the object back
    ///         when another one is picked. Modular Avatar draws the same thing with IMGUI, which a UI Toolkit inspector
    ///         can only host as an IMGUI container, so it never looks like the rest of the panel.
    ///     </para>
    /// </summary>
    internal class AvatarObjectReferenceField : VisualElement
    {
        internal const string ClassName = "maex-object-reference";
        internal const string MissingClassName = ClassName + "--missing";
        internal const string RowClassName = ClassName + "__row";

        private const string ReferencePathFieldName = "referencePath";
        private const string TargetObjectFieldName = "targetObject";

        private readonly Button _clear;
        private readonly Label _missing;
        private readonly ObjectField _objectField;
        private SerializedProperty? _property;

        internal AvatarObjectReferenceField()
        {
            AddToClassList(ClassName);

            var row = new VisualElement
            {
                name = "row"
            };
            row.AddToClassList(RowClassName);

            _objectField = new ObjectField
            {
                objectType = typeof(GameObject),
                allowSceneObjects = true
            };
            _objectField.AddToClassList("maex-grow");
            _objectField.RegisterValueChangedCallback(OnObjectChanged);

            _clear = new Button(Clear)
            {
                text = "×"
            };
            _clear.AddToClassList(ClassName + "__clear");

            row.Add(_objectField);
            row.Add(_clear);
            Add(row);

            _missing = new()
            {
                name = "missing"
            };
            _missing.AddToClassList("maex-hint");
            Add(_missing);

            SetReference(null);

            // Reverting the component, undo, or another inspector editing the same reference leaves the field behind.
            // It is scheduled once here so a list that reuses this element does not stack refresh timers.
            schedule.Execute(Refresh).Every(250);
        }

        /// <summary>Label of the object field. Holds the localization key until the inspector is localized.</summary>
        internal string label
        {
            get => _objectField.label;
            set => _objectField.label = value;
        }

        /// <summary>
        ///     Binds the field to the property of an <see cref="AvatarObjectReference" />. The property is kept instead of
        ///     a binding path, so a row of a list can bind it while it is built.
        /// </summary>
        internal void BindProperty(SerializedProperty property)
        {
            _property = property;
            Refresh();
        }

        private void Refresh()
        {
            var property = _property;
            if (property == null) return;

            var avatar = AvatarRoot();
            var current = avatar == null ? null : AvatarObjectReference.Get(property);
            var path = property.FindPropertyRelative(ReferencePathFieldName)?.stringValue ?? "";

            SetReference(current);
            SetMissing(avatar == null
                ? string.IsNullOrEmpty(path) ? "" : path
                : current == null && !string.IsNullOrEmpty(path)
                    ? path
                    : "");
            _clear.style.display = string.IsNullOrEmpty(path) ? DisplayStyle.None : DisplayStyle.Flex;

            // Without an avatar there is no root to write a path against; the stored path is shown instead.
            _objectField.SetEnabled(avatar != null);
        }

        private void SetReference(GameObject? value)
        {
            if (_objectField.value != value) _objectField.SetValueWithoutNotify(value);
        }

        private void SetMissing(string path)
        {
            var missing = !string.IsNullOrEmpty(path);
            EnableInClassList(MissingClassName, missing);
            _missing.style.display = missing ? DisplayStyle.Flex : DisplayStyle.None;
            _missing.text = path;
            _missing.tooltip = missing ? path : "";
        }

        private void Clear()
        {
            Write(null);
        }

        private void OnObjectChanged(ChangeEvent<Object> evt)
        {
            var avatar = AvatarRoot();
            var gameObject = evt.newValue as GameObject;

            // An object outside this avatar has no path to be referenced by, so it is not written and the field falls
            // back to what the reference actually holds.
            if (avatar == null || gameObject != null && RuntimeUtil.FindAvatarInParents(gameObject.transform) != avatar)
            {
                Refresh();
                return;
            }

            Write(gameObject);
        }

        private void Write(GameObject? gameObject)
        {
            var property = _property;
            if (property == null) return;

            var serializedObject = property.serializedObject;
            serializedObject.Update();

            var reference = new AvatarObjectReference(gameObject);
            property.FindPropertyRelative(ReferencePathFieldName).stringValue = reference.referencePath;
            property.FindPropertyRelative(TargetObjectFieldName).objectReferenceValue = gameObject;

            serializedObject.ApplyModifiedProperties();
            Refresh();
        }

        /// <summary>
        ///     The avatar every edited component belongs to, or null when they are not all in the same one: a path
        ///     relative to one avatar would not resolve for the others.
        /// </summary>
        private Transform? AvatarRoot()
        {
            var property = _property;
            if (property?.serializedObject == null) return null;

            Transform? root = null;
            foreach (var target in property.serializedObject.targetObjects)
            {
                if (target is not Component component) return null;

                var avatar = RuntimeUtil.FindAvatarInParents(component.transform);
                if (avatar == null) return null;

                if (root == null) root = avatar;
                else if (root != avatar) return null;
            }

            return root;
        }
    }
}
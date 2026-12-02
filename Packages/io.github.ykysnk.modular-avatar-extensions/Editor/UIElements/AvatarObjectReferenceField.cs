using System;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
using RuntimeUtil = nadena.dev.ndmf.runtime.RuntimeUtil;
using L10n = io.github.ykysnk.Localization.Editor.LocalizationHelper;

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
    ///     <para>
    ///         A path that no longer resolves replaces the object field with the path itself, and the edit button turns
    ///         it into a text field, so a reference can be repaired without finding the object in the scene first.
    ///     </para>
    /// </summary>
    internal class AvatarObjectReferenceField : VisualElement
    {
        internal const string ClassName = "maex-object-reference";
        internal const string MissingClassName = ClassName + "--missing";
        internal const string RowClassName = ClassName + "__row";

        private const string NoAvatarKey = "label.reference_field.no_avatar";
        private const string EditPathKey = "label.reference_field.edit_path";
        private const string PathNotFoundKey = "error.reference_path_not_found";

        private const string ReferencePathFieldName = "referencePath";
        private const string TargetObjectFieldName = "targetObject";

        private readonly Button _clear;
        private readonly Button _edit;
        private readonly Label _hint;
        private readonly Label _label;
        private readonly Label _missing;
        private readonly ObjectField _objectField;
        private readonly TextField _path;
        private bool _editing;
        private string _labelKey = "";
        private SerializedProperty? _property;

        internal AvatarObjectReferenceField()
        {
            AddToClassList(ClassName);

            var row = new VisualElement
            {
                name = "row"
            };
            row.AddToClassList(RowClassName);

            // The label is ours so it stays in place when the object field is swapped for the path or for the hint.
            _label = new()
            {
                name = "label"
            };
            _label.AddToClassList("unity-base-field__label");
            _label.AddToClassList(ClassName + "__label");

            // Nothing sets a label on a field that is a list row, and the label would otherwise reserve its width.
            _label.style.display = DisplayStyle.None;

            _objectField = new()
            {
                objectType = typeof(GameObject),
                allowSceneObjects = true
            };
            _objectField.AddToClassList("maex-grow");
            _objectField.labelElement.style.display = DisplayStyle.None;
            _objectField.RegisterValueChangedCallback(OnObjectChanged);

            _missing = new()
            {
                name = "missing"
            };
            _missing.AddToClassList("maex-grow");
            _missing.AddToClassList(ClassName + "__missing");

            _path = new()
            {
                name = "path"
            };
            _path.AddToClassList("maex-grow");
            _path.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
                evt.StopPropagation();
                CommitPath();
            });
            // Leaving the field, or clicking anywhere else, keeps what was typed.
            _path.RegisterCallback<FocusOutEvent>(_ => CommitPath());

            _hint = new()
            {
                name = "hint"
            };
            _hint.AddToClassList("maex-grow");
            _hint.AddToClassList("maex-hint");

            _edit = new(ToggleEdit)
            {
                text = "...",
                tooltip = S(EditPathKey)
            };
            _edit.AddToClassList(ClassName + "__button");

            _clear = new(Clear)
            {
                text = "x"
            };
            _clear.AddToClassList(ClassName + "__button");

            row.Add(_label);
            row.Add(_objectField);
            row.Add(_missing);
            row.Add(_path);
            row.Add(_hint);
            row.Add(_edit);
            row.Add(_clear);
            Add(row);

            SetEditing(false);
            SetReference(null);

            // Reverting the component, undo, or another inspector editing the same reference leaves the field behind.
            // It is scheduled once here so a list that reuses this element does not stack refresh timers.
            schedule.Execute(Refresh).Every(250);
        }

        /// <summary>The property path the row was bound to, so a list menu can tell which entry it shows.</summary>
        internal string? boundPropertyPath => _property?.propertyPath;

        /// <summary>Label of the field. Holds the localization key, so switching the language updates it.</summary>
        internal string label
        {
            get => _labelKey;
            set
            {
                _labelKey = value ?? "";
                _label.text = S(_labelKey);

                // A row of a list is the field on its own and has no label; an empty label element would keep the
                // column it was styled for and leave a gap in front of the field.
                _label.style.display = string.IsNullOrEmpty(_labelKey) ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }

        /// <summary>Raised after the field wrote a reference, for the drawers that need to react to the new object.</summary>
        internal event Action? changed;

        private static string S(string key) => L10n.For(typeof(MaexEditor)).S(key);

        /// <summary>
        ///     Binds the field to the property of an <see cref="AvatarObjectReference" />. The property is kept instead of
        ///     a binding path, so a row of a list can bind it while it is built.
        /// </summary>
        internal void BindProperty(SerializedProperty property)
        {
            _property = property;
            _editing = false;
            Refresh();
        }

        private void Refresh()
        {
            var property = _property;
            if (property == null) return;

            var avatar = AvatarRoot();
            var path = property.FindPropertyRelative(ReferencePathFieldName)?.stringValue ?? "";
            var current = avatar == null ? null : Resolve(avatar, property);

            var hasAvatar = avatar != null;
            var missing = hasAvatar && current == null && !string.IsNullOrEmpty(path);

            SetReference(current);
            EnableInClassList(MissingClassName, missing);

            _label.text = S(_labelKey);

            _objectField.style.display = hasAvatar && !_editing && !missing ? DisplayStyle.Flex : DisplayStyle.None;
            _missing.style.display = missing && !_editing ? DisplayStyle.Flex : DisplayStyle.None;
            _missing.text = missing ? path : "";
            _missing.tooltip = missing ? S(PathNotFoundKey) : "";
            _path.style.display = hasAvatar && _editing ? DisplayStyle.Flex : DisplayStyle.None;
            _hint.style.display = hasAvatar ? DisplayStyle.None : DisplayStyle.Flex;
            _hint.text = hasAvatar ? "" : S(NoAvatarKey);

            _edit.style.display = hasAvatar && !_editing ? DisplayStyle.Flex : DisplayStyle.None;
            _clear.style.display = hasAvatar && !_editing && !string.IsNullOrEmpty(path)
                ? DisplayStyle.Flex
                : DisplayStyle.None;
        }

        private void SetReference(GameObject? value)
        {
            if (_objectField.value != value) _objectField.SetValueWithoutNotify(value);
        }

        private void SetEditing(bool editing)
        {
            _editing = editing;
            if (!editing) return;

            var path = _property?.FindPropertyRelative(ReferencePathFieldName)?.stringValue ?? "";
            _path.SetValueWithoutNotify(path);
            _path.schedule.Execute(() =>
            {
                _path.Focus();
                _path.SelectAll();
            });
        }

        private void ToggleEdit()
        {
            if (_editing)
            {
                CommitPath();
                return;
            }

            SetEditing(true);
            Refresh();
        }

        /// <summary>
        ///     Takes what was typed: a path that resolves becomes the reference, and one that does not is kept as the
        ///     path alone, so it can be corrected later instead of being thrown away.
        /// </summary>
        private void CommitPath()
        {
            if (!_editing) return;

            var avatar = AvatarRoot();
            var typed = _path.value?.Trim() ?? "";

            SetEditing(false);
            if (avatar == null) return;

            var gameObject = Resolve(avatar, typed);
            Write(gameObject, gameObject == null ? typed : null);
        }

        private static GameObject? Resolve(Transform avatar, string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (path == AvatarObjectReference.AVATAR_ROOT) return avatar.gameObject;

            var found = avatar.Find(path);
            return found == null ? null : found.gameObject;
        }

        private new void Clear()
        {
            Write(null);
        }

        private void OnObjectChanged(ChangeEvent<Object> evt)
        {
            var avatar = AvatarRoot();
            var gameObject = evt.newValue as GameObject;

            // An object outside this avatar has no path to be referenced by, so it is not written and the field falls
            // back to what the reference actually holds.
            if (avatar == null ||
                gameObject != null && RuntimeUtil.FindAvatarInParents(gameObject.transform) != avatar)
            {
                Refresh();
                return;
            }

            Write(gameObject);
        }

        /// <summary>
        ///     Writes the reference. A <paramref name="path" /> is written as it is, which is how a path that does not
        ///     resolve yet is stored; otherwise the path of the object is used.
        /// </summary>
        private void Write(GameObject? gameObject, string? path = null)
        {
            var property = _property;
            if (property == null) return;

            var serializedObject = property.serializedObject;
            serializedObject.Update();

            var reference = new AvatarObjectReference(gameObject);
            property.FindPropertyRelative(ReferencePathFieldName).stringValue = path ?? reference.referencePath ?? "";
            property.FindPropertyRelative(TargetObjectFieldName).objectReferenceValue = gameObject;

            serializedObject.ApplyModifiedProperties();
            Refresh();
            changed?.Invoke();
        }

        /// <summary>
        ///     Resolves the object a reference points at, for showing it. An empty path is nothing at all:
        ///     <see cref="Transform.Find" /> would answer the avatar root itself for it, which is why Modular Avatar's own
        ///     <c>AvatarObjectReference.Get(SerializedProperty)</c> is not used here.
        /// </summary>
        internal static GameObject? Resolve(SerializedProperty reference)
        {
            if (reference.serializedObject?.targetObject is not Component component) return null;

            var avatar = RuntimeUtil.FindAvatarInParents(component.transform);
            return avatar == null ? null : Resolve(avatar, reference);
        }

        internal static GameObject? Resolve(Transform avatar, SerializedProperty reference)
        {
            var target = reference.FindPropertyRelative(TargetObjectFieldName)?.objectReferenceValue as GameObject;
            var path = reference.FindPropertyRelative(ReferencePathFieldName)?.stringValue ?? "";

            // A target object inside this avatar wins over the path: it is what the reference was last set to.
            if (target != null && (target.transform == avatar || target.transform.IsChildOf(avatar))) return target;

            if (string.IsNullOrEmpty(path)) return null;
            if (path == AvatarObjectReference.AVATAR_ROOT) return avatar.gameObject;

            var found = avatar.Find(path);
            return found == null ? null : found.gameObject;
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
using System;
using io.github.ykysnk.Localization.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements
{
    /// <summary>
    ///     One collision tag of a contact, drawn the way the VRChat inspector draws it: the suggested tag on the left,
    ///     which opens the list of the ones VRChat offers, and the tag itself on the right.
    ///     <para>
    ///         The left side names the suggestion the tag matches, or Custom when it matches none, so a tag that came
    ///         from the list still reads as the list entry it was taken from after the field was edited. The right side
    ///         stays free, and typing into it turns the left side into Custom.
    ///     </para>
    /// </summary>
    internal class CollisionTagField : VisualElement
    {
        /// <summary>The tags the VRChat inspector offers, in the order and grouping it offers them.</summary>
        private static readonly string[] SuggestedTags =
        {
            "Body Parts/Head", "Body Parts/Torso", "Body Parts/Hand", "Body Parts/Hand L", "Body Parts/Hand R",
            "Body Parts/Foot", "Body Parts/Foot L", "Body Parts/Foot R", "Body Parts/Finger", "Body Parts/Finger L",
            "Body Parts/Finger R", "Body Parts/Finger Index", "Body Parts/Finger Middle", "Body Parts/Finger Ring",
            "Body Parts/Finger Little", "Body Parts/Finger Index L", "Body Parts/Finger Middle L",
            "Body Parts/Finger Ring L", "Body Parts/Finger Little L", "Body Parts/Finger Index R",
            "Body Parts/Finger Middle R", "Body Parts/Finger Ring R", "Body Parts/Finger Little R",
            "Object Traits/Elements/Hot", "Object Traits/Elements/Cold", "Object Traits/Elements/Fire",
            "Object Traits/Elements/Freezer", "Object Traits/Elements/Wet", "Object Traits/Elements/Water",
            "Object Traits/Elements/Wind", "Object Traits/Combat/Weapon", "Object Traits/Combat/Shield",
            "Object Traits/Combat/Damage", "Object Traits/Combat/Damage Blunt", "Object Traits/Combat/Damage Sharp",
            "Object Traits/Combat/Ammunition", "Object Traits/Combat/Projectile",
            "Object Traits/Interaction/Consumable", "Object Traits/Interaction/Consumable Food",
            "Object Traits/Interaction/Consumable Drink", "Object Traits/Interaction/Brush",
            "Object Traits/Interaction/Dye"
        };

        private readonly Button _picker;
        private readonly TextField _tag;
        private SerializedProperty? _property;

        internal CollisionTagField()
        {
            AddToClassList("maex-tag-row");

            _picker = new Button(OpenMenu)
            {
                tooltip = "label.contact.pick_tag".S()
            };
            _picker.AddToClassList("maex-tag-picker");
            Add(_picker);

            _tag = new TextField
            {
                label = ""
            };
            _tag.AddToClassList("maex-grow");
            Add(_tag);

            _tag.RegisterValueChangedCallback(OnChanged);
            RefreshPicker();
        }

        /// <summary>The property path the row was bound to, so a list menu can tell which entry it shows.</summary>
        internal string? boundPropertyPath => _property?.propertyPath;

        /// <summary>Binds the field to a tag of the list, taking the value it already has.</summary>
        internal void BindProperty(SerializedProperty property)
        {
            _property = property;
            _tag.SetValueWithoutNotify(property.stringValue);
            RefreshPicker();
        }

        private void OnChanged(ChangeEvent<string> evt) => Apply(evt.newValue);

        /// <summary>Writes the tag into the entry, as one undo step.</summary>
        private void Apply(string value)
        {
            _tag.SetValueWithoutNotify(value);

            var property = _property;
            if (property != null && property.stringValue != value)
            {
                var serializedObject = property.serializedObject;
                Undo.RecordObjects(serializedObject.targetObjects, "Change Collision Tag");
                property.stringValue = value;
                serializedObject.ApplyModifiedProperties();
            }

            RefreshPicker();
        }

        /// <summary>Names the suggestion the current tag matches, or Custom when it matches none.</summary>
        private void RefreshPicker() => _picker.text = PathOf(_tag.value) ?? "label.contact.custom".S();

        /// <summary>The menu of suggested tags, grouped the way the paths name them.</summary>
        private void OpenMenu()
        {
            var current = _property?.stringValue ?? _tag.value;
            var menu = new GenericMenu();

            menu.AddItem(new GUIContent("label.contact.custom".S()), PathOf(current) == null, () => Apply(""));

            foreach (var path in SuggestedTags)
            {
                var tag = TagOf(path);
                menu.AddItem(new GUIContent(path), string.Equals(current, tag, StringComparison.Ordinal),
                    () => Apply(tag));
            }

            // A menu drops in screen coordinates. The element lives in a window, and the GUI conversion does not know
            // which one here, so the window that holds the panel supplies the corner the element sits at.
            var bounds = _picker.worldBound;
            var window = WindowOf(_picker);
            var scale = EditorGUIUtility.pixelsPerPoint;
            var corner = window != null
                ? (Vector2)window.position.position + bounds.position * scale
                : GUIUtility.GUIToScreenPoint(bounds.position);

            menu.DropDown(new Rect(corner, bounds.size * scale));
        }

        /// <summary>The window whose panel holds the element, which is the one that knows where it sits on the screen.</summary>
        private static EditorWindow? WindowOf(VisualElement element)
        {
            var panel = element.panel;
            if (panel == null) return null;

            foreach (var window in Resources.FindObjectsOfTypeAll<EditorWindow>())
                if (window != null && window.rootVisualElement?.panel == panel)
                    return window;

            return null;
        }

        /// <summary>The suggested path whose tag is this one, or null when it is a tag of its own.</summary>
        private static string? PathOf(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;

            foreach (var path in SuggestedTags)
                if (string.Equals(TagOf(path), tag, StringComparison.Ordinal))
                    return path;

            return null;
        }

        /// <summary>The tag a suggested path names, which is its last part with the spaces taken out.</summary>
        private static string TagOf(string path)
        {
            var slash = path.LastIndexOf('/');
            return (slash < 0 ? path : path[(slash + 1)..]).Replace(" ", "");
        }
    }
}

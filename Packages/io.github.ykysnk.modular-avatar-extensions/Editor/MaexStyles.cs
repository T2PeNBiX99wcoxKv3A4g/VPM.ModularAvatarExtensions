using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    /// <summary>
    ///     Loads the package inspector stylesheet once per domain and applies it to a tree. Inspectors get it from
    ///     <see cref="MaexEditor" />, the property drawers apply it themselves.
    /// </summary>
    internal static class MaexStyles
    {
        internal const string StyleSheetPath =
            "Packages/io.github.ykysnk.modular-avatar-extensions/Editor/Styles/MAEXInspector.uss";

        private const string HelpBoxIconPrefix = "unity-help-box__icon--";

        private static StyleSheet? _styleSheet;
        private static bool _warned;

        private static StyleSheet? Inspector
        {
            get
            {
                if (_styleSheet != null) return _styleSheet;
                _styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(StyleSheetPath);
                if (_styleSheet != null || _warned) return _styleSheet;
                _warned = true;
                Debug.LogWarning($"{nameof(MaexStyles)}: inspector stylesheet not found at {StyleSheetPath}");
                return _styleSheet;
            }
        }

        internal static void Apply(VisualElement element)
        {
            var styleSheet = Inspector;
            if (styleSheet != null)
                element.styleSheets.Add(styleSheet);
        }

        /// <summary>
        ///     Marks the <see cref="HelpBox" /> elements in a tree with the type they show. Unity only puts the message
        ///     type on the icon, so the stylesheet cannot colour the box itself without this.
        /// </summary>
        internal static void StyleHelpBoxes(VisualElement root)
        {
            foreach (var box in root.Query<HelpBox>().ToList())
            {
                box.AddToClassList("maex-help-box");

                var icon = box.Q(className: "unity-help-box__icon");
                if (icon == null) continue;

                foreach (var iconClass in icon.GetClasses())
                {
                    if (!iconClass.StartsWith(HelpBoxIconPrefix, System.StringComparison.Ordinal)) continue;
                    box.AddToClassList($"maex-help-box--{iconClass.Substring(HelpBoxIconPrefix.Length)}");
                    break;
                }
            }
        }

        /// <summary>
        ///     Styles a warning, error or info box that stands alone (a property drawer returning one instead of its
        ///     tree), so it looks the same as the boxes inside an inspector.
        /// </summary>
        internal static VisualElement StyleStandalone(VisualElement element)
        {
            element.AddToClassList("maex-property");
            Apply(element);
            StyleHelpBoxes(element);
            return element;
        }

        /// <summary>
        ///     Re-measures the lists once the tree is attached. A virtualized list caches the height it measured for each
        ///     row, and rows measured before the stylesheet applied keep that stale height (the selection then covers a
        ///     different box than the row chip).
        /// </summary>
        internal static void RefreshListsOnAttach(VisualElement root)
        {
            root.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                // Rebuild drops the cached row heights; a second pass after the drawers laid out picks up the final
                // height (a row measured before its content grew would leave the selection covering only part of it).
                root.schedule.Execute(() =>
                {
                    foreach (var list in root.Query<ListView>().ToList())
                        list.Rebuild();
                });

                root.schedule.Execute(() =>
                {
                    foreach (var list in root.Query<ListView>().ToList())
                        list.RefreshItems();
                }).ExecuteLater(120);
            });
        }

        /// <summary>
        ///     Flattens the popup the localization helper appends to an inspector. Its own styling wins over the
        ///     stylesheet, and the picker rebuilds the popup when it is attached, so this runs again on every layout.
        /// </summary>
        internal static void StyleLanguagePicker(VisualElement root)
        {
            var picker = root.Q(className: "language-picker");
            if (picker == null) return;

            picker.RegisterCallback<GeometryChangedEvent>(_ => FlattenPicker(picker));
            FlattenPicker(picker);
        }

        private static void FlattenPicker(VisualElement picker)
        {
            foreach (var input in picker.Query<VisualElement>(className: "unity-base-field__input").ToList())
            {
                input.style.borderTopWidth = 0;
                input.style.borderBottomWidth = 0;
                input.style.borderLeftWidth = 0;
                input.style.borderRightWidth = 0;
                input.style.borderTopLeftRadius = 3;
                input.style.borderTopRightRadius = 3;
                input.style.borderBottomLeftRadius = 3;
                input.style.borderBottomRightRadius = 3;
                input.style.backgroundColor = new Color(0, 0, 0, 0.12f);
                input.style.backgroundImage = new StyleBackground();
            }
        }
    }
}

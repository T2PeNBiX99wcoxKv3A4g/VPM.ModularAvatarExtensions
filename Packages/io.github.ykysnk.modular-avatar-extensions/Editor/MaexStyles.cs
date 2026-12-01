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
    }
}

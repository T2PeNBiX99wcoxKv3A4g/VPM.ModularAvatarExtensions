using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using io.github.ykysnk.utils.Editor;
using JetBrains.Annotations;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    internal abstract class MaexEditor : BasicEditor
    {
        private bool _showDebug;

        protected override void OnErrorHandleInspectorGUI()
        {
            OnInnerInspectorGUI();
            GUI.enabled = true;
            EditorGUILayout.Separator();
            LocalizationHelper.For(typeof(MaexEditor)).SelectLanguageGUI();

            if (!SessionState.GetBool("MAEX_DebugMode", false)) return;
            EditorGUILayout.Separator();
            _showDebug = EditorGUILayout.Foldout(_showDebug, "Debug UI");

            if (!_showDebug) return;
            var iterator = serializedObject.GetIterator();
            if (!iterator.NextVisible(true)) return;
            while (iterator.NextVisible(false))
                EditorGUILayout.PropertyField(iterator.Copy());
        }

        protected override VisualElement? CreateErrorHandleInspectorGUI()
        {
            var tree = CreateInnerInspectorGUI();
            if (tree == null) return null;

            var root = new VisualElement { name = "maex-inspector" };
            root.AddToClassList("maex-inspector");
            MaexStyles.Apply(root);

            var accent = new VisualElement { name = "maex-accent", pickingMode = PickingMode.Ignore };
            accent.AddToClassList("maex-accent");
            root.Add(accent);

            var frame = new VisualElement { name = "maex-frame" };
            frame.AddToClassList("maex-frame");
            frame.Add(tree);
            root.Add(frame);

            MaexStyles.StyleHelpBoxes(root);
            MaexListFrames.Apply(root, serializedObject);
            MaexReferenceFields.Apply(root, serializedObject);

            root.Bind(serializedObject);
            // The helper appends its language picker to the element it localizes, so the frame gets the picker.
            frame.UILocalize();
            MaexStyles.StyleLanguagePicker(root);
            MaexStyles.RefreshListsOnAttach(root);

            if (!SessionState.GetBool("MAEX_DebugMode", false)) return root;

            root.Add(new()
            {
                style =
                {
                    height = 10
                }
            });

            var debugFoldout = new Foldout
            {
                text = "Debug UI",
                value = false
            };

            var iterator = serializedObject.GetIterator();

            if (iterator.NextVisible(true))
                while (iterator.NextVisible(false))
                    debugFoldout.contentContainer.Add(new PropertyField(iterator.Copy()));

            root.Add(debugFoldout);
            return root;
        }

        [PublicAPI]
        protected virtual void OnInnerInspectorGUI()
        {
            EditorGUILayout.HelpBox("label.only_ui_toolkit".S(), MessageType.Info);
        }

        [PublicAPI]
        protected virtual VisualElement? CreateInnerInspectorGUI() => null;
    }
}
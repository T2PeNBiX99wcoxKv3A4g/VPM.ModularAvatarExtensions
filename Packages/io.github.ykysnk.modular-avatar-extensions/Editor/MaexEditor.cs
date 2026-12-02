using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using io.github.ykysnk.utils.Editor;
using JetBrains.Annotations;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    internal abstract class MaexEditor : BasicEditor
    {
        /// <summary>
        ///     Every inspector of this package is built with UI Toolkit. Unity only takes this path when it cannot host a
        ///     VisualElement, so all it says is where the inspector actually is.
        /// </summary>
        protected override void OnErrorHandleInspectorGUI()
        {
            EditorGUILayout.HelpBox("label.only_ui_toolkit".S(), MessageType.Info);
        }

        protected override VisualElement? CreateErrorHandleInspectorGUI()
        {
            var tree = CreateInnerInspectorGUI();
            if (tree == null) return null;

            var root = new VisualElement
            {
                name = "maex-inspector"
            };
            root.AddToClassList("maex-inspector");
            MaexStyles.Apply(root);

            var accent = new VisualElement
            {
                name = "maex-accent",
                pickingMode = PickingMode.Ignore
            };
            accent.AddToClassList("maex-accent");
            root.Add(accent);

            var frame = new VisualElement
            {
                name = "maex-frame"
            };
            frame.AddToClassList("maex-frame");
            frame.Add(tree);
            root.Add(frame);

            MaexStyles.StyleHelpBoxes(root);
            MaexListFrames.Apply(root, serializedObject);
            MaexReferenceFields.Apply(root, serializedObject);

            root.Bind(serializedObject);
            MaexListMenu.Apply(root, serializedObject);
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
        protected virtual VisualElement? CreateInnerInspectorGUI() => null;
    }
}
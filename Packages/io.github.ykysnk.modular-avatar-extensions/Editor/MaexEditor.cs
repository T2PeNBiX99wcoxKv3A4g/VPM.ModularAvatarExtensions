using System.Linq;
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
        /// <summary>
        ///     Every inspector of this package is built with UI Toolkit, but Unity cannot host a VisualElement everywhere
        ///     it draws one: the prefab override comparison is IMGUI only. This draws every serialized field as it is
        ///     stored, so that view can show and compare the values, and editing them there writes the same values the
        ///     inspector writes.
        /// </summary>
        protected override void OnErrorHandleInspectorGUI()
        {
            DrawUiToolkitPatchesWarning();
            DrawSectionStatesNote(serializedObject.targetObject);
            DrawFields(serializedObject);
        }

        private const string UiToolkitPatchesWarningKey = "label.ui_toolkit_patches.imgui_warning";
        private const string UiToolkitPatchesInstallKey = "label.ui_toolkit_patches.install";
        private const string UiToolkitPatchesUrl = "https://t2penbix99wcoxkv3a4g.github.io/VPM/";

        /// <summary>
        ///     Warns that this IMGUI fallback is used because the current editor context cannot host the UI Toolkit
        ///     inspector. Installing UI Toolkit Patches adds UI Toolkit support to those contexts.
        /// </summary>
        protected static void DrawUiToolkitPatchesWarning()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(UiToolkitPatchesWarningKey.S(), EditorStyles.wordWrappedLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(UiToolkitPatchesInstallKey.S(), GUILayout.Width(120f)))
                        Application.OpenURL(UiToolkitPatchesUrl);
                }
            }
        }

        /// <summary>
        ///     Says why a prefab instance is marked as modified when the only thing that differs is the open or closed
        ///     state of the inspector sections. That state is stored on the component, so opening a section writes it,
        ///     but it is not a value of the component and the comparison has nothing to show for it.
        /// </summary>
        private static void DrawSectionStatesNote(Object target)
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(target)) return;

            var root = PrefabUtility.GetOutermostPrefabInstanceRoot(target);
            if (root == null) return;

            var source = PrefabUtility.GetCorrespondingObjectFromSource(target);
            var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(target);
            var onlySections = false;

            foreach (var modification in PrefabUtility.GetPropertyModifications(root))
            {
                if (modification.target != target && modification.target != source &&
                    modification.target != original) continue;

                if (modification.propertyPath.StartsWith("sectionStates"))
                {
                    onlySections = true;
                    continue;
                }

                return;
            }

            if (!onlySections) return;
            EditorGUILayout.HelpBox("label.inspector.section_states_only".S(), MessageType.Info);
        }

        /// <summary>
        ///     Draws the visible serialized fields of <paramref name="serializedObject" /> in the order they are
        ///     declared, with the rows that hold several fields opened, so the values inside them are visible too.
        /// </summary>
        private static void DrawFields(SerializedObject serializedObject)
        {
            var iterator = serializedObject.GetIterator();
            var enterChildren = true;

            while (iterator.NextVisible(enterChildren))
            {
                enterChildren = false;

                // The script reference is the header of the component, and the section states only remember which
                // inspector sections are open: neither is a value the user set, so neither belongs in a comparison.
                if (iterator.propertyPath is "m_Script" or "sectionStates") continue;

                // A row only says anything when the values inside it are visible, and those are what a comparison
                // looks at, so lists and the rows that hold several fields are opened.
                if (iterator.hasVisibleChildren) iterator.isExpanded = true;

                EditorGUILayout.PropertyField(iterator, true);
            }
        }

        /// <summary>
        ///     A list announces that it is empty with a label of Unity, which follows the language of the editor rather
        ///     than the one of this package, so the label is replaced with the translation of the package.
        /// </summary>
        private static void LocalizeEmptyLists(VisualElement root)
        {
            void Apply(string text)
            {
                foreach (var label in root.Query<Label>(className: "unity-list-view__empty-label").ToList())
                    label.text = text;
            }

            // A list makes its empty label once it is attached and laid out, which is after this tree is built, so the
            // text goes in a moment later, again when the list lays itself out anew, and whenever the language changes.
            root.schedule.Execute(() => Apply("label.list.empty".S())).ExecuteLater(200);

            foreach (var list in root.Query<ListView>().ToList())
                list.RegisterCallback<GeometryChangedEvent>(_ => Apply("label.list.empty".S()));

            "label.list.empty".Register((text, _) => Apply(text), root);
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
            LocalizeEmptyLists(root);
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
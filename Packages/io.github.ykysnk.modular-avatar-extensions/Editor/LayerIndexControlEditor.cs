using System;
using System.Linq;
using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.UIToolkitPatches.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [CustomEditor(typeof(ModularAvatarExtensionsLayerIndexControl))]
    [CanEditMultipleObjects]
    internal class LayerIndexControlEditor : MaexEditor, IEmbeddedInspector
    {
        [SerializeField] private VisualTreeAsset? uxml;

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var tree = uxml!.CloneTree();

            var moveToTop = tree.Q<Button>("moveToTop");
            var moveUp = tree.Q<Button>("moveUp");
            var moveDown = tree.Q<Button>("moveDown");
            if (moveToTop == null || moveUp == null || moveDown == null) return tree;

            moveToTop.clicked += () => Move("Move Layer Index To Top", _ => 0);
            moveUp.clicked += () => Move("Move Layer Index Up", index => Mathf.Max(0, index - 1));
            moveDown.clicked += () =>
                Move("Move Layer Index Down", index => index == int.MaxValue ? int.MaxValue : index + 1);

            return tree;
        }

        /// <summary>
        ///     The body of the package inspector without the standalone window chrome, for hosting inside another
        ///     inspector such as Unity's Animator state machine inspector.
        /// </summary>
        public VisualElement? CreateEmbeddedInspectorGUI()
        {
            var tree = CreateInnerInspectorGUI();
            if (tree == null) return null;

            var root = new VisualElement
            {
                name = "maex-layer-index-control"
            };
            root.AddToClassList("maex-inspector");
            MaexStyles.Apply(root);

            var frame = new VisualElement
            {
                name = "maex-frame"
            };
            frame.AddToClassList("maex-frame");
            frame.Add(tree);
            root.Add(frame);

            MaexStyles.StyleHelpBoxes(root);
            root.Bind(serializedObject);
            root.UILocalize(false);
            return root;
        }

        /// <summary>
        ///     Unity's Animator Controller inspector hosts state machine behaviours through the IMGUI path of the
        ///     editor, so the UI Toolkit tree above never reaches it. The same controls are drawn here in IMGUI, using
        ///     the package language and style.
        /// </summary>
        protected override void OnErrorHandleInspectorGUI()
        {
            EditorGUILayout.HelpBox("label.layer_index_control.info".S(), MessageType.Info);
            EditorGUILayout.Space(2);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("label.section.settings".S(), EditorStyles.boldLabel);

                var property = serializedObject.FindProperty("layerIndex");
                if (property != null)
                    EditorGUILayout.PropertyField(property, "label.layer_index_control.layer_index".G());

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("label.layer_index_control.move_to_top".G()))
                        Move("Move Layer Index To Top", _ => 0);
                    if (GUILayout.Button("label.layer_index_control.move_up".G()))
                        Move("Move Layer Index Up", index => Mathf.Max(0, index - 1));
                    if (GUILayout.Button("label.layer_index_control.move_down".G()))
                        Move("Move Layer Index Down", index => index == int.MaxValue ? int.MaxValue : index + 1);
                }
            }

            EditorGUILayout.HelpBox("label.layer_index_control.hint".S(), MessageType.None);
        }

        /// <summary>
        ///     Runs one step on every selected control as one undoable change, then refreshes the bound field so all
        ///     the rows show the new value.
        /// </summary>
        private void Move(string undoName, Func<int, int> step)
        {
            foreach (var control in targets.OfType<ModularAvatarExtensionsLayerIndexControl>())
            {
                if (control == null) continue;

                Undo.RecordObject(control, undoName);
                control.LayerIndex = step(control.LayerIndex);
                EditorUtility.SetDirty(control);
            }

            serializedObject.Update();
            Repaint();
        }
    }
}

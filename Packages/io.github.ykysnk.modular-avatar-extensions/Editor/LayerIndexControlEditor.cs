using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [CustomEditor(typeof(ModularAvatarExtensionsLayerIndexControl))]
    [CanEditMultipleObjects]
    internal class LayerIndexControlEditor : MaexEditor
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
        }
    }
}

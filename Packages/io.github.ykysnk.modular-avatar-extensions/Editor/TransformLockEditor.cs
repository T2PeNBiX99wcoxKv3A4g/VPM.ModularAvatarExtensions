using System;
using System.Linq;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [CustomEditor(typeof(ModularAvatarExtensionsTransformLock))]
    [CanEditMultipleObjects]
    internal class TransformLockEditor : MaexEditor
    {
        [SerializeField] private VisualTreeAsset? uxml;

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var tree = uxml!.CloneTree();

            tree.Q<Button>("activate").clicked += () => ApplyFromButton("Activate Transform Lock",
                transformLock => transformLock.ActivateConstraint(), tree);
            tree.Q<Button>("zero").clicked += () => ApplyFromButton("Zero Transform Lock",
                transformLock => transformLock.ZeroConstraint(), tree);

            MaexSectionState.Bind(tree, targets.OfType<AvatarMaexComponent>());

            return tree;
        }

        private void ApplyFromButton(string undoName, Action<ModularAvatarExtensionsTransformLock> action,
            VisualElement tree)
        {
            ApplyToTargets(undoName, action);

            // The buttons write the fields on the components themselves, so the serialized copy the bound fields read
            // from is stale until it is refreshed and the tree is bound to it again.
            serializedObject.Update();
            tree.Bind(serializedObject);
        }

        private void ApplyToTargets(string undoName, Action<ModularAvatarExtensionsTransformLock> action)
        {
            foreach (var transformLock in targets.OfType<ModularAvatarExtensionsTransformLock>())
            {
                Undo.RecordObject(transformLock, undoName);
                action(transformLock);
                EditorUtility.SetDirty(transformLock);
            }
        }
    }
}

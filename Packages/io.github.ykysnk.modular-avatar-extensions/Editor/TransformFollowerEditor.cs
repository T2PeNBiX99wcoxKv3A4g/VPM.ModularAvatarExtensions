using System;
using System.Linq;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [CustomEditor(typeof(ModularAvatarExtensionsTransformFollower))]
    [CanEditMultipleObjects]
    internal class TransformFollowerEditor : MaexEditor
    {
        [SerializeField] private VisualTreeAsset? uxml;

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var tree = uxml!.CloneTree();

            tree.Q<Button>("activate").clicked += () => ApplyFromButton("Activate Transform Follower",
                follower => follower.ActivateConstraint(), tree);
            tree.Q<Button>("zero").clicked += () => ApplyFromButton("Zero Transform Follower",
                follower => follower.ZeroConstraint(), tree);

            // The Bone Proxy can be added or removed while the inspector stays open.
            tree.schedule.Execute(() => SetBoneProxyInfo(tree)).Every(100);
            SetBoneProxyInfo(tree);

            MaexSectionState.Bind(tree, targets.OfType<AvatarMaexComponent>());

            return tree;
        }

        private void ApplyFromButton(string undoName, Action<ModularAvatarExtensionsTransformFollower> action,
            VisualElement tree)
        {
            ApplyToTargets(undoName, action);

            // The buttons write the fields on the components themselves, so the serialized copy the bound fields read
            // from is stale until it is refreshed and the tree is bound to it again.
            serializedObject.Update();
            tree.Bind(serializedObject);
            SetBoneProxyInfo(tree);
        }

        private void ApplyToTargets(string undoName, Action<ModularAvatarExtensionsTransformFollower> action)
        {
            foreach (var follower in targets.OfType<ModularAvatarExtensionsTransformFollower>())
            {
                Undo.RecordObject(follower, undoName);
                action(follower);
                EditorUtility.SetDirty(follower);
            }
        }

        /// <summary>
        ///     The target comes from the Bone Proxy when there is one, so the reference field would only overwrite it.
        /// </summary>
        private void SetBoneProxyInfo(VisualElement tree)
        {
            if (target is not ModularAvatarExtensionsTransformFollower follower) return;

            var hasBoneProxy = follower.GetComponent<ModularAvatarBoneProxy>() != null &&
                               follower.reference is { referencePath: not null };

            // The reference is not a plain property field here: it may have been replaced by the reference field this
            // package draws, so the element is looked up by name.
            var reference = tree.Q("reference");
            if (reference != null)
                reference.style.display = hasBoneProxy ? DisplayStyle.None : DisplayStyle.Flex;

            var info = tree.Q<HelpBox>("boneProxyInfo");
            if (info != null)
                info.style.display = hasBoneProxy ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
#if MAEX_VRCSDK3_BASE
using System.Linq;
using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    [CustomEditor(typeof(ModularAvatarExtensionsPhysBone))]
    [CanEditMultipleObjects]
    internal class PhysBoneEditor : MaexEditor
    {
        [SerializeField] private VisualTreeAsset? uxml;

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var tree = uxml!.CloneTree();
            MaexSectionState.Bind(tree, targets.OfType<AvatarMaexComponent>());
            BindPreview(tree);

            return tree;
        }

        /// <summary>
        ///     The preview only runs on one component, so it is offered while a single one is selected. Stopping and
        ///     applying are only meaningful while it runs, which is what the two buttons follow.
        /// </summary>
        private void BindPreview(VisualElement tree)
        {
            var toggle = tree.Q<Button>("preview");
            var apply = tree.Q<Button>("apply");
            if (toggle == null || apply == null) return;

            var wrapper = targets.Length == 1 ? target as ModularAvatarExtensionsPhysBone : null;

            toggle.clicked += () =>
            {
                if (wrapper != null) PhysBonePreview.Toggle(wrapper);
            };

            apply.clicked += () =>
            {
                if (wrapper != null) PhysBonePreview.Apply(wrapper);
            };

            void Refresh()
            {
                var running = wrapper != null && PhysBonePreview.IsRunning(wrapper);

                toggle.SetEnabled(wrapper != null);
                toggle.text = (running ? "label.phys_bone.preview_stop" : "label.phys_bone.preview_start").S();
                apply.SetEnabled(running);
            }

            PhysBonePreview.StateChanged += Refresh;
            tree.RegisterCallback<DetachFromPanelEvent>(_ => PhysBonePreview.StateChanged -= Refresh);
            Refresh();
        }
    }
}
#endif
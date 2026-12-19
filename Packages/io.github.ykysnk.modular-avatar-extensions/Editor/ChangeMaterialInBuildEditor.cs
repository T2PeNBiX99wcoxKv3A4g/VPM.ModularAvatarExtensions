using System;
using System.Collections.Generic;
using System.Linq;
using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [CustomEditor(typeof(ModularAvatarExtensionsChangeMaterialInBuild))]
    [CanEditMultipleObjects]
    internal class ChangeMaterialInBuildEditor : MaexEditor
    {
        private const string DeprecatedMessageKey = "label.change_material_in_build.deprecated";
        private const string ReplaceButtonKey = "label.change_material_in_build.replace_with_material_swap";
        private const string NoRendererTooltipKey = "error.change_material_in_build.no_renderer:description";

        [SerializeField] private VisualTreeAsset? uxml;

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var container = new VisualElement();

            var notice = new MaexDeprecationNotice(DeprecatedMessageKey);
            var replaceButton = notice.AddAction(ReplaceButtonKey, ReplaceWithMaterialSwap);
            container.Add(notice);

            // UILocalize runs after this tree is returned and would put the normal tooltip back, so refresh once the
            // first pass has finished and again whenever the language changes.
            replaceButton.schedule.Execute(() => UpdateReplaceButton(replaceButton));
            ReplaceButtonKey.Register((_, _) => UpdateReplaceButton(replaceButton), replaceButton);
            NoRendererTooltipKey.Register((_, _) => UpdateReplaceButton(replaceButton), replaceButton);

            var tree = uxml!.CloneTree();
            container.Add(tree);
            return container;
        }

        private void UpdateReplaceButton(Button button)
        {
            var components = targets.OfType<ModularAvatarExtensionsChangeMaterialInBuild>().ToArray();
            var canReplace = components.Length > 0 && components.All(component =>
                component != null && component.GetComponent<Renderer>() != null);
            button.SetEnabled(canReplace);
            button.tooltip = (canReplace ? ReplaceButtonKey + ":tooltip" : NoRendererTooltipKey).S();
        }

        private void ReplaceWithMaterialSwap()
        {
            var components = targets.OfType<ModularAvatarExtensionsChangeMaterialInBuild>()
                .Where(component => component != null)
                .ToArray();
            if (components.Length == 0) return;

            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Replace with MA Material Swap");

            foreach (var component in components) MaterialSwapMigration.Replace(component);

            Undo.CollapseUndoOperations(group);
        }
    }

    internal static class MaterialSwapMigration
    {
        /// <summary>
        ///     Replaces a Change Material In Build component with a Modular Avatar Material Swap that implements the
        ///     same material replacements. The renderer's current material in each slot becomes the swap's From
        ///     material, and the swap is restricted to the same GameObject so it does not affect other renderers.
        /// </summary>
        internal static ModularAvatarMaterialSwap? Replace(ModularAvatarExtensionsChangeMaterialInBuild component)
        {
            if (component == null) return null;

            var gameObject = component.gameObject;
            var renderer = component.GetComponent<Renderer>();
            if (renderer == null) return null;

            var materials = renderer.sharedMaterials;
            var swaps = new List<MatSwap>();
            var seenFrom = new HashSet<Material?>();

            foreach (var change in component.MaterialChangeDatas.Distinct())
            {
                if (change == null) continue;
                var index = change.MaterialIndex;
                if (index < 0 || index >= materials.Length) continue;

                var from = materials[index];
                var to = change.Material;
                if (from == to || !seenFrom.Add(from)) continue;

                swaps.Add(new MatSwap { From = from, To = to });
            }

            var replacement = Undo.AddComponent<ModularAvatarMaterialSwap>(gameObject);
            if (replacement == null) return null;

            Undo.RecordObject(replacement, "Configure MA Material Swap");
            replacement.Root = new AvatarObjectReference(gameObject);
            replacement.Swaps = swaps;
            replacement.QuickSwapMode = QuickSwapMode.None;
            Undo.DestroyObjectImmediate(component);
            EditorUtility.SetDirty(replacement);
            EditorUtility.SetDirty(gameObject);
            return replacement;
        }
    }
}

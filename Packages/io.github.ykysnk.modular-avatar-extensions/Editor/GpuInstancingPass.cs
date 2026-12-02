#if MAEX_VRCSDK3_AVATARS
using System.Collections.Generic;
using System.Linq;
using nadena.dev.ndmf;
using nadena.dev.ndmf.animator;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    /// <summary>
    ///     Turns GPU instancing on for every material the avatar uses.
    ///     <para>
    ///         A material is an asset shared with everything else that uses it, so it is not changed in place: a copy
    ///         with instancing on replaces it on the renderers, and the animation clips that switch materials are pointed
    ///         at the copy as well, or they would swap the copy back out at runtime.
    ///     </para>
    /// </summary>
    [RunsOnPlatforms(WellKnownPlatforms.VRChatAvatar30)]
    internal class GpuInstancingPass : MaexPass<GpuInstancingPass>
    {
        public override string QualifiedName => "io.github.ykysnk.ModularAvatarExtensions.GpuInstancing";
        public override string DisplayName => "Modular Avatar Extensions GPU Instancing";

        protected override void Execute(BuildContext ctx)
        {
            var avatar = ctx.AvatarRootObject;
            if (avatar.GetComponentInChildren<ModularAvatarExtensionsGpuInstancing>(true) == null) return;

            var index = ctx.Extension<AnimatorServicesContext>().AnimationIndex;
            var replacements = new Dictionary<Material, Material>();

            Material? Resolve(Material? material)
            {
                if (material == null) return null;
                if (replacements.TryGetValue(material, out var replacement)) return replacement;

                // A material that already has instancing has nothing to change; it is used as it is.
                if (material.enableInstancing)
                {
                    replacements[material] = material;
                    return material;
                }

                var copy = new Material(material)
                {
                    enableInstancing = true
                };
                ctx.AssetSaver.SaveAsset(copy);
                replacements[material] = copy;
                return copy;
            }

            foreach (var renderer in avatar.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                var changed = false;

                for (var i = 0; i < materials.Length; i++)
                {
                    var replacement = Resolve(materials[i]);
                    if (replacement == materials[i]) continue;

                    materials[i] = replacement;
                    changed = true;
                }

                if (changed) renderer.sharedMaterials = materials;
            }

            // A material that only appears in a clip is not on any renderer; it still needs a copy, since the clip
            // puts it on one.
            foreach (var material in index.GetPPtrReferencedObjects.OfType<Material>().ToArray()) Resolve(material);

            index.RewriteObjectCurves(obj =>
                obj is Material material && replacements.TryGetValue(material, out var replacement) ? replacement : obj);
        }
    }
}
#endif
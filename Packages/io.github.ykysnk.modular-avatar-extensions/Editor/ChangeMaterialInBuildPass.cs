using System;
using System.Linq;
using io.github.ykysnk.utils.Extensions;
using nadena.dev.ndmf;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    internal class ChangeMaterialInBuildPass : MaexPass<ChangeMaterialInBuildPass>
    {
        public override string QualifiedName => "io.github.ykysnk.ModularAvatarExtensions.ChangeMaterialInBuild";
        public override string DisplayName => "Modular Avatar Extensions Change Material In Build";

        protected override void Execute(BuildContext ctx)
        {
            var avatar = ctx.AvatarRootObject;
            var changeMaterialInBuilds =
                avatar.GetComponentsInChildren<ModularAvatarExtensionsChangeMaterialInBuild>(true).Where(c => c)
                    .ToArray();

            LogC($"Find {changeMaterialInBuilds.Length} change material in build");

            foreach (var changeMaterialInBuild in changeMaterialInBuilds)
                using (ErrorReport.WithContextObject(changeMaterialInBuild))
                    try
                    {
                        Change(changeMaterialInBuild);
                    }
                    catch (Exception e)
                    {
                        ErrorReport.ReportException(e);
                        throw;
                    }
        }

        private static void Change(ModularAvatarExtensionsChangeMaterialInBuild changeMaterialInBuild)
        {
            var renderer = changeMaterialInBuild.GetComponent<Renderer>();
            if (renderer == null)
            {
                LogNonFatal("error.change_material_in_build.no_renderer");
                return;
            }

            // The array the renderer hands out is a copy, and one that is re-read per entry would be a copy per entry.
            var materials = renderer.sharedMaterials;
            var changes = changeMaterialInBuild.MaterialChangeDatas.Distinct().ToArray();

            // An entry that points at a slot the renderer does not have is reported, and the entries that do point at
            // one are applied: a second component (or a shorter renderer than the one it was set up on) should not take
            // the whole change with it.
            var invalid = changes.FirstOrDefault(change =>
                change.MaterialIndex < 0 || change.MaterialIndex >= materials.Length);
            if (invalid != null)
                LogNonFatal("error.change_material_in_build.index_out_of_range", invalid.MaterialIndex,
                    materials.Length);

            foreach (var change in changes)
                if (change.MaterialIndex >= 0 && change.MaterialIndex < materials.Length)
                    materials[change.MaterialIndex] = change.Material;

            renderer.sharedMaterials = materials;
        }
    }
}

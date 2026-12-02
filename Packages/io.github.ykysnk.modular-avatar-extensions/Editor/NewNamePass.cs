using System;
using System.Linq;
using nadena.dev.ndmf;
using nadena.dev.ndmf.animator;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    internal class NewNamePass : MaexPass<NewNamePass>
    {
        public override string QualifiedName => "io.github.ykysnk.ModularAvatarExtensions.NewName";
        public override string DisplayName => "Modular Avatar Extensions New Name";

        protected override void Execute(BuildContext ctx)
        {
            var avatar = ctx.AvatarRootObject;
            var autoChangeNames =
                avatar.GetComponentsInChildren<ModularAvatarExtensionsNewName>(true).Where(c => c).ToArray();

            LogC($"Find {autoChangeNames.Length} new name");

            // Animations name the objects by path, so the path an object has now has to be on record before it changes;
            // otherwise the clips that point at it keep the old name and drive nothing.
            var remapper = ctx.Extension<AnimatorServicesContext>().ObjectPathRemapper;

            foreach (var comp in autoChangeNames)
                using (ErrorReport.WithContextObject(comp))
                    try
                    {
                        var obj = comp.gameObject;
                        var newName = comp.newName;

                        if (string.IsNullOrEmpty(newName))
                        {
                            LogError("error.new_name_pass.new_name_is_empty");
                            continue;
                        }

                        remapper.GetVirtualPathForObject(obj);

                        LogC($"Old name: \"{obj.name}\" New name: \"{newName}\"");
                        obj.name = newName;
                    }
                    catch (Exception e)
                    {
                        ErrorReport.ReportException(e);
                        throw;
                    }
        }
    }
}
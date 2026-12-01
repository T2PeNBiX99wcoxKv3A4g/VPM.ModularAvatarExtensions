using System;
using System.Linq;
using io.github.ykysnk.utils.Extensions;
using nadena.dev.ndmf;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    internal class MoveToRootPass : MaexPass<MoveToRootPass>
    {
        public override string QualifiedName => "io.github.ykysnk.ModularAvatarExtensions.MoveToRoot";
        public override string DisplayName => "Modular Avatar Extensions Move To Root";

        protected override void Execute(BuildContext ctx)
        {
            var avatar = ctx.AvatarRootObject;
            var autoMoveToRoots = avatar.GetComponentsInChildren<ModularAvatarExtensionsMoveToRoot>(true).Where(c => c)
                .ToArray();

            LogC($"Find {autoMoveToRoots.Length} move to root");

            foreach (var moveToRoot in autoMoveToRoots)
                using (ErrorReport.WithContextObject(moveToRoot))
                    try
                    {
                        var obj = moveToRoot.gameObject;
                        if (obj.transform.parent == ctx.AvatarRootTransform)
                        {
                            LogC("Already at the avatar root");
                            continue;
                        }

                        obj.transform.SetParent(ctx.AvatarRootTransform);
                        LogC("Moved to the avatar root");
                    }
                    catch (Exception e)
                    {
                        ErrorReport.ReportException(e);
                        throw;
                    }

            var autoMoveToRootOfTransforms =
                avatar.GetComponentsInChildren<ModularAvatarExtensionsMoveToRootOfReference>(true).Where(c => c)
                    .ToArray();

            LogC($"Find {autoMoveToRootOfTransforms.Length} move to root of reference");

            foreach (var moveToRootOfTransform in autoMoveToRootOfTransforms)
                using (ErrorReport.WithContextObject(moveToRootOfTransform))
                    try
                    {
                        var referencePath = moveToRootOfTransform?.reference?.referencePath;

                        if (string.IsNullOrEmpty(referencePath))
                        {
                            LogError("error.move_to_root_of_reference_pass.invalid_reference_path");
                            continue;
                        }

                        var found = ctx.AvatarRootTransform.Find(referencePath);

                        if (found == null)
                        {
                            LogError("error.reference_path_not_found", referencePath);
                            continue;
                        }

                        found.transform.SetParent(ctx.AvatarRootTransform);
                        LogC("Moved the referenced object to the avatar root");
                    }
                    catch (Exception e)
                    {
                        ErrorReport.ReportException(e);
                        throw;
                    }
        }
    }
}
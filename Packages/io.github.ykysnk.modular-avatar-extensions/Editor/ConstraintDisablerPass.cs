using System;
using System.Linq;
using nadena.dev.ndmf;
using UnityEngine.Animations;
#if MAEX_VRCSDK3_BASE
using VRC.Dynamics;
#endif

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [RunsOnPlatforms(WellKnownPlatforms.VRChatAvatar30)]
    internal class ConstraintDisablerPass : MaexPass<ConstraintDisablerPass>
    {
        public override string QualifiedName => "io.github.ykysnk.ModularAvatarExtensions.ConstraintDisabler";
        public override string DisplayName => "Modular Avatar Extensions Constraint Disabler";

        protected override void Execute(BuildContext ctx)
        {
            var avatar = ctx.AvatarRootObject;
            var constraintDisables = avatar.GetComponentsInChildren<ModularAvatarExtensionsConstraintDisabler>(true)
                .Where(c => c).ToArray();

            LogC($"Find {constraintDisables.Length} constraint disabler");

            foreach (var constraintDisabler in constraintDisables)
                using (ErrorReport.WithContextObject(constraintDisabler))
                    try
                    {
                        // The toggle on the component turns the disabler itself off; the constraint is then left as
                        // the user set it, in the build too.
                        if (!constraintDisabler.isActive) continue;

                        var constraint = constraintDisabler.constraint;
                        if (constraint == null)
                        {
                            LogError("error.constraint_disabler_pass.constraint_not_found");
                            continue;
                        }

                        switch (constraint)
                        {
#if MAEX_VRCSDK3_BASE
                            case VRCConstraintBase { IsActive: false } vrcConstraintBase:
                                vrcConstraintBase.IsActive = true;
                                break;
#endif
                            // A wrapper only solves in the editor; switching it back on keeps the constraint it is
                            // converted into working in the built avatar.
                            case ModularAvatarExtensionsConstraintBase wrapper:
                                wrapper.isActive = true;
                                break;
                            case IConstraint _:
                                var constraintProxy = new ConstraintProxy(constraint);
                                if (!constraintProxy.constraintActive)
                                    constraintProxy.constraintActive = true;
                                break;
                            default:
                                LogError("error.constraint_disabler_pass.unknown_constraint_type");
                                break;
                        }
                    }
                    catch (Exception e)
                    {
                        ErrorReport.ReportException(e);
                        throw;
                    }
        }
    }
}
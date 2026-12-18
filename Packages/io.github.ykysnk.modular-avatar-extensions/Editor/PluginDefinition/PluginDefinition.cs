using io.github.ykysnk.ModularAvatarExtensions.Editor.Animation;
using io.github.ykysnk.ModularAvatarExtensions.Editor.Constraints;
#if MAEX_VRCSDK3_BASE
using io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics;
using io.github.ykysnk.ModularAvatarExtensions.Editor.HeadChop;
#endif
using io.github.ykysnk.ModularAvatarExtensions.Editor.PluginDefinition;
using io.github.ykysnk.ModularAvatarExtensions.Editor.ReactiveObjects;
using nadena.dev.ndmf;
using nadena.dev.ndmf.animator;
using UnityEngine;

[assembly: ExportsPlugin(typeof(PluginDefinition))]

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.PluginDefinition
{
    [RunsOnAllPlatforms]
    internal class PluginDefinition : Plugin<PluginDefinition>
    {
        private const string ModularAvatarQualifiedName = "nadena.dev.modular-avatar";
        public override string QualifiedName => "io.github.ykysnk.ModularAvatarExtensions";
        public override string DisplayName => "Modular Avatar Extensions";
        public override Color? ThemeColor => new Color(0x00 / 255f, 0xa0 / 255f, 0xe9 / 255f, 1);

        protected override void Configure()
        {
            var seq = InPhase(BuildPhase.Resolving);
            // TODO: Maybe Validate
            seq.WithRequiredExtension(typeof(ModularAvatarExtensionsContext), s =>
            {
                s.Run(GetFullNamePass.Instance);
                // Renames and moves are recorded with the paths the animations use before they happen, so the clips
                // follow the objects instead of pointing at where they used to be.
                s.WithRequiredExtension(typeof(AnimatorServicesContext), s2 =>
                {
                    s2.Run(NewNamePass.Instance);
                    s2.Run(MoveToRootPass.Instance);
                });
            });

            seq = InPhase(BuildPhase.Generating);

            seq.WithRequiredExtension(typeof(ModularAvatarExtensionsContext), s =>
            {
                s.Run(ConstraintDisablerPass.Instance);
                // The dynamics wrappers become the VRChat components they stand for first: the passes below look for
                // those components, and Modular Avatar has to see them as components the user placed.
#if MAEX_VRCSDK3_BASE
                s.Run(DynamicsConvertPass.Instance);
#endif
                s.Run(RootTransformPathPass.Instance);
                s.Run(TurnInBuildEarlyPass.Instance).PreviewingWith(new TurnOnOffPreview());
                s.Run(EditorOnlyPass.Instance);
                s.Run(ChangeMaterialInBuildPass.Instance);
#if MAEX_VRCSDK3_BASE
                s.Run(ViewPositionPass.Instance);
#endif
                s.Run(WorldScalePass.Instance);
                s.Run(IconGeneratorPass.Instance);
            });

#if MAEX_VRCSDK3_AVATARS
            // One pass for everything the param-only objects need: it leaves the targets active and writes the FX layer
            // that hides them again. It has to run before Modular Avatar, so the active states Modular Avatar analyses
            // for its own toggles are the ones this pass leaves behind.
            seq = InPhase(BuildPhase.Transforming);
            seq.BeforePlugin(ModularAvatarQualifiedName);
            seq.WithRequiredExtension(typeof(ModularAvatarExtensionsContext),
                s =>
                {
                    s.WithRequiredExtension(typeof(AnimatorServicesContext),
                        s2 => { s2.Run(ParamOnlyObjectPass.Instance).PreviewingWith(new ParamOnlyObjectPreview()); });
                });
#endif

            seq = InPhase(BuildPhase.Transforming);
            seq.AfterPlugin(ModularAvatarQualifiedName);
            seq.WithRequiredExtension(typeof(ModularAvatarExtensionsContext), s =>
            {
                // The animation curves that animate a wrapper are moved to the component it becomes, which needs the
                // animation services of the build.
                s.WithRequiredExtension(typeof(AnimatorServicesContext), s2 =>
                {
#if MAEX_VRCSDK3_BASE
                    s2.Run(HeadChopConvertPass.Instance);
#endif
                    s2.Run(ConstraintConvertPass.Instance);
                });
                s.Run(TurnInBuildDelayPass.Instance);
            });

#if MAEX_VRCSDK3_AVATARS
            seq = InPhase(BuildPhase.Optimizing);
            seq.AfterPlugin(ModularAvatarQualifiedName);
            seq.WithRequiredExtension(typeof(ModularAvatarExtensionsContext),
                s =>
                {
                    s.WithRequiredExtension(typeof(AnimatorServicesContext), s2 =>
                    {
                        s2.Run(MmdLayerFixPass.Instance);
                        s2.Run(LayerIndexControlPass.Instance);
                    });
                });
#endif

            seq = InPhase(BuildPhase.PlatformFinish);
            seq.WithRequiredExtension(typeof(ModularAvatarExtensionsContext), s =>
                s.Run("Purge ModularAvatar EX components", ctx =>
                {
                    foreach (var component in ctx.AvatarRootTransform.GetComponentsInChildren<AvatarMaexComponent>(true))
                    {
                        if (component.DontDestroyOnBuild) continue;
                        Object.DestroyImmediate(component);
                    }
                }));
        }
    }
}
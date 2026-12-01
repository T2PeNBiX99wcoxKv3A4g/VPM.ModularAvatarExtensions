#if MAEX_VRCSDK3_AVATARS
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using io.github.ykysnk.ModularAvatarExtensions.Editor.PluginDefinition;
using io.github.ykysnk.utils.Extensions;
using nadena.dev.ndmf;
using nadena.dev.ndmf.animator;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Animation
{
    [RunsOnPlatforms(WellKnownPlatforms.VRChatAvatar30)]
    internal class ParamOnlyObjectPass : MaexPass<ParamOnlyObjectPass>
    {
        /// <summary>
        ///     Constant parameter that keeps every direct blend tree child at full weight. Modular Avatar declares it in
        ///     every build with a default of 1 (its own MergeBlendTreePass.ALWAYS_ONE), so we use that one rather than a
        ///     parameter of our own.
        /// </summary>
        private const string AlwaysOne = "__ModularAvatarInternal/One";

        private const string LayerName = "Modular Avatar EX: Param Only";

        public override string QualifiedName => "io.github.ykysnk.ModularAvatarExtensions.ParamOnlyObject";
        public override string DisplayName => "Modular Avatar Extensions Param-Only Object";

        protected override void Execute(BuildContext ctx)
        {
            var avatar = ctx.AvatarRootObject;
            var objectGroups = avatar.GetComponentsInChildren<ModularAvatarExtensionsParamOnlyObjectBase>(true)
                .Where(c => c)
                .GroupBy(c => c.gameObject)
                .Select(group => (gameObject: group.Key, components: group.ToArray()))
                .ToArray();

            LogC($"Find {objectGroups.Length} param only objects");

            if (objectGroups.Length < 1) return;

            var fullNameSaver = ctx.GetState<ModularAvatarExtensionsContext.Retained>().ComponentFullPathProps;
            var targets = new List<(GameObject gameObject, ParamPassData data)>();
            var paramNames = new HashSet<string>();

            foreach (var (gameObject, components) in objectGroups)
                using (ErrorReport.WithContextObject(gameObject))
                    try
                    {
                        if (!gameObject)
                        {
                            LogNonFatal("error.param_only_object_pass.game_object_is_null",
                                fullNameSaver.GetValueOrDefault(components.First(), "Unknown Path"));
                            continue;
                        }

                        var allParams = components.SelectMany(x => x.ParamDatas).GroupBy(x => x.ParamName)
                            .Select(x => x.First())
                            .ToArray();

                        if (allParams.Length < 1)
                        {
                            LogNonFatal("error.param_only_object_pass.no_param_data");
                            continue;
                        }

                        // A param-only object component on the same object as a plain one follows that one, so the
                        // dedicated "only" components win over the configurable one.
                        var reverse = components.Any(x => x is ModularAvatarExtensionsParamOnlyObject)
                            ? components.Any(x => x is ModularAvatarExtensionsParamOnlyObject { reverse: true })
                            : components.First().reverse;

                        targets.Add((gameObject, new ParamPassData(allParams, reverse)));
                        paramNames.UnionWith(allParams.Select(x => x.ParamName));
                    }
                    catch (Exception e)
                    {
                        ErrorReport.ReportException(e);
                        throw;
                    }

            // The animation can only hide an object, so every target has to be active in the built avatar. This runs
            // before Modular Avatar so the states Modular Avatar reads for its own toggles are the ones left here.
            foreach (var (gameObject, _) in targets)
                using (ErrorReport.WithContextObject(gameObject))
                    try
                    {
                        gameObject.SetActive(true);
                    }
                    catch (Exception e)
                    {
                        ErrorReport.ReportException(e);
                        throw;
                    }

            var asc = ctx.Extension<AnimatorServicesContext>();
            var fx = asc.ControllerContext.Controllers[VRCAvatarDescriptor.AnimLayerType.FX];
            if (fx == null) return;

            // Only the conditions need declaring; AlwaysOne is Modular Avatar's own parameter and is declared with a
            // default of 1 in every build (MergeBlendTreePass adds it unconditionally, even with no merge blend tree on
            // the avatar), so declaring it here would only add a second, unreachable value.
            foreach (var paramName in paramNames.Where(paramName => !fx.Parameters.ContainsKey(paramName)))
                fx.SetParameter(paramName, new()
                {
                    name = paramName,
                    type = AnimatorControllerParameterType.Float,
                    defaultFloat = 0
                });

            // The "do nothing" side of every blend tree below: one empty clip, shared by all of them. While a condition
            // holds, this layer has to contribute nothing at all, so the layers under it keep driving the object, and
            // that only works as long as this clip animates nothing. Modular Avatar builds its own AlwaysOnClip the same
            // way, and its object disables use an empty "NullMotion" clip for the same reason.
            var noOp = VirtualClip.Create("No Op");

            var root = VirtualBlendTree.Create(LayerName);
            root.BlendType = BlendTreeType.Direct;
            root.NormalizedBlendValues = false;
            root.UseAutomaticThresholds = false;
            root.Children = targets
                .Where(target => target.gameObject && target.data.ParamDatas.Any())
                .SelectMany(target =>
                {
                    using (ErrorReport.WithContextObject(target.gameObject))
                        try
                        {
                            return GenerateChild(asc, noOp, target.gameObject, target.data);
                        }
                        catch (Exception e)
                        {
                            ErrorReport.ReportException(e);
                            throw;
                        }
                })
                .ToImmutableList();

            var layer = fx.AddLayer(new LayerPriority(999999), LayerName);
            layer.BlendingMode = AnimatorLayerBlendingMode.Override;
            layer.DefaultWeight = 1;

            var state = layer.StateMachine!.AddState("Param Only", root);
            layer.StateMachine.DefaultState = state;
            state.WriteDefaultValues = true;
        }

        private static void Toggling(AnimatorServicesContext asc, VirtualClip clip, GameObject gameObject,
            bool active)
        {
            var curve = new AnimationCurve();
            curve.AddKey(0, active ? 1 : 0);

            clip.SetFloatCurve(asc.ObjectPathRemapper.GetVirtualPathForObject(gameObject), typeof(GameObject),
                "m_IsActive", curve);
        }

        private static IEnumerable<VirtualBlendTree.VirtualChildMotion> GenerateChild(AnimatorServicesContext asc,
            VirtualMotion noOp, GameObject gameObject, ParamPassData data)
        {
            if (!gameObject)
                throw new ArgumentNullException(nameof(gameObject));

            // The object is active in the built avatar, so every case animates "hide" and the target value only decides
            // which side of the threshold hides it. That is what makes the inverted component actually invert.
            var hideClip = VirtualClip.Create("Disable");
            Toggling(asc, hideClip, gameObject, false);

            return data.ParamDatas.Select(paramData =>
            {
                var tree = VirtualBlendTree.Create($"{gameObject.name} - {paramData.ParamName} - {paramData.ParamValue}");
                tree.BlendType = BlendTreeType.Simple1D;
                tree.UseAutomaticThresholds = false;
                tree.BlendParameter = paramData.ParamName;
                tree.Children = paramData.ParamValue > 0
                    ? ImmutableList.Create(
                        new VirtualBlendTree.VirtualChildMotion
                        {
                            Motion = hideClip,
                            Threshold = 0
                        },
                        new VirtualBlendTree.VirtualChildMotion
                        {
                            Motion = noOp,
                            Threshold = paramData.ParamValue
                        })
                    : ImmutableList.Create(
                        new VirtualBlendTree.VirtualChildMotion
                        {
                            Motion = noOp,
                            Threshold = paramData.ParamValue
                        },
                        new VirtualBlendTree.VirtualChildMotion
                        {
                            Motion = hideClip,
                            Threshold = 1
                        });

                return new VirtualBlendTree.VirtualChildMotion
                {
                    Motion = tree,
                    DirectBlendParameter = AlwaysOne,
                    TimeScale = 1
                };
            });
        }
    }
}
#endif
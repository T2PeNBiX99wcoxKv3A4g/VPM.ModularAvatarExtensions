#if MAEX_VRCSDK3_AVATARS
using System;
using System.Collections.Generic;
using System.Linq;
using io.github.ykysnk.ModularAvatarExtensions.Editor.PluginDefinition;
using io.github.ykysnk.utils.Extensions;
using nadena.dev.ndmf;
using nadena.dev.ndmf.animator;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Animation
{
    [RunsOnPlatforms(WellKnownPlatforms.VRChatAvatar30)]
    internal class ParamOnlyObjectPass : MaexPass<ParamOnlyObjectPass>
    {
        /// <summary>Constant parameter that keeps every direct blend tree child at full weight.</summary>
        private const string AlwaysOne = "__ModularAvatarInternal/One";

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
            // after Modular Avatar so a toggle of theirs cannot leave one of them inactive.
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

            // The "do nothing" side of every blend tree below: an empty clip. While a condition holds, this layer has to
            // contribute nothing at all, so the layers under it keep driving the object. Modular Avatar builds the same
            // shape for its delayed object disables (an empty "NullMotion" clip inside a Direct blend tree of a state
            // with WriteDefaultValues on), so do not give this clip a curve.
            var nullMotion = new AnimationClip
            {
                name = "_"
            };

            var blendTree = new BlendTree
            {
                blendType = BlendTreeType.Direct,
                useAutomaticThresholds = false,
                children = targets
                    .Where(target => target.gameObject && target.data.ParamDatas.Any())
                    .SelectMany(target =>
                    {
                        using (ErrorReport.WithContextObject(target.gameObject))
                            try
                            {
                                return GenerateChild(asc, nullMotion, target.gameObject, target.data);
                            }
                            catch (Exception e)
                            {
                                ErrorReport.ReportException(e);
                                throw;
                            }
                    })
                    .ToArray()
            };

            var layer = fx.AddLayer(new(999999), "Modular Avatar EX: Param Only");
            var state = layer.StateMachine!.AddState("Param Only");
            layer.StateMachine.DefaultState = state;

            state.WriteDefaultValues = true;
            state.Motion = asc.ControllerContext.Clone(blendTree);

            foreach (var paramName in paramNames.Where(paramName => !fx.Parameters.TryGetValue(paramName, out _)))
                fx.Parameters = fx.Parameters.Add(paramName, new()
                {
                    name = paramName,
                    type = AnimatorControllerParameterType.Float,
                    defaultFloat = 0
                });
        }

        private static void Toggling(AnimatorServicesContext asc, AnimationClip clip, GameObject[] gameObjects,
            bool active)
        {
            var curve = new AnimationCurve();
            curve.AddKey(0, active ? 1 : 0);

            foreach (var activeBinding in gameObjects
                         .Select(gameObject => asc.ObjectPathRemapper.GetVirtualPathForObject(gameObject)).Select(path =>
                             EditorCurveBinding.FloatCurve(path, typeof(GameObject), "m_IsActive")))
                AnimationUtility.SetEditorCurve(clip, activeBinding, curve);
        }

        private static void Toggling(AnimatorServicesContext asc, AnimationClip clip, GameObject gameObject,
            bool active) => Toggling(asc, clip, new[]
        {
            gameObject
        }, active);

        private static ChildMotion[] GenerateChild(AnimatorServicesContext asc, Motion nullMotion, GameObject gameObject,
            ParamPassData data)
        {
            if (!gameObject)
                throw new ArgumentNullException(nameof(gameObject));

            // The object is active in the built avatar, so every case animates "hide" and the target value only decides
            // which side of the threshold hides it. That is what makes the inverted component actually invert.
            var clip = new AnimationClip
            {
                name = "Disable"
            };

            Toggling(asc, clip, gameObject, false);

            return data.ParamDatas.Select(paramData => paramData.ParamValue > 0
                ? new ChildMotion
                {
                    motion = new BlendTree
                    {
                        name = $"{gameObject.name} - {paramData.ParamName} - {paramData.ParamValue}",
                        blendType = BlendTreeType.Simple1D,
                        useAutomaticThresholds = false,
                        blendParameter = paramData.ParamName,
                        children = new[]
                        {
                            new ChildMotion
                            {
                                motion = clip,
                                timeScale = 1,
                                threshold = 0
                            },
                            new ChildMotion
                            {
                                motion = nullMotion,
                                timeScale = 1,
                                threshold = paramData.ParamValue
                            }
                        }
                    },
                    directBlendParameter = AlwaysOne,
                    timeScale = 1
                }
                : new()
                {
                    motion = new BlendTree
                    {
                        name = $"{gameObject.name} - {paramData.ParamName} - {paramData.ParamValue}",
                        blendType = BlendTreeType.Simple1D,
                        useAutomaticThresholds = false,
                        blendParameter = paramData.ParamName,
                        children = new[]
                        {
                            new ChildMotion
                            {
                                motion = nullMotion,
                                timeScale = 1,
                                threshold = paramData.ParamValue
                            },
                            new ChildMotion
                            {
                                motion = clip,
                                timeScale = 1,
                                threshold = 1
                            }
                        }
                    },
                    directBlendParameter = AlwaysOne,
                    timeScale = 1
                }).ToArray();
        }
    }
}
#endif
#if MAEX_VRCSDK3_AVATARS
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using io.github.ykysnk.utils.Extensions;
using nadena.dev.ndmf;
using nadena.dev.ndmf.animator;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Animation
{
    [RunsOnPlatforms(WellKnownPlatforms.VRChatAvatar30)]
    internal class MmdLayerFixPass : MaexPass<MmdLayerFixPass>
    {
        private const string MmdLayerName = "Modular Avatar: MMD Control";
        private const string MergeBlendTreeLayerName = "ModularAvatar: Merge Blend Tree";
        private const string DummyLayerName = "Modular Avatar EX: MMD Dummy";
        private const string DummyParameterName = "__MAEX/Internal/IsDummy";
        private const int MmdLayerMustIndex = 2;

        private int _index;

        public override string QualifiedName => "io.github.ykysnk.ModularAvatarExtensions.MMDLayerFix";
        public override string DisplayName => "Modular Avatar Extensions MMD Layer Fix";

        protected override void Execute(BuildContext ctx)
        {
            // The pass instance lives for the whole editor session; the numbering of the dummy parameters must not
            // keep rising from build to build.
            _index = 0;

            var avatar = ctx.AvatarRootObject;
            var layerFixes = avatar.GetComponentsInChildren<ModularAvatarExtensionsMmdLayerFix>(true);

            if (layerFixes.Length == 0) return;
            var asc = ctx.Extension<AnimatorServicesContext>();
            if (!asc.ControllerContext.Controllers.TryGetValue(VRCAvatarDescriptor.AnimLayerType.FX, out var fx) ||
                fx == null)
            {
                using (ErrorReport.WithContextObject(layerFixes[0]))
                    LogNonFatal("error.mmd_layer_fix_pass.layers_not_found");
                return;
            }

            var index = 0;
            var found = 0;
            VirtualLayer? mmdLayer = null;
            VirtualLayer? mergeBlendTreeLayer = null;
            var mmdLayerIndex = 0;
            var mergeBlendTreeLayerIndex = 0;

            foreach (var layer in fx.Layers)
            {
                if (found > 1) break;

                switch (layer.Name)
                {
                    case MmdLayerName:
                        mmdLayer = layer;
                        mmdLayerIndex = index;
                        found++;
                        break;
                    case MergeBlendTreeLayerName:
                        mergeBlendTreeLayer = layer;
                        mergeBlendTreeLayerIndex = index;
                        found++;
                        break;
                }

                index++;
            }

            if (found < 1)
            {
                using (ErrorReport.WithContextObject(layerFixes[0]))
                    LogNonFatal("error.mmd_layer_fix_pass.layers_not_found");
                return;
            }

            // Every fix in the avatar contributes, wherever it sits: the parameters they name are one list, and a name
            // two of them ask for is only written once.
            var parameters = layerFixes
                .SelectMany(layerFix => layerFix.parameters)
                .Where(parameter => parameter != null && !string.IsNullOrWhiteSpace(parameter.ParamName))
                .GroupBy(parameter => parameter.ParamName, StringComparer.Ordinal)
                .Select(group => group.First())
                .ToArray();

            var currentLayers = fx.Layers.ToList();
            var newLayers = new List<VirtualLayer>();
            var moveMmdLayer = false;

            if (mmdLayer != null)
                AddParameters(fx, mmdLayer, parameters);
            else if (parameters.Length > 0)
                using (ErrorReport.WithContextObject(layerFixes[0]))
                    LogNonFatal("error.mmd_layer_fix_pass.no_mmd_layer");

            if (mmdLayer != null)
            {
                LogC($"MA MMD layer found! -> Name: {mmdLayer.Name} | Index: {mmdLayerIndex}");

                if (mmdLayerIndex > MmdLayerMustIndex)
                {
                    for (var i = 0; i < MmdLayerMustIndex; i++)
                    {
                        if (i is > 0 and < MmdLayerMustIndex)
                        {
                            CreateDummyLayer(fx, newLayers);
                            continue;
                        }

                        if (!currentLayers.TryGetValue(i, out var layer)) continue;
                        newLayers.Add(layer);
                        currentLayers.Remove(layer);
                    }

                    currentLayers.Remove(mmdLayer);
                    newLayers.Add(mmdLayer);
                    moveMmdLayer = true;
                    LogC($"MA MMD layer moved to index {MmdLayerMustIndex}!");
                }
            }

            if (mergeBlendTreeLayer != null)
            {
                LogC(
                    $"MA merge blend tree layer -> Name: {mergeBlendTreeLayer.Name} | Index: {mergeBlendTreeLayerIndex}");

                if (mergeBlendTreeLayerIndex < MmdLayerMustIndex + 1)
                {
                    if (!moveMmdLayer)
                        for (var i = 0; i < MmdLayerMustIndex + 1; i++)
                        {
                            if (i is > 0 and < MmdLayerMustIndex + 1)
                            {
                                CreateDummyLayer(fx, newLayers);
                                continue;
                            }

                            if (!currentLayers.TryGetValue(i, out var layer)) continue;
                            newLayers.Add(layer);
                            currentLayers.Remove(layer);
                        }

                    currentLayers.Remove(mergeBlendTreeLayer);
                    newLayers.Add(mergeBlendTreeLayer);
                    LogC($"MA merge blend tree layer moved to index {MmdLayerMustIndex + 1}!");
                }
            }

            fx.Layers = newLayers.Concat(currentLayers).ToArray();
        }

        /// <summary>
        ///     Writes the parameters the user asked for into the clip Modular Avatar's control layer runs. That clip
        ///     holds each of them at 1 while the layer is alive; an MMD world turns the layer's weight to zero, the clip
        ///     stops running, and with write defaults on the parameters fall back to their default of 0.
        /// </summary>
        private static void AddParameters(VirtualAnimatorController fx, VirtualLayer mmdLayer,
            IReadOnlyCollection<MmdLayerFixParameter> parameters)
        {
            if (parameters.Count == 0) return;

            var motions = mmdLayer.StateMachine == null
                ? new()
                : mmdLayer.StateMachine.AllStates()
                    .Select(state => state.Motion)
                    .OfType<VirtualClip>()
                    .Distinct()
                    .ToList();

            if (motions.Count == 0)
            {
                LogNonFatal("error.mmd_layer_fix_pass.no_detection_clip");
                return;
            }

            foreach (var parameter in parameters)
            {
                var name = parameter?.ParamName;
                if (string.IsNullOrEmpty(name)) continue;
                var parameterName = name!;

                // The state is written with a float curve, so the parameter is a float whatever type the entry names:
                // a curve cannot drive a bool or an int parameter. An existing one is turned into a float as well, so
                // the parameter the avatar ends up with is the one the detection writes.
                fx.SetParameter(parameterName, new()
                {
                    name = parameterName,
                    type = AnimatorControllerParameterType.Float,
                    defaultFloat = 0
                });

                var binding = EditorCurveBinding.FloatCurve("", typeof(Animator), parameterName);
                foreach (var motion in motions) motion.SetFloatCurve(binding, AnimationCurve.Constant(0, 1, 1));
            }
        }

        private void CreateDummyLayer(VirtualAnimatorController fx, List<VirtualLayer> newLayers)
        {
            var dummy = fx.AddLayer(new(0), DummyLayerName);
            var s = dummy.StateMachine!.DefaultState = dummy.StateMachine.AddState("Dummy");
            var s2 = dummy.StateMachine.AddState("Dummy2", position: new Vector2(0, -20));
            var behaviours = new List<StateMachineBehaviour>();
            var driver = ScriptableObject.CreateInstance<VRCAvatarParameterDriver>();
            var dummyParameterName = $"{DummyParameterName}##{_index++}";

            fx.Parameters = fx.Parameters.SetItem(dummyParameterName, new()
            {
                name = dummyParameterName,
                type = AnimatorControllerParameterType.Bool,
                defaultBool = false
            });

            driver.parameters = new()
            {
                new()
                {
                    name = dummyParameterName,
                    type = VRC_AvatarParameterDriver.ChangeType.Set,
                    value = 1
                }
            };

            behaviours.Add(driver);

            var emptyClip = VirtualClip.Create("_");
            s.Motion = emptyClip;
            s2.Motion = emptyClip;
            s2.Behaviours = behaviours.ToImmutableList();

            var sTos2 = VirtualStateTransition.Create();
            sTos2.SetDestination(s2);

            var sTos2Conditions = new List<AnimatorCondition>
            {
                new()
                {
                    parameter = dummyParameterName,
                    mode = AnimatorConditionMode.IfNot,
                    threshold = 1
                }
            };

            sTos2.Conditions = sTos2Conditions.ToImmutableList();
            s.Transitions = ImmutableList.Create(sTos2);
            newLayers.Add(dummy);
        }
    }
}
#endif
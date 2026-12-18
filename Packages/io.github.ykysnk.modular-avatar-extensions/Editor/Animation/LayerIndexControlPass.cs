#if MAEX_VRCSDK3_AVATARS
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using nadena.dev.ndmf;
using nadena.dev.ndmf.animator;
using UnityEngine;
using Object = UnityEngine.Object;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Animation
{
    /// <summary>
    ///     Moves animation layers to the index requested by a <see cref="ModularAvatarExtensionsLayerIndexControl" />
    ///     behaviour placed on the layer's state machine. The behaviour is consumed by the build, like Modular Avatar's
    ///     MMD Layer Control.
    /// </summary>
    [RunsOnPlatforms(WellKnownPlatforms.VRChatAvatar30)]
    internal class LayerIndexControlPass : MaexPass<LayerIndexControlPass>
    {
        public override string QualifiedName => "io.github.ykysnk.ModularAvatarExtensions.LayerIndexControl";
        public override string DisplayName => "Modular Avatar Extensions Layer Index Control";

        protected override void Execute(BuildContext ctx)
        {
            var asc = ctx.Extension<AnimatorServicesContext>();

            foreach (var controller in asc.ControllerContext.Controllers.Values.Distinct().ToArray())
            {
                if (controller == null) continue;
                Apply(controller);
            }
        }

        private void Apply(VirtualAnimatorController controller)
        {
            var layers = controller.Layers.ToArray();
            if (layers.Length < 1) return;

            var targets = new Dictionary<VirtualLayer, int>();
            var claimedIndices = new HashSet<int>();

            foreach (var layer in layers)
            {
                var controls = layer.StateMachine?.Behaviours
                    .OfType<ModularAvatarExtensionsLayerIndexControl>()
                    .ToArray();
                if (controls == null || controls.Length < 1) continue;

                if (controls.Length > 1)
                    LogSimple("Multiple Layer Index Controls",
                        $"Layer '{layer.Name}' has {controls.Length} Layer Index Control behaviours; only the first is used.",
                        "Keep one Layer Index Control on each layer.", ErrorSeverity.NonFatal);

                var target = Mathf.Clamp(controls[0].LayerIndex, 0, layers.Length - 1);
                if (!claimedIndices.Add(target))
                {
                    LogSimple("Duplicate Layer Index",
                        $"Layer '{layer.Name}' requests index {target}, which is already used by another layer.",
                        "Use a different index for each controlled layer.", ErrorSeverity.NonFatal);
                    continue;
                }

                targets[layer] = target;
            }

            if (targets.Count > 0)
            {
                var result = new VirtualLayer[layers.Length];
                var uncontrolled = new List<VirtualLayer>();

                foreach (var layer in layers)
                {
                    if (targets.TryGetValue(layer, out var target))
                        result[target] = layer;
                    else
                        uncontrolled.Add(layer);
                }

                var nextIndex = 0;
                foreach (var layer in uncontrolled)
                {
                    while (result[nextIndex] != null) nextIndex++;
                    result[nextIndex++] = layer;
                }

                if (!result.SequenceEqual(layers))
                {
                    controller.Layers = result;
                    foreach (var (layer, target) in targets)
                    {
                        var previousIndex = Array.IndexOf(layers, layer);
                        if (previousIndex != target)
                            LogC($"Move layer '{layer.Name}' from index {previousIndex} to index {target}");
                    }
                }
            }

            foreach (var layer in layers) RemoveControls(layer);
        }

        private static void RemoveControls(VirtualLayer layer)
        {
            var stateMachine = layer.StateMachine;
            if (stateMachine == null) return;

            var behaviours = stateMachine.Behaviours;
            var controls = behaviours.OfType<ModularAvatarExtensionsLayerIndexControl>().ToArray();
            if (controls.Length < 1) return;

            stateMachine.Behaviours = behaviours
                .Where(behaviour => behaviour is not ModularAvatarExtensionsLayerIndexControl)
                .ToImmutableList();
            foreach (var control in controls) Object.DestroyImmediate(control);
        }
    }
}
#endif

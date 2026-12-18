#if MAEX_VRCSDK3_AVATARS
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using nadena.dev.ndmf.preview;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Animation
{
    /// <summary>
    ///     Previews the default visibility of objects controlled by
    ///     <see cref="ModularAvatarExtensionsParamOnlyObjectBase" /> components. The built avatar keeps those objects active
    ///     and lets the generated FX layer hide them when the parameter conditions fail; the preview follows the same
    ///     conditions with every parameter left at its default value of 0.
    /// </summary>
    internal class ParamOnlyObjectPreview : IRenderFilter
    {
        private static readonly TogglablePreviewNode EnableNode = TogglablePreviewNode.Create(
            () => "Param Only Object",
            "io.github.ykysnk.ModularAvatarExtensions/ParamOnlyObjectPreview"
        );

        public bool CanEnableRenderers => true;

        public IEnumerable<TogglablePreviewNode> GetPreviewControlNodes()
        {
            yield return EnableNode;
        }

        public bool IsEnabled(ComputeContext context) => context.Observe(EnableNode.IsEnabled);

        public ImmutableList<RenderGroup> GetTargetGroups(ComputeContext context)
        {
            var roots = context.GetAvatarRoots();
            return roots.SelectMany(avatarRoot => RootsForAvatar(context, avatarRoot)).ToImmutableList();
        }

        public Task<IRenderFilterNode> Instantiate(RenderGroup group, IEnumerable<(Renderer, Renderer)> proxyPairs,
            ComputeContext context) =>
            Task.FromResult<IRenderFilterNode>(new Node(group.GetData<bool>()));

        private static IEnumerable<RenderGroup> RootsForAvatar(ComputeContext context, GameObject avatarRoot)
        {
            if (avatarRoot == null || !context.ActiveInHierarchy(avatarRoot))
                yield break;

            var renderers = context.GetComponentsInChildren<Renderer>(avatarRoot, true);
            var paramOnlyComponents =
                context.GetComponentsInChildren<ModularAvatarExtensionsParamOnlyObjectBase>(avatarRoot, true);
            if (paramOnlyComponents.Length < 1) yield break;

            var defaultVisibility = DefaultVisibilityByObject(context, paramOnlyComponents);

            foreach (var renderer in renderers)
            {
                if (renderer is not MeshRenderer and not SkinnedMeshRenderer) continue;

                var currentlyEnabled = context.ActiveInHierarchy(renderer.gameObject);
                var overrideEnabled = EnabledAfterBuild(renderer.transform, avatarRoot.transform, defaultVisibility);

                if (overrideEnabled != currentlyEnabled)
                    yield return RenderGroup.For(renderer).WithData(overrideEnabled, (x, y) => x == y);
            }
        }

        private static Dictionary<GameObject, bool> DefaultVisibilityByObject(ComputeContext context,
            ModularAvatarExtensionsParamOnlyObjectBase[] components)
        {
            var groups = components
                .Where(component => component)
                .GroupBy(component => component.gameObject)
                .ToArray();

            var result = new Dictionary<GameObject, bool>();

            foreach (var group in groups)
            {
                foreach (var component in group) context.Observe(component);

                // Mirrors ParamOnlyObjectPass: parameters with the same name keep the first one, and the object is
                // hidden at the default parameter value when any condition expects a positive value.
                var parameters = group
                    .SelectMany(component => component.ParamDatas)
                    .GroupBy(parameter => parameter.ParamName)
                    .Select(parameters => parameters.First())
                    .ToArray();

                if (parameters.Length < 1) continue;

                result[group.Key] = parameters.All(parameter => !(parameter.ParamValue > 0f));
            }

            return result;
        }

        /// <summary>
        ///     Whether the renderer is visible in the built avatar with default parameters. A param-only component makes
        ///     its object active during the build, so its default visibility comes from its conditions; objects without
        ///     one keep their authored active state.
        /// </summary>
        private static bool EnabledAfterBuild(Transform start, Transform avatarRoot,
            Dictionary<GameObject, bool> paramOnlyVisibility)
        {
            for (var cursor = start; cursor != null; cursor = cursor.parent)
            {
                var gameObject = cursor.gameObject;
                var enabled = gameObject.activeSelf;

                if (paramOnlyVisibility.TryGetValue(gameObject, out var paramOnlyEnabled))
                    enabled = paramOnlyEnabled;

                if (!enabled) return false;
                if (cursor == avatarRoot) break;
            }

            return true;
        }

        private class Node : IRenderFilterNode
        {
            private readonly bool _shouldEnable;

            public Node(bool shouldEnable) => _shouldEnable = shouldEnable;
            public RenderAspects WhatChanged => 0;

            public void OnFrame(Renderer original, Renderer proxy)
            {
                proxy.enabled = _shouldEnable;
            }
        }
    }
}
#endif

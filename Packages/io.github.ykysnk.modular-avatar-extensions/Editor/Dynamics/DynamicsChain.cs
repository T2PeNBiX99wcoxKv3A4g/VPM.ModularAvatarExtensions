#if MAEX_VRCSDK3_BASE
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEngine;
using VRC.Dynamics;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    /// <summary>
    ///     The bones a phys bone moves and the transforms its settings point at, resolved the same way for the scene
    ///     view gizmos and for the editor preview.
    /// </summary>
    internal static class DynamicsChain
    {
        internal const int MaxBones = 64;
        private const int MaxChains = 32;

        /// <summary>The transform a reference names, or null when it names nothing or nothing inside the avatar.</summary>
        internal static Transform? Root(AvatarObjectReference? reference, Component wrapper) =>
            reference?.Get(wrapper)?.transform;

        internal static HashSet<Transform> ResolveAll(IEnumerable<AvatarObjectReference>? references,
            Component wrapper) =>
            references == null
                ? new HashSet<Transform>()
                : references.Select(reference => Root(reference, wrapper)).Where(t => t != null)
                    .ToHashSet()!;

        /// <summary>
        ///     The chains the phys bone moves. A single child continues the chain the root starts; several children split
        ///     it the way the multi-child type says: Ignore leaves the root where it is and moves every child as its own
        ///     chain, First joins the root to the first child and starts the other chains at the children. Average is
        ///     handled as First: a root that follows the chains fed its own motion back into them, so the preview never
        ///     settled and the stable approximation stays.
        /// </summary>
        internal static List<List<Transform>> Chains(Transform root, VRCPhysBoneBase.MultiChildType multiChildType,
            HashSet<Transform> ignored)
        {
            var chains = new List<List<Transform>>();
            var children = Children(root, ignored);

            if (children.Count <= 1)
            {
                chains.Add(Follow(root, ignored));
                return chains;
            }

            if (multiChildType == VRCPhysBoneBase.MultiChildType.Ignore)
            {
                foreach (var child in children.Take(MaxChains))
                    chains.Add(Follow(child, ignored));

                return chains;
            }

            chains.Add(Follow(root, ignored));

            foreach (var child in children.Skip(1).Take(MaxChains - 1))
                chains.Add(Follow(child, ignored));

            return chains;
        }

        /// <summary>
        ///     The transforms the root of another phys bone of the same avatar starts at. VRChat leaves them out of the
        ///     chains of this component when it is told to ignore other phys bones, so their bones are not moved twice.
        /// </summary>
        internal static HashSet<Transform> OtherRoots(Component wrapper)
        {
            var roots = new HashSet<Transform>();
            var avatar = wrapper.transform.root;

            foreach (var other in avatar.GetComponentsInChildren<ModularAvatarExtensionsPhysBone>(true))
            {
                if (ReferenceEquals(other, wrapper)) continue;

                var root = Root(other.rootTransform, other);
                if (root != null) roots.Add(root);
            }

            // A component of the SDK counts the same way, so an avatar that mixes both kinds does not have one of them
            // move the bones of the other.
            foreach (var other in avatar.GetComponentsInChildren<VRCPhysBoneBase>(true))
            {
                if (ReferenceEquals(other, wrapper)) continue;

                roots.Add(other.GetRootTransform());
            }

            return roots;
        }

        /// <summary>Draws all the chains of a phys bone, in one flat list, for the callers that do not split them.</summary>
        internal static List<Transform> Bones(Transform root, VRCPhysBoneBase.MultiChildType multiChildType,
            HashSet<Transform> ignored) =>
            Chains(root, multiChildType, ignored).SelectMany(chain => chain).ToList();

        private static List<Transform> Follow(Transform first, HashSet<Transform> ignored)
        {
            var bones = new List<Transform> { first };
            var current = SingleChild(first, ignored);

            while (current != null && bones.Count < MaxBones)
            {
                bones.Add(current);
                current = SingleChild(current, ignored);
            }

            return bones;
        }

        /// <summary>The only child of a bone, or null when it has none or several: a branch ends the chain.</summary>
        private static Transform? SingleChild(Transform parent, HashSet<Transform> ignored)
        {
            Transform? only = null;

            for (var i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (ignored.Contains(child)) continue;
                if (only != null) return null;
                only = child;
            }

            return only;
        }

        private static List<Transform> Children(Transform parent, HashSet<Transform> ignored)
        {
            var children = new List<Transform>();

            for (var i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (ignored.Contains(child)) continue;
                children.Add(child);
            }

            return children;
        }
    }
}
#endif

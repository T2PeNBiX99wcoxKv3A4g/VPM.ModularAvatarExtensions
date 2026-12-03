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
        ///     The bones the phys bone moves, which are the whole subtree of its root transform. A bone with several
        ///     children is a branch, not the end of anything: every branch is followed, which is how the component
        ///     collects them and how the preview moves them.
        /// </summary>
        internal static List<Bone> Tree(Transform root, HashSet<Transform> ignored)
        {
            var bones = new List<Bone>();
            Add(root, -1, 0, ignored, bones);
            return bones;
        }

        private static void Add(Transform transform, int parent, int depth, HashSet<Transform> ignored,
            List<Bone> bones)
        {
            if (bones.Count >= MaxBones) return;

            var index = bones.Count;
            bones.Add(new Bone(transform, parent, depth));

            for (var i = 0; i < transform.childCount; i++)
            {
                var child = transform.GetChild(i);
                if (ignored.Contains(child)) continue;

                Add(child, index, depth + 1, ignored, bones);
            }
        }

        /// <summary>One bone of the subtree: the transform, the bone it hangs from, and how deep it sits.</summary>
        internal readonly struct Bone
        {
            internal Bone(Transform transform, int parent, int depth)
            {
                Transform = transform;
                Parent = parent;
                Depth = depth;
            }

            internal Transform Transform { get; }

            /// <summary>The index of the bone it hangs from, or -1 for the root of the component.</summary>
            internal int Parent { get; }

            internal int Depth { get; }
        }

        /// <summary>
        ///     The transforms the root of another phys bone of the same avatar starts at. VRChat leaves them out of the
        ///     bones of this component when it is told to ignore other phys bones, so their bones are not moved twice.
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
    }
}
#endif

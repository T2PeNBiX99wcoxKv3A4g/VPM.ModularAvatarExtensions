#if MAEX_VRCSDK3_BASE
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEngine;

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
        ///     The bones the phys bone follows: the root, then the first child of every bone. A bone with more than one
        ///     child ends the chain when the multi-child type tells the phys bone to ignore the extra children.
        /// </summary>
        internal static List<Transform> Bones(Transform root, bool stopAtBranch, HashSet<Transform> ignored)
        {
            var bones = new List<Transform>();
            var current = root;

            while (current != null && bones.Count < MaxBones)
            {
                bones.Add(current);

                Transform? next = null;
                var branches = 0;

                for (var i = 0; i < current.childCount; i++)
                {
                    var child = current.GetChild(i);
                    if (ignored.Contains(child)) continue;

                    branches++;
                    next ??= child;
                }

                if (branches > 1 && stopAtBranch) break;

                current = next;
            }

            return bones;
        }
    }
}
#endif

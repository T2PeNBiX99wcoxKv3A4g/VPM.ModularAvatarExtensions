#if MAEX_VRCSDK3_BASE
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    /// <summary>
    ///     Draws the shapes the wrappers stand for in the scene view, the way the VRChat components draw themselves:
    ///     the chain of a phys bone and the reach of its collision, the shape of a collider, and the shape of a contact.
    /// </summary>
    internal static class DynamicsGizmos
    {
        private static readonly Color PhysBoneColor = new(0.2f, 0.9f, 0.9f, 1f);
        private static readonly Color ColliderColor = new(1f, 0.85f, 0.2f, 1f);
        private static readonly Color SenderColor = new(0.3f, 1f, 0.4f, 1f);
        private static readonly Color ReceiverColor = new(0.3f, 0.6f, 1f, 1f);

        private const int MaxBones = 64;

        [DrawGizmo(GizmoType.Selected | GizmoType.InSelectionHierarchy | GizmoType.NonSelected)]
        private static void DrawPhysBone(ModularAvatarExtensionsPhysBone wrapper, GizmoType gizmoType)
        {
            if (!wrapper.showGizmos || !wrapper.isActiveAndEnabled) return;

            var root = Root(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            var ignored = ResolveAll(wrapper.ignoreTransforms, wrapper);
            var chain = Chain(root, wrapper.multiChildType == VRCPhysBoneBase.MultiChildType.Ignore, ignored);

            var color = Gizmos.color;

            // The collision radius is what the phys bone checks every bone against, so it is drawn at every bone
            // rather than once at the root.
            if (wrapper.allowCollision != VRCPhysBoneBase.AdvancedBool.False && wrapper.radius > 0f)
            {
                Gizmos.color = ColliderColor;

                foreach (var bone in chain)
                    Gizmos.DrawWireSphere(bone.position, wrapper.radius * ScaleOf(bone));
            }

            Gizmos.color = PhysBoneColor;

            foreach (var bone in chain)
                Gizmos.DrawWireSphere(bone.position, SceneViewScale(bone.position) * 0.02f);

            for (var i = 1; i < chain.Count; i++)
                Gizmos.DrawLine(chain[i - 1].position, chain[i].position);

            // The last bone falls back to the end point of the chain, which is where the phys bone stops following.
            if (chain.Count > 0 && wrapper.endpointPosition != Vector3.zero)
                Gizmos.DrawLine(chain[^1].position, chain[^1].TransformPoint(wrapper.endpointPosition));

            Gizmos.color = color;
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.InSelectionHierarchy | GizmoType.NonSelected)]
        private static void DrawPhysBoneCollider(ModularAvatarExtensionsPhysBoneCollider wrapper, GizmoType gizmoType)
        {
            if (!wrapper.isActiveAndEnabled) return;

            var root = Root(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            var plane = new Vector3(wrapper.radius * 2f, wrapper.radius * 0.02f, wrapper.radius * 2f);

            DrawShape(root, wrapper.shapeType, wrapper.position, wrapper.radius, wrapper.height, plane, ColliderColor);
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.InSelectionHierarchy | GizmoType.NonSelected)]
        private static void DrawContactSender(ModularAvatarExtensionsContactSender wrapper, GizmoType gizmoType)
        {
            if (!wrapper.isActiveAndEnabled) return;

            var root = Root(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            DrawShape(root, ShapeOf(wrapper.shapeType), wrapper.position, wrapper.radius, wrapper.height, wrapper.size,
                SenderColor);
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.InSelectionHierarchy | GizmoType.NonSelected)]
        private static void DrawContactReceiver(ModularAvatarExtensionsContactReceiver wrapper, GizmoType gizmoType)
        {
            if (!wrapper.isActiveAndEnabled) return;

            var root = Root(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            DrawShape(root, ShapeOf(wrapper.shapeType), wrapper.position, wrapper.radius, wrapper.height, wrapper.size,
                ReceiverColor);
        }

        private static VRCPhysBoneColliderBase.ShapeType ShapeOf(ContactBase.ShapeType shapeType) => shapeType switch
        {
            ContactBase.ShapeType.Capsule => VRCPhysBoneColliderBase.ShapeType.Capsule,
            ContactBase.ShapeType.Box => VRCPhysBoneColliderBase.ShapeType.Plane,
            _ => VRCPhysBoneColliderBase.ShapeType.Sphere
        };

        /// <summary>Draws a shape in the space of <paramref name="root" />, which is where the VRChat component has it.</summary>
        private static void DrawShape(Transform root, VRCPhysBoneColliderBase.ShapeType shapeType, Vector3 position,
            float radius, float height, Vector3 box, Color color)
        {
            var matrix = Gizmos.matrix;
            var previous = Gizmos.color;

            Gizmos.matrix = root.localToWorldMatrix;
            Gizmos.color = color;
            radius = Mathf.Max(radius, 0.0001f);

            switch (shapeType)
            {
                case VRCPhysBoneColliderBase.ShapeType.Capsule:
                    DrawCapsule(position, radius, height);
                    break;
                case VRCPhysBoneColliderBase.ShapeType.Plane:
                    Gizmos.DrawWireCube(position, box);
                    break;
                default:
                    Gizmos.DrawWireSphere(position, radius);
                    break;
            }

            Gizmos.color = previous;
            Gizmos.matrix = matrix;
        }

        /// <summary>A capsule standing on its local Y axis, which is how VRChat places a height next to a radius.</summary>
        private static void DrawCapsule(Vector3 position, float radius, float height)
        {
            var half = Mathf.Max(height * 0.5f - radius, 0f);
            var top = position + Vector3.up * half;
            var bottom = position - Vector3.up * half;

            Gizmos.DrawWireSphere(top, radius);
            Gizmos.DrawWireSphere(bottom, radius);

            for (var i = 0; i < 4; i++)
            {
                var angle = i * Mathf.PI * 0.5f;
                var offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                Gizmos.DrawLine(top + offset, bottom + offset);
            }
        }

        /// <summary>Where the phys bone chain starts, following the children the way the chain does.</summary>
        private static List<Transform> Chain(Transform root, bool stopAtBranch, HashSet<Transform> ignored)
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

        private static Transform? Root(AvatarObjectReference? reference, Component wrapper) =>
            reference?.Get(wrapper)?.transform;

        private static HashSet<Transform> ResolveAll(IEnumerable<AvatarObjectReference>? references,
            Component wrapper) =>
            references == null
                ? new HashSet<Transform>()
                : references.Select(reference => Root(reference, wrapper)).Where(t => t != null)
                    .ToHashSet()!;

        /// <summary>Keeps the handles a visible size at any distance, the way the scene view does for its own gizmos.</summary>
        private static float SceneViewScale(Vector3 position)
        {
            var sceneView = SceneView.currentDrawingSceneView;
            if (sceneView == null) return 1f;

            var distance = Vector3.Distance(sceneView.camera.transform.position, position);
            return Mathf.Max(distance, 1f);
        }

        /// <summary>The uniform scale of a bone, which is the space its phys bone radius is measured in.</summary>
        private static float ScaleOf(Transform bone) => bone.lossyScale.x;
    }
}
#endif
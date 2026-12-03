#if MAEX_VRCSDK3_BASE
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
        // VRChat draws the whole phys bone in one light colour: the chain and the limit shape are the same lines.
        private static readonly Color PhysBoneColor = new(0.86f, 0.86f, 0.86f, 1f);
        private static readonly Color ColliderColor = new(1f, 0.85f, 0.2f, 1f);
        private static readonly Color SenderColor = new(0.3f, 1f, 0.4f, 1f);
        private static readonly Color ReceiverColor = new(0.3f, 0.6f, 1f, 1f);

        private const int MaxBones = 64;

        [DrawGizmo(GizmoType.Selected | GizmoType.InSelectionHierarchy | GizmoType.NonSelected)]
        private static void DrawPhysBone(ModularAvatarExtensionsPhysBone wrapper, GizmoType gizmoType)
        {
            if (!wrapper.showGizmos || !wrapper.isActiveAndEnabled) return;

            var root = DynamicsChain.Root(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            var ignored = DynamicsChain.ResolveAll(wrapper.ignoreTransforms, wrapper);
            var chains = DynamicsChain.Chains(root, wrapper.multiChildType, ignored);

            var color = Gizmos.color;
            Gizmos.color = WithAlpha(PhysBoneColor, wrapper.boneOpacity);

            foreach (var chain in chains)
            {
                if (chain.Count == 0) continue;

                // A chain that starts at a child, which is what ignoring the multi-child type does, is joined to the
                // root, so the whole phys bone reads as one connected shape instead of loose pieces.
                if (chain[0] != root) Gizmos.DrawLine(root.position, chain[0].position);

                foreach (var bone in chain)
                    Gizmos.DrawWireSphere(bone.position, SceneViewScale(bone.position) * 0.02f);

                for (var i = 1; i < chain.Count; i++)
                    Gizmos.DrawLine(chain[i - 1].position, chain[i].position);

                // The last bone falls back to the end point of the chain, which is where the phys bone stops following.
                if (wrapper.endpointPosition != Vector3.zero)
                    Gizmos.DrawLine(chain[^1].position, chain[^1].TransformPoint(wrapper.endpointPosition));

                DrawLimits(chain, wrapper);
            }

            // The collision radius is what the phys bone checks every bone against, so it is drawn at every bone rather
            // than once at the root. It only shows once the component actually collides with something.
            if (wrapper.allowCollision != VRCPhysBoneBase.AdvancedBool.False && wrapper.radius > 0f)
                foreach (var chain in chains)
                foreach (var bone in chain)
                    Gizmos.DrawWireSphere(bone.position, wrapper.radius * ScaleOf(bone));

            Gizmos.color = color;
        }

        /// <summary>
        ///     The shape the chain may move in, drawn the way VRChat draws it: a cone for an angle limit, a slice of one
        ///     for a hinge, and the cone swept across the other axis for a polar limit.
        /// </summary>
        private static void DrawLimits(System.Collections.Generic.List<Transform> chain,
            ModularAvatarExtensionsPhysBone wrapper)
        {
            if (wrapper.limitType == VRCPhysBoneBase.LimitType.None) return;

            var color = Gizmos.color;
            Gizmos.color = WithAlpha(PhysBoneColor, wrapper.limitOpacity);

            var center = Quaternion.Euler(wrapper.limitRotation);

            for (var i = 0; i < chain.Count; i++)
            {
                var bone = chain[i];
                if (bone == null) continue;

                var next = i + 1 < chain.Count ? chain[i + 1].position : bone.position + bone.forward * 0.05f;
                var aim = next - bone.position;
                var length = aim.magnitude;

                if (length < 1e-4f) continue;

                aim /= length;

                switch (wrapper.limitType)
                {
                    case VRCPhysBoneBase.LimitType.Angle:
                    case VRCPhysBoneBase.LimitType.Polar:
                        DrawCone(bone.position, center * aim, wrapper.maxAngleX, length);
                        break;
                    case VRCPhysBoneBase.LimitType.Hinge:
                        DrawHingeArc(bone.position, center * aim, wrapper.maxAngleX, length);
                        break;
                }
            }

            Gizmos.color = color;
        }

        /// <summary>A cone of <paramref name="maxAngle" /> around <paramref name="axis" />, as thick as the bone.</summary>
        private static void DrawCone(Vector3 origin, Vector3 axis, float maxAngle, float length)
        {
            if (maxAngle <= 0.01f || maxAngle >= 90f) return;

            var radius = Mathf.Tan(maxAngle * Mathf.Deg2Rad) * length;
            var tip = origin + axis * length;

            Orthonormal(axis, out var right, out var forward);

            const int segments = 24;
            var previous = tip + right * radius;

            for (var i = 1; i <= segments; i++)
            {
                var angle = i * Mathf.PI * 2f / segments;
                var point = tip + (right * Mathf.Cos(angle) + forward * Mathf.Sin(angle)) * radius;
                Gizmos.DrawLine(previous, point);
                previous = point;
            }

            Gizmos.DrawLine(origin, tip + right * radius);
            Gizmos.DrawLine(origin, tip - right * radius);
            Gizmos.DrawLine(origin, tip + forward * radius);
            Gizmos.DrawLine(origin, tip - forward * radius);
        }

        /// <summary>A slice of a circle from minus to plus the limit angle, which is what a hinge allows.</summary>
        private static void DrawHingeArc(Vector3 origin, Vector3 axis, float maxAngle, float length)
        {
            if (maxAngle <= 0.01f || maxAngle >= 90f) return;

            Orthonormal(axis, out var right, out _);
            var hinge = Vector3.Cross(axis, right);

            const int segments = 24;
            var previous = origin + Quaternion.AngleAxis(-maxAngle, hinge) * axis * length;

            for (var i = 1; i <= segments; i++)
            {
                var angle = Mathf.Lerp(-maxAngle, maxAngle, i / (float)segments);
                var point = origin + Quaternion.AngleAxis(angle, hinge) * axis * length;
                Gizmos.DrawLine(previous, point);
                previous = point;
            }

            Gizmos.DrawLine(origin, origin + Quaternion.AngleAxis(-maxAngle, hinge) * axis * length);
            Gizmos.DrawLine(origin, origin + Quaternion.AngleAxis(maxAngle, hinge) * axis * length);
        }

        /// <summary>Two directions perpendicular to <paramref name="axis" /> that form a frame with it.</summary>
        private static void Orthonormal(Vector3 axis, out Vector3 right, out Vector3 forward)
        {
            var up = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > 0.99f ? Vector3.right : Vector3.up;
            right = Vector3.Cross(axis, up).normalized;
            forward = Vector3.Cross(right, axis);
        }

        private static Color WithAlpha(Color color, float alpha) => new(color.r, color.g, color.b,
            Mathf.Clamp01(alpha * color.a));

        [DrawGizmo(GizmoType.Selected | GizmoType.InSelectionHierarchy | GizmoType.NonSelected)]
        private static void DrawPhysBoneCollider(ModularAvatarExtensionsPhysBoneCollider wrapper, GizmoType gizmoType)
        {
            if (!wrapper.isActiveAndEnabled) return;

            var root = DynamicsChain.Root(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            var plane = new Vector3(wrapper.radius * 2f, wrapper.radius * 0.02f, wrapper.radius * 2f);

            DrawShape(root, wrapper.shapeType, wrapper.position, wrapper.radius, wrapper.height, plane, ColliderColor);
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.InSelectionHierarchy | GizmoType.NonSelected)]
        private static void DrawContactSender(ModularAvatarExtensionsContactSender wrapper, GizmoType gizmoType)
        {
            if (!wrapper.isActiveAndEnabled) return;

            var root = DynamicsChain.Root(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            DrawShape(root, ShapeOf(wrapper.shapeType), wrapper.position, wrapper.radius, wrapper.height, wrapper.size,
                SenderColor);
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.InSelectionHierarchy | GizmoType.NonSelected)]
        private static void DrawContactReceiver(ModularAvatarExtensionsContactReceiver wrapper, GizmoType gizmoType)
        {
            if (!wrapper.isActiveAndEnabled) return;

            var root = DynamicsChain.Root(wrapper.rootTransform, wrapper) ?? wrapper.transform;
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
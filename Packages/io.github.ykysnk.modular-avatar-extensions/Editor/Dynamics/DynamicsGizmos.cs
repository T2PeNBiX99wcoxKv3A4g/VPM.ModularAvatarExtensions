#if MAEX_VRCSDK3_BASE
using System.Collections.Generic;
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
        // The phys bone chain is drawn in the colour the component carries, white by default, and its limits in the
        // limit colour, cyan by default which is the VRChat colour. A collider is drawn in its own colour, green
        // until it is changed, which is the colour VRChat draws it in. A contact is drawn in the colour of the
        // wrapper, which starts yellow for a sender and blue for a receiver.
        private static readonly Color ColliderColor = new(0f, 1f, 0f, 1f);

        /// <summary>
        ///     Draws the phys bone the way the VRChat component draws itself: a circle at every bone, sized by the radius
        ///     the bone collides with, the circles of two bones joined by four sides and the bone line through the middle,
        ///     which together is the collision volume of the chain, and the shape the chain may move in.
        /// </summary>
        [DrawGizmo(GizmoType.Selected | GizmoType.Active | GizmoType.InSelectionHierarchy)]
        private static void DrawPhysBone(ModularAvatarExtensionsPhysBone wrapper, GizmoType gizmoType)
        {
            if (!wrapper.showGizmos || !wrapper.isActiveAndEnabled) return;

            // VRChat draws the bone at half its opacity, and fades it further when only its parent is selected.
            var fade = (gizmoType & GizmoType.Selected) != 0 ? 1f : 0.5f;

            var root = DynamicsChain.Root(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            var ignored = DynamicsChain.ResolveAll(wrapper.ignoreTransforms, wrapper);
            if (wrapper.ignoreOtherPhysBones) ignored.UnionWith(DynamicsChain.OtherRoots(wrapper));
            var bones = DynamicsChain.Tree(root, ignored);
            if (bones.Count == 0) return;

            // The radius, the limit angle and the limit rotation are curves over how deep a bone sits in the tree, so
            // the root and the tip of a hair can be thinner than its middle, the way the VRChat component has them.
            var maxDepth = 0;
            foreach (var bone in bones) maxDepth = Mathf.Max(maxDepth, bone.Depth);

            var span = maxDepth + (wrapper.endpointPosition != Vector3.zero ? 1 : 0);

            var matrix = Handles.matrix;
            var color = Handles.color;

            Handles.color = WithAlpha(wrapper.gizmoColor, wrapper.boneOpacity * 0.5f * fade);

            // The volume of a bone runs to each of its children, so a bone with several of them is a branch the
            // volume continues into instead of an end, which is where the VRChat component puts its circles as well.
            for (var i = 0; i < bones.Count; i++)
            {
                var bone = bones[i];
                if (bone.Transform == null) continue;

                var radius = wrapper.radius * Evaluate(wrapper.radiusCurve, Ratio(bone.Depth, span)) *
                             ScaleOf(bone.Transform);

                // The limit shape belongs to the bone, so it is drawn once even when the bone branches.
                var firstSegment = true;

                for (var j = i + 1; j < bones.Count; j++)
                {
                    var child = bones[j];
                    if (child.Parent != i || child.Transform == null) continue;

                    DrawBoneSegment(bone.Transform, child.Transform.position, ScaleOf(child.Transform), radius,
                        bone.Depth, span, wrapper, fade, drawLimit: firstSegment);
                    firstSegment = false;
                }

                // A bone that ends the tree has nothing to draw towards unless the component names an end point.
                if (!firstSegment || wrapper.endpointPosition == Vector3.zero) continue;

                DrawBoneSegment(bone.Transform, bone.Transform.TransformPoint(wrapper.endpointPosition),
                    ScaleOf(bone.Transform), radius, bone.Depth, span, wrapper, fade, drawLimit: true);
            }

            Handles.matrix = matrix;

            // A phys bone that is selected draws the colliders it collides with as well, so the reach of the chain can
            // be read together with the shapes it keeps clear of. The colliders keep their own colour, which is what
            // the VRChat component does.
            if ((gizmoType & GizmoType.Selected) != 0) DrawUsedColliders(wrapper);

            Handles.color = color;
        }

        /// <summary>
        ///     One bone of the volume: the line through its middle, the capsule around it and, for the first of its
        ///     segments, the shape it may move in.
        /// </summary>
        private static void DrawBoneSegment(Transform bone, Vector3 next, float nextScale, float radius, int depth,
            int span, ModularAvatarExtensionsPhysBone wrapper, float fade, bool drawLimit)
        {
            var direction = next - bone.position;
            var length = direction.magnitude;
            if (length < 1e-4f) return;

            direction /= length;

            // The line through the middle of the collision volume, which is the bone itself.
            Handles.DrawLine(bone.position, next);

            var nextRadius = wrapper.radius * Evaluate(wrapper.radiusCurve, Ratio(depth + 1, span)) * nextScale;

            if (radius > 0f && nextRadius > 0f)
                DrawWireCapsule((bone.position + next) * 0.5f, CapsuleRotation(bone, direction), length,
                    radius, nextRadius);
            else if (nextRadius > 0f) DrawWireBall(next, nextRadius);
            else if (radius > 0f) DrawWireBall(bone.position, radius);

            // The limit shape uses the bone length, so a short bone has a short cone, the way VRChat draws it.
            if (drawLimit && wrapper.limitType != VRCPhysBoneBase.LimitType.None && wrapper.limitOpacity > 0f)
                DrawLimit(bone, direction, length, wrapper, fade, Ratio(depth, span - 1));
        }

        /// <summary>The colliders a phys bone names, drawn where their own component would draw them.</summary>
        private static void DrawUsedColliders(ModularAvatarExtensionsPhysBone wrapper)
        {
            var previousMatrix = Handles.matrix;
            Handles.matrix = Matrix4x4.identity;
            var drawn = new HashSet<int>();

            foreach (var reference in wrapper.colliders)
            {
                var target = reference?.Get(wrapper);
                if (target == null) continue;

                foreach (var real in target.GetComponents<VRCPhysBoneColliderBase>())
                    if (drawn.Add(real.GetInstanceID()))
                        DrawCollider(real.GetRootTransform(), real.shapeType, real.position, real.rotation,
                            real.radius, real.height, ColliderColor, 1f);

                foreach (var mine in target.GetComponents<ModularAvatarExtensionsPhysBoneCollider>())
                    if (drawn.Add(mine.GetInstanceID()))
                        DrawCollider(DynamicsChain.Root(mine.rootTransform, mine) ?? mine.transform, mine.shapeType,
                            mine.position, mine.rotation, mine.radius, mine.height, mine.gizmoColor, 1f);
            }

            Handles.matrix = previousMatrix;
        }

        /// <summary>
        ///     How deep a bone sits in its chain, from 0 at the root to 1 at the tip, which is where VRChat looks up its
        ///     bone curves.
        /// </summary>
        private static float Ratio(int index, int span) => span > 0 ? Mathf.Clamp01(index / (float)span) : 0f;

        /// <summary>A curve of the component, or 1 where the curve is empty, which is what VRChat does as well.</summary>
        private static float Evaluate(AnimationCurve? curve, float t) =>
            curve != null && curve.length > 0 ? curve.Evaluate(t) : 1f;

        /// <summary>
        ///     The shape the chain may move in, drawn the way VRChat draws it: a cone for an angle limit, a disc with the
        ///     allowed slice for a polar limit, and the slice between two arcs for a hinge.
        /// </summary>
        private static void DrawLimit(Transform bone, Vector3 direction, float length,
            ModularAvatarExtensionsPhysBone wrapper, float fade, float ratio)
        {
            var limitRotation = new Vector3(
                Evaluate(wrapper.limitRotationXCurve, ratio) * wrapper.limitRotation.x,
                Evaluate(wrapper.limitRotationYCurve, ratio) * wrapper.limitRotation.y,
                Evaluate(wrapper.limitRotationZCurve, ratio) * wrapper.limitRotation.z);

            var limits = Quaternion.AngleAxis(limitRotation.z, Vector3.forward) *
                         Quaternion.AngleAxis(limitRotation.y, Vector3.up) *
                         Quaternion.AngleAxis(limitRotation.x, Vector3.right);
            var local = bone.InverseTransformVector(direction * length);
            var localDirection = local.sqrMagnitude > 1e-12f ? local.normalized : Vector3.up;
            var frame = Quaternion.FromToRotation(Vector3.up, localDirection) * limits;
            var axisX = frame * Vector3.right;
            var axisY = frame * Vector3.up;

            var parent = bone.parent != null ? bone.parent.rotation : Quaternion.identity;
            var rest = bone.localRotation;
            var maxAngleX = Mathf.Max(0f, Evaluate(wrapper.maxAngleXCurve, ratio) * wrapper.maxAngleX);
            var maxAngleZ = Mathf.Max(0f, Evaluate(wrapper.maxAngleZCurve, ratio) * wrapper.maxAngleZ);
            var alpha = wrapper.limitOpacity * fade;
            var limitColor = wrapper.limitColor;

            var matrix = Handles.matrix;
            var color = Handles.color;

            switch (wrapper.limitType)
            {
                case VRCPhysBoneBase.LimitType.Angle:
                {
                    var radius = length * 0.5f;
                    var rotation = parent * rest * Quaternion.FromToRotation(Vector3.up, axisY);

                    Handles.color = WithAlpha(limitColor, alpha);
                    DrawWireAngleCone(bone.position, rotation, radius, maxAngleX, 4);
                    Handles.color = WithAlpha(limitColor, alpha * 0.125f);
                    DrawSolidAngleCone(bone.position, rotation, radius, maxAngleX);
                    break;
                }

                case VRCPhysBoneBase.LimitType.Hinge:
                {
                    var radius = length * 0.4f;

                    Handles.matrix = Matrix4x4.TRS(bone.position, parent * rest, Vector3.one);
                    Handles.color = WithAlpha(limitColor, alpha);
                    Handles.DrawWireDisc(Vector3.zero, axisX, radius);
                    Handles.color = WithAlpha(limitColor, alpha * 0.25f);
                    Handles.DrawSolidArc(Vector3.zero, axisX, axisY, maxAngleX, radius);
                    Handles.DrawSolidArc(Vector3.zero, axisX, axisY, -maxAngleX, radius);
                    break;
                }

                case VRCPhysBoneBase.LimitType.Polar:
                {
                    var radius = length * 0.4f;
                    var rotation = parent * rest;
                    var hinge = Vector3.Cross(axisX, axisY);

                    Handles.matrix = Matrix4x4.TRS(bone.position, rotation, Vector3.one);
                    Handles.color = WithAlpha(limitColor, alpha);
                    Handles.DrawWireDisc(Vector3.zero, axisX, radius);
                    Handles.color = WithAlpha(limitColor, alpha * 0.25f);
                    Handles.DrawSolidArc(Vector3.zero, axisX,
                        Quaternion.AngleAxis(-maxAngleX, axisX) * axisY, maxAngleX * 2f, radius);
                    Handles.color = WithAlpha(limitColor, alpha);

                    Handles.DrawWireArc(Vector3.zero, axisX,
                        Quaternion.AngleAxis(-maxAngleX, axisX) * Quaternion.AngleAxis(90f - maxAngleZ, hinge) *
                        axisX, maxAngleX * 2f, radius);
                    Handles.DrawWireArc(Vector3.zero, axisX,
                        Quaternion.AngleAxis(-maxAngleX, axisX) * Quaternion.AngleAxis(90f - maxAngleZ, -hinge) *
                        -axisX, maxAngleX * 2f, radius);

                    Handles.matrix = Matrix4x4.TRS(bone.position,
                        rotation * Quaternion.AngleAxis(maxAngleX, axisX), Vector3.one);
                    Handles.DrawWireArc(Vector3.zero, hinge,
                        Quaternion.AngleAxis(-maxAngleZ, hinge) * axisY, maxAngleZ * 2f, radius);

                    Handles.matrix = Matrix4x4.TRS(bone.position,
                        rotation * Quaternion.AngleAxis(-maxAngleX, axisX), Vector3.one);
                    Handles.DrawWireArc(Vector3.zero, hinge,
                        Quaternion.AngleAxis(-maxAngleZ, hinge) * axisY, maxAngleZ * 2f, radius);
                    break;
                }
            }

            Handles.matrix = matrix;
            Handles.color = color;
        }

        /// <summary>
        ///     The frame of a bone's volume, turned the way VRChat turns it, so the four sides and the caps sit at the
        ///     same place around the bone as the ones of the VRChat component next to it.
        /// </summary>
        private static Quaternion CapsuleRotation(Transform bone, Vector3 direction) =>
            bone.rotation * Quaternion.FromToRotation(Vector3.up, bone.InverseTransformDirection(direction));

        /// <summary>
        ///     A circle at each end, the four sides between them and the half circle that closes each end: the collision
        ///     volume of one bone, which together with the next one reads as one tube along the chain.
        /// </summary>
        private static void DrawWireCapsule(Vector3 center, Quaternion rotation, float height, float radiusStart,
            float radiusEnd)
        {
            var matrix = Handles.matrix;

            Handles.matrix = Matrix4x4.TRS(center, rotation, Vector3.one);

            var half = height * 0.5f;
            var bottom = Vector3.right * radiusStart - Vector3.up * half;
            var top = Vector3.right * radiusEnd + Vector3.up * half;

            for (var i = 0; i < 4; i++)
            {
                var turn = Quaternion.AngleAxis(i * 90f, Vector3.up);
                Handles.DrawLine(turn * bottom, turn * top);
            }

            Handles.DrawWireDisc(Vector3.down * half, Vector3.up, radiusStart);
            Handles.DrawWireDisc(Vector3.up * half, Vector3.up, radiusEnd);

            Handles.matrix = matrix;

            // VRChat rounds both ends of the volume off, which is what closes the chain with a ball instead of a lid.
            DrawCapsuleEnd(center, rotation, half, radiusStart, false);
            DrawCapsuleEnd(center, rotation, half, radiusEnd, true);
        }

        /// <summary>
        ///     The dome that rounds one end of a capsule off, drawn as the two half circles VRChat draws: one in the
        ///     plane of the capsule and one across it, both running from the rim over the pole to the other side.
        /// </summary>
        private static void DrawCapsuleEnd(Vector3 center, Quaternion rotation, float half, float radius, bool up)
        {
            var sign = up ? 1f : -1f;
            var rim = center + rotation * (Vector3.up * (sign * half));

            // Two arcs rather than a line per segment of them: the dome reads the same and the scene view has four
            // calls to make per capsule instead of fifty.
            Handles.DrawWireArc(rim, rotation * (-Vector3.right * sign), rotation * Vector3.forward, 180f, radius);
            Handles.DrawWireArc(rim, rotation * (-Vector3.forward * sign), rotation * Vector3.left, 180f, radius);
        }

        /// <summary>A cone of <paramref name="angle" /> with its tip at <paramref name="tip" />, as VRChat draws it.</summary>
        private static void DrawWireAngleCone(Vector3 tip, Quaternion rotation, float radius, float angle, int segments)
        {
            var rim = Quaternion.AngleAxis(angle, Vector3.forward) * new Vector3(0f, radius, 0f);

            for (var i = 0; i < segments; i++)
            {
                var point = Quaternion.AngleAxis(i * 360f / segments, Vector3.up) * rim;
                Handles.DrawLine(tip, tip + rotation * point);
            }

            Handles.DrawWireDisc(tip + rotation * new Vector3(0f, rim.y, 0f), rotation * Vector3.up, rim.x);
        }

        private static void DrawSolidAngleCone(Vector3 tip, Quaternion rotation, float radius, float angle)
        {
            var axis = rotation * Vector3.up;
            var from = rotation * Quaternion.AngleAxis(angle, Vector3.forward) * Vector3.up;
            Handles.DrawSolidArc(tip, axis, from, 360f, radius);
        }

        /// <summary>The three circles that read as a wire sphere, for a bone whose radius starts at nothing.</summary>
        private static void DrawWireBall(Vector3 center, float radius)
        {
            if (radius <= 0f) return;

            Handles.DrawWireDisc(center, Vector3.up, radius);
            Handles.DrawWireDisc(center, Vector3.right, radius);
            Handles.DrawWireDisc(center, Vector3.forward, radius);
        }

        private static Color WithAlpha(Color color, float alpha) => new(color.r, color.g, color.b,
            Mathf.Clamp01(alpha * color.a));

        [DrawGizmo(GizmoType.Selected | GizmoType.Active | GizmoType.InSelectionHierarchy)]
        private static void DrawPhysBoneCollider(ModularAvatarExtensionsPhysBoneCollider wrapper, GizmoType gizmoType)
        {
            if (!wrapper.isActiveAndEnabled) return;

            var root = DynamicsChain.Root(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            var alpha = (gizmoType & GizmoType.Selected) != 0 ? 1f : 0.5f;

            DrawCollider(root, wrapper.shapeType, wrapper.position, wrapper.rotation, wrapper.radius, wrapper.height,
                wrapper.gizmoColor, alpha);
        }

        /// <summary>
        ///     Draws a collider shape the way the VRChat component draws itself: the shape sits where the root transform
        ///     puts it, turned by the rotation offset, and sized by the largest axis of the scale.
        /// </summary>
        private static void DrawCollider(Transform root, VRCPhysBoneColliderBase.ShapeType shapeType, Vector3 position,
            Quaternion rotation, float radius, float height, Color color, float alpha)
        {
            var center = root.TransformPoint(position);
            var turn = root.rotation * rotation;
            var scale = ScaleOf(root);

            var previous = Handles.color;
            Handles.color = WithAlpha(color, alpha);

            switch (shapeType)
            {
                case VRCPhysBoneColliderBase.ShapeType.Sphere:
                    DrawWireSphere(center, turn, radius * scale);
                    break;
                case VRCPhysBoneColliderBase.ShapeType.Capsule:
                    DrawWireCapsule(center, turn, height * scale, radius * scale);
                    break;
                case VRCPhysBoneColliderBase.ShapeType.Plane:
                    DrawWirePlane(center, turn * Vector3.up, HandleUtility.GetHandleSize(root.position));
                    break;
            }

            Handles.color = previous;
        }

        /// <summary>Three great circles, which is how a wire sphere is drawn in the VRChat gizmo.</summary>
        private static void DrawWireSphere(Vector3 center, Quaternion rotation, float radius)
        {
            if (radius <= 0f) return;

            Handles.DrawWireArc(center, rotation * Vector3.up, rotation * Vector3.forward, 360f, radius);
            Handles.DrawWireArc(center, rotation * Vector3.forward, rotation * Vector3.up, 360f, radius);
            Handles.DrawWireArc(center, rotation * Vector3.right, rotation * Vector3.up, 360f, radius);
        }

        /// <summary>
        ///     A wire capsule along the up axis of its rotation: the four sides between the two ends, a disc at each end
        ///     and the half circle that closes it. A height that is no longer than the diameter is a sphere, which is
        ///     what the collision shape itself becomes.
        /// </summary>
        private static void DrawWireCapsule(Vector3 center, Quaternion rotation, float height, float radius)
        {
            if (radius <= 0f) return;
            if (height <= radius * 2f)
            {
                DrawWireSphere(center, rotation, radius);
                return;
            }

            var up = rotation * Vector3.up;
            var half = up * (height * 0.5f - radius);
            var right = rotation * Vector3.right * radius;
            var forward = rotation * Vector3.forward * radius;
            var top = center + half;
            var bottom = center - half;

            Handles.DrawLine(bottom + right, top + right);
            Handles.DrawLine(bottom - right, top - right);
            Handles.DrawLine(bottom + forward, top + forward);
            Handles.DrawLine(bottom - forward, top - forward);

            var sideRight = right.normalized;
            var sideForward = forward.normalized;

            Handles.DrawWireDisc(bottom, -up, radius);
            Handles.DrawWireArc(bottom, sideRight, sideForward, 180f, radius);
            Handles.DrawWireArc(bottom, sideForward, -sideRight, 180f, radius);

            Handles.DrawWireDisc(top, up, radius);
            Handles.DrawWireArc(top, sideRight, -sideForward, 180f, radius);
            Handles.DrawWireArc(top, sideForward, sideRight, 180f, radius);
        }

        /// <summary>A square across the plane and the line of its normal, which is how the VRChat gizmo shows a plane.</summary>
        private static void DrawWirePlane(Vector3 center, Vector3 normal, float size)
        {
            var across = Vector3.Cross(normal, Mathf.Approximately(normal.y, 1f) ? Vector3.forward : Vector3.up)
                .normalized;
            var along = Vector3.Cross(normal, across).normalized;
            var a = across * size;
            var b = along * size;

            Handles.DrawLine(center - a - b, center + a - b);
            Handles.DrawLine(center + a - b, center + a + b);
            Handles.DrawLine(center + a + b, center - a + b);
            Handles.DrawLine(center - a + b, center - a - b);
            Handles.DrawLine(center, center + normal * size);
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.Active | GizmoType.InSelectionHierarchy)]
        private static void DrawContactSender(ModularAvatarExtensionsContactSender wrapper, GizmoType gizmoType)
        {
            if (!wrapper.isActiveAndEnabled || !wrapper.showGizmos) return;

            var root = DynamicsChain.Root(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            DrawShape(root, ShapeOf(wrapper.shapeType), wrapper.position, wrapper.radius, wrapper.height, wrapper.size,
                wrapper.GizmoColor);
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.Active | GizmoType.InSelectionHierarchy)]
        private static void DrawContactReceiver(ModularAvatarExtensionsContactReceiver wrapper, GizmoType gizmoType)
        {
            if (!wrapper.isActiveAndEnabled || !wrapper.showGizmos) return;

            var root = DynamicsChain.Root(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            DrawShape(root, ShapeOf(wrapper.shapeType), wrapper.position, wrapper.radius, wrapper.height, wrapper.size,
                wrapper.GizmoColor);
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

        /// <summary>
        ///     The scale of a bone, which is the space its phys bone radius is measured in: the largest axis, the way
        ///     VRChat measures it.
        /// </summary>
        private static float ScaleOf(Transform bone)
        {
            var scale = bone.lossyScale;
            return Mathf.Max(Mathf.Max(scale.x, scale.y), scale.z);
        }
    }
}
#endif
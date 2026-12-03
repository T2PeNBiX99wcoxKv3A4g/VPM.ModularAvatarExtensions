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
        // The phys bone is drawn in the colour the component carries, white by default, which is the VRChat colour. A
        // collider is drawn in its own colour, green until it is changed, which is the colour VRChat draws it in. A
        // contact is drawn in the colour of the wrapper, which starts yellow for a sender and blue for a receiver.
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
            var chains = DynamicsChain.Chains(root, wrapper.multiChildType, ignored);

            // The radius, the limit angle and the limit rotation are curves over how deep a bone sits in the chain, so
            // the root and the tip of a hair can be thinner than its middle, the way the VRChat component has them.
            var drawn = new System.Collections.Generic.List<System.Collections.Generic.List<Transform>>(chains.Count);
            var maxDepth = 0;

            foreach (var chain in chains)
            {
                if (chain.Count == 0) continue;

                // The root transform is the first bone of the phys bone, so a chain that starts at one of its children
                // is joined to it: the root gets its circle and the collision volume runs on into the chain, which makes
                // the whole component read as one connected shape instead of loose pieces.
                var bones = new System.Collections.Generic.List<Transform>(chain.Count + 1);
                if (chain[0] != root) bones.Add(root);
                bones.AddRange(chain);

                drawn.Add(bones);
                maxDepth = Mathf.Max(maxDepth, bones.Count - 1);
            }

            var span = maxDepth + (wrapper.endpointPosition != Vector3.zero ? 1 : 0);
            var limitSpan = span - 1;

            var matrix = Handles.matrix;
            var color = Handles.color;

            Handles.color = WithAlpha(wrapper.gizmoColor, wrapper.boneOpacity * 0.5f * fade);

            foreach (var bones in drawn)
            {
                for (var i = 0; i < bones.Count; i++)
                {
                    var bone = bones[i];
                    if (bone == null) continue;
                    if (!NextPoint(bones, i, wrapper, out var next, out var nextScale)) continue;

                    var direction = next - bone.position;
                    var length = direction.magnitude;
                    if (length < 1e-4f) continue;

                    direction /= length;

                    // The line through the middle of the collision volume, which is the bone itself.
                    Handles.DrawLine(bone.position, next);

                    var radius = wrapper.radius * Evaluate(wrapper.radiusCurve, Ratio(i, span)) * ScaleOf(bone);
                    var nextRadius = wrapper.radius * Evaluate(wrapper.radiusCurve, Ratio(i + 1, span)) * nextScale;

                    if (radius > 0f && nextRadius > 0f)
                        DrawWireCapsule((bone.position + next) * 0.5f, CapsuleRotation(bone, direction), length,
                            radius, nextRadius);
                    else if (nextRadius > 0f) DrawWireBall(next, nextRadius);
                    else if (radius > 0f) DrawWireBall(bone.position, radius);

                    // The limit shape uses the bone length, so a short bone has a short cone, the way VRChat draws it.
                    if (wrapper.limitType != VRCPhysBoneBase.LimitType.None && wrapper.limitOpacity > 0f)
                        DrawLimit(bone, direction, length, wrapper, fade, Ratio(i, limitSpan));
                }
            }

            Handles.matrix = matrix;

            // A phys bone that is selected draws the colliders it collides with as well, so the reach of the chain can
            // be read together with the shapes it keeps clear of. The colliders keep their own colour, which is what
            // the VRChat component does.
            if ((gizmoType & GizmoType.Selected) != 0) DrawUsedColliders(wrapper);

            Handles.color = color;
        }

        /// <summary>The colliders a phys bone names, drawn where their own component would draw them.</summary>
        private static void DrawUsedColliders(ModularAvatarExtensionsPhysBone wrapper)
        {
            var previousMatrix = Handles.matrix;
            Handles.matrix = Matrix4x4.identity;

            foreach (var reference in wrapper.colliders)
            {
                var target = reference?.Get(wrapper);
                if (target == null) continue;

                var real = target.GetComponent<VRCPhysBoneColliderBase>();
                if (real != null)
                {
                    DrawCollider(real.GetRootTransform(), real.shapeType, real.position, real.rotation, real.radius,
                        real.height, ColliderColor, 1f);
                    continue;
                }

                var mine = target.GetComponent<ModularAvatarExtensionsPhysBoneCollider>();
                if (mine == null) continue;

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

        /// <summary>Where the bone ends: the next bone of the chain, or the end point of the last bone.</summary>
        private static bool NextPoint(System.Collections.Generic.List<Transform> chain, int index,
            ModularAvatarExtensionsPhysBone wrapper, out Vector3 position, out float scale)
        {
            if (index + 1 < chain.Count)
            {
                position = chain[index + 1].position;
                scale = ScaleOf(chain[index + 1]);
                return true;
            }

            var bone = chain[index];

            // Without an end point the last bone has nothing to draw towards, which is what VRChat skips as well.
            if (wrapper.endpointPosition == Vector3.zero)
            {
                position = default;
                scale = 1f;
                return false;
            }

            position = bone.TransformPoint(wrapper.endpointPosition);
            scale = ScaleOf(bone);
            return true;
        }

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

            var local = bone.InverseTransformDirection(direction);
            var frame = Quaternion.FromToRotation(Vector3.up, local) * Quaternion.Euler(limitRotation);
            var axisX = frame * Vector3.right;
            var axisY = frame * Vector3.up;

            var parent = bone.parent != null ? bone.parent.rotation : Quaternion.identity;
            var rest = bone.localRotation;
            var maxAngleX = Mathf.Max(0f, Evaluate(wrapper.maxAngleXCurve, ratio) * wrapper.maxAngleX);
            var maxAngleZ = Mathf.Max(0f, Evaluate(wrapper.maxAngleZCurve, ratio) * wrapper.maxAngleZ);
            var alpha = wrapper.limitOpacity * fade;

            var matrix = Handles.matrix;
            var color = Handles.color;

            switch (wrapper.limitType)
            {
                case VRCPhysBoneBase.LimitType.Angle:
                {
                    var radius = length * 0.5f;
                    var rotation = parent * rest * Quaternion.FromToRotation(Vector3.up, axisY);

                    Handles.color = WithAlpha(wrapper.gizmoColor, alpha);
                    DrawWireAngleCone(bone.position, rotation, radius, maxAngleX, 4);
                    break;
                }

                case VRCPhysBoneBase.LimitType.Polar:
                {
                    var radius = length * 0.4f;

                    Handles.matrix = Matrix4x4.TRS(bone.position, parent * rest, Vector3.one);
                    Handles.color = WithAlpha(wrapper.gizmoColor, alpha);
                    Handles.DrawWireDisc(Vector3.zero, axisX, radius);
                    Handles.DrawWireArc(Vector3.zero, axisX, axisY, maxAngleX, radius);
                    Handles.DrawWireArc(Vector3.zero, axisX, axisY, -maxAngleX, radius);
                    break;
                }

                case VRCPhysBoneBase.LimitType.Hinge:
                {
                    var radius = length * 0.4f;
                    var rotation = parent * rest;
                    var hinge = Vector3.Cross(axisX, axisY);

                    Handles.matrix = Matrix4x4.TRS(bone.position, rotation, Vector3.one);
                    Handles.color = WithAlpha(wrapper.gizmoColor, alpha);
                    Handles.DrawWireDisc(Vector3.zero, axisX, radius);
                    Handles.DrawWireArc(Vector3.zero, axisX,
                        Quaternion.AngleAxis(-maxAngleX, axisX) * axisY, maxAngleX * 2f, radius);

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

            var previous = rim + rotation * (Vector3.forward * radius);

            for (var i = 1; i <= 12; i++)
            {
                var angle = i * 15f * Mathf.Deg2Rad;
                var point = rim + rotation * new Vector3(0f, sign * radius * Mathf.Sin(angle),
                    radius * Mathf.Cos(angle));

                Handles.DrawLine(previous, point);
                previous = point;
            }

            previous = rim + rotation * (Vector3.left * radius);

            for (var i = 1; i <= 12; i++)
            {
                var angle = i * 15f * Mathf.Deg2Rad;
                var point = rim + rotation * new Vector3(-radius * Mathf.Cos(angle),
                    sign * radius * Mathf.Sin(angle), 0f);

                Handles.DrawLine(previous, point);
                previous = point;
            }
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
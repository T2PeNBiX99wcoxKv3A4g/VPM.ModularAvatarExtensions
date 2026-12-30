using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Constraints
{
    internal static class ConstraintGizmos
    {
        private static readonly Color TargetColor = new(1f, 0.82f, 0.15f, 1f);
        private static readonly Color SourceColor = new(0.2f, 0.85f, 1f, 1f);
        private static readonly Color AxisXColor = new(1f, 0.35f, 0.35f, 1f);
        private static readonly Color AxisYColor = new(0.35f, 1f, 0.35f, 1f);
        private static readonly Color AxisZColor = new(0.45f, 0.65f, 1f, 1f);
        private static readonly Color AimColor = new(1f, 0.55f, 0.15f, 1f);
        private static GUIStyle? _labelStyle;
        private static Texture2D? _labelBackground;

        private enum Kind
        {
            Rotation,
            Position,
            Scale,
            Parent,
            Aim,
            LookAt
        }

        private readonly struct SourceInfo
        {
            internal SourceInfo(Transform transform, float weight)
            {
                Transform = transform;
                Weight = weight;
            }

            internal Transform Transform { get; }
            internal float Weight { get; }
        }

        [DrawGizmo(GizmoType.Selected)]
        private static void DrawRotation(ModularAvatarExtensionsRotationConstraint wrapper, GizmoType gizmoType) =>
            Draw(wrapper, Kind.Rotation);

        [DrawGizmo(GizmoType.Selected)]
        private static void DrawPosition(ModularAvatarExtensionsPositionConstraint wrapper, GizmoType gizmoType) =>
            Draw(wrapper, Kind.Position);

        [DrawGizmo(GizmoType.Selected)]
        private static void DrawScale(ModularAvatarExtensionsScaleConstraint wrapper, GizmoType gizmoType) =>
            Draw(wrapper, Kind.Scale);

        [DrawGizmo(GizmoType.Selected)]
        private static void DrawParent(ModularAvatarExtensionsParentConstraint wrapper, GizmoType gizmoType) =>
            Draw(wrapper, Kind.Parent);

        [DrawGizmo(GizmoType.Selected)]
        private static void DrawAim(ModularAvatarExtensionsAimConstraint wrapper, GizmoType gizmoType) =>
            Draw(wrapper, Kind.Aim);

        [DrawGizmo(GizmoType.Selected)]
        private static void DrawLookAt(ModularAvatarExtensionsLookAtConstraint wrapper, GizmoType gizmoType) =>
            Draw(wrapper, Kind.LookAt);

        private static void Draw(ModularAvatarExtensionsConstraintBase wrapper, Kind kind)
        {
            var target = wrapper.targetTransform?.Get(wrapper)?.transform ?? wrapper.transform;
            var sources = ResolveSources(wrapper);
            var previousColor = Handles.color;
            var targetPosition = target.position;
            var targetSize = HandleUtility.GetHandleSize(targetPosition);
            var viewNormal = ViewNormal();

            if (target != wrapper.transform)
            {
                Handles.color = WithAlpha(TargetColor, 0.65f);
                Handles.DrawDottedLine(wrapper.transform.position, targetPosition, 3f);
            }

            foreach (var source in sources)
            {
                var position = source.Transform.position;
                var weight = Mathf.Clamp01(source.Weight);
                var alpha = Mathf.Lerp(0.45f, 1f, weight);
                var size = HandleUtility.GetHandleSize(position);
                Handles.color = WithAlpha(SourceColor, alpha * 0.7f);
                Handles.DrawDottedLine(targetPosition, position, 2f);
                if (kind == Kind.Rotation || kind == Kind.Parent)
                    DrawGimbal(source.Transform, position, size * 0.16f, alpha * 0.65f);
                Handles.color = WithAlpha(SourceColor, alpha);
                Handles.DrawWireDisc(position, viewNormal, size * 0.09f);
                DrawLabel(position + Vector3.up * size * 0.18f,
                    "Source " + source.Weight.ToString("0.##", CultureInfo.InvariantCulture), SourceColor);
            }

            switch (kind)
            {
                case Kind.Rotation:
                case Kind.Parent:
                case Kind.Aim:
                case Kind.LookAt:
                    DrawGimbal(target, targetPosition, targetSize * 0.24f, 1f);
                    break;
            }

            switch (kind)
            {
                case Kind.Aim:
                    DrawDirection(target, (wrapper as ModularAvatarExtensionsAimConstraint)!.aimAxis, "Aim");
                    break;
                case Kind.LookAt:
                    DrawDirection(target, Vector3.forward, "Look");
                    break;
                case Kind.Scale:
                    DrawScaleAxes(target, targetSize * 0.35f);
                    break;
            }

            Handles.color = TargetColor;
            Handles.DrawWireDisc(targetPosition, viewNormal, targetSize * 0.13f);
            DrawLabel(targetPosition + Vector3.up * targetSize * 0.24f, "Target", TargetColor);
            Handles.color = previousColor;
        }

        private static List<SourceInfo> ResolveSources(ModularAvatarExtensionsConstraintBase wrapper)
        {
            var result = new List<SourceInfo>();
            foreach (var source in wrapper.sources)
            {
                if (source == null || source.weight <= 0f) continue;
                var target = source.source?.Get(wrapper);
                if (target == null) continue;
                result.Add(new SourceInfo(target.transform, source.weight));
            }

            return result;
        }

        private static Vector3 ViewNormal()
        {
            var camera = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.camera : null;
            return camera != null ? camera.transform.forward : Vector3.up;
        }

        private static void DrawGimbal(Transform transform, Vector3 position, float radius, float alpha)
        {
            Handles.color = WithAlpha(AxisXColor, alpha);
            Handles.DrawWireDisc(position, transform.right, radius);
            Handles.color = WithAlpha(AxisYColor, alpha);
            Handles.DrawWireDisc(position, transform.up, radius);
            Handles.color = WithAlpha(AxisZColor, alpha);
            Handles.DrawWireDisc(position, transform.forward, radius);
        }

        private static void DrawScaleAxes(Transform target, float length)
        {
            var position = target.position;
            var scale = target.lossyScale;
            Handles.color = AxisXColor;
            Handles.DrawLine(position,
                position + target.right * length * Mathf.Clamp(Mathf.Abs(scale.x), 0.15f, 4f), 2.5f);
            Handles.color = AxisYColor;
            Handles.DrawLine(position,
                position + target.up * length * Mathf.Clamp(Mathf.Abs(scale.y), 0.15f, 4f), 2.5f);
            Handles.color = AxisZColor;
            Handles.DrawLine(position,
                position + target.forward * length * Mathf.Clamp(Mathf.Abs(scale.z), 0.15f, 4f), 2.5f);
        }

        private static void DrawDirection(Transform target, Vector3 localAxis, string label)
        {
            var axis = localAxis.sqrMagnitude > 1e-8f ? localAxis.normalized : Vector3.forward;
            var direction = target.rotation * axis;
            if (direction.sqrMagnitude < 1e-8f) return;
            direction.Normalize();

            var origin = target.position;
            var size = HandleUtility.GetHandleSize(origin);
            var end = origin + direction * (size * 0.52f);
            Handles.color = AimColor;
            Handles.DrawLine(origin, end, 3f);
            Handles.SphereHandleCap(0, end, Quaternion.identity, size * 0.045f, EventType.Repaint);
            DrawLabel(end + Vector3.up * size * 0.1f, label, AimColor);
        }

        private static void DrawLabel(Vector3 position, string text, Color color)
        {
            if (_labelStyle == null)
            {
                _labelBackground = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                _labelBackground.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.65f));
                _labelBackground.Apply();
                _labelStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 11,
                    padding = new RectOffset(4, 4, 1, 1)
                };
                _labelStyle.normal.background = _labelBackground;
            }

            _labelStyle.normal.textColor = color;
            Handles.Label(position, text, _labelStyle);
        }

        private static Color WithAlpha(Color color, float alpha) =>
            new(color.r, color.g, color.b, Mathf.Clamp01(alpha * color.a));
    }
}

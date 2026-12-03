#if MAEX_VRCSDK3_BASE
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    /// <summary>
    ///     Lets a running phys bone preview be pulled around with the mouse in the scene view, the way a phys bone is
    ///     grabbed in the game view during play. The edit mode game view does not pass its mouse events to scripts, so
    ///     the scene view is where a grab can happen outside play mode.
    ///     <para>
    ///         Dragging a joint pulls the chain towards the mouse; letting go springs it back. Releasing with Shift held
    ///         keeps the chain where it was dragged to, which is what posing does. Every preview that runs can be
    ///         grabbed, so several phys bones can be moved one after the other.
    ///     </para>
    /// </summary>
    [InitializeOnLoad]
    internal static class PhysBoneGrabTool
    {
        private const float PickRadius = 20f;

        private static bool _dragging;
        private static Plane _plane;
        private static PhysBonePreview? _held;

        static PhysBoneGrabTool() => SceneView.duringSceneGui += OnSceneGui;

        private static void OnSceneGui(SceneView view)
        {
            var previews = PhysBonePreview.All.ToArray();
            var current = Event.current;

            if (previews.Length == 0 || current == null)
            {
                _dragging = false;
                _held = null;
                return;
            }

            DrawPoints(previews);

            if (current.alt) return;

            var ray = HandleUtility.GUIPointToWorldRay(current.mousePosition);

            switch (current.type)
            {
                case EventType.MouseDown when current.button == 0:
                    if (!TryPick(previews, current.mousePosition, out var preview, out var point)) return;

                    preview!.BeginGrab(point);
                    _held = preview;
                    _plane = new Plane(-view.camera.transform.forward, point);
                    _dragging = true;
                    current.Use();
                    break;

                case EventType.MouseDrag when _dragging:
                    if (_held == null || !_plane.Raycast(ray, out var distance)) return;

                    _held.DragGrab(ray.GetPoint(distance));
                    current.Use();
                    break;

                case EventType.MouseUp when _dragging:
                    _held?.EndGrab(current.shift);
                    _held = null;
                    _dragging = false;
                    current.Use();
                    break;
            }
        }

        /// <summary>The joints of every preview, drawn so it is visible where the mouse can take hold.</summary>
        private static void DrawPoints(IEnumerable<PhysBonePreview> previews)
        {
            var previous = Handles.color;
            Handles.color = new Color(0.2f, 0.9f, 0.9f, 0.9f);

            foreach (var preview in previews)
            foreach (var point in preview.GrabPoints)
                Handles.DotHandleCap(0, point, Quaternion.identity, HandleUtility.GetHandleSize(point) * 0.05f,
                    EventType.Repaint);

            Handles.color = previous;
        }

        private static bool TryPick(IEnumerable<PhysBonePreview> previews, Vector2 mousePosition,
            out PhysBonePreview? preview, out Vector3 point)
        {
            preview = null;
            point = default;
            var best = PickRadius;

            foreach (var candidate in previews)
            foreach (var joint in candidate.GrabPoints)
            {
                var distance = Vector2.Distance(HandleUtility.WorldToGUIPoint(joint), mousePosition);
                if (distance >= best) continue;

                best = distance;
                point = joint;
                preview = candidate;
            }

            return preview != null;
        }
    }
}
#endif
